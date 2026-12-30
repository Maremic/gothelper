using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

// Kde se otevře nová session a jestli opravdu naběhla (docs/plan-verejne-bety.md, GH-01 a GH-02). Společné pro menu i pult.
//  • Výběr cíle (PickTarget): složka a distribuce WSL (= který Linux v počítači). Když to není jasné, NIC se neotevře a úkol počká na kartě.
//    Dřív pult při neznámé cestě tiše vzal první známou složku a při stejné cestě ve dvou distribucích první běžící: úkol mohl
//    skončit v cizím projektu.
//  • Kontrola před otevřením (CheckTarget): složka existuje, claude se dá spustit, je tam konektor a Python pro něj.
//  • Potvrzení startu (Launch): otevřený terminál ještě neznamená běžícího Clauda. Zadání leží v mostu jako begin-<id>.txt,
//    connect.py begin ho přejmenuje na starting-<id>.txt a hook začátku session ho smaže. Dokud jeden ze souborů je, session se neozvala.
// Test: tests/spusteni_check.py. Překlady: lang/en/route.txt.
partial class Abyssa {
    internal sealed class LaunchTarget {
        public string Distro="",Cwd="",Problem="";            // Problem: "" = jasné, slozka, distribuce (víc možností), wsl (žádná), prostredi
        public List<string> Choices=new List<string>();       // u „distribuce“: co jde vybrat, tvar Debian:/home/x
    }
    // Cíl se zapisuje „/home/x“, nebo „Debian:/home/x“, když stejná cesta existuje ve víc distribucích. Aspoň dva znaky, ať to není disk C:.
    const string TargetPattern="\\A(?:([A-Za-z0-9._-]{2,}):)?(/[^\\x00-\\x1f\\\\\"';&|`$<>]*)\\z";
    static string CleanCwd(string cwd) { string clean=(cwd??"").TrimEnd('/');return clean.Length==0?"/":clean; }

    // known = „distribuce<TAB>složka“ běžících a naposledy použitých, preferred = distribuce zvolená v nastavení připojení,
    // installed = distribuce v počítači, wsl = v nastavení je zvolené WSL (ne Docker nebo Windows).
    internal static LaunchTarget PickTarget(string text,IEnumerable<string> known,string preferred,IEnumerable<string> installed,bool wsl) {
        var target=new LaunchTarget();
        var match=System.Text.RegularExpressions.Regex.Match((text??"").Trim(),TargetPattern);
        if(!match.Success) { target.Problem="slozka";return target; }
        target.Cwd=CleanCwd(match.Groups[2].Value);
        if(match.Groups[1].Success) { target.Distro=match.Groups[1].Value;return target; }
        var pairs=known.Select(l => l.Split('\t')).Where(p => p.Length>1 && p[0].Length>0).ToList();
        var distros=pairs.Where(p => CleanCwd(p[1])==target.Cwd).Select(p => p[0]).Distinct().ToList();
        if(distros.Count==0) {
            // Neznámá složka: z Dockeru ani z Windows se do WSL nepřechází potichu.
            if(!wsl) { target.Problem="prostredi";return target; }
            if(!string.IsNullOrEmpty(preferred)) distros.Add(preferred);
            else distros=pairs.Select(p => p[0]).Distinct().ToList();
            if(distros.Count==0) distros=installed.ToList();
        }
        if(distros.Count==1) target.Distro=distros[0];
        else if(distros.Count==0) target.Problem="wsl";
        else { target.Problem="distribuce";target.Choices=distros.Select(d => d+":"+target.Cwd).ToList(); }
        return target;
    }
    // Popis cíle do nabídky a na kartu: distribuce jen tam, kde by se jinak dvě složky pletly.
    internal static string TargetLabel(string distro,string cwd,IEnumerable<string> known) {
        if(string.IsNullOrEmpty(cwd) || string.IsNullOrEmpty(distro)) return cwd??"";
        return known.Select(l => l.Split('\t')).Any(p => p.Length>1 && p[0].Length>0 && p[0]!=distro && CleanCwd(p[1])==CleanCwd(cwd))?distro+":"+cwd:cwd;
    }
    List<string> KnownFolders() {
        return sessions.Values.Where(i => !string.IsNullOrEmpty(i.Distro) && !string.IsNullOrEmpty(i.Cwd)).Select(i => i.Distro+"\t"+i.Cwd)
            .Concat(RecentFolders()).Distinct().ToList();
    }
    LaunchTarget TargetOf(string folder) {
        string environment=ReadSetting(SetupFile("claude-prostredi")),preferred=ReadSetting(SetupFile("claude-wsl"));
        return PickTarget(folder,KnownFolders(),ClaudeDiscovery.ValidName(preferred)?preferred:"",WslDistros(),environment!="1" && environment!="2");
    }
    static string TargetProblem(LaunchTarget t) {
        if(t.Problem=="slozka") return T("Vyber složku projektu (cesta v Linuxu, třeba /home/…).");
        if(t.Problem=="distribuce") return T("Nevím, ve kterém Linuxu složku otevřít. Do pole Složka napiš: {0}",string.Join(T(" nebo "),t.Choices));
        if(t.Problem=="wsl") return T("V počítači není Linux (WSL), bez něj session z pultu neotevřu. Nainstaluješ ho v prvním nastavení a připojení.");
        if(t.Problem=="prostredi") return T("V nastavení máš Clauda v Dockeru nebo přímo ve Windows. Odsud umím otevřít jen WSL: vyber projekt z Linuxu, nebo změň nastavení připojení.");
        return "";
    }

    // Skript kontroly; kód říká, co chybí. Složka se zkouší přes cd: wsl.exe --cd neexistující složku jen ohlásí a skončí úspěchem v „/“.
    internal static string CheckScript(string cwd) {
        return "cd '"+cwd+"' 2>/dev/null || exit 44; "+ClaudeDiscovery.FindCli+ClaudeDiscovery.RunCli+
            "case $s in neni) exit 42;; rozbity|pada) exit 45;; esac; "+
            "printenv WSL_DISTRO_NAME; test -f ~/.gothelper/connect.py || exit 43; command -v python3 >/dev/null || exit 46";
    }
    // Ověří cíl na pozadí (nejdéle 15 s) a na vlákně okna zavolá done(problém nebo null, distribuce, je tam konektor).
    void CheckTarget(string distro,string cwd,Action<string,string,bool> done) {
        var ui=Application.Current.Dispatcher;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate {
            string problem=null;bool connector=false;
            try {
                using(var p=Process.Start(new ProcessStartInfo("wsl.exe",(distro.Length==0?"":"-d "+distro+" ")+"-e bash -lc \""+CheckScript(cwd)+"\"") {
                    CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true })) {
                    p.BeginErrorReadLine();
                    var output=p.StandardOutput.ReadToEndAsync();
                    if(!p.WaitForExit(15000)) {
                        try { p.Kill(); } catch(InvalidOperationException) {}
                        problem=T("WSL do 15 sekund neodpovědělo. Ověř distribuci pomocí wsl -l -v.");
                    } else if(p.ExitCode==42) problem=T("Bash ve WSL nenašel claude. Ověř PATH pro bash -lc. Pokud běží jen v Dockeru, otevři ho v kontejneru.");
                    else if(p.ExitCode==45) problem=T("Claude Code je ve WSL nainstalovaný, ale nejde spustit. Zkus v terminálu claude --version, případně ho nainstaluj znovu.");
                    else if(p.ExitCode==46) problem=T("Ve WSL chybí Python 3, bez něj konektor Abyssy session neotevře. V Ubuntu ho nainstaluje sudo apt install python3.");
                    else if(p.ExitCode==44) problem=T("Složka {0} v Linuxu není. Zkontroluj cestu.",cwd);
                    else if(p.ExitCode!=0 && p.ExitCode!=43 || !output.Wait(1000)) problem=T("WSL ({0}) se nepodařilo otevřít. Ověř distribuci pomocí wsl -l -v.",distro.Length==0?T("výchozí"):distro);
                    else {
                        connector=p.ExitCode==0;
                        if(distro.Length==0) distro=output.Result.Trim().Split('\n').Last().Trim();
                        if(!SafeArg(distro,@"\A[A-Za-z0-9._-]+\z")) problem=T("Neznám výchozí distribuci. Vyber projekt přímo přes Linux v Průzkumníku.");
                    }
                }
            } catch(Exception ex) { problem=T("Kontrola WSL selhala. {0}",ex.Message); }
            ui.BeginInvoke(new Action(delegate { done(problem,distro,connector); }));
        });
    }

    // ---- potvrzení startu ----
    sealed class Launch {
        public string Id,Title,Folder,Prompt,Account,Problem="";   // Folder = cíl, jak ho píše karta; Problem = proč to nešlo ani otevřít
        public DateTime Started=DateTime.UtcNow;
        public string Shown="";
        public Border View;
    }
    readonly List<Launch> launches=new List<Launch>();

    // Co s čekajícím startem. waiting = zadání ještě nikdo nevzal, starting = konektor ho předal Claudovi, ale session se neohlásila.
    internal static string LaunchStep(bool waiting,bool starting,double seconds) {
        if(!waiting && !starting) return "hotovo";
        return seconds<15?"otevira":seconds<60?"pomalu":waiting?"terminal":"claude";
    }
    string LaunchFile(string kind,string id) { return Path.Combine(bridgeDir,kind+"-"+id+".txt"); }

    // Otevře ověřený cíl a hlídá, než se session ozve. Prázdné zadání = jen nový Claude z menu.
    bool StartLaunch(string distro,string cwd,string title,string prompt,string account) {
        string id=Guid.NewGuid().ToString("N").Substring(0,12);
        try {
            // Nedokončené starty z dřívějška (Abyssa mezitím skončila): po dni pryč.
            foreach(string old in Directory.GetFiles(bridgeDir,"starting-*.txt").Where(f => DateTime.UtcNow-File.GetLastWriteTimeUtc(f)>TimeSpan.FromDays(1))) File.Delete(old);
            File.WriteAllText(LaunchFile("begin",id),prompt,new UTF8Encoding(false));
        } catch(IOException ex) { PultSay(T("Zadání se nepodařilo předat: {0}",ex.Message));return false; }
        catch(UnauthorizedAccessException ex) { PultSay(T("Zadání se nepodařilo předat: {0}",ex.Message));return false; }
        launches.Add(new Launch { Id=id,Title=title,Folder=TargetLabel(distro,cwd,KnownFolders()),Prompt=prompt,Account=account });
        RememberFolder(distro,cwd);
        OpenClaude(distro,cwd,title,null,id,account:account);
        LaunchTick();
        return true;
    }
    // Terminál se vůbec neotevřel (chybí Windows Terminal): nečekat minutu.
    void LaunchFailed(string command,string problem) {
        foreach(var l in launches.Where(l => command.Contains(l.Id))) l.Problem=problem;
        LaunchTick();
    }
    // Každou vteřinu z TransitTick.
    void LaunchTick() {
        foreach(var l in launches.ToList()) {
            string step=l.Problem.Length>0?"okno":
                LaunchStep(File.Exists(LaunchFile("begin",l.Id)),File.Exists(LaunchFile("starting",l.Id)),(DateTime.UtcNow-l.Started).TotalSeconds);
            if(step=="hotovo") { LaunchRemove(l,false);continue; }
            if(step!=l.Shown) {
                bool failed=step!="otevira" && step!="pomalu";
                l.Shown=step;
                if(l.View!=null) { routeList.Children.Remove(l.View);l.View=null; }
                if(failed && !PultOpen) Say(LaunchText(l));
            }
            if(l.View==null && routeList!=null) { l.View=LaunchView(l);routeList.Children.Insert(0,l.View); }
        }
    }
    static string LaunchText(Launch l) {
        string name="„"+l.Title+"“: ";
        if(l.Shown=="otevira") return name+T("otevírá se nová session");
        if(l.Shown=="pomalu") return name+T("otevírá se nová session")+" – "+T("trvá to déle než obvykle");
        if(l.Shown=="okno") return name+l.Problem;
        if(l.Shown=="terminal") return name+T("terminál se neozval a zadání si nikdo nevzal. Můžeš ho vrátit na kartu a zkusit to znovu.");
        return name+T("Claude se spustil, ale neohlásil se. Podívej se do jeho terminálu: nejspíš čeká na přihlášení nebo potvrzení složky, nebo skončil s chybou. V projektu bez připojeného konektoru se neohlásí nikdy.");
    }
    Border LaunchView(Launch l) {
        bool waiting=l.Shown=="otevira" || l.Shown=="pomalu";
        var body=new StackPanel();
        body.Children.Add(WaitBadge(() => LaunchText(l),l.Started,Brushes.Ivory,!waiting,12.5,1.35,520));
        var row=new WrapPanel { Margin=new Thickness(0,4,0,0) };
        Action<string,string,Action> button=(text,tip,act) => {
            var b=new Button { Content=text,ToolTip=tip,Padding=new Thickness(7,2,7,2),Margin=new Thickness(0,0,6,2),Cursor=Cursors.Hand,Foreground=Brushes.Ivory,
                BorderBrush=PultRim,Background=Tone("pult-tlacitko"),FontSize=12 };
            b.Click+=delegate { act(); };row.Children.Add(b);
        };
        if(!waiting) {
            if(l.Prompt.Length>0) button(T("Vrátit zadání na kartu"),l.Shown=="claude"?T("Nejdřív zavři terminál, který se otevřel. Jinak by na úkolu dělaly dvě session."):null,
                delegate { LaunchRemove(l,true);RouteCardBack(l.Folder,l.Title,l.Prompt,l.Account,T("zkontroluj složku a účet a zkus to znovu.")); });
            button(T("Nastavení připojení"),null,delegate { OpenSetup(); });
            button(T("Skrýt"),T("Přestane hlídat start. Terminál nechá být."),delegate { LaunchRemove(l,true); });
            body.Children.Add(row);
        }
        return new Border { Child=body,Padding=new Thickness(6,4,6,6),Margin=new Thickness(0,0,0,6),Background=PultCard,CornerRadius=new CornerRadius(4),
            BorderBrush=Tone(waiting?"stav-otazka":"riziko-nebezpeci"),BorderThickness=new Thickness(3,0,0,0) };
    }
    // forget = už nečekat: soubory pryč, ať opožděný terminál nedostane zadání, které se mezitím vrátilo na kartu.
    void LaunchRemove(Launch l,bool forget) {
        launches.Remove(l);
        if(l.View!=null) routeList.Children.Remove(l.View);
        if(!forget) return;
        foreach(string kind in new[]{ "begin","starting" })
            try { File.Delete(LaunchFile(kind,l.Id)); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
}
