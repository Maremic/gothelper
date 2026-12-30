using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Folder for new pictures (%LOCALAPPDATA%\Gothelper\obrazky): The user drops a PNG from ChatGPT there under the name
// from ANIMACE.md and Abyssa restarts herself to use it. It survives new versions (the program folder changes with each one).
// ChatGPT often returns a white or painted checkerboard background instead of transparency; CleanArt removes
// the light, grey background connected to the image border, so the picture can be used as it is.
partial class Abyssa {
    static readonly string ArtDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","obrazky");
    FileSystemWatcher artWatcher;
    DispatcherTimer artReload;

    // A picture from the art folder wins over the one shipped next to Abyssa.exe.
    // Vybraný skin (Skins.cs) má přednost před vším.
    static string ArtPath(string folder,string name) {
        string skin=SkinArtPath(name);
        if(skin!=null) return skin;
        string own=Path.Combine(ArtDir,name);
        return File.Exists(own)?own:Path.Combine(folder,name);
    }
    // Póza ze skinu se navíc vloží do rámu Abyssiných póz (Skins.cs SkinPoseFrame), ať má stejnou velikost a místo.
    static BitmapSource LoadArt(string path) { return SkinPoseFrame(path,LoadArtRaw(path)); }
    static BitmapSource LoadArtRaw(string path) {
        var clean=LoadArtPlain(path);
        return File.Exists(path) && InSkinFolder(path)?TintArt(clean,path):clean;   // obrázek postavy v barvě postavy (SkinTint.cs)
    }
    // Obrázek v původních barvách; úvodní dotazník (Dotaznik.cs) z něj dělá náhled v barvě, která ještě není zvolená.
    static BitmapSource LoadArtPlain(string path) {
        // Chybí-li obrázek (veřejné sestavení bez prémiové grafiky Abyssy, LICENSE-ART.md, nebo technická verze bez postavy),
        // vrátí se prázdný průhledný rám pózy: funkce se neukáže, ale program nespadne.
        if(!File.Exists(path)) return BlankArt(310,349);
        var image=new BitmapImage();
        image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.UriSource=new Uri(path);image.EndInit();
        return CleanArt(image);
    }
    // Prázdný průhledný obrázek (náhrada za chybějící soubor).
    static BitmapSource BlankArt(int w,int h) {
        var blank=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,new byte[w*h*4],w*4);blank.Freeze();return blank;
    }
    // Obrázek dodaný vedle programu, nebo prázdný, když v tomhle sestavení není (prémiová grafika jen v oficiálním).
    static BitmapSource ShippedArt(string path,int w,int h) {
        if(!File.Exists(path)) return BlankArt(w,h);
        try { return new BitmapImage(new Uri(path)); }
        catch(IOException) { return BlankArt(w,h); } catch(NotSupportedException) { return BlankArt(w,h); }
    }
    // Fully opaque picture: flood-fill the light low-saturation background from the border (white, or ChatGPT's fake
    // checkerboard) and make it transparent. A dark outline stops the fill, so pale skin inside the figure stays.
    static BitmapSource CleanArt(BitmapSource source) {
        var pixels=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        int w=pixels.PixelWidth,h=pixels.PixelHeight,stride=w*4;
        var data=new byte[stride*h];pixels.CopyPixels(data,stride,0);
        Func<int,int,bool> opaque=(x,y) => data[(y*w+x)*4+3]==255;
        if(!(opaque(0,0) && opaque(w-1,0) && opaque(0,h-1) && opaque(w-1,h-1))) return source;
        Func<int,bool> backdrop=i => {
            int b=data[i],g=data[i+1],r=data[i+2];
            return data[i+3]>0 && Math.Min(r,Math.Min(g,b))>=170 && Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b))<=24;
        };
        var seen=new bool[w*h];
        var queue=new Queue<int>();
        for(int x=0;x<w;x++) { queue.Enqueue(x);queue.Enqueue((h-1)*w+x); }
        for(int y=0;y<h;y++) { queue.Enqueue(y*w);queue.Enqueue(y*w+w-1); }
        int cleared=0;
        while(queue.Count>0) {
            int p=queue.Dequeue();
            if(seen[p]) continue;
            seen[p]=true;
            if(!backdrop(p*4)) continue;
            data[p*4+3]=0;cleared++;
            int x=p%w,y=p/w;
            if(x>0) queue.Enqueue(p-1); if(x<w-1) queue.Enqueue(p+1);
            if(y>0) queue.Enqueue(p-w); if(y<h-1) queue.Enqueue(p+w);
        }
        if(cleared==0) return source;
        // Soften the light fringe left by anti-aliasing against the removed background.
        for(int p=0;p<w*h;p++) {
            if(data[p*4+3]==0 || !backdrop(p*4)) continue;
            int x=p%w,y=p/w;
            bool edge=(x>0 && data[(p-1)*4+3]==0) || (x<w-1 && data[(p+1)*4+3]==0) || (y>0 && data[(p-w)*4+3]==0) || (y<h-1 && data[(p+w)*4+3]==0);
            if(edge) data[p*4+3]=0;
        }
        var clean=BitmapSource.Create(w,h,source.DpiX,source.DpiY,PixelFormats.Bgra32,null,data,stride);
        clean.Freeze();
        return clean;
    }
    // Big pictures (ChatGPT exports ~1024 px) are scaled down smoothly; small pixel art stays crisp.
    static void ArtScaling(UIElement image,BitmapSource source) {
        RenderOptions.SetBitmapScalingMode(image,source.PixelWidth>600?BitmapScalingMode.HighQuality:BitmapScalingMode.NearestNeighbor);
    }
    void WatchArt() {
        try {
            Directory.CreateDirectory(ArtDir);
            artReload=new DispatcherTimer { Interval=TimeSpan.FromSeconds(4) };
            artReload.Tick+=delegate { artReload.Stop();RestartForArt(); };
            artWatcher=new FileSystemWatcher(ArtDir,"*.png") { NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size };
            FileSystemEventHandler changed=delegate { Application.Current.Dispatcher.BeginInvoke(new Action(delegate { artReload.Stop();artReload.Start(); })); };
            artWatcher.Created+=changed;artWatcher.Changed+=changed;artWatcher.Deleted+=changed;
            artWatcher.Renamed+=delegate { Application.Current.Dispatcher.BeginInvoke(new Action(delegate { artReload.Stop();artReload.Start(); })); };
            artWatcher.EnableRaisingEvents=true;
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {}
    }
    // New picture in the folder or another skin: start a fresh Abyssa (pictures are read at start). The new one asks this
    // one to quit itself (Scene.cs TakeOver), so nothing has to wait here. Dřív přes powershell.exe podle jména: když Abyssu
    // spustil proces bez systémové cesty v PATH (7. 12. 2026 instalace z WSL), PowerShell se nenašel a přepnutí postavy
    // zpátky na Abyssu jen hlásilo „restartuj mě“. Teď se spouští přímo vlastní .exe plnou cestou.
    void RestartForArt() {
        if(dragging || pressed) { artReload.Start();return; }
        string exe=Process.GetCurrentProcess().MainModule.FileName;
        try {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe) });
        } catch(System.ComponentModel.Win32Exception) { Say("Mám nové obrázky – restartuj mě, ať je načtu."); }
    }
    void OpenArtFolder() {
        try { Directory.CreateDirectory(ArtDir);Process.Start("explorer.exe","\""+ArtDir+"\""); }
        catch(IOException) {} catch(System.ComponentModel.Win32Exception) {}
    }
}
