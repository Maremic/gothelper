using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Pro tests/prevod_check.py: převod session (windows/Transit.cs). S cestou k PNG navíc uloží náhled hodin ve čtyřech okamžicích.
partial class Abyssa {
    static SessionInfo Moved(string key,string parent="",string pane="",string cwd="/a") {
        return new SessionInfo { Key=key,ChainParent=parent,TmuxPane=pane,Cwd=cwd,Distro="Ubuntu",State="idle" };
    }
    internal static int TransitCheck() {
        // Hotovo, jakmile se nová ozve (i pozdě); otevírání smí 3 min, psaní předávky 15; hlášení chyby samo zmizí po 10 min.
        if(TransitStep("otevira",true,5)!="hotovo" || TransitStep("chyba",true,100)!="hotovo") return 1;
        if(TransitStep("otevira",false,100)!="" || TransitStep("otevira",false,181)!="chyba") return 2;
        if(TransitStep("pise",false,600)!="" || TransitStep("pise",false,901)!="chyba") return 3;
        if(TransitStep("chyba",false,599)!="" || TransitStep("chyba",false,601)!="zapomenout") return 4;
        // Nepovedený převod nad session, která pořád čeká, zůstane vidět i po delší době (quest:273).
        if(TransitStep("chyba",false,7200,true)!="" || TransitStep("chyba",true,7200,true)!="hotovo") return 14;
        // Nástupce se při mlčení WSL zkouší do limitu, nová session třikrát; odmítnutí tmuxem se donekonečna neopakuje.
        if(!StartTryAgain(true,-1,50,true) || StartTryAgain(true,-1,50,false) || StartTryAgain(true,1,3,true) || StartTryAgain(false,-1,3,true) || !StartTryAgain(false,-1,2,true)) return 15;
        if(ContinueLogLine(new DateTime(2026,12,30,9,5,1),"prevod-chyba","0123456789ab","WSL\tmlčí\nuž dlouho")!="2026-12-30 09:05:01\tprevod-chyba\t01234567\tWSL mlčí už dlouho\n") return 16;
        // Úkol z karty do běžící session: session bez okna (vestavěný terminál) nesmí skončit v čekání na okno (quest:219).
        if(RouteWay(true,false,false)!="zprava" || RouteWay(true,true,false)!="zprava" || RouteWay(false,false,false)!="nejde") return 17;
        if(RouteWay(false,true,true)!="terminal" || RouteWay(false,true,false)!="ceka") return 18;
        if(TransitSlow("otevira",30) || !TransitSlow("otevira",46) || TransitSlow("pise",60) || !TransitSlow("pise",181)) return 5;
        // Ukončování: minuta od posledního pokusu; výpadek WSL se opakuje jen u jedné session a jen do limitu.
        if(TransitStep("konci",false,59)!="" || TransitStep("konci",false,61)!="chyba" || TransitSlow("konci",14) || !TransitSlow("konci",16)) return 12;
        if(!EndTryAgain(-1,false,true) || EndTryAgain(-1,true,true) || EndTryAgain(-1,false,false) || EndTryAgain(4,false,true) || EndTryAgain(6,false,true)) return 13;
        var old=Moved("aaaa1111","","%1");var before=new HashSet<string> { "aaaa1111","bbbb2222" };
        var running=Moved("bbbb2222","aaaa1111","%2");var stranger=Moved("cccc3333","","%3");
        if(Successor(old,new[]{old,running,stranger},before,"%9",false)!=null) return 6;        // běžela už předtím nebo je cizí
        var byPane=Moved("dddd4444","","%9");var byChain=Moved("eeee5555","aaaa11","%5");
        if(Successor(old,new[]{old,stranger,byPane},before,"%9",false)!=byPane) return 7;
        if(Successor(old,new[]{old,stranger,byChain},before,"",false)!=byChain) return 8;
        if(Successor(old,new[]{old,stranger},before,"",true)!=stranger) return 9;               // okno: stejná složka
        if(Successor(old,new[]{old,Moved("ffff6666","","","/b")},before,"",true)!=null) return 10;
        Func<double,string> time=x => WaitTime(x).Replace('\u00a0',' ');
        if(time(0)!="0 s" || time(59.9)!="59 s" || time(75)!="1 min 15 s" || time(-3)!="0 s") return 11;
        return 0;
    }
    internal static int TransitPreview(string path) {
        var all=new StackPanel { Orientation=Orientation.Horizontal,Background=Brushes.Black };
        foreach(var look in new[]{ new[]{ "#EBECE4C8","#183026" },new[]{ "#2A1F3D","#E8E0F0" } }) {
            var ink=new SolidColorBrush((Color)ColorConverter.ConvertFromString(look[1]));
            var column=new StackPanel { Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(look[0])),Width=300 };
            column.Children.Add(WaitBadge(() => "Převádí se na účet jana@example.com",DateTime.UtcNow.AddSeconds(-12),ink,false));
            column.Children.Add(WaitBadge(() => "Otevírá se nová session – trvá to déle než obvykle",DateTime.UtcNow.AddSeconds(-63),ink,false));
            column.Children.Add(WaitBadge(() => "Nová session se neozvala.",DateTime.UtcNow,ink,true));
            all.Children.Add(column);
        }
        var win=new Window { Content=all,Left=-3000,Top=0,SizeToContent=SizeToContent.WidthAndHeight,WindowStyle=WindowStyle.None,ShowInTaskbar=false,ShowActivated=false };
        win.Show();
        int w=(int)all.ActualWidth,h=(int)all.ActualHeight;
        var strip=new DrawingVisual();
        using(var draw=strip.RenderOpen()) for(int i=0;i<4;i++) {
            var until=DateTime.UtcNow.AddSeconds(i==0?.3:.72);
            while(DateTime.UtcNow<until) {
                var frame=new DispatcherFrame();var tick=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(20) };
                tick.Tick+=delegate { tick.Stop();frame.Continue=false; };tick.Start();Dispatcher.PushFrame(frame);
            }
            var shot=new RenderTargetBitmap(w*2,h*2,192,192,PixelFormats.Pbgra32);shot.Render(all);
            draw.DrawImage(shot,new Rect(0,i*(h+6),w,h));
        }
        win.Close();
        var whole=new RenderTargetBitmap(w*2,(h+6)*8,192,192,PixelFormats.Pbgra32);whole.Render(strip);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(whole));
        using(var file=File.Create(path)) png.Save(file);
        return 0;
    }
}
static class TransitCheckEntry { [STAThread] static int Main(string[] args) { return args.Length>0?Abyssa.TransitPreview(args[0]):Abyssa.TransitCheck(); } }
