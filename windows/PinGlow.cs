using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Ozdoba připnutých oken (uživatel 7. 12. 2026: „u Technické Abyssy potřebuju nějaký indikátor, že je okno připnuté …
// neonové podsvícení s nastavitelnou intenzitou; u Abyssy a dalších skinů by bylo fajn vybrat si kouř, nebo neon“).
// Připnuté okno = okno, které Abyssa drží nad ostatními (Okna → Připnout okna). Dřív ho poznal jen kouř kolem okna,
// a ten technická verze vypínala – připnutí tam nebylo vidět vůbec.
//
// Volba (Vzhled → Připnutá okna), soubor %LOCALAPPDATA%\Gothelper\pripnuta-ozdoba.txt, řádky klíč=hodnota:
//   styl=kour | neon | signal | poskozeny | sum | nic
//                               výchozí podle skinu: skin.txt „pripnuta = …“, jinak technická verze neon (s efektem
//                               Corrupted signal), ostatní kouř
//                               signal / poskozeny / sum = „corrupted“ varianty (uživatel 7. 12.: „futuristic corrupted feel,
//                               decentně, aby to kolegu s technickým stylem neuráželo“ → volitelné, výchozí beze změny):
//                               signal = linka + posunutá kopie v doplňkové barvě, poskozeny = výpadky, ujetý kousek,
//                               závorky v rozích, sum = řádkování místo záře a štítek „PIN // 0x..“
//   styl=mix                    každé připnuté okno (i přehrávač) dostane jinou corrupted variantu (signál, poškozený, šum),
//                               barva a intenzita stejné → okna pod Abyssinou kontrolou jsou různá, ale jako jedna rodina
//                               (uživatel 7. 12.: „každé okno jiné, ale vlastně sjednocené“). Okno si variantu drží,
//                               dokud je připnuté; nové dostane tu, které je teď nejméně.
//   zaskubnuti=ano | ne         poškozený rám jednou za 40 s krátce cukne (jediný pohyb; výchozí ano)
//   intenzita=0–100             síla kouře (krytí) i neonu (jas záře); výchozí = dřívější krytí mlhy (fog-opacity.txt)
//   soustredeni=20              o kolik procent neon zesílí, když běží režim soustředění (Focus.cs): připnuté okno je
//                               to, na čem pracuješ, tak je v soustředění vidět víc; 0 = beze změny
// Barva neonu: klíč „pripnuto-neon“ (Tones.cs, přepíše se v barvy.txt); v technické verzi záře zvoleného akcentu.
// V tichém efektu technické verze (Tech.cs) jen tenká linka bez záře.
//
// Proč takhle: neon je statický (žádná animace) a kreslí se do 4 úzkých průhledných proužků kolem okna, stejně jako
// rámeček terminálu (Terminals.cs). Průhledné okno WPF se překresluje celé na procesoru, takže velké okno přes celý
// terminál nebo pohyblivá záře by stály procenta procesoru; proužky se jen posunou, když se okno pohne.
// Proužky leží VNĚ okna, rámeček terminálu Clauda je UVNITŘ – u připnutého terminálu se nepřekrývají.
partial class Abyssa {
    string PinLookPath { get { return Path.Combine(Path.GetDirectoryName(memory),"pripnuta-ozdoba.txt"); } }
    string pinStyle;            // null = ještě nenačteno
    int pinIntensity=-1,pinFocusBoost=20;

    // kour / neon / nic
    string PinStyle { get { if(pinStyle==null) LoadPinLook();return pinStyle; } }
    int PinIntensity { get { if(pinStyle==null) LoadPinLook();return pinIntensity; } }

    // Úprava v Notepadu se projeví do pár sekund (hlídá se čas změny souboru, ne obsah).
    DateTime pinLookStamp;double nextPinLookCheck;
    void ReloadPinLookIfChanged() {
        if(Now<nextPinLookCheck) return;
        nextPinLookCheck=Now+2;
        try {
            var stamp=File.Exists(PinLookPath)?File.GetLastWriteTimeUtc(PinLookPath):DateTime.MinValue;
            if(stamp!=pinLookStamp) { pinLookStamp=stamp;LoadPinLook(); }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void LoadPinLook() {
        pinStyle=SkinValue("pripnuta",TechMode?(TechGlitch?"signal":"neon"):"kour").ToLowerInvariant();pinTwitch=true;
        pinIntensity=fogOpacity;   // dřív kouř připnutých oken bral krytí mlhy – bez souboru se nic nemění
        try {
            if(File.Exists(PinLookPath))
                foreach(string raw in File.ReadAllLines(PinLookPath)) {
                    int eq=raw.IndexOf('=');
                    if(eq<0) continue;
                    string key=raw.Substring(0,eq).Trim().ToLowerInvariant(),value=raw.Substring(eq+1).Trim().ToLowerInvariant();
                    int n;
                    if(key=="styl") pinStyle=value;
                    else if(key=="intenzita" && int.TryParse(value,out n)) pinIntensity=Math.Max(0,Math.Min(100,n));
                    else if(key=="zaskubnuti") pinTwitch=!value.StartsWith("n");
                    else if(key=="soustredeni" && int.TryParse(value,out n)) pinFocusBoost=Math.Max(0,Math.Min(100,n));
                }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        if(!LineStyle(pinStyle) && pinStyle!="nic") pinStyle="kour";
    }
    void SavePinLook(string style,int intensity) {
        pinStyle=style;pinIntensity=intensity;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(PinLookPath));
            File.WriteAllLines(PinLookPath,new[]{"styl="+pinStyle,"intenzita="+pinIntensity,"soustredeni="+pinFocusBoost,"zaskubnuti="+(pinTwitch?"ano":"ne")});
            pinLookStamp=File.GetLastWriteTimeUtc(PinLookPath);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        nextMist=0;   // projevit hned, ne až při dalším kroku
    }

    // Vzhled → Připnutá okna: styl a intenzita. Nahrazuje dřívější přepínač „Kouř kolem připnutých oken a přehrávače“,
    // který se neukládal (po restartu byl zase zapnutý).
    Forms.ToolStripMenuItem PinLookMenu() {
        var menu=new Forms.ToolStripMenuItem("Připnutá okna: kouř nebo neon") {
            ToolTipText="Jak je vidět, že je okno připnuté (i přehrávač). Uloženo v pripnuta-ozdoba.txt." };
        var styles=new[]{ new[]{"kour","Kouř kolem okna"}, new[]{"neon","Neon – svítící linka"},
            new[]{"signal","Corrupted: signál – rozdvojená linka"}, new[]{"poskozeny","Corrupted: poškozený rám"},
            new[]{"sum","Corrupted: datový šum"},
            new[]{"mix","Corrupted mix – každé okno jiná varianta"}, new[]{"nic","Nic"} };
        var levels=new[]{25,50,65,80,100};
        menu.DropDownOpening+=delegate {
            while(menu.DropDownItems.Count>0) menu.DropDownItems[0].Dispose();
            foreach(var s in styles) {
                string id=s[0];
                menu.DropDownItems.Add(new Forms.ToolStripMenuItem(s[1],null,delegate { SavePinLook(id,PinIntensity); }) { Checked=PinStyle==id });
            }
            menu.DropDownItems.Add(new Forms.ToolStripSeparator());
            foreach(int level in levels) {
                int l=level;
                menu.DropDownItems.Add(new Forms.ToolStripMenuItem("Intenzita "+l+" %",null,delegate { SavePinLook(PinStyle,l); }) {
                    Checked=PinIntensity==l,Enabled=PinStyle!="nic" });
            }
            if(!levels.Contains(PinIntensity))
                menu.DropDownItems.Add(new Forms.ToolStripMenuItem("Intenzita "+PinIntensity+" % (vlastní)") { Checked=true,Enabled=false });
            menu.DropDownItems.Add(new Forms.ToolStripSeparator());
            menu.DropDownItems.Add("Upravit v Notepadu (i zesílení v soustředění)…",null,delegate {
                try {
                    if(!File.Exists(PinLookPath)) SavePinLook(PinStyle,PinIntensity);
                    System.Diagnostics.Process.Start("notepad.exe","\""+PinLookPath+"\"");
                } catch(IOException) {} catch(System.ComponentModel.Win32Exception) {}
            });
        };
        menu.DropDownItems.Add("…");   // bez položky se podnabídka neotevře; skutečný obsah se plní při otevření
        return menu;
    }

    // ── Neon a corrupted styly ───────────────────────────────────────────────────────────────────────────────
    // Všechny „linkové“ styly (neon, signal, poskozeny, sum) kreslí jeden prvek NeonEdge v každém ze 4 proužků.
    // Překresluje se jen při změně stylu, barvy, velikosti okna nebo při škubnutí – jinak WPF nic nedělá.
    static bool LineStyle(string style) { return style=="mix" || style=="neon" || style=="signal" || style=="poskozeny" || style=="sum"; }

    sealed class NeonEdge : FrameworkElement {
        internal int Side;                 // 0 nahoře, 1 dole, 2 vlevo, 3 vpravo
        internal string Look="neon",Label="";
        internal Color Main,Shift;
        internal bool Quiet,Twitch;
        internal int Seed;
        // Obdélník v souřadnicích „podél hrany / od okna ven“ (c0 = vzdálenost od okna) → skutečný obdélník proužku.
        Rect R(double a0,double len,double c0,double thick) {
            double w=ActualWidth,h=ActualHeight;
            switch(Side) {
                case 0: return new Rect(a0,Math.Max(0,h-c0-thick),Math.Max(0,len),thick);
                case 1: return new Rect(a0,c0,Math.Max(0,len),thick);
                case 2: return new Rect(Math.Max(0,w-c0-thick),a0,thick,Math.Max(0,len));
                default: return new Rect(c0,a0,thick,Math.Max(0,len));
            }
        }
        static Brush Solid(Color c,byte alpha) { var b=new SolidColorBrush(Color.FromArgb(alpha,c.R,c.G,c.B));b.Freeze();return b; }
        Brush Fade(Color c,byte near) {
            Point from=Side==0?new Point(0,1):Side==1?new Point(0,0):Side==2?new Point(1,0):new Point(0,0);
            Point to=Side==0?new Point(0,0):Side==1?new Point(0,1):Side==2?new Point(0,0):new Point(1,0);
            var g=new LinearGradientBrush(new GradientStopCollection{
                new GradientStop(Color.FromArgb(near,c.R,c.G,c.B),0),new GradientStop(Color.FromArgb((byte)(near*.3),c.R,c.G,c.B),.45),
                new GradientStop(Color.FromArgb(0,c.R,c.G,c.B),1) },from,to);
            g.Freeze();return g;
        }
        protected override void OnRender(DrawingContext dc) {
            double w=ActualWidth,h=ActualHeight;
            if(w<1 || h<1) return;
            double L=Side<2?w:h,band=Side<2?h:w;
            var core=Solid(Main,255);
            var rnd=new Random(Seed*7+Side);
            switch(Look) {
                case "signal":
                    // Rozladěný signál: linka + její kopie v doplňkové barvě, posunutá o 3 px ven a 2 px podél hrany.
                    dc.DrawRectangle(Fade(Main,90),null,new Rect(0,0,w,h));
                    dc.DrawRectangle(Solid(Shift,150),null,R(2,L-2,3,1.5));
                    dc.DrawRectangle(core,null,R(0,L,0,2));
                    break;
                case "poskozeny": {
                    // Poškozený rám: linka s 1–2 výpadky, kousek „ujel“ ven, v rozích závorky jako v HUD.
                    dc.DrawRectangle(Fade(Main,70),null,new Rect(0,0,w,h));
                    int gaps=1+rnd.Next(2);
                    var cuts=new List<double[]>();
                    for(int i=0;i<gaps;i++) cuts.Add(new[]{ L*(.15+.7*rnd.NextDouble()),4+rnd.Next(11) });
                    cuts.Sort((x,y) => x[0].CompareTo(y[0]));
                    double at=0;
                    foreach(var c in cuts) { if(c[0]>at) dc.DrawRectangle(core,null,R(at,c[0]-at,0,2));at=Math.Max(at,c[0]+c[1]); }
                    if(at<L) dc.DrawRectangle(core,null,R(at,L-at,0,2));
                    var first=cuts[0];
                    double jump=Twitch?9:5,slide=Twitch?10:4;
                    dc.DrawRectangle(core,null,R(first[0]+slide,first[1]+16,jump,2));
                    dc.DrawRectangle(Solid(Shift,170),null,R(first[0]+slide+4,(first[1]+16)*.7,jump+3,1));
                    if(Side<2) {   // horní a dolní proužek sahají přes rohy → závorky v rozích
                        var hud=new Pen(Solid(Main,230),1.5);hud.Freeze();
                        double y=Side==0?.75:h-.75,arm=Math.Min(14,band);
                        dc.DrawLine(hud,new Point(.75,y),new Point(arm,y));dc.DrawLine(hud,new Point(.75,y),new Point(.75,Side==0?Math.Min(h,arm):h-arm));
                        dc.DrawLine(hud,new Point(w-.75,y),new Point(w-arm,y));dc.DrawLine(hud,new Point(w-.75,y),new Point(w-.75,Side==0?Math.Min(h,arm):h-arm));
                    }
                    break;
                }
                case "sum": {
                    // Datový šum: místo záře řádkování (vodorovné linky po 3 px), slábne od okna ven; tenká linka; štítek.
                    if(Side<2)
                        for(double c=1;c<band;c+=3) dc.DrawRectangle(Solid(Main,(byte)(95*(1-c/band))),null,R(0,L,c,1));
                    else {
                        var fade=Fade(Main,95);
                        for(double y=0;y<h;y+=3) dc.DrawRectangle(fade,null,new Rect(0,y,w,1));
                    }
                    dc.DrawRectangle(core,null,R(0,L,0,1.2));
                    if(Side<2 && Label.Length>0 && band>=10) {
                        var text=new FormattedText(Side==0?Label:"░▒▓ SIGNAL HELD",System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                            new Typeface("Cascadia Mono, Consolas"),Math.Min(10,band-3),Side==0?Solid(Main,255):Solid(Main,120),1.0);
                        double tx=Side==0?w-text.Width-band-26:band+24,ty=(h-text.Height)/2;
                        if(tx>band) { dc.DrawRectangle(Solid(Color.FromRgb(11,11,16),235),null,new Rect(tx-5,0,text.Width+10,h));dc.DrawText(text,new Point(tx,ty)); }
                    }
                    break;
                }
                default:
                    // Neon: záře slábne od okna ven; tichý efekt technické verze = jen linka.
                    if(!Quiet) dc.DrawRectangle(Fade(Main,150),null,new Rect(0,0,w,h));
                    dc.DrawRectangle(core,null,R(0,L,0,2));
                    break;
            }
        }
    }
    sealed class NeonSet {
        internal readonly Window[] Edges=new Window[4];   // nahoře, dole, vlevo, vpravo – všechny vně okna
        internal readonly NeonEdge[] Art=new NeonEdge[4];
        internal Bounds LastBox;
        internal double LastOpacity=-1,LastBand=-1;
        internal string LastLook="";
        internal void Hide() { foreach(var w in Edges) if(w.IsVisible) w.Hide(); }
        internal void Close() { foreach(var w in Edges) w.Close(); }
    }
    readonly Dictionary<IntPtr,NeonSet> neonFrames=new Dictionary<IntPtr,NeonSet>();
    bool pinTwitch=true;   // „zaskubnuti“ v pripnuta-ozdoba.txt: poškozený rám jednou za 40 s krátce cukne

    void HideNeons() { foreach(var set in neonFrames.Values) set.Hide(); }
    void DropNeon(IntPtr h) { mixLooks.Remove(h);NeonSet set;if(neonFrames.TryGetValue(h,out set)) { neonFrames.Remove(h);set.Close(); } }

    // Volá UpdateFrameMist (Media.cs) 3× za sekundu; při klidném okně se nic nepřekresluje.
    void UpdatePinNeon(IntPtr player) {
        foreach(var h in neonFrames.Keys.ToList()) if(h!=player && !IsPin(h)) DropNeon(h);
        if(!LineStyle(PinStyle) || PinIntensity==0 || editing || sessionLocked) { HideNeons();return; }
        double opacity=PinIntensity/100.0;
        if(focusMode) opacity=Math.Min(1,opacity*(1+pinFocusBoost/100.0));
        Color color=Tone("pripnuto-neon").Color,shift=Tone("tech-posun").Color;
        // Škubnutí: jeden krok (~0,3 s) každých 40 s; překreslí se jen na začátku a na konci.
        bool twitch=pinTwitch && Now%40<.35;
        foreach(var h in pins.Keys.ToList()) if(IsPin(h) && h!=player) PaintNeon(h,opacity,color,shift,twitch);
        if(player!=IntPtr.Zero) PaintNeon(player,opacity,color,shift,twitch);
    }
    // Mix: varianta pro okno – drží se, dokud je okno připnuté; nové okno dostane variantu, které je teď nejméně.
    static readonly string[] mixOrder={"signal","poskozeny","sum"};
    readonly Dictionary<IntPtr,string> mixLooks=new Dictionary<IntPtr,string>();
    string StyleFor(IntPtr target) {
        if(PinStyle!="mix") return PinStyle;
        string look;
        if(mixLooks.TryGetValue(target,out look)) return look;
        look=mixOrder.OrderBy(v => mixLooks.Values.Count(x => x==v)).ThenBy(v => Array.IndexOf(mixOrder,v)).First();
        mixLooks[target]=look;return look;
    }
    NeonSet NewNeon(IntPtr target) {
        var set=new NeonSet();
        for(int i=0;i<4;i++) {
            set.Art[i]=new NeonEdge { Side=i,Seed=(int)((target.ToInt64()>>4)&0xFFFF),IsHitTestVisible=false,
                Label="PIN // 0x"+((target.ToInt64()>>4)&0xFF).ToString("X2") };
            set.Edges[i]=MistLayer(set.Art[i]);   // průhledné, klikání prochází skrz
        }
        return set;
    }
    void PaintNeon(IntPtr target,double opacity,Color color,Color shift,bool twitch) {
        Bounds box;
        NeonSet set;
        neonFrames.TryGetValue(target,out set);
        if(!IsWindowVisible(target) || IsIconic(target) || !VisibleFrame(target,out box) || box.Right<=box.Left || box.Bottom<=box.Top) {
            if(set!=null) set.Hide();
            return;
        }
        if(set==null) { set=NewNeon(target);neonFrames.Add(target,set); }
        string style=StyleFor(target);
        twitch=twitch && style=="poskozeny";
        bool quiet=TechQuiet;
        double band=style=="neon"&&quiet?3:style=="signal"?10:14;
        string look=style+"|"+color+"|"+shift+"|"+quiet+"|"+twitch;
        if(look!=set.LastLook) {
            set.LastLook=look;
            foreach(var a in set.Art) { a.Look=style;a.Main=color;a.Shift=shift;a.Quiet=quiet;a.Twitch=twitch;a.InvalidateVisual(); }
        }
        if(set.LastOpacity!=opacity) { set.LastOpacity=opacity;foreach(var w in set.Edges) w.Opacity=opacity; }
        bool moved=box.Left!=set.LastBox.Left || box.Top!=set.LastBox.Top || box.Right!=set.LastBox.Right || box.Bottom!=set.LastBox.Bottom || band!=set.LastBand;
        if(moved || !set.Edges[0].IsVisible) {
            set.LastBox=box;set.LastBand=band;
            var scale=HwndSource.FromHwnd(new WindowInteropHelper(set.Edges[0]).Handle).CompositionTarget.TransformFromDevice;
            double l=box.Left*scale.M11,t=box.Top*scale.M22,r=box.Right*scale.M11,b=box.Bottom*scale.M22;
            // Okno přes celou obrazovku: proužky by byly mimo monitor, tak se posunou dovnitř okna.
            var area=Forms.Screen.FromHandle(target).Bounds;
            double inset=(l<=area.Left*scale.M11+1 || t<=area.Top*scale.M22+1)?band:0;
            l+=inset;t+=inset;r-=inset;b-=inset;
            PlaceExact(set.Edges[0],l-band,t-band,r-l+2*band,band);
            PlaceExact(set.Edges[1],l-band,b,r-l+2*band,band);
            PlaceExact(set.Edges[2],l-band,t,band,b-t);
            PlaceExact(set.Edges[3],r,t,band,b-t);
        }
        // Těsně nad připnutým oknem (ne nad vším): přerovnat jen když se mezi ně něco dostalo – jinak okna blikají.
        foreach(var w in set.Edges) {
            if(!w.IsVisible) continue;
            var overlay=new WindowInteropHelper(w).Handle;
            var above=GetWindow(target,3);
            while(above!=IntPtr.Zero && above!=overlay && (FramePiece(target,above) || NeonPieceOf(set,above))) above=GetWindow(above,3);
            if(above==overlay) continue;
            bool inChain=false;
            for(var h=GetWindow(target,3);h!=IntPtr.Zero && h!=above;h=GetWindow(h,3)) if(h==overlay) { inChain=true;break; }
            if(!inChain) SetWindowPos(overlay,above==IntPtr.Zero?new IntPtr(-1):above,0,0,0,0,0x13);
        }
    }
    static bool NeonPieceOf(NeonSet set,IntPtr handle) {
        foreach(var w in set.Edges) if(new WindowInteropHelper(w).Handle==handle) return true;
        return false;
    }
}
