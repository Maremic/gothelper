using System;
using System.Diagnostics;

// Pomocník pro tests/tmux_start_check.py: spouštění session v tmuxu (Terminals.cs) a slíbený nástupce (Sessions.cs), quest:238.
static class TmuxStartCheckEntry {
    static int Main(string[] a) {
        string error;int code;
        // „visi“ distribuce: příkaz, který neodpoví, se po limitu ukončí (kód -1) a další pokus otevře spojení nové.
        if(a[0]=="visi") {
            using(var shell=new Abyssa.WslShell(a[1])) {
                shell.Run("true",20000);   // první spojení se může otevírat déle
                var time=Stopwatch.StartNew();
                if(Abyssa.StartInTmux(shell,"sleep 30",1000,out code,out error)!=null || code!=-1 || error.Length==0) return 1;
                if(time.ElapsedMilliseconds>6000) return 2;
                if(Abyssa.StartInTmux(shell,"echo potíž >&2; exit 7",20000,out code,out error)!=null || code!=7 || error!="potíž") return 3;
                Abyssa.WslShell.Program="hostname.exe";shell.Break();   // wsl.exe, které hned skončí
                if(Abyssa.StartInTmux(shell,"echo %1",5000,out code,out error)!=null || code!=-1) return 4;
                Abyssa.WslShell.Program="wsl.exe";
                return Abyssa.StartInTmux(shell,"echo %1",20000,out code,out error)=="%1"?0:5;
            }
        }
        // „predavka“ distribuce id soubor: dvakrát týž příkaz (první odpověď se „ztratila“) = jedna předávka, a nečeká se na ni.
        if(a[0]=="predavka") {
            using(var shell=new Abyssa.WslShell(a[1])) {
                string script=Abyssa.HandoffScript(a[2],"echo x >> "+a[3]+"; sleep 5; echo konec >> "+a[3]);
                shell.Run("true",20000);
                var time=Stopwatch.StartNew();
                if(shell.Run(script,20000)!=0 || shell.Run(script,20000)!=0) return 1;
                if(time.ElapsedMilliseconds>4000) return 2;
                shell.Break();   // předávka přežije i pád spojení
                return 0;
            }
        }
        // „nastupce“: known, handed, handoff, minuty, už po startu
        if(a[0]=="nastupce") {
            Func<bool,bool,string,double,bool,string> step=Abyssa.SuccessorStep;
            if(step(true,false,"ready",5,false)!="navazat" || step(true,false,"writing",1,false)!="navazat") return 1;   // Abyssa spadla uprostřed
            if(step(true,false,"ready",5,true)!="") return 2;                                                            // jen jednou po startu
            if(step(true,true,"ready",5,false)!="smazat" || step(false,false,"ready",5,false)!="smazat") return 3;       // už navázáno / session není
            if(step(true,false,"ready",31,false)!="smazat" || step(true,false,"failed",1,false)!="smazat") return 4;
            if(step(true,false,"",5,false)!="") return 5;                                                                // bez předávky se samo neotvírá
            return 0;
        }
        // „start“ distribuce server jméno: spustí session přesně jako Abyssa a vypíše panel
        using(var shell=new Abyssa.WslShell(a[1]))
            Console.Write(Abyssa.StartInTmux(shell,Abyssa.TmuxStartScript(a[2],"/dev/null",a[3],"/tmp","sleep 120"),20000,out code,out error)??"chyba "+error);
        return 0;
    }
}
