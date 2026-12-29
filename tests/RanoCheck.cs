using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Kontrola týdenních novinek v okně Přehled dne (windows/DayOverview.cs): čtení novinky.tsv a karta s tlačítky, bez spuštění Abyssy.
// Spouští ji tests/rano_check.py; argumenty: novinky.tsv, opravy.tsv, kam uložit obrázek (nepovinné).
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
        // Doporučení ze skupiny na WhatsAppu nemá odkaz: karta je bez tlačítka Zdroj.
        var chat=ParseNews("ab12\tBludiště · Zvuky\tHodí se. Licence: MIT.\tVyzkoušet.\t\n");
        check(chat.Count==1 && buttons(app.NewsCard(chat[0])).Length==2,"doporučení bez odkazu");
        var todo=ParseDayQuests("12\t2026-12-08\tkrátce\tcelý text\r\n12;rm\t\tx\tx\n13\tmálo polí\n");
        check(todo.Count==1 && todo[0][3]=="celý text" && ParseDayQuests(null).Count==0,"questy-dnes.tsv");
        var quest=app.DayQuestCard(todo[0]);
        check(buttons(quest).Length==3,"Hotovo, Za týden a Zahodit");
        var late=app.DayQuestCard(new[] { "86","2026-12-14","krátce","celý text" },true);
        Func<UIElement,string> head=card => ((StackPanel)((Border)card).Child).Children.OfType<TextBlock>().First().Text;
        check(buttons(late).Length==3 && head(late)=="quest:86 · termín 14. 12." && head(quest)=="quest:12 · z 8. 12.","prošlý termín: "+head(late));
        var fixes=ParseFixes(File.ReadAllText(a[1]));
        check(fixes.Count==2 && fixes[1][2]=="Staré logo" && ParseFixes(null).Count==0,"opravy.tsv");
        var fix=app.FixCard(fixes[1]);
        check(string.Join(",",buttons(fix).Select(b => (string)b.Content))=="Opravit zdroj,Zapsat pravidlo,Ne","tlačítka opravy");
        check(((StackPanel)((Border)fix).Child).Children.OfType<TextBlock>().Any(t => t.Text.Contains("“\n") && t.Text.Contains("pořád staré logo")),"citace pod sebou");
        // Větve se sbalí, zbytek okna (i části za nimi) zůstane.
        var parts=SplitBranches("── Ráno ──\nčeká\n\n"+DayBranches+"\n\nNESLOUČENÉ · x\n\n── Co session udělaly ──\nkrok");
        check(parts[1]=="NESLOUČENÉ · x" && parts[0]=="── Ráno ──\nčeká\n\n── Co session udělaly ──\nkrok","větve: "+parts[0]+"|"+parts[1]);
        check(SplitBranches("a "+DayBranches+"\nv")[1]=="v" && SplitBranches("bez")[1]==null && SplitBranches(null)[0]==null,"text bez větví");
        // Proužek: klik na text otevře, křížek jen zavře.
        int opened=0,closed=0;
        var bar=app.MorningBar("čeká na tebe 2 · termíny 3",() => opened++,() => closed++);
        check(!bar.ShowActivated && bar.Topmost && !bar.ShowInTaskbar,"proužek nesmí vzít klávesnici");
        var strip=(Border)bar.Content;
        var cross=((DockPanel)strip.Child).Children.OfType<TextBlock>().Single();
        Func<System.Windows.Input.MouseButtonEventArgs> click=() => new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left) { RoutedEvent=UIElement.MouseLeftButtonUpEvent };
        cross.RaiseEvent(click());check(opened==0 && closed==1,"křížek");
        strip.RaiseEvent(click());check(opened==1 && closed==1,"klik na proužek");
        // Proužek s tlačítky (aktualizace): klik vedle nic neudělá, tlačítko udělá svoje.
        int pressed=0;
        var update=app.NoticeBar("Je nová verze cda6539","Hláška po výměně přijde hned","",null,() => closed++,new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string,Action>> {
            new System.Collections.Generic.KeyValuePair<string,Action>("Aktualizovat",() => pressed++),new System.Collections.Generic.KeyValuePair<string,Action>("Tuhle vynechat",() => { }) });
        var offer=(Border)update.Content;offer.RaiseEvent(click());check(pressed==0 && closed==1,"klik vedle tlačítek");
        var choices=((DockPanel)offer.Child).Children.OfType<StackPanel>().Single().Children.OfType<WrapPanel>().Single().Children.OfType<Button>().ToArray();
        choices[0].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));check(choices.Length==2 && pressed==1,"tlačítko v proužku");
        if(a.Length>2) {
            update.Content=null;
            bar.Content=null;
            var all=new StackPanel();all.Children.Add(strip);all.Children.Add(offer);all.Children.Add(shown);all.Children.Add(fix);all.Children.Add(late);all.Children.Add(quest);
            var frame=new Border { Child=all,Background=Brushes.White,Padding=new Thickness(12),Width=700 };
            frame.Measure(new Size(700,1000));frame.Arrange(new Rect(frame.DesiredSize));frame.UpdateLayout();
            var image=new RenderTargetBitmap(700,(int)frame.ActualHeight,96,96,PixelFormats.Pbgra32);image.Render(frame);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
            using(var file=File.Create(a[2])) png.Save(file);
        }
        return 0;
    }
}
static class RanoCheckEntry { [STAThread] static int Main(string[] a) { return Abyssa.RanoCheckMain(a); } }
