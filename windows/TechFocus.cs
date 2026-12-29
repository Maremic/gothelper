using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Režim soustředění v technické verzi a u schované Abyssy (uživatel 7. 12. 2026: „režim soustředění by bylo fajn nějak
// decentně udělat taky v podobném stylu“). Kletba (Haunt.cs) s chapadly a inkoustem potřebuje postavu. Bez ní se dřív
// nekreslilo nic – ale odpočet běžel dál a okno se po čase samo minimalizovalo/zavřelo bez jakéhokoli varování.
//
// Co se ukáže místo inkoustu:
//  • Před kletbou: dok v rohu píše „mimo práci · kletba za 40 s“ (žádné okno navíc).
//  • Kletba: kolem cizího okna vyroste od rohů tenká linka (barva technické verze → čekání → nebezpečí, jak se blíží konec)
//    a v pravém horním rohu okna štítek „soustředění · minimalizuji za 23 s“. Klikání prochází skrz, nic nepřekrývá.
//  • Překresluje se jen 2× za sekundu (linka roste po krocích), žádná stálá animace → šetří procesor.
// Délka a co se s oknem stane (minimalizovat / zavřít) se nastavují jako dřív v „Pracovní okna a nastavení“.
partial class Abyssa {
    Window techFocusWindow;
    TechFocusSurface techFocusSurface;
    double techFocusNext;

    sealed class TechFocusSurface : FrameworkElement {
        internal double Progress;
        internal Brush Line=Brushes.OrangeRed,Wash=Brushes.Transparent,Text=Brushes.Ivory,Panel=Brushes.Black;
        internal string Label="";
        internal FontFamily Font=new FontFamily("Consolas");
        protected override void OnRender(DrawingContext dc) {
            double w=ActualWidth,h=ActualHeight;
            if(w<4 || h<4) return;
            dc.DrawRectangle(Wash,null,new Rect(0,0,w,h));
            // Linka roste z každého rohu podél obou stran; při plné kletbě obepíná celé okno.
            double p=Math.Max(.06,Math.Min(1,Progress));
            double lx=w/2*p,ly=h/2*p;
            var pen=new Pen(Line,2);pen.Freeze();
            var g=new StreamGeometry();
            using(var c=g.Open()) {
                foreach(var corner in new[]{new Point(1,1),new Point(w-1,1),new Point(1,h-1),new Point(w-1,h-1)}) {
                    double dx=corner.X<w/2?lx:-lx,dy=corner.Y<h/2?ly:-ly;
                    c.BeginFigure(new Point(corner.X+dx,corner.Y),false,false);
                    c.LineTo(corner,true,false);
                    c.LineTo(new Point(corner.X,corner.Y+dy),true,false);
                }
            }
            g.Freeze();
            dc.DrawGeometry(null,pen,g);
            if(Label.Length==0) return;
            var text=new FormattedText(Label,System.Globalization.CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                new Typeface(Font,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),12.5,Text,1.0);
            double tx=Math.Max(6,w-text.Width-22),ty=10;
            dc.DrawRectangle(Panel,pen,new Rect(tx-8,ty-4,text.Width+16,text.Height+8));
            dc.DrawText(text,new Point(tx,ty));
        }
    }

    // Volá se ze schovaného snímku (TuckFrame). Kreslí, jen když kletba opravdu běží na cizím okně.
    void TechFocusFrame() {
        bool show=focusMode && cursed && !editing && !sessionLocked && host!=IntPtr.Zero && !work.ContainsKey(host) && !IsIconic(host);
        Bounds rect;
        if(!show || !VisibleFrame(host,out rect)) { if(techFocusWindow!=null && techFocusWindow.IsVisible) techFocusWindow.Hide();return; }
        if(Now<techFocusNext && techFocusWindow!=null && techFocusWindow.IsVisible) return;
        techFocusNext=Now+.5;
        if(techFocusWindow==null) {
            techFocusSurface=new TechFocusSurface { IsHitTestVisible=false,Font=techFont };
            techFocusWindow=ClickThrough(techFocusSurface);techFocusWindow.Topmost=true;
        }
        double progress=Math.Min(1,Spread/SpreadSeconds);
        int left=(int)Math.Ceiling(Math.Max(0,SpreadSeconds-Spread));
        // Barva: akcent → čekání (polovina) → nebezpečí (poslední čtvrtina).
        techFocusSurface.Line=progress>=.75?Tone("riziko-nebezpeci"):progress>=.5?Tone("stav-ceka"):TechMode?Tone("tech-linka"):Tone("karta-okraj");
        var line=((SolidColorBrush)techFocusSurface.Line).Color;
        var wash=new SolidColorBrush(Color.FromArgb((byte)(10+22*progress),line.R,line.G,line.B));wash.Freeze();
        techFocusSurface.Wash=wash;
        techFocusSurface.Panel=TechMode?Tone("tech-podklad"):Tone("pult-papir");
        techFocusSurface.Text=TechMode?Tone("tech-text"):Brushes.Ivory;
        string what=ending==Ending.Minimize?"minimalizuji":"zavřu";
        techFocusSurface.Label=left>0?"◉ soustředění · "+what+" za "+left+" s":"◉ soustředění · zpátky k práci";
        techFocusSurface.Progress=progress;
        var scale=HwndSource.FromHwnd(new WindowInteropHelper(techFocusWindow).EnsureHandle()).CompositionTarget.TransformFromDevice;
        var area=Forms.Screen.FromHandle(host).WorkingArea;
        double l=Math.Max(area.Left,rect.Left)*scale.M11,t=Math.Max(area.Top,rect.Top)*scale.M22;
        double r=Math.Min(area.Right,rect.Right)*scale.M11,b=Math.Min(area.Bottom,rect.Bottom)*scale.M22;
        if(r-l<20 || b-t<20) { techFocusWindow.Hide();return; }
        techFocusWindow.Width=r-l;techFocusWindow.Height=b-t;
        Place(techFocusWindow,l,t);
        techFocusSurface.InvalidateVisual();
    }

    void TechFocusHide() { if(techFocusWindow!=null && techFocusWindow.IsVisible) techFocusWindow.Hide(); }

    // Text pro dok, dokud kletba ještě nezačala (null = nic se nehlídá).
    string TechFocusHint() {
        if(!focusMode || cursed || away<=0 || homeTime>0) return null;
        int left=(int)Math.Ceiling(Math.Max(0,limit-away));
        return left>0?T("mimo práci · kletba za {0} s",left):null;
    }
}
