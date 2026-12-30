using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;

// Skiny = jiná postava místo Abyssy (rozhodnutí 4. 12. 2026: kolegové se nejvíc ptali po reskinech; rytíř se ráno modlí
// místo kafe a místo klíče ukazuje mečem; pózy se smějí opakovat). Plán: docs/plan-reskiny.md.
//
// Jak to funguje (bez programátora):
//  • Skin je složka skins\<id>\ vedle programu nebo v %LOCALAPPDATA%\Gothelper\obrazky\skins\<id>\ (vlastní obrázky
//    v obrazky\ mají přednost). Obrázky se jmenují stejně jako u Abyssy (working.png, morning.png, claude-waiting.png …,
//    seznam v ANIMACE.md); abyssa.png = postava v klidu.
//  • V téže složce volitelně popis skin.txt, řádky „klíč = hodnota“, # = poznámka:
//      nazev = Rytíř                         jméno v nabídce
//      autor = … / licence = CC BY 4.0 (…)   volitelné, jen pro lidi (původ obrázků, ASSETS.md); kód je nečte,
//                                            neznámé klíče se prostě uloží a nic nedělají
//      nahradnik = idle.png                  póza pro všechno, co skin nemá (jinak se vezme Abyssina)
//      morning = kneel.png, kneel-2.png      slot = soubor(y); víc souborů = při startu se vybere náhodně jeden
//      prebarvovat = ne                      ano = obrázky jdou přebarvit jako Abyssa (zelená→fialová)
//      meritko = 3                           pixel art: zvětšit všechny pózy stejně (3×), jinak každá vyplní rám
//      barva.ramecek-terminalu = #3A4A6B     barvy jako v barvy.txt (Tones.cs); barvy.txt má i tak přednost
//      hlaska.napij-se = Doplň čutoru.|…     hlášky oddělené |
//      odstin-oblasti = 17 14 0.28 0.6; …    které odstíny obarví Vzhled → Barva postavy a oken (SkinTint.cs)
//      jmeno = Rubrica | Rubriky | … (7 pádů), jmeno-privl, rod = z/m   jméno postavy v hláškách (Names.cs)
//  • Vybraný skin je v %LOCALAPPDATA%\Gothelper\vybrany-skin.txt (id složky; prázdné = Abyssa). Přepíná se v nabídce
//    Vzhled → Postava; Abyssa se pak restartuje, aby načetla nové obrázky. Abyssa sama je prémiová grafika jen
//    v oficiálním sestavení: bez abyssa.png vedle programu se vezme první dodaný skin (FirstSkin, LICENSE-ART.md).
//  • Nabízí se jen Abyssa, kostlivec a technická verze (uživatel 28. 12. 2026: „nejlepší skin je Abyssa, další bych zamkl,
//    nechme kostlivce“). Ostatní dodané postavy jsou v nabídce vidět se zámkem a nejdou zvolit. Kdo některou už má, tomu
//    zůstane. Vlastní skiny z obrazky\skins\ se nezamykají nikdy. Jiný výběr: %LOCALAPPDATA%\Gothelper\skiny.txt,
//    řádek „nabizet = kostlivec, technicka, rytir“ (id složek), „nabizet = vse“ odemkne všechny.
//  • Cizí postava nemá Abyssino oko, chapadla ani vape: kód, který je kreslí přes obrázek, se u ní vypne (SkinForeign).
partial class Abyssa {
    static readonly string skinChoicePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","vybrany-skin.txt");
    static readonly string skinOfferPath=Path.Combine(Path.GetDirectoryName(skinChoicePath),"skiny.txt");
    const string SkinOffer="kostlivec, technicka";   // výchozí nabídka, první z nich naběhne tam, kde Abyssa není
    static string skinId="";
    static List<string> skinDirs=new List<string>();
    static Dictionary<string,string> skinInfo=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    static readonly Random skinDice=new Random();
    static readonly HashSet<string> skinPosePaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource,object> framedArt=new System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource,object>();
    static readonly Dictionary<string,string> skinPicked=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);

    // Je vybraný jiný skin než Abyssa.
    static bool SkinActive { get { return skinDirs.Count>0; } }
    // Cizí postava: obrázky se nepřebarvují a Abyssiny kreslené doplňky (oko, ohýbání chapadel, vape) jsou vypnuté.
    static bool SkinForeign { get { return SkinActive && !SkinValue("prebarvovat","ne").StartsWith("a",StringComparison.OrdinalIgnoreCase); } }

    // Pózy postavy: když je skin nemá, vezme se jeho náhradník (aby se nemíchal rytíř s Abyssou).
    static bool IsPoseSlot(string stem) {
        return stem=="abyssa" || stem=="working" || stem=="held" || stem=="jump" || stem=="corrupt" || stem.StartsWith("claude-") ||
            stem=="morning" || stem=="night" || stem.StartsWith("tired-") || stem.StartsWith("knit-") || stem=="deliver" || stem=="dizzy";
    }
    // Obrázky, které patří jen Abysse (klobouk, chobotnička, láhev, vape): u cizí postavy bez vlastního se funkce vypne.
    static bool TechDecor(string stem) {
        return AbyssaOnly(stem) || stem=="session-scroll" || stem=="terminal-corner" || stem.StartsWith("gauge-") ||
            stem.StartsWith("knit-") || stem=="curios" || stem=="shelf";
    }
    static bool AbyssaOnly(string stem) {
        return stem=="peek-hat" || stem=="handoff-bottle" || stem=="handoff-octopus" || stem=="vape";
    }

    static void LoadSkin(string appFolder) {
        skinDirs=new List<string>();skinInfo=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);skinPicked.Clear();
        try { skinId=File.Exists(skinChoicePath)?File.ReadAllText(skinChoicePath).Trim():""; }
        catch(IOException) { skinId=""; } catch(UnauthorizedAccessException) { skinId=""; }
        if(skinId.IndexOfAny(Path.GetInvalidFileNameChars())>=0) skinId="";
        // Bez Abyssy (veřejné sestavení) nesmí zůstat vybraná ona ani skin, který tu není (třeba prémiový z dřívějška).
        if(!AbyssaShipped(appFolder) && !SkinExists(appFolder,skinId)) skinId=FirstSkin(appFolder)??"";
        if(skinId.Length==0) return;
        skinDirs=SkinFolders(appFolder,skinId);
        skinInfo=ReadSkinInfo(skinDirs);
    }
    static List<string> SkinFolders(string appFolder,string id) {
        return id.Length==0?new List<string>():SkinRoots(appFolder).Select(root => Path.Combine(root,id)).Where(Directory.Exists).ToList();
    }
    // Popis: vlastní (obrazky) přepíše dodaný – čte se pozpátku, aby první složka vyhrála.
    static Dictionary<string,string> ReadSkinInfo(List<string> dirs) {
        var info=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(string dir in Enumerable.Reverse(dirs)) {
            string file=Path.Combine(dir,"skin.txt");
            if(!File.Exists(file)) continue;
            try {
                foreach(string raw in File.ReadAllLines(file)) {
                    string line=raw.Trim();int eq=line.IndexOf('=');
                    if(line.Length==0 || line.StartsWith("#") || eq<1) continue;
                    info[line.Substring(0,eq).Trim()]=line.Substring(eq+1).Trim();
                }
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
        return info;
    }
    // Popis jedné postavy, ať jde ukázat i ta, která zrovna není vybraná (úvodní dotazník, Dotaznik.cs). Id "" = Abyssa.
    internal sealed class SkinLook {
        internal string Id="",Title="Abyssa";
        internal List<string> Dirs=new List<string>();
        internal Dictionary<string,string> Info=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        internal string Key { get { return Dirs.Count>0?Id:"abyssa"; } }   // klíč v barva-postavy.txt
        internal bool Tech { get { return Dirs.Count>0 && SkinValue(Info,"bez-postavy","ne").StartsWith("a",StringComparison.OrdinalIgnoreCase); } }
        internal bool Foreign { get { return Dirs.Count>0 && !SkinValue(Info,"prebarvovat","ne").StartsWith("a",StringComparison.OrdinalIgnoreCase); } }
    }
    static SkinLook CurrentLook { get { return new SkinLook { Id=skinId,Dirs=skinDirs,Info=skinInfo }; } }
    static SkinLook LookOf(string appFolder,string id,string title) {
        var dirs=SkinFolders(appFolder,id);
        return new SkinLook { Id=id,Title=title,Dirs=dirs,Info=ReadSkinInfo(dirs) };
    }
    // Abyssa (výchozí postava) je prémiová grafika jen v oficiálním sestavení (LICENSE-ART.md, ASSETS.md). Ve veřejném
    // sestavení ze zdrojáků abyssa.png vedle programu chybí – pak se místo ní vezme první nabízený skin
    // (kostlivec) a v nabídce Vzhled → Postava se Abyssa nenabízí.
    static bool AbyssaShipped(string appFolder) { return File.Exists(Path.Combine(appFolder,"abyssa.png")); }
    static bool SkinExists(string appFolder,string id) {
        return id.Length>0 && SkinRoots(appFolder).Any(root => Directory.Exists(Path.Combine(root,id)));
    }
    static List<string> OfferedSkins() {
        return SettingTextIn(skinOfferPath,"nabizet",SkinOffer).Split(',').Select(s => s.Trim()).Where(s => s.Length>0).ToList();
    }
    // Zamčená = dodaná s programem, ale mimo nabídku.
    static bool SkinLocked(string id) {
        var offered=OfferedSkins();
        return !offered.Contains(id,StringComparer.OrdinalIgnoreCase) && !offered.Contains("vse",StringComparer.OrdinalIgnoreCase) &&
            !Directory.Exists(Path.Combine(ArtDir,"skins",id));
    }
    // První skin s názvem (řádek „nazev“ ve skin.txt; balíčky easter eggů bez názvu se přeskočí), nabízené mají přednost; nebo null.
    static string FirstSkin(string appFolder) {
        var ids=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string root in SkinRoots(appFolder)) {
            if(!Directory.Exists(root)) continue;
            foreach(string dir in Directory.GetDirectories(root)) {
                try {
                    string info=Path.Combine(dir,"skin.txt");
                    if(File.Exists(info) && File.ReadAllLines(info).Any(l => l.Trim().StartsWith("nazev",StringComparison.OrdinalIgnoreCase) && l.Contains("=")))
                        ids.Add(Path.GetFileName(dir));
                } catch(IOException) {} catch(UnauthorizedAccessException) {}
            }
        }
        return OfferedSkins().FirstOrDefault(ids.Contains) ?? ids.FirstOrDefault(id => !SkinLocked(id)) ?? ids.FirstOrDefault();
    }
    // Kořeny se skiny: vlastní obrázky první, pak dodané s programem.
    static IEnumerable<string> SkinRoots(string appFolder) {
        yield return Path.Combine(ArtDir,"skins");
        yield return Path.Combine(appFolder,"skins");
        yield return Path.GetFullPath(Path.Combine(appFolder,"..","skins"));
    }
    static string SkinValue(string key,string fallback) { return SkinValue(skinInfo,key,fallback); }
    static string SkinValue(Dictionary<string,string> info,string key,string fallback) {
        string v;
        return info.TryGetValue(key,out v) && v.Length>0?v:fallback;
    }
    // Soubor ve složkách skinu (vlastní obrázky první).
    static string SkinFileNamed(string file) {
        foreach(string dir in skinDirs) { string p=Path.Combine(dir,file.Trim());if(File.Exists(p)) return p; }
        return null;
    }
    // Obrázek skinu pro daný název (např. "morning.png"), nebo null = skin ho nemá.
    static string SkinFile(string name) {
        if(!SkinActive) return null;
        string picked;
        if(skinPicked.TryGetValue(name,out picked)) return picked;
        string stem=Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
        string found=null,listed;
        if(skinInfo.TryGetValue(stem,out listed)) {
            var options=listed.Split(',').Select(SkinFileNamed).Where(p => p!=null).ToList();
            if(options.Count>0) found=options[skinDice.Next(options.Count)];
        }
        if(found==null) found=SkinFileNamed(name);
        if(found==null && IsPoseSlot(stem)) {
            string spare;
            if(skinInfo.TryGetValue("nahradnik",out spare)) found=SkinFileNamed(spare);
            if(found==null && stem!="abyssa") found=SkinFile("abyssa.png");
        }
        if(found!=null && IsPoseSlot(stem) && stem!="abyssa") skinPosePaths.Add(found);
        return skinPicked[name]=found;
    }
    // Cesta k obrázku pro skin: obrázek skinu, u cizí postavy prázdná cesta pro Abyssiny doplňky (funkce se vypne), jinak null.
    static string SkinArtPath(string name) {
        // Technická verze: kreslené doplňky (svitek, rohy terminálu, láhev, klobouk, lucerna, kabinet) se nenačtou → kód
        // použije svůj nakreslený tvar z linek, nebo funkci vynechá. Pózy postavy se načtou, ale nikdy se neukážou.
        if(TechMode && TechDecor(Path.GetFileNameWithoutExtension(name).ToLowerInvariant()))
            return Path.Combine(ArtDir,"skins",skinId,"(bez obrazku) "+name);
        string own=SkinFile(name);
        if(own!=null) return own;
        if(SkinForeign && AbyssaOnly(Path.GetFileNameWithoutExtension(name).ToLowerInvariant()))
            return Path.Combine(ArtDir,"skins",skinId,"(chybi) "+name);
        return null;
    }
    // Hlášky skinu (hlaska.<klíč> = a|b|c), jinak výchozí.
    static string[] SkinLines(string key,string[] fallback) {
        string v;
        if(!skinInfo.TryGetValue("hlaska."+key,out v)) return fallback;
        var lines=v.Split('|').Select(s => s.Trim()).Where(s => s.Length>0).ToArray();
        return lines.Length>0?lines:fallback;
    }
    // Barva ze skinu (barva.<klíč>), formát jako v barvy.txt: „#RRGGBB“ nebo „#zelená / #fialová“.
    static string[] SkinTone(string key) {
        string v;
        if(!skinInfo.TryGetValue("barva."+key,out v)) return null;
        var values=v.Split('/').Select(s => s.Trim()).Where(s => s.Length>0).Take(2).ToArray();
        return values.Length>0 && values.All(s => ParseTone(s)!=null)?values:null;
    }

    // Postava v klidu ze skinu, vložená do rámu Abyssy (427 × 480, nohy dole uprostřed), ať sedí okno, stín i úchyt.
    static BitmapSource SkinIdle(string abyssaPath) {
        string file=SkinFile("abyssa.png");
        if(file==null) return ShippedArt(abyssaPath,427,480);
        try { return FitFrame(TrimPose(LoadArtRaw(file)),427,480); }
        catch(IOException) { return ShippedArt(abyssaPath,427,480); } catch(NotSupportedException) { return ShippedArt(abyssaPath,427,480); }
    }
    // Pózy postavy (pracuje, čte, ráno…) mají u Abyssy rám 310 × 349 a kód s tím počítá (zobrazení, popisek, odznak).
    // Obrázek ze skinu může mít jakýkoli rozměr – tady se ořízne a vloží do stejného rámu, nohy dole uprostřed.
    static BitmapSource SkinPoseFrame(string path,BitmapSource art) {
        if(!skinPosePaths.Contains(path)) return art;
        var framed=FitFrame(TrimPose(art),310,349);
        framedArt.Add(framed,true);
        return framed;
    }
    // Pevný násobek zvětšení pixel artu ze skin.txt (meritko = 3), 0 = vyplnit rám.
    static int SkinScale { get { int k;return SkinActive && int.TryParse(SkinValue("meritko",""),out k) && k>0?k:0; } }
    static bool IsFramed(BitmapSource art) { object mark;return art!=null && framedArt.TryGetValue(art,out mark); }
    // Obrázek do rámu w × h: zachová poměr, spodní okraj na spodku rámu, vodorovně uprostřed. Malý pixel art zvětší ostře.
    // Pixel art se zvětšuje jen celým násobkem (2×, 3×…), jinak by pixely vyšly různě velké a postava rozmazaná/kostrbatá.
    // skin.txt „meritko = 3“: všechny pózy stejným násobkem, ať je klečící rytíř menší než stojící (bez toho by každá
    // póza vyplnila celý rám); póza, která se nevejde, se zmenší na největší násobek, který se vejde.
    static BitmapSource FitFrame(BitmapSource art,int w,int h) {
        double k=Math.Min(w*.92/art.PixelWidth,h*.96/art.PixelHeight);
        // Násobek je dán pro rám póz (310 px); postava v klidu má rám 427 px a okno ji zmenší víc → úměrně větší násobek.
        double scale=Math.Floor(SkinScale*w/310.0);
        if(scale>0 && scale<=k) k=scale;
        else if(k>=2) k=Math.Floor(k);
        double dw=art.PixelWidth*k,dh=art.PixelHeight*k;
        var visual=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual,k>=2?BitmapScalingMode.NearestNeighbor:BitmapScalingMode.HighQuality);
        using(var dc=visual.RenderOpen()) dc.DrawImage(art,new Rect((w-dw)/2,h-dh,dw,dh));
        var result=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        result.Render(visual);result.Freeze();
        return result;
    }

    // Všechny nalezené skiny: id složky → název ze skin.txt (bez názvu zůstane id).
    static SortedDictionary<string,string> SkinTitles(string appFolder) {
        var ids=new SortedDictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(string root in SkinRoots(appFolder)) {
            if(!Directory.Exists(root)) continue;
            foreach(string dir in Directory.GetDirectories(root)) {
                string id=Path.GetFileName(dir);
                if(ids.ContainsKey(id) || (!Directory.GetFiles(dir,"*.png").Any() && !File.Exists(Path.Combine(dir,"skin.txt")))) continue;
                string name=id;
                try {
                    string info=Path.Combine(dir,"skin.txt");
                    if(File.Exists(info)) foreach(string l in File.ReadAllLines(info))
                        if(l.Trim().StartsWith("nazev",StringComparison.OrdinalIgnoreCase) && l.Contains("=")) name=l.Substring(l.IndexOf('=')+1).Trim();
                } catch(IOException) {} catch(UnauthorizedAccessException) {}
                ids[id]=name;
            }
        }
        return ids;
    }
    // Vzhled → Postava: Abyssa + všechny nalezené skiny; výběr se uloží a Abyssa se restartuje.
    Forms.ToolStripMenuItem SkinMenu(string appFolder) {
        var menu=new Forms.ToolStripMenuItem("Postava (skin)");
        var ids=SkinTitles(appFolder);
        Action<string,string> add=delegate(string id,string title) {
            var item=new Forms.ToolStripMenuItem(title) { Checked=id.Equals(skinId,StringComparison.OrdinalIgnoreCase) };
            item.Click+=delegate {
                if(item.Checked) return;
                if(!SaveSmall(skinChoicePath,id)) return;
                Say(id.Length==0?"Vracím se. Hned jsem zpátky.":"Převlékám se za: "+title+"…");
                RestartForArt();
            };
            menu.DropDownItems.Add(item);
        };
        if(AbyssaShipped(appFolder)) add("","Abyssa");
        foreach(var pair in ids) if(pair.Key.Equals(skinId,StringComparison.OrdinalIgnoreCase) || !SkinLocked(pair.Key)) add(pair.Key,pair.Value);
        // Zamčené dole a zašedlé. Balíčky bez názvu (jen obrázky k easter eggům) tu nemají co dělat.
        foreach(var pair in ids) if(!pair.Key.Equals(skinId,StringComparison.OrdinalIgnoreCase) && SkinLocked(pair.Key) && pair.Key!=pair.Value)
            menu.DropDownItems.Add(new Forms.ToolStripMenuItem("🔒 "+pair.Value) { Enabled=false,ToolTipText="Tahle postava je zatím zamčená" });
        menu.DropDownItems.Add(new Forms.ToolStripSeparator());
        menu.DropDownItems.Add("Složka se skiny…",null,delegate {
            try { string dir=Path.Combine(ArtDir,"skins");Directory.CreateDirectory(dir);System.Diagnostics.Process.Start("explorer.exe","\""+dir+"\""); }
            catch(IOException) {} catch(System.ComponentModel.Win32Exception) {}
        });
        return menu;
    }
}
