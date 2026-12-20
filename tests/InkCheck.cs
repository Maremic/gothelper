using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Kontrola kletby (windows/Haunt.cs InkSurface) bez Abyssy: vykreslí plně rozrostlou kletbu přes okno 420 × 280 pro Abyssu
// (vektorová chapadla, měsíc s čarodějnicí, barvy z výchozích Tones) a pro postavy (ramena okraj-*.png, pečeť).
//   InkCheck.exe <složka skins> <výstup.png>
partial class Abyssa {
    public static int InkCheckMain(string skins,string output) {
        Func<string,Color> c=hex => (Color)ColorConverter.ConvertFromString(hex);
        var border=new Pen(new SolidColorBrush(c("#EB0C1114")),1);border.Freeze();
        var abyssaArms=new ArmPalette { Skin=c("#2F413A"),Shadow=c("#0B0F13"),Lip=new SolidColorBrush(c("#D483998C")),Border=border,Key="abyssa" };
        string[] who={null,"rytir","nekromant","kostlivec"};
        const int w=420,h=280;
        var sheet=new DrawingVisual();
        using(var dc=sheet.RenderOpen()) {
            for(int i=0;i<who.Length;i++) {
                var s=new InkSurface { Wash=new SolidColorBrush(c("#6307251D")),Moon=new SolidColorBrush(c("#8FBC8F")),Smoke=c("#091814"),
                    Palette=abyssaArms,Growth=1,Clock=3,Foreign=who[i]!=null };
                if(who[i]!=null && Directory.Exists(Path.Combine(skins,who[i]))) {   // prémiové skiny jen s prémiovou složkou
                    foreach(string f in Directory.GetFiles(Path.Combine(skins,who[i]),"okraj*.png")) s.SkinArms.Add(new BitmapImage(new Uri(Path.GetFullPath(f))));
                    string seal=Path.Combine(skins,who[i],"pult-pecet.png");
                    if(File.Exists(seal)) s.Seal=new BitmapImage(new Uri(Path.GetFullPath(seal)));
                }
                s.Measure(new Size(w,h));s.Arrange(new Rect(0,0,w,h));
                var one=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);one.Render(s);
                double x=(i%2)*(w+10),y=(i/2)*(h+10);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(200,200,205)),null,new Rect(x,y,w,h));   // „okno“ pod kletbou
                dc.DrawImage(one,new Rect(x,y,w,h));
            }
        }
        var bmp=new RenderTargetBitmap(2*w+10,2*h+10,96,96,PixelFormats.Pbgra32);bmp.Render(sheet);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(output)) enc.Save(f);
        Console.WriteLine("INK-OK "+output);
        return 0;
    }
}
static class InkCheckEntry { [STAThread] static int Main(string[] a) { return Abyssa.InkCheckMain(a[0],a[1]); } }
