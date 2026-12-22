using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Rectangle=System.Windows.Shapes.Rectangle;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// „Ukaž Claudovi“ (rozhodnutí 3. 12. 2026): Claude ve WSL nevidí uživatelovu obrazovku; kontrola vzhledu přes headless prohlížeč
// je pomalá a bez přihlášení. Snímek okna nebo výřezu se proto pořídí jen na uživatelův pokyn (na obrazovce bývají data zákazníků):
// - sám z nabídky „Ukaž Claudovi“ → cesta pro Clauda skončí ve schránce, stačí ji vložit do zadání;
// - Claude požádá nástrojem mcp__gothelper__screenshot → karta (Asks.cs) s tlačítky Vyfotit okno / Vybrat výřez / Nefotit.
// Snímky leží v %LOCALAPPDATA%\Gothelper\snimky a po 7 dnech se samy mažou.
partial class Abyssa {
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h,IntPtr hdc,uint flags);
    readonly string shotDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","snimky");
    IntPtr lastForeign; // the last window you worked in that is not Abyssa's own (the menu or a card never count)

    // Called with the bridge poll (once a second).
    void NoteForeground() {
        IntPtr front=GetForegroundWindow();
        if(front!=IntPtr.Zero && Owner(front)!=ownPid && Eligible(front)) lastForeign=front;
    }

    void CreateShotMenu(Forms.ContextMenuStrip menu) {
        var item=new Forms.ToolStripMenuItem("Ukaž Claudovi");
        item.DropDownItems.Add("Vyfotit okno vpředu (cesta do schránky)",null,delegate {
            string path=ShootWindow(lastForeign);
            Handover(path);
        });
        item.DropDownItems.Add("Vybrat výřez… (cesta do schránky)",null,delegate { PickRegion(Handover); });
        item.DropDownItems.Add("Otevřít složku se snímky",null,delegate {
            Directory.CreateDirectory(shotDir);System.Diagnostics.Process.Start("explorer.exe","\""+shotDir+"\"");
        });
        menu.Items.Add(item);
    }
    // Shot taken from the menu: the path Claude can read goes to the clipboard.
    void Handover(string path) {
        if(path==null) { Say("Snímek se nepovedl.");return; }
        try { Clipboard.SetText(WslPath(path)); } catch(Exception) {}
        if(witch.IsVisible) Say("Cesta je ve schránce – vlož ji Claudovi.");
        else tray.ShowBalloonTip(3500,Jmeno(1),"Cesta ke snímku je ve schránce – vlož ji Claudovi.",Forms.ToolTipIcon.Info);
    }
    static string WslPath(string windows) {
        if(windows.Length<3 || windows[1]!=':') return windows;
        return "/mnt/"+char.ToLowerInvariant(windows[0])+windows.Substring(2).Replace('\\','/');
    }

    string ShotFile() {
        Directory.CreateDirectory(shotDir);
        foreach(var old in Directory.GetFiles(shotDir,"snimek-*.png").Where(f => DateTime.Now-File.GetLastWriteTime(f)>TimeSpan.FromDays(7)))
            try { File.Delete(old); } catch(IOException) {}
        return Path.Combine(shotDir,"snimek-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".png");
    }

    // Celá obrazovka (monitor, na kterém je myš) – z fotoaparátu u pole v pultu i z karty „Claude chce vidět“ na webovém
    // pultu. Pult se na chvilku schová, ať na snímku není, a když byl vidět, zase se ukáže. done dostane cestu, nebo null.
    void ShootScreenSoon(Action<string> done) {
        var screen=Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
        bool shown=pult!=null && pult.IsVisible;
        if(shown) pult.Hide();
        // Krátké čekání, než ho Windows opravdu sundá z obrazovky.
        After(shown?250:0,delegate {
            string path=null;
            try {
                path=ShotFile();
                using(var bmp=new System.Drawing.Bitmap(screen.Width,screen.Height))
                using(var g=System.Drawing.Graphics.FromImage(bmp)) {
                    g.CopyFromScreen(screen.Location,System.Drawing.Point.Empty,screen.Size);
                    bmp.Save(path,System.Drawing.Imaging.ImageFormat.Png);
                }
            } catch(Exception ex) { RecordError("snímek obrazovky",ex);path=null; }
            if(shown) ShowPult();
            done(path);
        });
    }

    // The window itself, without what lies over it (Abyssa, scrolls): PrintWindow with "full content" also draws Chrome and Terminal.
    string ShootWindow(IntPtr h) {
        if(h==IntPtr.Zero || !IsWindow(h) || IsIconic(h)) return null;
        Bounds rect,frame;
        if(!GetWindowRect(h,out rect)) return null;
        // Visible frame without the invisible resize border and shadow of Windows 10/11.
        if(DwmGetWindowAttribute(h,9,out frame,Marshal.SizeOf(typeof(Bounds)))!=0) frame=rect;
        int w=rect.Right-rect.Left,hgt=rect.Bottom-rect.Top;
        if(w<=0 || hgt<=0) return null;
        try {
            using(var full=new System.Drawing.Bitmap(w,hgt)) {
                using(var g=System.Drawing.Graphics.FromImage(full)) {
                    IntPtr dc=g.GetHdc();
                    bool ok=PrintWindow(h,dc,2);
                    g.ReleaseHdc(dc);
                    if(!ok) return null;
                }
                var crop=new System.Drawing.Rectangle(frame.Left-rect.Left,frame.Top-rect.Top,frame.Right-frame.Left,frame.Bottom-frame.Top);
                crop.Intersect(new System.Drawing.Rectangle(0,0,w,hgt));
                string path=ShotFile();
                using(var part=full.Clone(crop,full.PixelFormat)) part.Save(path,System.Drawing.Imaging.ImageFormat.Png);
                return path;
            }
        } catch(Exception ex) { RecordError("snímek okna",ex);return null; }
    }

    // Dimmed screen (the one with the mouse), drag a rectangle, Esc = cancel. done(null) when cancelled.
    void PickRegion(Action<string> done) {
        var screen=Forms.Screen.FromPoint(Forms.Cursor.Position);
        var canvas=new Canvas { Background=new SolidColorBrush(Color.FromArgb(70,0,0,0)),Cursor=Cursors.Cross };
        var box=new Rectangle { Stroke=Brushes.Plum,StrokeThickness=2,Fill=new SolidColorBrush(Color.FromArgb(40,255,255,255)),Visibility=Visibility.Collapsed };
        canvas.Children.Add(box);
        canvas.Children.Add(new TextBlock { Text=T("Táhni výřez pro Clauda · Esc = zrušit"),Foreground=Brushes.White,FontSize=16,Margin=new Thickness(16,12,0,0) });
        var overlay=new Window { WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=null,Topmost=true,ShowInTaskbar=false,
            ResizeMode=ResizeMode.NoResize,Content=canvas,WindowStartupLocation=WindowStartupLocation.Manual };
        var scale=HwndSource.FromHwnd(new WindowInteropHelper(overlay).EnsureHandle()).CompositionTarget.TransformFromDevice;
        overlay.Left=screen.Bounds.Left*scale.M11;overlay.Top=screen.Bounds.Top*scale.M22;
        overlay.Width=screen.Bounds.Width*scale.M11;overlay.Height=screen.Bounds.Height*scale.M22;
        Point start=new Point();bool dragging=false,finished=false,taken=false;
        Action<string> finish=delegate(string path) { if(finished) return;finished=true;done(path); };
        canvas.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e) { start=e.GetPosition(canvas);dragging=true;canvas.CaptureMouse(); };
        canvas.MouseMove+=delegate(object s,MouseEventArgs e) {
            if(!dragging) return;
            var p=e.GetPosition(canvas);
            Canvas.SetLeft(box,Math.Min(p.X,start.X));Canvas.SetTop(box,Math.Min(p.Y,start.Y));
            box.Width=Math.Abs(p.X-start.X);box.Height=Math.Abs(p.Y-start.Y);box.Visibility=Visibility.Visible;
        };
        canvas.MouseLeftButtonUp+=delegate(object s,MouseButtonEventArgs e) {
            if(!dragging) return;
            dragging=false;taken=true;canvas.ReleaseMouseCapture();
            var a=canvas.PointToScreen(start);var b=canvas.PointToScreen(e.GetPosition(canvas));
            var r=new System.Drawing.Rectangle((int)Math.Min(a.X,b.X),(int)Math.Min(a.Y,b.Y),(int)Math.Abs(a.X-b.X),(int)Math.Abs(a.Y-b.Y));
            overlay.Close();
            if(r.Width<8 || r.Height<8) { finish(null);return; }
            // Wait until the dimmed overlay is really gone from the screen before copying it.
            var later=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(250) };
            later.Tick+=delegate {
                later.Stop();
                try {
                    string path=ShotFile();
                    using(var bmp=new System.Drawing.Bitmap(r.Width,r.Height))
                    using(var g=System.Drawing.Graphics.FromImage(bmp)) {
                        g.CopyFromScreen(r.Location,System.Drawing.Point.Empty,r.Size);
                        bmp.Save(path,System.Drawing.Imaging.ImageFormat.Png);
                    }
                    finish(path);
                } catch(Exception ex) { RecordError("snímek výřezu",ex);finish(null); }
            };
            later.Start();
        };
        overlay.KeyDown+=delegate(object s,KeyEventArgs e) { if(e.Key==Key.Escape) { overlay.Close(); } };
        overlay.Closed+=delegate { if(!taken) finish(null); };
        overlay.Show();overlay.Activate();
    }
}
