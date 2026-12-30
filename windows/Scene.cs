using System;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

partial class Abyssa {
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr handle, out Bounds bounds);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr handle);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    const double Width = 184, Height = Width * 1330 / 1182;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly DispatcherTimer frames = new DispatcherTimer();
    readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
    readonly Window witch, shadow;
    readonly Image upper, tip;
    readonly ScaleTransform recoil = new ScaleTransform();
    readonly SkewTransform mantleBend = new SkewTransform(0,0,0,Height*.70);
    readonly TranslateTransform tipJoint = new TranslateTransform();
    readonly SkewTransform curl = new SkewTransform(0, 0, 0, Height * .88);
    readonly ToolTip bubble = new ToolTip { IsHitTestVisible=false };
    readonly string memory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gothelper", "shadow-seen");
    IntPtr host, menuReturn, lastShownHost;
    bool right, caught, remembered;
    int tentacleTouches;
    double jump=-20, pulse=-20, bubbleUntil;
    double Now { get { return clock.Elapsed.TotalSeconds; } }

    readonly Image[] restPoses=new Image[3];
    int activePose=-1, nextPose;
    double restUntil, poseStart;
    double wake, wakeTick;
    // Trim export padding before WPF fits each pose into the same character slot.
    static BitmapSource TrimPose(BitmapSource src) {
        if(IsFramed(src)) return src; // póza skinu už má rám Abyssy (Skins.cs), oříznutím by se roztáhla
        var pixels=new FormatConvertedBitmap(src,PixelFormats.Bgra32,null,0);
        int w=pixels.PixelWidth,h=pixels.PixelHeight;
        byte[] data=new byte[w*h*4]; pixels.CopyPixels(data,w*4,0);
        int l=w,t=h,r=-1,b=-1;
        for(int y=0;y<h;y++) for(int x=0;x<w;x++) {
            if(data[4*(y*w+x)+3]<18) continue;
            l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);
        }
        if(r<l) return src;
        var crop=new CroppedBitmap(src,new Int32Rect(l,t,r-l+1,b-t+1));crop.Freeze(); return crop;
    }
    void EndPose() {
        wake=wakeTick=0;
        if(activePose<0) return;
        restPoses[activePose].Visibility=Visibility.Collapsed;
        upper.Opacity=tip.Opacity=1;
        activePose=-1;
        restUntil=Now+16;
    }
    bool RestingPose(bool close) {
        if(activePose==0 && !pressed && !dragging && Now-jump>=2.5) {
            double dt=wakeTick==0?0:Math.Min(.1,Now-wakeTick); wakeTick=Now;
            wake=Math.Max(0,Math.Min(1,wake+(close?dt:-2*dt)));
            if(wake>0) poseStart+=dt;
            if(wake>=1) { EndPose(); activePose=1; poseStart=Now; }
        }
        if((close && activePose<0) || pressed || dragging || Now-jump<2.5) { EndPose(); restUntil=Now+16; return false; }
        if(activePose<0) {
            if(restUntil==0) restUntil=Now+22;
            bool puffDue=fogEnabled && vapeEnabled && !double.IsNaN(puffAt) && Now>=puffAt-1 && Now<puffAt+19;
            var input=new InputTime { size=8 };
            if(Now<restUntil || puffDue || !GetLastInputInfo(ref input) || unchecked((uint)Environment.TickCount-input.time)<10000) return false;
            activePose=nextPose; nextPose=(nextPose+1)%3; poseStart=Now;
        }
        double age=Now-poseStart;
        double duration=activePose==0?120:activePose==1?13:24;
        if(age>=duration) { EndPose(); return false; }
        double mix=Math.Max(0,Math.Min(1,Math.Min(age/.85,(duration-age)/.9)));
        mix=mix*mix*(3-2*mix);
        if(activePose==0) mix*=1-.8*wake;
        var pose=restPoses[activePose];
        pose.Visibility=Visibility.Visible; pose.Opacity=mix;
        upper.Opacity=tip.Opacity=1-mix;
        if(activePose==1 && !CalmMotion) recoil.ScaleY+=.04*Math.Sin(age/duration*Math.PI);
        return true;
    }
    readonly WatchingEye eye=new WatchingEye { IsHitTestVisible=false };
    sealed class WatchingEye : FrameworkElement {
        double opening,lookX,lookY,stamp;
        bool near;
        internal Brush Iris=Brushes.DarkSeaGreen;
        // Coordinates measured on the 427 x 480 resting sprite, along the closed lash.
        const double EyeX=187.2, EyeY=100;
        public void Rest() {
            if(opening>0) { opening=0; InvalidateVisual(); }
            near=false; lookX=lookY=stamp=0;
        }
        public void Follow(Point cursor,double now) {
            double dx=cursor.X-ActualWidth*EyeX/427, dy=cursor.Y-ActualHeight*EyeY/480;
            double distance=Math.Sqrt(dx*dx+dy*dy);
            near=distance<(near?142:115);
            double dt=stamp==0?.025:Math.Min(.1,now-stamp); stamp=now;
            double next=Math.Max(0,Math.Min(1,opening+(near?2.3:-1.45)*dt));
            if(next==0 && opening==0) return;
            opening=next;
            double gain=1-Math.Exp(-dt*12),norm=Math.Max(18,distance);
            lookX+=(dx/norm-lookX)*gain; lookY+=(dy/norm-lookY)*gain;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc) {
            if(opening<=0) return;
            double amount=opening*opening*(3-2*opening);
            dc.PushTransform(new ScaleTransform(ActualWidth/427,ActualHeight/480));
            var lid=new StreamGeometry();
            using(var g=lid.Open()) {
                g.BeginFigure(new Point(179,100.3),true,true);
                g.QuadraticBezierTo(new Point(187,103.3-15*amount),new Point(195,95.7),true,false);
                g.QuadraticBezierTo(new Point(188.4,103.8),new Point(179,100.3),true,false);
            }
            lid.Freeze(); dc.PushOpacity(amount); dc.PushClip(lid);
            dc.DrawGeometry(Brushes.Gainsboro,null,lid);
            var center=new Point(EyeX+3.1*lookX,EyeY-2+1.5*lookY);
            dc.DrawEllipse(Iris,null,center,3.8,4.2);
            dc.DrawEllipse(Brushes.Black,null,center,1.8,2.9);
            dc.DrawEllipse(Brushes.WhiteSmoke,null,new Point(center.X-1,center.Y-1.6),.75,.75);
            dc.Pop(); dc.Pop(); dc.Pop();
        }
    }
    static Window Layer(UIElement art) {
        var layer=new Window { Width=Width, Height=Height, WindowStyle=WindowStyle.None,
            ResizeMode=ResizeMode.NoResize, AllowsTransparency=true, Background=null,
            ShowInTaskbar=false, ShowActivated=false, Focusable=false, Topmost=true, Content=art };
        layer.SourceInitialized+=delegate {
            var h=new WindowInteropHelper(layer).Handle;
            WriteStyle(h,-20,ReadStyle(h,-20)|0x08000000);
        };
        return layer;
    }
    Abyssa(string path) {
        // Postava v klidu: abyssa.png, nebo obrázek vybraného skinu vložený do stejného rámu (Skins.cs).
        var bitmap=SkinIdle(path);
        var body=new Grid { Cursor=Cursors.Hand, RenderTransform=recoil, RenderTransformOrigin=new Point(.25,.65) };
        // The dangling tip is the only artwork below this row. Bend it around the seam.
        double seam=Height*.88;
        upper=new Image { Source=bitmap, Clip=new RectangleGeometry(new Rect(0,0,Width,Height*.70)) };
        tip=new Image { Source=bitmap, Clip=new RectangleGeometry(new Rect(0,seam,Width,Height-seam)), RenderTransform=curl };
        RenderOptions.SetBitmapScalingMode(body,BitmapScalingMode.NearestNeighbor);
        body.Children.Add(upper);
        var mantle=new Image { Clip=new RectangleGeometry(new Rect(0,Height*.70,Width,seam-Height*.70)), RenderTransform=mantleBend };
        foreach(string name in new string[]{"Source","Opacity","Visibility"})
            mantle.SetBinding(name=="Source"?Image.SourceProperty:name=="Opacity"?UIElement.OpacityProperty:UIElement.VisibilityProperty,
                new System.Windows.Data.Binding(name) { Source=upper });
        body.Children.Add(mantle);
        var tipMotion=new TransformGroup(); tipMotion.Children.Add(curl); tipMotion.Children.Add(tipJoint);
        tip.RenderTransform=tipMotion;
        body.Children.Add(tip);
        // Skin bez vlastního listu klidových póz (idle-poses.png, 3 vedle sebe) opakuje postavu v klidu.
        string posesFile=SkinActive?SkinFileNamed("idle-poses.png"):Path.Combine(Path.GetDirectoryName(path),"idle-poses.png");
        BitmapSource poses=posesFile!=null?LoadArt(posesFile):null;
        int cell=poses!=null?poses.PixelWidth/3:0;
        // Rest poses stay hit-testable so she can be dragged or right-clicked in any pose (the figure fades out meanwhile).
        for(int i=0;i<restPoses.Length;i++) {
            restPoses[i]=new Image { Source=TrimPose(poses!=null?(BitmapSource)new CroppedBitmap(poses,new Int32Rect(i*cell,0,cell,poses.PixelHeight)):bitmap),Visibility=Visibility.Collapsed };
            body.Children.Add(restPoses[i]);
        }
        LoadLaptop(body,Path.GetDirectoryName(path));LoadMoods(body,Path.GetDirectoryName(path));LoadLantern(body,Path.GetDirectoryName(path));LoadPeekHat(Path.GetDirectoryName(path));LoadDance(body,Path.GetDirectoryName(path));body.Children.Add(eye);
        LoadPoses(body,bitmap,Path.GetDirectoryName(path));
        witch=Layer(body);
        var mask=new ImageBrush(bitmap);
        var smoke=new Grid { Cursor=Cursors.Hand };
        smoke.Children.Add(new Border { Background=Brushes.DarkSlateGray,Opacity=.37,OpacityMask=mask,
            Effect=new System.Windows.Media.Effects.BlurEffect { Radius=4 } });
        smoke.Children.Add(new Border { Background=Brushes.LightSlateGray,Opacity=.22,OpacityMask=mask,
            RenderTransform=smokeDrift,Effect=new System.Windows.Media.Effects.BlurEffect { Radius=10 } });
        shadow=Layer(smoke);
        remembered=File.Exists(memory);
        BindGrip(body,Path.GetDirectoryName(path));
        shadow.MouseLeftButtonDown+=delegate {
            if(Now-jump>ShadowDelay+ShadowHop || caught) return;
            caught=remembered=true; Say("Tys ho taky viděl?");
            try { Directory.CreateDirectory(Path.GetDirectoryName(memory)); File.WriteAllText(memory,"1"); }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
        };
        var menu=new MainMenu();mainMenu=menu;
        FirstDefaults();   // nový člověk: velín a schovaná Abyssa (Velin.cs)
        LoadTuck();UpdateHatTip();
        var tuck=new Forms.ToolStripMenuItem("Schovat "+Jmeno(4)+" do rohu") { Checked=tuckMode,CheckOnClick=true,ToolTipText="Zůstane jen klobouk se svitky; klik na klobouk = zavolat" };
        tuck.CheckedChanged+=delegate { SetTuck(tuck.Checked); };menu.Items.Add(tuck);
        menu.Opening+=delegate { tuck.Checked=tuckMode; };
        menu.Items.Add("Vzhled · barva, krytí mlhy a zjevení…",null,delegate { dashboard.WindowState=WindowState.Normal;dashboard.Show();dashboard.Activate(); });
        menu.Items.Add(SkinMenu(Path.GetDirectoryName(path)));
        menu.Items.Add(TintMenu());
        AddIntroMenu(menu,Path.GetDirectoryName(path));   // úvodní dotazník: jméno, postava, barva, nápověda (Dotaznik.cs)
        menu.Items.AddRange(WallpaperMenu());   // tapeta plochy a pozadí pultu podle postavy (Wallpaper.cs)
        StartWallpaper(Path.GetDirectoryName(path));
        menu.Items.Add("YouTube nad prací…",null,delegate { OpenMedia(); });
        menu.Items.Add("Vestavěný terminál (zkouška)…",null,delegate { OpenTrialTerminal(); });   // EmbeddedTerminal.cs, plán K1
        // Jen s vyplněným kanálem v youtube-kanal.txt (Channel.cs); bez nastavení položka v nabídce není.
        var channelVideo=menu.Items.Add("Náhodné video z kanálu",null,delegate { RandomChannelVideo(); });
        menu.Opening+=delegate { channelVideo.Visible=ChannelId()!=null; };
        menu.Items.Add("Připnout okna…",null,delegate { ChoosePin(); });
        menu.Items.Add(PinLookMenu());   // kouř / neon / nic + intenzita (PinGlow.cs)
        witch.PreviewMouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e) {
            e.Handled=true;
            if(pressed) return;
            menuReturn=GetForegroundWindow();menu.Show(Forms.Cursor.Position);
            // Abyssa's window never activates, so a menu opened from it would not close on a click elsewhere.
            // Making the menu foreground (allowed: our process just got the click) lets Windows close it as usual.
            SetForegroundWindow(menu.Handle);
        };
        menu.Closed+=delegate(object sender,Forms.ToolStripDropDownClosedEventArgs e) {
            // Escape hands the keyboard back to the window you were typing in (a click elsewhere activates that window itself).
            if(e.CloseReason==Forms.ToolStripDropDownCloseReason.Keyboard && menuReturn!=IntPtr.Zero) SetForegroundWindow(menuReturn);
        };
        var restore=new Forms.ToolStripMenuItem("Vrátit připnuté okno");
        menu.Items.Add(restore);menu.Opening+=delegate { FillPinsMenu(restore); };
        var captions=new Forms.ToolStripMenuItem("Titulky vedle "+Jmeno(2)+" · WebView2") { Checked=true,CheckOnClick=true };
        captions.CheckedChanged+=delegate { captionsEnabled=captions.Checked; };menu.Items.Add(captions);
        Application.Current.Exit+=delegate { UnpinAll(); };
        CreateReel(Path.GetDirectoryName(path));
        var scrolls=new Forms.ToolStripMenuItem("Svitky session v chapadlech (klik = přepnout na terminál)") { Checked=scrollsEnabled,CheckOnClick=true };
        scrolls.CheckedChanged+=delegate { SetScrolls(scrolls.Checked); };menu.Items.Add(scrolls);
        var newClaude=new Forms.ToolStripMenuItem("Nový Claude (nové okno terminálu)");
        newClaude.DropDownItems.Add("…");menu.Items.Add(newClaude);
        menu.Opening+=delegate { FillNewClaudeMenu(newClaude); };
        var frameToggle=new Forms.ToolStripMenuItem("Rámeček kolem terminálů Clauda") { Checked=framesEnabled,CheckOnClick=true };
        frameToggle.CheckedChanged+=delegate { SetFrames(frameToggle.Checked); };menu.Items.Add(frameToggle);
        var frameSizeMenu=new Forms.ToolStripMenuItem("Velikost rámečku terminálu");
        frameSizeMenu.DropDownItems.Add("…");menu.Items.Add(frameSizeMenu);
        menu.Opening+=delegate { FillFrameSizeMenu(frameSizeMenu); };
        var edgeMenu=new Forms.ToolStripMenuItem("Chapadla kolem monitoru (uhnou myši)");
        edgeMenu.DropDownItems.Add("…");menu.Items.Add(edgeMenu);
        menu.Opening+=delegate { FillEdgeMenu(edgeMenu); };
        CreateQuests(menu);
        CreateContinueMenu(menu);
        CreateToolboxMenu(menu);
        CreatePultMenu(menu);
        CreatePermissionsMenu(menu);
        CreateDayMenu(menu);
        CreateShotMenu(menu);
        CreateDesktopMenu(menu);
        CreateMessagesMenu(menu);
        CreateTidyMenu(menu);
        CreateLayoutMenu(menu);
        CreateTeamMenu(menu);
        Application.Current.Exit+=delegate { LeaveTeam(); };
        menu.Items.Add("Kabinet kuriozit (odměny za soustředění)",null,delegate { ShowCabinet(false); });
        var eggMenu=new System.Windows.Forms.ToolStripMenuItem("Easter eggy (pózy ze skins/)");
        eggMenu.DropDownItems.Add("…");menu.Items.Add(eggMenu);
        menu.Opening+=delegate { FillEggMenu(eggMenu); };
        menu.Items.Add("Pokyny pro Předat a navázat…",null,delegate { OpenHandoffTexts(); });
        menu.Items.Add("Pravidla pro Clauda…",null,delegate { OpenBridgeSetting("pravidla-claude.md"); });
        menu.Items.Add("Projekty na svitcích (názvy, barvy)…",null,delegate { ProjectsEdit(); });
        menu.Items.Add("Navazování Clauda (samo / návrh / vypnuto)…",null,delegate { OpenBridgeSetting("navazovani.txt"); });
        menu.Items.Add("Živé názvy sessions (samo / návrh / vypnuto)…",null,delegate { OpenBridgeSetting("nazvy.txt"); });
        menu.Items.Add("Cena dalšího kroku (zapnout, vlastní ceny)…",null,delegate { OpenBridgeSetting("ceny.txt"); });
        menu.Items.Add("Sessions napříč účty (kdo koho vidí, zprávy)…",null,delegate { OpenBridgeSetting("ucty-sessions.txt"); });
        AddCloseMenu(menu);
        AddWakeMenu(menu);
        AddRestoreMenu(menu);
        AddUpdateMenu(menu);
        menu.Items.Add("Složka na nové obrázky (stačí vložit PNG)…",null,delegate { OpenArtFolder(); });
        WatchArt();
        AddFocusMenu(menu);
        menu.Items.Add("Pracovní okna a nastavení…", null, delegate { Pick(); });
        menu.Items.Add("Přehrát zjevení "+Jmeno(2),null,delegate {
            if(faulted || editing || sessionLocked) return;
            previewStart=double.NegativeInfinity;
            StartVisit(witch.IsVisible && host!=IntPtr.Zero?host:new WindowInteropHelper(dashboard).Handle,false);
        });
        menu.Items.Add("Nastavení a nástroje…",null,delegate { OpenHub(); });
        menu.Items.Add("Nápověda…",null,delegate { OpenHelp(); });   // Help.cs
        AddStartPultMenu(menu);
        menu.Items.Add("Ukončit Gothelper", null, delegate { Application.Current.Shutdown(); });
        TechMenu(menu);
        AddProfileMenu(menu);
        AddLanguageMenu(menu);
        ArrangeMenu(menu);
        CreateDashboard(Path.GetDirectoryName(path));
        tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); tray.Text="Gothelper · Abyssa";
        tray.ContextMenuStrip=menu; tray.Visible=true;
        bubble.PlacementTarget=witch; bubble.Placement=PlacementMode.Bottom; bubble.StaysOpen=true;
        Microsoft.Win32.SystemEvents.SessionSwitch+=SessionChanged;
        Application.Current.Exit+=delegate { Microsoft.Win32.SystemEvents.SessionSwitch-=SessionChanged; frames.Stop(); tray.Dispose(); };
        // After a restart (new version, new picture) the work windows that still exist are taken over; the picker only opens
        // when there is nothing to take over (first start of the day).
        // Výběr se sám otevře jen v režimu soustředění (Focus.cs) – bez něj pracovní okna nic nehlídají.
        LoadFocus();
        OpenPultAtStart();
        if(LoadWork()==0 && focusMode) Pick();
        frames.Interval=TimeSpan.FromMilliseconds(33); frames.Tick+=delegate { Tick(); }; frames.Start();
    }
    static readonly string errorPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","last-error.txt");
    static void RecordError(string stage,Exception ex) {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(errorPath));
            File.WriteAllText(errorPath,DateTime.Now.ToString("s")+" / "+stage+Environment.NewLine+ex);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    bool faulted;
    string stage="sledování";
    readonly ToolTip captionBubble=new ToolTip { StaysOpen=true,IsHitTestVisible=false,Placement=PlacementMode.Right,
        Background=Brushes.Ivory,Foreground=Brushes.Black,BorderBrush=Brushes.Black,BorderThickness=new Thickness(2),Padding=new Thickness(10,6,10,6) };
    readonly TextBlock captionLine=new TextBlock { MaxWidth=255,TextWrapping=TextWrapping.Wrap,FontSize=15,FontWeight=FontWeights.SemiBold };
    void UpdateCaption() {
        bool show=captionsEnabled && music && Now-musicSample<1 && witch.IsVisible && !cursed && !pressed &&
            !bubble.IsOpen && !string.IsNullOrWhiteSpace(mediaCaption);
        if(show) {
            captionBubble.PlacementTarget=witch;
            captionLine.Text=mediaCaption;captionBubble.Content=captionLine;
        }
        if(captionBubble.IsOpen!=show) captionBubble.IsOpen=show;
    }
    // Jeden snímek hlídání (~30× za sekundu). Každý krok má vlastní pojistku (TickSteps.cs): chyba v ozdobě vypne jen
    // tu ozdobu, spojení s Claudem, svitky a questy se po chybě za 10 s zkusí znovu. Dřív jedna chyba zastavila všechno.
    TickSteps tickSteps;
    void Tick() {
        if(tickSteps==null) tickSteps=new TickSteps(delegate(string step,Exception ex) {
            // U postavy je přesnější vnitřní krok (vykouknutí, inkoust), který Frame() zapisuje do stage.
            RecordError(step=="sledování" && stage!="sledování"?step+" / "+stage:step,ex);
        });
        double now=Now;
        Measure(0);tickSteps.Run("spojení s Claudem",TickSteps.Kind.Essential,now,PollBridge,null);
        Measure(1);tickSteps.Run("kouř přehrávače",TickSteps.Kind.Optional,now,UpdateFrameMist,HideMists);
        Measure(2);
        if(!faulted) { stage="sledování";tickSteps.Run("sledování",TickSteps.Kind.Optional,now,Frame,FrameFailed); }
        Measure(3);
        tickSteps.Run("svitky session",TickSteps.Kind.Essential,now,UpdateReel,null);
        tickSteps.Run("questy",TickSteps.Kind.Essential,now,UpdateQuests,null);
        Measure(4);tickSteps.Run("rámečky terminálů",TickSteps.Kind.Optional,now,UpdateTerminalFrames,delegate {
            foreach(var frame in terminalFrames.Values) frame.Hide();
        });
        Measure(5);tickSteps.Run("chapadla kolem monitoru",TickSteps.Kind.Optional,now,UpdateEdgeTentacles,delegate {
            edgeMoving=false;foreach(var a in edgeArms) if(a.Win.IsVisible) a.Win.Hide();
        });
        Measure(6);
        tickSteps.Run("titulky",TickSteps.Kind.Optional,now,UpdateCaption,delegate { captionBubble.IsOpen=false; });
        tickSteps.Run("tempo",TickSteps.Kind.Essential,now,Pace,null);
        Measure(7);
    }
    // Postava nebo kletba spadla: schovat ji (jako dřív), ale časovač nechat běžet – otázky a výsledky chodí dál.
    // Tlačítko „Ukázat kletbu“ v přehledu ji zkusí vrátit (Status.cs).
    void FrameFailed() {
        captionBubble.IsOpen=false;
        if(visitWindow!=null) visitWindow.Hide();
        RestFog();
        faulted=true;
        previewStart=double.NegativeInfinity;
        foreach(var w in new Window[]{film,witch,shadow}) if(w!=null && w.IsVisible) w.Hide();
        statusText.Text=T("Postava pozastavena po chybě (krok ")+stage+"). Otázky, svitky a questy běží dál. Podrobnosti jsou v záznamu chyby.";
        dashboard.Title="Abyssa · Chyba postavy";
        dashboard.WindowState=WindowState.Normal;
    }
    // Calm moments (hidden, or sitting still at the laptop / asleep) need only 10 frames a second; anything that moves
    // (hop, drag, curse, visit, dance) gets the full 30. Mist around pinned windows paints itself 10 times a second (Media.cs). Mouse clicks do not wait for frames.
    void Pace() {
        bool moving=pressed || cursed || Now-jump<HopSeconds+ShadowDelay+ShadowHop || (visitWindow!=null && visitWindow.IsVisible) ||
            (film!=null && film.IsVisible) || edgeMoving || Now-previewStart<12;
        bool still=CalmMotion || !witch.IsVisible || workArt.Visibility==Visibility.Visible || sleepPose || moodShown.Length>0;
        var interval=TimeSpan.FromMilliseconds(!moving && still?100:33);
        if(frames.Interval!=interval) frames.Interval=interval;
    }
    // Opt-in timing (file %LOCALAPPDATA%\Gothelper\mereni-zapnout exists): milliseconds per frame for each step,
    // written every 10 s to mereni.txt. Used to find what costs CPU; does nothing otherwise.
    static readonly string[] MeasureSteps={"most","mlha","postava","svitky","rámečky","chapadla","zbytek"};
    readonly double[] measured=new double[7];
    readonly Stopwatch measureClock=new Stopwatch();
    bool measuring;int measuredFrames;double measureNext,measureCheck;
    void Measure(int step) {
        if(step==0) {
            if(Now>=measureCheck) { measureCheck=Now+5;measuring=File.Exists(Path.Combine(Path.GetDirectoryName(memory),"mereni-zapnout")); }
            if(measuring) measureClock.Restart();
            return;
        }
        if(!measuring) return;
        measured[step-1]+=measureClock.Elapsed.TotalMilliseconds;measureClock.Restart();
        if(step<7) return;
        measuredFrames++;
        if(Now<measureNext) return;
        measureNext=Now+10;
        var text=new System.Text.StringBuilder(DateTime.Now.ToString("HH:mm:ss")+" snímků "+measuredFrames+" (ms na snímek):");
        for(int i=0;i<7;i++) { text.Append(" "+MeasureSteps[i]+"="+(measured[i]/Math.Max(1,measuredFrames)).ToString("0.00"));measured[i]=0; }
        text.Append(" | přerovnání rámečků "+restacks+"× "+restackMs.ToString("0")+" ms");restacks=0;restackMs=0;
        measuredFrames=0;
        try { File.AppendAllText(Path.Combine(Path.GetDirectoryName(memory),"mereni.txt"),text+Environment.NewLine); } catch(IOException) {}
    }
    void Hide() { ClearCompanion();ClearDance();RememberPerch(); EndPose(); eye.Rest(); if(pressed) ReleaseGrip(); RestFog(); if(film!=null) film.Hide(); witch.Hide(); shadow.Hide(); bubble.IsOpen=false; }
    // Otevřený pult ukáže hlášku i u sebe (PultDeck.cs) – je v popředí, kdežto bublina/dok bývá za ním.
    void Say(string text) { text=T(text);PultFeed(text); if(TechSay(text)) return; bubble.Content=text; bubble.IsOpen=true; bubbleUntil=Now+2.6; }
    // Whole pixels only: breathing moves her by fractions of a pixel, and every move makes Windows recompose the window.
    static void Place(Window w,double x,double y) {
        x=Math.Round(x);y=Math.Round(y);
        if(w.Left!=x) w.Left=x;
        if(w.Top!=y) w.Top=y;
        if(!w.IsVisible) w.Show();
    }
    double previewStart=double.NegativeInfinity;
    
    double peekBottom=double.PositiveInfinity;
    static double Reveal(double t,double duration) {
        if(CalmMotion) return t<duration-.75?1:0;   // bez vysouvání: je tu, nebo není
        double v=Math.Max(0,Math.Min(1,Math.Min(t/1.8,(duration-.75-t)/1.8)));
        return v*v*(3-2*v);
    }
    // Rotate around the edge that hides the body. The hat leads when she emerges.
    static readonly Transform leftPeek=new MatrixTransform(0,1,-1,0,Width,0);
    static readonly Transform rightPeek=new MatrixTransform(0,-1,1,0,0,Width);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attribute,out Bounds bounds,int size);
    static bool VisibleFrame(IntPtr h,out Bounds rect) {
        return DwmGetWindowAttribute(h,9,out rect,Marshal.SizeOf(typeof(Bounds)))==0 || GetWindowRect(h,out rect);
    }
    void Peek(int anchor,double rise,double left,double top,double rightEdge,double bottom,double rim,double windowLeft,double windowRight) {
        double x,y;
        Rect visible;
        bool onlyTip=feeler.Visibility==Visibility.Visible;
        portrait.RenderTransform=anchor==1?leftPeek:anchor==2?rightPeek:Transform.Identity;
        // The root of the upturned tip, or the grip of the portrait, meets this edge.
        double height=onlyTip?42:70;
        double shown=height*rise;
        if(anchor==0) {
            double edge=rim-top>=height?rim:Math.Min(bottom,peekBottom);
            x=Math.Max(left,Math.Min(rightEdge-Width,windowLeft+(windowRight-windowLeft)*.58-Width/2));
            y=edge-shown;
            visible=new Rect(0,0,Width,shown);
        } else {
            double exposed=height*rise;
            y=Math.Max(top,Math.Min(bottom-Height,rim+(peekBottom-rim-Height)*(anchor==1?.32:.58)));
            x=anchor==1?windowLeft-Width+exposed:windowRight-exposed;
            visible=new Rect(anchor==1?Width-exposed:0,0,exposed,Height);
        }
        var art=(UIElement)witch.Content;
        var clip=art.Clip as RectangleGeometry;
        if(clip==null || clip.Rect!=visible) art.Clip=new RectangleGeometry(visible);
        Place(witch,x,y);
    }
    const double HopSeconds=1.15, ShadowDelay=1.8, ShadowHop=1.35;
    Point jumpOrigin, pressAt, gripOffset, pickedPoint, cursorLast, perchOffset;
    IntPtr perchHost;
    bool pressed, dragging;
    readonly RotateTransform sway=new RotateTransform();
    readonly TranslateTransform smokeDrift=new TranslateTransform();
    Image held;
    Border palm;
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
    double lean;
    Point Pointer() {
        var p=Forms.Cursor.Position;
        return PresentationSource.FromVisual(witch).CompositionTarget.TransformFromDevice.Transform(new Point(p.X,p.Y));
    }
    void ReleaseGrip() {
        pressed=dragging=false;
        if(witch.IsMouseCaptureWithin) Mouse.Capture(null);
        held.Visibility=Visibility.Collapsed;
        sway.Angle=0; lean=0;
    }
    void DragFrame() {
        EndPose(); eye.Rest();
        Point current=Pointer();
        double dx=current.X-cursorLast.X;
        TrackShake(dx);
        lean=CalmMotion?0:.68*lean+.32*Math.Max(-19,Math.Min(19,-dx*1.7));
        sway.Angle=lean+2*Math.Sin(6*MotionNow);
        cursorLast=current;
        Place(witch,current.X-gripOffset.X,current.Y-gripOffset.Y);
    }
    void BindGrip(Grid body,string folder) {
        var heldArt=TrimPose(LoadArt(ArtPath(folder,"held.png")));
        held=new Image { Source=heldArt,Visibility=Visibility.Collapsed };ArtScaling(held,heldArt);
        held.RenderTransform=sway;
        body.Children.Add(held);
        // A nearly transparent patch keeps gaps between fingers clickable in a layered HWND.
        palm=new Border { Width=Width*.25,Height=Height*.18,HorizontalAlignment=HorizontalAlignment.Left,
            VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(Width*.58,Height*.24,0,0),
            Background=new SolidColorBrush(Color.FromArgb(2,0,0,0)) };
        body.Children.Add(palm);
        body.PreviewMouseLeftButtonDown+=delegate(object sender, MouseButtonEventArgs e) {
            if(cursed || Now-previewStart<12 || pressed || Now-jump<HopSeconds) return;
            pressAt=cursorLast=Pointer(); pickedPoint=e.GetPosition(body);
            gripOffset=new Point(pressAt.X-witch.Left,pressAt.Y-witch.Top);
            pressed=body.CaptureMouse(); e.Handled=pressed;
        };
        body.PreviewMouseMove+=delegate {
            if(!pressed || dragging) return;
            Point p=Pointer();
            if(Math.Abs(p.X-pressAt.X)<SystemParameters.MinimumHorizontalDragDistance &&
               Math.Abs(p.Y-pressAt.Y)<SystemParameters.MinimumVerticalDragDistance) return;
            dragging=true; jump=-20; bubble.IsOpen=false; RestFog();
            // Swap to the held figure in the same instant (otherwise the laptop/dance pose stays one frame and she flickers).
            ClearCompanion();ClearDance();EndPose();
            shadow.Hide();
            upper.Visibility=tip.Visibility=leap.Visibility=Visibility.Collapsed;
            held.RenderTransformOrigin=new Point(Math.Max(0,Math.Min(1,pickedPoint.X/Width)),Math.Max(0,Math.Min(1,pickedPoint.Y/Height)));
            held.Visibility=Visibility.Visible;
            DragFrame();
        };
        body.PreviewMouseLeftButtonUp+=delegate(object sender, MouseButtonEventArgs e) {
            if(!pressed) return;
            bool moved=dragging;
            if(moved) {
                DragFrame();
                Bounds r;
                if(VisibleFrame(lastShownHost,out r)) {
                    var scale=PresentationSource.FromVisual(witch).CompositionTarget.TransformFromDevice;
                    var area=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
                    double x=Math.Max(area.Left*scale.M11,Math.Min(area.Right*scale.M11-Width,witch.Left));
                    double y=Math.Max(area.Top*scale.M22,Math.Min(area.Bottom*scale.M22-Height,witch.Top));
                    perchOffset=new Point(x-r.Left*scale.M11,y-r.Top*scale.M22);
                    perchHost=lastShownHost;
                    MarkFavoritePerch(x,y);
                }
            }
            ReleaseGrip();
            if(moved) EndShake();
            if(!moved) Touch(pickedPoint.X/Width,pickedPoint.Y/Height);
            e.Handled=true;
        };
        body.LostMouseCapture+=delegate { if(pressed) ReleaseGrip(); };
    }
    void MarkFavoritePerch(double x,double y) {
        string path=Path.Combine(Path.GetDirectoryName(memory),"favorite-perch.txt");
        int px=(int)Math.Round(x),py=(int)Math.Round(y),count=1;
        string today=DateTime.Today.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        try {
            if(File.Exists(path)) {
                string[] state=File.ReadAllLines(path);
                int sx,sy,old;
                if(state.Length==4 && int.TryParse(state[0],out sx) && int.TryParse(state[1],out sy) &&
                    int.TryParse(state[2],out old) && Math.Abs((double)px-sx)<60 && Math.Abs((double)py-sy)<60) {
                    count=Math.Min(99,Math.Max(0,old)+1);
                    if(count==3) Say("Tak tady už asi bydlím.");
                    else if(count>3 && state[3]!=today) Say("Ještě je tu teplo.");
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+ownPid+".tmp";
            File.WriteAllLines(temp,new[]{px.ToString(),py.ToString(),count.ToString(),today});
            if(File.Exists(path)) File.Replace(temp,path,null);else File.Move(temp,path);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void Touch(double x,double y) {
            // The body zones below are measured on the standing figure; other poses get their own short answer.
            if(TouchLantern(x,y)) return;
            if(workArt.Visibility==Visibility.Visible) { pulse=Now;Say(agentCount>0?"Pracuju s Claudem – co dělá, je na svitcích vedle mě.":"Claude čeká na tebe.");return; }
            if(sleepPose) { pulse=Now;Say("Hm? Jsem vzhůru.");return; }
            if(TouchMood()) return;
            if(dancers[0].Visibility==Visibility.Visible || dancers[1].Visibility==Visibility.Visible) { pulse=Now;return; }
            if((x>.58 && x<.83 && y>.24 && y<.42) || (vape.IsVisible && x>.44 && x<.66 && y>.23 && y<.39)) {
                jumpOrigin=new Point(witch.Left,witch.Top); perchHost=IntPtr.Zero;
                jump=Now; right=!right; caught=false;
                if(remembered) Say("Tentokrát jdeš se mnou.");
            } else if(x>.43 && x<.525 && y>.125 && y<.205) {
                Say("Ještě ráno v ní bylo celé hejno.");
            } else if(y>.67 || (x>.75 && y>.35)) {
                pulse=Now; tentacleTouches++;
                string[] lines={"Ta přísavka drží rám.","Počkej. Teď se drží tebe.","Vrať mi prosím kurzor i s chapadlem."};
                Say(lines[(tentacleTouches-1)%lines.Length]);
            } else Say("Chceš přeskočit? Chyť mě za podanou ruku.");

    }
    void Frame() {
        TrackRhythm(IdleSeconds());
        if(VisitFrame()) return;
        double demoAge=Now-previewStart;
        bool demo=demoAge<12 && !sessionLocked && !editing && dashboard.IsActive;
        if(!demo && demoAge<12) previewStart=double.NegativeInfinity;
        bool visible;
        if(demo) { previous=Now; visible=true; } else visible=Track();
        if(!demo && TuckFrame()) { UpdateDashboard();return; }
        IntPtr displayHost=demo ? new WindowInteropHelper(dashboard).Handle : host;
        bool haunting=demo || cursed;
        double spread=demo ? demoAge*3.75 : Spread;
        UpdateDashboard();
        if(!demo && !visible && !Guarding && !editing && !sessionLocked) {
            if(media!=null && media.IsVisible) displayHost=new WindowInteropHelper(media).Handle;
            else if(systemDance && IsPin(braveDanceHost)) displayHost=braveDanceHost;
            else if(bridgeEnabled && (agentCount>0 || agentWaiting)) {
                displayHost=GetForegroundWindow();
                // Our own menu or card in front (right-click): stay on the window she was on instead of vanishing.
                if(displayHost!=IntPtr.Zero && Owner(displayHost)==ownPid) displayHost=lastShownHost;
                else if(!Eligible(displayHost)) displayHost=IntPtr.Zero;
            } else displayHost=IntPtr.Zero;
            // Zavolaná klikem na klobouk a žádné okno nemá: sedne si na pult, který se tím klikem otevřel (Tuck.cs).
            if(displayHost==IntPtr.Zero && summoned && PultOpen) displayHost=new WindowInteropHelper(pult).Handle;
            // Never vanish from under a held mouse; and with no work windows there is nothing to curse for.
            if(displayHost==IntPtr.Zero && pressed) displayHost=lastShownHost;
            visible=displayHost!=IntPtr.Zero; haunting=false; cursed=false;
        }
        PeekHatFrame(!visible && !Guarding && !editing && !sessionLocked && !demo);
        if(!visible) { Hide(); return; }
        lastShownHost=displayHost;
        if(pressed && haunting) ReleaseGrip();
        // The finger-gap patch only belongs to the standing figure; in other poses it would be an invisible clickable square.
        palm.Visibility=!haunting && upper.Visibility==Visibility.Visible && upper.Opacity>.5?Visibility.Visible:Visibility.Collapsed;
        if(dragging) { ClearCompanion();ClearDance();DragFrame(); return; }
        LanternFrame(!haunting);
        Bounds rect;
        if(IsIconic(displayHost) || !VisibleFrame(displayHost,out rect)) { Hide(); return; }
        var source=HwndSource.FromHwnd(new WindowInteropHelper(witch).EnsureHandle());
        var scale=source.CompositionTarget.TransformFromDevice;
        var area=Forms.Screen.FromHandle(displayHost).WorkingArea;
        double a=Math.Max(area.Left,rect.Left)*scale.M11;
        double b=Math.Max(a,Math.Min(area.Right,rect.Right)*scale.M11-Width);
        double screenTop=area.Top*scale.M22;
        double rim=Math.Max(screenTop,rect.Top*scale.M22);
        double y=Math.Max(screenTop, rim-.66*Height);
        double t=CalmMotion?1e6:Now-jump, p=Math.Min(1,t/HopSeconds), q=Math.Max(0,Math.Min(1,(t-ShadowDelay)/ShadowHop));
        p=p*p*(3-2*p); q=q*q*(3-2*q);
        double start=jumpOrigin.X, end=right?b:a;
        if(perchHost==displayHost) { end=rect.Left*scale.M11+perchOffset.X; y=rect.Top*scale.M22+perchOffset.Y; }
        bool jumping=!haunting && t<HopSeconds;
        ShowPart(upper,!jumping && !haunting); ShowPart(tip,!jumping && !haunting); ShowPart(leap,jumping);
        bool full=haunting && spread>=9;
        ShowPart(portrait,full); ShowPart(feeler,haunting && !full); ShowPart(drip,false);
        double stream=(Now%2.8)/2.8;
        drip.RenderTransform=new TranslateTransform(0,(full?100:31)+52*stream*stream);
        drip.Opacity=1-stream;
        double breath=Math.Sin(MotionNow*1.65);
        // Cizí postava (skin) nemá chapadla: spodek obrázku se neohýbá.
        curl.AngleX=SkinForeign?0:t>2.5?4*Math.Sin(MotionNow*1.4)+2*Math.Sin(MotionNow*.7):0;
        mantleBend.AngleX=!haunting && !jumping && !SkinForeign?3.5*Math.Sin(MotionNow*.91)+1.2*Math.Sin(MotionNow*1.52):0;
        tipJoint.X=Height*.18*Math.Tan(mantleBend.AngleX*Math.PI/180);
        double wiggle=CalmMotion?0:Math.Sin(Math.Min(1,(Now-pulse)/.42)*Math.PI);
        recoil.ScaleX=1+.07*wiggle; recoil.ScaleY=1-.06*wiggle+(haunting?0:.012*breath);
        if(!haunting && t>=HopSeconds && t<HopSeconds+.56) {
            double landing=(t-HopSeconds)/.56;
            double settle=Math.Sin(2*Math.PI*landing)*Math.Pow(1-landing,2);
            recoil.ScaleX+=.10*settle;
            recoil.ScaleY-=.13*settle;
        }
        if(haunting) {
            ClearCompanion();ClearDance();EndPose(); RestFog();
            shadow.Hide();
            double progress=Math.Min(1,Math.Max(0,spread/SpreadSeconds));
            double edge=Math.Min(area.Right,rect.Right)*scale.M11;

            portrait.Opacity=1;
            feeler.Opacity=1;
            recoil.ScaleX=recoil.ScaleY=1;
            int anchor=spread<21?0:spread<33?1:2;
            double beat=spread<9?spread:spread<21?spread-9:spread<33?spread-21:(spread-33)%12;
            double rise=Reveal(beat,spread<9?9:12);
            peekBottom=rect.Bottom*scale.M22;
            stage="vykouknutí";
            Peek(anchor,rise,area.Left*scale.M11,screenTop,area.Right*scale.M11,area.Bottom*scale.M22,rim,a,edge);
            stage="inkoust";
            DrawFilm(a,rim,edge-a,Math.Min(area.Bottom,rect.Bottom)*scale.M22-rim,progress);

        } else {
            if(film!=null) film.Hide();
            ((UIElement)witch.Content).Clip=null;
            smokeDrift.X=3*Math.Sin(2*MotionNow); smokeDrift.Y=-3+2*Math.Cos(2.5*MotionNow);
            bool restoreStack=!shadow.IsVisible && witch.IsVisible;
            Place(shadow,start+(end-start)*q+3,jumpOrigin.Y+(y-jumpOrigin.Y)*q+3-22*Math.Sin(q*Math.PI));
            // The shadow only takes clicks while it can be "caught" right after a hop; otherwise its blurred fringe lets clicks through.
            var shadowHandle=new WindowInteropHelper(shadow).Handle;int shadowStyle=ReadStyle(shadowHandle,-20);
            bool catchable=Now-jump<=ShadowDelay+ShadowHop && !caught;
            int wantStyle=catchable?shadowStyle&~0x20:shadowStyle|0x20;
            if(wantStyle!=shadowStyle) WriteStyle(shadowHandle,-20,wantStyle);
            Place(witch,start+(end-start)*p,jumpOrigin.Y+(y-jumpOrigin.Y)*p-32*Math.Sin(p*Math.PI)+breath*.7);
            if(restoreStack) SetWindowPos(new WindowInteropHelper(shadow).Handle,new WindowInteropHelper(witch).Handle,0,0,0,0,0x13);
        }
        if(!haunting && spontaneous && work.ContainsKey(displayHost) && Now>=nextVisit && !jumping && !pressed) { StartVisit(displayHost,true); return; }
        if(!haunting) {
            var mouse=Forms.Cursor.Position;
            var cursor=eye.PointFromScreen(new Point(mouse.X,mouse.Y));
            bool close=(cursor-new Point(Width*.44,Height*.21)).Length<(activePose==0?45:100);
            // Pressing alone keeps the pose (only a real drag swaps in the held figure), so a click does not flicker.
            if(MoodPose(!jumping && IdleSeconds()<180,true)) { if(Now>bubbleUntil) bubble.IsOpen=false;return; }
            if(CompanionPose(!jumping,IdleSeconds())) { if(Now>bubbleUntil) bubble.IsOpen=false;return; }
            if(MoodPose(!jumping,false)) { if(Now>bubbleUntil) bubble.IsOpen=false;return; }
            double level=0;
            bool dancing=!CalmMotion && !jumping && DanceLevel(out level);
            if(!dancing) ClearDance();
            if(dancing) EndPose();
            bool posing=!dancing && !jumping && RestingPose(close);
            if(jumping) EndPose();
            if(!posing && !dancing) Chill(area.Left*scale.M11,screenTop,area.Right*scale.M11,area.Bottom*scale.M22,jumping);

            if(dancing) {
                RestFog();Dance(level);
            }
            eye.Opacity=posing?upper.Opacity:1;
            if(dancing || (posing && wake<=0) || jumping || vape.IsVisible || pressed || SkinForeign) eye.Rest();
            else eye.Follow(cursor,Now);
        } else eye.Rest();
        if(Now>bubbleUntil) bubble.IsOpen=false;
    }
    [STAThread] static int Main(string[] args) {
        // Kopie programu puštěná jako Vymena.exe: jen vymění soubory za novou verzi a skončí (Vymena.cs).
        if(args.Length==2 && args[0]=="--vymenit") return Vymena.Spust(args[1]);
        // Kopie programu puštěná jako AbyssaHlas.exe: jen převádí text na zvuk (HlasMluvci.cs).
        if(args.Length==1 && args[0]=="--hlas") return Mluvci.Spust();
        SetProcessDPIAware();
        ChooseFirstLanguage();
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"abyssa.png");
        // Bez abyssa.png (veřejné sestavení, Abyssa je jen v oficiálním) vybere LoadSkin první dodaný skin.
        LoadSkin(AppDomain.CurrentDomain.BaseDirectory);
        if(!File.Exists(path) && !SkinActive) { MessageBox.Show(T("Chybí grafika postavy: vedle programu není abyssa.png ani složka skins s žádným skinem.")); return 1; }
        AppDomain.CurrentDomain.UnhandledException+=delegate(object sender,UnhandledExceptionEventArgs e) {
            RecordError("unhandled",e.ExceptionObject as Exception);
        };
        TakeOver(app);
        new Abyssa(path); return app.Run();
    }
    // Only one Abyssa at a time: a freshly started one (new version, restart for new pictures) asks the running one to quit,
    // so it puts pinned windows back as on a normal exit; one that does not quit within 6 s (older versions without the
    // signal) is ended. Then this one listens for the next newcomer.
    static void TakeOver(Application app) {
        var me=Process.GetCurrentProcess();
        var quit=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.ManualReset,"Gothelper.Abyssa.Quit");
        var others=Process.GetProcessesByName(me.ProcessName).Where(p => p.Id!=me.Id).ToList();
        if(others.Count>0) {
            quit.Set();
            foreach(var p in others)
                try { if(!p.WaitForExit(6000)) p.Kill(); } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
            quit.Reset();
        }
        new System.Threading.Thread(() => { quit.WaitOne();app.Dispatcher.BeginInvoke(new Action(() => app.Shutdown())); }) { IsBackground=true }.Start();
    }
}
