using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Pro tests/lista_nazvu_check.py: lišta nad terminálem ukáže celý název a dlouhý zalomí (svitek ho ořezával, 30. 12. 2026).
partial class Abyssa {
    internal static int DeskTitleCheck(string picture) {
        var bar=new DeskTitleBar();
        var host=new Grid { Width=700,Height=140,Background=Brushes.Black };
        host.Children.Add(bar.Root);
        Action layout=delegate { for(int i=0;i<2;i++) { host.InvalidateMeasure();host.Measure(new Size(700,140));host.Arrange(new Rect(0,0,700,140));host.UpdateLayout(); } };
        Action<string> fill=t => { bar.Fill(t,"čeká na tebe","gothelper-wt-lista · větev pult-lista-nazvu",Brushes.Orange,Brushes.DarkSlateGray,Brushes.Gray,Brushes.Ivory,Brushes.Silver);layout(); };
        if(bar.Room!=0) return 1;                                   // schovaná nebere místo
        fill("Krátký");
        double one=bar.Room;
        if(one<20) return 2;
        string full="Lišta nad terminálem na pultu s celým názvem session, aby šel přečíst i ten, který se na úzký svitek nevejde · díl 3";
        fill(full);
        var texts=((DockPanel)bar.Root.Child).Children.OfType<TextBlock>().ToList();
        var name=texts.Single(t => t.Text==full);                    // celý text, nic neubráno
        if(name.TextTrimming!=TextTrimming.None || name.TextWrapping!=TextWrapping.Wrap) return 3;
        if(bar.Room<one+10) return 4;                               // zalomil se, lišta narostla
        var bmp=new RenderTargetBitmap(700,140,96,96,PixelFormats.Pbgra32);bmp.Render(host);
        if(picture!=null) { var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(picture)) png.Save(f); }
        bar.Root.Visibility=Visibility.Collapsed;
        return bar.Room==0?0:5;
    }
}
static class DeskTitleCheckEntry { [STAThread] static int Main(string[] a) { return Abyssa.DeskTitleCheck(a.Length>0?a[0]:null); } }
