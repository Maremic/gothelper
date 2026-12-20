using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Kontrola devítidílného rámečku karty povolení (Asks.cs NineFrame) bez Abyssy: vykreslí bublinu s pokusnou ozdobou do PNG.
//   FrameCheck.exe <výstup.png> [ozdoba.png]   bez ozdoby si nakreslí vlastní (rohy zlaté, strany šedé, střed prázdný)
partial class Abyssa {
    public static int FrameCheckMain(string output,string art) {
        BitmapSource ornament=art!=null?new BitmapImage(new Uri(Path.GetFullPath(art))):TestOrnament();
        var text=new TextBlock { Text="Povolit příkaz?\ngit push origin main",Foreground=Brushes.Ivory,FontSize=17,TextWrapping=TextWrapping.Wrap,Width=262 };
        var bubble=new Border { Child=text,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(2),Padding=new Thickness(10,7,10,8),Width=286,
            Background=new SolidColorBrush(Color.FromRgb(0x2A,0x20,0x30)),BorderBrush=Brushes.OrangeRed };
        var box=new Grid();box.Children.Add(bubble);box.Children.Add(NineFrame(ornament,22));
        var stage=new Canvas { Width=340,Height=160,Background=new SolidColorBrush(Color.FromRgb(0x14,0x10,0x18)) };
        Canvas.SetLeft(box,27);Canvas.SetTop(box,30);stage.Children.Add(box);
        stage.Measure(new Size(340,160));stage.Arrange(new Rect(0,0,340,160));stage.UpdateLayout();
        var bmp=new RenderTargetBitmap(340*2,160*2,192,192,PixelFormats.Pbgra32);bmp.Render(stage);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(output)) enc.Save(f);
        // Kontrola: levý horní roh ozdoby (přes okraj bubliny) je zlatý, střed bubliny má barvu bubliny (ozdoba ho nezakryla).
        double top=Canvas.GetTop(box),left=Canvas.GetLeft(box),hgt=bubble.ActualHeight;
        if(art==null) {
            var corner=Pixel(bmp,left+2,top+2);var middle=Pixel(bmp,left+143,top+hgt/2);
            if(!(corner.R>200 && corner.G>150 && corner.B<100)) throw new Exception("FrameCheck: v rohu chybí ozdoba "+corner);
            if(!(middle.R==0x2A && middle.G==0x20 && middle.B==0x30) && !(middle.R>200)) throw new Exception("FrameCheck: střed bubliny zakrytý "+middle);
        }
        Console.WriteLine("FRAME-OK "+output);
        return 0;
    }
    static Color Pixel(BitmapSource b,double x,double y) {
        var px=new byte[4];b.CopyPixels(new Int32Rect((int)(x*2),(int)(y*2),1,1),px,4,0);return Color.FromArgb(px[3],px[2],px[1],px[0]);
    }
    static BitmapSource TestOrnament() {
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen()) {
            var gray=new SolidColorBrush(Color.FromRgb(0x90,0x90,0xA0));var gold=new SolidColorBrush(Color.FromRgb(0xE0,0xB0,0x40));
            dc.DrawRectangle(gray,null,new Rect(0,12,96,6));dc.DrawRectangle(gray,null,new Rect(0,78,96,6));
            dc.DrawRectangle(gray,null,new Rect(12,0,6,96));dc.DrawRectangle(gray,null,new Rect(78,0,6,96));
            foreach(var p in new[]{new Point(15,15),new Point(81,15),new Point(15,81),new Point(81,81)}) dc.DrawEllipse(gold,null,p,15,15);
        }
        var b=new RenderTargetBitmap(96,96,96,96,PixelFormats.Pbgra32);b.Render(v);b.Freeze();return b;
    }
}
static class FrameCheckEntry { [STAThread] static int Main(string[] a) { return Abyssa.FrameCheckMain(a[0],a.Length>1?a[1]:null); } }
