using System;
using System.Collections.Generic;
using System.Linq;

// Hlídání po krocích (úkol „Stabilita Tick()“ v docs/revize-prace-agentu.md, 7. 12. 2026).
// Abyssa každých ~33 ms projde řadu kroků: spojení s Claudem (otázky, povolení, „Hotovo“), mlha u připnutých oken,
// postava a kletba, svitky session, questy, rámečky terminálů, chapadla u monitoru, titulky. Dřív byly všechny v jednom
// try/catch: jedna chyba v ozdobě (třeba mlha) zastavila celý časovač, Abyssa zmizela a přestaly chodit i otázky a výsledky.
// Teď má každý krok vlastní pojistku:
//  • důležitý krok (Essential – spojení s Claudem, svitky, questy) se po chybě vynechá a za 10 s zkusí znovu;
//  • ozdoba (Optional – mlha, chapadla, rámečky, titulky, postava) se do restartu Abyssy vypne a uklidí po sobě;
//  • chyba se zapíše do last-error.txt jednou za výpadek (ne 30× za sekundu).
// Samostatná třída bez WPF, aby šla vyzkoušet bez oken (tests/TickCheck.cs).
sealed class TickSteps {
    internal enum Kind { Essential, Optional }
    internal const double RetrySeconds=10;
    readonly Action<string,Exception> report;
    readonly Dictionary<string,double> pausedUntil=new Dictionary<string,double>();
    readonly List<string> off=new List<string>();

    internal TickSteps(Action<string,Exception> report) { this.report=report; }

    // Spustí krok, pokud není vypnutý nebo v pauze po chybě. Vrací true, když krok proběhl bez chyby.
    // onFail uklidí, co by po spadlém kroku zůstalo viset na obrazovce (okna mlhy, rámečky…).
    internal bool Run(string name,Kind kind,double now,Action step,Action onFail) {
        if(off.Contains(name)) return false;
        double until;
        bool retrying=pausedUntil.TryGetValue(name,out until);
        if(retrying && now<until) return false;
        try {
            step();
            if(retrying) pausedUntil.Remove(name);
            return true;
        } catch(Exception ex) {
            if(!retrying) report(name,ex);
            if(kind==Kind.Optional) { pausedUntil.Remove(name);off.Add(name); }
            else pausedUntil[name]=now+RetrySeconds;
            if(onFail!=null) try { onFail(); } catch(Exception) {}
            return false;
        }
    }
    internal bool IsOff(string name) { return off.Contains(name); }
    internal bool IsPaused(string name,double now) { double until;return pausedUntil.TryGetValue(name,out until) && now<until; }
    // Pro přehled Abyssy: „mlha u připnutých oken, titulky“, nebo "" když vše běží.
    internal string OffList() { return string.Join(", ",off.ToArray()); }
    // Tlačítko „Ukázat kletbu“ v přehledu dává vypnutým krokům druhou šanci (stejně jako dřív restartovalo celý časovač).
    internal void Reset() { off.Clear();pausedUntil.Clear(); }
}
