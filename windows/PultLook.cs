using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

// Pult jako hlavní panel (uživatel 7. 12. 2026: „pult by mohl mít minimalizovat a lepší grafické rozhraní, klidně širší,
// je to teď můj main panel … může být designované okultisticky à la v Abyssa stylu“).
//  • Vlastní rám místo šedé lišty Windows: tmavý „grimoár“ s fialovým/zeleným lemem, nadpis ☽ Abyssin pult ☾, tlačítka
//    Složit (—) a Schovat (✕). Barvy z Tones.cs, volitelná grafika pult-*.png.
//  • Šířka, výška a místo: tažením okraje; pult si je pamatuje (pult-misto.txt), výchozí je širší než dřív (620 px).
//  • Složit: Esc, tlačítko — nebo zkratka pultu (Win+Alt+P), když je pult vpředu. Pult se schová a v rohu zůstane malá
//    lištička „☾ pult · 2 čeká“ – klik nebo stejná zkratka ho vrátí, i s rozepsanými odpověďmi. Lištička jde odtáhnout.
partial class Abyssa {
    static readonly string pultPlacePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-misto.txt");
    Window pultMini;
    TextBlock pultMiniText;
    Border pultMiniFrame;
    TextBlock pultTitleCount;
    DispatcherTimer pultPlaceSave;

    // Ozdoba okna (pult, rámeček karty povolení): Abyssa svoji, skin jen vlastní (cizí postava ani technická verze nedostanou
    // Abyssina chapadla), u cizí postavy bez pult-mini.png její vykukující hlava.
    static ImageSource DecorArt(string name) {
        string path=SkinForeign || TechMode ? SkinFileNamed(name) : ArtPath(AppDomain.CurrentDomain.BaseDirectory,name);
        if(path==null && SkinForeign && !TechMode && name=="pult-mini.png") path=SkinFile("peek-hat.png");
        if(!File.Exists(path)) return null;
        try { return LoadArtRaw(path); }
        catch(IOException) { return null; }
        catch(UnauthorizedAccessException) { return null; }
        catch(FileFormatException) { return null; }
        catch(NotSupportedException) { return null; }
    }

    // Volá ShowPult jednou, hned po vytvoření okna (výchozí velikost a místo už jsou spočítané).
    void DressPult(DockPanel dock) {
        pult.WindowStyle=WindowStyle.None;
        pult.ResizeMode=ResizeMode.CanResize;
        pult.MinWidth=380;
        // WindowChrome: okno bez lišty Windows, ale s okraji na tažení (šířka i výška) a vlastní lištou na přesun.
        WindowChrome.SetWindowChrome(pult,new WindowChrome { CaptionHeight=34,ResizeBorderThickness=new Thickness(7),
            GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false });

        var title=new TextBlock { Text=T("☽  {0} pult  ☾",JmenoPrivl),FontFamily=new FontFamily("Palatino Linotype, Constantia, Georgia"),FontSize=15,
            Foreground=Tone("pult-titulek"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,8,0) };
        pultTitleCount=new TextBlock { Foreground=PultDim,FontSize=12,VerticalAlignment=VerticalAlignment.Center };
        Func<string,string,Action,Button> chromeButton=(text,tip,act) => {
            var b=new Button { Content=text,ToolTip=tip,Width=34,Height=28,Margin=new Thickness(2,0,0,0),Cursor=Cursors.Hand,
                Foreground=Tone("pult-titulek"),Background=Brushes.Transparent,BorderThickness=new Thickness(0),FontSize=13,Focusable=false };
            b.Click+=delegate { act(); };
            WindowChrome.SetIsHitTestVisibleInChrome(b,true);
            return b;
        };
        var buttons=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,0,6,0) };
        buttons.Children.Add(chromeButton("▣",T("Velín: pult přes celý hlavní monitor, terminály na druhém (znovu = vrátit)"),delegate { SetVelin(!VelinOn); }));
        buttons.Children.Add(chromeButton("—",T("Složit do lištičky (Esc nebo {0}); stejná zkratka pult vrátí",pultHotkey),MinimizePult));
        buttons.Children.Add(chromeButton("✕",T("Schovat pult (rozepsané odpovědi zůstanou; otevře ho {0} nebo nabídka {1})",pultHotkey,Jmeno(2)),delegate { pult.Hide(); }));
        buttons.Children.Insert(0,chromeButton("?",T("Nápověda: pult, svitky, štítky a jak se pracuje"),OpenHelp));
        PultCompactTop(dock,buttons);   // nápověda a přepínače pod ⚙ (PultCompact.cs)
        var bar=new DockPanel { Height=34,Background=Tone("pult-hlubina") };
        DockPanel.SetDock(buttons,Dock.Right);bar.Children.Add(buttons);
        var titles=new StackPanel { Orientation=Orientation.Horizontal };
        var seal=DecorArt("pult-pecet.png");
        if(seal!=null) {
            titles.Children.Add(new Image { Source=seal,Width=24,Height=24,Margin=new Thickness(12,0,0,0),IsHitTestVisible=false });
            title.Text=T("{0} pult  ☾",JmenoPrivl);
        }
        titles.Children.Add(title);titles.Children.Add(pultTitleCount);
        bar.Children.Add(titles);
        // Ozdobná linka pod lištou: lem palety, který se ke krajům ztrácí (jako okraj svitku).
        var rim=PultRim.Color;
        var line=new Border { Height=1,Background=new LinearGradientBrush(new GradientStopCollection {
            new GradientStop(Color.FromArgb(0,rim.R,rim.G,rim.B),0),new GradientStop(rim,.5),new GradientStop(Color.FromArgb(0,rim.R,rim.G,rim.B),1) },0) };

        // Nadpis „Kdo na tebe čeká“ stejným písmem jako lišta.
        foreach(var head in dock.Children.OfType<TextBlock>().Where(t => t.Text=="Kdo na tebe čeká" || t.Text==T("Kdo na tebe čeká"))) {
            head.Text=T("✦ Kdo na tebe čeká");head.FontFamily=title.FontFamily;head.FontWeight=FontWeights.Normal;head.Foreground=Tone("pult-titulek");
        }
        pult.Content=null;
        var whole=new DockPanel();
        var header=new Grid { Background=bar.Background };
        var strip=DecorArt("pult-prouzek.png");
        if(strip!=null) header.Children.Add(new Border { IsHitTestVisible=false,Opacity=.38,Background=new ImageBrush(strip) {
            TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,256,34),Stretch=Stretch.Fill } });
        bar.Background=Brushes.Transparent;
        header.Children.Add(bar);
        DockPanel.SetDock(header,Dock.Top);whole.Children.Add(header);
        DockPanel.SetDock(line,Dock.Top);whole.Children.Add(line);
        whole.Children.Add(dock);
        var frame=new Grid();
        frame.Children.Add(BuildPultBackdrop());   // obrázek postavy / oko, když nic nečeká (Wallpaper.cs)
        frame.Children.Add(whole);
        var corner=DecorArt("pult-roh.png");
        if(corner!=null) foreach(bool atLeft in new[]{true,false}) foreach(bool atTop in new[]{true,false}) {
            frame.Children.Add(new Image { Source=corner,Width=18,Height=18,Opacity=.65,IsHitTestVisible=false,
                HorizontalAlignment=atLeft?HorizontalAlignment.Left:HorizontalAlignment.Right,
                VerticalAlignment=atTop?VerticalAlignment.Top:VerticalAlignment.Bottom,
                RenderTransformOrigin=new Point(.5,.5),RenderTransform=new ScaleTransform(atLeft?1:-1,atTop?1:-1) });
        }
        pult.Content=new Border { Child=frame,BorderBrush=PultRim,BorderThickness=new Thickness(1),
            Background=new LinearGradientBrush(PultPaper.Color,Tone("pult-hlubina").Color,90) };

        // Širší než dřív; místo a velikost z minula, pokud je pořád na některé obrazovce.
        double right=pult.Left+pult.Width;
        pult.Width=620;pult.Left=right-pult.Width;
        RestorePultPlace();
        pultPlaceSave=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
        pultPlaceSave.Tick+=delegate { pultPlaceSave.Stop();SavePultPlace(); };
        EventHandler moved=delegate { if(pult.IsVisible) { pultPlaceSave.Stop();pultPlaceSave.Start(); } };
        pult.LocationChanged+=moved;
        pult.SizeChanged+=delegate { moved(null,null); };
        pult.IsVisibleChanged+=delegate { if(pult.IsVisible && pultMini!=null) pultMini.Hide(); };
    }

    void RestorePultPlace() {
        try {
            if(!File.Exists(pultPlacePath)) return;
            var v=File.ReadAllText(pultPlacePath).Split(' ').Select(x => double.Parse(x,CultureInfo.InvariantCulture)).ToArray();
            if(v.Length!=4 || v[2]<pult.MinWidth || v[3]<pult.MinHeight) return;
            // Aspoň kus lišty musí být na ploše (odpojený monitor by pult schoval mimo dohled).
            if(v[0]+80>SystemParameters.VirtualScreenLeft+SystemParameters.VirtualScreenWidth || v[0]+v[2]-80<SystemParameters.VirtualScreenLeft ||
               v[1]<SystemParameters.VirtualScreenTop-10 || v[1]+34>SystemParameters.VirtualScreenTop+SystemParameters.VirtualScreenHeight) return;
            pult.Left=v[0];pult.Top=v[1];pult.Width=v[2];pult.Height=v[3];
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(FormatException) {} catch(OverflowException) {}
    }
    void SavePultPlace() {
        if(pult==null || pult.WindowState!=WindowState.Normal || VelinOn) return;   // velín místo z minula nepřepisuje
        try { File.WriteAllText(pultPlacePath,string.Join(" ",new[] { pult.Left,pult.Top,pult.ActualWidth,pult.ActualHeight }
            .Select(d => Math.Round(d).ToString(CultureInfo.InvariantCulture)))); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    // Zkratka pultu: zavřený nebo složený → otevřít; otevřený, ale vzadu → dopředu; vpředu → složit.
    void PultHotkeyPressed() {
        if(!PultOpen) ShowPult();
        else if(!pult.IsActive) { pult.Activate();if(PultKeepsOnTop) SetWindowPos(new WindowInteropHelper(pult).Handle,new IntPtr(-1),0,0,0,0,0x13); }
        else MinimizePult();
    }

    void MinimizePult() {
        if(!PultOpen) return;
        SavePultPlace();
        if(pultMini==null) {
            pultMiniText=new TextBlock { FontFamily=new FontFamily("Palatino Linotype, Constantia, Georgia"),FontSize=13.5,Foreground=Tone("pult-titulek"),
                VerticalAlignment=VerticalAlignment.Center };
            var miniBody=new StackPanel { Orientation=Orientation.Horizontal };
            var portrait=DecorArt("pult-mini.png");
            if(portrait!=null) miniBody.Children.Add(new Image { Source=portrait,Width=32,Height=32,Margin=new Thickness(0,0,6,0),IsHitTestVisible=false });
            miniBody.Children.Add(pultMiniText);
            pultMiniFrame=new Border { Child=miniBody,CornerRadius=new CornerRadius(14),Padding=new Thickness(14,5,14,6),BorderThickness=new Thickness(1.5),
                BorderBrush=PultRim,Background=new LinearGradientBrush(PultPaper.Color,Tone("pult-hlubina").Color,90),Cursor=Cursors.Hand };
            pultMini=new Window { WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,Topmost=true,ShowInTaskbar=false,
                ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.WidthAndHeight,Content=pultMiniFrame,ShowActivated=false,
                ToolTip=T("Klik nebo {0} vrátí pult · táhni = přesunout",pultHotkey) };
            // Klik vrátí pult, tažení lištičku přesune (DragMove se vrátí až po puštění myši).
            pultMini.MouseLeftButtonDown+=delegate {
                double x=pultMini.Left,y=pultMini.Top;
                try { pultMini.DragMove(); } catch(InvalidOperationException) {}
                if(Math.Abs(pultMini.Left-x)<4 && Math.Abs(pultMini.Top-y)<4) ShowPult();
            };
            pultMini.SizeChanged+=delegate(object sender,SizeChangedEventArgs e) {
                // Lištička roste doleva: pravý okraj drží místo.
                if(e.PreviousSize.Width>0) pultMini.Left-=e.NewSize.Width-e.PreviousSize.Width;
            };
        }
        PultMiniFrame(true);
        pult.Hide();
        pultMini.Left=pult.Left+pult.ActualWidth-260;pultMini.Top=pult.Top+4;
        pultMini.Show();
        pultMini.Left=pult.Left+pult.ActualWidth-pultMini.ActualWidth-8;
        SetWindowPos(new WindowInteropHelper(pultMini).Handle,new IntPtr(-1),0,0,0,0,0x13);
    }

    // Každou sekundu (začátek PultFrame): počet čekajících na liště pultu i na složené lištičce.
    int pultMiniLast=-1;
    void PultMiniFrame(bool force=false) {
        bool mini=pultMini!=null && pultMini.IsVisible;
        if(!mini && !PultOpen && !force) return;
        var all=PultItems();
        var items=all.Where(i => !ItemDone(i)).ToList();
        int n=items.Count,done=all.Count-n;
        string finished=done>0?" · "+T("hotovo {0}",done):"";   // zvlášť, ať číslo čekajících neplaší (quest:335)
        // Za počtem v titulku pultu strážce tempa (U1, Lantern.cs ReadTempo): jen když tempo přešlo práh nebo šetří úsporný režim.
        ReadTempo();
        string tempo=tempoMode=="zapnuto"?" · "+T("úsporný režim"):tempoMode=="navrh"?" · "+T("tempo kreditů {0}",TempoText(tempoAll)):"";
        if(pultTitleCount!=null) pultTitleCount.Text=(n>0?(n==1?T("· {0} čeká",n):n<5?T("· {0} čekají",n):T("· {0} čeká",n)):T("· klid"))+finished+tempo;
        if(pultMiniText==null || (!mini && !force)) return;
        var first=items.FirstOrDefault();
        string name=first==null?"":first.Session!=null?PlainName(first.Session):T("otázka");
        if(name.Length>34) name=name.Substring(0,33)+"…";
        pultMiniText.Text=(n==0?T("☾ pult · klid"):n==1?T("☾ pult · {0} čeká · {1}",n,name):n<5?T("☾ pult · {0} čekají · {1}",n,name):T("☾ pult · {0} čeká · {1}",n,name))+finished;
        // Přibyl někdo, kdo čeká: lem zazáří barvou otázky, dokud pult neotevřeš.
        if(n>pultMiniLast && pultMiniLast>=0 && !force) pultMiniFrame.BorderBrush=Tone("stav-otazka");
        if(force || n==0) pultMiniFrame.BorderBrush=PultRim;
        pultMiniLast=n;
    }
}
