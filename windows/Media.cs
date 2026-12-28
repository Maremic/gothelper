using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

partial class Abyssa {
    const string SdkVersion="1.0.2903.40";
    Window media;
    sealed class PinnedWindow {
        internal uint Pid;
        internal Placement Placement;
        internal bool WasTopmost;
    }
    readonly Dictionary<IntPtr,PinnedWindow> pins=new Dictionary<IntPtr,PinnedWindow>();
    bool captionsEnabled=true;
    string mediaCaption="";
    IntPtr braveDanceHost;
    bool music;
    double musicLevel, musicSample;
    [StructLayout(LayoutKind.Sequential)] struct NativePoint { public int x,y; }
    [StructLayout(LayoutKind.Sequential)] struct Placement {
        public int length,flags,show; public NativePoint min,max; public Bounds normal;
    }
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h,ref Placement placement);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h,ref Placement placement);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr LoadLibrary(string name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetProp(IntPtr h,string name,IntPtr value);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetProp(IntPtr h,string name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr h,string name);
    readonly string pinMark="Gothelper.pin."+System.Diagnostics.Process.GetCurrentProcess().Id;
    bool IsPin(IntPtr h) {
        PinnedWindow pin;
        if(!pins.TryGetValue(h,out pin)) return false;
        if(Owner(h)==pin.Pid && GetProp(h,pinMark)!=IntPtr.Zero) return true;
        pins.Remove(h); return false;
    }
    void Unpin(IntPtr h) {
        if(!IsPin(h)) return;
        var saved=pins[h];
        if(!saved.WasTopmost) SetWindowPos(h,new IntPtr(-2),0,0,0,0,0x13);
        SetWindowPlacement(h,ref saved.Placement);
        RemoveProp(h,pinMark);pins.Remove(h);DropMist(h);DropNeon(h);
    }
    void UnpinAll() {
        foreach(var h in new List<IntPtr>(pins.Keys)) Unpin(h);
    }
    void FillPinsMenu(Forms.ToolStripMenuItem menu) {
        while(menu.DropDownItems.Count>0) menu.DropDownItems[0].Dispose();
        foreach(var handle in new List<IntPtr>(pins.Keys)) {
            if(!IsPin(handle)) continue;
            var title=new System.Text.StringBuilder(256);GetWindowText(handle,title,title.Capacity);
            var h=handle;
            menu.DropDownItems.Add(title.Length==0?"Okno "+h:title.ToString().Replace("&","&&"),null,delegate { Unpin(h); });
        }
        menu.Enabled=pins.Count>0;
        if(pins.Count>1) menu.DropDownItems.Add("Vrátit všechna okna",null,delegate { UnpinAll(); });
    }
    void ChoosePin() {
        var list=new ListBox { DisplayMemberPath="Key",MinHeight=140,SelectionMode=SelectionMode.Multiple };
        EnumWindows(delegate(IntPtr h,IntPtr data) {
            if(!IsWindowVisible(h) || !Eligible(h)) return true;
            var name=new System.Text.StringBuilder(512); GetWindowText(h,name,name.Capacity);
            if(name.Length>0) list.Items.Add(new System.Collections.Generic.KeyValuePair<string,IntPtr>(name.ToString(),h));
            return true;
        },IntPtr.Zero);
        var dialog=new Window { Title="Připnout okna · kliknutím vyber jedno nebo více",Width=440,Height=350,WindowStartupLocation=WindowStartupLocation.CenterScreen };
        // Opened from the tray menu: without Topmost + Activate it came up behind other (and pinned) windows.
        dialog.Topmost=true;dialog.ContentRendered+=delegate { dialog.Activate(); };
        var layout=new DockPanel(); var apply=new Button { Content="Připnout vybraná okna",IsDefault=true };
        DockPanel.SetDock(apply,Dock.Bottom);layout.Children.Add(apply);layout.Children.Add(list);dialog.Content=layout;
        apply.Click+=delegate { if(list.SelectedIndex>=0) dialog.DialogResult=true; };
        if(dialog.ShowDialog()!=true) return;
        foreach(KeyValuePair<string,IntPtr> item in list.SelectedItems) PinWindow(item.Value);
    }
    // place: exact window rectangle (a new terminal taking over a pin), otherwise the free slot in the right top corner.
    void PinWindow(IntPtr target,Bounds? place=null) {
        if(!IsWindowVisible(target) || !Eligible(target)) return;

        var placement=new Placement { length=Marshal.SizeOf(typeof(Placement)) };
        if(!GetWindowPlacement(target,ref placement)) return;
        var area=Forms.Screen.FromHandle(target).WorkingArea;
        int w=Math.Min(620,area.Width),hgt=Math.Min(390,area.Height);
        bool alreadyTop=(ReadStyle(target,-20)&8)!=0;
        int bestX=area.Right-w,bestY=area.Top;
        long bestOverlap=long.MaxValue;
        for(int y=area.Top;y+hgt<=area.Bottom;y+=hgt)
        for(int x=area.Right-w;x>=area.Left;x-=w) {
            var slot=new System.Drawing.Rectangle(x,y,w,hgt);long overlap=0;
            foreach(var h in new List<IntPtr>(pins.Keys)) {
                Bounds b;
                if(!IsPin(h)||IsIconic(h)||!VisibleFrame(h,out b)) continue;
                var hit=System.Drawing.Rectangle.Intersect(slot,System.Drawing.Rectangle.FromLTRB(b.Left,b.Top,b.Right,b.Bottom));
                overlap+=(long)hit.Width*hit.Height;
            }
            if(overlap<bestOverlap) { bestOverlap=overlap;bestX=x;bestY=y; }
        }
        if(place.HasValue) { bestX=place.Value.Left;bestY=place.Value.Top;w=place.Value.Right-place.Value.Left;hgt=place.Value.Bottom-place.Value.Top; }
        if(!SetProp(target,pinMark,new IntPtr(1))) return;
        ShowWindowAsync(target,9);
        if(!SetWindowPos(target,new IntPtr(-1),bestX,bestY,w,hgt,0x10)) {
            RemoveProp(target,pinMark);SetWindowPlacement(target,ref placement); return;
        }
        pins[target]=new PinnedWindow { Pid=Owner(target),Placement=placement,WasTopmost=alreadyTop };
        if(BraveWindow(target)) braveDanceHost=target;
    }
    // Mist around pinned windows and the player: the window should look like it stands in fog, not ringed by clouds.
    // Drawn into four click-through strips along the edges (top, bottom, left, right) plus one small "drift" window that now
    // and then floats across the pinned window for depth. Why strips: a see-through window is redrawn whole by Windows on
    // every change, and one mist window as big as the terminal cost ~4-6 % of a core and made every other window wait
    // (measured 3. 12. 2026: 47 ms per frame). The strips share one coordinate system, so the fog flows across their seams.
    sealed class MistSet {
        internal readonly Window[] Strips=new Window[4];
        internal readonly MistPiece[] Pieces=new MistPiece[4];
        internal Window Drift;
        internal System.Windows.Controls.Image DriftArt;
        internal IEnumerable<Window> All { get { foreach(var w in Strips) yield return w; yield return Drift; } }
        internal bool IsVisible { get { return Strips.Any(w => w.IsVisible); } }
        internal void Hide() { foreach(var w in All) if(w.IsVisible) w.Hide(); }
        internal void Close() { foreach(var w in All) w.Close(); }
    }
    readonly Dictionary<IntPtr,MistSet> mistFrames=new Dictionary<IntPtr,MistSet>();
    readonly List<IntPtr> mistKeys=new List<IntPtr>();
    void DropMist(IntPtr target) {
        MistSet set;
        if(!mistFrames.TryGetValue(target,out set)) return;
        mistFrames.Remove(target);set.Close();
    }
    void HideMists() {
        foreach(var set in mistFrames.Values) set.Hide();
    }
    double nextMist;
    // One strip of the mist. Origin = top-left corner of the pinned window; Left/Top = where this strip starts.
    sealed class MistPiece : FrameworkElement {
        internal ArmPalette Arms;   // barvy občasného chapadla v mlze (Tones.cs); null = cizí postava, chapadlo se nekreslí
        internal const double Halo=82,Inner=100;   // how far the fog reaches outside / inside the window edge
        // Dva obláčky mlhy v barvách palety (mlha-svetla, mlha-tmava z Tones.cs – Barva postavy je obarví), nastavuje Abyssa.
        internal ImageSource[] Haze;
        internal double Time,FrameW,FrameH,Left,Top;
        internal bool Purple;
        protected override void OnRender(System.Windows.Media.DrawingContext dc) {
            double w=ActualWidth,h=ActualHeight;
            if(FrameW<1 || FrameH<1 || w<1 || h<1) return;
            var view=new Rect(Left,Top,w,h);
            dc.PushTransform(new System.Windows.Media.TranslateTransform(-Left,-Top));
            double perimeter=2*(FrameW+FrameH);
            // About one puff per 85 px of edge (was one cloud per 28 px): fewer, wider, fainter, overlapping into a veil.
            int count=Math.Max(10,Math.Min(48,(int)Math.Ceiling(perimeter/85)));
            for(int i=0;i<count;i++) {
                double seed=i*2.39996;
                double life=(Time/(8.5+1.5*Math.Sin(seed))+i*.618034)%1;
                double at=(perimeter*(i+.35*Math.Sin(seed))/count+life*40+perimeter)%perimeter;
                double x,y,nx,ny;
                if(at<FrameW) { x=at;y=0;nx=0;ny=-1; }
                else if(at<FrameW+FrameH) { x=FrameW;y=at-FrameW;nx=1;ny=0; }
                else if(at<2*FrameW+FrameH) { x=2*FrameW+FrameH-at;y=FrameH;nx=0;ny=1; }
                else { x=0;y=perimeter-at;nx=-1;ny=0; }
                double drift=-16+life*28+3*Math.Sin(seed+life*4);   // starts just inside the edge, slowly drifts out
                x+=nx*drift;y+=ny*drift-life*5;
                double along=175+105*life+20*Math.Sin(seed*1.7),across=along*.45;
                double rw=nx==0?along:across,rh=nx==0?across:along;
                var box=new Rect(x-rw/2,y-rh/2,rw,rh);
                if(!box.IntersectsWith(view)) continue;
                double fade=Math.Sin(life*Math.PI);
                dc.PushOpacity(.8*fade);
                if(Haze!=null) dc.DrawImage(Haze[i%2],box);
                dc.Pop();
            }
            // Now and then a small tentacle lifts out of the fog above or below the window.
            double beat=Time%19;
            if(beat<5) {
                int turn=(int)(Time/19);
                bool upper=turn%2==0;
                double ax=FrameW*(.18+.63*((turn*.618)%1)),ay=upper?0:FrameH;
                if(new Rect(ax-50,upper?-Halo:ay,100,Halo).IntersectsWith(view)) {
                    double amount=Math.Pow(Math.Sin(Math.PI*beat/5),2);
                    dc.PushTransform(new System.Windows.Media.TranslateTransform(ax,ay));
                    dc.PushClip(new System.Windows.Media.RectangleGeometry(new Rect(-50,upper?-Halo:0,100,Halo)));
                    dc.PushTransform(new System.Windows.Media.ScaleTransform(.47,upper?-.46*amount:.46*amount));
                    if(Arms!=null) dc.DrawDrawing(InkSurface.Arm(turn%6,Arms));   // cizí postava: bez Abyssina chapadla
                    dc.Pop();dc.Pop();dc.Pop();
                }
            }
            dc.Pop();
        }
    }
    // Obláčky mlhy (dva u okraje okna, jeden proud přes okno) v barvách palety; přepočítají se jen při jiné barvě.
    // Tvar (seed) jako dřív: zelená 13/31/71, černofialová 38/52/73.
    ImageSource[] mistHaze;string mistHazeFor;double mistHazeCheck;bool mistHazeViolet;
    ImageSource[] MistHaze() {
        // Volá se každý snímek: barvy kontrolovat nejvýš jednou za 2 s (nebo hned při přepnutí palety).
        if(mistHaze!=null && mistHazeViolet==violetVisit && Now<mistHazeCheck) return mistHaze;
        mistHazeCheck=Now+2;mistHazeViolet=violetVisit;
        var light=Tone("mlha-svetla").Color;var dark=Tone("mlha-tmava").Color;var drift=Tone("mlha-proud").Color;
        string key=light+"|"+dark+"|"+drift;
        if(mistHaze!=null && mistHazeFor==key) return mistHaze;
        bool violetShape=violetVisit && SkinTint==null;
        mistHazeFor=key;
        return mistHaze=new[]{ Vapor.MakeHaze(violetShape?38:13,light.R,light.G,light.B),Vapor.MakeHaze(violetShape?52:31,dark.R,dark.G,dark.B),
            Vapor.MakeHaze(violetShape?73:71,drift.R,drift.G,drift.B,256,128) };
    }
    MistSet NewMist() {
        var set=new MistSet();
        for(int i=0;i<4;i++) {
            set.Pieces[i]=new MistPiece { IsHitTestVisible=false,ClipToBounds=true };
            set.Strips[i]=MistLayer(set.Pieces[i]);
        }
        set.DriftArt=new System.Windows.Controls.Image { IsHitTestVisible=false,Stretch=Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(set.DriftArt,BitmapScalingMode.Linear);
        set.Drift=MistLayer(set.DriftArt);
        return set;
    }
    Window MistLayer(UIElement art) {
        var w=Layer(art);
        var handle=new WindowInteropHelper(w).EnsureHandle();
        WriteStyle(handle,-20,ReadStyle(handle,-20)|0x20|0x80|0x08000000);
        return w;
    }
    // Some programs (Windows Terminal) drop "always on top" by themselves; a pinned window that lost it kept its mist,
    // which then fought other windows for its place and flickered. Twice a second: put the flag back.
    double nextPinCheck;
    bool pinsLoaded;
    string pinsSaved="";
    string PinsPath { get { return Path.Combine(Path.GetDirectoryName(memory),"pripnuta-okna.txt"); } }
    void KeepPinsOnTop() {
        if(Now<nextPinCheck) return;
        nextPinCheck=Now+.5;
        if(!pinsLoaded) { pinsLoaded=true;LoadPins(); }
        WatchHandover();
        foreach(var h in new List<IntPtr>(pins.Keys))
            if(IsPin(h) && (ReadStyle(h,-20)&8)==0) SetWindowPos(h,new IntPtr(-1),0,0,0,0,0x13);
        SavePins();
        // Cards that wait for you (Claude's question / screenshot request, quest reminder) stay above everything: a click into a pinned
        // window lifted it over the card and the question stayed unseen (3. 12. 2026: the screenshot card sat under a pinned terminal).
        // A session window brought out by „Ukázat“ (Sessions.cs) stays above the pult while you work in it – the pult would
        // otherwise climb back over it here every half second.
        ReleaseRaisedHost(false);
        bool shownInFront=raisedHost!=IntPtr.Zero && GetForegroundWindow()==raisedHost;
        foreach(var card in new Window[]{askCard,questCard,pult})
            if(card!=null && card.IsVisible && !(card==pult && (shownInFront || !PultKeepsOnTop))) SetWindowPos(new WindowInteropHelper(card).Handle,new IntPtr(-1),0,0,0,0,0x13);
        // Okna Abyssy (nastavení, Přehled dne, Povolení, Toolbox, Úklid plochy…) taky navrch (uživatel 7. 12. 2026: „občas je lovím
        // vespod“ – připnutá okna a terminály je přikryly). Bere všechna její okna s titulkem v liště úloh, ne průhledné vrstvy.
        if(!shownInFront)
            foreach(Window w in Application.Current.Windows)
                if(w.IsVisible && w.ShowInTaskbar && w.WindowStyle!=WindowStyle.None && w!=pult && w.WindowState!=WindowState.Minimized)
                    SetWindowPos(new WindowInteropHelper(w).Handle,new IntPtr(-1),0,0,0,0,0x13);
        // A click on a pinned (or any always-on-top) window she sits on lifts it above Abyssa: put her and her shadow back above it.
        if(!witch.IsVisible) return;
        var her=new WindowInteropHelper(witch).Handle;
        int steps=0;
        for(var w=GetWindow(her,3);w!=IntPtr.Zero && steps<64;w=GetWindow(w,3),steps++) {
            if(!pins.ContainsKey(w) && w!=lastShownHost) continue;
            SetWindowPos(her,new IntPtr(-1),0,0,0,0,0x13);
            if(shadow.IsVisible) SetWindowPos(new WindowInteropHelper(shadow).Handle,her,0,0,0,0,0x13);
            break;
        }
    }
    // Pinned windows survive a restart of Abyssa (new version, new pictures): window, program, how to restore it.
    void SavePins() {
        string text=string.Join("\n",pins.Select(p => string.Join("\t",new long[]{p.Key.ToInt64(),p.Value.Pid,p.Value.WasTopmost?1:0,
            p.Value.Placement.flags,p.Value.Placement.show,p.Value.Placement.normal.Left,p.Value.Placement.normal.Top,
            p.Value.Placement.normal.Right,p.Value.Placement.normal.Bottom})));
        if(text==pinsSaved) return;
        pinsSaved=text;
        try { File.WriteAllText(PinsPath,text); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void LoadPins() {
        try {
            if(!File.Exists(PinsPath)) return;
            foreach(string line in File.ReadAllLines(PinsPath)) {
                long[] v;
                try { v=line.Split('\t').Select(long.Parse).ToArray(); } catch(FormatException) { continue; } catch(OverflowException) { continue; }
                if(v.Length!=9) continue;
                var h=new IntPtr(v[0]);
                if(!IsWindow(h) || Owner(h)!=(uint)v[1] || !SetProp(h,pinMark,new IntPtr(1))) continue;
                var placement=new Placement { length=Marshal.SizeOf(typeof(Placement)),flags=(int)v[3],show=(int)v[4],
                    normal=new Bounds { Left=(int)v[5],Top=(int)v[6],Right=(int)v[7],Bottom=(int)v[8] } };
                pins[h]=new PinnedWindow { Pid=(uint)v[1],Placement=placement,WasTopmost=v[2]==1 };
                if(BraveWindow(h)) braveDanceHost=h;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    // Called every frame. The fog strips repaint 3 times a second: puffs move ~1.5 px per step, more is invisible, and every
    // repaint of a see-through WPF window is done whole on the CPU no matter how little is drawn (10 a second with
    // 3 pinned windows took ~14 % of a core, measured 3. 12. 2026; an empty repaint cost the same as a full one);
    // the drifting patch moves with them (moving a see-through window makes WPF wait for a full repaint, every frame that
    // cost ~17 ms), slowly enough that its steps blur. While the user is away (3 min idle) the fog stands still.
    void UpdateFrameMist() {
        if(Now<nextMist) { KeepPinsOnTop();return; }
        nextMist=Now+.33;
        var player=media==null?IntPtr.Zero:new WindowInteropHelper(media).Handle;
        mistKeys.Clear();mistKeys.AddRange(mistFrames.Keys);
        foreach(var h in mistKeys) if(h!=player && !IsPin(h)) DropMist(h);
        KeepPinsOnTop();
        // Kouř, nebo neon (PinGlow.cs) – podle volby Vzhled → Připnutá okna; dřív v technické verzi nic.
        ReloadPinLookIfChanged();
        UpdatePinNeon(player);
        if(PinStyle!="kour" || !fogEnabled || PinIntensity==0 || editing || sessionLocked) { HideMists();return; }
        bool still=CalmMotion || IdleSeconds()>=180;
        mistKeys.Clear();mistKeys.AddRange(pins.Keys);
        foreach(var h in mistKeys) if(IsPin(h) && h!=player) PaintFrameMist(h,still);
        if(player!=IntPtr.Zero) PaintFrameMist(player,still);
    }
    void PaintFrameMist(IntPtr target,bool still) {
        Bounds box;
        MistSet set;
        mistFrames.TryGetValue(target,out set);
        if(!IsWindowVisible(target) || IsIconic(target) || !VisibleFrame(target,out box) || box.Right<=box.Left || box.Bottom<=box.Top) {
            if(set!=null) set.Hide();
            return;
        }
        if(set==null) { set=NewMist();mistFrames.Add(target,set); }
        var scale=HwndSource.FromHwnd(new WindowInteropHelper(set.Strips[0]).Handle).CompositionTarget.TransformFromDevice;
        double fx=box.Left*scale.M11,fy=box.Top*scale.M22,fw=(box.Right-box.Left)*scale.M11,fh=(box.Bottom-box.Top)*scale.M22;
        double halo=MistPiece.Halo,inner=Math.Min(MistPiece.Inner,Math.Min(fw,fh)/2);
        // Strips in the window's own coordinates: top and bottom take the corners, left and right fill in between.
        var rects=new[]{
            new Rect(-halo,-halo,fw+2*halo,halo+inner), new Rect(-halo,fh-inner,fw+2*halo,halo+inner),
            new Rect(-halo,inner,halo+inner,Math.Max(0,fh-2*inner)), new Rect(fw-inner,inner,halo+inner,Math.Max(0,fh-2*inner))
        };
        double opacity=PinIntensity/100.0;
        PaintMistDrift(set,fx,fy,fw,fh,opacity,still);
        for(int i=0;i<4;i++) {
            var w=set.Strips[i];var piece=set.Pieces[i];var r=rects[i];
            if(r.Height<1) { if(w.IsVisible) w.Hide();continue; }
            if(w.Width!=r.Width) w.Width=r.Width;
            if(w.Height!=r.Height) w.Height=r.Height;
            w.Opacity=opacity;
            bool resized=piece.FrameW!=fw || piece.FrameH!=fh || piece.Purple!=violetVisit;
            piece.Purple=violetVisit;piece.Arms=SkinForeign?null:ArmTones();piece.Haze=MistHaze();piece.FrameW=fw;piece.FrameH=fh;piece.Left=r.Left;piece.Top=r.Top;
            if(!still || resized) { piece.Time=Now;piece.InvalidateVisual(); }
            Place(w,fx+r.Left,fy+r.Top);
        }
        // The mist sits just above the pinned window (and its terminal frame, Terminals.cs), not above everything:
        // re-stack only when something got between them, otherwise windows fight for the place and flicker.
        foreach(var w in set.All) {
            if(!w.IsVisible) continue;
            var overlay=new WindowInteropHelper(w).Handle;
            var above=GetWindow(target,3);
            while(above!=IntPtr.Zero && above!=overlay && (FramePiece(target,above) || MistPieceOf(set,above))) above=GetWindow(above,3);
            if(above==overlay) continue;
            bool inChain=false;
            for(var h=GetWindow(target,3);h!=IntPtr.Zero && h!=above;h=GetWindow(h,3)) if(h==overlay) { inChain=true;break; }
            if(!inChain) SetWindowPos(overlay,above==IntPtr.Zero?new IntPtr(-1):above,0,0,0,0,0x13);
        }
    }
    static bool MistPieceOf(MistSet set,IntPtr handle) {
        foreach(var w in set.All) if(new WindowInteropHelper(w).Handle==handle) return true;
        return false;
    }
    // Every 50 s a wide patch of fog floats slowly across the pinned window (32 s), alternating direction and height:
    // the window then looks like it stands inside the fog, not just ringed by it.
    void PaintMistDrift(MistSet set,double fx,double fy,double fw,double fh,double opacity,bool still) {
        const double Every=50,Lasts=32;
        double pass=(Now%Every)/Lasts;
        var w=set.Drift;
        if(still || pass>=1 || fw<200 || fh<120) { if(w.IsVisible) w.Hide();return; }
        int turn=(int)(Now/Every);
        double dw=Math.Min(fw*.75,760),dh=Math.Min(fh*.6,dw*.42);
        bool leftToRight=turn%2==0;
        double t=leftToRight?pass:1-pass;
        double x=-dw*.55+t*(fw+dw*.1),y=fh*(.12+.5*((turn*.618)%1))-dh/2;
        if(w.Width!=dw) w.Width=dw;
        if(w.Height!=dh) w.Height=dh;
        set.DriftArt.Source=MistHaze()[2];
        w.Opacity=opacity*.8*Math.Pow(Math.Sin(Math.PI*pass),2);
        Place(w,fx+x,fy+y);
    }
    static string MediaFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","media"); } }
    static string PrepareSdk() {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        string arch=Environment.Is64BitProcess?"x64":"x86";
        string root=Path.Combine(MediaFolder,SdkVersion+"-"+arch);
        if(Directory.Exists(root)) return root;
        Directory.CreateDirectory(MediaFolder);
        string staging=Path.Combine(MediaFolder,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try {
            string package=Path.Combine(staging,"sdk.zip");
            using(var client=new WebClient()) client.DownloadFile("https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/"+SdkVersion+"/microsoft.web.webview2."+SdkVersion+".nupkg",package);
            using(var hash=SHA256.Create()) using(var input=File.OpenRead(package)) {
                if(BitConverter.ToString(hash.ComputeHash(input)).Replace("-","").ToLowerInvariant()!="ef128016dd1e51c59178c827ed5b8aa3322c57afa8675d930f8109505542ad74")
                    throw new InvalidDataException("Stažená komponenta WebView2 neodpovídá očekávané verzi.");
            }
            using(var file=File.OpenRead(package)) using(var zip=new ZipArchive(file,ZipArchiveMode.Read)) {
                foreach(string entry in new[]{"lib/net462/Microsoft.Web.WebView2.Core.dll","lib/net462/Microsoft.Web.WebView2.Wpf.dll","runtimes/win-"+arch+"/native/WebView2Loader.dll"})
                    using(var src=zip.GetEntry(entry).Open()) using(var dest=File.Create(Path.Combine(staging,Path.GetFileName(entry)))) src.CopyTo(dest);
            }
            File.Delete(package);
            try { Directory.Move(staging,root); } catch(IOException) { if(!Directory.Exists(root)) throw; }
        } finally { if(Directory.Exists(staging)) Directory.Delete(staging,true); }
        return root;
    }

    // Creates the WPF WebView2 control from the SDK downloaded by PrepareSdk (no NuGet reference: csc from .NET Framework,
    // so only reflection/dynamic). Shared by the YouTube player and the embedded terminal (EmbeddedTerminal.cs).
    // profile = subfolder of media\ for the browser data (cookies, cache), so the player and the terminal do not mix.
    static dynamic NewWebView(string folder,string profile) {
        if(LoadLibrary(Path.Combine(folder,"WebView2Loader.dll"))==IntPtr.Zero) throw new InvalidOperationException("WebView2Loader");
        Assembly.LoadFrom(Path.Combine(folder,"Microsoft.Web.WebView2.Core.dll"));
        var assembly=Assembly.LoadFrom(Path.Combine(folder,"Microsoft.Web.WebView2.Wpf.dll"));
        dynamic web=Activator.CreateInstance(assembly.GetType("Microsoft.Web.WebView2.Wpf.WebView2",true));
        dynamic props=Activator.CreateInstance(assembly.GetType("Microsoft.Web.WebView2.Wpf.CoreWebView2CreationProperties",true));
        props.UserDataFolder=Path.Combine(MediaFolder,profile);web.CreationProperties=props;
        return web;
    }

    static string BravePath() {
        foreach(var folder in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.LocalApplicationData}) {
            string path=Path.Combine(Environment.GetFolderPath(folder),"BraveSoftware","Brave-Browser","Application","brave.exe");
            if(File.Exists(path)) return path;
        }
        return null;
    }
    static bool BraveWindow(IntPtr hwnd) {
        if(!IsWindowVisible(hwnd)) return false;
        var cls=new System.Text.StringBuilder(128);GetClassName(hwnd,cls,cls.Capacity);
        if(cls.ToString()!="Chrome_WidgetWin_1") return false;
        try { using(var p=System.Diagnostics.Process.GetProcessById((int)Owner(hwnd))) return p.ProcessName.Equals("brave",StringComparison.OrdinalIgnoreCase); }
        catch(ArgumentException) { return false; } catch(InvalidOperationException) { return false; }
    }
    static System.Collections.Generic.List<IntPtr> BraveWindows() {
        var found=new System.Collections.Generic.List<IntPtr>();
        EnumWindows(delegate(IntPtr h,IntPtr data) { if(BraveWindow(h)) found.Add(h);return true; },IntPtr.Zero);
        return found;
    }
    bool launchingBrave;
    void OpenMedia() {
        if(launchingBrave) return;
        var dialog=new Window { Title="YouTube nad prací",Width=440,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterScreen };
        dialog.Topmost=true;dialog.ContentRendered+=delegate { dialog.Activate(); };
        var panel=new StackPanel { Margin=new Thickness(12) };dialog.Content=panel;
        panel.Children.Add(new TextBlock { Text=T("Odkaz na video nebo hledaný výraz") });
        var input=new TextBox { Margin=new Thickness(0,4,0,8) };panel.Children.Add(input);
        string brave=BravePath();int choice=0;
        var launch=new Button { Content="Otevřít v Brave se Shields",IsEnabled=brave!=null,IsDefault=brave!=null };
        var existing=new Button { Content="Připnout moje otevřené okno…" };
        var embedded=new Button { Content="Vestavěný přehrávač WebView2" };
        foreach(var b in new[]{launch,existing,embedded}) panel.Children.Add(b);
        launch.Click+=delegate { choice=1;dialog.DialogResult=true; };
        existing.Click+=delegate { choice=2;dialog.DialogResult=true; };
        embedded.Click+=delegate { choice=3;dialog.DialogResult=true; };
        dialog.ContentRendered+=delegate { input.Focus(); };
        if(dialog.ShowDialog()!=true) return;
        if(choice==2) { ChoosePin();return; }
        if(choice==3) { OpenMediaWindow(input.Text);return; }
        PinBrave(brave,YouTubeUrl(input.Text));
    }
    // Brave as a small app window (Shields block ads), pinned on top of the work like any pinned window.
    // From the menu: if the new window is not found, the pin chooser opens. From Claude (mcp__gothelper__pin, interactive=false):
    // no dialog – Claude gets "nepovedlo" and the user is not disturbed.
    async void PinBrave(string brave,Uri url) { await LaunchPinnedBrave(brave,url,true); }
    // Returns the pinned window, or IntPtr.Zero. Brave Shields do not matter here: they block ads and trackers inside the page,
    // not the window. Why not "exactly one new window" any more (bug 14. 12. 2026): when Brave is not running yet, it also opens
    // its normal window (session restore) and sometimes small helper windows of the same class → two or more new windows,
    // the old check never matched and the pin chooser popped up instead. Now: the new window whose title says YouTube.
    async Task<IntPtr> LaunchPinnedBrave(string brave,Uri url,bool interactive) {
        if(launchingBrave) return IntPtr.Zero;
        var before=BraveWindows();launchingBrave=true;
        try {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(brave,"--app=\""+url.AbsoluteUri+"\"") { UseShellExecute=false });
            for(int i=0;i<60;i++) {
                await Task.Delay(200);
                foreach(var h in BraveWindows()) {
                    if(before.Contains(h)) continue;
                    var title=new System.Text.StringBuilder(512);GetWindowText(h,title,title.Capacity);
                    if(title.ToString().IndexOf("YouTube",StringComparison.OrdinalIgnoreCase)<0) continue;
                    PinWindow(h);
                    if(IsPin(h)) return h;
                }
            }
            if(interactive) ChoosePin();
        } catch(System.ComponentModel.Win32Exception ex) { if(interactive) MessageBox.Show(ex.Message,"Brave"); }
        finally { launchingBrave=false; }
        return IntPtr.Zero;
    }
    static Uri YouTubeUrl(string text) {
        string query=text.Trim(); Uri url;
        bool youtube=Uri.TryCreate(query,UriKind.Absolute,out url) && url.Scheme=="https" &&
            (url.Host=="youtu.be" || url.Host=="youtube.com" || url.Host.EndsWith(".youtube.com",StringComparison.OrdinalIgnoreCase));
        return youtube?url:new Uri(query.Length==0?"https://www.youtube.com/":"https://www.youtube.com/results?search_query="+Uri.EscapeDataString(query));
    }
    async void OpenMediaWindow(string initialQuery) {
        if(media!=null) { media.WindowState=WindowState.Normal;media.Activate();return; }
        var win=new Window { Title="Abyssa · YouTube",Width=600,Height=380,MinWidth=320,MinHeight=220,Topmost=true };
        media=win;
        var panel=new DockPanel();
        var bar=new DockPanel();
        var page=new Button { Content="Stránka",ToolTip="Přepnout mezi stránkou a videem v rámu" };
        var go=new Button { Content="Otevřít" };
        var address=new TextBox { Text=initialQuery,ToolTip="Odkaz na YouTube nebo hledaný výraz" };
        DockPanel.SetDock(page,Dock.Right);bar.Children.Add(page);DockPanel.SetDock(go,Dock.Right);bar.Children.Add(go);bar.Children.Add(address);
        DockPanel.SetDock(bar,Dock.Top);panel.Children.Add(bar);
        var info=new TextBlock { Text=T("Připravuji přehrávač WebView2…"),Margin=new Thickness(10),TextWrapping=TextWrapping.Wrap };
        panel.Children.Add(info);win.Content=panel;
        var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(140) };
        IDisposable browser=null;
        win.Closed+=delegate { timer.Stop();mediaCaption="";captionBubble.IsOpen=false;music=false;musicLevel=0;media=null;if(browser!=null) browser.Dispose(); };
        win.Show();
        try {
            string folder=await Task.Run((Func<string>)PrepareSdk);
            if(media!=win) return;
            dynamic web=NewWebView(folder,"profile");
            browser=(IDisposable)web;
            panel.Children.Remove(info);panel.Children.Add((UIElement)web);
            await (Task)web.EnsureCoreWebView2Async(null,null);
            if(media!=win) return;
            string script=File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"player.js"));
            await (Task)web.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(script);
            if(media!=win) return;
            Action navigate=delegate {
                web.Source=YouTubeUrl(address.Text);
            };
            go.Click+=delegate { navigate(); };address.KeyDown+=delegate(object o,KeyEventArgs e) { if(e.Key==Key.Enter) navigate(); };
            page.Click+=async delegate { try { await (Task)web.ExecuteScriptAsync("window.gothPlayer && window.gothPlayer.toggle()"); } catch(Exception) { if(media==win) info.Text=T("Stránka se načítá."); } };
            bool busy=false;
            timer.Tick+=async delegate {
                if(busy) return;busy=true;
                try {
                    string value=await (Task<string>)web.ExecuteScriptAsync("window.gothPlayer ? window.gothPlayer.readout() : (/(^|[.])youtube[.]com$/.test(location.hostname)?null:-2)");
                    if(value=="null" && media==win) await (Task)web.ExecuteScriptAsync(script);
                    double level;
                    if(media!=win) return;
                    string[] infoParts=value.Trim('"').Split('|');
                    mediaCaption=infoParts.Length==2?Uri.UnescapeDataString(infoParts[1]):"";
                    music=double.TryParse(infoParts[0],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out level) && level>=-1;
                    musicLevel=level;musicSample=Now;
                } catch(Exception) { if(media==win) { music=false;mediaCaption=""; } } finally { busy=false; }
            };
            navigate();timer.Start();
        } catch(Exception ex) {
            if(media!=win) return;
            panel.Children.Clear();panel.Children.Add(info);
            info.Text=T("Přehrávač se nepodařilo otevřít. Pro první spuštění je potřeba internet a Microsoft Edge WebView2 Runtime.\n")+ex.GetBaseException().Message;
        }
    }
}