using System;

// Pro tests/klid_mysi_check.py: kdy se svitek nebo karta pod myší rozbalí (windows/HoverRest.cs).
partial class Abyssa {
    internal static int HoverRestCheck() {
        var g=new RestGate(800);
        if(g.Rested(5000)) return 1;                                             // myš na svitku není
        g.Enter(0,10,10);
        if(g.Rested(799) || !g.Rested(800)) return 2;
        g.Enter(0,10,10);for(int i=1;i<=20;i++) g.Move(i*100,10+i*5,10);          // pomalý přejezd 2 s
        if(g.Rested(2100) || !g.Rested(2800)) return 3;
        g.Enter(0,10,10);g.Move(700,12,11);if(!g.Rested(800)) return 4;          // chvění ruky nevadí
        g.Enter(0,10,10);g.Click(700);if(g.Rested(1000) || !g.Rested(1500)) return 5;   // klik (přepnutí svitku) počítá znovu
        g.Leave();g.Click(2000);if(g.Rested(9000)) return 6;
        return 0;
    }
}
static class HoverRestCheckEntry { [STAThread] static int Main() { return Abyssa.HoverRestCheck(); } }
