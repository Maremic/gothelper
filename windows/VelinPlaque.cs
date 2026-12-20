using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Forms=System.Windows.Forms;

// Plaketa nad stolem velínu (uživatel 15. 12. 2026: „zelený štítek nad terminálem na stole k velínu nepasuje a zakrývá
// názvy záložek Windows Terminalu“, quest 158; z náhledu vybral variantu A „smaragdová plaketa“).
// Co to dělá pro uživatele: okno terminálu na stole velínu (VelinDesk.cs) má nad sebou místo štítku (Terminals.cs) kovovou
// plaketu se zkosenými konci, „přinýtovanou“ uprostřed horní hrany rámu: pečeť pultu, název session · stav · složka
// a svítící tečka v barvě stavu. Stůl se posune dolů o výšku plakety, takže plaketa leží NAD oknem a lišta záložek
// zůstane volná. Při najetí myší štítek i plaketa zprůhlední (jsou průchozí pro kliknutí, takže jde kliknout „skrz“).
// Skiny: pečeť je obrázek pult-pecet.png ze skinu (DecorArt, technická verze ho nemá → místo ní znak skinu), barvy jdou
// z tónů (Tones.cs: ramecek-terminalu, karta-okraj, pult-titulek, stav-*), tedy i z barvy.* ve skin.txt a z barvy.txt.
// Nastavení ve velin.txt (čte se při zapnutí velínu / otevření pultu):
//   stitek = plaketa | puvodni          puvodni = dřívější zelený štítek (padá na záložky)
//   stitek-vyska = 30                   výška plakety v bodech (20–48)
//   stitek-pruhlednost = 25             neprůhlednost štítku pod myší v procentech (0 = zmizí, 100 = nezprůhlední);
//                                       platí i pro štítky oken mimo velín
partial class Abyssa {
    bool velinPlaqueOn=true;
    double velinPlaqueHeight=30,tabHoverOpacity=.25;

    // Volá ApplyVelin.
    void ReadPlaqueSettings() {
        velinPlaqueOn=VelinSetting("stitek","plaketa")!="puvodni";
        velinPlaqueHeight=VelinNumberIn("stitek-vyska",30,20,48);
        tabHoverOpacity=VelinNumberIn("stitek-pruhlednost",25,0,100)/100;
    }
    double VelinNumberIn(string name,double fallback,double min,double max) {
        double v;
        return double.TryParse(VelinSetting(name,""),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v) && v>=min && v<=max?v:fallback;
    }

    // Okno leží na stole a má mít plaketu (jinak obyčejný štítek).
    bool PlaqueFor(IntPtr target) { return velinPlaqueOn && DeskAvailable && IsDeskHost(target); }
    // O kolik níž začíná stůl, aby se plaketa vešla nad okno (VelinDesk.cs DeskFrame).
    double DeskTopMargin { get { return velinPlaqueOn && framesEnabled?velinPlaqueHeight+2:8; } }

    // Barvy plakety teď (paleta, skin, barvy.txt).
    sealed class PlaqueLook {
        internal Color Metal;            // kov plakety (ramecek-terminalu)
        internal Brush Rim,Text,Dim;     // lem (karta-okraj), písmo (pult-titulek), oddělovače a složka
        internal ImageSource Seal;       // pečeť skinu, nebo null
        internal string Mark;            // znak skinu místo pečeti
    }
    // Pečeť se načte jednou: změna skinu Abyssu restartuje (Skins.cs), barvy se berou pokaždé (Tone má mezipaměť).
    ImageSource plaqueSeal;bool plaqueSealRead;
    PlaqueLook PlaqueLookNow() {
        if(!plaqueSealRead) { plaqueSealRead=true;plaqueSeal=DecorArt("pult-pecet.png"); }
        return new PlaqueLook { Metal=Tone("ramecek-terminalu").Color,Rim=Tone("karta-okraj"),Text=Tone("pult-titulek"),Dim=Tone("pult-tlumene"),
            Seal=plaqueSeal,Mark=SkinValue("znak","🐙") };
    }
    // Barva stavu jako v pultu: pracuje = žlutá, ptá se/čeká na volbu = fialová, hotovo = zelená, na pozadí = tlumená.
    SolidColorBrush PlaqueStateTone(string state) {
        return Tone(state=="working"?"stav-ceka":state=="waiting"?"stav-otazka":state=="background"?"pult-tlumene":"stav-hotovo");
    }

    // Prvky plakety; drží je TerminalFrame, Terminals.cs je jen vyměňuje za obyčejný štítek.
    internal sealed class Plaque {
        internal Grid Root;
        internal PlaqueShape Shape;
        internal Image Seal;
        internal TextBlock Label;
        internal Ellipse Dot;
        internal string Signature;
    }

    static Plaque BuildPlaque(double height) {
        var p=new Plaque();
        p.Shape=new PlaqueShape { IsHitTestVisible=false };
        p.Seal=new Image { Width=height-6,Height=height-6,Margin=new Thickness(0,0,7,0),VerticalAlignment=VerticalAlignment.Center };
        p.Label=new TextBlock { FontSize=Math.Round(height*.44,1),FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,
            VerticalAlignment=VerticalAlignment.Center };
        p.Dot=new Ellipse { Width=Math.Round(height*.3),Height=Math.Round(height*.3),Margin=new Thickness(9,0,0,0),VerticalAlignment=VerticalAlignment.Center,
            Effect=new DropShadowEffect { ShadowDepth=0,BlurRadius=8,Opacity=.9 } };
        var row=new StackPanel { Orientation=Orientation.Horizontal,Margin=new Thickness(height*.25,0,height*.6,1) };
        row.Children.Add(p.Seal);row.Children.Add(p.Label);row.Children.Add(p.Dot);
        p.Root=new Grid { Height=height,IsHitTestVisible=false,HorizontalAlignment=HorizontalAlignment.Left };
        p.Root.Children.Add(p.Shape);p.Root.Children.Add(row);
        return p;
    }
    // Tvar plakety se zkosenými konci; kreslí se podle skutečné šířky (podle délky textu), zkosení zůstává stejné.
    internal sealed class PlaqueShape : FrameworkElement {
        internal Brush Fill;internal Pen Rim;
        internal void Paint(Brush fill,Brush rim) { Fill=fill;Rim=new Pen(rim,1);Rim.Freeze();InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc) {
            double w=ActualWidth,h=ActualHeight,c=Math.Min(h*.35,w/4),m=.5;   // zkosení; půl bodu dovnitř, ať lem není useknutý
            if(w<=0 || h<=0 || Fill==null) return;
            var g=new StreamGeometry();
            using(var ctx=g.Open()) {
                ctx.BeginFigure(new Point(c,m),true,true);
                ctx.LineTo(new Point(w-c,m),true,false);ctx.LineTo(new Point(w-m,h/2),true,false);ctx.LineTo(new Point(w-c,h-m),true,false);
                ctx.LineTo(new Point(c,h-m),true,false);ctx.LineTo(new Point(m,h/2),true,false);
            }
            g.Freeze();
            dc.DrawGeometry(Fill,Rim,g);
        }
    }

    // Obsah plakety: pečeť, název · stav · 📁 složka (+N session ve stejném okně), tečka v barvě stavu.
    // Vrací true, když se obsah změnil (Terminals.cs pak plaketu znovu vycentruje).
    static bool FillPlaque(Plaque p,PlaqueLook look,string name,string state,SolidColorBrush stateTone,string where,int more,double maxWidth) {
        string signature=name+"|"+state+"|"+where+"|"+more+"|"+look.Metal+"|"+stateTone.Color+"|"+(look.Seal!=null)+"|"+(int)maxWidth;
        if(p.Signature==signature) return false;
        p.Signature=signature;
        // Kov: světlejší nahoře, tmavší dole (jako v náhledu), lem v barvě karet. Skiny mají rámeček terminálu často světlý
        // (rytíř, kostlivec, čaroděj), světlé písmo by na něm nebylo vidět: tělo plakety se proto ztmaví na nízký jas
        // a barva skinu zůstane v lesku nahoře.
        var body=Deep(look.Metal);
        p.Shape.Paint(new LinearGradientBrush(new GradientStopCollection {
            new GradientStop(Mix(body,look.Metal,.5),0),new GradientStop(body,.55),new GradientStop(Mix(body,Colors.Black,.4),1) },90),look.Rim);
        p.Seal.Source=look.Seal;p.Seal.Visibility=look.Seal!=null?Visibility.Visible:Visibility.Collapsed;
        p.Label.Foreground=look.Text;
        p.Label.MaxWidth=Math.Max(80,maxWidth);
        p.Label.Inlines.Clear();
        if(look.Seal==null) p.Label.Inlines.Add(new Run(look.Mark+" "));
        p.Label.Inlines.Add(new Run(name));
        p.Label.Inlines.Add(new Run("  ·  ") { Foreground=look.Dim });
        p.Label.Inlines.Add(new Run(state) { Foreground=stateTone,FontWeight=FontWeights.Bold });
        if(!string.IsNullOrEmpty(where)) p.Label.Inlines.Add(new Run("  ·  📁 "+where) { Foreground=look.Dim,FontWeight=FontWeights.Normal });
        if(more>0) p.Label.Inlines.Add(new Run("  +"+more) { Foreground=look.Dim });
        p.Dot.Fill=stateTone;
        ((DropShadowEffect)p.Dot.Effect).Color=stateTone.Color;
        return true;
    }
    // Stejný odstín, ale tmavý: jas nejvýš 0,22 (Abyssina zelená #1E4234 má 0,22 a zůstane, jak je; rytířova modrá 0,6 ztmavne).
    static Color Deep(Color c) {
        double lum=(.2126*c.R+.7152*c.G+.0722*c.B)/255;
        return lum<=.225?c:Mix(c,Colors.Black,1-.22/lum);
    }
    static Color Mix(Color a,Color b,double t) {
        return Color.FromArgb(a.A,(byte)(a.R+(b.R-a.R)*t),(byte)(a.G+(b.G-a.G)*t),(byte)(a.B+(b.B-a.B)*t));
    }

    // Štítek pod myší zprůhlední (rozhodnutí 14. 12. 2026, quest 158). Okénko je průchozí pro kliknutí, takže se o myši nedozví
    // samo – zjišťuje se poloha kurzoru proti obdélníku okénka (každý snímek rámečku, ~50 ms).
    void FadeTabUnderMouse(Window tab,UIElement content,double normal) {
        Bounds r;
        if(!tab.IsVisible || !GetWindowRect(new System.Windows.Interop.WindowInteropHelper(tab).Handle,out r)) return;
        var m=Forms.Control.MousePosition;
        double want=m.X>=r.Left && m.X<r.Right && m.Y>=r.Top && m.Y<r.Bottom?Math.Min(normal,tabHoverOpacity):normal;
        if(Math.Abs(content.Opacity-want)>.01) content.Opacity=want;
    }
}
