using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Kontrola okna Prověřit (windows/PultSkeptik.cs): čtení výstupu connect.py skeptik a vykreslení nálezu, bez spuštění Abyssy.
// Vstup = skutečný výstup konektoru (tests/skeptik_check.py --dump <soubor>); druhý argument = kam uložit obrázek (nepovinné).
partial class Abyssa {
    public static int SkeptikCheckMain(string[] a) {
        Func<bool,string,bool> check=(ok,what) => { if(!ok) throw new Exception("SkeptikCheck: "+what);return true; };
        var run=ParseSkeptic(File.ReadAllText(a[0]));
        check(run.Error=="" && run.Tokens==120 && run.Dropped==2 && !run.Cut && run.Summary.Contains("a.py"),"hlavička");
        check(run.Findings.Count==1 && run.Findings[0].Line==1 && run.Findings[0].File=="a.py","nález");
        check(run.Findings[0].Scenario=="n = 0 pád\ndruhý řádek" && run.Findings[0].Impact=="C:\\nic","konec řádku a lomítko");
        check(SkepticMessage(run.Findings[0]).Contains("a.py:1\r\n> y = 1 / n"),"text k opravě");
        check(ParseSkeptic("@chyba\tstrop\n").Error=="strop" && ParseSkeptic(null).Error.Length>0 && ParseSkeptic("").Error.Length>0,"chyby");

        // Prázdný objekt: konstruktor by spustil celou Abyssu (stejně jako QueueCheck).
        var app=(Abyssa)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Abyssa));
        typeof(Abyssa).GetField("skepticRuns",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
            .SetValue(app,new Dictionary<string,SkepticRun> { { "k",run },{ "bezi",new SkepticRun { Running=true } },{ "chyba",ParseSkeptic(null) } });
        check(app.SkepticLabel("bezi")!=app.SkepticLabel("neznama") && app.SkepticLabel("k").Contains("1") && app.SkepticLabel("chyba")!=app.SkepticLabel("k"),"tlačítko ukazuje stav");
        app.skepticBody=new StackPanel { Width=700,Background=app.PultPaper };
        app.skepticKey="bezi";app.FillSkeptic();check(app.skepticBody.Children.Count==2,"běžící kontrola: hodiny a vysvětlení");
        app.skepticKey="chyba";app.FillSkeptic();check(app.skepticBody.Children.Count==2,"chyba a Prověřit znovu");
        run.Findings[0].Verdict="skutecna";
        app.skepticKey="k";app.FillSkeptic();check(app.skepticBody.Children.OfType<Border>().Count()==1,"karta nálezu");
        if(a.Length>1) {
            app.skepticBody.Measure(new Size(700,2000));app.skepticBody.Arrange(new Rect(app.skepticBody.DesiredSize));app.skepticBody.UpdateLayout();
            var image=new RenderTargetBitmap(700,(int)app.skepticBody.ActualHeight,96,96,PixelFormats.Pbgra32);image.Render(app.skepticBody);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
            using(var file=File.Create(a[1])) png.Save(file);
        }
        Console.WriteLine("SKEPTIK-OKNO-OK");
        return 0;
    }
}
static class SkeptikCheckEntry { [STAThread] static int Main(string[] a) { return Abyssa.SkeptikCheckMain(a); } }
