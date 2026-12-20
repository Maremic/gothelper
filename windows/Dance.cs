using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Abyssa {
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEndpoints {
        [PreserveSig] int EnumAudioEndpoints(int flow,uint mask,out IntPtr items);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow,int role,out IEndpoint endpoint);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEndpoint {
        [PreserveSig] int Activate(ref Guid iid,uint context,IntPtr args,[MarshalAs(UnmanagedType.IUnknown)] out object value);
    }
    [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPeak { [PreserveSig] int GetPeakValue(out float peak); }

    IPeak meter;
    double nextDevice,lastLoud=-10,average,kick,lastBeat=-10,period=.56,heavyUntil=-10;
    bool systemDance;
    readonly Image[] dancers=new Image[2];
    readonly RotateTransform danceLean=new RotateTransform();
    readonly TranslateTransform danceHop=new TranslateTransform();
    void LoadDance(Grid body,string folder) {
        // Skin: vlastní dance.png (2 snímky vedle sebe), jinak tančí postava v klidu (obě poloviny stejné).
        string own=SkinActive?SkinFileNamed("dance.png"):null;
        BitmapSource sheet=own!=null?LoadArt(own):SkinForeign?Twice(SkinIdle(Path.Combine(folder,"abyssa.png"))):ShippedArt(Path.Combine(folder,"dance.png"),620,349);
        int cell=sheet.PixelWidth/2;
        var motion=new TransformGroup();motion.Children.Add(danceLean);motion.Children.Add(danceHop);
        // Hit-testable: while dancing the figure is hidden, so these sprites are what she is dragged and right-clicked by.
        for(int i=0;i<2;i++) {
            dancers[i]=new Image {Source=TrimPose(new CroppedBitmap(sheet,new Int32Rect(cell*i,0,cell,sheet.PixelHeight))),
                Visibility=Visibility.Collapsed,RenderTransformOrigin=new Point(.50,.83),RenderTransform=motion};
            body.Children.Add(dancers[i]);
        }
        Application.Current.Exit+=delegate { ReleaseMeter(); };
    }
    // Dva stejné snímky vedle sebe (tanec postavy, která nemá vlastní list).
    static BitmapSource Twice(BitmapSource art) {
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()) { dc.DrawImage(art,new Rect(0,0,art.PixelWidth,art.PixelHeight));dc.DrawImage(art,new Rect(art.PixelWidth,0,art.PixelWidth,art.PixelHeight)); }
        var both=new RenderTargetBitmap(art.PixelWidth*2,art.PixelHeight,96,96,PixelFormats.Pbgra32);both.Render(visual);both.Freeze();
        return both;
    }
    void ReleaseMeter() { if(meter!=null) { Marshal.ReleaseComObject(meter);meter=null; } }
    double OutputPeak() {
        if(Now>=nextDevice) {
            nextDevice=Now+8;
            ReleaseMeter();
            IEndpoints devices=null;IEndpoint device=null;
            try {
                devices=(IEndpoints)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
                if(devices.GetDefaultAudioEndpoint(0,1,out device)==0) {
                    object obj;Guid iid=typeof(IPeak).GUID;
                    if(device.Activate(ref iid,23,IntPtr.Zero,out obj)==0) meter=(IPeak)obj;
                }
            } catch(COMException) {} finally {
                if(device!=null) Marshal.ReleaseComObject(device);
                if(devices!=null) Marshal.ReleaseComObject(devices);
            }
        }
        float value;
        if(meter!=null && meter.GetPeakValue(out value)==0) return value;
        return 0;
    }
    bool DanceLevel(out double level) {
        level=0;
        if(music && Now-musicSample<.8 && musicLevel>=0) level=musicLevel;
        else if(systemDance) level=OutputPeak();
        else if(music && Now-musicSample<.8) level=.085; // Soft sway if the stream has no readable analyser.
        if(level>.025) lastLoud=Now;
        return Now-lastLoud<.5;
    }
    void ClearDance() {
        foreach(var image in dancers) if(image.Visibility!=Visibility.Collapsed) image.Visibility=Visibility.Collapsed;
    }
    void Dance(double level) {
        double attack=level-average;
        if(attack>.055 && Now-lastBeat>.19) {
            double gap=Now-lastBeat;
            if(gap>.26 && gap<1.2) period=.58*period+.42*gap;
            if((level>.48 && attack>.14) || (gap<.49 && level>.24)) heavyUntil=Now+1.6;
            lastBeat=Now;kick=Math.Min(1,attack*3.4);
        }
        average+=.065*(level-average);kick*=.89;
        bool metal=Now<heavyUntil;
        double phase=(Now-lastBeat)*Math.PI*2/period;
        double wave=Math.Cos(phase);
        danceLean.Angle=metal?9*wave+10*kick:7*Math.Sin(phase*.5);
        danceHop.X=metal?2*Math.Sin(phase):5*Math.Sin(phase*.5);
        danceHop.Y=metal?-4*(1+wave)-7*kick:-2*(1+wave);
        ShowPart(dancers[0],!metal);ShowPart(dancers[1],metal);
        ShowPart(upper,false);ShowPart(tip,false);eye.Rest();
    }
    CheckBox SavedSwitch(string text,string file,bool fallback,Action<bool> apply) {
        string path=Path.Combine(Path.GetDirectoryName(memory),file);
        bool enabled=fallback;
        try { if(File.Exists(path)) enabled=File.ReadAllText(path)=="on"; } catch(IOException) {} catch(UnauthorizedAccessException) {}
        var box=new CheckBox { Content=text,IsChecked=enabled,Margin=new Thickness(0,4,0,2),Foreground=dashboard.Foreground };
        apply(enabled);
        box.Click+=delegate {
            bool value=box.IsChecked==true;apply(value);
            try { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path,value?"on":"off"); }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
        };
        return box;
    }
}