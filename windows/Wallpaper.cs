using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

// Tapety postav (uživatel 8. 12. 2026: „bylo by fajn zaškrtnout u postavy měnit s ní i pozadí, single obrázek můžem použít na
// pozadí pultu, když nic nečeká“; „technická fáze může mít velké oko, jako má jinde, jako symbol“). Obrázky dodal chat ve vlně 3.
//
// Kde jsou tapety: složka wallpapers\<id postavy>\ (abyssa, rytir, nekromant…) vedle programu (app\wallpapers, v repu
// wallpapers\) nebo vlastní v %LOCALAPPDATA%\Gothelper\obrazky\wallpapers\<id>\ (mají přednost):
//    single.jpg  1920 × 1080  jeden monitor (a pozadí pultu)
//    dual.jpg    3840 × 1080  dva monitory vedle sebe (Windows ji roztáhne přes oba = styl „Rozložit“)
//
// B5 – Vzhled → „S postavou měnit i tapetu plochy“ (výchozí vypnuto, zapnuto = soubor tapeta-s-postavou.txt):
//  • Při startu Abyssy (a tím i po přepnutí postavy, které Abyssu restartuje) nastaví tapetu postavy: dva a víc monitorů
//    = dual.jpg přes všechny, jinak single.jpg. Když už tapeta je nastavená, nedělá nic.
//  • Než poprvé tapetu změní, zapamatuje si tvou původní (tapeta-puvodni.txt: cesta, styl, dlaždice). Odškrtnutí ji vrátí.
//    Postava bez tapety a technická verze vrátí také původní.
//  • Prezentace (střídání tapet ve Windows) se tím přepne na jeden obrázek; odškrtnutí vrátí jen poslední obrázek, ne
//    prezentaci – tu pak zapni znovu v Nastavení Windows.
// B6 – pozadí pultu, když nic nečeká (Vzhled → „Pozadí pultu, když nic nečeká“, výchozí zapnuto, vypnuto = soubor
//    pult-bez-pozadi): single.jpg postavy ztlumený do barev pultu, nahoře do ztracena, ať jde číst nadpis; technická verze
//    místo obrázku velké oko (stejný znak jako v doku, Tech.cs TechSigil) v barvě technické verze. Jakmile něco čeká, pozadí
//    zmizí (Pult.cs PultFrame → PultBackdropShow).
partial class Abyssa {
    static readonly string wallpaperOnPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","tapeta-s-postavou.txt");
    static readonly string wallpaperBackupPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","tapeta-puvodni.txt");
    static readonly string pultBackdropOffPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-bez-pozadi");
    static string wallpaperAppFolder="";

    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool SystemParametersInfo(uint action,uint param,string value,uint flags);
    const uint SpiSetDeskWallpaper=0x14,SpifUpdateIniFile=1,SpifSendChange=2;

    // Složka s tapetami postavy, které je teď vidět (Abyssa = „abyssa“).
    static string WallpaperFile(string name) {
        string id=SkinActive?skinId:"abyssa";
        foreach(string root in new[]{ Path.Combine(ArtDir,"wallpapers"),Path.Combine(wallpaperAppFolder,"wallpapers"),
                                      Path.GetFullPath(Path.Combine(wallpaperAppFolder,"..","wallpapers")) }) {
            string p=Path.Combine(root,id,name);
            if(File.Exists(p)) return p;
        }
        return null;
    }

    // Volá Scene.cs při startu (po LoadSkin).
    void StartWallpaper(string appFolder) {
        wallpaperAppFolder=appFolder;
        if(!File.Exists(wallpaperOnPath)) return;
        System.Threading.Tasks.Task.Run(() => ApplyWallpaper());
    }

    // Nastaví tapetu postavy; bez tapety (nebo technická verze) vrátí původní. Vrací text pro hlášku.
    static string ApplyWallpaper() {
        bool many=Forms.Screen.AllScreens.Length>1;
        string file=TechMode?null:(many?WallpaperFile("dual.jpg"):null) ?? WallpaperFile("single.jpg");
        if(file==null) return RestoreWallpaper(false)?"Tahle postava tapetu nemá – vrátila jsem tvou původní.":"Tahle postava tapetu nemá.";
        // Dvojitá přes oba monitory = „Rozložit“ (22), jedna = „Vyplnit“ (10).
        string style=file.EndsWith("dual.jpg",StringComparison.OrdinalIgnoreCase)?"22":"10";
        try {
            using(var key=Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop",true)) {
                if(key==null) return "Tapetu nejde nastavit (chybí nastavení plochy).";
                string now=key.GetValue("Wallpaper","") as string ?? "";
                if(now.Equals(file,StringComparison.OrdinalIgnoreCase) && (key.GetValue("WallpaperStyle","") as string)==style) return "Tapeta už je nastavená.";
                // Původní tapetu si zapamatovat jen jednou a jen když není naše (jinak by se „původní“ stala tapeta postavy).
                if(!File.Exists(wallpaperBackupPath) && !IsOurWallpaper(now)) {
                    Directory.CreateDirectory(Path.GetDirectoryName(wallpaperBackupPath));
                    File.WriteAllLines(wallpaperBackupPath,new[]{ now,key.GetValue("WallpaperStyle","10") as string ?? "10",key.GetValue("TileWallpaper","0") as string ?? "0" });
                }
                key.SetValue("WallpaperStyle",style);key.SetValue("TileWallpaper","0");
            }
            SystemParametersInfo(SpiSetDeskWallpaper,0,file,SpifUpdateIniFile|SpifSendChange);
            return "Tapeta postavy nastavená.";
        } catch(IOException) { return "Tapetu se nepovedlo nastavit."; }
        catch(UnauthorizedAccessException) { return "Tapetu se nepovedlo nastavit (bez oprávnění)."; }
        catch(System.Security.SecurityException) { return "Tapetu se nepovedlo nastavit (bez oprávnění)."; }
    }
    static bool IsOurWallpaper(string path) {
        return path.IndexOf(@"\wallpapers\",StringComparison.OrdinalIgnoreCase)>=0 &&
            (path.EndsWith("single.jpg",StringComparison.OrdinalIgnoreCase) || path.EndsWith("dual.jpg",StringComparison.OrdinalIgnoreCase));
    }
    // Vrátí zapamatovanou původní tapetu; forget = zapomenout ji (při odškrtnutí). Vrací, jestli bylo co vracet.
    static bool RestoreWallpaper(bool forget) {
        try {
            if(!File.Exists(wallpaperBackupPath)) return false;
            var v=File.ReadAllLines(wallpaperBackupPath);
            if(v.Length<3) return false;
            using(var key=Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop",true)) {
                if(key!=null) { key.SetValue("WallpaperStyle",v[1]);key.SetValue("TileWallpaper",v[2]); }
            }
            SystemParametersInfo(SpiSetDeskWallpaper,0,v[0],SpifUpdateIniFile|SpifSendChange);
            if(forget) File.Delete(wallpaperBackupPath);
            return true;
        } catch(IOException) { return false; }
        catch(UnauthorizedAccessException) { return false; }
        catch(System.Security.SecurityException) { return false; }
    }

    // Dvě položky do Vzhledu (Menu.cs je zařadí za Barvu postavy).
    Forms.ToolStripItem[] WallpaperMenu() {
        var wall=new Forms.ToolStripMenuItem("S postavou měnit i tapetu plochy") { Checked=File.Exists(wallpaperOnPath),
            ToolTipText="Tapeta podle postavy (dva monitory = jedna přes oba). Odškrtnutí vrátí tvou původní tapetu." };
        wall.Click+=delegate {
            bool on=!wall.Checked;
            try { if(on) { Directory.CreateDirectory(Path.GetDirectoryName(wallpaperOnPath));File.WriteAllText(wallpaperOnPath,"ano"); } else File.Delete(wallpaperOnPath); }
            catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
            wall.Checked=on;
            System.Threading.Tasks.Task.Run(() => {
                string said=on?ApplyWallpaper():(RestoreWallpaper(true)?"Vrátila jsem tvou původní tapetu.":"Tapetu nechávám, jak je.");
                Application.Current.Dispatcher.BeginInvoke(new Action(delegate { Say(said); }));
            });
        };
        var back=new Forms.ToolStripMenuItem("Pozadí pultu, když nic nečeká") { Checked=!File.Exists(pultBackdropOffPath),
            ToolTipText="Prázdný pult ukáže ztlumený obrázek postavy (technická verze velké oko); jakmile něco čeká, zmizí." };
        back.Click+=delegate {
            bool on=!back.Checked;
            try { if(on) File.Delete(pultBackdropOffPath);else { Directory.CreateDirectory(Path.GetDirectoryName(pultBackdropOffPath));File.WriteAllText(pultBackdropOffPath,"1"); } }
            catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
            back.Checked=on;
            if(pultBackdrop!=null) { pultBackdropShown=null;PultBackdropShow(pultEmpty!=null && pultEmpty.Visibility==Visibility.Visible); }
        };
        return new Forms.ToolStripItem[]{ wall,back };
    }

    // ---- B6: pozadí prázdného pultu ----
    Grid pultBackdrop;
    bool? pultBackdropShown;

    // Vrstva pod obsahem pultu (PultLook.cs DressPult ji vloží do rámu jako první, nebere kliky).
    UIElement BuildPultBackdrop() {
        pultBackdrop=new Grid { IsHitTestVisible=false,Opacity=0,ClipToBounds=true };
        if(TechMode) {
            var line=Tone("tech-linka");
            var eye=TechSigil(360,line);
            var box=new Viewbox { Child=eye,Stretch=Stretch.Uniform,Margin=new Thickness(60,90,60,90),Opacity=.16,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center };
            if(!TechQuiet) box.Effect=new DropShadowEffect { Color=ColorOf(line),BlurRadius=24,ShadowDepth=0,Opacity=.9 };
            pultBackdrop.Children.Add(box);
            return pultBackdrop;
        }
        string file=WallpaperFile("single.jpg");
        if(file==null) return pultBackdrop;
        try {
            var bmp=new BitmapImage();
            bmp.BeginInit();bmp.UriSource=new Uri(file);bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.DecodePixelWidth=1280;bmp.EndInit();bmp.Freeze();
            // Postavy na tapetách leží vpravo → obrázek zarovnat doprava, ať je vidět i v úzkém pultu.
            pultBackdrop.Children.Add(new Border { Opacity=.42,Background=new ImageBrush(bmp) { Stretch=Stretch.UniformToFill,AlignmentX=AlignmentX.Right,AlignmentY=AlignmentY.Center } });
            // Nahoře do barvy pultu (nadpis a „Nikdo na tebe nečeká“ zůstanou čitelné), dole jen lehce.
            var paper=PultPaper.Color;
            pultBackdrop.Children.Add(new Border { Background=new LinearGradientBrush(new GradientStopCollection {
                new GradientStop(paper,0),new GradientStop(Color.FromArgb(0xB0,paper.R,paper.G,paper.B),.3),
                new GradientStop(Color.FromArgb(0x30,paper.R,paper.G,paper.B),.75),new GradientStop(Color.FromArgb(0x60,paper.R,paper.G,paper.B),1) },90) });
        } catch(IOException) {} catch(NotSupportedException) {} catch(UriFormatException) {}
        return pultBackdrop;
    }

    // PultFrame každou sekundu: pozadí jen u prázdného pultu, přechod půl sekundy.
    void PultBackdropShow(bool empty) {
        if(pultBackdrop==null) return;
        bool want=empty && !File.Exists(pultBackdropOffPath) && pultBackdrop.Children.Count>0;
        if(pultBackdropShown==want) return;
        pultBackdropShown=want;
        pultBackdrop.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(want?1:0,TimeSpan.FromMilliseconds(want?900:250)));
    }
}
