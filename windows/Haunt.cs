using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ellipse = System.Windows.Shapes.Ellipse;

partial class Abyssa {
    Image leap, portrait, feeler;
    Ellipse drip;
    bool cursed;
    const double CoolingSeconds=30, SpreadSeconds=45;
    // A transparent, nonactivating layer paints ink only inside the target window.
    Window film;
    IntPtr episodeWindow;
    double targetTime;
    bool sent;
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint relation);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,System.Text.StringBuilder value,int size);
    bool Eligible(IntPtr active) {
        if(IsPin(active) || active==GetShellWindow() || GetWindow(active,4)!=IntPtr.Zero || Owner(active)==ownPid) return false;
        var cls=new System.Text.StringBuilder(128);
        GetClassName(active,cls,cls.Capacity);
        switch(cls.ToString()) {
            case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd": case "WorkerW": case "Progman": case "#32770": return false;
            default: return true;
        }
    }
    InkSurface surface;

    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int ReadStyle(IntPtr h,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW")] static extern int WriteStyle(IntPtr h,int index,int value);
    sealed class InkSurface : FrameworkElement {
        public double Growth, Clock;
        static SolidColorBrush Tint(byte a,byte r,byte g,byte b) {
            var brush=new SolidColorBrush(Color.FromArgb(a,r,g,b)); brush.Freeze(); return brush;
        }
        // Barvy a obrázky kletby nastavuje Abyssa (InkLook): z Tones.cs (B4) a ze skinu (B3) – postava má svá ramena
        // (okraj-*.png, stejná jako kolem monitoru) a pečeť místo Abyssina měsíce s čarodějnicí; bez ramen kletba chapadla nemá.
        public Brush Wash,Moon;
        public Color Smoke;
        public ImageSource Seal;
        public bool Foreign;
        public System.Collections.Generic.List<BitmapSource> SkinArms=new System.Collections.Generic.List<BitmapSource>();
        public ArmPalette Palette;
        ImageSource[] plumes;
        Color plumesFor;
        ImageSource[] Plumes() {
            if(plumes==null || plumesFor!=Smoke) {
                plumesFor=Smoke;rims[0]=rims[1]=rims[2]=rims[3]=null;
                // Tři obláčky v odstínu kouře kletby, druhý světlejší (jako dřív 9,24,20 / 27,51,43 / 13,35,29).
                plumes=new[]{ Vapor.MakeCloud(14,Smoke.R,Smoke.G,Smoke.B,112,80),
                    Vapor.MakeCloud(46,(byte)Math.Min(255,Smoke.R*3),(byte)Math.Min(255,Smoke.G*2.1),(byte)Math.Min(255,Smoke.B*2.1),112,80),
                    Vapor.MakeCloud(70,(byte)Math.Min(255,Smoke.R*1.45),(byte)Math.Min(255,Smoke.G*1.45),(byte)Math.Min(255,Smoke.B*1.45),112,80) };
            }
            return plumes;
        }
        public Action<Exception> Failed;
        protected override void OnRender(DrawingContext dc) {
            try { DrawInk(dc); } catch(Exception ex) { if(Failed!=null) Failed(ex); }
        }
        // Witch Flight by Lorc, CC BY 3.0. See ART-CREDITS.txt.
        internal static readonly Geometry MoonWitch=Geometry.Parse("M 254.656 18.344 c -130.276 0 -235.97 105.693 -235.97 235.97 c .002 25.49 4.078 49.986 11.564 72.936 c 38.363 -12.022 76.732 -21.103 115.094 0 l 86.687 -23.53 l -21.718 -11.564 c -2.516 -58.148 -.82 -90.49 9.813 -123.03 L 160.5 192.718 c 20.212 -31.087 48.12 -49.398 75.53 -64.814 c -1.944 -48.208 -52.63 -51.764 -101.06 -47.75 l 102.31 -35.062 l 61.095 44.968 c 14.093 -11.636 24.928 -25.64 30.03 -44.968 c 12.954 28.392 11.902 67.482 -15.28 86.03 c 8.56 18.695 .783 43.07 -18.563 49.845 L 330 227.655 l 67.75 31.125 l 91.97 -24.936 c -10.383 -120.703 -111.684 -215.5 -235.064 -215.5 m 38.25 191.375 c -20.026 11.44 -30.87 32.635 -23.844 62.31 l 28.188 14 l 72.375 -19.624 l -49.563 -22.75 l -2.125 -.97 l -1.437 -1.874 l -23.594 -31.093 z M 490.626 253 L 322.5 298.563 l 41.594 20.687 l -42.594 80.53 l -15.625 -2.124 l 16.75 56.688 l -48.688 -47.438 l 18.438 62.5 L 220.125 399 l 14.78 -11.063 l -52.53 -7.187 l 73.063 -64 l -106 28.75 c -6.286 43.902 -35.572 59.558 -68.5 68.03 c 43.135 46.707 104.988 75.908 173.718 75.908 c 130.276 0 235.97 -104.847 235.97 -235.125 z");
        public bool Violet;
        // Each spine describes the gesture from its anchored root to the curled tip.
        static readonly Point[][] spines={
            new[]{new Point(0,-12),new Point(-18,20),new Point(32,42),new Point(10,83),new Point(-5,96)},
            new[]{new Point(0,-10),new Point(10,16),new Point(31,35),new Point(27,59),new Point(4,64),new Point(-3,50),new Point(9,46)},
            new[]{new Point(0,-12),new Point(-17,9),new Point(-33,23),new Point(-46,24),new Point(-51,16),new Point(-45,12)},
            new[]{new Point(0,-12),new Point(2,15),new Point(-11,34),new Point(-9,55),new Point(4,71),new Point(7,84)},
            new[]{new Point(0,-10),new Point(16,12),new Point(36,21),new Point(49,39),new Point(46,52)},
            new[]{new Point(0,-10),new Point(-4,16),new Point(-19,34),new Point(-29,56),new Point(-24,71),new Point(-11,68),new Point(-12,57)}
        };
        static readonly System.Collections.Generic.Dictionary<string,DrawingGroup> arms=new System.Collections.Generic.Dictionary<string,DrawingGroup>();
        internal static DrawingGroup Arm(int variant,ArmPalette tones) {
            string cacheKey=tones.Key+"|"+variant;
            DrawingGroup cached;
            if(arms.TryGetValue(cacheKey,out cached)) return cached;
            var spine=spines[variant];
            var left=new System.Collections.Generic.List<Point>();
            var right=new System.Collections.Generic.List<Point>();
            var cups=new DrawingGroup();
            var skin=new LinearGradientBrush(tones.Skin,tones.Shadow,16);
            Brush lip=tones.Lip;
            var border=tones.Border;
            using(var cd=cups.Open()) {
                for(int j=0;j<spine.Length-1;j++) {
                    Point a=spine[Math.Max(0,j-1)], b=spine[j], c=spine[j+1], d=spine[Math.Min(spine.Length-1,j+2)];
                    Vector m=(c-a)*.5,n=(d-b)*.5,delta=c-b;
                    for(int k=0;k<8;k++) {
                        double u=k/8.0,f=(j+u)/(spine.Length-1);
                        Point mid=b+delta*(u*u*(3-2*u))+m*(u*(1-u)*(1-u))+n*(u*u*(u-1));
                        Vector axis=delta*(6*u*(1-u))+m*(1-4*u+3*u*u)+n*(3*u*u-2*u);
                        axis.Normalize(); var normal=new Vector(-axis.Y,axis.X);
                        double radius=(variant%2==0?9:7)*Math.Pow(1-f,.85)+.4;
                        left.Add(mid+normal*radius); right.Add(mid-normal*radius);
                        if(k%4==0 && radius>1.3) {
                            Point cup=mid+normal*(radius*.48);
                            cd.DrawEllipse(lip,null,cup,radius*.32,radius*.24);
                            cd.DrawEllipse(Brushes.Black,null,cup,radius*.17,radius*.12);
                        }
                    }
                }
            }
            var body=new StreamGeometry();
            using(var g=body.Open()) {
                g.BeginFigure(left[0],true,true); g.PolyLineTo(left,true,true);
                g.LineTo(spine[spine.Length-1],true,true);
                right.Reverse(); g.PolyLineTo(right,true,true);
            }
            var art=new DrawingGroup();
            using(var dc=art.Open()) { dc.DrawGeometry(skin,border,body); dc.DrawDrawing(cups); }
            art.Freeze(); return arms[cacheKey]=art;
        }
        readonly BitmapSource[] rims=new BitmapSource[4];
        readonly int[] lengths=new int[4];

        // Bake each irregular smoke strip once per window size.
        BitmapSource Rim(int side,int length) {
            if(lengths[side]==length && rims[side]!=null) return rims[side];
            int pixels=Math.Min(1536,length);
            var art=new DrawingVisual();
            using(var dc=art.RenderOpen()) {
                double scale=pixels/(double)length;
                for(int i=0,x=0;x<length+60;i++) {
                    double patch=Vapor.Noise(x*.011,side,43);
                    double width=60+85*patch,height=24+65*patch;
                    dc.PushOpacity(.64+.3*patch);
                    dc.DrawImage(Plumes()[(side+i)%3],new Rect((x-width/2)*scale,-height*.35,width*scale,height));
                    dc.Pop();
                    x+=22+(int)(25*patch);
                }
            }
            var bmp=new RenderTargetBitmap(pixels,64,96,96,PixelFormats.Pbgra32);
            bmp.Render(art); bmp.Freeze(); lengths[side]=length; return rims[side]=bmp;
        }
        void DrawInk(DrawingContext dc) {
            double w=ActualWidth,h=ActualHeight,p=Growth;
            if(w<1 || h<1 || p<=0) return;
            dc.PushOpacity(p); dc.DrawRectangle(Wash,null,new Rect(0,0,w,h)); dc.Pop();

            double moon=Math.Min(46,Math.Min(w,h)*.15);
            dc.PushOpacity(.48*p);
            if(Seal!=null) dc.DrawImage(Seal,new Rect(w-moon-10,9,moon,moon));   // pečeť postavy (pult-pecet.png)
            else if(!Foreign) {
                dc.PushTransform(new TranslateTransform(w-moon-10,9));
                dc.PushTransform(new ScaleTransform(moon/512,moon/512));
                dc.DrawGeometry(Moon,null,MoonWitch);
                dc.Pop(); dc.Pop();
            }
            dc.Pop();
            PaintSide(dc,0,w,new Matrix(-1,0,0,1,w,0));
            PaintSide(dc,1,h,new Matrix(0,1,-1,0,w,0));
            PaintSide(dc,2,h,new Matrix(0,1,1,0,0,0));
            PaintSide(dc,3,w,new Matrix(-1,0,0,-1,w,h));
        }
        void PaintSide(DrawingContext dc,int side,double span,Matrix matrix) {
            dc.PushTransform(new MatrixTransform(matrix));
            var strip=Rim(side,128*Math.Max(1,(int)Math.Ceiling(span/128)));
            double p=Growth*Growth*(3-2*Growth);
            double swell=.5+.5*Math.Sin(Clock*.39+side*2.7);
            double depth=Math.Min(Math.Min(ActualWidth,ActualHeight)*.20,22+p*(32+9*swell));
            dc.PushOpacity(.22+.78*p);
            dc.DrawImage(strip,new Rect(0,0,span,depth)); dc.Pop();
            int count=Math.Max(4,Math.Min(13,(int)(span/104)));
            for(int i=0;i<count;i++) {
                int seed=side*19+i;
                double jitter=.22*Math.Sin(seed*15.37);
                double x=span*(i+.48+jitter)/count;
                double phase=seed*2.39;
                double tide=.5+.5*Math.Sin(Clock*(.28+.09*(seed%4))+phase);
                double rise=Math.Min(1,Math.Max(0,Growth*1.35-.32*(.5+.5*Math.Cos(phase))));
                rise=rise*rise*(3-2*rise);
                double scale=Math.Min(1,Math.Min(ActualWidth,ActualHeight)/390)*(.32+.62*rise)*(.80+.2*tide);
                int variant=(i*5+side*2+i/3)%spines.Length;
                dc.PushOpacity((.12+.86*rise)*(.8+.2*tide));
                dc.PushTransform(new TranslateTransform(x,0));
                dc.PushTransform(new RotateTransform(5*Math.Sin(Clock*.61+phase)));
                dc.PushTransform(new ScaleTransform((seed%3==0?-1:1)*scale,scale));
                if(SkinArms.Count>0) {
                    // Rameno postavy: kořen nahoře uprostřed obrázku = u okraje okna, visí dovnitř.
                    var image=SkinArms[(i+side)%SkinArms.Count];
                    double k=150.0/Math.Max(image.PixelWidth,image.PixelHeight);   // obrázek je čtverec, rameno do ~70 % → délka jako chapadlo
                    dc.DrawImage(image,new Rect(-image.PixelWidth*k/2,-8,image.PixelWidth*k,image.PixelHeight*k));
                }
                else if(!Foreign) dc.DrawDrawing(Arm(variant,Palette));
                dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
            }
            dc.Pop();
        }
    }
    // Barvy chapadel z Tones.cs (B4); klíč do mezipaměti, ať se tvar přepočítá jen při jiné barvě (paleta, Barva postavy).
    internal sealed class ArmPalette { internal Color Skin,Shadow; internal Brush Lip; internal Pen Border; internal string Key; }
    ArmPalette armTones;bool armTonesViolet;DateTime armTonesStamp;double armTonesCheck;
    ArmPalette ArmTones() {
        // Mlha kolem připnutých oken se ptá každý snímek: barvy.txt kontrolovat nejvýš jednou za 2 s, přepočítat jen při
        // jiné paletě nebo změně souboru.
        if(armTones!=null && armTonesViolet==violetVisit && Now<armTonesCheck) return armTones;
        armTonesCheck=Now+2;
        ReloadTones();
        if(armTones!=null && armTonesViolet==violetVisit && armTonesStamp==tonesStamp) return armTones;
        armTonesViolet=violetVisit;armTonesStamp=tonesStamp;
        return armTones=MakeArmTones();
    }
    ArmPalette MakeArmTones() {
        var border=new Pen(Tone("chapadla-obrys"),1);border.Freeze();
        var p=new ArmPalette { Skin=Tone("chapadla-kuze").Color,Shadow=Tone("chapadla-kuze-stin").Color,Lip=Tone("chapadla-prisavky"),Border=border };
        p.Key=p.Skin+"|"+p.Shadow+"|"+Tone("chapadla-prisavky").Color+"|"+Tone("chapadla-obrys").Color;
        return p;
    }
    // Vzhled kletby podle palety a postavy (B3, B4).
    void InkLook(InkSurface s) {
        s.Wash=Tone("kletba-zavoj");s.Moon=Tone("kletba-mesic");s.Smoke=Tone("kletba-kour").Color;
        s.Palette=ArmTones();s.Foreign=SkinForeign;
        s.SkinArms=EdgeSkinArms();
        s.Seal=SkinForeign?DecorArt("pult-pecet.png"):null;
    }
    bool filmFailed;
    void DrawFilm(double left,double top,double width,double height,double progress) {
        if(filmFailed) return;
        try { PaintInk(left,top,width,height,progress); }
        catch(Exception ex) { DisableFilm(ex); }
    }
    void DisableFilm(Exception ex) {
        if(filmFailed) return;
        filmFailed=true;
        RecordError("inkoust",ex);
        if(film!=null && film.IsVisible) film.Hide();
    }
    void PaintInk(double left,double top,double width,double height,double progress) {
        if(width<1 || height<1) { if(film!=null) film.Hide(); return; }
        if(film==null) {
            surface=new InkSurface { IsHitTestVisible=false,ClipToBounds=true };
            surface.Failed=delegate(Exception ex) { frames.Dispatcher.BeginInvoke(new Action(delegate { DisableFilm(ex); })); };
            film=Layer(surface);
            film.Width=width; film.Height=height; film.Left=left; film.Top=top;
            var handle=new System.Windows.Interop.WindowInteropHelper(film).EnsureHandle();
            System.Windows.Interop.HwndSource.FromHwnd(handle).CompositionTarget.RenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
            WriteStyle(handle,-20,ReadStyle(handle,-20)|0x20|0x08000000|0x80);
        }
        film.Width=width; film.Height=height;
        if(surface.Palette==null || surface.Violet!=violetVisit) InkLook(surface);
        surface.Violet=violetVisit; surface.Growth=progress; surface.Clock=MotionNow; surface.InvalidateVisual();
        Place(film,left,top);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct InputTime { public uint size, time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref InputTime info);
    static bool Idle() {
        var info=new InputTime { size=8 };
        return GetLastInputInfo(ref info) && unchecked((uint)Environment.TickCount-info.time)>60000;
    }
    // Use the same charcoal/verdigris ramp for both event poses. Keep the amber eye.
    static BitmapSource Pose(string folder,string name) {
        var src=new FormatConvertedBitmap(LoadArt(ArtPath(folder,name)),PixelFormats.Bgra32,null,0);
        int stride=src.PixelWidth*4;
        var px=new byte[stride*src.PixelHeight]; src.CopyPixels(px,stride,0);
        for(int i=0;i<px.Length;i+=4) {
            int b=px[i],g=px[i+1],r=px[i+2], l=(r*30+g*59+b*11)/100;
            if(r>g*1.5 && g>b*1.8) continue;
            bool cloth=b>g+3 || (r>g+5 && b>=g);
            px[i]=(byte)(cloth?l*.84:l*.90);
            px[i+1]=(byte)(cloth?Math.Min(255,l*1.06):l*.94);
            px[i+2]=(byte)(cloth?l*.62:l*.97);
        }
        return BitmapSource.Create(src.PixelWidth,src.PixelHeight,96,96,PixelFormats.Bgra32,null,px,stride);
    }
    void LoadPoses(Grid body, BitmapSource idle,string folder) {
        leap=new Image { Source=TrimPose(Pose(folder,"jump.png")) };
        portrait=new Image { Source=TrimPose(Pose(folder,"corrupt.png")), VerticalAlignment=VerticalAlignment.Top };
        var crop=new Int32Rect((int)(idle.PixelWidth*.68),(int)(idle.PixelHeight*.82),(int)(idle.PixelWidth*.20),(int)(idle.PixelHeight*.18));
        vape=new Image { Source=SkinForeign?null:ShippedArt(Path.Combine(folder,"vape.png"),64,64),Visibility=Visibility.Collapsed, IsHitTestVisible=false };
        body.Children.Add(vape);
        feeler=new Image { RenderTransformOrigin=new Point(.5,.5),RenderTransform=new ScaleTransform(1,-1),Stretch=Stretch.Fill,Source=SkinForeign?null:new CroppedBitmap(idle,crop),Width=40,Height=42,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top };
        drip=new Ellipse { Fill=Tone("kletba-kapka"),Width=4,Height=8,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,0,7,0),IsHitTestVisible=false };
        foreach(UIElement part in new UIElement[]{leap,portrait,feeler,drip}) { part.Visibility=Visibility.Collapsed;body.Children.Add(part); }
    }
    static void ShowPart(UIElement part,bool on) { part.Visibility=on?Visibility.Visible:Visibility.Collapsed; }
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
    volatile bool sessionLocked;
    void SessionChanged(object sender,Microsoft.Win32.SessionSwitchEventArgs e) {
        if(e.Reason==Microsoft.Win32.SessionSwitchReason.SessionLock) sessionLocked=true;
        if(e.Reason==Microsoft.Win32.SessionSwitchReason.SessionUnlock) sessionLocked=false;
    }
    bool Track() {
        double now=Now, elapsed=Math.Min(.25,Math.Max(0,now-previous)); previous=now;
        if(editing || sessionLocked || work.Count==0) return false;
        if((int)now != (int)(now-elapsed)) foreach(var entry in new System.Collections.Generic.Dictionary<IntPtr,uint>(work))
            if(Owner(entry.Key)!=entry.Value) work.Remove(entry.Key);
        if(work.Count==0) return false;
        var active=GetForegroundWindow();
        if(active==IntPtr.Zero) return false;
        // A pinned work window (e.g. a pinned Claude terminal) is still a work window: she sits on it.
        if((IsPin(active) && !work.ContainsKey(active)) || (media!=null && active==new System.Windows.Interop.WindowInteropHelper(media).Handle)) {
            if(lastWork==IntPtr.Zero || !work.ContainsKey(lastWork)) return false;
            host=lastWork; cursed=false; return true;
        }
        uint foregroundPid=Owner(active);
        if(foregroundPid==ownPid) {
            if(dashboard!=null && active==new System.Windows.Interop.WindowInteropHelper(dashboard).Handle) return false;
            active=host;
        }
        if(!work.ContainsKey(active)) {
            IntPtr root=GetAncestor(active,3);
            if(root!=IntPtr.Zero && Owner(root)==Owner(active) && work.ContainsKey(root)) active=root;
        }
        if(active==IntPtr.Zero || !IsWindowVisible(active) || IsIconic(active)) return false;
        if(work.ContainsKey(active)) {
            homeTime+=elapsed;
            if(homeTime>=CoolingSeconds) { away=0; episodeWindow=IntPtr.Zero; targetTime=0; sent=false; }
            if(cursed && ending==Ending.Minimize) sent=false;
            lastWork=active; cursed=false;
            activity=away>0 ? "Kletba chladne" : "Hlídá pracovní okno";
        } else {
            // Bez režimu soustředění (Focus.cs) cizí okno nic nespouští: Abyssa se jen nedrží pracovního okna.
            if(!focusMode) { away=0;cursed=false;episodeWindow=IntPtr.Zero;targetTime=0;sent=false;return false; }
            if(!Eligible(active)) return false;
            homeTime=0;
            if(active!=episodeWindow) { episodeWindow=active; targetTime=0; sent=false; }
            targetTime+=elapsed; away+=elapsed;
            activity="Do kletby "+Math.Max(0,Math.Ceiling(limit-away))+" s";
            if(away<limit) return false;
            activity="Kletba obrůstá okno";
            cursed=true;
            if(GetForegroundWindow()==active && !Idle()) Finish(active,foregroundPid);
        }
        if(host!=active) { host=active; jump=-20; bubble.IsOpen=false; }
        return true;
    }
    enum Ending { Close, Minimize, Force }
    Ending ending=Ending.Close;
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint message,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern bool EndTask(IntPtr h,bool shutdown,bool force);
    double Spread { get { return Math.Max(0,Math.Min(targetTime,away-limit)); } }
    void Finish(IntPtr target,uint pid) {
        if(!focusMode || filmFailed || sent || Spread<SpreadSeconds || GetForegroundWindow()!=target ||
           Owner(target)!=pid || work.ContainsKey(target) || !Eligible(target)) return;
        sent=true;
        bool ok;
        if(ending==Ending.Minimize) ok=ShowWindowAsync(target,6);
        else if(ending==Ending.Force) ok=EndTask(target,false,true);
        else ok=PostMessage(target,0x0010,IntPtr.Zero,IntPtr.Zero);
        if(!ok) Say("Tohle okno se mě nepustí.");
    }
}
