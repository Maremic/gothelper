using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;

// Tentacles around the monitor (the user 3. 12. 2026): now and then an arm of the curse creeps out of a screen edge,
// sometimes flickers like a corrupted system (colour split, torn rows), and slides back out of the way as soon as
// the mouse comes near – it never covers anything for long. Clicks always pass through.
// Each arm is one small click-through window (like the terminal frame), so Windows redraws only a few pixels;
// nothing moves while no arm is out. With animations switched off in Windows (CalmMotion) an arm just appears, holds one pose
// without glitches and disappears. How often: Abyssa's menu "Chapadla kolem monitoru" (file chapadla-monitor.txt).
partial class Abyssa {
    static readonly string[] EdgeModeNames={"vypnuto","občas","často"};
    readonly string edgeModePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","chapadla-monitor.txt");
    int edgeMode=-1;
    int EdgeMode {
        get {
            if(edgeMode<0) {
                edgeMode=1;
                try { if(File.Exists(edgeModePath)) { int i=Array.IndexOf(EdgeModeNames,File.ReadAllText(edgeModePath).Trim());if(i>=0) edgeMode=i; } }
                catch(IOException) {} catch(UnauthorizedAccessException) {}
            }
            return edgeMode;
        }
    }
    void SetEdgeMode(int mode) {
        edgeMode=mode;
        try { File.WriteAllText(edgeModePath,EdgeModeNames[mode]); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        foreach(var arm in edgeArms) { arm.Win.Close(); }
        edgeArms.Clear();edgeNextDue=0;
    }
    void FillEdgeMenu(Forms.ToolStripMenuItem menu) {
        menu.DropDownItems.Clear();
        for(int i=0;i<EdgeModeNames.Length;i++) {
            int mode=i;
            var item=new Forms.ToolStripMenuItem(EdgeModeNames[i]) { Checked=EdgeMode==i };
            item.Click+=delegate { SetEdgeMode(mode); };
            menu.DropDownItems.Add(item);
        }
        menu.DropDownItems.Add(new Forms.ToolStripSeparator());
        menu.DropDownItems.Add("Ukázat teď",null,delegate { if(EdgeMode==0) SetEdgeMode(1);foreach(var a in edgeArms) if(a.Reach==0) a.ShowAt=Now+.3*edgeArms.IndexOf(a);edgeNextDue=0; });
    }

    sealed class EdgeArm {
        internal Window Win;
        internal Image Picture;
        internal TranslateTransform Slide;
        internal RotateTransform Sway;            // slow swaying around the root
        internal double Phase,NextSway;
        internal int Screen,Side,Size;            // side: 0 top, 1 bottom, 2 left, 3 right; Size in pixels
        internal System.Drawing.Rectangle Px;     // window rectangle in screen pixels
        internal BitmapSource Clean;
        internal BitmapSource[] Glitched;
        internal double Reach,Target;             // 0 = hidden behind the edge, 1 = fully out
        internal double ShowAt,HideAt,GlitchAt,GlitchUntil;
        internal bool Violet;
        internal RenderTargetBitmap Bones;        // kostěná ruka (BoneArm.cs): překresluje se, protože se hýbou klouby
        internal double Bend,NextPose;
    }
    readonly List<EdgeArm> edgeArms=new List<EdgeArm>();
    readonly Random edgeRandom=new Random();
    readonly Dictionary<string,BitmapSource[]> edgeArt=new Dictionary<string,BitmapSource[]>();
    double edgeTick,edgeScreensCheck;
    bool edgeMoving;
    HashSet<int> fullscreenScreens=new HashSet<int>();
    double Rand(double a,double b) { return a+(b-a)*edgeRandom.NextDouble(); }

    void UpdateEdgeTentacles() {
        double now=Now,dt=Math.Min(.25,Math.Max(0,now-edgeTick));edgeTick=now;
        edgeMoving=false;
        int mode=EdgeMode;
        // Cizí postava bez vlastních ramen (okraj-*.png) chapadla nemá – Abyssina k rytíři nepatří (rozhodnutí 7. 12. 2026).
        bool off=mode==0 || TechMode || editing || sessionLocked || faulted || (SkinForeign && EdgeSkinArms().Count==0);
        if(off) { foreach(var a in edgeArms) { a.Reach=a.Target=0;if(a.Win.IsVisible) a.Win.Hide(); } return; }
        // Cheap when nothing is out: no work until the next arm is due (the screen list is refreshed every 2 s).
        if(edgeArms.Count>0 && now<edgeNextDue && edgeArms.All(a => a.Reach==0 && a.Target==0)) return;
        if(edgeScreens==null || now>=edgeScreensUntil) { edgeScreens=Forms.Screen.AllScreens;edgeScreensUntil=now+2; }
        var screens=edgeScreens;
        int perScreen=mode==2?6:3;
        if(edgeArms.Count!=screens.Length*perScreen || edgeArms.Any(a => a.Screen>=screens.Length)) {
            foreach(var a in edgeArms) a.Win.Close();
            edgeArms.Clear();
            for(int s=0;s<screens.Length;s++) for(int i=0;i<perScreen;i++)
                edgeArms.Add(NewEdgeArm(s,now+(mode==2?Rand(4,40):Rand(8,45))));
        }
        // A full-screen window (video, game, presentation) keeps its screen free of tentacles.
        if(now>=edgeScreensCheck) {
            edgeScreensCheck=now+.5;fullscreenScreens.Clear();
            var front=GetForegroundWindow();Bounds r;
            if(front!=IntPtr.Zero && front!=GetShellWindow() && Owner(front)!=ownPid && GetWindowRect(front,out r))
                for(int s=0;s<screens.Length;s++) {
                    var b=screens[s].Bounds;
                    if(r.Left<=b.Left && r.Top<=b.Top && r.Right>=b.Right && r.Bottom>=b.Bottom) fullscreenScreens.Add(s);
                }
        }
        var cursor=Forms.Cursor.Position;
        foreach(var a in edgeArms) {
            var area=screens[a.Screen].WorkingArea;
            if(a.Reach==0 && a.Target==0 && now>=a.ShowAt && !fullscreenScreens.Contains(a.Screen)) {
                if(!PlaceEdgeArm(a,area,cursor)) { a.ShowAt=now+Rand(5,15);continue; }
                a.Target=1;a.GlitchUntil=now+Rand(.4,.8);   // they "load in" with a flicker
                a.HideAt=now+(mode==2?Rand(40,150):Rand(25,70));
                a.GlitchAt=now+(mode==2?Rand(6,20):Rand(12,40));
            }
            if(a.Target>0) {
                // Mouse near → slide away quickly and come back later somewhere else.
                bool near=Distance(a.Px,cursor)<160;
                if(near || now>=a.HideAt || fullscreenScreens.Contains(a.Screen)) {
                    a.Target=0;a.GlitchUntil=near?now+.15:a.GlitchUntil;
                    a.ShowAt=now+(near?Rand(8,25):mode==2?Rand(10,60):Rand(15,60)); // Uživatel 3. 12.: "občas" appears more often
                }
                else if(now>=a.GlitchAt) { a.GlitchUntil=now+Rand(.3,.9);a.GlitchAt=now+(mode==2?Rand(6,20):Rand(12,40)); }
            }
            double speed=a.Target>a.Reach?.8:4;
            double before=a.Reach;
            a.Reach=CalmMotion?a.Target:a.Target>a.Reach?Math.Min(a.Target,a.Reach+speed*dt):Math.Max(a.Target,a.Reach-speed*dt);
            bool glitching=!CalmMotion && now<a.GlitchUntil && a.Reach>0;
            if(a.Reach!=before || glitching) edgeMoving=true;
            PaintEdgeArm(a,glitching);
        }
        edgeNextDue=edgeArms.Count==0?now:edgeArms.Min(a => a.ShowAt);
    }
    double edgeNextDue,edgeScreensUntil;
    Forms.Screen[] edgeScreens;
    static double Distance(System.Drawing.Rectangle r,System.Drawing.Point p) {
        double dx=Math.Max(0,Math.Max(r.Left-p.X,p.X-r.Right)),dy=Math.Max(0,Math.Max(r.Top-p.Y,p.Y-r.Bottom));
        return Math.Sqrt(dx*dx+dy*dy);
    }
    EdgeArm NewEdgeArm(int screen,double showAt) {
        var a=new EdgeArm { Screen=screen,ShowAt=showAt,Slide=new TranslateTransform() };
        a.Sway=new RotateTransform();
        var moves=new TransformGroup();moves.Children.Add(a.Sway);moves.Children.Add(a.Slide);
        a.Picture=new Image { Stretch=Stretch.Fill,RenderTransform=moves,IsHitTestVisible=false };
        a.Phase=edgeRandom.NextDouble()*20;
        var box=new Grid { ClipToBounds=true,IsHitTestVisible=false };box.Children.Add(a.Picture);
        a.Win=Layer(box);
        a.Win.SourceInitialized+=delegate {
            var h=new WindowInteropHelper(a.Win).Handle;
            WriteStyle(h,-20,ReadStyle(h,-20)|0x20|0x80);   // click-through, not in Alt+Tab
        };
        return a;
    }
    // Pick a side and a spot along it: away from the mouse and from other arms on that screen.
    bool PlaceEdgeArm(EdgeArm a,System.Drawing.Rectangle area,System.Drawing.Point cursor) {
        double dpi=DeviceScale();
        int[] sizes={110,140,170};
        int size=(int)(sizes[edgeRandom.Next(sizes.Length)]*dpi);
        for(int attempt=0;attempt<8;attempt++) {
            int side=edgeRandom.Next(4);
            bool horizontal=side<2;
            int from=(horizontal?area.Left:area.Top)+size/2,to=(horizontal?area.Right:area.Bottom)-size*3/2;
            if(to<=from) continue;
            int along=edgeRandom.Next(from,to);
            var px=horizontal?new System.Drawing.Rectangle(along,side==0?area.Top:area.Bottom-size,size,size)
                             :new System.Drawing.Rectangle(side==2?area.Left:area.Right-size,along,size,size);
            if(Distance(px,cursor)<320) continue;
            var spaced=System.Drawing.Rectangle.Inflate(px,size/3,size/3);
            if(edgeArms.Any(o => o!=a && o.Reach>0 && o.Px.IntersectsWith(spaced))) continue;
            a.Side=side;a.Size=size;a.Px=px;a.Violet=violetVisit;
            int kinds=EdgeSkinArms().Count>0?EdgeSkinArms().Count:6;
            var art=EdgeArt(edgeRandom.Next(kinds),side,size,dpi,violetVisit,edgeRandom.Next(2)==0);
            a.Clean=art[0];a.Glitched=new[]{art[1],art[2]};
            a.Bones=null;
            if(BoneArms) {
                a.Bones=new RenderTargetBitmap(size,size,96*dpi,96*dpi,PixelFormats.Pbgra32);a.Clean=a.Bones;
                a.Bend=edgeRandom.Next(2)==0?-1:1;a.NextPose=0;
            }
            a.Picture.Source=a.Clean;
            var toDip=1/dpi;
            a.Win.Width=a.Win.Height=size*toDip;a.Picture.Width=a.Picture.Height=size*toDip;
            a.Win.Left=px.Left*toDip;a.Win.Top=px.Top*toDip;
            return true;
        }
        return false;
    }
    double DeviceScale() {
        var source=PresentationSource.FromVisual(witch);
        return source!=null && source.CompositionTarget!=null?source.CompositionTarget.TransformToDevice.M11:1;
    }
    void PaintEdgeArm(EdgeArm a,bool glitching) {
        if(a.Reach<=0) { if(a.Win.IsVisible) a.Win.Hide();return; }
        double size=a.Win.Width,e=a.Reach*a.Reach*(3-2*a.Reach);
        double hidden=(1-e)*size,jitter=0;
        double opacity=.93;
        if(glitching) {
            int pick=edgeRandom.Next(5);
            a.Picture.Source=pick==0?a.Clean:a.Glitched[pick%2];
            opacity=edgeRandom.Next(4)==0?0:Rand(.35,1);
            jitter=Rand(-7,7);
        } else if(a.Picture.Source!=a.Clean) a.Picture.Source=a.Clean;
        if(a.Picture.Opacity!=opacity) a.Picture.Opacity=opacity;
        // Slide towards the edge it grows from; the box clips the part "behind" the screen edge.
        double x=0,y=0;
        switch(a.Side) {
            case 0: y=-hidden;x=jitter;break;
            case 1: y=hidden;x=jitter;break;
            case 2: x=-hidden;y=jitter;break;
            default: x=hidden;y=jitter;break;
        }
        // Slow sway around the root (a few degrees, two waves mixed so it does not look mechanical).
        double t=MotionNow+a.Phase,angle=a.Bones!=null?0:Math.Round((5*Math.Sin(t*.7)+2.5*Math.Sin(t*1.9+1))*e,1);
        // Kostěná ruka se nekýve celá: pohne klouby, stejně úsporně (6× za sekundu, při vysouvání 25×; jedno překreslení ~3 ms).
        if(a.Bones!=null && Now>=a.NextPose) { a.NextPose=CalmMotion?Now+1:Now+(a.Reach<1?.04:.16);PaintBoneArm(a.Bones,a.Side,DeviceScale(),t,e,a.Bend); }
        double cx=size/2,cy=size/2;
        switch(a.Side) { case 0: cy=0;break; case 1: cy=size;break; case 2: cx=0;break; default: cx=size;break; }
        // Every change repaints the arm's whole see-through window on the CPU: the sway (~3.5 degrees a second) is updated
        // 5 times a second, sliding in/out and glitches stay smooth (measured 3. 12. 2026: per-frame sway ~8 % of a core).
        bool sliding=a.Reach<1 || glitching;
        if(a.Sway.Angle!=angle && (sliding || Now>=a.NextSway)) { a.Sway.Angle=angle;a.Sway.CenterX=cx;a.Sway.CenterY=cy;a.NextSway=Now+.2; }
        if(a.Slide.X!=x) a.Slide.X=x;
        if(a.Slide.Y!=y) a.Slide.Y=y;
        if(!a.Win.IsVisible) a.Win.Show();
    }
    // Ramena postavy místo Abyssiných chapadel (vlna 2, B2): obrázky okraj.png, okraj-<cokoli>.png ze složky skinu
    // (nebo Abyssiny v obrazky\, kdyby nějaké vznikly). Kořen ramene je na horní hraně obrázku uprostřed, rameno visí dolů;
    // EdgeImageArm ho natočí k okraji obrazovky. Prázdný seznam = Abyssa kreslí svá vektorová chapadla, cizí postava žádná.
    List<BitmapSource> edgeSkinArms;
    List<BitmapSource> EdgeSkinArms() {
        if(edgeSkinArms!=null) return edgeSkinArms;
        if(BoneArms) return edgeSkinArms=BoneArmStills();   // kostlivec: ruce kreslí BoneArm.cs
        edgeSkinArms=new List<BitmapSource>();
        foreach(string file in ArtVariants("okraj")) {
            try { edgeSkinArms.Add(LoadArtRaw(file)); }
            catch(IOException) {} catch(NotSupportedException) {} catch(UnauthorizedAccessException) {}
        }
        return edgeSkinArms;
    }
    // Obrázek ramene do čtverce size × size (pixely): kořen u okraje side (0 nahoře, 1 dole, 2 vlevo, 3 vpravo), případně zrcadlený.
    static BitmapSource EdgeImageArm(BitmapSource image,int side,int size,double dpi,bool mirror) {
        var visual=new DrawingVisual();
        double s=size/dpi;
        using(var dc=visual.RenderOpen()) {
            dc.PushTransform(new RotateTransform(new[]{0.0,180,-90,90}[side],s/2,s/2));
            dc.PushTransform(new ScaleTransform(mirror?-1:1,1,s/2,s/2));
            // Poměr stran zachovat, kořen (horní hrana) přilepit k okraji.
            double k=Math.Min(s/image.PixelWidth,s/image.PixelHeight),w=image.PixelWidth*k,h=image.PixelHeight*k;
            dc.DrawImage(image,new Rect((s-w)/2,0,w,h));
            dc.Pop();dc.Pop();
        }
        var bitmap=new RenderTargetBitmap(size,size,96*dpi,96*dpi,PixelFormats.Pbgra32);
        bitmap.Render(visual);bitmap.Freeze();
        return bitmap;
    }
    // Clean arm + two "corrupted" copies (colour channels pulled apart, torn rows), rotated so the root sits on the edge.
    BitmapSource[] EdgeArt(int variant,int side,int size,double dpi,bool violet,bool mirror) {
        string key=variant+"|"+side+"|"+size+"|"+violet+"|"+mirror;
        BitmapSource[] art;
        if(edgeArt.TryGetValue(key,out art)) return art;
        var own=EdgeSkinArms();
        if(own.Count>0) {
            var drawn=EdgeImageArm(own[variant%own.Count],side,size,dpi,mirror);
            art=new BitmapSource[]{drawn,Corrupt(drawn,size,3,1),Corrupt(drawn,size,6,2)};
            edgeArt[key]=art;
            return art;
        }
        var visual=new DrawingVisual();
        double s=size/dpi,scale=s/118;
        using(var dc=visual.RenderOpen()) {
            dc.PushTransform(new RotateTransform(new[]{0.0,180,-90,90}[side],s/2,s/2));
            // The thick root starts behind the screen edge (uživatel: "useklé u hrany") and sinks into a pool of ink.
            dc.PushTransform(new TranslateTransform(s/2,-4*scale));
            dc.PushTransform(new ScaleTransform((mirror?-1:1)*scale,scale*1.08));
            dc.DrawDrawing(InkSurface.Arm(variant,ArmTones()));
            dc.Pop();dc.Pop();
            // Tůň inkoustu u kořene (barvy z Tones.cs: chapadla-tus, chapadla-tus-okraj; paleta zelená/fialová podle violetVisit).
            var pool=new RadialGradientBrush(Tone("chapadla-tus").Color,Color.FromArgb(0,10,10,14));
            pool.GradientStops.Insert(1,new GradientStop(Tone("chapadla-tus-okraj").Color,.55));
            dc.DrawEllipse(pool,null,new Point(s/2,0),30*scale,20*scale);
            dc.Pop();
        }
        var clean=new RenderTargetBitmap(size,size,96*dpi,96*dpi,PixelFormats.Pbgra32);
        clean.Render(visual);clean.Freeze();
        art=new BitmapSource[]{clean,Corrupt(clean,size,3,1),Corrupt(clean,size,6,2)};
        edgeArt[key]=art;
        return art;
    }
    BitmapSource Corrupt(BitmapSource clean,int size,int split,int seed) {
        int stride=size*4;
        var src=new byte[stride*size];clean.CopyPixels(src,stride,0);
        var dst=new byte[src.Length];
        var random=new Random(seed*7919+size);
        int tear=0,tearLeft=0;
        for(int y=0;y<size;y++) {
            if(tearLeft--<=0) { tear=random.Next(5)==0?random.Next(-size/10,size/10):0;tearLeft=random.Next(2,9); }
            bool scan=y%3==0;
            for(int x=0;x<size;x++) {
                int bx=Clamp(x+split+tear,size),gx=Clamp(x+tear,size),rx=Clamp(x-split+tear,size);
                int o=y*stride+x*4;
                byte b=src[y*stride+bx*4],g=src[y*stride+gx*4+1],r=src[y*stride+rx*4+2];
                byte alpha=Math.Max(src[y*stride+bx*4+3],Math.Max(src[y*stride+gx*4+3],src[y*stride+rx*4+3]));
                if(scan) { alpha=(byte)(alpha/2);b=(byte)(b/2);g=(byte)(g/2);r=(byte)(r/2); }
                dst[o]=b;dst[o+1]=g;dst[o+2]=r;dst[o+3]=alpha;
            }
        }
        var bmp=BitmapSource.Create(size,size,clean.DpiX,clean.DpiY,PixelFormats.Pbgra32,null,dst,stride);
        bmp.Freeze();return bmp;
    }
    static int Clamp(int x,int size) { return x<0?0:x>=size?size-1:x; }
}
