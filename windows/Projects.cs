using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

// Ke kterému projektu session patří (uživatel 15. 12. 2026: „rozdělení na svitkách podle toho, ke kterému projektu patří,
// jestli Web, nebo Gothelper“). Na svitku i kartě je vosková pečeť v barvě projektu s jeho písmenem; ve velínu je nad
// svitky řádek projektů: legenda, počty a filtr (klik = jen tenhle projekt, druhý klik = zase všechny).
//
// Projekt se pozná sám podle složky, kam session naposledy zapisovala (jinak kde začala) – session spuštěná v gothelp, která
// pracuje v ~/web, je tedy Web. Bere se první složka v domovském adresáři a pracovní kopie „wt-gothelp-cokoli“ patří ke „gothelp“.
// Název, písmeno a barvu jde změnit v %LOCALAPPDATA%\Gothelper\projekty.txt (pravý klik na řádek projektů); co tam není,
// dostane název složky a barvu samo.
partial class Abyssa {
    static readonly string projectsPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","projekty.txt");
    const string ProjectsDefault="# Projekty na svitcích session. Složka v domovském adresáři = Název | písmeno na pečeti | barva | účet Claude\r\n"+
        "# Účet = složka nastavení (např. .claude-firma); nové session projektu se otevřou na něm. Nejsnáz v menu Nový Claude → Účty projektů.\r\n"+
        "# Příklad: muj-web = E-shop | E | #B5622B\r\n# Co tu není, dostane název složky a barvu samo.\r\n";
    sealed class Project { public string Key,Name,Mark;public SolidColorBrush Wax; }
    static readonly string[] projectWaxes={ "#2F7D5B","#A8472F","#5B4B9A","#2E6F96","#96702A","#8C3F6B" };
    readonly Dictionary<string,Project> projects=new Dictionary<string,Project>();
    DateTime projectsStamp;
    double projectsRead=-10;
    string projectFilter;      // klíč projektu, který je ve velínu vybraný (null = všechny)
    WrapPanel projectRow;
    string projectRowShown;

    static string ProjectKey(string path) {
        path=System.Text.RegularExpressions.Regex.Replace(path??"","^[A-Za-z0-9._-]{2,}:/","/");   // „Debian:/home/x“ z karty úkolu (Launch.cs)
        var parts=path.Split(new[]{'/'},StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length<3 || parts[0]!="home") return "";
        var tree=System.Text.RegularExpressions.Regex.Match(parts[2],"^wt-([A-Za-z0-9]+)");
        return tree.Success?tree.Groups[1].Value:parts[2];
    }

    Project ProjectOf(SessionInfo s) {
        if(s==null) return null;
        // Place = „složka|větev|čas;…“, nejnovější zápis první (Sessions.cs SessionWhere).
        string key=(s.Place??"").Split(';').Select(e => ProjectKey(e.Split('|')[0])).FirstOrDefault(k => k.Length>0)??ProjectKey(s.Cwd);
        if(key.Length==0) return null;
        if(Now-projectsRead>2) {
            projectsRead=Now;
            var stamp=File.GetLastWriteTimeUtc(projectsPath);   // chybějící soubor = rok 1601, nic nevyhazuje
            if(stamp!=projectsStamp) { projectsStamp=stamp;projects.Clear();reelSignature=null;projectRowShown=null; }
        }
        Project known;
        if(projects.TryGetValue(key,out known)) return known;
        var parts=SettingTextIn(projectsPath,key,"").Split('|').Select(p => p.Trim()).ToArray();
        string name=parts[0].Length>0?parts[0]:key,mark=parts.Length>1 && parts[1].Length>0?parts[1]:name.Substring(0,1).ToUpperInvariant();
        var wax=parts.Length>2 && parts[2].Length>0?ParseTone(parts[2]):null;
        var brush=new SolidColorBrush(wax ?? ParseTone(projectWaxes[key.Sum(c => (int)c)%projectWaxes.Length]) ?? Colors.Gray);brush.Freeze();
        return projects[key]=new Project { Key=key,Name=name,Mark=mark,Wax=brush };
    }

    // Vosková pečeť: kulatá kapka v barvě projektu, světlejší lem a písmeno.
    FrameworkElement ProjectSeal(Project p,double size) {
        var c=p.Wax.Color;
        Func<double,Color> tone=k => Color.FromRgb((byte)Math.Min(255,c.R*k),(byte)Math.Min(255,c.G*k),(byte)Math.Min(255,c.B*k));
        return new Border { Width=size,Height=size,CornerRadius=new CornerRadius(size/2),Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center,
            Background=new RadialGradientBrush(tone(1.35),tone(.8)) { GradientOrigin=new Point(.35,.3) },BorderBrush=new SolidColorBrush(tone(1.6)),BorderThickness=new Thickness(1.2),
            ToolTip=T("Projekt: {0}",p.Name),Child=new TextBlock { Text=p.Mark,FontFamily=new FontFamily("Palatino Linotype, Georgia"),FontWeight=FontWeights.Bold,FontSize=size*.58,
                Foreground=Brushes.Ivory,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center } };
    }

    // Filtr platí jen ve velínu (tam je vidět, že je zapnutý). Session bez projektu zůstává vždy.
    bool ProjectShown(SessionInfo s) {
        if(projectFilter==null || !QueueInScrolls) return true;
        var p=ProjectOf(s);
        return p==null || p.Key==projectFilter;
    }

    // Řádek projektů v rámu nad kartami. waiting = session, které teď na tebe čekají (❗ u projektu, i když je odfiltrovaný).
    void ProjectRowFrame(HashSet<string> waiting) {
        if(velinQueue==null) return;
        if(projectRow==null) {
            projectRow=new WrapPanel { Margin=new Thickness(0,0,0,4),Background=Brushes.Transparent,
                ToolTip=T("Klik = jen tenhle projekt, druhý klik = všechny. Pravý klik = názvy a barvy projektů.") };
            projectRow.MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e) { e.Handled=true;ProjectsEdit(); };
            ((StackPanel)velinQueue.Parent).Children.Insert(((StackPanel)velinQueue.Parent).Children.IndexOf(velinQueue),projectRow);
            projectRow.Margin=new Thickness(10,7,10,0);
        }
        var groups=ShownSessions().Select(s => new { S=s,P=ProjectOf(s) }).Where(x => x.P!=null).GroupBy(x => x.P.Key).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).ToList();
        if(projectFilter!=null && groups.All(g => g.Key!=projectFilter)) projectFilter=null;   // poslední session projektu skončila
        // Jeden projekt není co rozlišovat.
        bool show=QueueInScrolls && groups.Count>1;
        if(!show) projectFilter=null;
        projectRow.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        string sign=projectFilter+"|"+string.Join("|",groups.Select(g => g.Key+g.Count()+g.Count(x => waiting.Contains(x.S.Key))));
        if(!show || sign==projectRowShown) return;
        projectRowShown=sign;
        projectRow.Children.Clear();
        foreach(var g in groups) {
            var p=g.First().P;string key=p.Key;bool on=projectFilter==key,off=projectFilter!=null && !on;
            int wait=g.Count(x => waiting.Contains(x.S.Key));
            var text=new TextBlock { FontSize=12.5,Foreground=Brushes.Ivory,VerticalAlignment=VerticalAlignment.Center };
            text.Inlines.Add(new Run(p.Name+" ") { FontWeight=FontWeights.SemiBold });text.Inlines.Add(new Run(g.Count().ToString()) { Foreground=PultDim });
            if(wait>0) text.Inlines.Add(new Run("  ❗"+wait) { Foreground=Tone("stav-ceka"),FontWeight=FontWeights.Bold });
            var inner=new StackPanel { Orientation=Orientation.Horizontal };
            inner.Children.Add(ProjectSeal(p,17));inner.Children.Add(text);
            var tab=new Border { Child=inner,Padding=new Thickness(4,2,9,3),Margin=new Thickness(0,0,6,4),CornerRadius=new CornerRadius(11),Cursor=Cursors.Hand,Opacity=off?.5:1,
                Background=on?PultCard:(Brush)Brushes.Transparent,BorderBrush=on?(Brush)Tone("spojnice"):PultRim,BorderThickness=new Thickness(1) };
            tab.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e) {
                e.Handled=true;projectFilter=on?null:key;projectRowShown=null;reelSignature=null;nextReelCheck=0;PultFrame();
            };
            projectRow.Children.Add(tab);
        }
    }

    void ProjectsEdit() {
        try { if(!File.Exists(projectsPath)) File.WriteAllText(projectsPath,ProjectsDefault,new System.Text.UTF8Encoding(true)); }
        catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        MessagesEdit(projectsPath);
    }
}
