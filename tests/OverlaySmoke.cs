using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

// Built only by the Windows smoke test. Exercise real WPF windows and the dispatcher.
partial class Abyssa {
    static System.Collections.Generic.List<string> Texts(DependencyObject root) {
        var found=new System.Collections.Generic.List<string>();
        var text=root as System.Windows.Controls.TextBlock;
        if(text!=null) found.Add(text.Text);
        foreach(object child in LogicalTreeHelper.GetChildren(root)) { var node=child as DependencyObject;if(node!=null) found.AddRange(Texts(node)); }
        return found;
    }
    [STAThread] public static int SmokeMain() {
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        app.Dispatcher.BeginInvoke(new Action(delegate {
            foreach(Window w in app.Windows) if(w.Title=="Abyssa · Pracovní okna") { w.Close(); break; }
        }));
        // Jako Main (Scene.cs): skin se načte před postavou. Bez abyssa.png (veřejné repo, prémiová grafika mimo) se tak
        // vezme první dodaný skin – dřív tu postava zůstala prázdná a test padal na „Resting sprite missing“ (quest:208).
        LoadSkin(AppDomain.CurrentDomain.BaseDirectory);
        calmForced=false;   // pohyb zkoušíme i na počítači s vypnutými animacemi
        var ghost=new Abyssa(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"abyssa.png"));
        ghost.frames.Stop();
        ghost.EnableBridge(true);Directory.CreateDirectory(ghost.bridgeDir);
        string parent=Path.Combine(ghost.bridgeDir,"session-fixture.txt"),childFile=Path.Combine(ghost.bridgeDir,"child-fixture-test.txt");
        File.WriteAllText(parent,"working");File.WriteAllText(childFile,"working");
        ghost.PollBridge();
        if(ghost.agentCount!=2 || !ghost.CompanionPose(true,2) || ghost.agentNumber.Text!="2" || ghost.workArt.Visibility!=Visibility.Visible)
            throw new Exception("Two active Claude agents should appear on the laptop");
        if(!ghost.workArt.IsHitTestVisible) throw new Exception("Working pose must stay draggable");
        File.WriteAllText(parent,"working\nread\nwt-hledani");ghost.nextBridge=0;ghost.PollBridge();ghost.CompanionPose(true,2);
        if(ghost.activityLine.Text!="čte · wt-hledani" || ghost.activityCaption.Visibility!=Visibility.Visible)
            throw new Exception("Caption should say what Claude does and where");
        File.Delete(childFile);File.WriteAllText(parent,"waiting\n\nwt-1321");ghost.nextBridge=0;ghost.PollBridge();
        if(!ghost.CompanionPose(true,2) || ghost.agentNumber.Text!="?" || ghost.activityLine.Text!="čeká na tebe · wt-1321")
            throw new Exception("Waiting session should ask for attention");
        File.WriteAllText(childFile,"working");
        if(!ghost.CompanionPose(true,181) || !ghost.sleepPose || ghost.workArt.Visibility==Visibility.Visible) throw new Exception("Idle sleep priority");
        File.WriteAllText(parent,"idle\n\nwt-1321\nPokračuj chapadly\n1");ghost.nextBridge=0;ghost.PollBridge();
        if(ghost.agentCount!=1 || ghost.agentWaiting || ghost.sessions.Count!=1 || ghost.sessions["fixture"].Prompt!="Pokračuj chapadly" || ghost.sessions["fixture"].Children!=1)
            throw new Exception("Finished session should keep its scroll (with its helper) without the waiting pose");
        var scroll=(System.Windows.Controls.Border)ghost.Scroll(ghost.sessions["fixture"]);
        if(!Texts(scroll).Contains("wt-1321")) throw new Exception("Scroll should be labelled by its folder");
        if(ghost.scrollBitmap!=null && (scroll.BorderThickness.Left!=0 || !(scroll.Child is System.Windows.Controls.Grid)))
            throw new Exception("Drawn scroll should be a nine-piece picture without a code-drawn border");
        File.Delete(parent);File.Delete(childFile);
        File.WriteAllText(Path.Combine(ghost.bridgeDir,"done-fixture.txt"),"done");
        DateTime ended=DateTime.UtcNow;
        File.SetLastWriteTimeUtc(Path.Combine(ghost.bridgeDir,"done-fixture.txt"),ended);
        ghost.nextBridge=0;ghost.PollBridge();
        if(ghost.agentCount!=0 || ghost.sessions.Count!=0 || ghost.finishCard==null || !ghost.finishCard.IsVisible) throw new Exception("Completion card missing");
        if(ghost.finishText.Text!=ended.ToLocalTime().ToString("HH:mm") || ghost.finishPortrait.Source==null)
            throw new Exception("Sign missing event time or sprite");
        ghost.finishSign.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if(ghost.finishCard.IsVisible || ghost.completedCount!=0) throw new Exception("Sign click did not acknowledge completion");
        // Barvy karty z Tones.cs: obrázek i okraj podle palety, karta povolení s „⚠“ podle rizika (rozhodnutí 4. 12. 2026).
        var calm=new AskInfo { Key="smoke-calm",Folder="src",Options=new[] { "Ano","Ne" },Question="Pokračovat?",Created=DateTime.UtcNow };
        var risky=new AskInfo { Key="permsmoke",Folder="povolení · a",Options=new[] { "Povolit","Zamítnout" },
            Question="Smazat složku\n⚠ maže soubory nebo složky\nPříkaz: rm -rf x",Created=DateTime.UtcNow };
        bool wasViolet=ghost.violetVisit;
        ghost.violetVisit=false;ghost.ShowAsk(calm,0);
        var greenArt=ghost.askPortrait.Source;var greenRim=ghost.askBubble.BorderBrush;
        if(greenRim!=ghost.Tone("karta-okraj")) throw new Exception("Calm question should use the palette rim");
        ghost.violetVisit=true;ghost.ShowAsk(calm,0);
        // Skin s „prebarvovat = ne“ (kostlivec ve veřejném repu) se fialovou paletou záměrně nepřebarvuje.
        if(!SkinForeign && greenArt!=null && ghost.askPortrait.Source==greenArt) throw new Exception("Violet palette must recolour the card picture");
        // Skin s vlastní barvou okraje (barva.karta-okraj ve skin.txt) ji drží i ve fialové paletě.
        bool ownRim=SkinValue("barva.karta-okraj","").Length>0;
        if((!ownRim && ghost.askBubble.BorderBrush==greenRim) || ghost.askBubble.BorderBrush!=ghost.Tone("karta-okraj")) throw new Exception("Violet palette must change the card rim");
        ghost.ShowAsk(risky,0);
        if(ghost.askBubble.BorderBrush!=ghost.Tone("riziko-nebezpeci")) throw new Exception("Dangerous permission should have the risk rim");
        ghost.askCard.Hide();ghost.violetVisit=wasViolet;
        // ChatGPT-style picture: white background around a dark-outlined figure with a pale inside.
        var chatImage=new byte[40*40*4];
        for(int i=0;i<40*40;i++) {
            int x=i%40,y=i/40;bool outline=x>=10 && x<30 && y>=10 && y<30;bool inside=x>=12 && x<28 && y>=12 && y<28;
            byte v=(byte)(inside?235:outline?20:255);chatImage[i*4]=chatImage[i*4+1]=chatImage[i*4+2]=v;chatImage[i*4+3]=255;
        }
        var clean=Abyssa.CleanArt(System.Windows.Media.Imaging.BitmapSource.Create(40,40,96,96,System.Windows.Media.PixelFormats.Bgra32,null,chatImage,160));
        var after=new byte[40*40*4];new System.Windows.Media.Imaging.FormatConvertedBitmap(clean,System.Windows.Media.PixelFormats.Bgra32,null,0).CopyPixels(after,160,0);
        if(after[3]!=0 || after[(20*40+20)*4+3]!=255 || after[(10*40+10)*4+3]!=255) throw new Exception("Background removal must clear the border and keep the outlined figure");
        // Questy: write one, its reminder comes once, ticking it switches the reminder off. The real files are put back afterwards.
        string questBackup=File.Exists(questPath)?File.ReadAllText(questPath):null,firedBackup=File.Exists(questFiredPath)?File.ReadAllText(questFiredPath):null;
        try {
            if(File.Exists(questPath)) File.Delete(questPath);
            ghost.questFired.Clear();
            var minuteAgo=DateTime.Now.AddMinutes(-1);
            ghost.AddQuest("zkontrolovat  kolegy @"+minuteAgo.ToString("H:mm",System.Globalization.CultureInfo.InvariantCulture)+" https://example.com/tym");
            var quest=ghost.quests.Single();
            if(quest.Done || quest.Shown!="zkontrolovat kolegy" || quest.Url!="https://example.com/tym" || quest.At.Count!=1)
                throw new Exception("Quest line not understood: "+quest.Raw);
            if(minuteAgo.Date==DateTime.Today) {
                ghost.CheckReminders();ghost.CheckReminders();
                if(ghost.questDue.Count!=1) throw new Exception("Reminder should come exactly once");
            }
            if(minuteAgo.Date==DateTime.Today && (ghost.questCard==null || !ghost.questCard.IsVisible || ghost.questCardText.Text!="zkontrolovat kolegy"))
                throw new Exception("Reminder should come as Abyssa with a sign");
            ghost.QuestScroll();
            ghost.ToggleQuest(quest);
            if(!ghost.quests.Single().Done || ghost.questDue.Count!=0 || !File.ReadAllLines(questPath).Last().StartsWith("- [x] "))
                throw new Exception("Ticked quest should stay in the file as done, without its reminder");
            if(ghost.questCard!=null && ghost.questCard.IsVisible) throw new Exception("Ticking the quest should take the card away");
            // Days and a warning before: "@st @12:00 @-15m", ranges, weekend; a warning 10 minutes before a time in 10 minutes.
            var soon=DateTime.Now.AddMinutes(10);
            ghost.AddQuest("porada @st @12:00 @-15m");ghost.AddQuest("týdenní @po-pá @9:30");ghost.AddQuest("odpočinek @víkend");
            ghost.AddQuest("hned @"+DayNames[(int)soon.DayOfWeek]+" @"+soon.ToString("H:mm",System.Globalization.CultureInfo.InvariantCulture)+" @-15m");
            var meeting=ghost.quests.First(q => q.Text.StartsWith("porada"));
            if(meeting.Shown!="porada" || meeting.Days.Single()!=DayOfWeek.Wednesday || meeting.Lead!=TimeSpan.FromMinutes(15) || meeting.Times.Single()!=new TimeSpan(12,0,0))
                throw new Exception("Day and warning not understood: "+meeting.Raw);
            if(ghost.quests.First(q => q.Text.StartsWith("týdenní")).Days.Count!=5 || ghost.quests.First(q => q.Text.StartsWith("odpočinek")).Days.Count!=2)
                throw new Exception("Day ranges not understood");
            if(soon.Date==DateTime.Today) {
                ghost.CheckReminders();
                var key=ghost.quests.First(q => q.Text.StartsWith("hned")).Key;
                if(!ghost.questDue.Contains(key) || !ghost.questDueTitle[key].StartsWith("Za ")) throw new Exception("Warning before the time missing");
                ghost.ConfirmQuest(key,false);ghost.CheckReminders();
                if(ghost.questDue.Contains(key)) throw new Exception("Warning should come only once");
            }
            if(ghost.questCard!=null) ghost.questCard.Hide();
        } finally {
            if(questBackup!=null) File.WriteAllText(questPath,questBackup);else File.Delete(questPath);
            if(firedBackup!=null) File.WriteAllText(questFiredPath,firedBackup);else File.Delete(questFiredPath);
        }
        ghost.ClearCompanion();ghost.EnableBridge(false);
        if(!ghost.dancers[0].IsHitTestVisible || !ghost.restPoses[1].IsHitTestVisible) throw new Exception("Dance and rest poses must stay draggable");
        ghost.Dance(.09);
        if(ghost.dancers[0].Visibility!=Visibility.Visible || ghost.dancers[1].Visibility==Visibility.Visible)
            throw new Exception("Gentle pose missing");
        ghost.lastBeat=ghost.Now-.4;ghost.Dance(.92);
        if(ghost.dancers[1].Visibility!=Visibility.Visible || ghost.dancers[0].Visibility==Visibility.Visible)
            throw new Exception("Headbang pose missing");
        ghost.ClearDance();
        ghost.dashboard.WindowState=WindowState.Normal;
        ghost.dashboard.Show();
        ghost.dashboard.Activate();
        int step=0, result=1;
        var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(150) };
        timer.Tick+=async delegate {
            try {
                if(step<3) {
                    ghost.Peek(step,1,0,0,900,650,100,50,750);
                    ghost.DrawFilm(50,100,700,450,(step+1)/3.0);
                } else if(step==3) {
                    if(ghost.filmFailed || ghost.faulted || !ghost.witch.IsVisible || !ghost.film.IsVisible)
                        throw new Exception("Curse overlay failed. "+(File.Exists(errorPath)?File.ReadAllText(errorPath):""));
                    // Exercise a desktop with its second monitor left of and above the primary.
                    ghost.vapeEnabled=false;
                    ghost.puffAt=ghost.Now-10;ghost.Chill(0,0,320,180,false);
                    if(!ghost.fogEnabled || ghost.fogLayer!=null) throw new Exception("Vape switch affected other smoke or let a puff through");
                    ghost.vapeEnabled=true;
                    ghost.puffAt=ghost.Now-10;
                    // Vypnuté animace ve Windows: kouř se nekreslí. Dál test běží se zapnutými, server GitHubu je má vypnuté.
                    double due=ghost.puffAt;calmForced=true;ghost.Chill(0,0,320,180,false);
                    if(ghost.fogLayer!=null) throw new Exception("Smoke ignored switched-off animations");
                    calmForced=false;ghost.puffAt=due;
                    ghost.Chill(0,0,320,180,false);
                    ghost.PlaceFog(new System.Drawing.Rectangle(-320,-30,640,210),System.Windows.Media.Matrix.Identity,160,50,8.5);
                    ghost.fogLayer.UpdateLayout();
                    if(ghost.fogLayer.Left!=-320 || ghost.fogLayer.Top!=-30 || ghost.cloud.MouthX!=480 || ghost.cloud.MouthY!=80)
                        throw new Exception("Virtual desktop offset lost");
                    var fog=new System.Windows.Media.Imaging.RenderTargetBitmap(640,210,96,96,System.Windows.Media.PixelFormats.Pbgra32);
                    fog.Render(ghost.cloud);
                    byte[] seam=new byte[4*4*80];fog.CopyPixels(new Int32Rect(318,55,4,80),seam,16,0);
                    for(int x=0;x<4;x++) {
                        int covered=0;
                        for(int y=0;y<80;y++) if(seam[16*y+4*x+3]>4) covered++;
                        if(covered<50) throw new Exception("Gap in fog across monitor seam");
                    }
                    ghost.RestFog();
                    ghost.DrawFilm(50,100,700,450,.08);
                    ghost.surface.UpdateLayout();
                    int width=(int)ghost.surface.ActualWidth,height=(int)ghost.surface.ActualHeight;
                    var ink=new System.Windows.Media.Imaging.RenderTargetBitmap(width,height,96,96,System.Windows.Media.PixelFormats.Pbgra32);
                    ink.Render(ghost.surface);
                    var sample=new byte[width*height*4]; ink.CopyPixels(sample,width*4,0);
                    int center=sample[4*((height/2)*width+width/2)+3];
                    for(int side=0;side<4;side++) {
                        int visible=0;
                        for(int j=10;j<90;j++) {
                            int x=side<2?width*j/100:side==2?2:width-3;
                            int y=side>=2?height*j/100:side==0?2:height-3;
                            if(sample[4*(y*width+x)+3]>center+2) visible++;
                        }
                        if(visible<32) throw new Exception("Early curse missing along edge "+side);
                    }
                    ghost.Hide();
                    ((UIElement)ghost.witch.Content).Clip=null;
                    Place(ghost.witch,80,80);
                    ghost.Hide(); // Opening the dashboard already hid the real sprite.
                    if(ghost.lastPerchPixels.IsEmpty) throw new Exception("Hidden perch lost");
                    var panel=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)ghost.dashboard.Content).Content;
                    System.Windows.Controls.Button preview=null;
                    foreach(var child in panel.Children) {
                        var button=child as System.Windows.Controls.Button;
                        if(button!=null && Convert.ToString(button.Content).StartsWith("Přehrát zjevení")) preview=button;
                    }
                    if(preview==null) throw new Exception("Missing apparition preview");
                    preview.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    if(Math.Abs(ghost.visitWindow.Left+ghost.visitArt.Start.X-80)>2 || Math.Abs(ghost.visitWindow.Top+ghost.visitArt.Start.Y-80)>2)
                        throw new Exception("Visit returned to a different perch");
                    if(!ghost.visitWindow.IsVisible || ghost.witch.IsVisible) throw new Exception("Preview did not take over");
                } else if(step<=7) {
                    double[] phases={0,2.1,3.8,5.99};
                    ghost.visitStart=ghost.Now-phases[step-4];
                    if(!ghost.VisitFrame()) throw new Exception("Preview ended early");
                    var visual=ghost.visitArt;
                    visual.UpdateLayout();
                    int w=(int)visual.ActualWidth,h=(int)visual.ActualHeight;
                    if(w<100 || h<100) throw new Exception("Overlay has no usable canvas");
                    var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(w,h,96,96,System.Windows.Media.PixelFormats.Pbgra32);
                    bitmap.Render(visual);
                    byte[] pixels=new byte[w*h*4]; bitmap.CopyPixels(pixels,w*4,0);
                    int opaque=0,grain=0;
                    for(int i=3;i<pixels.Length;i+=4) { if(pixels[i]>150) opaque++; else if(pixels[i]>0) grain++; }
                    if(step==5 && (opaque!=0 || grain<w*h/2)) throw new Exception("Warning grain missing");
                    if(step==6 && opaque<w*h*.12) throw new Exception("Large apparition missing");
                    if((step==4 || step==7) && opaque<300) throw new Exception("Resting sprite missing (skin="+skinId+", aktivní="+SkinActive+", opaque="+opaque+", plátno="+w+"×"+h+", start="+visual.Start+", malá="+(visual.Small==null?"null":visual.Small.Width+"×"+visual.Small.Height)+", velká="+(visual.Large==null?"null":visual.Large.Width+"×"+visual.Large.Height)+")");
                } else {
                    ghost.visitStart=ghost.Now-6.1;
                    if(ghost.VisitFrame() || ghost.visitWindow.IsVisible) throw new Exception("Overlay did not retire");
                    timer.Stop();
                    var helper=System.Diagnostics.Process.Start(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName,"--pin-fixtures");
                    try {
                        var windows=new System.Collections.Generic.List<IntPtr>();
                        for(int wait=0;wait<50 && windows.Count!=2;wait++) {
                            await System.Threading.Tasks.Task.Delay(100);windows.Clear();
                            EnumWindows(delegate(IntPtr h,IntPtr data) {
                                if(Owner(h)==helper.Id && IsWindowVisible(h) && ghost.Eligible(h)) windows.Add(h);
                                return true;
                            },IntPtr.Zero);
                        }
                        if(windows.Count!=2) throw new Exception("Missing fixture windows");
                        if(ParseDesktopMode(new[]{"rezim = prvky"})!=DesktopMode.Inspect ||
                           ParseDesktopMode(new[]{"rezim = cteni"})!=DesktopMode.Read)
                            throw new Exception("D3 mode must be distinct from window list");
                        var target=windows[0];
                        if(!ghost.InspectionTarget(target,(uint)helper.Id,helper.ProcessName) ||
                           ghost.InspectionTarget(target,(uint)helper.Id,"wrong-process"))
                            throw new Exception("D3 identity check failed");
                        var scan=System.Threading.Tasks.Task.Run(() => InspectTree(target,(uint)helper.Id));
                        if(await System.Threading.Tasks.Task.WhenAny(scan,System.Threading.Tasks.Task.Delay(8000))!=scan)
                            throw new Exception("UIA inspection timed out");
                        var tree=await scan;
                        if(tree==null) throw new Exception("No UIA root");
                        string snapshot=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(tree);
                        if(!snapshot.Contains("D3Button") || snapshot.Contains("D3Secret") || snapshot.Contains("D3Private"))
                            throw new Exception("D3 button missing or private field exposed");
                        await System.Threading.Tasks.Task.Run(delegate {
                            var controls=new System.Collections.Generic.List<System.Windows.Automation.AutomationElement>();
                            var ids=new System.Collections.Generic.List<string>();
                            var tree4=InspectTree(target,(uint)helper.Id,controls,ids);
                            var nodes4=(System.Collections.Generic.List<System.Collections.Generic.Dictionary<string,object>>)tree4["prvky"];
                            var button4=controls.First(x=>x.Current.ControlType==System.Windows.Automation.ControlType.Button && x.Current.Name=="D3Button");
                            var edit4=controls.First(x=>x.Current.ControlType==System.Windows.Automation.ControlType.Edit);
                            var toggle4=controls.First(x=>x.Current.ControlType==System.Windows.Automation.ControlType.CheckBox);
                            var scroll4=controls[nodes4.FindIndex(x=>x.ContainsKey("svislyPosun"))];
                            string keyResult=ApplyControl(toggle4,IntPtr.Zero,"key","Alt+C",()=>true);
                            if(keyResult!="ok") throw new Exception("D4 shortcut "+keyResult+" "+toggle4.Current.AcceleratorKey);
                            string scrollResult=ApplyControl(scroll4,IntPtr.Zero,"scroll","down",()=>true);
                            if(scrollResult!="ok") throw new Exception("D4 scroll "+scrollResult);
                            var scrollPattern=(System.Windows.Automation.ScrollPattern)scroll4.GetCurrentPattern(System.Windows.Automation.ScrollPattern.Pattern);
                            var togglePattern=(System.Windows.Automation.TogglePattern)toggle4.GetCurrentPattern(System.Windows.Automation.TogglePattern.Pattern);
                            for(int n=0;n<40 && scrollPattern.Current.VerticalScrollPercent<=0;n++) System.Threading.Thread.Sleep(50);
                            if(scrollPattern.Current.VerticalScrollPercent<=0 || togglePattern.Current.ToggleState!=System.Windows.Automation.ToggleState.On)
                                throw new Exception("D4 state did not change");
                            if(controls.Count!=ids.Count || ApplyControl(button4,IntPtr.Zero,"click","",()=>false)!="blocked" ||
                               ApplyControl(edit4,IntPtr.Zero,"type","fixture",()=>true)!="ok" ||
                               ApplyControl(button4,IntPtr.Zero,"key","not-a-shortcut",()=>true)!="blocked" ||
                               ApplyControl(button4,IntPtr.Zero,"click","",()=>true)!="ok") throw new Exception("D4 controls");
                            for(int n=0;n<40 && button4.Current.Name!="Clicked";n++) System.Threading.Thread.Sleep(50);
                            if(button4.Current.Name!="Clicked" || TargetIdentity(button4)==ids[controls.IndexOf(button4)])
                                throw new Exception("D4 click or stale target");
                        });
                        foreach(var h in windows) ghost.PinWindow(h);
                        if(!ghost.IsPin(windows[0]) || !ghost.IsPin(windows[1]) || (ReadStyle(windows[0],-20)&8)==0 || (ReadStyle(windows[1],-20)&8)==0)
                            throw new Exception("Two simultaneous pins failed");
                        ghost.nextMist=0;ghost.UpdateFrameMist();
                        foreach(var h in windows) if(!ghost.mistFrames.ContainsKey(h) || !ghost.mistFrames[h].IsVisible) throw new Exception("Pinned window has no smoke");
                        ghost.Unpin(windows[0]);
                        if(ghost.mistFrames.ContainsKey(windows[0]) || !ghost.mistFrames[windows[1]].IsVisible) throw new Exception("Independent smoke lifetime failed");
                        if(ghost.IsPin(windows[0]) || !ghost.IsPin(windows[1]) || (ReadStyle(windows[0],-20)&8)!=0) throw new Exception("Individual unpin failed");
                        ghost.UnpinAll();if((ReadStyle(windows[1],-20)&8)!=0) throw new Exception("Restore all failed");
                    } finally { ghost.UnpinAll();if(!helper.HasExited) helper.Kill();helper.Dispose(); }
                    ghost.OpenMediaWindow("");
                    dynamic web=null;
                    for(int i=0;i<400 && web==null;i++) {
                        await System.Threading.Tasks.Task.Delay(200);
                        var dock=(System.Windows.Controls.DockPanel)ghost.media.Content;
                        foreach(var element in dock.Children) if(element.GetType().Name=="WebView2") {
                            dynamic candidate=element;
                            if(candidate.CoreWebView2!=null && candidate.Source!=null) web=candidate;
                        }
                    }
                    if(web==null || !ghost.media.Topmost) throw new Exception("Topmost WebView2 player failed to start");
                    string folder=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
                    Directory.CreateDirectory(folder);
                    try {
                        File.WriteAllText(Path.Combine(folder,"fixture.html"),"<div id='movie_player'><div class='html5-video-container' style='height:0;overflow:hidden'><video muted playsinline></video></div></div>");
                        Type access=web.CoreWebView2.GetType().Assembly.GetType("Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind");
                        web.CoreWebView2.SetVirtualHostNameToFolderMapping("test.youtube.com",folder,(dynamic)Enum.Parse(access,"Allow"));
                        // Wait for the initial navigation before exercising the real address bar.
                        for(int i=0;i<100;i++) {
                            string ready=await (System.Threading.Tasks.Task<string>)web.ExecuteScriptAsync("location.hostname==='www.youtube.com' && document.readyState==='complete'");
                            if(ready=="true") break;
                            await System.Threading.Tasks.Task.Delay(100);
                        }
                        var hostPanel=(System.Windows.Controls.DockPanel)ghost.media.Content;
                        var bar=(System.Windows.Controls.DockPanel)hostPanel.Children[0];
                        var address=(System.Windows.Controls.TextBox)bar.Children[2];
                        address.Text="https://test.youtube.com/fixture.html";
                        ((System.Windows.Controls.Button)bar.Children[1]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                        bool fit=false;
                        for(int i=0;i<150 && !fit;i++) {
                            await System.Threading.Tasks.Task.Delay(100);
                            string check=await (System.Threading.Tasks.Task<string>)web.ExecuteScriptAsync("(()=>{if(location.hostname!=='test.youtube.com'||!document.querySelector('video')||!window.gothPlayer)return false;history.replaceState(null,'','/watch?v=test');return gothPlayer.sample()===-2 && document.documentElement.classList.contains('goth-video')})()");
                            fit=check=="true";
                        }
                        if(!fit) {
                            string diagnostic=await (System.Threading.Tasks.Task<string>)web.ExecuteScriptAsync("({url:location.href,ready:document.readyState,video:!!document.querySelector('video'),bridge:!!window.gothPlayer,mode:document.documentElement.className,title:document.title})");
                            throw new Exception("Video did not fill the WebView frame: "+diagnostic);
                        }
                        // Verify the video plane itself: captions or a correctly sized black box cannot pass.
                        await (System.Threading.Tasks.Task<string>)web.ExecuteScriptAsync("(()=>{const c=document.createElement('canvas');c.width=320;c.height=180;const g=c.getContext('2d');const paint=()=>{g.fillStyle='rgb(15,220,60)';g.fillRect(0,0,320,180)};paint();window.fixturePaint=setInterval(paint,80);const v=document.querySelector('video');v.muted=true;v.srcObject=c.captureStream(12);v.play();return true})()");
                        bool framesVisible=false;
                        Type format=web.CoreWebView2.GetType().Assembly.GetType("Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat");
                        for(int attempt=0;attempt<30 && !framesVisible;attempt++) {
                            await System.Threading.Tasks.Task.Delay(160);
                            using(var shot=new MemoryStream()) {
                                await (System.Threading.Tasks.Task)web.CoreWebView2.CapturePreviewAsync((dynamic)Enum.Parse(format,"Png"),shot);
                                shot.Position=0;
                                using(var bmp=new System.Drawing.Bitmap(shot)) {
                                    var color=bmp.GetPixel(bmp.Width/2,bmp.Height/2);
                                    framesVisible=color.G>150 && color.R<80 && color.B<120;
                                }
                            }
                        }
                        if(!framesVisible) throw new Exception("Black or missing video in composited frame");
                        ghost.UpdateFrameMist();
                        Abyssa.MistSet mist;
                        if(!ghost.mistFrames.TryGetValue(new System.Windows.Interop.WindowInteropHelper(ghost.media).Handle,out mist) || !mist.IsVisible ||
                           mist.All.Any(w => (ReadStyle(new System.Windows.Interop.WindowInteropHelper(w).Handle,-20)&0x20)==0))
                            throw new Exception("Click-through smoke missing");
                        string page=await (System.Threading.Tasks.Task<string>)web.ExecuteScriptAsync("gothPlayer.toggle(); !document.documentElement.classList.contains('goth-video')");
                        if(page!="true") throw new Exception("Page toggle failed");
                    } finally { ghost.media.Close();Directory.Delete(folder,true); }
                    result=0;
                    timer.Stop(); app.Shutdown(); return;
                }
                step++;
            } catch(Exception ex) { Console.Error.WriteLine(ex);timer.Stop();app.Shutdown(); }
        };
        timer.Start();app.Run();return result;
    }
}
class SmokeEntry { [STAThread] static int Main(string[] args) {
        if(args.Length==1 && args[0]=="--pin-fixtures") {
            var app=new Application();
            foreach(string title in new[]{"Fixture one","Fixture two"}) {
                var panel=new System.Windows.Controls.StackPanel();
                var button=new System.Windows.Controls.Button { Content="D3Button" };
                var input=new System.Windows.Controls.TextBox { Text="D3Private" };
                button.Click+=delegate { if(input.Text=="fixture") button.Content="Clicked"; };
                panel.Children.Add(button);panel.Children.Add(input);
                var toggle=new System.Windows.Controls.CheckBox { Content="Check" };
                System.Windows.Automation.AutomationProperties.SetAcceleratorKey(toggle,"Alt+C");
                panel.Children.Add(toggle);
                panel.Children.Add(new System.Windows.Controls.ScrollViewer { Height=70,
                    Content=new System.Windows.Controls.TextBlock { Height=500,Text="Scrollable" } });
                var secret=new System.Windows.Controls.PasswordBox { Password="D3Secret" };
                System.Windows.Automation.AutomationProperties.SetName(secret,"D3SecretLabel");
                panel.Children.Add(secret);
                new Window {Title=title,Content=panel}.Show();
            }
            return app.Run();
        }
        return Abyssa.SmokeMain();
    } }
