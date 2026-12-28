using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;

// Barva postavy (uživatel 8. 12. 2026: „nekromantka by mohla být do své rudé … ideálně nastavitelná barva z pickeru a do toho
// se zabarví i postava“). Vzhled → Barva postavy: předvolba nebo „Vlastní…“ (standardní výběr barvy Windows); volba platí
// pro vybranou postavu, uloží se do %LOCALAPPDATA%\Gothelper\barva-postavy.txt (řádek „<id skinu> = #RRGGBB“) a Abyssa se
// restartuje (barvy se zapékají do oken a obrázků při jejich vzniku – stejně jako u barvy technické verze).
//  • Rozhraní: všechny barvy postavy (pult, karty, svitky, rámečky – Tones.cs) dostanou zvolený odstín; světlost a sytost
//    zůstanou, takže čitelnost se nezmění. Barvy s významem (riziko, stav session, srážka, priorita, diff) zůstávají.
//    Vlastní barvy z barvy.txt mají přednost a nemění se.
//  • Postava a její obrázky (pózy, karty, rámečky, ramena, pult): přebarví se jen pixely v odstínu kostýmu ze skin.txt
//      odstin = 345            střed odstínu kostýmu ve stupních (0 = červená, 120 = zelená, 240 = modrá)
//      odstin-rozsah = 25      ± kolik stupňů ještě patří ke kostýmu (výchozí 25)
//      odstin-sytost = 0.3     od jaké sytosti (0–1); kůže, vlasy, kosti a kov mají nízkou a zůstanou (výchozí 0.3)
//    Skin bez „odstin“ (kostlivec: kosti i kůže mají stejný hnědý odstín) přebarví jen rozhraní.
//  • Předvolby = barvy technické verze (Tech.cs techAccents), ať jsou v celé Abysse stejné.
// Abyssa (8. 12. 2026, uživatel: „v nastavení kletby a mlhy máme pořád na výběr jen dvě barvy“): stejný výběr i pro ni –
// Černozelená (původní), Černofialová (ručně vyladěná dvojice barev v Tones.cs) nebo libovolná barva; ta Abyssu přebarví
// přes Violet() (Status.cs) stejně jako dřív fialová, jen do zvoleného odstínu. Klíč v barva-postavy.txt je „abyssa“.
// Technická verze má dál vlastní volbu (Tech.cs).
partial class Abyssa {
    static readonly string skinTintPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","barva-postavy.txt");
    static readonly string[] TintKeep={"riziko-","stav-","srazka","priorita-","zmeny-","ruka-kost"};
    static bool skinTintRead;
    static Color? skinTint;

    // Zvolená barva aktuální postavy, nebo null = původní barvy skinu (i pro Abyssu a technickou verzi).
    static Color? SkinTint {
        get {
            if(!skinTintRead) {
                skinTintRead=true;
                string hex;
                if(!TechMode && ReadTints().TryGetValue(TintKey,out hex)) skinTint=ParseTone(hex);
            }
            return skinTint;
        }
    }
    static string TintKey { get { return SkinActive?skinId:"abyssa"; } }
    static readonly string palettePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","palette.txt");
    static Dictionary<string,string> ReadTints() {
        var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        try {
            if(File.Exists(skinTintPath))
                foreach(string line in File.ReadAllLines(skinTintPath)) {
                    int eq=line.IndexOf('=');
                    if(eq>0 && !line.TrimStart().StartsWith("#")) map[line.Substring(0,eq).Trim()]=line.Substring(eq+1).Trim();
                }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return map;
    }

    // Barva rozhraní v odstínu postavy (Tone() volá pro barvy ze skinu a výchozí, ne pro barvy.txt ani technickou verzi).
    static string TintTone(string key,string hex) {
        var tint=SkinTint;
        if(tint==null || TintKeep.Any(k => key.StartsWith(k,StringComparison.Ordinal))) return hex;
        var c=ParseTone(hex);
        if(c==null) return hex;
        double h,s,l;ToHsl(c.Value,out h,out s,out l);
        double th,ts,tl;ToHsl(tint.Value,out th,out ts,out tl);
        // Šedá volba (kostěná, ocelová) barvy rozhraní ztlumí, jinak jen odstín.
        var shifted=FromHsl(th,ts<.15?s*ts/.15:s,l,c.Value.A);
        return "#"+shifted.A.ToString("X2")+shifted.R.ToString("X2")+shifted.G.ToString("X2")+shifted.B.ToString("X2");
    }

    // Obrázek postavy: pixely v odstínu kostýmu dostanou zvolený odstín (sytost a světlost zůstanou). Volá LoadArtRaw
    // jen pro obrázky ze složky skinu.
    static BitmapSource TintArt(BitmapSource source) {
        var tint=SkinTint;
        double center;
        if(tint==null || !double.TryParse(SkinValue("odstin",""),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out center))
            return source;
        double range=25,minSat=.3;
        double.TryParse(SkinValue("odstin-rozsah","25"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out range);
        double.TryParse(SkinValue("odstin-sytost","0.3"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out minSat);
        double th,ts,tl;ToHsl(tint.Value,out th,out ts,out tl);
        return RecolorHue(source,center,range,minSat,th,ts<.15?ts/.15:1);
    }
    // Čistá funkce (testuje tests/TintCheck.cs): pixely s odstínem center ± range a sytostí ≥ minSat → odstín target,
    // sytost × satScale; ostatní beze změny.
    static BitmapSource RecolorHue(BitmapSource source,double center,double range,double minSat,double target,double satScale) {
        var src=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        int stride=src.PixelWidth*4;
        var px=new byte[stride*src.PixelHeight];
        src.CopyPixels(px,stride,0);
        bool changed=false;
        for(int i=0;i<px.Length;i+=4) {
            if(px[i+3]==0) continue;
            double h,s,l;ToHsl(Color.FromRgb(px[i+2],px[i+1],px[i]),out h,out s,out l);
            double gap=Math.Abs(((h-center)%360+540)%360-180);
            if(s<minSat || gap>range || l<.04 || l>.96) continue;
            var c=FromHsl(target,Math.Min(1,s*satScale),l,255);
            px[i]=c.B;px[i+1]=c.G;px[i+2]=c.R;changed=true;
        }
        if(!changed) return source;
        var result=BitmapSource.Create(src.PixelWidth,src.PixelHeight,source.DpiX,source.DpiY,PixelFormats.Bgra32,null,px,stride);
        result.Freeze();
        return result;
    }
    static bool InSkinFolder(string path) {
        return path!=null && skinDirs.Any(d => path.StartsWith(d,StringComparison.OrdinalIgnoreCase));
    }

    static void ToHsl(Color c,out double h,out double s,out double l) {
        double r=c.R/255.0,g=c.G/255.0,b=c.B/255.0,max=Math.Max(r,Math.Max(g,b)),min=Math.Min(r,Math.Min(g,b)),d=max-min;
        l=(max+min)/2;
        if(d<1e-9) { h=0;s=0;return; }
        s=l>.5?d/(2-max-min):d/(max+min);
        h=max==r?(g-b)/d+(g<b?6:0):max==g?(b-r)/d+2:(r-g)/d+4;
        h*=60;
    }
    static Color FromHsl(double h,double s,double l,byte a) {
        Func<double,double,double,double> part=(p,q,t) => {
            if(t<0) t+=1;if(t>1) t-=1;
            return t<1/6.0?p+(q-p)*6*t:t<.5?q:t<2/3.0?p+(q-p)*(2/3.0-t)*6:p;
        };
        double r,g,b;
        if(s<1e-9) r=g=b=l;
        else {
            double q=l<.5?l*(1+s):l+s-l*s,p=2*l-q,hh=h/360;
            r=part(p,q,hh+1/3.0);g=part(p,q,hh);b=part(p,q,hh-1/3.0);
        }
        return Color.FromArgb(a,(byte)Math.Round(r*255),(byte)Math.Round(g*255),(byte)Math.Round(b*255));
    }

    // Volby barvy: u Abyssy Černozelená a Černofialová (její ručně vyladěné palety), u postavy Původní; pak předvolby
    // (barvy technické verze) a Vlastní…. Seznam pro menu Vzhled → Barva postavy (TintMenu).
    static List<KeyValuePair<string,string>> TintChoices() {
        var list=new List<KeyValuePair<string,string>>();
        if(SkinForeign) list.Add(new KeyValuePair<string,string>("Původní (podle postavy)",""));
        else { list.Add(new KeyValuePair<string,string>("Černozelená (původní)","")); list.Add(new KeyValuePair<string,string>("Černofialová","violet")); }
        foreach(var pair in techAccents) list.Add(new KeyValuePair<string,string>(pair.Value.Title,pair.Value.Line));
        return list;
    }
    // Aktuální volba: "" původní, "violet" černofialová, "#RRGGBB" barva.
    static string TintCurrent() {
        string hex;
        if(ReadTints().TryGetValue(TintKey,out hex)) return hex;
        return !SkinForeign && ReadSmall(palettePath)=="violet"?"violet":"";
    }
    // Uloží volbu a restartuje Abyssu (barvy se zapékají do oken a obrázků). choice jako TintCurrent.
    void ApplyTintChoice(string choice) {
        if(!SkinForeign) {
            try { Directory.CreateDirectory(Path.GetDirectoryName(palettePath));File.WriteAllText(palettePath,choice=="violet"?"violet":"green"); }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
        SaveTint(choice.StartsWith("#")?choice:null);
    }
    void PickCustomTint() {
        using(var dialog=new Forms.ColorDialog { FullOpen=true,AnyColor=true }) {
            if(SkinTint!=null) dialog.Color=System.Drawing.Color.FromArgb(SkinTint.Value.R,SkinTint.Value.G,SkinTint.Value.B);
            if(dialog.ShowDialog()==Forms.DialogResult.OK)
                ApplyTintChoice("#"+dialog.Color.R.ToString("X2")+dialog.Color.G.ToString("X2")+dialog.Color.B.ToString("X2"));
        }
    }

    // Vzhled → Barva postavy (u Abyssy „Barva Abyssy“). Technická verze má vlastní volbu.
    Forms.ToolStripMenuItem TintMenu() {
        var menu=new Forms.ToolStripMenuItem("Barva postavy");
        if(TechMode) {
            menu.Enabled=false;
            menu.ToolTipText="Technická verze má vlastní volbu Barva technické verze.";
            return menu;
        }
        string current=TintCurrent();
        foreach(var choice in TintChoices()) {
            string value=choice.Value;
            var item=new Forms.ToolStripMenuItem(choice.Key) { Checked=current.Equals(value,StringComparison.OrdinalIgnoreCase),
                Image=value.StartsWith("#")?Swatch(value):null };
            item.Click+=delegate { if(!item.Checked) ApplyTintChoice(value); };
            menu.DropDownItems.Add(item);
        }
        menu.DropDownItems.Add(new Forms.ToolStripSeparator());
        menu.DropDownItems.Add("Vlastní…",null,delegate { PickCustomTint(); });
        return menu;
    }
    static System.Drawing.Image Swatch(string hex) {
        var c=ParseTone(hex) ?? Colors.Gray;
        var bmp=new System.Drawing.Bitmap(14,14);
        using(var g=System.Drawing.Graphics.FromImage(bmp)) g.Clear(System.Drawing.Color.FromArgb(c.R,c.G,c.B));
        return bmp;
    }
    void SaveTint(string hex) {
        var map=ReadTints();
        if(hex==null) map.Remove(TintKey);else map[TintKey]=hex;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(skinTintPath));
            File.WriteAllLines(skinTintPath,new[]{"# Barva postavy (Vzhled → Barva postavy): <id skinu> = #RRGGBB"}.Concat(map.Select(p => p.Key+" = "+p.Value)).ToArray());
        } catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        RestartForArt();
    }
}
