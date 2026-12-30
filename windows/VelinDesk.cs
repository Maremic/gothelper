using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Stůl ve velínu (uživatel 7. 12. 2026: „obraz live je cool, ale nejde tam scrollovat … kdyby mi to pokaždé vytáhlo daný
// terminál jako na pracovní stůl, bylo by to asi ideální, a ostatní můžou lítat vedle na monitor … nebo pracovat
// minimalizovaně, než si je vytáhne pult“).
// Co to dělá: nahoře v prostředním sloupci velínu je pevné místo („stůl“). Skutečné okno terminálu aktuální session
// (té, ke které patří „Terminál“ v pultu) se na něj přesune a velikostí přesně sedne – je to opravdové okno, takže
// v něm jde posouvat, označovat, kopírovat i psát. Pult se drží pod ním (jinak by ho kliknutí do pultu přikrylo).
// Okno se do pultu NEvkládá (SetParent cizího okna rozbíjí klávesnici a kreslení), jen se mu nastaví místo a pořadí.
// Když se aktuální session změní, předchozí okno odejde podle velin.txt „ostatni“: monitor = zpátky na druhý monitor
// (tam, kde bylo, nebo na místo „terminal“), slozit = složí se na lištu, dokud si ho pult zase nevytáhne.
// Zapíná se přepínačem „Okno“ v hlavičce Terminál (pult-terminal-rezim.txt); výška stolu velin.txt „stul“ v procentech.
// Vestavěný terminál (K2, plán docs/plan-vestaveny-terminal.md): při velin.txt „stul-terminal = vestaveny“ leží na stole
// místo cizího okna terminál přímo v pultu (EmbeddedTerminal.cs) – ale jen pro session, které běží v tmuxu Abyssy
// (connect.py zapíše jejich panel, SessionInfo.TmuxPane). Přepnutí aktuální session = tmux přepne panel v témž
// terminálu (switch-client), nic se nepřesouvá ani neskládá. Session mimo tmux jdou dál postaru (okno na stůl).
partial class Abyssa {

    Grid velinMiddle;          // prostřední sloupec velínu: stůl nahoře, pult pod ním
    Border deskSpot;
    IntPtr deskHost;           // okno, které teď leží na stole
    string deskKey;            // aktuální session pultu: jen její okno smí ležet na stole a jen její výpis je pod jejím řádkem
    bool deskByClick;          // vytažená klikem na svitek: drží se, i když v pultu nečeká, dokud pracuje a chvíli po doběhnutí (DeskStays)
    DateTime deskTaken;        // kdy ji na stůl dal klik nebo příchod (DeskQuiet)
    readonly HashSet<string> deskWaiting=new HashSet<string>();   // session, které v pultu něco chtějí (ne „Hotovo“)
    Placement deskSaved;       // kde bylo, než přišlo na stůl (návrat)
    Bounds deskApplied;
    bool deskHeld;             // drží se, protože v ní pracuješ nebo čeká na svého nástupce (PultTerminal.cs) – pustí se sama
    double deskNext;
    EmbeddedTerminal deskTerm; // vestavěný terminál na stole (jeden, přepíná se v něm session)
    bool deskShowsTerm;        // na stole je teď vestavěný terminál (ne okno)
    UIElement deskHint;        // text „sem si pult přisouvá…“, když na stole leží okno

    bool DeskAvailable { get { return VelinDocked && velinMiddle!=null && deskSpot!=null; } }

    // Prostřední sloupec: stůl (skrytý, dokud na něm nic neleží) + pult. Volá VelinDock.
    UIElement DeskWrap(UIElement pultPart) {
        if(velinMiddle==null) {
            velinMiddle=new Grid();
            velinMiddle.RowDefinitions.Add(new RowDefinition { Height=new GridLength(0) });
            velinMiddle.RowDefinitions.Add(new RowDefinition { Height=new GridLength(1,GridUnitType.Star) });
            deskHint=new TextBlock { Text=T("sem si pult přisouvá terminál aktuální session…"),Foreground=Tone("pult-terminal-vysledek"),
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center };
            deskSpot=new Border { Background=Brushes.Black,BorderBrush=PultRim,BorderThickness=new Thickness(1),Margin=new Thickness(8,8,8,4),Child=deskHint };
            Grid.SetRow(deskSpot,0);
            velinMiddle.Children.Add(deskSpot);
            deskSpot.LayoutUpdated+=delegate { if(deskHost!=IntPtr.Zero) deskNext=0; };
            // Abyssa končí: okno ze stolu vrátit, kde bylo; vestavěný terminál jen odpojit (session v tmuxu běží dál).
            Application.Current.Exit+=delegate { DeskRelease();if(deskTerm!=null) deskTerm.Close(); };
            pult.PreviewMouseDown+=DeskClickInPult;
        }
        Grid.SetRow(pultPart,1);
        velinMiddle.Children.Add(pultPart);
        return velinMiddle;
    }
    void DeskUnwrap(UIElement pultPart) {
        DeskRelease();
        if(velinMiddle!=null) velinMiddle.Children.Remove(pultPart);
    }

    // Z PultTerminalFrame v každém snímku: true = okno session leží na stole.
    bool DeskFrame(IntPtr host) {
        if(!DeskAvailable || host==IntPtr.Zero) { DeskRelease();return false; }
        if(host!=deskHost) {
            DeskRelease();
            deskSaved=new Placement { length=Marshal.SizeOf(typeof(Placement)) };
            if(!GetWindowPlacement(host,ref deskSaved)) return false;
            deskHost=host;deskApplied=new Bounds();deskNext=0;
        }
        if(deskSpot.Child!=deskHint) deskSpot.Child=deskHint;   // vestavěný terminál schovat, okno leží přes stůl
        DeskHeight();
        if(Now<deskNext) return true;
        deskNext=Now+.4;
        if(!IsWindow(host)) { deskHost=IntPtr.Zero;return false; }
        DeskTop(DeskTopMargin);   // místo pro plaketu nad oknem (VelinPlaque.cs)
        try {
            // Místo stolu v pixelech obrazovky.
            var device=PresentationSource.FromVisual(pult).CompositionTarget.TransformToDevice;
            var tl=deskSpot.PointToScreen(new Point(1,1));
            var size=new Vector((deskSpot.ActualWidth-2)*device.M11,(deskSpot.ActualHeight-2)*device.M22);
            var target=new Bounds { Left=(int)tl.X,Top=(int)tl.Y,Right=(int)(tl.X+size.X),Bottom=(int)(tl.Y+size.Y) };
            if(IsIconic(host)) ShowWindowAsync(host,4);   // SW_SHOWNOACTIVATE: vrátit ze lišty, nebrat fokus
            // Windows 10/11 mají kolem okna neviditelný okraj pro chytání myší; započíst ho, ať viditelná část sedne přesně.
            Bounds outer,visible;
            GetWindowRect(host,out outer);
            int l=0,t=0,r=0,b=0;
            if(DwmGetWindowAttribute(host,9,out visible,Marshal.SizeOf(typeof(Bounds)))==0) {   // DWMWA_EXTENDED_FRAME_BOUNDS
                l=visible.Left-outer.Left;t=visible.Top-outer.Top;r=outer.Right-visible.Right;b=outer.Bottom-visible.Bottom;
            }
            var place=new Bounds { Left=target.Left-l,Top=target.Top-t,Right=target.Right+r,Bottom=target.Bottom+b };
            if(place.Left!=outer.Left || place.Top!=outer.Top || place.Right!=outer.Right || place.Bottom!=outer.Bottom)
                SetWindowPos(host,IntPtr.Zero,place.Left,place.Top,place.Right-place.Left,place.Bottom-place.Top,0x14);   // NOZORDER|NOACTIVATE
            deskApplied=place;
            DeskKeepAbove(host);
        } catch(InvalidOperationException) {}   // stůl právě vypadl z pultu (přestavení velínu)
        return true;
    }

    // Jen horní okraj stolu; spodní si podle desky s kartami řídí VelinBoard.cs.
    void DeskTop(double top) {
        var m=deskSpot.Margin;
        if(m.Top!=top) deskSpot.Margin=new Thickness(m.Left,top,m.Right,m.Bottom);
    }

    void DeskHeight() {
        double share=DeskShare();
        var row=velinMiddle.RowDefinitions[0];
        double want=Math.Max(220,velinMiddle.ActualHeight*share/100);
        if(Math.Abs(row.Height.Value-want)>1) row.Height=new GridLength(want);
    }

    // Z PultTerminalFrame / DeskKeep / DeskTake: true = session s leží na stole ve vestavěném terminálu.
    // false = nejde (velin.txt chce okno, session neběží v tmuxu Abyssy…) a volající pokračuje postaru (DeskFrame).
    bool DeskEmbedded(SessionInfo s) {
        if(!DeskAvailable || s==null || VelinSetting("stul-terminal","okno")!="vestaveny" ||
           !SafeArg(s.TmuxPane,"^%[0-9]+$") || !SafeArg(s.Distro,"^[A-Za-z0-9._-]+$")) return false;
        if(deskHost!=IntPtr.Zero) DeskRelease();   // okno, které leželo na stole, odejde podle „ostatni“
        if(deskTerm!=null && (deskTerm.Closed || deskTerm.Distro!=s.Distro)) { deskTerm.Close();deskTerm=null; }
        if(deskTerm==null) { deskTerm=new EmbeddedTerminal(s.Distro,s.TmuxPane,true);deskSpot.Child=deskTerm.View;deskTerm.Open(); }
        else { deskTerm.SwitchTo(s.TmuxPane);if(deskSpot.Child!=deskTerm.View) deskSpot.Child=deskTerm.View; }
        deskShowsTerm=true;
        DeskTitleShow(s);   // místo plakety lišta s celým názvem; určí i horní okraj stolu (DeskTitle.cs)
        DeskHeight();
        return true;
    }

    // Pult pod oknem na stole: když je pult navrchu (klikl jsi do něj), posune se o jedno okno níž. Fokus zůstává v pultu.
    void DeskKeepAbove(IntPtr host) {
        var me=new WindowInteropHelper(pult).Handle;
        for(IntPtr h=GetWindow(me,3),n=IntPtr.Zero;h!=IntPtr.Zero && n.ToInt64()<400;h=GetWindow(h,3),n=new IntPtr(n.ToInt64()+1))   // GW_HWNDPREV
            if(h==host) return;   // okno už je nad pultem
        SetWindowPos(me,host,0,0,0,0,0x13);   // NOSIZE|NOMOVE|NOACTIVATE, pult hned pod oknem
    }

    // Okno ze stolu pryč (jiná session, jiný režim, velín vypnutý, konec Abyssy).
    void DeskRelease() {
        var host=deskHost;
        DeskTitleHide();
        deskHost=IntPtr.Zero;deskShowsTerm=false;   // vestavěný terminál zůstane připojený, jen schovaný (výška stolu 0)
        if(velinMiddle!=null && velinMiddle.RowDefinitions[0].Height.Value!=0) velinMiddle.RowDefinitions[0].Height=new GridLength(0);
        if(host==IntPtr.Zero || !IsWindow(host)) return;
        if(VelinSetting("ostatni","monitor")=="slozit") { ShowWindowAsync(host,7);return; }   // SW_SHOWMINNOACTIVE
        // Zpátky, kde bylo; leželo-li dřív pod pultem (hlavní monitor), dostane místo na druhém monitoru.
        deskSaved.show=deskSaved.show==2 || deskSaved.show==6 || deskSaved.show==7?1:deskSaved.show;
        SetWindowPlacement(host,ref deskSaved);
        VelinPlaceTerminal(host);
    }

    // Klik na svitek session (uživatel 7. 12. 2026: „když kliknu na svitek, mohl by mi terminál s tou session skočit na stůl“):
    // ve velínu v režimu Okno přesune její okno na stůl hned; FocusSession ho pak jen dá dopředu (na stole ho nepřesouvá).
    // Vrací true, když session leží ve vestavěném terminálu (pak se už žádné okno dopředu nedává, FocusSession netřeba).
    // focus=false: session přišla sama (DeskPullNew) – klávesnice zůstane, kde je.
    bool DeskTake(string key,bool focus=true) {
        SessionInfo s;
        if(!DeskAvailable || TermMode()!="okno" || !velinLive || !sessions.TryGetValue(key,out s)) return false;
        if(DeskEmbedded(s)) { deskKey=key;deskByClick=true;deskTaken=DateTime.UtcNow;if(focus) deskTerm.FocusTerminal();return true; }
        var host=TermTextHost(s);
        if(host==IntPtr.Zero) return false;   // okno neznám / vpředu jiná záložka: zůstane původní chování
        deskKey=key;deskByClick=true;deskTaken=DateTime.UtcNow;
        DeskFrame(host);
        return false;
    }

    // Má na stole zůstat session, kterou sis vytáhl klikem nebo která přišla sama? (uživatel 23. 12. 2026: „terminály se pořád
    // neschovají, pokud nic nečeká“.) Zůstane, dokud něco od tebe chce (řádek ve skupině „Čeká na tebe“; hotová se nepočítá)
    // nebo pracuje (i přes pomocníky). Doběhlá odejde po chvíli klidu (calm = velin.txt „klid-stolu“, výchozí 60 vteřin),
    // ať stihneš dočíst konec. Prázdný Claude čeká na první zadání nejvýš 10 minut. Že v ní píšeš nebo se čeká na nástupce,
    // hlídá až PultTerminalFrame. Samostatně kvůli testu.
    internal static bool DeskStays(bool waits,bool prompted,bool idle,int children,double quiet,double calm) {
        return waits || !idle || children>0 || quiet<Math.Max(prompted?5:600,calm);   // aspoň 5 s: řádek se zapisuje chvilku po doběhnutí
    }
    // Kolik vteřin se se session na stole nic nedělo: od doběhnutí, od vytažení na stůl a od posledního psaní či posunu v ní.
    // Myš nad terminálem = čteš si ho; po 10 minutách bez jakéhokoli vstupu už u počítače nejspíš nejsi.
    double DeskQuiet(SessionInfo s) {
        double quiet=Math.Min((DateTime.UtcNow-s.Changed).TotalSeconds,(DateTime.UtcNow-deskTaken).TotalSeconds);
        if(!deskShowsTerm || deskTerm==null) return quiet;
        if(deskTerm.MouseOver && IdleSeconds()<600) return 0;
        return Math.Min(quiet,deskTerm.QuietSeconds);
    }

    // Pracuje uživatel zrovna v session na stole? (22. 12. 2026: „nová session mi vymění svitek pod rukou“.) Ano = psal nebo
    // posouval v ní před chvílí (velin.txt „klid-stolu“ = vteřiny, výchozí 60), nebo v ní má rozepsaný text. Rozepsané drží
    // nejvýš 10 minut: klávesu volby v dialogu („1“) od začátku věty poznat nejde a stůl by jinak zůstal stát napořád.
    double DeskCalm {
        get {
            double v;   // vlastní rozsah: VelinNumber je na šířky a hodnoty pod 200 zahazuje
            return double.TryParse(VelinSetting("klid-stolu",""),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v) && v>=0 && v<=3600?v:60;
        }
    }
    bool DeskBusy(double calm) {
        if(deskShowsTerm && deskTerm!=null) return deskTerm.QuietSeconds<calm || (deskTerm.Draft && deskTerm.QuietSeconds<600);
        return deskHost!=IntPtr.Zero && GetForegroundWindow()==deskHost && IdleSeconds()<calm;
    }

    // Pult zrovna neukazuje žádný řádek se session (nic na tebe nečeká): okno ze stolu odejde, kromě vytaženého svitkem.
    void DeskKeep() {
        SessionInfo s;
        if((deskByClick || deskHeld) && TermMode()=="okno" && velinLive && deskKey!=null && sessions.TryGetValue(deskKey,out s) && (DeskEmbedded(s) || DeskFrame(TermTextHost(s)))) return;
        deskKey=null;deskByClick=false;
        DeskRelease();
    }

    // Klik do pultu pustí okno vytažené svitkem (uživatel 7. 12. 2026: „když kliknu jinam nebo na úkol pod terminálem, co chci
    // vidět, tak bych v tom měl normálně listovat, bylo by to intuitivní“). Dřív stůl držel svitkem vytaženou session, dokud
    // jsi nezačal psát do řádku jiné – klik na řádek ani na frontu „Po jednom“ ho nepřepnul.
    // Klik do řádku session = na stůl přijde její okno; klik jinam = stůl se vrátí k běžnému pravidlu (session, kterou pult
    // ukazuje). Klik na svitek tohle projde taky (PreviewMouseDown je dřív), ale vzápětí ho DeskTake vytáhne znovu.
    void DeskClickInPult(object sender,System.Windows.Input.MouseButtonEventArgs e) {
        if(OnDeskTitle(e.OriginalSource as DependencyObject)) return;
        string clicked=PultRowKeyAt(e.OriginalSource as DependencyObject);
        // Klik na kartu přepne stůl vždy, nejen po vytažení svitkem (quest 169: klik na kartu jiné session okno nepřepnul).
        if(!deskByClick && (clicked==null || clicked==deskKey)) return;
        deskByClick=false;
        SessionInfo s;
        if(clicked!=null && sessions.TryGetValue(clicked,out s)) {
            deskKey=clicked;
            // Hotová session stůl sama nedostane, klik na její řádek ji tam ale dá – na chvíli, jako klik na svitek.
            if(!deskWaiting.Contains(clicked)) { deskByClick=true;deskTaken=DateTime.UtcNow; }
        }
        pult.Dispatcher.BeginInvoke(new Action(PultFrame),System.Windows.Threading.DispatcherPriority.Input);
    }

    // Ke kterému řádku pultu patří místo kliknutí (null = mimo řádky). Text v odstavcích (Run, Hyperlink) není ve vizuálním
    // stromu, proto se jde i přes logický.
    string PultRowKeyAt(DependencyObject at) {
        for(int guard=0;at!=null && guard<200;guard++) {
            foreach(var pair in pultRows) if(pair.Value.View==at) return pair.Key;
            at=at is Visual || at is System.Windows.Media.Media3D.Visual3D?VisualTreeHelper.GetParent(at)??LogicalTreeHelper.GetParent(at):LogicalTreeHelper.GetParent(at);
        }
        return null;
    }

    bool IsDeskHost(IntPtr h) { return h!=IntPtr.Zero && h==deskHost; }

    double VelinNumberPercent(string name,double fallback) {
        double v;
        return double.TryParse(VelinSetting(name,""),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v) && v>=20 && v<=85?v:fallback;
    }
}
