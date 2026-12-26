using System;
using System.Diagnostics;
using System.Threading.Tasks;

// Ukončit session ve vestavěném terminálu (uživatel 15. 12. 2026: „nejde session uzavírat ze svitku“).
// Session v tmuxu Abyssy nemá vlastní okno Windows, takže dosavadní cesta (okno dopředu a napsat /exit) ji neuměla a tlačítko
// bylo zašedlé. Tady se klávesy pošlou přímo do jejího panelu (tmux send-keys), okna se nepřepínají:
//  • v klidu: smaže rozepsaný řádek a napíše /exit – Claude Code skončí řádně a rozhovor zůstane v /resume,
//  • pracuje nebo čeká na volbu: Esc (přerušit; u volby = „ne“) a pak Ctrl+C dvakrát.
// Pojistka: před každou dávkou kláves se ověří, že v panelu pořád běží claude. Do obyčejného shellu se nic nenapíše.
partial class Abyssa {
    bool EndableInTmux(SessionInfo s) { return s!=null && SafeArg(s.TmuxPane,"^%[0-9]+$") && SafeArg(s.Distro,"^[A-Za-z0-9._-]+$"); }

    // careful = zavírá Abyssa sama, bez kliknutí: nic nenapíše a skončí s 5, když je session otevřená v nějakém terminálu
    // (někdo se na ni dívá) nebo má v poli rozepsaný text. Prázdné pole Claude Code kreslí jako „❯“ a pevnou mezeru;
    // šedá nabídka textu (kód 2 = ztlumené) se za rozepsaný text nepočítá. Pole se nenašlo (nabídka, jiná obrazovka) = taky 5.
    public static string TmuxEndScript(string server,string pane,bool idle,bool careful=false) {
        string tmux="tmux -L "+server,check="c() { [ \"$("+tmux+" display -p -t "+pane+" '#{pane_current_command}' 2>/dev/null)\" = claude ]; }; ",
            keys=tmux+" send-keys -t "+pane+" ";
        // Odscrollovaný terminál (kolečko = režim prohlížení tmuxu) by klávesy spolkl, proto ho nejdřív zavřít.
        string empty=!careful?"":"[ \"$("+tmux+" display -p -t "+pane+" '#{session_attached}')\" = 0 ] || exit 5; "+
            "l=$("+tmux+" capture-pane -e -p -t "+pane+" | grep '❯\u00a0' | tail -n 1); [ -n \"$l\" ] || exit 5; "+
            "l=$(printf '%s' \"$l\" | sed 's/\\x1b\\[2m[^\\x1b]*//g; s/\\x1b\\[[0-9;]*m//g; s/❯//g; s/\u00a0//g; s/ //g'); [ -z \"$l\" ] || exit 5; ";
        return check+"c || exit 3; "+tmux+" copy-mode -q -t "+pane+"; "+empty+(idle?
            keys+"C-u; "+keys+"-l /exit; sleep 0.4; c && "+keys+"Enter; ":
            keys+"Escape; sleep 0.6; for i in 1 2 3; do c || break; "+keys+"C-c; sleep 0.4; done; ")+
            // Až 8 s počkat, jestli opravdu skončila (4 = pořád běží).
            "for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16; do c || exit 0; sleep 0.5; done; exit 4";
    }

    public static string TmuxEndArgs(string distro,string server,string pane,bool idle,bool careful=false) {
        return "-d "+distro+" -e sh -c \""+TmuxEndScript(server,pane,idle,careful).Replace("\"","\\\"")+"\"";
    }

    // then = co dělat po skončení (true = opravdu skončila); používá hromadné ukončení (Continue.cs ClearSessions).
    void EndInTmux(SessionInfo s,Action<bool> then=null,bool careful=false) {
        string name=SessionName(s),args=TmuxEndArgs(s.Distro,"abyssa",s.TmuxPane,s.State=="idle",careful);
        if(!careful) PultSay(T("Ukončuji „{0}“…",name));
        Task.Factory.StartNew(() => {
            try {
                using(var p=Process.Start(new ProcessStartInfo("wsl.exe",args) { UseShellExecute=false,CreateNoWindow=true }))
                    return p.WaitForExit(20000)?p.ExitCode:4;
            } catch(System.ComponentModel.Win32Exception) { return -1; } catch(InvalidOperationException) { return -1; }
        }).ContinueWith(task => witch.Dispatcher.BeginInvoke((Action)delegate {
            int code=task.Result;
            if(!careful || code==0) PultSay(code==0?T("Ukončeno: „{0}“. Rozhovor zůstal v /resume.",name):
                code==3?T("V terminálu „{0}“ už Claude neběží – nic jsem nenapsala. Svitek zmizí sám.",name):
                T("„{0}“ se ukončit nepovedlo – podívej se do jejího terminálu na stole.",name));
            if(then!=null) then(code==0);
        }));
    }
}
