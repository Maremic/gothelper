using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Kontrola plakety nad stolem velínu (VelinPlaque.cs) bez Abyssy: vykreslí plakety v barvách několika skinů nad kouskem
// „stolu“ do PNG a ověří, že text je na plaketě čitelný (tělo plakety je tmavé i u skinů se světlým rámečkem).
//   PlaqueCheck.exe <výstup.png> <složka skins> [abyssa-pecet.png] [okno.png]
// Překlad (z windows\, stejné odkazy jako Spustit.cmd): csc /target:exe /main:PlaqueCheckEntry … ..\tests\PlaqueCheck.cs ..\tests\FrameCheck.cs
//   okno.png = volitelný snímek terminálu, který se dá pod plaketu jako „okno na stole“
static class PlaqueCheckEntry {
    [STAThread] static int Main(string[] args) {
        if(args.Length<2) { Console.WriteLine("PlaqueCheck.exe <výstup.png> <skins> [abyssa-pecet.png] [okno.png]");return 2; }
        return Abyssa.PlaqueCheckMain(args[0],args[1],args.Length>2?args[2]:null,args.Length>3?args[3]:null);
    }
}
partial class Abyssa {
    // id skinu (složka), název, ramecek-terminalu, karta-okraj, pult-titulek, pult-tlumene, stav, text stavu
    static readonly string[][] plaqueCases={
        new[]{"","Abyssa zelená","#1E4234","#78A082","#C9DDB0","#AFA5BE","working","přemýšlí"},
        new[]{"","Abyssa fialová","#4A264E","#966EAA","#E2C9F0","#AFA5BE","waiting","ptá se"},
        new[]{"technicka","Technická (krvavá)","#3A0A12","#E0203A","#E6E1E3","#8A8088","idle","hotovo"},
        new[]{"rytir","Rytíř","#7E9EC4","#A3C5EC","#F4CC72","#C2D3EC","working","píše kód"},
        new[]{"kostlivec","Kostlivec","#B29B7F","#E2CDA7","#FFAB79","#E8D8C2","waiting","ptá se"},
        new[]{"carodej","Čaroděj","#9C85CB","#C9AFFA","#8BCBFF","#D9C6F4","idle","hotovo"},
    };
    public static int PlaqueCheckMain(string output,string skins,string abyssaSeal,string window) {
        const double W=620,H=96,height=30;
        var states=new System.Collections.Generic.Dictionary<string,string>{{"working","#F0CD6E"},{"waiting","#CDA0FF"},{"idle","#96E1A0"}};
        var page=new StackPanel { Background=new SolidColorBrush(Color.FromRgb(0x0B,0x08,0x10)) };
        BitmapSource shot=window!=null && File.Exists(window)?new BitmapImage(new Uri(Path.GetFullPath(window))):null;
        var checks=new System.Collections.Generic.List<Tuple<Plaque,Canvas,string>>();
        foreach(var c in plaqueCases) {
            string sealPath=c[0].Length>0?Path.Combine(skins,c[0],"pult-pecet.png"):abyssaSeal;
            var look=new PlaqueLook { Metal=(Color)ColorConverter.ConvertFromString(c[2]),Rim=Brush(c[3]),Text=Brush(c[4]),Dim=Brush(c[5]),Mark="◉",
                Seal=sealPath!=null && File.Exists(sealPath) && c[0]!="technicka"?new BitmapImage(new Uri(Path.GetFullPath(sealPath))):null };
            var stage=new Canvas { Width=W,Height=H,Background=new SolidColorBrush(Color.FromRgb(0x1A,0x13,0x20)) };
            // Stůl: rám a okno (snímek terminálu nebo černá plocha), nahoře místo pro plaketu.
            var desk=new Border { Width=W-40,Height=H-height-6,BorderBrush=look.Rim,BorderThickness=new Thickness(1),Background=Brushes.Black,
                Child=shot!=null?(UIElement)new Image { Source=shot,Stretch=Stretch.UniformToFill,VerticalAlignment=VerticalAlignment.Top }:new Grid() };
            Canvas.SetLeft(desk,20);Canvas.SetTop(desk,height+2);stage.Children.Add(desk);
            var p=BuildPlaque(height);
            FillPlaque(p,look,"Pokračování podle předávky",c[7],(SolidColorBrush)Brush(states[c[6]]),"gothelp ⎇ main",0,W-200);
            stage.Children.Add(p.Root);
            stage.Children.Add(new TextBlock { Text=c[1],Foreground=Brushes.Gray,FontSize=11,Margin=new Thickness(W-150,H-16,0,0),Width=140,TextAlignment=TextAlignment.Right });
            page.Children.Add(stage);
            checks.Add(Tuple.Create(p,stage,c[1]));
        }
        page.Measure(new Size(W,double.PositiveInfinity));page.Arrange(new Rect(page.DesiredSize));page.UpdateLayout();
        // Plaketa uprostřed nad rámem, spodkem na lince (jako Terminals.cs u okna na stole).
        foreach(var t in checks) { Canvas.SetLeft(t.Item1.Root,(W-t.Item1.Root.ActualWidth)/2);Canvas.SetTop(t.Item1.Root,1); }
        page.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)(W*2),(int)(page.ActualHeight*2),192,192,PixelFormats.Pbgra32);bmp.Render(page);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(output)) enc.Save(f);
        // Plaketa je nakreslená (ne jen text na pozadí velínu) a je tmavá, aby světlé písmo vyniklo: měří se kousek těla
        // vpravo za tečkou stavu, v polovině výšky.
        double y=0;
        foreach(var t in checks) {
            double x=(W-t.Item1.Root.ActualWidth)/2+t.Item1.Root.ActualWidth-height*.45;
            var px=Pixel(bmp,x,y+1+height*.5);
            double lum=(.2126*px.R+.7152*px.G+.0722*px.B)/255;
            if(px.R==0x1A && px.G==0x13 && px.B==0x20) throw new Exception("PlaqueCheck: plaketa „"+t.Item3+"“ se nenakreslila");
            if(lum>.3) throw new Exception("PlaqueCheck: plaketa „"+t.Item3+"“ je moc světlá ("+lum.ToString("0.00")+")");
            y+=H;
        }
        Console.WriteLine("PLAQUE-OK "+output);
        return 0;
    }
    static Brush Brush(string hex) { var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b; }
}
