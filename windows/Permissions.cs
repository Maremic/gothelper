using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Povolení Clauda (rozhodnutí 7. 12. 2026, návrh „Správa pravidel Povolit vždy“): jedno okno, kde je vidět,
//  • co je povolené natrvalo – pravidla „Povolit vždy“ ze všech míst, kam je Claude Code zapisuje (účet, projekty);
//    jde je odebrat po jednom nebo hromadně ta jednorázová (konkrétní příkaz bez *, jen zabírají místo a někdy nesou heslo),
//  • u čeho se Claude ptá vždycky („vždy se ptát“: force push, reset --hard, stash, rm -rf, cache flush, DROP…) – zapnout/vypnout,
//    vzory upravit v Notepadu (vzdy-se-ptat.txt, založí ho konektor),
//  • hlídač zaseknutí a smyček (Health.cs) – zapnout/vypnout, limity v Notepadu (hlidac.txt),
//  • posledních 40 rozhodnutí o povolení (povoleni-zaznam.tsv: karta, terminál, vypršení, co přidalo Povolit vždy, co se odebralo).
// Pravidla čte a mění konektor v Linuxu (connect.py perms list / perms remove); před každou změnou souboru udělá zálohu
// <soubor>.abyssa-zaloha. Okno samo nic nepovoluje.
partial class Abyssa {
    static readonly string settingsDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper");
    static readonly string askRulesPath=Path.Combine(settingsDir,"vzdy-se-ptat.txt");
    static readonly string permLogPath=Path.Combine(settingsDir,"povoleni-zaznam.tsv");
    Window permWindow;
    StackPanel permRules;

    void CreatePermissionsMenu(Forms.ContextMenuStrip menu) {
        menu.Items.Add("Povolení Clauda a hlídač…",null,delegate { ShowPermissions(); });
    }

    void ShowPermissions() {
        if(permWindow!=null) { permWindow.Activate();return; }
        var dialog=new Window { Title="Abyssa · Povolení Clauda a hlídač",Width=780,Height=720,MinWidth=460,MinHeight=360,
            WindowStartupLocation=WindowStartupLocation.CenterScreen };
        permWindow=dialog;
        dialog.Closed+=delegate { permWindow=null; };
        var list=new StackPanel { Margin=new Thickness(14) };
        dialog.Content=new ScrollViewer { Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        Func<string,TextBlock> heading=text => new TextBlock { Text=text,FontSize=16,FontWeight=FontWeights.Bold,Margin=new Thickness(0,12,0,4) };
        Func<string,TextBlock> note=text => new TextBlock { Text=text,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.DimGray,Margin=new Thickness(0,0,0,4) };
        Func<Panel,string,Action,Button> button=(panel,text,act) => {
            var b=new Button { Content=text,Padding=new Thickness(9,2,9,2),Margin=new Thickness(0,2,6,2) };
            b.Click+=delegate { act(); };panel.Children.Add(b);return b;
        };

        // ---- vždy se ptát ----
        list.Children.Add(heading("Vždy se ptát"));
        list.Children.Add(note("U těchhle příkazů se Claude zeptá pokaždé – i v auto mode a i když jsi dřív klikl „Povolit vždy“. Na kartě pak „Povolit vždy“ chybí."));
        var askState=new TextBlock { TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4) };
        list.Children.Add(askState);
        var askButtons=new WrapPanel();list.Children.Add(askButtons);
        Button askToggle=null;
        Action showAsk=delegate {
            var rules=ReadAskRules();
            bool on=rules!=null && AskRulesOn();
            askState.Text=rules==null?"Soubor se vzory zatím není – založí ho konektor při prvním příkazu Clauda (po connect.py install --global).":
                (on?"Zapnuto: ":"Vypnuto. Vzory: ")+string.Join(" · ",rules);
            askToggle.Content=on?"Vypnout":"Zapnout";askToggle.IsEnabled=rules!=null;
        };
        askToggle=button(askButtons,"…",delegate { SetAskRulesOn(!AskRulesOn());showAsk(); });
        button(askButtons,"Upravit vzory…",delegate { Notepad(askRulesPath); });
        showAsk();

        // ---- hlídač ----
        list.Children.Add(heading("Hlídač zaseknutí a smyček"));
        list.Children.Add(note("Session, která se tváří, že pracuje, ale dlouho neudělala krok (⏳), nebo kde stejný příkaz pořád selhává (🔁), se ukáže na svitku a v pultu. Claude o smyčce dostane hlášku sám."));
        var healthState=new TextBlock { Margin=new Thickness(0,0,0,4) };list.Children.Add(healthState);
        var healthButtons=new WrapPanel();list.Children.Add(healthButtons);
        Button healthToggle=null;
        Action showHealth=delegate {
            healthSettingsTime=DateTime.MinValue;ReadHealthSettings();
            healthState.Text=healthOff?"Vypnuto.":"Zapnuto: stojí po "+healthStall+" min bez kroku ("+healthCommand+" min, když běží příkaz); smyčka podle hlidac.txt.";
            healthToggle.Content=healthOff?"Zapnout":"Vypnout";
        };
        healthToggle=button(healthButtons,"…",delegate { SetHealthOff(!healthOff);showHealth(); });
        button(healthButtons,"Upravit limity…",delegate { OpenHealthSettings(); });
        showHealth();

        // ---- pravidla ----
        list.Children.Add(heading("Povoleno natrvalo („Povolit vždy“)"));
        list.Children.Add(note("Pravidla ze všech míst, kam je Claude Code zapisuje. „Jednorázová“ = jeden konkrétní příkaz bez *: vznikla kliknutím u příkazu, který se nejspíš nezopakuje. Před každou změnou se soubor zálohuje (.abyssa-zaloha)."));
        permRules=new StackPanel();list.Children.Add(permRules);

        // ---- záznam ----
        list.Children.Add(heading("Poslední rozhodnutí"));
        var log=new TextBox { IsReadOnly=true,TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas"),FontSize=11.5,BorderThickness=new Thickness(0),
            Background=new SolidColorBrush(Color.FromRgb(0xF4,0xF4,0xF4)),Padding=new Thickness(6) };
        log.Text=PermLog();
        list.Children.Add(log);

        dialog.Show();
        LoadPermRules();
    }

    void Notepad(string path) {
        if(!File.Exists(path)) { Say("Soubor zatím není: "+Path.GetFileName(path));return; }
        try { Process.Start("notepad.exe","\""+path+"\""); } catch(System.ComponentModel.Win32Exception ex) { Say("Notepad nejde otevřít: "+ex.Message); }
    }

    // vzdy-se-ptat.txt: „režim = ptát | vypnuto“ + „popis = vzor“. null = soubor ještě není.
    List<string> ReadAskRules() {
        try {
            if(!File.Exists(askRulesPath)) return null;
            return File.ReadAllLines(askRulesPath).Where(l => l.Trim().Length>0 && !l.TrimStart().StartsWith("#") && l.Contains(" = "))
                .Select(l => l.Substring(0,l.IndexOf(" = ")).Trim()).Where(n => n!="režim" && n!="rezim").ToList();
        } catch(IOException) { return null; } catch(UnauthorizedAccessException) { return null; }
    }
    bool AskRulesOn() {
        try {
            var mode=File.ReadAllLines(askRulesPath).FirstOrDefault(l => Regex.IsMatch(l,@"^\s*re[žz]im\s*="));
            return mode==null || Regex.IsMatch(mode,@"=\s*pt[áa]t\s*$");
        } catch(IOException) { return false; } catch(UnauthorizedAccessException) { return false; }
    }
    void SetAskRulesOn(bool on) {
        try {
            var lines=File.ReadAllLines(askRulesPath).ToList();
            int i=lines.FindIndex(l => Regex.IsMatch(l,@"^\s*re[žz]im\s*="));
            string line="režim = "+(on?"ptát":"vypnuto");
            if(i>=0) lines[i]=line;else lines.Insert(0,line);
            File.WriteAllLines(askRulesPath,lines,new UTF8Encoding(false));
        } catch(IOException ex) { Say("Nepodařilo se uložit: "+ex.Message); } catch(UnauthorizedAccessException ex) { Say("Nepodařilo se uložit: "+ex.Message); }
    }
    void SetHealthOff(bool off) {
        try {
            ReadHealthSettings();
            var lines=File.ReadAllLines(healthPath).Where(l => !l.Split('#')[0].Trim().Equals("vypnuto",StringComparison.OrdinalIgnoreCase)).ToList();
            if(off) lines.Add("vypnuto");
            File.WriteAllLines(healthPath,lines,new UTF8Encoding(false));
            nextHealth=0;
        } catch(IOException ex) { Say("Nepodařilo se uložit: "+ex.Message); } catch(UnauthorizedAccessException ex) { Say("Nepodařilo se uložit: "+ex.Message); }
    }
    string PermLog() {
        try {
            if(!File.Exists(permLogPath)) return "Zatím žádné rozhodnutí.";
            return string.Join("\n",File.ReadAllLines(permLogPath,Encoding.UTF8).Reverse().Take(40).Select(l => {
                var p=l.Split('\t');
                return p.Length<5?l:p[0].Substring(5)+"  "+p[3]+"  · "+p[1]+" · "+p[2]+(p[4].Length>0?"\n      → "+p[4]:"");
            }));
        } catch(IOException) { return "Záznam nejde přečíst."; }
    }

    // ---- pravidla z konektoru (wsl → connect.py perms …) ----
    sealed class PermRule { public string File,Label,Kind,Rule; }
    void RunPerms(string args,Action<List<string>,string> done) { RunConnector("perms "+args,done); }
    // connect.py v Linuxu na pozadí; výstup po řádcích (null + chyba, když selže). Volá i Přehled dne (day-backfill).
    void RunConnector(string args,Action<List<string>,string> done) {
        string distro=RouteDistro();
        if(!SafeArg(distro,"^[A-Za-z0-9._-]+$")) { done(null,"Nevím, ve kterém Linuxu (WSL) běží Claude – spusť nejdřív aspoň jednu session.");return; }
        var dispatcher=Application.Current.Dispatcher;
        new Thread(delegate() {
            List<string> lines=null;string error=null;
            try {
                var info=new ProcessStartInfo("wsl.exe","-d "+distro+" -- bash -lc \"python3 ~/.gothelper/connect.py "+args+"\"") {
                    UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8 };
                using(var p=Process.Start(info)) {
                    var stderr=p.StandardError.ReadToEndAsync();
                    string text=p.StandardOutput.ReadToEnd();
                    p.WaitForExit(30000);
                    if(p.ExitCode!=0) error=(stderr.Result.Trim().Length>0?stderr.Result.Trim():"konektor skončil chybou")+
                        " (je nainstalovaná nová verze konektoru? connect.py install --global)";
                    else lines=text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length>0).ToList();
                }
            } catch(Exception ex) { error=ex.Message; }
            dispatcher.BeginInvoke(new Action(delegate { done(lines,error); }));
        }) { IsBackground=true }.Start();
    }
    void LoadPermRules() {
        if(permRules==null) return;
        permRules.Children.Clear();
        permRules.Children.Add(new TextBlock { Text=T("Načítám pravidla…"),Foreground=Brushes.DimGray });
        RunPerms("list",delegate(List<string> lines,string error) {
            if(permWindow==null) return;
            permRules.Children.Clear();
            if(error!=null) { permRules.Children.Add(new TextBlock { Text=error,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Firebrick });return; }
            var rules=lines.Select(l => l.Split('\t')).Where(p => p.Length==4).Select(p => new PermRule { File=p[0],Label=p[1],Kind=p[2],Rule=p[3] }).ToList();
            if(rules.Count==0) { permRules.Children.Add(new TextBlock { Text=T("Žádná pravidla – Claude se ptá na všechno, co nepovoluje režim.") });return; }
            foreach(var file in rules.GroupBy(r => r.File)) permRules.Children.Add(PermFileView(file.Key,file.ToList()));
        });
    }
    static string B64(string text) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(text)); }
    static bool OneOff(PermRule r) { return r.Kind=="allow" && r.Rule.StartsWith("Bash(") && !r.Rule.Contains("*"); }
    static readonly Regex secretLike=new Regex(@"(-p\S{4,}|password=|passwd|token=|api[_-]?key|secret)",RegexOptions.IgnoreCase);

    UIElement PermFileView(string file,List<PermRule> rules) {
        int oneOff=rules.Count(OneOff),secrets=rules.Count(r => secretLike.IsMatch(r.Rule));
        var body=new StackPanel();
        var head=new WrapPanel();
        head.Children.Add(new TextBlock { Text=rules[0].Label+" · "+rules.Count+" pravidel"+(oneOff>0?", z toho "+oneOff+" jednorázových":"")+
            (secrets>0?" · ⚠ "+secrets+" s heslem nebo klíčem":""),FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0) });
        if(oneOff>0) {
            Button prune=null;DateTime armed=DateTime.MinValue;
            prune=new Button { Content="Odebrat jednorázová ("+oneOff+")",Padding=new Thickness(8,1,8,1) };
            prune.Click+=delegate {
                if(DateTime.Now-armed>TimeSpan.FromSeconds(4)) { armed=DateTime.Now;prune.Content="Opravdu odebrat "+oneOff+"?";return; }
                prune.IsEnabled=false;
                RunPerms("remove "+B64(file)+" allow "+B64("*jednorazove*"),PermChanged);
            };
            head.Children.Add(prune);
        }
        body.Children.Add(head);
        body.Children.Add(new TextBlock { Text=file,FontSize=11,Foreground=Brushes.Gray,Margin=new Thickness(0,0,0,2) });
        var items=new StackPanel();
        foreach(var r in rules.OrderBy(r => r.Kind).ThenBy(r => OneOff(r)).ThenBy(r => r.Rule)) {
            var rule=r;
            var line=new DockPanel { Margin=new Thickness(0,1,0,1) };
            var remove=new Button { Content="Odebrat",Padding=new Thickness(6,0,6,0),Margin=new Thickness(6,0,0,0),FontSize=11 };
            DockPanel.SetDock(remove,Dock.Right);line.Children.Add(remove);
            string kind=rule.Kind=="allow"?"povoleno":rule.Kind=="deny"?"zakázáno":"ptát se";
            string shown=rule.Rule.Length>140?rule.Rule.Substring(0,140)+"…":rule.Rule;
            line.Children.Add(new TextBlock { Text=kind+"  "+(secretLike.IsMatch(rule.Rule)?"⚠ ":"")+shown,ToolTip=rule.Rule,FontFamily=new FontFamily("Consolas"),FontSize=11.5,
                TextTrimming=TextTrimming.CharacterEllipsis,Foreground=rule.Kind=="deny"?Brushes.Firebrick:OneOff(rule)?Brushes.Gray:Brushes.Black });
            remove.Click+=delegate { remove.IsEnabled=false;RunPerms("remove "+B64(rule.File)+" "+rule.Kind+" "+B64(rule.Rule),PermChanged); };
            items.Children.Add(line);
        }
        body.Children.Add(new Expander { Header="Ukázat pravidla",Content=items,IsExpanded=rules.Count<=12 });
        return new Border { Child=body,BorderBrush=Brushes.LightGray,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(4),
            Padding=new Thickness(8,6,8,6),Margin=new Thickness(0,0,0,8) };
    }
    void PermChanged(List<string> lines,string error) {
        if(error!=null) Say("Pravidlo se nepodařilo odebrat: "+error);
        LoadPermRules();
    }
}
