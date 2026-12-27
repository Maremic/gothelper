using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using UIA=System.Windows.Automation;
using Forms=System.Windows.Forms;

// Kontrola dvou věcí z ovládání plochy bez Abyssy. Na okamžik otevře vlastní okna (neberou klávesnici) a myší nehýbe:
//  1. quest:252 (windows/ScreenControl.cs UncoverPoint): vlastní okno nad místem kliku uhne a pak se vrátí – průsvitné
//     (postava, karty) i běžné držené navrchu (pult). Okno, které není Abyssy, zůstává překážkou.
//  2. quest:253 (windows/DesktopBridge.cs ApplyControl): „down 5“ posune pětkrát dál než „down“ a na konci seznamu skončí.
// Překlad (z windows\, stejné odkazy jako Spustit.cmd): csc /target:exe /main:ScreenCoverCheckEntry /out:ScreenCoverCheck.exe *.cs ..\tests\ScreenCoverCheck.cs
// ScreenCoverCheck.exe → KRYTI-OK
partial class Abyssa {
    sealed class CoverForm : Forms.Form {
        protected override bool ShowWithoutActivation { get { return true; } }
        public CoverForm(int x,int y,int w,int h,bool layered,bool top) {
            FormBorderStyle=Forms.FormBorderStyle.None;StartPosition=Forms.FormStartPosition.Manual;ShowInTaskbar=false;
            Bounds=new Rectangle(x,y,w,h);if(layered) Opacity=.9;
            Show();
            SetWindowPos(Handle,new IntPtr(top?-1:0),0,0,0,0,0x13);
        }
    }
    static void Must(bool ok,string what) { if(!ok) throw new Exception("ScreenCoverCheck: "+what); }
    static void Pump() { for(int i=0;i<4;i++) { Forms.Application.DoEvents();Thread.Sleep(20); } }

    static void CoverPart() {
        var area=Forms.Screen.PrimaryScreen.WorkingArea;
        int x=area.Left+area.Width/2,y=area.Top+area.Height/2;
        uint own=(uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        // Cíl je tu také navrchu, aby ho nezakrylo okno, ve kterém uživatel zrovna pracuje.
        using(var target=new CoverForm(x-150,y-100,300,200,false,true))
        using(var pult=new CoverForm(x-60,y-60,120,120,false,true))
        using(var figure=new CoverForm(x-40,y-40,80,80,true,true)) {
            Pump();
            var aside=new List<OwnCover>();
            Must(WindowFromPoint(new CursorPoint { X=x,Y=y })==figure.Handle,"postava má být nahoře");
            int style=ReadStyle(figure.Handle,-20);
            Must(!UncoverPoint(x,y,target.Handle,own+1,aside) && aside.Count==0,"cizí okno nesmí uhnout");
            Must(ReadStyle(figure.Handle,-20)==style,"cizímu oknu se nesmí měnit styl");
            Must(UncoverPoint(x,y,target.Handle,own,aside) && PointOnWindow(x,y,target.Handle),"vlastní okna mají uhnout");
            Must(aside.Count==2 && !aside[0].Lowered && aside[1].Lowered,"postava prokliknutelná, pult pod oknem");
            CoverBack(aside);
            Pump();
            Must(ReadStyle(figure.Handle,-20)==style,"postava má mít původní styl");
            Must((ReadStyle(pult.Handle,-20)&0x8)!=0,"pult má být zase navrchu");
            Must(WindowFromPoint(new CursorPoint { X=x,Y=y })==figure.Handle,"postava má být zase nahoře");
            // Bod pod postavou, ne vedle: Windows malé okno rozšíří na nejmenší povolenou šířku.
            Must(WindowFromPoint(new CursorPoint { X=x,Y=y+50 })==pult.Handle,"pult má být zase nad oknem");
        }
    }

    static void ScrollPart() {
        int n;
        Must(ScrollSteps("up",out n) && n==1 && ScrollSteps("down 10",out n) && n==10,"platné kroky");
        foreach(string bad in new[]{"","left","down 0","down 11","down x","down 2 3","down "}) Must(!ScrollSteps(bad,out n),"neplatné kroky prošly: "+bad);
        IntPtr handle=IntPtr.Zero;Window win=null;ScrollViewer view=null;
        var ready=new ManualResetEvent(false);
        var ui=new Thread(delegate() {
            var list=new StackPanel();
            for(int i=0;i<60;i++) list.Children.Add(new TextBlock { Text="Řádek "+i });
            view=new ScrollViewer { Content=list };
            win=new Window { Title="Zkouška posunu",Width=300,Height=300,ShowActivated=false,ShowInTaskbar=false,Content=view };
            win.ContentRendered+=delegate { handle=new System.Windows.Interop.WindowInteropHelper(win).Handle;ready.Set(); };
            win.Show();
            System.Windows.Threading.Dispatcher.Run();
        });
        ui.SetApartmentState(ApartmentState.STA);ui.IsBackground=true;ui.Start();
        Must(ready.WaitOne(10000),"okno s posunem se neotevřelo");
        Func<double> offset=delegate { Thread.Sleep(150);return (double)win.Dispatcher.Invoke(new Func<double>(delegate { return view.VerticalOffset; })); };
        try {
            var pane=UIA.AutomationElement.FromHandle(handle).FindFirst(UIA.TreeScope.Descendants,
                new UIA.PropertyCondition(UIA.AutomationElement.IsScrollPatternAvailableProperty,true));
            Must(pane!=null,"posuvný prvek");
            Func<bool> yes=delegate { return true; };
            Must(ApplyControl(pane,handle,"scroll","down",yes)=="ok","jeden krok");
            double one=offset();
            Must(one>0,"jeden krok má posunout");
            Must(ApplyControl(pane,handle,"scroll","down 5",yes)=="ok","pět kroků");
            double six=offset();
            Must(Math.Abs(six-6*one)<1,"pět kroků má být pětkrát dál: "+one+" → "+six);
            int asked=0;
            Must(ApplyControl(pane,handle,"scroll","up 5",delegate { return ++asked<3; })=="unknown","zastávka uprostřed = nejistý výsledek");
            Must(Math.Abs(offset()-4*one)<1,"po zastávce se dál neposouvá");
            for(int i=0;i<12;i++) Must(ApplyControl(pane,handle,"scroll","down 10",yes)=="ok","posun na konec");
            double end=(double)win.Dispatcher.Invoke(new Func<double>(delegate { return view.ScrollableHeight; }));
            Must(Math.Abs(offset()-end)<1,"má dojet na konec");
        } finally { win.Dispatcher.Invoke(new Action(win.Close));win.Dispatcher.InvokeShutdown();ui.Join(3000); }
    }

    public static int ScreenCoverCheckMain() {
        CoverPart();
        ScrollPart();
        Console.WriteLine("KRYTI-OK");
        return 0;
    }
}
static class ScreenCoverCheckEntry { [STAThread] static int Main() { return Abyssa.ScreenCoverCheckMain(); } }
