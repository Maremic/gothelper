using System;
using System.Diagnostics;

// Pomocník pro tests/stul_shoda_check.py: pustí přesně ten příkaz, kterým stůl velínu přepíná svůj terminál na session
// ze svitku (EmbeddedTerminal.cs SwitchScript, včetně uvozovek pro wsl.exe). Argumenty: distribuce, server, volba, panel.
static class StulShodaCheckEntry {
    [STAThread]
    static int Main(string[] a) {
        // „kam“: nová session jde do tmuxu podle nastavení; na otevřeném pultu nezáleží (zavřený pult pouštěl okna na plochu).
        if(a[0]=="kam")
            return Abyssa.SessionGoesToTmux(true,"tmux","vestaveny",true) && !Abyssa.SessionGoesToTmux(false,"tmux","vestaveny",true)
                && !Abyssa.SessionGoesToTmux(true,"okno","vestaveny",true) && !Abyssa.SessionGoesToTmux(true,"tmux","okno",true)
                && !Abyssa.SessionGoesToTmux(true,"tmux","vestaveny",false)?0:1;
        // „prace“: nová session nesmí vyměnit stůl pod rukama; co je psaní a co jen odpověď terminálu.
        if(a[0]=="prace") {
            Func<bool,bool,bool,bool,bool,bool> takes=Abyssa.NewSessionTakesDesk;   // prázdný stůl, něco čeká, pracuješ, nástupce, otevřel sis ji
            if(!takes(true,false,true,false,false)) return 1;                                              // prázdný stůl vždy
            if(takes(false,false,false,false,false)) return 2;                                             // cizí session, která přišla sama
            if(!takes(false,false,false,true,false) || !takes(false,false,false,false,true)) return 3;     // klid: nástupce i otevřená tebou
            if(takes(false,false,true,true,true) || takes(false,true,false,true,true)) return 4;           // píšeš / něco čeká: nikdo
            foreach(string own in new[] { "\x1b[I","\x1b[O","\x1b[?1;2c","\x1b[>0;276;0c","\x1b[12;40R","\x1b[0n","\x1b]11;rgb:0f0f/0d0d/1414\x1b\\","\x1b[?2026;2$y","\x1bP1$r0m\x1b\\" })
                if(Abyssa.TerminalInputKind(own)!=0) return 5;
            foreach(string act in new[] { "\x1b[A","\x1b[<64;10;5M","\x7f","\t","\x1b" }) if(Abyssa.TerminalInputKind(act)!=1) return 6;
            foreach(string text in new[] { "a","ž","ahoj","\x1b[200~dva\rřádky\x1b[201~" }) if(Abyssa.TerminalInputKind(text)!=2) return 7;
            foreach(string sent in new[] { "\r","ano\r","\x03","\x15" }) if(Abyssa.TerminalInputKind(sent)!=3) return 8;
            return 0;
        }
        // „odchod“: session na stole ho po doběhnutí a chvíli klidu pustí (dřív tam poslední terminál zůstal viset).
        if(a[0]=="odchod") {
            Func<bool,bool,bool,int,double,double,bool> stays=Abyssa.DeskStays;   // něco chce, dostala zadání, doběhla, pomocníci, vteřin klidu, práh
            if(stays(false,true,true,0,61,60)) return 1;                                  // doběhla a nic nechce: pryč
            if(!stays(true,true,true,0,3600,60)) return 2;                                // čeká na tebe: zůstane
            if(!stays(false,true,false,0,3600,60) || !stays(false,true,true,1,3600,60)) return 3; // pracuje sama / přes pomocníky
            if(!stays(false,false,true,0,300,60) || stays(false,false,true,0,601,60)) return 4;   // prázdný Claude: nejvýš 10 minut
            if(!stays(false,true,true,0,30,60)) return 5;                                 // ještě ji čteš
            if(!stays(false,true,true,0,1,0)) return 6;                                   // řádek se teprve zapisuje
            return 0;
        }
        // „rezim“ soubor pult|okna: zápis volby Nastavení a nástroje → Okna → Terminály session do kopie velin.txt.
        if(a[0]=="rezim") { Abyssa.WriteTerminalMode(a[1],a[2]=="pult");return 0; }
        // „spojeni“ distribuce server panelA panelB: skutečný terminál stolu mimo obrazovku (třída níž).
        if(a[0]=="spojeni") return Abyssa.DeskSwitchTrial(a[1],a[2],a[3],a[4]);
        // „bez-okna“ / „vratit“: skripty Odklopit všechny a Vrátit odklopená okna (TerminalMode.cs). Jinak přepnutí stolu.
        string script=a[1]=="bez-okna"?Abyssa.UndetachedScript(a[2]):a[1]=="vratit"?Abyssa.ReturnScript(a[2]):Abyssa.DeskSwitchScript(a[1],a[2],a[3]);
        using(var p=Process.Start(new ProcessStartInfo("wsl.exe","-d "+a[0]+" -e sh -c \""+script.Replace("\"","\\\"")+"\"") { UseShellExecute=false })) { p.WaitForExit();return p.ExitCode; }
    }
}

// Přepnutí stolu, když WSL neodpovídá (26. 12. 2026: Abyssa to po třech pokusech vzdala a na stole zůstala předchozí session).
partial class Abyssa {
    internal static int DeskSwitchTrial(string distro,string server,string first,string second) {
        // Bez běžící aplikace by await pokračoval mimo vlákno okna.
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        var term=new EmbeddedTerminal(distro,first,true,server);
        var win=new System.Windows.Window { Content=term.View,Width=900,Height=500,Left=-20000,Top=0,ShowActivated=false,ShowInTaskbar=false,
            WindowStartupLocation=System.Windows.WindowStartupLocation.Manual };
        win.Show();term.Open();
        try {
            if(!Pump(240,() => term.Settled)) return 1;                              // připojeno
            for(int i=0;i<10;i++) { term.SwitchTo(i%2==0?second:first);if(!Pump(30,() => term.Settled)) return 2; }
            if(term.ShellStarts>3) return 3;                                        // přepnutí nespouští pokaždé nové wsl.exe
            term.BreakShell("where.exe");                                           // WSL přestane odpovídat
            term.SwitchTo(second);
            if(!Pump(5,() => term.NoticeShown) || term.Settled) return 4;           // pult to řekne
            Pump(12,() => false);                                                   // víc než tři marné pokusy
            if(term.Settled) return 5;
            WslShell.Program="wsl.exe";
            if(!Pump(240,() => term.Settled) || term.NoticeShown) return 6;          // WSL zase jede: dožene to samo
            term.SwitchTo("%999");
            if(!Pump(20,() => term.NoticeShown) || term.Settled) return 7;          // session mezitím skončila
            term.SwitchTo(second);
            return Pump(30,() => term.Settled && !term.NoticeShown)?0:8;
        } finally { WslShell.Program="wsl.exe";term.Close();win.Close(); }
    }
    // Nechá běžet okno, dokud podmínka neplatí (nejdéle tolik vteřin).
    static bool Pump(double seconds,Func<bool> done) {
        var until=DateTime.UtcNow.AddSeconds(seconds);
        while(!done()) {
            if(DateTime.UtcNow>until) return false;
            var frame=new System.Windows.Threading.DispatcherFrame();
            var tick=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(50) };
            tick.Tick+=delegate { tick.Stop();frame.Continue=false; };
            tick.Start();System.Windows.Threading.Dispatcher.PushFrame(frame);
        }
        return true;
    }
}
