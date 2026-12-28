using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Pro tests/hodiny_check.py: hodiny u čekání mimo převod session (quest:275). Hlídá hlavně, že okénko „Odesílám…“ nezmizí dřív,
// než přijde výsledek (do 28. 12. 2026 zmizelo po 8 s, i když probuzení uspané session trvá až minutu a půl), a že po něm nic neběží.
partial class Abyssa {
    static void HodinyPump(double seconds) {
        var frame=new DispatcherFrame();var t=new DispatcherTimer { Interval=TimeSpan.FromSeconds(seconds) };
        t.Tick+=delegate { t.Stop();frame.Continue=false; };t.Start();Dispatcher.PushFrame(frame);
    }
    static void HodinyShot(FrameworkElement what,string path) {
        what.UpdateLayout();
        var image=new RenderTargetBitmap((int)(what.ActualWidth*2),(int)(what.ActualHeight*2),192,192,PixelFormats.Pbgra32);image.Render(what);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using(var file=File.Create(path)) png.Save(file);
    }
    internal static int HodinyCheck(string shots) {
        // Prázdný objekt: konstruktor by spustil celou Abyssu (stejně jako SkeptikCheck).
        var app=(Abyssa)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Abyssa));
        app.sentToastSending="";
        app.SentToastEnd();                                                    // okénko ještě nebylo: nesmí spadnout
        app.SentToast("sending","Odesílám do „košík“…","oprav platbu");
        if(app.sentToastTimer.Interval.TotalSeconds<100) return 1;             // drží aspoň po dobu probouzení session (90 s)
        var badge=app.sentToastWait.Child;
        if(badge==null || app.sentToastTitle.Visibility==Visibility.Visible) return 2;
        app.SentToast("sending","Odesílám do „košík“…","oprav platbu");
        if(!ReferenceEquals(badge,app.sentToastWait.Child)) return 3;          // stejná hláška podruhé: čas běží dál
        if(shots!=null) { HodinyPump(1.3);HodinyShot(app.sentToastFrame,shots+"-okenko.png"); }
        app.SentToast("ok","✓ Doručeno","");
        if(app.sentToastWait.Child!=null || app.sentToastTitle.Visibility!=Visibility.Visible || app.sentToastTimer.Interval.TotalSeconds!=4) return 4;
        app.SentToastEnd();if(!app.sentToast.IsVisible) return 5;              // výsledek se tím neschová
        app.SentToast("sending","Odesílám…","");app.SentToastEnd();
        if(app.sentToast.IsVisible || app.sentToastWait.Child!=null) return 6; // pokračuje se přes terminál

        var button=new Button { Content="Navrhnout",Padding=new Thickness(8,1,8,1),Foreground=Brushes.Ivory,Background=app.Tone("pult-tlacitko"),BorderBrush=app.PultRim };
        WaitButton(button,"Píšu…");
        var words=((Panel)button.Content).Children.OfType<TextBlock>().First();
        if(button.IsHitTestVisible || button.Focusable || !button.IsEnabled || !words.Text.StartsWith("Píšu · ") || words.Foreground!=button.Foreground) return 7;
        if(shots!=null) {
            var strong=new Button { Padding=new Thickness(10,3,10,3),FontWeight=FontWeights.SemiBold,Foreground=Brushes.Ivory,Background=app.Tone("pult-tlacitko-silne"),BorderBrush=app.PultRim };
            WaitButton(strong,"Claude rozděluje…");
            var plain=new Button { Padding=new Thickness(9,2,9,2) };WaitButton(plain,"Čtu, chvilku nesahej…");
            var idle=new Button { Content="Skrýt",Padding=new Thickness(8,1,8,1),Foreground=Brushes.Ivory,Background=app.Tone("pult-tlacitko"),BorderBrush=app.PultRim };
            var row=new WrapPanel { Margin=new Thickness(12) };
            foreach(var b in new[]{ button,idle,strong,plain }) { b.Margin=new Thickness(0,0,8,0);row.Children.Add(b); }
            var box=new Border { Child=row,Background=app.PultPaper };
            var win=new Window { Content=box,Left=-3000,Top=0,SizeToContent=SizeToContent.WidthAndHeight,WindowStyle=WindowStyle.None,ShowInTaskbar=false,ShowActivated=false };
            win.Show();HodinyPump(1.3);HodinyShot(box,shots+"-tlacitka.png");win.Close();
        }
        WaitButtonDone(button,"Navrhnout");
        if(!button.IsHitTestVisible || !button.Focusable || (string)button.Content!="Navrhnout") return 8;
        return 0;
    }
}
static class HodinyCheckEntry {
    [STAThread] static int Main(string[] args) {
        int step=99;
        try { step=Abyssa.HodinyCheck(args.Length>0?args[0]:null); } catch(Exception ex) { Console.WriteLine(ex); }
        // Výsledek i textem: konec procesu s otevřeným okénkem Windows hlásí jako pád a přepsal by návratový kód.
        Console.WriteLine("vysledek "+step);Console.Out.Flush();
        Dispatcher.CurrentDispatcher.InvokeShutdown();
        return step;
    }
}
