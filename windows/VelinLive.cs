using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Velín: živý terminál v pultu a terminály mimo pult (uživatel 7. 12. 2026: „skáčou nad něj okna terminálu … úplně ideálně
// by mohl být aktuální pokaždé vidět uprostřed pultu místo výtažku skutečný terminál, abych viděl i jak to tam odešlo“).
//
// 1) Živý obraz: nad polem pro odpověď aktuální session (té, ke které patří „Terminál“ v pultu, PultTerminal.cs) je
//    skutečné okno jejího terminálu – jako náhled oken na hlavním panelu Windows nebo v Alt+Tab (DWM thumbnail, standard
//    Windows: obraz kreslí sám systém, živě, i když okno leží vzadu nebo na druhém monitoru). Je to jen obraz: píše se
//    dál do pole pultu, klik na obraz = Ukázat. Okno se do pultu NEvkládá (SetParent cizího okna rozbíjí klávesnici,
//    kreslení i DPI a Windows Terminal ho nepodporuje).
//    Kdy se místo obrazu ukáže přepis (výtažek z rozhovoru jako dřív): okno je složené na liště (Windows pak obraz
//    nemá), v okně je vpředu jiná záložka (obraz by ukázal cizí session), nebo okno session ještě neznám.
// 2) Aktuální session svítí i mezi svitky vlevo (stejně jako svitek okna, ve kterém zrovna jsi).
// 3) Terminál, který se dostane dopředu na hlavní monitor (pod pult), se hned přesune na druhý monitor (VelinGuardFrame).
// Jen ve velínu se sloupci (Velin.cs). Vypnutí obrazu: v velin.txt „nahled = prepis“ (výchozí „zivy“).
partial class Abyssa {
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr destination,IntPtr source,out IntPtr thumbnail);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail,ref ThumbProps props);
    [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail,out ThumbSize size);
    [StructLayout(LayoutKind.Sequential)] struct ThumbSize { public int X,Y; }
    [StructLayout(LayoutKind.Sequential)] struct ThumbProps {
        public int Flags; public Bounds Destination,Source; public byte Opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool Visible;
        [MarshalAs(UnmanagedType.Bool)] public bool ClientOnly;
    }

    bool velinActive;          // velín zapnutý a pult v něm (ApplyVelin / SetVelin), ať se soubor nečte v každém snímku
    bool velinLive=true;       // velin.txt „nahled“
    string pultCurrentKey;     // aktuální session pultu (PultTerminalFrame)
    IntPtr liveThumb,liveSource;
    Border liveSpot;
    Bounds liveShown;
    bool liveForce;

    // Z PultTerminalFrame: true = ukazuje se živý obraz (přepis se schová), false = přepis jako dřív. note = proč ne.
    bool VelinLiveFrame(SessionInfo s,out string note) {
        note=null;
        if(!VelinDocked || !velinLive) { VelinLiveHide();return false; }
        IntPtr host;
        if(!sessionHosts.TryGetValue(s.Key,out host) || !IsWindow(host)) note="okno session zatím neznám";
        else if(IsIconic(host)) note="okno je složené na liště, živý obraz má jen nesložené okno";
        else if(WrongTab(s,host)!=null) note="v jejím okně je vpředu jiná záložka";
        if(note!=null) { VelinLiveHide();return false; }
        if(liveSpot==null) {
            liveSpot=new Border { Background=Brushes.Black,BorderBrush=PultRim,BorderThickness=new Thickness(1),Height=320,Cursor=Cursors.Hand,
                ToolTip="Živý obraz okna session (jako náhled na hlavním panelu). Píše se dál do pole pod ním. Klik = Ukázat okno." };
            liveSpot.MouseLeftButtonUp+=delegate { if(pultCurrentKey!=null) FocusSession(pultCurrentKey); };
            // Posun pultu, změna velikosti, přestavení řádku: obraz musí jet s místem, které mu patří.
            liveSpot.LayoutUpdated+=delegate { VelinLivePlace(); };
        }
        var panel=termView.Child as Panel;
        if(panel!=null && liveSpot.Parent!=panel) {
            var old=liveSpot.Parent as Panel;if(old!=null) old.Children.Remove(liveSpot);
            panel.Children.Insert(Math.Min(1,panel.Children.Count),liveSpot);   // hned pod hlavičku „Terminál“
        }
        liveSpot.Visibility=Visibility.Visible;
        if(liveSource!=host) {
            VelinLiveRelease();
            if(DwmRegisterThumbnail(new WindowInteropHelper(pult).Handle,host,out liveThumb)!=0) { liveThumb=IntPtr.Zero;note="Windows obraz okna nedal";liveSpot.Visibility=Visibility.Collapsed;return false; }
            liveSource=host;
        }
        // Výška podle tvaru okna (obraz se nedeformuje), nejvýš 60 % pultu.
        ThumbSize size;
        if(DwmQueryThumbnailSourceSize(liveThumb,out size)==0 && size.X>0 && liveSpot.ActualWidth>20) {
            double h=Math.Min(pult.ActualHeight*.6,(liveSpot.ActualWidth-2)*size.Y/size.X+2);
            if(Math.Abs(liveSpot.Height-h)>1) liveSpot.Height=Math.Max(120,h);
        }
        liveForce=true;   // přepočítat i bez změny rozvržení (okno terminálu mohlo změnit velikost)
        VelinLivePlace();
        return true;
    }

    // Kam DWM obraz nakreslí: místo liveSpot v pultu, oříznuté na viditelnou část seznamu (posunutý seznam by jinak
    // nechal obraz viset přes lištu s tlačítky). Ořízne se i zdroj, ať se obraz nesmrskne, ale jen zakryje.
    void VelinLivePlace() {
        if(liveThumb==IntPtr.Zero || pult==null) return;
        if(liveSpot==null || !liveSpot.IsVisible) {
            // Místo zmizelo (řádek se přestavil, pult se přepnul): obraz schovat, jinak by visel na starém místě.
            if(liveShown.Right>liveShown.Left) { var off=new ThumbProps { Flags=8,Visible=false };DwmUpdateThumbnailProperties(liveThumb,ref off);liveShown=new Bounds(); }
            return;
        }
        try {
            var device=PresentationSource.FromVisual(pult).CompositionTarget.TransformToDevice;
            var spot=liveSpot.TransformToAncestor(pult).TransformBounds(new Rect(1,1,Math.Max(0,liveSpot.ActualWidth-2),Math.Max(0,liveSpot.ActualHeight-2)));
            var clip=spot;
            DependencyObject up=VisualTreeHelper.GetParent(liveSpot);
            while(up!=null && !(up is ScrollViewer)) up=VisualTreeHelper.GetParent(up);
            var list=up as ScrollViewer;
            if(list!=null) clip.Intersect(list.TransformToAncestor(pult).TransformBounds(new Rect(0,0,list.ViewportWidth,list.ViewportHeight)));
            ThumbSize size;
            if(DwmQueryThumbnailSourceSize(liveThumb,out size)!=0 || size.X<=0 || spot.Width<=0) return;
            var p=new ThumbProps { Flags=1|2|4|8|0x10,Opacity=255,ClientOnly=false,Visible=!clip.IsEmpty && clip.Width>4 && clip.Height>4 };
            if(p.Visible) {
                p.Destination=new Bounds { Left=(int)(clip.Left*device.M11),Top=(int)(clip.Top*device.M22),Right=(int)(clip.Right*device.M11),Bottom=(int)(clip.Bottom*device.M22) };
                double sx=size.X/spot.Width,sy=size.Y/spot.Height;
                p.Source=new Bounds { Left=(int)((clip.Left-spot.Left)*sx),Top=(int)((clip.Top-spot.Top)*sy),Right=(int)((clip.Right-spot.Left)*sx),Bottom=(int)((clip.Bottom-spot.Top)*sy) };
            }
            if(!liveForce && p.Destination.Left==liveShown.Left && p.Destination.Top==liveShown.Top && p.Destination.Right==liveShown.Right && p.Destination.Bottom==liveShown.Bottom
               && p.Visible==(liveShown.Right>liveShown.Left)) return;
            liveForce=false;
            liveShown=p.Visible?p.Destination:new Bounds();
            DwmUpdateThumbnailProperties(liveThumb,ref p);
        } catch(InvalidOperationException) {}   // liveSpot právě vypadl z pultu (přestavení řádku)
    }

    void VelinLiveHide() {
        VelinLiveRelease();
        if(liveSpot!=null) liveSpot.Visibility=Visibility.Collapsed;
    }
    void VelinLiveRelease() {
        if(liveThumb!=IntPtr.Zero) DwmUnregisterThumbnail(liveThumb);
        liveThumb=IntPtr.Zero;liveSource=IntPtr.Zero;liveShown=new Bounds();
    }

    // Hlídač: okno session, které se dostalo dopředu na hlavní monitor (pod velín), přesune na druhý monitor
    // (místo z velin.txt „terminal“, VelinPlaceTerminal). Každé okno jen jednou za aktivaci – když si ho pak sám
    // přetáhneš zpátky, nepřetahuje se s tebou. S jedním monitorem nic nedělá (není kam).
    IntPtr velinGuarded;
    double velinGuardNext;
    void VelinGuardFrame() {
        if(!velinActive || Now<velinGuardNext) return;
        velinGuardNext=Now+.25;
        var front=GetForegroundWindow();
        if(front==velinGuarded) return;
        velinGuarded=front;
        if(front==IntPtr.Zero || IsDeskHost(front) || Forms.Screen.AllScreens.Length<2 || !sessionHosts.ContainsValue(front)) return;   // okno na stole patří na hlavní monitor
        VelinPlaceTerminal(front);
    }
}
