using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// Najde Clauda v počítači a řekne, co mu chybí (docs/plan-verejne-bety.md, GH-05). Volá ho stránka připojení (Profile.cs, AddSetupScan);
// část skriptu používá i kontrola před otevřením session (Launch.cs, CheckScript), ať obě místa hledají Clauda stejně.
// Samostatně testovatelné bez spuštění postavy, proto nic nečte ze zbytku Abyssy. Názvy z výpisů nejsou příkazy.
// Test: tests/test_claude_discovery.py. Překlady: lang/en/setup.txt.
internal static class ClaudeDiscovery {
    // Překlad hlášek dodá aplikace (OpenSetup).
    internal static Func<string,string> Translate=s=>s;
    internal sealed class Target {
        internal int Kind;                                    // 0 = WSL, 1 = Docker, 2 = Windows
        internal string Distro="", Container="", Id="", Label;
        internal Probe Found;                                 // co se o prostředí zjistilo (kroky v SetupSteps.cs)
        internal string Python="";                            // jen Windows: ověřený příkaz Pythonu („py -3“, „python“)
        public override string ToString() { return Label; }
    }
    // Co skript zjistil v jednom prostředí.
    internal sealed class Probe {
        internal string Cli="", Path="", Python="", Account="";
        internal bool Usable { get { return Cli=="ok" || Cli=="domov"; } }
    }
    internal const string Pipe="--host npipe:////./pipe/docker_engine ";
    internal const string Socket="--host unix:///var/run/docker.sock ";
    internal const string NoDocker="ABYSSA_BEZ_DOCKERU";

    // ---- skripty pro shell ----
    // Jdou přes wsl.exe -e (s „--“ by $ rozbalil už vnější shell) a uvnitř uvozovek, proto v nich nesmí být ' ani ".
    // Místo uvozovek: IFS= (cesta s mezerou se nerozdělí) a set -f (hvězdička se nerozbalí).
    // Výsledek je v $s: ok, domov (jen v ~/.local/bin, mimo PATH; Abyssa ho spustí), rozbity (odkaz nikam nebo bez práva), neni. V $c je cesta.
    internal const string FindCli="set -f; IFS=; c=$(command -v claude); s=ok; "+
        "if [ ! $c ]; then c=~/.local/bin/claude; s=domov; "+
            "if [ ! -x $c ]; then s=neni; if [ -L $c ] || [ -e $c ]; then s=rozbity; "+
            "else IFS=:; for d in $PATH; do if [ -L $d/claude ]; then c=$d/claude; s=rozbity; fi; done; IFS=; fi; fi; fi; ";
    // Najít nestačí, musí se i spustit. Pomalý start (124, 143 = vypršel čas) není chyba.
    internal const string RunCli="case $s in ok|domov) timeout 5 $c --version >/dev/null 2>&1 </dev/null; r=$?; "+
        "case $r in 0|124|143) ;; *) s=pada;; esac;; esac; ";
    // Navíc pro průvodce: Claude viditelný jen v interaktivním shellu (typicky nvm v .bashrc), Python a přihlášení.
    // Z „auth status“ projde ven jen ano/ne, e-mail ani firma ne. Starý Claude příkaz auth nezná a vzal by ho jako zadání, proto nejdřív --help.
    internal const string ProbeScript=FindCli+RunCli+
        "if [ $s = neni ]; then i=$(timeout 3 bash -ic command\\ -v\\ claude 2>/dev/null </dev/null | grep ^/ | tail -n 1); if [ $i ]; then c=$i; s=interaktivni; fi; fi; "+
        "echo ABYSSA_CLI=$s; echo ABYSSA_CESTA=$c; echo ABYSSA_PYTHON=$(python3 --version 2>&1); "+
        "case $s in ok|domov) if timeout 3 $c auth --help 2>/dev/null </dev/null | grep -q claude.auth; then "+
            "o=$(timeout 4 $c auth status 2>/dev/null </dev/null); "+
            "if echo $o | grep -Eq loggedIn.:.?true; then echo ABYSSA_UCET=ano; elif echo $o | grep -Eq loggedIn.:.?false; then echo ABYSSA_UCET=ne; fi; fi;; esac; true";
    internal static Probe Read(string output) {
        var lines=Lines(output);
        Func<string,string> value=name => { string l=lines.LastOrDefault(x => x.StartsWith("ABYSSA_"+name+"="));return l==null?"":l.Substring(name.Length+8).Trim(); };
        var p=new Probe { Cli=value("CLI"),Path=value("CESTA"),Python=PythonState(value("PYTHON")),Account=value("UCET") };
        return p.Cli.Length==0?null:p;
    }
    // Konektor potřebuje Python 3.8+. "" = v pořádku, neni, nebo číslo staré verze.
    internal static string PythonState(string version) {
        var m=System.Text.RegularExpressions.Regex.Match(version??"",@"Python (\d{1,3})\.(\d{1,3})");
        if(!m.Success) return "neni";
        int major=int.Parse(m.Groups[1].Value),minor=int.Parse(m.Groups[2].Value);
        return major>3 || major==3 && minor>=8?"":major+"."+minor;
    }

    internal static bool ValidName(string s) {
        return s!=null && System.Text.RegularExpressions.Regex.IsMatch(s,@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,127}\z");
    }
    static string[] Lines(string s) {
        return (s??"").Replace("\0","").TrimStart('\ufeff').Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
    }
    static string Say(string text,params object[] args) { return string.Format(Translate(text),args); }
    internal static string FindExe(string file) {
        foreach(string dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')) {
            string root=dir.Trim().Trim('"');
            if(root.Length<3 || root[1]!=':' || root[2]!='\\') continue;
            try {
                string path=Path.Combine(root,file);
                if(File.Exists(path)) return path;
            } catch(ArgumentException) {}
        }
        return null;
    }
    // Claude ve Windows: v PATH, jinak tam, kam ho dává instalátor. inPath = půjde spustit pouhým „claude“.
    internal static string FindWindowsClaude(out bool inPath) {
        string path=FindExe("claude.exe") ?? FindExe("claude.cmd");
        inPath=path!=null;
        if(inPath) return path;
        path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@".local\bin\claude.exe");
        return File.Exists(path)?path:null;
    }
    // Výstup programu, nebo null: nejde spustit, nestihl to, nebo skončil chybou (anyCode = i chyba je odpověď).
    internal static string Run(string file,string args,int timeout,bool anyCode=false) {
        if(timeout<100 || file==null) return null;
        try {
            var info=new System.Diagnostics.ProcessStartInfo(file,args) {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,
                WorkingDirectory=Environment.SystemDirectory,StandardOutputEncoding=System.Text.Encoding.UTF8 };
            info.EnvironmentVariables.Remove("DOCKER_CONTEXT");
            info.EnvironmentVariables.Remove("DOCKER_HOST");
            using(var p=System.Diagnostics.Process.Start(info)) {
                p.StandardInput.Close();
                p.BeginErrorReadLine();
                var result=p.StandardOutput.ReadToEndAsync();
                // 12 s: studený start distribuce WSL trvá i přes 5 s.
                if(!p.WaitForExit(Math.Min(timeout,12000))) { p.Kill();return null; }
                return (anyCode || p.ExitCode==0) && result.Wait(500)?result.Result:null;
            }
        } catch(System.ComponentModel.Win32Exception) {} catch(InvalidOperationException) {}
          catch(IOException) {} catch(AggregateException) {}
        return null;
    }

    // Věta o jednom prostředí; za tabulátorem příkaz k opravě, který průvodce nabídne ke zkopírování. null = není co říct.
    internal static string Problem(string where,Probe p) {
        if(p==null) return Say("{0}: neodpovědělo včas nebo nejde spustit.",where);
        if(p.Cli=="neni") return Say("{0}: Claude Code tu není nainstalovaný.",where);
        if(p.Cli=="rozbity") return Say("{0}: {1} je rozbitý odkaz nebo nemá právo ke spuštění. Nainstaluj Claude Code znovu.",where,p.Path);
        if(p.Cli=="pada") return Say("{0}: {1} se nepodařilo spustit. Zkus v terminálu claude --version, případně Claude Code nainstaluj znovu.",where,p.Path);
        if(p.Cli=="interaktivni") {
            // Odkaz v ~/.local/bin najde Abyssa i konektor vždy, nastavení cesty tak není potřeba. Podivnou cestu do příkazu nedávat.
            bool safe=System.Text.RegularExpressions.Regex.IsMatch(p.Path,@"\A/[A-Za-z0-9_./@+-]+\z");
            return Say("{0}: claude funguje jen v ručně otevřeném terminálu ({1}). Abyssa ho odtud nespustí, dokud nebude v ~/.local/bin.",where,p.Path)+
                (safe?"\tmkdir -p ~/.local/bin && ln -sf "+p.Path+" ~/.local/bin/claude":"");
        }
        var missing=new List<string>();
        if(p.Cli=="domov") missing.Add(Translate("složka ~/.local/bin není v PATH, příkaz claude proto v terminálu nemusí fungovat"));
        if(p.Python=="neni") missing.Add(Translate("chybí Python 3, bez něj konektor nepoběží"));
        else if(p.Python.Length>0) missing.Add(Say("Python {0} je starý, konektor potřebuje 3.8 nebo novější",p.Python));
        if(p.Account=="ne") missing.Add(Translate("výchozí účet není přihlášený, spusť claude a přihlas se"));
        return missing.Count==0?null:Say("{0}: Claude funguje, ale {1}.",where,string.Join("; ",missing));
    }

    // Projde Windows, distribuce WSL a běžící kontejnery. run(nástroj, argumenty): „wsl“, „docker“ a pro Windows „claude“, „py“, „python“.
    internal static List<Target> Scan(Func<string,string,string> run,bool windows,bool inPath,List<string> notes) {
        var found=new List<Target>();
        Action<string> note=text => { if(text!=null) notes.Add(text); };
        if(windows) {
            string status=run("claude","--version")==null?null:run("claude","auth --help");
            var p=new Probe { Cli=status==null?"pada":"ok",Path="claude",Python="neni" };
            string python="";
            foreach(string[] one in new[]{ new[]{"py","-3 ","py -3"},new[]{"python","","python"} }) {
                string state=PythonState(run(one[0],one[1]+"--version"));
                if(state=="") { p.Python="";python=one[2];break; }
                if(state!="neni") p.Python=state;
            }
            if(p.Usable && status.Contains("claude auth")) {
                var login=System.Text.RegularExpressions.Regex.Match(run("claude","auth status")??"","\"loggedIn\":\\s*(true|false)");
                if(login.Success) p.Account=login.Groups[1].Value=="true"?"ano":"ne";
            }
            note(Problem("Windows",p));
            if(p.Usable && !inPath) notes.Add(Translate("Windows: složka .local\\bin v tvém profilu není v PATH, příkaz claude v PowerShellu nepůjde."));
            if(p.Usable) found.Add(new Target { Kind=2,Label="Windows · Claude",Python=python,Found=p });
        }
        string list=run("wsl","--list --quiet");
        var distros=Lines(list).Select(s=>s.Trim()).Where(s=>ValidName(s) &&
            !s.StartsWith("docker-desktop",StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
        if(distros.Count==0) notes.Add(Translate("Nenašla jsem běžnou distribuci WSL."));
        foreach(string d in distros) {
            var p=Read(run("wsl","-d "+d+" -e bash -lc \""+ProbeScript+"\""));
            note(Problem("WSL · "+d,p));
            if(p!=null && p.Usable) found.Add(new Target { Kind=0,Distro=d,Label="WSL · "+d,Found=p });
        }
        var ids=new HashSet<string>();
        Action<string> docker=delegate(string distro) {
            string host=distro==""?"Windows":distro;
            // Z Windows docker.exe přímo, ve WSL přes Bash. Skript nemá uvozovky, takže se vejde do obou.
            Func<string,string,string> ask=(command,script) => distro==""?
                run("docker",Pipe+command+(script.Length>0?" \""+script+"\"":"")):
                run("wsl","-d "+distro+" -e bash -lc \"command -v docker >/dev/null || { echo "+NoDocker+"; exit 0; }; docker "+Socket+command+(script.Length>0?" '"+script+"'":"")+"\"");
            string listing=ask("ps --no-trunc --format","{{.ID}} {{.Names}}");
            if(listing!=null && Lines(listing).Contains(NoDocker)) return;   // Docker tu není a nikdo ho nečeká
            if(listing==null) { notes.Add(Say("Docker ({0}) neběží, nebo k němu nemám přístup.",host));return; }
            int checkedCount=0,without=0,silent=0;
            foreach(string row in Lines(listing)) {
                string[] parts=row.Trim().Split(' ');
                if(parts.Length!=2 || !System.Text.RegularExpressions.Regex.IsMatch(parts[0],@"\A[0-9a-f]{64}\z") || !ValidName(parts[1]) || ids.Contains(parts[0])) continue;
                if(checkedCount>=20) { notes.Add(Say("Docker ({0}): zkontrolovala jsem jen prvních 20 kontejnerů.",host));break; }
                checkedCount++;ids.Add(parts[0]);   // týž Docker bývá vidět z Windows i z WSL, stačí ho projít jednou
                var p=Read(ask("exec "+parts[0]+" sh -c",ProbeScript));
                if(p==null) { silent++;continue; }
                if(p.Cli=="neni") { without++;continue; }
                string label="Docker · "+parts[1]+" ("+host+")";
                note(Problem(label,p));
                if(p.Usable) found.Add(new Target { Kind=1,Distro=distro,Container=parts[1],Id=parts[0],Label=label,Found=p });
            }
            if(without>0) notes.Add(Say("Docker ({0}): kontejnery bez Clauda: {1}.",host,without));
            if(silent>0) notes.Add(Say("Docker ({0}): neodpověděly nebo nemají příkaz sh: {1}.",host,silent));
            if(string.IsNullOrWhiteSpace(listing)) notes.Add(Say("Docker ({0}) nemá běžící kontejnery.",host));
        };
        docker("");
        foreach(string d in distros) docker(d);
        return found;
    }
}
