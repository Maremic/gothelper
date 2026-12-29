using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

// peek-hat.png: when Abyssa has no window to sit on (no work window, Claude not running), only her hat and eyes
// peek from behind the bottom edge of the main screen, so you know she is still there. It rises when you point at it;
// a click calls her out and opens the pult. Turned off by the file vykukovani-vypnout in %LOCALAPPDATA%\Gothelper.
// In the „schovaná“ mode (Tuck.cs) the hat is where she waits even with work windows: a click calls her out,
// right click opens the menu; vykukovani-vypnout does not hide it there, otherwise nothing would be left to click.
// The hat can be dragged along the bottom edge (also onto another monitor); the place is kept in klobouk-pozice.txt
// as "monitor|vzdálenost od pravého okraje". It follows the colour of Abyssa (černofialová = Violet()).
partial class Abyssa {
    Window peekHat;
    System.Windows.Controls.Image peekHatImage;
    bool peekOff;
    TranslateTransform peekRise;
    bool peekWanted;
    BitmapSource peekGreen,peekViolet;
    bool peekShownViolet;
    // Drag along the bottom edge: press, move more than a few pixels = drag; release without moving = click.
    bool hatDown,hatDragged;
    Point hatGrab;
    double hatFromRight=300;
    string hatScreen;
    readonly string hatPlacePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","klobouk-pozice.txt");
    void LoadPeekHat(string folder) {
        if(TechMode) { LoadTechDock();return; }
        string path=ArtPath(folder,"peek-hat.png");
        if(!File.Exists(path)) return;
        peekOff=File.Exists(Path.Combine(Path.GetDirectoryName(memory),"vykukovani-vypnout"));
        BitmapSource art;
        try { art=LoadArt(path); } catch(Exception) { return; }
        peekGreen=art;
        LoadHatPlace();
        var image=new Image { Source=art,Width=160,Height=90,Cursor=System.Windows.Input.Cursors.Hand };
        peekHatImage=image;UpdateHatTip();
        ArtScaling(image,art);
        peekRise=new TranslateTransform(0,24);image.RenderTransform=peekRise;
        var stage=HatStage(image);
        stage.Children.Add(HatWait());   // přesýpací hodiny, když se session ukončuje nebo převádí (Transit.cs)
        peekHat=Layer(stage);peekHat.Width=160;peekHat.Height=90;
        stage.MouseEnter+=delegate { Rise(0); };
        stage.MouseLeave+=delegate { Rise(24); };
        BindHatDrag(stage);
    }
    // Klikací plocha klobouku. Úplně průhledná místa okna Windows propouštějí do okna pod ním a klobouk se po najetí zvedne, takže
    // mu dolní část pod myší ujela a klik fungoval jen úplně nahoře. Proto má pod obrázkem pevnou, skoro neviditelnou plochu
    // (krytí 1 z 255): platí v obou polohách a rohy okna nechává volné. Test: tests/klobouk_check.py.
    static Canvas HatStage(Image image) {
        var stage=new Canvas { Width=160,Height=90,ClipToBounds=true,Cursor=System.Windows.Input.Cursors.Hand };
        var hit=new Border { Width=136,Height=62,Background=new SolidColorBrush(Color.FromArgb(1,0,0,0)) };
        Canvas.SetLeft(hit,12);Canvas.SetTop(hit,28);
        stage.Children.Add(hit);stage.Children.Add(image);
        return stage;
    }
    void LoadHatPlace() {
        try {
            var saved=File.Exists(hatPlacePath)?File.ReadAllText(hatPlacePath).Trim().Split('|'):new string[0];
            double fromRight;
            if(saved.Length==2 && double.TryParse(saved[1],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out fromRight)) { hatScreen=saved[0];hatFromRight=fromRight; }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    // Tažení po spodním okraji, klik a pravý klik – společné pro klobouk i dok technické verze (Tech.cs).
    void BindHatDrag(FrameworkElement image) {
        image.MouseLeftButtonDown+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e) {
            hatDown=true;hatDragged=false;hatGrab=e.GetPosition(image);image.CaptureMouse();e.Handled=true;
        };
        image.MouseMove+=delegate(object sender,System.Windows.Input.MouseEventArgs e) {
            if(!hatDown) return;
            var at=e.GetPosition(image);
            if(!hatDragged && Math.Abs(at.X-hatGrab.X)+Math.Abs(at.Y-hatGrab.Y)<6) return;
            hatDragged=true;
            var mouse=System.Windows.Forms.Cursor.Position;
            var screen=System.Windows.Forms.Screen.FromPoint(mouse);
            var scale=HatScale();
            hatScreen=screen.DeviceName;
            hatFromRight=screen.WorkingArea.Right*scale.M11-(mouse.X*scale.M11-hatGrab.X);
            PlaceHat();
        };
        image.MouseLeftButtonUp+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e) {
            if(!hatDown) return;
            hatDown=false;image.ReleaseMouseCapture();e.Handled=true;
            if(!hatDragged) { HatClicked();return; }
            try { File.WriteAllText(hatPlacePath,hatScreen+"|"+hatFromRight.ToString("0",System.Globalization.CultureInfo.InvariantCulture)); }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
        };
        // Capture taken away mid-drag (Alt+Tab, another window grabbed the mouse): stop dragging where it is.
        image.LostMouseCapture+=delegate { hatDown=false; };
        image.MouseRightButtonUp+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e) { e.Handled=true;HatMenu(); };
    }
    void Rise(double to) {
        if(CalmMotion) { peekRise.BeginAnimation(TranslateTransform.YProperty,null);peekRise.Y=to;return; }
        peekRise.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(to,TimeSpan.FromSeconds(.35)) { EasingFunction=new SineEase() });
    }
    // Called every frame: shown only while she is hidden because there is nothing to sit on.
    void PeekHatFrame(bool wanted) {
        if(peekOff && !Tucked) wanted=false;
        if(peekHat==null) return;
        if(peekHatImage!=null && peekShownViolet!=violetVisit) {
            peekShownViolet=violetVisit;
            if(violetVisit && peekViolet==null) peekViolet=Violet(peekGreen);
            peekHatImage.Source=violetVisit?peekViolet:peekGreen;
        }
        if(wanted==peekWanted) return;
        peekWanted=wanted;
        if(!wanted) { hatDown=false;peekHat.Hide();return; }
        peekHat.Show();
        PlaceHat();
        if(peekRise!=null && CalmMotion) Rise(24);
        else if(peekRise!=null) peekRise.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(90,24,TimeSpan.FromSeconds(1.2)) { EasingFunction=new SineEase() });
    }
    Matrix HatScale() {
        var handle=new System.Windows.Interop.WindowInteropHelper(peekHat).EnsureHandle();
        return System.Windows.Interop.HwndSource.FromHwnd(handle).CompositionTarget.TransformFromDevice;
    }
    // Bottom edge of the remembered monitor (main one if it is no longer connected), kept fully on that screen.
    void PlaceHat() {
        var screen=System.Windows.Forms.Screen.PrimaryScreen;
        foreach(var s in System.Windows.Forms.Screen.AllScreens) if(s.DeviceName==hatScreen) screen=s;
        var area=screen.WorkingArea;
        var scale=HatScale();
        double right=area.Right*scale.M11,left=area.Left*scale.M11;
        double x=Math.Max(left,Math.Min(right-peekHat.Width,right-hatFromRight));
        Place(peekHat,x,area.Bottom*scale.M22-peekHat.Height);
    }
}
