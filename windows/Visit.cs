using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;

partial class Abyssa {
    Window visitWindow;
    VisitArt visitArt;
    BitmapSource visitor, violetVisitor;
    readonly Random visitRandom=new Random();
    double nextVisit, visitStart;
    IntPtr visitHost;
    bool spontaneous, visitAuto, violetVisit;
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

    void ScheduleVisit() { nextVisit=Now+720+visitRandom.Next(481); }
    void VisitControls(StackPanel panel,string folder) {
        string pref=Path.Combine(Path.GetDirectoryName(memory),"visits.txt");
        try { spontaneous=File.Exists(pref) && File.ReadAllText(pref)=="on"; }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        nextVisit=Now+120;
        var allow=new CheckBox { Content="Zjevení při práci (první po 2 min, další po 12–20 min)",Foreground=dashboard.Foreground,
            Margin=new Thickness(0,8,0,3),IsChecked=spontaneous };
        allow.Click+=delegate {
            spontaneous=allow.IsChecked==true; nextVisit=Now+120;
            try { Directory.CreateDirectory(Path.GetDirectoryName(pref)); File.WriteAllText(pref,spontaneous?"on":"off"); }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
        };
        var show=new Button { Content="Přehrát zjevení (6 s · Esc ukončí)",Padding=new Thickness(8,5,8,5) };
        show.Click+=delegate {
            if(faulted || editing || sessionLocked) return;
            previewStart=double.NegativeInfinity;
            StartVisit(new WindowInteropHelper(dashboard).Handle,false);
        };
        panel.Children.Add(allow); panel.Children.Add(show);
    }
    System.Drawing.Rectangle lastPerchPixels;
    void RememberPerch() {
        if(!witch.IsVisible || dragging || cursed || ((UIElement)witch.Content).Clip!=null) return;
        Bounds box;
        if(GetWindowRect(new WindowInteropHelper(witch).Handle,out box) && box.Right>box.Left && box.Bottom>box.Top)
            lastPerchPixels=System.Drawing.Rectangle.FromLTRB(box.Left,box.Top,box.Right,box.Bottom);
    }
    void StartVisit(IntPtr monitorHost,bool automatic) {
        if(TechMode || CalmMotion) return;   // technická verze: žádné zjevení (Tech.cs); je to celé jen pohyb, v klidu tedy taky ne
        if(visitWindow!=null && visitWindow.IsVisible) return;
        if(visitor==null) {
            // Skin: vlastní visit.png, cizí postava bez něj se zjeví zvětšená v klidu.
            string own=SkinFile("visit.png");
            visitor=own!=null?LoadArt(own):SkinForeign?(BitmapSource)upper.Source:ShippedArt(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"visit.png"),310,349);
        }
        if(violetVisit && violetVisitor==null) violetVisitor=Violet(visitor);
        if(visitWindow==null) {
            visitArt=new VisitArt { ClipToBounds=true };
            visitWindow=Layer(visitArt);
            var handle=new WindowInteropHelper(visitWindow).EnsureHandle();
            WriteStyle(handle,-20,ReadStyle(handle,-20)|0x20|0x80);
        }
        var scale=HwndSource.FromHwnd(new WindowInteropHelper(visitWindow).Handle).CompositionTarget.TransformFromDevice;
        RememberPerch();
        var perch=lastPerchPixels;
        var bounds=perch.IsEmpty?Forms.Screen.FromHandle(monitorHost).Bounds:Forms.Screen.FromRectangle(perch).Bounds;
        if(!perch.IsEmpty && !bounds.IntersectsWith(perch)) { perch=System.Drawing.Rectangle.Empty; bounds=Forms.Screen.FromHandle(monitorHost).Bounds; }
        var origin=scale.Transform(new Point(bounds.Left,bounds.Top));
        double w=bounds.Width*scale.M11,h=bounds.Height*scale.M22;
        visitWindow.Width=w; visitWindow.Height=h;
        if(!perch.IsEmpty) {
            visitArt.Start=new Point((perch.Left-bounds.Left)*scale.M11,(perch.Top-bounds.Top)*scale.M22);
        } else {
            Bounds hostFrame;
            visitArt.Start=VisibleFrame(monitorHost,out hostFrame)
                ?new Point(Math.Max(0,Math.Min(w-Width,(hostFrame.Left-bounds.Left)*scale.M11)),Math.Max(0,Math.Min(h-Height,(hostFrame.Top-bounds.Top)*scale.M22-.66*Height)))
                :new Point(0,0);
        }
        visitArt.Small=upper.Source; visitArt.Large=violetVisit?violetVisitor:visitor;
        visitArt.Age=0; visitArt.InvalidateVisual();
        Hide(); visitAuto=automatic; visitHost=monitorHost; visitStart=Now; ScheduleVisit();
        Place(visitWindow,origin.X,origin.Y);
    }
    bool VisitFrame() {
        if(visitWindow==null || !visitWindow.IsVisible) return false;
        previous=Now;
        double age=Now-visitStart;
        if(age>=6 || sessionLocked || editing || (GetAsyncKeyState(27)&0x8000)!=0 ||
            (visitAuto && GetForegroundWindow()!=visitHost)) { visitWindow.Hide(); return false; }
        visitArt.Age=age; visitArt.InvalidateVisual(); return true;
    }
    sealed class VisitArt : FrameworkElement {
        internal ImageSource Small, Large;
        internal Point Start;
        internal double Age;
        readonly ImageBrush[] grain=new ImageBrush[4];
        public VisitArt() {
            var random=new Random(47);
            for(int i=0;i<grain.Length;i++) {
                byte[] pixels=new byte[96*96]; random.NextBytes(pixels);
                var tile=BitmapSource.Create(96,96,96,96,PixelFormats.Gray8,null,pixels,96);
                grain[i]=new ImageBrush(tile) { TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,96,96) };
                grain[i].Freeze();
            }
        }
        static double Ease(double v) { v=Math.Max(0,Math.Min(1,v)); return v*v*(3-2*v); }
        protected override void OnRender(DrawingContext dc) {
            double w=ActualWidth,h=ActualHeight,t=Age;
            if(w<=0 || h<=0 || Small==null || Large==null) return;
            double signal=Ease((t-.55)/1.1)*(1-Ease((t-4.1)/1.1));
            dc.PushOpacity(.105*signal);
            dc.DrawRectangle(grain[(int)(t*6)%grain.Length],null,new Rect(0,0,w,h)); dc.Pop();
            double descent=Ease(t/1.05)*(1-Ease((t-4.95)/1.05));
            dc.DrawImage(Small,new Rect(Start.X,Start.Y+(h-Start.Y)*descent,Abyssa.Width,Abyssa.Height));
            double rise=Ease((t-2.55)/.66)*(1-Ease((t-4.05)/.88));
            if(rise<=0) return;
            double lean=Ease((t-3.05)/.78);
            double sw=Math.Min(w*.99,h*.91*Large.Width/Large.Height)*(.94+.06*lean);
            double sh=sw*Large.Height/Large.Width;
            dc.PushTransform(new RotateTransform(-2.5*lean,w*.5,h));
            dc.DrawImage(Large,new Rect((w-sw)/2,h+(1-rise)*sw*.06-sh*rise,sw,sh)); dc.Pop();
        }
    }
}
