using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

partial class Abyssa {
    readonly string bridgeDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","bridge");
    Grid workArt;
    Image laptop;
    TextBlock agentNumber;
    readonly ScaleTransform badgeSteady=new ScaleTransform();
    Window finishCard;
    TextBlock finishText;
    Button finishSign;
    TranslateTransform finishRise;
    Image finishPortrait;
    BitmapSource finishGreen;
    DateTime lastDoneUtc;
    bool bridgeEnabled,agentWaiting,sleepPose;
    int agentCount,completedCount;
    double nextBridge,nextStatusWrite;
    string statusSummary="";
    DateTime bridgeStarted;
    static uint IdleSeconds() {
        var info=new InputTime { size=8 };
        return GetLastInputInfo(ref info)?unchecked((uint)Environment.TickCount-info.time)/1000:0;
    }
    void LoadLaptop(Grid body,string folder) {
        // Hit-testable so she can still be dragged while working: the figure is hidden then and only this art is under the cursor.
        // The grid has no background, so transparent pixels keep passing clicks through.
        workArt=new Grid { Visibility=Visibility.Collapsed };
        var laptopArt=TrimPose(LoadArt(ArtPath(folder,"working.png")));
        laptop=new Image { Source=laptopArt };ArtScaling(laptop,laptopArt);
        workArt.Children.Add(laptop);
        agentNumber=new TextBlock { Foreground=Brushes.Honeydew,FontSize=17,FontWeight=FontWeights.Bold,TextAlignment=TextAlignment.Center };
        var badge=new Border { Background=Brushes.DarkSlateGray,CornerRadius=new CornerRadius(8),Padding=new Thickness(6,1,6,1),
            HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,22,10,0),Child=agentNumber };
        // The figure "breathes" (scale animation on the whole body); the opposite scale keeps the number steady instead of pulsing.
        badge.RenderTransform=badgeSteady;badge.RenderTransformOrigin=new Point(.5,.5);
        TextOptions.SetTextFormattingMode(agentNumber,TextFormattingMode.Display);
        workArt.Children.Add(badge);LoadActivity(folder);body.Children.Add(workArt);
    }
    void EnableBridge(bool enable) {
        bridgeEnabled=enable;agentCount=completedCount=0;agentWaiting=false;nextBridge=0;
        bridgeStarted=DateTime.UtcNow;
        sessions.Clear();sessionHosts.Clear();sessionPromptSeen.Clear();hostsLoaded=false;statusSummary="";
        if(!enable && reel!=null) reel.Hide();
        if(!enable && finishCard!=null) finishCard.Hide();
        if(!enable && askCard!=null) { askCard.Hide();askShown=null; }
        try { if(!enable) File.Delete(Path.Combine(bridgeDir,"status.txt")); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    // Co se svitkem, do kterého dlouho nikdo nepsal (quest:244). Dřív se po 12 h smazal vždycky, takže session, která jen čekala na
    // odpověď, zmizela z pultu, i když Claude běžel (27. 12. 2026 jich bylo deset). Jestli Claude běží, ví jen konektor ve WSL:
    //  „ukazat“ – patří do pultu,  „sken“ – taky, ale zeptat se konektoru, jestli session žije (mrtvou smaže on),
    //  „obnova“ – starší než start Windows: session spadla s počítačem. Nemazat ani neukazovat, konektor ji zachytí pro kartu
    //             „Obnovit N session?“ a smaže sám (Restore.cs),
    //  „smazat“ – pomocník, který se 12 h neozval, a svitek bez id nebo distribuce, u kterého se není koho zeptat.
    internal static string ScrollFate(bool child,bool asleep,string[] lines,TimeSpan age,bool beforeBoot) {
        bool old=age>TimeSpan.FromHours(12);
        if(child) return old?"smazat":"ukazat";
        if(asleep) return "ukazat";   // zavřela ji Abyssa sama, otázka čeká v pultu (SessionClose.cs)
        if(beforeBoot) return "obnova";
        if(!old) return "ukazat";
        return lines.Length>7 && lines[6].Trim().Length>0 && SafeArg(lines[7].Trim(),"^[A-Za-z0-9._-]+$")?"sken":"smazat";
    }
    // Uspaná session: spi-<klíč>.txt vedle session-<klíč>.txt.
    static bool Asleep(string scroll) {
        string name=Path.GetFileName(scroll);
        return name.StartsWith("session-") && File.Exists(Path.Combine(Path.GetDirectoryName(scroll),"spi-"+name.Substring(8)));
    }
    // Zeptat se konektoru nejvýš jednou za půl hodiny na distribuci (spouští to python ve WSL). `obnova-sken` smaže svitky mrtvých session.
    readonly Dictionary<string,double> nextAliveScan=new Dictionary<string,double>();
    void AskIfAlive(string file,string distro) {
        double next;
        if(restoreScanRunning || Now<nextRestoreScan || (nextAliveScan.TryGetValue(distro,out next) && Now<next)) return;
        nextAliveScan[distro]=Now+1800;
        RestoreStale(file);
    }
    void PollBridge() {
        if(!bridgeEnabled || Now<nextBridge) return;
        nextBridge=Now+1;
        try {
            Directory.CreateDirectory(bridgeDir);
            int running=0;bool waiting=false;
            DateTime newestWork=DateTime.MinValue,newestWait=DateTime.MinValue;
            string doing="",where="",waitWhere="";
            var seen=new HashSet<string>();BeginSessions();
            foreach(string glob in new[]{"session-*.txt","child-*.txt"}) foreach(string file in Directory.GetFiles(bridgeDir,glob)) {
                try {
                    // connect.py writes: state (working / waiting / idle), activity, project folder, last prompt, its time.
                    string[] lines=File.ReadAllLines(file);
                    DateTime written=File.GetLastWriteTimeUtc(file);
                    string fate=ScrollFate(glob=="child-*.txt",Asleep(file),lines,DateTime.UtcNow-written,BeforeBoot(written));
                    if(fate=="smazat") { File.Delete(file);continue; }
                    if(fate=="obnova") { RestoreStale(file);continue; }
                    if(fate=="sken") AskIfAlive(file,lines[7].Trim());
                    if(glob=="session-*.txt") NoteSession(file,lines,File.GetLastWriteTimeUtc(file),seen);else NoteChild(file);
                    string state=lines.Length>0?lines[0].Trim():"";
                    DateTime stamp=File.GetLastWriteTimeUtc(file);
                    if(state=="working") {
                        running++;
                        if(stamp>=newestWork && lines.Length>1) { newestWork=stamp;doing=lines[1].Trim();where=lines.Length>2?lines[2].Trim():""; }
                    } else if(state=="waiting") {
                        waiting=true;
                        if(stamp>=newestWait) { newestWait=stamp;waitWhere=lines.Length>2?lines[2].Trim():""; }
                    }
                } catch(FileNotFoundException) {}
            }
            EndSessions(seen);FindHostsByTitle();EnsureTerminalWork();SaveWork();
            agentCount=running;agentWaiting=waiting;
            claudeActivity=running>0?doing:waiting?"waiting":"";
            claudeFolder=running>0?where:waitWhere;
            uint idle=IdleSeconds();
            string path=Path.Combine(bridgeDir,"status.txt"),temp=path+"."+ownPid+".tmp";
            string pose=idle>=180?"idle":running>0?"working":waiting?"waiting":"available";
            // Written on a change of pose/counts, otherwise every 5 s (connect.py counts Abyssa offline after 12 s of silence).
            // Writing every second cost ~20 ms each time (file replace + antivirus scan).
            string summary=work.Count+"|"+pins.Count+"|"+pose+"|"+running;
            if(summary!=statusSummary || Now>=nextStatusWrite) {
                statusSummary=summary;nextStatusWrite=Now+5;
                File.WriteAllLines(temp,new[]{work.Count.ToString(),pins.Count.ToString(),idle.ToString(),pose,running.ToString()});
                if(File.Exists(path)) File.Replace(temp,path,null);else File.Move(temp,path);
            }
            if(finishQuietUntil>0 && Now>finishQuietUntil) { finishQuietUntil=0;if(finishCard!=null && finishCard.IsVisible) { completedCount=0;finishCard.Hide(); } }
            foreach(string file in Directory.GetFiles(bridgeDir,"done-*.txt")) {
                DateTime stamp=File.GetLastWriteTimeUtc(file);
                bool fresh=stamp>=bridgeStarted;
                if(sessionLocked && fresh) continue;
                string[] doneLines=fresh && new FileInfo(file).Length<=256?File.ReadAllLines(file):new string[0];
                File.Delete(file);
                // You are typing in the very window that just finished: you see it yourself, the big card would only get in the way.
                // Elsewhere, or not touching the computer for a minute, the card is what tells you.
                IntPtr doneHost;
                // Then a small card in the corner that leaves by itself instead of the big one in the middle.
                bool quiet=fresh && doneLines.Length>1 && sessionHosts.TryGetValue(doneLines[1].Trim(),out doneHost) && doneHost==GetForegroundWindow() && !Idle();
                // Otevřený pult: o hotové odpovědi víš z něj (rozhodnutí 4. 12.), takže jen malá karta v rohu.
                if(fresh) { if(completedCount==0 || stamp>lastDoneUtc) lastDoneUtc=stamp;completedCount++;TeamDone();ShowFinished(quiet || PultOpen); }
            }
            foreach(string file in Directory.GetFiles(bridgeDir,"note-*.txt")) {
                string message=File.GetLastWriteTimeUtc(file)>=bridgeStarted && new FileInfo(file).Length<=1024 ? File.ReadAllText(file).Trim():"";
                if(sessionLocked && message.Length>0) continue;
                File.Delete(file);
                if(message.Length==0) continue;
                if(witch.IsVisible) Say(message);
                else tray.ShowBalloonTip(4500,Jmeno(1),message,Forms.ToolTipIcon.Info);
            }
            NoteDeliveries();PollDesktopBridge();MessagesFrame();
            NoteForeground();PollAsks();LimitTakeoverFrame();HealthFrame();ProdWatchFrame();PultFrame();WebPultFrame();RestoreFrame();ProposalsWaiting();TeamFrame();GuideFrame();
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    double finishQuietUntil; // >0: the small corner card is up and hides itself at this time
    void ShowFinished(bool quiet=false) {
        if(finishCard==null) {
            const double w=600,h=400;
            var stage=new Canvas { Width=w,Height=h,ClipToBounds=true };
            finishRise=new TranslateTransform();
            var figure=new Canvas { Width=w,Height=h,RenderTransform=finishRise };
            stage.Children.Add(figure);
            finishPortrait=new Image { Width=w,Height=h,IsHitTestVisible=false };
            figure.Children.Add(finishPortrait);
            var words=new StackPanel { HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center };
            words.Children.Add(new TextBlock { Text=T("Hotovo"),FontSize=48,FontWeight=FontWeights.Bold,Foreground=Brushes.Ivory,TextAlignment=TextAlignment.Center });
            finishText=new TextBlock { FontSize=24,Foreground=Brushes.Honeydew,TextAlignment=TextAlignment.Center };
            words.Children.Add(finishText);
            // Keep the illustrated frame visible in every button state.
            var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            var face=new FrameworkElementFactory(typeof(Border));face.SetValue(Border.BackgroundProperty,Brushes.Transparent);
            face.AppendChild(presenter);
            finishSign=new Button { Width=252,Height=118,Content=words,Cursor=System.Windows.Input.Cursors.Hand,
                ToolTip=T("Kliknutím na cedulku potvrdit"),Template=new ControlTemplate(typeof(Button)) { VisualTree=face } };
            Canvas.SetLeft(finishSign,318);Canvas.SetTop(finishSign,199);
            finishSign.Click+=delegate { completedCount=0;finishCard.Hide(); };
            figure.Children.Add(finishSign);
            TechCard(figure,finishPortrait);
            finishCard=Layer(new Viewbox { Child=stage,Stretch=Stretch.Uniform });
            // A click anywhere on the card acknowledges it (the picture itself used to swallow clicks).
            finishCard.MouseLeftButtonUp+=delegate { completedCount=0;finishCard.Hide(); };
            finishPortrait.IsHitTestVisible=true;
        }
        finishText.Text=lastDoneUtc.ToLocalTime().ToString("HH:mm")+(completedCount>1?"  ·  ×"+completedCount:"");
        if(!finishCard.IsVisible || finishGreen==null) {
            // A new picture each time the card comes up: finished.png and its variants (finished-2.png …, also from the art folder).
            var picked=RandomArt("finished","finished");
            if(picked!=null || finishGreen==null) { finishGreen=picked??ShippedArt(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"finished.png"),720,480); }
        }
        finishPortrait.Source=PaletteArt(finishGreen);
        // Already up: a big card stays big (and stays until clicked); a small one just waits a bit longer.
        if(finishCard.IsVisible) {
            if(finishQuietUntil>0) { if(quiet) finishQuietUntil=Now+8;else { finishQuietUntil=0;GrowFinished(); } }
            return;
        }
        finishQuietUntil=quiet?Now+8:0;
        var handle=new WindowInteropHelper(finishCard).EnsureHandle();
        var scale=HwndSource.FromHwnd(handle).CompositionTarget.TransformFromDevice;
        var area=Forms.Screen.FromHandle(witch.IsVisible?new WindowInteropHelper(witch).Handle:GetForegroundWindow()).WorkingArea;
        double width=quiet?240:Math.Min(640,Math.Min(area.Width*scale.M11*.85,area.Height*scale.M22*.68));
        finishCard.Width=width;finishCard.Height=width*2/3;
        if(quiet) Place(finishCard,area.Right*scale.M11-width-12,area.Bottom*scale.M22-finishCard.Height);
        else Place(finishCard,(area.Left+area.Width*.5)*scale.M11-width*.5,area.Bottom*scale.M22-finishCard.Height);
        // Animate inside the clipped window so she cannot slide onto a lower monitor.
        if(!CalmMotion) finishRise.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(400,0,TimeSpan.FromSeconds(1.15)) {
            EasingFunction=new CubicEase { EasingMode=EasingMode.EaseOut },FillBehavior=FillBehavior.Stop });
    }
    // A second session finished while the small card was up and you are elsewhere now: the usual big card.
    void GrowFinished() { finishCard.Hide();ShowFinished(false); }
    void ClearCompanion() {
        ShowPart(workArt,false);HideActivity();HideMood();
        if(sleepPose) { ShowPart(restPoses[0],false);sleepPose=false; }
    }
    bool CompanionPose(bool canPose,uint idleSeconds) {
        bool asleep=canPose && idleSeconds>=180;
        bool atWork=canPose && !asleep && bridgeEnabled && (agentCount>0 || agentWaiting);
        if(!asleep && !atWork) { ClearCompanion();return false; }
        EndPose();ClearDance();RestFog();eye.Rest();ShowPart(upper,false);ShowPart(tip,false);
        ShowPart(workArt,atWork);ShowPart(restPoses[0],asleep);sleepPose=asleep;HideMood();
        if(asleep) restPoses[0].Opacity=1;
        if(atWork) {
            agentNumber.Text=agentCount>0?agentCount.ToString():"?";
            badgeSteady.ScaleX=1/recoil.ScaleX;badgeSteady.ScaleY=1/recoil.ScaleY;
            ShowActivity();
        }
        return true;
    }
}