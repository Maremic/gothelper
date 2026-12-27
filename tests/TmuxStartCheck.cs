using System;
using System.Diagnostics;

// Pomocník pro tests/tmux_start_check.py: spouštění session v tmuxu (Terminals.cs) a slíbený nástupce (Sessions.cs), quest:238.
static class TmuxStartCheckEntry {
    static int Main(string[] a) {
        string error;
        // „visi“: program, který neodpoví (jako wsl.exe bez paměti), se po limitu ukončí a zkusí znovu; nikdy se nečeká donekonečna.
        if(a[0]=="visi") {
            var time=Stopwatch.StartNew();
            string pane=Abyssa.StartInTmux("ping.exe","-n 60 127.0.0.1",2,1000,200,out error);
            return pane==null && error.Length>0 && time.ElapsedMilliseconds>=2200 && time.ElapsedMilliseconds<8000?0:1;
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
        string args="-d "+a[1]+" -e sh -c \""+Abyssa.TmuxStartScript(a[2],"/dev/null",a[3],"/tmp","sleep 120").Replace("\"","\\\"")+"\"";
        Console.Write(Abyssa.StartInTmux("wsl.exe",args,3,8000,500,out error)??"chyba "+error);
        return 0;
    }
}
