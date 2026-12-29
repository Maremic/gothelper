using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// Úklid plochy (and Stažené): loose files go into <type>\<year-month> folders, like the old organize_desktop.ps1 did,
// but safer: folders are never taken apart (the old script poured a whole Python project into Other\2026-04),
// fresh files stay where you work with them, you see the list before anything moves, and every tidy-up can be undone.
// Rules live in %LOCALAPPDATA%\Gothelper\uklid-plochy.txt (plain text, opened from the dialog), not in the code.
// Mode from the menu: vypnuto / navrhnout (she tells you when there is a pile) / provádět (tidies by herself, still logged).
partial class Abyssa {
    static readonly string TidyHome=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper");
    readonly string tidyRulesPath=Path.Combine(TidyHome,"uklid-plochy.txt");
    readonly string tidyLogDir=Path.Combine(TidyHome,"uklid-plochy-zaznam");
    readonly string tidyModePath=Path.Combine(TidyHome,"uklid-plochy-rezim.txt");
    static readonly string[] TidyModeNames={"vypnuto","navrhnout","provádět"};
    DispatcherTimer tidyTimer;
    DateTime tidyNextNudge=DateTime.MinValue;

    const string TidyDefaultRules=
@"# Úklid plochy – pravidla (Abyssa). Řádky s # jsou poznámky. Po uložení platí hned.
# Které složky uklízet (oddělit středníkem). Plocha = Desktop, Stažené = Downloads, nebo celá cesta.
slozky = Desktop; Downloads
# Soubory mladší než tolik dní zůstanou, kde jsou (s těmi zrovna pracuješ).
cerstve_dni = 7
# Režim „navrhnout“ se ozve, když je na úklid aspoň tolik souborů.
ozvat_od = 15
# Co nechat na pokoji (jména nebo masky s *, oddělit středníkem).
nechat = desktop.ini; *.lnk; *.url; organize_desktop.ps1
# Kategorie: složka = přípony. Soubor jde do <složka>\<rok-měsíc>\. Co nepasuje nikam, jde do Other.
# Stejný obsah jako soubor, který už tam je (typicky „… (1).pdf“), jde do Duplicates – nic se nemaže.
Images = .jpg .jpeg .png .gif .bmp .svg .webp .heic .ai .psd
Documents = .pdf .doc .docx .txt .rtf .odt .md
Spreadsheets = .xls .xlsx .csv .ods
Presentations = .ppt .pptx .odp
Videos = .mp4 .mov .avi .mkv .wmv
Audio = .mp3 .wav .flac .aac .mpeg .m4a .ogg
Archives = .zip .rar .7z .tar .gz
Installers = .exe .msi
";

    class TidyRules {
        public List<string> Folders=new List<string>();
        public int FreshDays=7,NudgeFrom=15;
        public List<string> Keep=new List<string>();
        public Dictionary<string,string> ExtToFolder=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Categories=new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Other","Duplicates" };
    }
    class TidyMove { public string From,To,Why; public bool On=true; }

    TidyRules LoadTidyRules() {
        try { if(!File.Exists(tidyRulesPath)) { Directory.CreateDirectory(TidyHome);File.WriteAllText(tidyRulesPath,TidyDefaultRules); } }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        string[] lines;
        try { lines=File.ReadAllLines(tidyRulesPath); } catch(IOException) { lines=TidyDefaultRules.Split('\n'); } catch(UnauthorizedAccessException) { lines=TidyDefaultRules.Split('\n'); }
        var rules=new TidyRules();
        foreach(string raw in lines) {
            string line=raw.Trim();
            int eq=line.IndexOf('=');
            if(line.Length==0 || line.StartsWith("#") || eq<1) continue;
            string key=line.Substring(0,eq).Trim(),value=line.Substring(eq+1).Trim();
            int number;
            if(key=="slozky") rules.Folders=value.Split(';').Select(s => s.Trim()).Where(s => s.Length>0).Select(ResolveTidyFolder).Where(s => s!=null).ToList();
            else if(key=="cerstve_dni" && int.TryParse(value,out number)) rules.FreshDays=Math.Max(0,number);
            else if(key=="ozvat_od" && int.TryParse(value,out number)) rules.NudgeFrom=Math.Max(1,number);
            else if(key=="nechat") rules.Keep=value.Split(';').Select(s => s.Trim()).Where(s => s.Length>0).ToList();
            else {
                rules.Categories.Add(key);
                foreach(string ext in value.Split(new[]{' ',',',';'},StringSplitOptions.RemoveEmptyEntries)) rules.ExtToFolder[ext.StartsWith(".")?ext:"."+ext]=key;
            }
        }
        return rules;
    }
    static string ResolveTidyFolder(string name) {
        if(name.Equals("Desktop",StringComparison.OrdinalIgnoreCase) || name.Equals("Plocha",StringComparison.OrdinalIgnoreCase))
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if(name.Equals("Downloads",StringComparison.OrdinalIgnoreCase) || name.Equals("Stažené",StringComparison.OrdinalIgnoreCase))
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");
        return Path.IsPathRooted(name)?name:null;
    }
    static bool TidyKeep(TidyRules rules,string name) {
        foreach(string mask in rules.Keep) {
            string pattern="^"+System.Text.RegularExpressions.Regex.Escape(mask).Replace("\\*",".*").Replace("\\?",".")+"$";
            if(System.Text.RegularExpressions.Regex.IsMatch(name,pattern,System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return true;
        }
        return false;
    }

    // Only loose files directly in each folder; subfolders (projects, unpacked archives, the category folders) are left whole.
    List<TidyMove> PlanTidy(TidyRules rules) {
        var plan=new List<TidyMove>();
        var taken=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DateTime freshFrom=DateTime.Now.AddDays(-rules.FreshDays);
        foreach(string folder in rules.Folders) {
            if(!Directory.Exists(folder)) continue;
            FileInfo[] files;
            try { files=new DirectoryInfo(folder).GetFiles(); } catch(IOException) { continue; } catch(UnauthorizedAccessException) { continue; }
            foreach(var file in files.OrderBy(f => f.Name.Length)) {
                if((file.Attributes&(FileAttributes.Hidden|FileAttributes.System))!=0 || TidyKeep(rules,file.Name)) continue;
                if(file.LastWriteTime>freshFrom) continue;
                // Unfinished downloads.
                if(file.Extension.Equals(".crdownload",StringComparison.OrdinalIgnoreCase) || file.Extension.Equals(".part",StringComparison.OrdinalIgnoreCase) || file.Extension.Equals(".tmp",StringComparison.OrdinalIgnoreCase)) continue;
                string category;
                if(!rules.ExtToFolder.TryGetValue(file.Extension,out category)) category="Other";
                string month=file.LastWriteTime.ToString("yyyy-MM");
                string targetDir=Path.Combine(folder,category,month);
                string why=category+"\\"+month;
                string twin=FindTwin(file,folder,targetDir,plan);
                if(twin!=null) { targetDir=Path.Combine(folder,"Duplicates",month);why="Duplicates – stejné jako "+twin; }
                plan.Add(new TidyMove { From=file.FullName,To=FreeName(targetDir,file.Name,taken),Why=why });
            }
        }
        return plan;
    }
    // Same content as a file that stays (or is already sorted): "Smlouva (1).pdf" next to "Smlouva.pdf". Compared by size, then hash.
    static string FindTwin(FileInfo file,string folder,string targetDir,List<TidyMove> plan) {
        var m=System.Text.RegularExpressions.Regex.Match(Path.GetFileNameWithoutExtension(file.Name),@"^(.*?)\s*\(\d+\)$");
        if(!m.Success) return null;
        string original=m.Groups[1].Value+file.Extension;
        foreach(string candidate in new[]{Path.Combine(folder,original),Path.Combine(targetDir,original)}) {
            try {
                var other=new FileInfo(candidate);
                if(other.Exists && other.Length==file.Length && SameContent(other.FullName,file.FullName)) return original;
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
        return null;
    }
    static bool SameContent(string a,string b) {
        using(var sha=SHA256.Create()) {
            byte[] x,y;
            using(var s=File.OpenRead(a)) x=sha.ComputeHash(s);
            using(var s=File.OpenRead(b)) y=sha.ComputeHash(s);
            return x.SequenceEqual(y);
        }
    }
    static string FreeName(string dir,string name,HashSet<string> taken) {
        string path=Path.Combine(dir,name);
        string stem=Path.GetFileNameWithoutExtension(name),ext=Path.GetExtension(name);
        for(int i=1;File.Exists(path) || Directory.Exists(path) || taken.Contains(path);i++) path=Path.Combine(dir,stem+" ("+i+")"+ext);
        taken.Add(path);
        return path;
    }

    // Moves and writes the log (one line per move: from TAB to) – the log is what "Vrátit poslední úklid" plays backwards.
    int RunTidy(IEnumerable<TidyMove> moves,out int skipped) {
        skipped=0;
        var done=new List<string>();
        foreach(var move in moves.Where(x => x.On)) {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(move.To));
                File.Move(move.From,move.To);
                done.Add(move.From+"\t"+move.To);
            } catch(IOException) { skipped++; } catch(UnauthorizedAccessException) { skipped++; }
        }
        if(done.Count>0) try {
            Directory.CreateDirectory(tidyLogDir);
            File.WriteAllLines(Path.Combine(tidyLogDir,DateTime.Now.ToString("yyyy-MM-dd_HHmmss")+".tsv"),done);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return done.Count;
    }
    string LastTidyLog() {
        try { return Directory.Exists(tidyLogDir)?Directory.GetFiles(tidyLogDir,"*.tsv").OrderBy(f => f).LastOrDefault():null; }
        catch(IOException) { return null; } catch(UnauthorizedAccessException) { return null; }
    }
    string UndoTidy() {
        string log=LastTidyLog();
        if(log==null) return "Není co vracet.";
        int back=0,stuck=0;
        foreach(string line in File.ReadAllLines(log).Reverse()) {
            string[] parts=line.Split('\t');
            if(parts.Length!=2) continue;
            try {
                if(File.Exists(parts[1]) && !File.Exists(parts[0])) { File.Move(parts[1],parts[0]);back++; } else stuck++;
            } catch(IOException) { stuck++; } catch(UnauthorizedAccessException) { stuck++; }
        }
        try { File.Move(log,Path.ChangeExtension(log,".vraceno")); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        RemoveEmptyTidyFolders();
        return "Vráceno "+back+(stuck>0?", "+stuck+" už nešlo (soubor přesunutý jinam nebo na jeho místě je jiný)":"")+".";
    }
    // Only month folders the tidy-up made and that are empty now – never other folders.
    void RemoveEmptyTidyFolders() {
        var rules=LoadTidyRules();
        foreach(string folder in rules.Folders) foreach(string category in rules.Categories) {
            string dir=Path.Combine(folder,category);
            if(!Directory.Exists(dir)) continue;
            try {
                foreach(string month in Directory.GetDirectories(dir)) if(!Directory.EnumerateFileSystemEntries(month).Any()) Directory.Delete(month);
                if(!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
    }

    int TidyMode {
        get {
            try { if(File.Exists(tidyModePath)) { int i=Array.IndexOf(TidyModeNames,File.ReadAllText(tidyModePath).Trim());if(i>=0) return i; } }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
            return 1;
        }
        set { try { File.WriteAllText(tidyModePath,TidyModeNames[value]); } catch(IOException) {} catch(UnauthorizedAccessException) {} }
    }
    void CreateTidyMenu(Forms.ContextMenuStrip menu) {
        var tools=new Forms.ToolStripMenuItem("Nástroje");
        tools.DropDownItems.Add("První nastavení a připojení…",null,delegate { OpenSetup(); });
        tools.DropDownItems.Add(new Forms.ToolStripSeparator());
        tools.DropDownItems.Add("Uklidit plochu…",null,delegate { ShowTidy(); });
        var undo=new Forms.ToolStripMenuItem("Vrátit poslední úklid plochy");
        undo.Click+=delegate { Say(UndoTidy()); };
        tools.DropDownItems.Add(undo);
        var mode=new Forms.ToolStripMenuItem("Úklid plochy sám od sebe");
        tools.DropDownItems.Add(mode);
        string[] labels={"vypnuto","navrhnout (ozve se, když je hromada)","provádět (uklidí sám, jde vrátit)"};
        menu.Opening+=delegate {
            undo.Enabled=LastTidyLog()!=null;
            mode.DropDownItems.Clear();
            for(int i=0;i<labels.Length;i++) {
                int pick=i;
                var item=new Forms.ToolStripMenuItem(labels[i]) { Checked=TidyMode==i };
                item.Click+=delegate { TidyMode=pick;tidyNextNudge=DateTime.MinValue; };
                mode.DropDownItems.Add(item);
            }
        };
        menu.Items.Add(tools);
        // Checked every 20 minutes, quietly; "navrhnout" speaks at most once in 4 hours.
        tidyTimer=new DispatcherTimer { Interval=TimeSpan.FromMinutes(20) };
        tidyTimer.Tick+=delegate { TidyCheck(); };
        tidyTimer.Start();
    }
    void TidyCheck() {
        int mode=TidyMode;
        if(mode==0 || sessionLocked || DateTime.Now<tidyNextNudge) return;
        var rules=LoadTidyRules();
        var plan=PlanTidy(rules);
        if(plan.Count<rules.NudgeFrom) return;
        tidyNextNudge=DateTime.Now.AddHours(4);
        if(mode==2) {
            int skipped,moved=RunTidy(plan,out skipped);
            SayLong(Rod("Uklidila","Uklidil")+" jsem "+moved+" souborů z plochy. Vrátit: pravý klik → Nastavení a nástroje → Nástroje → Vrátit poslední úklid.");
        } else SayLong("Na ploše a ve Stažených je "+plan.Count+" souborů k úklidu. Pravý klik → Nastavení a nástroje → Nástroje → Uklidit plochu.");
    }
    void SayLong(string text) { text=T(text);bubble.Content=text;bubble.IsOpen=true;bubbleUntil=Now+9; }

    void ShowTidy() {
        var rules=LoadTidyRules();
        var plan=PlanTidy(rules);
        var dialog=new Window { Title="Abyssa · Úklid plochy",Width=760,Height=560,MinWidth=420,MinHeight=300,WindowStartupLocation=WindowStartupLocation.CenterScreen };
        var panel=new DockPanel { Margin=new Thickness(14) };
        dialog.Content=panel;
        var heading=new TextBlock { TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8),
            Text=plan.Count==0?"Není co uklízet. (Soubory mladší než "+rules.FreshDays+" dní a složky zůstávají, kde jsou.)":
                "Přesune se "+plan.Count+" souborů z: "+string.Join(", ",rules.Folders.Select(Path.GetFileName))+". Složky zůstanou celé, soubory mladší než "+
                rules.FreshDays+" dní zůstanou. Odškrtni, co má zůstat. Celý úklid jde vrátit." };
        DockPanel.SetDock(heading,Dock.Top);panel.Children.Add(heading);
        var buttons=new WrapPanel { Margin=new Thickness(0,10,0,0) };
        DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
        Func<string,Button> button=text => { var b=new Button { Content=text,Padding=new Thickness(10,4,10,4),Margin=new Thickness(0,0,8,0) };buttons.Children.Add(b);return b; };
        var go=button("Uklidit");go.IsEnabled=plan.Count>0;
        var undo=button("Vrátit poslední úklid");undo.IsEnabled=LastTidyLog()!=null;
        var edit=button("Upravit pravidla…");
        var close=button("Zavřít");close.IsCancel=true;
        var list=new StackPanel();
        foreach(var group in plan.GroupBy(x => Path.GetDirectoryName(x.From))) {
            list.Children.Add(new TextBlock { Text=group.Key,FontWeight=FontWeights.Bold,Margin=new Thickness(0,6,0,2) });
            foreach(var move in group) {
                var m=move;
                var box=new CheckBox { IsChecked=true,Margin=new Thickness(4,1,0,1),ToolTip=move.To,
                    Content=Path.GetFileName(move.From)+"  →  "+move.Why+(Path.GetFileName(move.To)!=Path.GetFileName(move.From)?" (jako "+Path.GetFileName(move.To)+")":"") };
                box.Checked+=delegate { m.On=true; };box.Unchecked+=delegate { m.On=false; };
                list.Children.Add(box);
            }
        }
        panel.Children.Add(new ScrollViewer { Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        go.Click+=delegate {
            int skipped,moved=RunTidy(plan,out skipped);
            dialog.Close();
            SayLong("Uklizeno "+moved+" souborů"+(skipped>0?", "+skipped+" nešlo přesunout (asi otevřené)":"")+". Vrátit jde v Nástrojích.");
        };
        undo.Click+=delegate { string text=UndoTidy();dialog.Close();SayLong(text); };
        edit.Click+=delegate { try { Process.Start("notepad.exe","\""+tidyRulesPath+"\""); } catch(System.ComponentModel.Win32Exception) {} };
        dialog.Show();dialog.Activate();
    }
}
