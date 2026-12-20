using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// SIGNÁL OVLÁDÁNÍ (14. 12. 2026): „často u toho něco dělám a nevím, jestli zrovna můžu klikat a neztratí se mi
// focus, nebo mám přestat. Nevadí mi, že bere kontrolu, jen nevím, kdy neklikat.“ A po první verzi s rámečkem kolem okna:
// „asi ne rámeček, něco jako v rohu vybíhá, když pracuje – je mi jedno kde, jen chci vidět, když jede.“
// Proto u každé akce Clauda na ploše (mcp__gothelper__click/type/key/scroll/submit, mcp__gothelper__window_activate, mcp__gothelper__pin) vyjede
// v pravém dolním rohu monitoru, kde sedí Abyssa, štítek „🐙 Claude ovládá · program · co dělá“ a drží, dokud akce
// přicházejí (+ pár sekund), pak zajede. Barva říká, jestli můžeš dál pracovat:
//  • TYRKYSOVÁ „klidně pracuj dál“ = akce jde bokem přes UI Automation (vyvolání tlačítka, nastavení hodnoty pole).
//    Nebere myš, klávesnici ani fokus.
//  • ČERVENÁ „✋ Chvilku nesahej“ = akce potřebuje okno vpředu (Enter do hledání, přepnutí okna). Abyssa počká, až na
//    chvíli přestaneš klikat/psát (UserQuiet), teprve pak okno přepne; po Enteru ti vrátí fokus do tvého okna.
// Štítkem se dá proklikat (WS_EX_TRANSPARENT) a nikdy nebere fokus.
partial class Abyssa {
    Window cueWindow;
    Border cueBadge;
    TextBlock cueTitle,cueHint;
    TranslateTransform cueSlide;
    DispatcherTimer cueTimer;
    static SolidColorBrush CueBrush(byte r,byte g,byte b) { var brush=new SolidColorBrush(Color.FromRgb(r,g,b));brush.Freeze();return brush; }
    static readonly SolidColorBrush CueCalm=CueBrush(0x10,0x4A,0x46),CueCalmEdge=CueBrush(0x2E,0xD3,0xC5),
        CueHold=CueBrush(0xB7,0x1C,0x1C),CueHoldEdge=CueBrush(0xFF,0x8A,0x80);

    static string CueVerb(string op) {
        switch(op) {
            case "click": return "kliká";
            case "type": return "píše do pole";
            case "key": return "zkratka";
            case "scroll": return "posouvá";
            case "submit": return "posílá Enter";
            case "aktivace": return "přepíná okno";
            case "pin": return "připíná okno";
            default: return op;
        }
    }

    // Lze volat z jakéhokoli vlákna (akce běží na pozadí). window/element zatím jen pro budoucí zvýraznění (uživatel rámeček nechtěl).
    // hold = akce vezme okno dopředu → červená „nesahej“; jinak tyrkysová „klidně pracuj“. seconds = jak dlouho po akci držet.
    void ControlCue(IntPtr window,Rect element,string program,string op,bool hold,double seconds=5) {
        witch.Dispatcher.BeginInvoke(new Action(() => {
            try { ShowControlCue(program,op,hold,seconds); } catch(Exception) { /* signál nesmí shodit akci */ }
        }));
    }

    void ShowControlCue(string program,string op,bool hold,double seconds) {
        if(cueWindow==null) {
            cueTitle=new TextBlock { FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White };
            cueHint=new TextBlock { FontSize=12.5,Foreground=Brushes.White,Opacity=.92,Margin=new Thickness(0,2,0,0) };
            var stack=new StackPanel();stack.Children.Add(cueTitle);stack.Children.Add(cueHint);
            cueSlide=new TranslateTransform();
            cueBadge=new Border { Padding=new Thickness(12,7,14,8),CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(2,2,2,2),
                Child=stack,IsHitTestVisible=false,RenderTransform=cueSlide,Opacity=0 };
            cueWindow=ClickThrough(cueBadge);
            cueWindow.Topmost=true;   // navrch všeho, ať je vidět i přes celou obrazovku
            cueWindow.SizeToContent=SizeToContent.WidthAndHeight;cueWindow.Width=double.NaN;cueWindow.Height=double.NaN;
            cueTimer=new DispatcherTimer();
            cueTimer.Tick+=delegate { cueTimer.Stop();SlideCue(false); };
        }
        cueBadge.Background=hold?CueHold:CueCalm;
        cueBadge.BorderBrush=hold?CueHoldEdge:CueCalmEdge;
        cueTitle.Text=(hold?"✋ ":"🐙 ")+"Claude ovládá · "+program+" · "+CueVerb(op);
        cueHint.Text=(hold?"Chvilku nesahej – počkám, až přestaneš klikat":"Klidně pracuj dál, fokus ti nebere")+" · "+stopHotkey+" zastaví";
        // Pravý dolní roh monitoru, kde je Abyssa (nad hlavním panelem).
        var screen=Forms.Screen.FromHandle(new WindowInteropHelper(witch).EnsureHandle()).WorkingArea;
        var scale=HwndSource.FromHwnd(new WindowInteropHelper(cueWindow).EnsureHandle()).CompositionTarget.TransformFromDevice;
        if(!cueWindow.IsVisible) cueWindow.Show();
        cueWindow.UpdateLayout();
        double w=Math.Max(260,cueWindow.ActualWidth),h=Math.Max(50,cueWindow.ActualHeight);
        Place(cueWindow,screen.Right*scale.M11-w-16,screen.Bottom*scale.M22-h-16);
        SlideCue(true);
        cueTimer.Stop();cueTimer.Interval=TimeSpan.FromSeconds(seconds);cueTimer.Start();
    }

    // Vyjede zprava (0,2 s), zajede zpět a schová se.
    void SlideCue(bool show) {
        var time=new Duration(TimeSpan.FromMilliseconds(show?200:350));
        var fade=new System.Windows.Media.Animation.DoubleAnimation(show?1:0,time);
        var move=new System.Windows.Media.Animation.DoubleAnimation(show?0:40,time);
        if(show && cueBadge.Opacity<.5) cueSlide.X=40;
        if(!show) fade.Completed+=delegate { if(cueBadge.Opacity<.05 && cueWindow.IsVisible) cueWindow.Hide(); };
        cueBadge.BeginAnimation(UIElement.OpacityProperty,fade);
        cueSlide.BeginAnimation(TranslateTransform.XProperty,move);
    }

    // Jak dlouho (ms) uživatel nesáhl na myš ani klávesnici.
    static uint UserIdleMs() {
        var info=new InputTime { size=8 };
        return GetLastInputInfo(ref info)?unchecked((uint)Environment.TickCount-info.time):uint.MaxValue;
    }
    // Před akcí, která vezme okno dopředu: červený signál svítí aspoň minMs (aby si ho uživatel všiml) a pak se čeká na quietMs
    // klidu (žádný klik ani stisk). Když uživatel pořád pracuje déle než maxMs, akce se neprovede (vysledek „zaneprazdnen“) –
    // radši nic, než mu přebrat fokus uprostřed psaní. Na pozadí (Thread.Sleep), ne na vlákně WPF.
    static bool UserQuiet(int quietMs=600,int minMs=700,int maxMs=3500) {
        var clock=Stopwatch.StartNew();
        while(clock.ElapsedMilliseconds<maxMs) {
            if(clock.ElapsedMilliseconds>=minMs && UserIdleMs()>=quietMs) return true;
            System.Threading.Thread.Sleep(50);
        }
        return false;
    }
    async System.Threading.Tasks.Task<bool> UserQuietAsync(int quietMs=600,int minMs=700,int maxMs=3500) {
        var clock=Stopwatch.StartNew();
        while(clock.ElapsedMilliseconds<maxMs) {
            if(clock.ElapsedMilliseconds>=minMs && UserIdleMs()>=quietMs) return true;
            await System.Threading.Tasks.Task.Delay(50);
        }
        return false;
    }
}
