using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Kontrola drah ve velínu (VelinBoard.cs DrawTraceOn) bez Abyssy: vykreslí svitek, stůl s deskou a kartu a mezi nimi
// zlaté dráhy stejnými body jako VelinBoard.Traces (svitek → stůl, karta → deska), uloží PNG k prohlédnutí.
//   TraceCheck.exe <výstup.png>
static class TraceCheckEntry {
    [STAThread] static int Main(string[] args) {
        if(args.Length<1) { Console.WriteLine("TraceCheck.exe <výstup.png>");return 2; }
        const double W=760,H=420;
        var stage=new Canvas { Width=W,Height=H,Background=new SolidColorBrush(Color.FromRgb(0x1A,0x13,0x20)) };
        Func<double,double,double,double,Brush,string,Border> box=(bx,by0,w,h,bg,text) => {
            var b=new Border { Width=w,Height=h,Background=bg,Child=new TextBlock { Text=text,Foreground=Brushes.Ivory,Margin=new Thickness(6,3,0,0) } };
            Canvas.SetLeft(b,bx);Canvas.SetTop(b,by0);stage.Children.Add(b);return b;
        };
        var paper=new SolidColorBrush(Color.FromRgb(0xE9,0xDC,0xBC));
        box(10,40,200,28,paper,"");box(10,74,200,28,paper,"");
        Rect scroll=new Rect(10,40,200,28),desk=new Rect(240,20,500,230),board=new Rect(240,250,500,54),card=new Rect(240,360,500,34);
        box(desk.X,desk.Y,desk.Width,desk.Height,Brushes.Black,"terminál na stole");
        box(board.X,board.Y,board.Width,board.Height,new SolidColorBrush(Color.FromRgb(0x1D,0x2A,0x20)),"SHRNUTÍ POSLEDNÍ ODPOVĚDI · 14:52 · ✦ Haiku");
        box(240,316,500,34,new SolidColorBrush(Color.FromRgb(0x28,0x1D,0x32)),"a · prod chyby  ptá se");
        box(card.X,card.Y,card.Width,card.Height,new SolidColorBrush(Color.FromRgb(0x28,0x1D,0x32)),"gothelp · pult  (na stole)");
        var layer=new Canvas { Width=W,Height=H };stage.Children.Add(layer);
        var gold=new SolidColorBrush(Color.FromRgb(0xD9,0xB8,0x4A));var dark=new SolidColorBrush(Color.FromRgb(0x3A,0x2F,0x12));
        double y=scroll.Top+14,ty=Math.Max(desk.Top+18,Math.Min(desk.Bottom-18,y)),mx=Math.Round((scroll.Right+desk.Left)/2);
        Abyssa.DrawTraceOn(layer,new[] { new Point(scroll.Right,y),new Point(mx,y),new Point(mx,ty+60),new Point(desk.Left,ty+60) },gold,dark);
        double cy=card.Top+14,by=board.Top+board.Height/2,gx=Math.Min(card.Left,board.Left)-6;
        Abyssa.DrawTraceOn(layer,new[] { new Point(card.Left,cy),new Point(gx,cy),new Point(gx,by),new Point(board.Left,by) },gold,dark);
        stage.Measure(new Size(W,H));stage.Arrange(new Rect(0,0,W,H));stage.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)W,(int)H,96,96,PixelFormats.Pbgra32);bmp.Render(stage);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(args[0])) enc.Save(f);
        Console.WriteLine("ok "+layer.Children.Count+" prvků");
        return layer.Children.Count==12?0:1;   // 2 dráhy × (podklad + spoj + 2 plošky + 2 dírky)
    }
}
