using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Kontrola barvy postavy (windows/SkinTint.cs) bez Abyssy:
//  1) čistá funkce RecolorHue: pixel v odstínu kostýmu dostane nový odstín, kůže/šedá/jiný odstín zůstanou,
//  2) náhled: TintCheck.exe <složka skins> <výstup.png> přebarví idle a 3 pózy každé postavy s „odstin“ na rudou, jedovou
//     a ledovou (řádek = postava, sloupce = původní + 3 barvy) – na oko, jestli se nebarví kůže a kosti.
partial class Abyssa {
    public static int TintCheckMain(string skins,string output) {
        var px=new byte[]{ 40,30,200,255,  150,170,220,255,  60,200,60,255,  128,128,128,255 }; // BGRA: červená, kůže, zelená, šedá
        var bmp=BitmapSource.Create(4,1,96,96,PixelFormats.Bgra32,null,px,16);
        var outPx=new byte[16];new FormatConvertedBitmap(RecolorHue(bmp,345,22,.3,220,1),PixelFormats.Bgra32,null,0).CopyPixels(outPx,16,0);
        double h,s,l;ToHsl(Color.FromRgb(outPx[2],outPx[1],outPx[0]),out h,out s,out l);
        if(Math.Abs(h-220)>3) throw new Exception("TintCheck: červený pixel nemá nový odstín ("+h+")");
        for(int i=4;i<16;i++) if(outPx[i]!=px[i]) throw new Exception("TintCheck: změnil se pixel mimo kostým (bajt "+i+")");
        var tones=new[]{ "#E0203A","#2EE6A8","#38C8FF" };
        // Skiny s odstínem jsou prémiové (GOTHELPER_PREMIUM_DIR\skins); bez nich náhled nemá co ukázat.
        string[] ids=new[]{"nekromant","carodej","carodejnice","rytir"}.Where(id => File.Exists(Path.Combine(skins,id,"skin.txt"))).ToArray();
        if(ids.Length==0) { Console.WriteLine("TINT-OK (bez prémiových skinů jen kontrola RecolorHue)");return 0; }
        string[] poses={"idle.png","idle-2.png","deliver.png","knit-3.png"};
        const int cell=200,row=110;
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()) {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(28,22,34)),null,new Rect(0,0,4*cell*2,ids.Length*row));
            for(int r=0;r<ids.Length;r++) {
                var cfg=File.ReadAllText(Path.Combine(skins,ids[r],"skin.txt"));
                Func<string,double> val=key => { foreach(string line in cfg.Split('\n')) { var t=line.Trim();if(t.StartsWith(key+" ")||t.StartsWith(key+"=")) return double.Parse(t.Substring(t.IndexOf('=')+1).Trim(),System.Globalization.CultureInfo.InvariantCulture); } return double.NaN; };
                double center=val("odstin"),range=val("odstin-rozsah"),sat=val("odstin-sytost");
                for(int c=0;c<4;c++) {
                    double th=0,ts,tl;
                    if(c>0) ToHsl((Color)ColorConverter.ConvertFromString(tones[c-1]),out th,out ts,out tl);
                    double x=c*cell*2+4;
                    foreach(string pose in poses) {
                        var raw=new BitmapImage(new Uri(Path.GetFullPath(Path.Combine(skins,ids[r],pose))));
                        BitmapSource art=c==0?raw:RecolorHue(raw,center,range,sat,th,1);
                        double k=Math.Min(2,(row-8.0)/art.PixelHeight);
                        var group=new DrawingGroup();RenderOptions.SetBitmapScalingMode(group,BitmapScalingMode.NearestNeighbor);
                        using(var g=group.Open()) g.DrawImage(art,new Rect(x,r*row+row-art.PixelHeight*k-2,art.PixelWidth*k,art.PixelHeight*k));
                        dc.DrawDrawing(group);x+=art.PixelWidth*k+4;
                    }
                }
            }
        }
        var bmpOut=new RenderTargetBitmap(4*cell*2,ids.Length*row,96,96,PixelFormats.Pbgra32);bmpOut.Render(visual);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmpOut));
        using(var f=File.Create(output)) enc.Save(f);
        Console.WriteLine("TINT-OK "+output);
        return 0;
    }
}
partial class Abyssa {
    // Abyssa ve zvolené barvě (stejné volání jako Violet() se SkinTint): TintCheck.exe abyssa <složka windows> <výstup.png>
    public static int TintAbyssaMain(string windows,string output) {
        string[] files={"abyssa.png","working.png","claude-read.png","finished.png","peek-hat.png","gauge-1.png"};
        string[] tones={null,"#E0203A","#38C8FF","#FFB020"};
        var visual=new DrawingVisual();double rowH=170;
        using(var dc=visual.RenderOpen()) {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(28,22,34)),null,new Rect(0,0,1400,rowH*tones.Length));
            for(int r=0;r<tones.Length;r++) {
                double x=4;
                foreach(string f in files) {
                    BitmapSource art=new BitmapImage(new Uri(Path.GetFullPath(Path.Combine(windows,f))));
                    if(tones[r]!=null) { double th,ts,tl;ToHsl((Color)ColorConverter.ConvertFromString(tones[r]),out th,out ts,out tl);art=RecolorHue(art,165,55,.06,th,1.8); }
                    double k=(rowH-8)/art.PixelHeight;if(art.PixelWidth*k>300) k=300.0/art.PixelWidth;
                    dc.DrawImage(art,new Rect(x,r*rowH+4,art.PixelWidth*k,art.PixelHeight*k));x+=art.PixelWidth*k+6;
                }
            }
        }
        var bmp=new RenderTargetBitmap(1400,(int)(rowH*tones.Length),96,96,PixelFormats.Pbgra32);bmp.Render(visual);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(output)) enc.Save(f);
        Console.WriteLine("TINT-ABYSSA-OK "+output);
        return 0;
    }
}
static class TintCheckEntry { [STAThread] static int Main(string[] a) { return a[0]=="abyssa"?Abyssa.TintAbyssaMain(a[1],a[2]):Abyssa.TintCheckMain(a[0],a[1]); } }
