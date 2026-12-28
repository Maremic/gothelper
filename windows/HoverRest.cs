using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

// Rozbalení svitku a karty pod myší (uživatel 28. 12. 2026: „ne vždy je tam lehká delay, než se rozbalí, a občas se bojím, že
// něco zmáčknu“). Dřív měly svitky a karty každý svou prodlevu počítanou od najetí a karty mimo svitky žádnou. Teď platí všude totéž:
// rozbalí se, až myš chvíli stojí (velin.txt „prodleva“, výchozí 800 ms), pohyb i kliknutí počítají znovu, a čerstvě ukázaná
// tlačítka chvilku neberou klik, ať netrefíš něco, co se ti pod rukou teprve objevilo.
partial class Abyssa {
    internal const int FreshButtonsMs=400;
    // Jen počítání času, bez okna – kvůli testu (tests/klid_mysi_check.py). Časy v milisekundách.
    internal sealed class RestGate {
        readonly double wait;double since=-1,x,y;
        public RestGate(double ms) { wait=ms; }
        public void Enter(double now,double px,double py) { since=now;x=px;y=py; }
        public void Leave() { since=-1; }
        public void Click(double now) { if(since>=0) since=now; }
        // WPF hlásí pohyb i tehdy, když se jen posunul obsah pod stojící myší: počítá se až posun přes 3 body na obrazovce.
        public void Move(double now,double px,double py) {
            if(since<0 || Math.Abs(px-x)<=3 && Math.Abs(py-y)<=3) return;
            since=now;x=px;y=py;
        }
        public bool Rested(double now) { return since>=0 && now-since>=wait; }
    }
    // isOpen = už je rozbaleno; close vrací false, když se sbalit ještě nemá (píšeš v poli karty).
    void OpenOnRest(FrameworkElement view,FrameworkElement buttons,Func<bool> isOpen,Action open,Func<bool> close) {
        var gate=new RestGate(VelinNumber("prodleva",800));
        Func<double> now=() => Environment.TickCount&int.MaxValue;
        var rest=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(60) };
        var leave=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(300) };
        rest.Tick+=delegate {
            if(isOpen()) { rest.Stop();return; }
            if(!gate.Rested(now())) return;
            rest.Stop();open();
            if(buttons==null) return;
            buttons.IsHitTestVisible=false;
            After(FreshButtonsMs,delegate { buttons.IsHitTestVisible=true; });
        };
        leave.Tick+=delegate { if(view.IsMouseOver) { leave.Stop();return; } if(close()) leave.Stop(); };
        Func<MouseEventArgs,Point> at=e => view.PointToScreen(e.GetPosition(view));
        view.MouseEnter+=delegate(object sender,MouseEventArgs e) { leave.Stop();if(isOpen()) return;var p=at(e);gate.Enter(now(),p.X,p.Y);rest.Start(); };
        view.PreviewMouseMove+=delegate(object sender,MouseEventArgs e) { if(!rest.IsEnabled) return;var p=at(e);gate.Move(now(),p.X,p.Y); };
        view.PreviewMouseDown+=delegate { gate.Click(now()); };
        view.PreviewMouseUp+=delegate { gate.Click(now()); };
        view.MouseLeave+=delegate { rest.Stop();gate.Leave();if(isOpen()) leave.Start(); };
        view.Unloaded+=delegate { rest.Stop();leave.Stop(); };
    }
}
