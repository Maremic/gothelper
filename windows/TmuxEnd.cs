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
    // Kódy pro careful: 5 = rozepsaný text nebo jiná obrazovka, 6 = Claude po /exit otevřel dialog „Background work is running“ (běží v ní
    // práce na pozadí, třeba karta s otázkou): dialog se zavře klávesou Esc a session zůstane, jak byla, 7 = někdo ji má otevřenou.
    // Do 27. 12. 2026 dialog zůstal viset, pole pro text zmizelo a každý další pokus skončil pětkou – session f87558fe se tak
    // zavírala 12 hodin po 11 minutách (quest:244). Dialog se pozná i z dřívějška, proto se hledá před /exit i po něm;
    // pole pro text při něm na obrazovce není, takže stejná slova v rozhovoru za dialog neplatí.
    const string TmuxExitDialog="Background work is running";
    public static string TmuxEndScript(string server,string pane,bool idle,bool careful=false) {
        string tmux="tmux -L "+server,check="c() { [ \"$("+tmux+" display -p -t "+pane+" '#{pane_current_command}' 2>/dev/null)\" = claude ]; }; ",
            keys=tmux+" send-keys -t "+pane+" ",
            dialog=!careful?"":"if ! "+tmux+" capture-pane -p -t "+pane+" | grep -q '❯\u00a0' && "+tmux+" capture-pane -p -t "+pane+" | grep -v '^ *$' | tail -n 15 | grep -q '"+TmuxExitDialog+"'; then "+keys+"Escape; exit 6; fi; ";
        // Odscrollovaný terminál (kolečko = režim prohlížení tmuxu) by klávesy spolkl, proto ho nejdřív zavřít.
        string empty=!careful?"":"[ \"$("+tmux+" display -p -t "+pane+" '#{session_attached}')\" = 0 ] || exit 7; "+dialog+
            "l=$("+tmux+" capture-pane -e -p -t "+pane+" | grep '❯\u00a0' | tail -n 1); [ -n \"$l\" ] || exit 5; "+
            "l=$(printf '%s' \"$l\" | sed 's/\\x1b\\[2m[^\\x1b]*//g; s/\\x1b\\[[0-9;]*m//g; s/❯//g; s/\u00a0//g; s/ //g'); [ -z \"$l\" ] || exit 5; ";
        return check+"c || exit 3; "+tmux+" copy-mode -q -t "+pane+"; "+empty+(idle?
            keys+"C-u; "+keys+"-l /exit; sleep 0.4; c && "+keys+"Enter; ":
            keys+"Escape; sleep 0.6; for i in 1 2 3; do c || break; "+keys+"C-c; sleep 0.4; done; ")+
            // Až 8 s počkat, jestli opravdu skončila (4 = pořád běží).
            "for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16; do c || exit 0; sleep 0.5; done; "+dialog+"exit 4";
    }

    public static string TmuxEndArgs(string distro,string server,string pane,bool idle,bool careful=false) {
        return "-d "+distro+" -e sh -c \""+TmuxEndScript(server,pane,idle,careful).Replace("\"","\\\"")+"\"";
    }

    // then = co dělat po skončení (true = opravdu skončila); používá hromadné ukončení (Continue.cs ClearSessions).
    // Proč to nešlo, řekne endCode (kód skriptu) – platí uvnitř then.
    int endCode;
    void EndInTmux(SessionInfo s,Action<bool> then=null,bool careful=false) {
        string name=SessionName(s),args=TmuxEndArgs(s.Distro,"abyssa",s.TmuxPane,s.State=="idle",careful);
        if(!careful) PultSay(T("Ukončuji „{0}“…",name));
        Task.Factory.StartNew(() => {
            try {
                using(var p=Process.Start(new ProcessStartInfo("wsl.exe",args) { UseShellExecute=false,CreateNoWindow=true }))
                    return p.WaitForExit(20000)?p.ExitCode:4;
            } catch(System.ComponentModel.Win32Exception) { return -1; } catch(InvalidOperationException) { return -1; }
        }).ContinueWith(task => witch.Dispatcher.BeginInvoke((Action)delegate {
            int code=endCode=task.Result;
            if(!careful || code==0) PultSay(code==0?T("Ukončeno: „{0}“. Rozhovor zůstal v /resume.",name):
                code==3?T("V terminálu „{0}“ už Claude neběží – nic jsem nenapsala. Svitek zmizí sám.",name):
                T("„{0}“ se ukončit nepovedlo – podívej se do jejího terminálu na stole.",name));
            if(then!=null) then(code==0);
        }));
    }
}
