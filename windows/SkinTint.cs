using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;

// Barva postavy a oken: JEDINÉ místo, kde se barva volí (uživatel 28. 12. 2026: „kostlivec ať umí měnit barvy jako Abyssa
// a můžou být na jednom místě“; první verze 8. 12.: „ideálně nastavitelná barva z pickeru a do toho se zabarví i postava“).
// Vzhled → Barva postavy a oken: předvolba nebo „Vlastní…“ (standardní výběr barvy Windows). Platí pro vybranou postavu,
// každá si pamatuje svou: %LOCALAPPDATA%\Gothelper\barva-postavy.txt (řádek „<id skinu> = #RRGGBB“, Abyssa má klíč „abyssa“),
// technická verze tech-barva.txt (Tech.cs). Po volbě se Abyssa restartuje, barvy se zapékají do oken a obrázků při jejich vzniku.
//  • Rozhraní: všechny barvy postavy (pult, karty, svitky, rámečky – Tones.cs) dostanou zvolený odstín; světlost a sytost
//    zůstanou, takže čitelnost se nezmění. Barvy s významem (riziko, stav session, srážka, priorita, diff) zůstávají.
//    Vlastní barvy z barvy.txt mají přednost a nemění se.
//  • Obrázky postavy (pózy, karty, rámečky, pult): přebarví se jen pixely kostýmu, které popisuje skin.txt:
//      odstin-oblasti = 17 14 0.28 0.6; 80 32 0.2 0.9
//          každá oblast (oděv; mech; plamen…) = střed odstínu ve stupních (0 = červená, 120 = zelená, 240 = modrá),
//          ± kolik stupňů k ní ještě patří, od jaké sytosti a do jaké světlosti (0–1). Co do žádné nespadne (kosti, kůže, kov), zůstane.
//      odstin-oblasti.finished = …   jiné oblasti pro jeden obrázek (platí i pro finished-2, finished-3)
//      odstin-posileni = 1.4         násobek sytosti; hnědá kůže je málo sytá a nová barva by na ní nebyla vidět (výchozí 1)
//    Starší zápis jedné oblasti: odstin = 345, odstin-rozsah = 25, odstin-sytost = 0.3. Skin bez obojího přebarví jen rozhraní.
//  • Předvolby = barvy technické verze (Tech.cs techAccents), ať jsou v celé Abysse stejné.
//  • Abyssa má navíc Černozelenou (původní) a Černofialovou (ručně vyladěná dvojice barev v Tones.cs); jiná barva ji přebarví
//    přes Violet() (Status.cs), jen do zvoleného odstínu.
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
    static string TintKey { get { return CurrentLook.Key; } }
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

    // Oblast obrázku, která se barví (viz hlavička): střed odstínu ± rozsah, sytost od MinSat, světlost do MaxLight.
    internal struct TintArea { internal double Center,Range,MinSat,MaxLight; }
    static double SkinNumber(Dictionary<string,string> info,string key,double fallback) {
        double v;
        return double.TryParse(SkinValue(info,key,""),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v)?v:fallback;
    }
    // „17 14 0.28 0.6; 80 32 0.2 0.9“ → oblasti; řádek s překlepem se přeskočí, obrázek se kvůli němu nesmí rozbít.
    static List<TintArea> ParseAreas(string text) {
        var areas=new List<TintArea>();
        foreach(string part in text.Split(';')) {
            var n=new List<double>();
            foreach(string word in part.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries)) {
                double v;
                if(double.TryParse(word,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v)) n.Add(v);
            }
            if(n.Count==4) areas.Add(new TintArea { Center=n[0],Range=n[1],MinSat=n[2],MaxLight=n[3] });
        }
        return areas;
    }
    static List<TintArea> TintAreas(string path,Dictionary<string,string> info) {
        string stem=System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(path),@"-\d+$","");
        var areas=ParseAreas(SkinValue(info,"odstin-oblasti."+stem,SkinValue(info,"odstin-oblasti","")));
        double center=SkinNumber(info,"odstin",double.NaN);
        if(areas.Count==0 && !double.IsNaN(center))
            areas.Add(new TintArea { Center=center,Range=SkinNumber(info,"odstin-rozsah",25),MinSat=SkinNumber(info,"odstin-sytost",.3),MaxLight=.96 });
        return areas;
    }
    // Obrázek postavy: pixely kostýmu dostanou zvolený odstín (světlost zůstane). Volá LoadArtRaw jen pro obrázky ze složky skinu.
    static BitmapSource TintArt(BitmapSource source,string path) { return TintArt(source,path,skinInfo,SkinTint); }
    static BitmapSource TintArt(BitmapSource source,string path,Dictionary<string,string> info,Color? tint) {
        if(tint==null) return source;
        var areas=TintAreas(path,info);
        if(areas.Count==0) return source;
        double th,ts,tl;ToHsl(tint.Value,out th,out ts,out tl);
        return RecolorAreas(source,areas,th,SkinNumber(info,"odstin-posileni",1)*(ts<.15?ts/.15:1));
    }
    // Jedna oblast; používá i Violet() pro Abyssu a tests/TintCheck.cs.
    static BitmapSource RecolorHue(BitmapSource source,double center,double range,double minSat,double target,double satScale) {
        return RecolorAreas(source,new List<TintArea> { new TintArea { Center=center,Range=range,MinSat=minSat,MaxLight=.96 } },target,satScale);
    }
    // Čistá funkce: pixely, které patří do některé oblasti → odstín target, sytost × satScale; ostatní beze změny.
    static BitmapSource RecolorAreas(BitmapSource source,List<TintArea> areas,double target,double satScale) {
        var src=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        int stride=src.PixelWidth*4;
        var px=new byte[stride*src.PixelHeight];
        src.CopyPixels(px,stride,0);
        bool changed=false;
        for(int i=0;i<px.Length;i+=4) {
            if(px[i+3]==0) continue;
            double h,s,l;ToHsl(Color.FromRgb(px[i+2],px[i+1],px[i]),out h,out s,out l);
            if(l<.04 || !areas.Any(a => s>=a.MinSat && l<=a.MaxLight && Math.Abs(((h-a.Center)%360+540)%360-180)<=a.Range)) continue;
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

    // Volby barvy (název, hodnota): u Abyssy Černozelená a Černofialová (její ručně vyladěné palety), u jiné postavy Původní;
    // pak předvolby. Technická verze nemá co „původního“ ukázat, má jen předvolby.
    static List<KeyValuePair<string,string>> TintChoices(SkinLook look) {
        var list=new List<KeyValuePair<string,string>>();
        if(!look.Foreign) { list.Add(new KeyValuePair<string,string>("Černozelená (původní)","")); list.Add(new KeyValuePair<string,string>("Černofialová","violet")); }
        else if(!look.Tech) list.Add(new KeyValuePair<string,string>("Původní (podle postavy)",""));
        foreach(var pair in techAccents) list.Add(new KeyValuePair<string,string>(pair.Value.Title,pair.Value.Line));
        return list;
    }
    // Aktuální volba: "" původní, "violet" černofialová, "#RRGGBB" barva.
    static string TintCurrent() { return TintCurrent(CurrentLook); }
    static string TintCurrent(SkinLook look) {
        if(look.Tech) {
            if(TechMode) return TechColors.Line;
            string saved=ReadSmall(techAccentPath) ?? SkinValue(look.Info,"akcent","krvava");
            return techAccents.ContainsKey(saved)?techAccents[saved].Line:CustomAccent(saved)?saved:techAccents["krvava"].Line;
        }
        string hex;
        if(ReadTints().TryGetValue(look.Key,out hex)) return hex;
        return !look.Foreign && ReadSmall(palettePath)=="violet"?"violet":"";
    }
    // Uloží volbu a restartuje Abyssu (barvy se zapékají do oken a obrázků). choice jako TintCurrent.
    void ApplyTintChoice(string choice) { if(SaveTint(CurrentLook,choice)) RestartForArt(); }
    // Jen uloží barvu dané postavy; false = nešlo zapsat.
    static bool SaveTint(SkinLook look,string choice) {
        if(look.Tech) {
            string id=techAccents.Where(p => p.Value.Line.Equals(choice,StringComparison.OrdinalIgnoreCase)).Select(p => p.Key).FirstOrDefault();
            return SaveSmall(techAccentPath,id ?? choice);
        }
        if(!look.Foreign) SaveSmall(palettePath,choice=="violet"?"violet":"green");
        var map=ReadTints();
        if(choice.StartsWith("#")) map[look.Key]=choice;else map.Remove(look.Key);
        return SaveSmall(skinTintPath,string.Join(Environment.NewLine,
            new[]{"# Barva postavy (Vzhled → Barva postavy a oken): <id skinu> = #RRGGBB"}.Concat(map.Select(p => p.Key+" = "+p.Value)))+Environment.NewLine);
    }
    static bool SaveSmall(string path,string text) {
        try { Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,text);return true; }
        catch(IOException) { return false; } catch(UnauthorizedAccessException) { return false; }
    }
    // Standardní výběr barvy Windows; null = zrušeno.
    static string AskColor(string now) {
        using(var dialog=new Forms.ColorDialog { FullOpen=true,AnyColor=true }) {
            var start=ParseTone(now);   // „violet“ je i název barvy, výběr pak začne na fialové
            if(start!=null) dialog.Color=System.Drawing.Color.FromArgb(start.Value.R,start.Value.G,start.Value.B);
            return dialog.ShowDialog()!=Forms.DialogResult.OK?null:
                "#"+dialog.Color.R.ToString("X2")+dialog.Color.G.ToString("X2")+dialog.Color.B.ToString("X2");
        }
    }
    void PickCustomTint() { string picked=AskColor(TintCurrent());if(picked!=null) ApplyTintChoice(picked); }

    // Vzhled → Barva postavy a oken (i pro technickou verzi).
    Forms.ToolStripMenuItem TintMenu() {
        var menu=new Forms.ToolStripMenuItem("Barva postavy a oken") { ToolTipText="Obarví postavu, rámečky, svitky i pult. Každá postava si pamatuje svou barvu." };
        string current=TintCurrent();
        bool known=false;
        foreach(var choice in TintChoices(CurrentLook)) {
            string value=choice.Value;
            var item=new Forms.ToolStripMenuItem(choice.Key) { Checked=current.Equals(value,StringComparison.OrdinalIgnoreCase),
                Image=value.StartsWith("#")?Swatch(value):null };
            known|=item.Checked;
            item.Click+=delegate { if(!item.Checked) ApplyTintChoice(value); };
            menu.DropDownItems.Add(item);
        }
        menu.DropDownItems.Add(new Forms.ToolStripSeparator());
        menu.DropDownItems.Add(new Forms.ToolStripMenuItem("Vlastní…",known?null:Swatch(current),delegate { PickCustomTint(); }) { Checked=!known });
        menu.DropDownItems.Add("Vlastní odstíny (barvy.txt)…",null,delegate { OpenTonesFile(); });
        return menu;
    }
    static System.Drawing.Image Swatch(string hex) {
        var c=ParseTone(hex) ?? Colors.Gray;
        var bmp=new System.Drawing.Bitmap(14,14);
        using(var g=System.Drawing.Graphics.FromImage(bmp)) g.Clear(System.Drawing.Color.FromArgb(c.R,c.G,c.B));
        return bmp;
    }
}
