using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Kontrola týdenních novinek v okně Přehled dne (windows/DayOverview.cs): čtení novinky.tsv a karta s tlačítky, bez spuštění Abyssy.
// Spouští ji tests/rano_check.py; první argument = novinky.tsv, druhý = kam uložit obrázek (nepovinné).
partial class Abyssa {
    public static int RanoCheckMain(string[] a) {
        Action<bool,string> check=(ok,what) => { if(!ok) throw new Exception("RanoCheck: "+what); };
        var news=ParseNews(File.ReadAllText(a[0]));
        check(news.Count==1 && news[0][1]=="Hlídání paměti" && news[0][4]=="https://a.example/1","novinky.tsv");
        check(ParseNews(null).Count==0 && ParseNews("").Count==0,"prázdný soubor");
        var app=(Abyssa)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Abyssa));
        Func<UIElement,Button[]> buttons=card => ((StackPanel)((Border)card).Child).Children.OfType<WrapPanel>().Single().Children.OfType<Button>().ToArray();
        var shown=app.NewsCard(news[0]);
        check(buttons(shown).Length==3,"Zkusit, Ne a Zdroj");
        check(buttons(app.NewsCard(new[] { "abcd","x","x","x","file:///c:/x.exe" })).Length==2,"odkaz na soubor nesmí mít tlačítko");
        if(a.Length>1) {
            var frame=new Border { Child=shown,Background=Brushes.White,Padding=new Thickness(12),Width=700 };
            frame.Measure(new Size(700,1000));frame.Arrange(new Rect(frame.DesiredSize));frame.UpdateLayout();
            var image=new RenderTargetBitmap(700,(int)frame.ActualHeight,96,96,PixelFormats.Pbgra32);image.Render(frame);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
            using(var file=File.Create(a[1])) png.Save(file);
        }
        return 0;
    }
}
static class RanoCheckEntry { [STAThread] static int Main(string[] a) { return Abyssa.RanoCheckMain(a); } }
