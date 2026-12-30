using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

// Ukončit session ve vestavěném terminálu (uživatel 15. 12. 2026: „nejde session uzavírat ze svitku“).
// Session v tmuxu Abyssy nemá vlastní okno Windows, takže dosavadní cesta (okno dopředu a napsat /exit) ji neuměla a tlačítko
// bylo zašedlé. Tady se klávesy pošlou přímo do jejího panelu (tmux send-keys), okna se nepřepínají:
//  • v klidu: smaže rozepsaný řádek a napíše /exit – Claude Code skončí řádně a rozhovor zůstane v /resume,
//  • pracuje nebo čeká na volbu: Esc (přerušit; u volby = „ne“) a pak Ctrl+C dvakrát.
// Pojistka: před každou dávkou kláves se ověří, že v panelu pořád běží claude. Do obyčejného shellu se nic nenapíše.
partial class Abyssa {
    bool EndableInTmux(SessionInfo s) { return s!=null && SafeArg(s.TmuxPane,"^%[0-9]+$") && SafeArg(s.Distro,"^[A-Za-z0-9._-]+$"); }

    // Session přesunutá na pozadí (quest:317): její okno ukazuje i jiné session, takže /exit by dostala ta, na kterou se zrovna díváš.
    // Ukončí ji konektor příkazem Claude Code a okno po ní zavře. Funguje i bez okna (třeba workery koordinátora).
    bool InBackground(SessionInfo s) { return s!=null && SafeArg(s.Job,"^[0-9a-f]{6,40}$") && SafeArg(s.Key,"^[0-9a-f]{32}$") && SafeArg(s.Distro,"^[A-Za-z0-9._-]+$"); }
    bool EndableHere(SessionInfo s) { return EndableInTmux(s) || InBackground(s); }
    public static string BackgroundEndScript(string key,bool careful) {
        return "python3 ~/.gothelper/connect.py ukoncit-pozadi "+key+(careful?" sama":"");
    }

    // careful = zavírá Abyssa sama, bez kliknutí: nic nenapíše a skončí s 5, když je session otevřená v nějakém terminálu
    // (někdo se na ni dívá) nebo má v poli rozepsaný text. Prázdné pole Claude Code kreslí jako „❯“ a pevnou mezeru;
    // šedá nabídka textu (kód 2 = ztlumené, od konce prosince 2026 šedá 240 hned za „❯“) se za rozepsaný text nepočítá. Pole se nenašlo (nabídka, jiná obrazovka) = taky 5.
    // Kódy pro careful: 5 = rozepsaný text nebo jiná obrazovka, 6 = Claude po /exit otevřel dialog „Background work is running“ (běží v ní
    // práce na pozadí, třeba karta s otázkou): dialog se zavře klávesou Esc a session zůstane, jak byla, 7 = někdo ji má otevřenou.
    // Do 27. 12. 2026 dialog zůstal viset, pole pro text zmizelo a každý další pokus skončil pětkou – session f87558fe se tak
    // zavírala 12 hodin po 11 minutách (quest:244). Dialog se pozná i z dřívějška, proto se hledá před /exit i po něm;
    // pole pro text při něm na obrazovce není, takže stejná slova v rozhovoru za dialog neplatí.
    const string TmuxExitDialog="Background work is running";
    // stopTasks = druhé „Ukončit“ poté, co kód 6 řekl, že v session běží práce na pozadí: potvrdí „Exit and stop tasks“, ale jen
    // když na té volbě opravdu stojí kurzor. Jinak se dialog vždycky zavře klávesou Esc.
    public static string TmuxEndScript(string server,string pane,bool idle,bool careful=false,bool stopTasks=false) {
        string tmux="tmux -L "+server,check="c() { [ \"$("+tmux+" display -p -t "+pane+" '#{pane_current_command}' 2>/dev/null)\" = claude ]; }; ",
            keys=tmux+" send-keys -t "+pane+" ",
            stop=!stopTasks?"":"if "+tmux+" capture-pane -p -t "+pane+" | grep -q '❯.*Exit and stop tasks'; then "+keys+"Enter; sleep 1; c || exit 0; else ",
            dialog="if ! "+tmux+" capture-pane -p -t "+pane+" | grep -q '❯\u00a0' && "+tmux+" capture-pane -p -t "+pane+" | grep -v '^ *$' | tail -n 15 | grep -q '"+TmuxExitDialog+"'; then "+stop+keys+"Escape; exit 6; "+(stopTasks?"fi; ":"")+"fi; ";
        // Odscrollovaný terminál (kolečko = režim prohlížení tmuxu) by klávesy spolkl, proto ho nejdřív zavřít.
        string empty=!careful?(idle?dialog:""):"[ \"$("+tmux+" display -p -t "+pane+" '#{session_attached}')\" = 0 ] || exit 7; "+dialog+
            "l=$("+tmux+" capture-pane -e -p -t "+pane+" | grep '❯\u00a0' | tail -n 1); [ -n \"$l\" ] || exit 5; "+
            "l=$(printf '%s' \"$l\" | sed 's/\\(❯\u00a0\\)\\x1b\\[38;5;24[0-9]m[^\\x1b]*/\\1/; s/\\x1b\\[2m[^\\x1b]*//g; s/\\x1b\\[[0-9;]*m//g; s/❯//g; s/\u00a0//g; s/ //g'); [ -z \"$l\" ] || exit 5; ";
        return check+"c || exit 3; "+tmux+" copy-mode -q -t "+pane+"; "+empty+(idle?
            keys+"C-u; "+keys+"-l /exit; sleep 0.4; c && "+keys+"Enter; ":
            keys+"Escape; sleep 0.6; for i in 1 2 3; do c || break; "+keys+"C-c; sleep 0.4; done; ")+
            // Až 8 s počkat, jestli opravdu skončila (4 = pořád běží).
            "for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16; do c || exit 0; sleep 0.5; "+dialog+"done; exit 4";
    }

    public static string TmuxEndArgs(string distro,string server,string pane,bool idle,bool careful=false,bool stopTasks=false) {
        return "-d "+distro+" -e sh -c \""+TmuxEndScript(server,pane,idle,careful,stopTasks).Replace("\"","\\\"")+"\"";
    }

    // Stálé spojení do WSL (EmbeddedTerminal.cs WslShell), otevřené předem. Dřív každé „Ukončit“ spouštělo nové wsl.exe; když WSL
    // docházela paměť, nové spojení se neotevřelo i přes půl minuty a session „nešla ukončit“ (28. 12. 2026). Už otevřené jede dál.
    readonly Dictionary<string,WslShell> endShells=new Dictionary<string,WslShell>();
    WslShell EndShell(string distro) {
        WslShell shell;
        if(endShells.TryGetValue(distro,out shell)) return shell;
        endShells[distro]=shell=new WslShell(distro);
        Application.Current.Exit+=delegate { shell.Dispose(); };
        return shell;
    }
    // Z TransitTick: spojení otevřít, jakmile je co ukončovat, ne až při kliknutí.
    void WarmEndShells() {
        foreach(string distro in sessions.Values.Where(EndableHere).Select(s => s.Distro).Distinct().Where(d => !endShells.ContainsKey(d)).ToList()) {
            var shell=EndShell(distro);
            Task.Factory.StartNew(() => shell.Run("true",20000));
        }
    }

    // then = co dělat po skončení (true = opravdu skončila); používá hromadné ukončení (Continue.cs ClearSessions).
    // Proč to nešlo, řekne endCode (kód skriptu, -1 = WSL neodpovědělo) – platí uvnitř then.
    // Ukončení kliknutím je vidět na svitku, kartě i klobouku (Transit.cs, fáze „konci“). Když WSL neodpovídá, jedna session se zkouší
    // dál až 10 minut; hromadné ukončení ne, zdrželo by ostatní.
    const int EndRetryMinutes=10;
    int endCode;
    void EndInTmux(SessionInfo s,Action<bool> then=null,bool careful=false) {
        string key=s.Key;
        string name=SessionName(s),pane=s.TmuxPane;
        bool idle=s.State=="idle",stopTasks=!careful && EndStopsTasks(key);
        bool background=InBackground(s);
        string script=background?BackgroundEndScript(key,careful):TmuxEndScript("abyssa",pane,idle,careful,stopTasks);
        var shell=EndShell(s.Distro);
        var until=DateTime.UtcNow.AddMinutes(EndRetryMinutes);
        if(!careful) { TransitStart(s,"konci");PultSay(T("Ukončuji „{0}“…",name)); }
        bool again=false;
        Action attempt=null;
        Action<int> finish=code => {
            endCode=code;
            bool ended=code==0 || again && code==3;   // 3 po opakování = ukončil ji už předchozí pokus, jen se odpověď nevrátila
            string text=ended?T("Ukončeno: „{0}“. Rozhovor zůstal v /resume.",name):
                code==3?T("V terminálu „{0}“ už Claude neběží – nic jsem nenapsala. Svitek zmizí sám.",name):
                code==6?T("V „{0}“ ještě běží práce na pozadí, proto jsem ji nechala. Další Ukončit ji ukončí i s ní.",name):
                code==-1?T("„{0}“ se ukončit nepovedlo: WSL neodpovídá.",name):
                T("„{0}“ se ukončit nepovedlo – podívej se do jejího terminálu na stole.",name);
            if(!careful || ended) PultSay(text);
            if(!careful) {
                // Claude prokazatelně neběží: kdyby po sobě svitek neuklidil, uklidit ho za něj.
                if(ended || code==3) After(6000,delegate { SessionInfo left;if(sessions.TryGetValue(key,out left) && left.TmuxPane==pane) ForgetSession(key); });
                else TransitFail(key,text,code==6);
                if(then==null) CloseLog("ručně",ended?"zavřeno":"nezavřeno – "+CloseWhy(code),new CloseItem { Key=key,Title=name,Cwd=s.Cwd,Id=s.SessionId,Reason="Ukončit v pultu" });
            }
            if(then!=null) then(ended);
        };
        attempt=delegate {
            Task.Factory.StartNew(() => shell.Run(script,background?60000:20000)).ContinueWith(task => witch.Dispatcher.BeginInvoke((Action)delegate {
                int code=task.Result;
                if(!EndTryAgain(code,careful || then!=null,DateTime.UtcNow<until)) { finish(code);return; }
                again=true;TransitNote(key,T("WSL neodpovídá, zkouším to dál"));
                After(5000,delegate {
                    SessionInfo now;
                    if(!sessions.TryGetValue(key,out now)) { finish(0);return; }
                    // Mezitím dostala práci: /exit platil pro doběhlou, rozdělanou nepřerušovat.
                    if(idle && now.State!="idle") { TransitFail(key,T("Session mezitím začala pracovat, nechávám ji."));return; }
                    TransitNote(key,T("WSL neodpovídá, zkouším to dál"));
                    attempt();
                });
            }));
        };
        attempt();
    }
    internal static bool EndTryAgain(int code,bool once,bool time) { return code==-1 && !once && time; }
}
