using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

partial class Abyssa {
    Image vape;
    Window fogLayer;
    Vapor cloud;
    bool fogEnabled=true,vapeEnabled=true;
    int fogOpacity=65;
    double puffAt=double.NaN;
    sealed class Vapor : FrameworkElement {
        public double Phase, MouthX, MouthY, Direction;
        static readonly ImageSource[] sheets={MakeCloud(9),MakeCloud(17),MakeCloud(33)};

        // Generate a soft, non-repeating density map once; only its placement changes per frame.
        internal static ImageSource MakeCloud(int seed,byte red=207,byte green=220,byte blue=211,int w=448,int h=320) {
            var data=new byte[w*h*4];
            for(int y=0;y<h;y++) for(int x=0;x<w;x++) {
                double u=(x+.5)/w,v=(y+.5)/h;
                double warp=Noise(4*u,4*v,seed+12);
                double density=.54*Noise(7*u+warp,6*v+warp,seed)+.30*Noise(17*u,15*v,37)+.16*Noise(38*u,32*v,13);
                double dx=2*u-1,dy=2*v-1;
                double radius=Math.Sqrt(dx*dx+dy*dy);
                double edge=Math.Max(0,Math.Min(1,((.91+.08*(warp-.5))-radius)*2.4));
                edge=edge*edge*(3-2*edge);
                double alpha=Math.Max(0,Math.Min(1,(density-.22)*1.9))*edge;
                int i=4*(y*w+x);
                double opacity=alpha*225/255;
                data[i]=(byte)(blue*opacity); data[i+1]=(byte)(green*opacity);
                data[i+2]=(byte)(red*opacity); data[i+3]=(byte)(255*opacity);
            }
            var bmp=System.Windows.Media.Imaging.BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,data,w*4);
            bmp.Freeze(); return bmp;
        }
        // A soft haze puff for the mist around pinned windows (Media.cs): no cloud outline, just a misty glow that fades
        // to nothing at its border, so a handful of stretched puffs blend into one veil instead of reading as separate clouds.
        internal static ImageSource MakeHaze(int seed,byte red,byte green,byte blue,int w=160,int h=96) {
            var data=new byte[w*h*4];
            for(int y=0;y<h;y++) for(int x=0;x<w;x++) {
                double u=(x+.5)/w,v=(y+.5)/h;
                double dx=2*u-1,dy=2*v-1;
                double r=Math.Sqrt(dx*dx+dy*dy);
                if(r>=1) continue;
                double soft=Math.Exp(-2.2*r*r)*(1-r)*(1-r)*(1+r);
                // Torn, streaky veils (noise stretched along the long side) instead of a smooth glow: reads as fog.
                double warp=Noise(2*u,2*v,seed+5);
                double wisp=.25+.75*Math.Pow(.55*Noise(2.6*u+warp,6.5*v,seed)+.45*Noise(7*u,13*v+warp,seed+9),1.3);
                double opacity=Math.Min(1,soft*wisp*1.9)*230/255;
                int i=4*(y*w+x);
                data[i]=(byte)(blue*opacity); data[i+1]=(byte)(green*opacity);
                data[i+2]=(byte)(red*opacity); data[i+3]=(byte)(255*opacity);
            }
            var bmp=System.Windows.Media.Imaging.BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,data,w*4);
            bmp.Freeze(); return bmp;
        }
        static double Hash(int x,int y,int seed) {
            unchecked { uint n=(uint)(x*73856093 ^ y*19349663 ^ seed*83492791); n^=n>>16; n*=2246822519u; return (n>>8)/16777216.0; }
        }
        internal static double Noise(double x,double y,int seed) {
            int ix=(int)Math.Floor(x),iy=(int)Math.Floor(y);
            double u=x-ix,v=y-iy;
            u=u*u*(3-2*u); v=v*v*(3-2*v);
            double low=(1-u)*Hash(ix,iy,seed)+u*Hash(ix+1,iy,seed);
            double high=(1-u)*Hash(ix,iy+1,seed)+u*Hash(ix+1,iy+1,seed);
            return low+(high-low)*v;
        }
        protected override void OnRender(DrawingContext dc) {
            double w=ActualWidth,h=ActualHeight;
            if(w<=0 || h<=0) return;
            // Overlapping banks fill long desktops without stretching each cloud.
            double bankW=Math.Min(w,h*1.78),bankH=Math.Min(h,w/1.45);
            int cols=Math.Max(1,(int)Math.Ceiling(w/bankW)),rows=Math.Max(1,(int)Math.Ceiling(h/bankH));
            for(int row=0;row<rows;row++) for(int col=0;col<cols;col++) for(int i=0;i<3;i++) {
                double x=(col+.5)*w/cols,y=(row+.5)*h/rows;
                double travel=Math.Sqrt(Math.Pow((x-MouthX)/bankW,2)+Math.Pow((y-MouthY)/bankH,2));
                double age=Phase-i*.7-Math.Min(2.2,travel*.85);
                if(age<=0 || age>=15) continue;
                double t=Math.Min(1,age/8.5), spread=t*t*(3-2*t);
                double cx=MouthX+(x+bankW*.045*Math.Sin(age*.38+i+row+col)-MouthX)*spread;
                double cy=MouthY+(y+bankH*.07*Math.Cos(age*.3+i+row-col)-MouthY)*spread;
                cx+=Direction*Math.Sin(t*Math.PI)*bankW*.09;
                double sw=16+bankW*(1.60+.08*i)*spread,sh=9+bankH*(1.52+.08*i)*spread;
                dc.PushOpacity(.53*Math.Min(1,age/.8)*Math.Min(1,(15-age)/5));
                dc.DrawImage(sheets[i],new Rect(cx-sw/2,cy-sh/2,sw,sh));
                dc.Pop();
            }
        }
    }
    void RestFog() {
        puffAt=double.NaN;
        upper.Opacity=tip.Opacity=1;
        if(fogLayer!=null && fogLayer.IsVisible) fogLayer.Hide();
        if(vape!=null) ShowPart(vape,false);
    }
    void Chill(double left,double top,double rightEdge,double bottom,bool jumping) {
        if(CalmMotion || !fogEnabled || !vapeEnabled || jumping || Now-jump<2.5) { RestFog(); return; }
        if(double.IsNaN(puffAt)) puffAt=Now+14;
        double age=Now-puffAt;
        if(age<0) return;
        if(age>=19) { RestFog(); puffAt=Now+55; return; }
        bool inhale=age<2.3;
        double blend=Math.Max(0,Math.Min(1,Math.Min(age/.42,(2.3-age)/.46)));
        blend=blend*blend*(3-2*blend);
        vape.Opacity=blend;
        ShowPart(vape,inhale && !SkinForeign);
        // Feather the transition between the resting and vaping poses.
        upper.Opacity=tip.Opacity=1-blend;
        ShowPart(upper,blend<1); ShowPart(tip,blend<1);
        recoil.ScaleY+=.019*Math.Sin(Math.PI*Math.Min(1,age/2.3));
        if(inhale || rightEdge<=left || bottom<=top) return;
        if(fogLayer==null) {
            cloud=new Vapor { IsHitTestVisible=false, ClipToBounds=true,CacheMode=new BitmapCache { RenderAtScale=.25,SnapsToDevicePixels=false } };
            RenderOptions.SetBitmapScalingMode(cloud,BitmapScalingMode.Linear);
            fogLayer=Layer(cloud);
            var hwnd=new WindowInteropHelper(fogLayer).EnsureHandle();
            WriteStyle(hwnd,-20,ReadStyle(hwnd,-20)|0x20|0x08000000|0x80);
        }
        double mouthX=witch.Left+Width*.45, mouthY=witch.Top+Height*.25;
        // Only the monitor she is on: the fog is one transparent window that Windows copies whole every frame,
        // so spanning all monitors doubled the work and made the smoke stutter.
        var bounds=System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(witch).Handle).Bounds;
        var scale=PresentationSource.FromVisual(witch).CompositionTarget.TransformFromDevice;
        PlaceFog(bounds,scale,mouthX,mouthY,age-2.3);
    }
    void PlaceFog(System.Drawing.Rectangle bounds,Matrix scale,double mouthX,double mouthY,double phase) {
        double left=bounds.Left*scale.M11,rightEdge=bounds.Right*scale.M11;
        double top=bounds.Top*scale.M22,bottom=bounds.Bottom*scale.M22;
        fogLayer.Width=rightEdge-left; fogLayer.Height=bottom-top;
        cloud.MouthX=mouthX-left; cloud.MouthY=mouthY-top;
        cloud.Direction=mouthX<(left+rightEdge)/2?1:-1;
        cloud.Phase=phase;
        fogLayer.Opacity=fogOpacity/100.0;
        cloud.InvalidateVisual();
        Place(fogLayer,left,top);
    }
}
