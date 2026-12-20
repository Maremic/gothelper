using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Náhled skinu bez spuštění Abyssy: skincheck.exe <id skinu> <výstup.png>
// Postaví postavu se zvoleným skinem (jako při startu), vykreslí klid, práci u notebooku a ranní pózu vedle sebe
// a uloží je do PNG. Výběr skinu se nastaví jen pro tento běh (vybrany-skin.txt se vrátí, jak byl).
partial class Abyssa {
    public static int SkinCheckMain(string id,string output) {
        string before=File.Exists(skinChoicePath)?File.ReadAllText(skinChoicePath):null;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(skinChoicePath));
            File.WriteAllText(skinChoicePath,id);
            LoadSkin(AppDomain.CurrentDomain.BaseDirectory);
        } finally {
            if(before==null) File.Delete(skinChoicePath); else File.WriteAllText(skinChoicePath,before);
        }
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        app.Dispatcher.BeginInvoke(new Action(delegate {
            foreach(Window w in app.Windows) if(w.Title=="Abyssa · Pracovní okna") { w.Close(); break; }
        }));
        var ghost=new Abyssa(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"abyssa.png"));
        ghost.frames.Stop();
        var body=(FrameworkElement)ghost.witch.Content;
        var strip=new RenderTargetBitmap((int)(Width*3),(int)Height,96,96,PixelFormats.Pbgra32);
        Action<int> shot=delegate(int slot) {
            // Skutečné okno postavy, ale mimo obrazovku: rozvržení je pak stejné jako v Abysse.
            ghost.witch.Left=-20000;ghost.witch.Top=-20000;ghost.witch.Width=Width;ghost.witch.Height=Height;
            if(!ghost.witch.IsVisible) ghost.witch.Show();
            ghost.witch.UpdateLayout();
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen()) dc.DrawRectangle(new VisualBrush(body) { Viewbox=new Rect(0,0,Width,Height),ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill },null,new Rect(slot*Width,0,Width,Height));
            strip.Render(v);
        };
        shot(0);
        ShowPart(ghost.upper,false);ShowPart(ghost.tip,false);ShowPart(ghost.workArt,true);ghost.ShowActivity();shot(1);ShowPart(ghost.workArt,false);ghost.HideActivity();
        if(ghost.moodArt.ContainsKey("morning")) ghost.ShowMood("morning");
        shot(2);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(strip));
        using(var f=File.Create(output)) enc.Save(f);
        Console.WriteLine("skin="+skinId+" slozky="+skinDirs.Count+" cizi="+SkinForeign+" ramecek="+ghost.Tone("ramecek-terminalu").Color);
        return 0;
    }
}
class SkinCheckEntry { [STAThread] static int Main(string[] args) { return Abyssa.SkinCheckMain(args[0],args[1]); } }
