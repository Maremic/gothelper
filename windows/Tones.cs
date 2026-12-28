using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Barvy Abyssy z jednoho místa (uživatel 4. 12. 2026: „potvrzovací Abyssa je zelená, i když by měla mít jinou barvu;
// nic natvrdo, barvy z jednoho místa“). Dřív měla každá karta (otázka/povolení, připomínka, tým, pult) svoje čísla barev
// přímo v kódu a obrázek Abyssy na kartách se nepřebarvoval – při černofialové Abysse proto karta zůstala zelená.
//
// Jak to funguje:
//  • Každá barva má jméno (klíč) a dvě podoby: pro černozelenou a černofialovou Abyssu (Vzhled → Barva postavy a oken, palette.txt).
//    Barvy s významem (riziko, stav session) mají jen jednu podobu – nebezpečí je oranžové v obou paletách.
//  • Přepsat jde kteroukoli barvu bez programátora: soubor %LOCALAPPDATA%\Gothelper\barvy.txt, řádek
//    „klíč = #RRGGBB“ (obě palety) nebo „klíč = #RRGGBB / #RRGGBB“ (zelená / fialová); #AARRGGBB = s průhledností.
//    Řádek začínající # je poznámka. Abyssa soubor čte znovu, jakmile se změní (bez restartu).
//  • Obrázky Abyssy na kartách jdou přes PaletteArt(): při černofialové paletě se přebarví (Violet() ve Status.cs).
//  • Karta povolení bere barvu okraje podle nejhoršího rizika (RiskTone): „⚠“ = oranžový okraj, jinak barva palety.
partial class Abyssa {
    // klíč → { černozelená, černofialová } (jedna hodnota = stejná v obou).
    static readonly Dictionary<string,string[]> toneDefaults=new Dictionary<string,string[]> {
        // Karty u Abyssy (otázka/povolení, tým): okraj bubliny, pozadí bubliny, tlačítka.
        { "karta-okraj",            new[] { "#78A082","#966EAA" } },
        { "karta-bublina",          new[] { "#EB0E1E18","#EB221428" } },
        { "karta-tlacitko",         new[] { "#96284637","#96402C50" } },
        { "karta-tlacitko-slabe",   new[] { "#3C284637","#3C402C50" } },
        { "karta-tlumene",          new[] { "#BECDBE","#C8BED2" } },
        { "karta-zlata",            new[] { "#F0CD78" } },
        // Rizika na kartě povolení (connect.py permission_question: řádky ⚠ / • / ✓) a drobný řádek s příkazem.
        { "riziko-nebezpeci",       new[] { "#FFAA6E" } },
        { "riziko-zmena",           new[] { "#DCD7C8" } },
        { "riziko-cte",             new[] { "#96E1A0" } },
        { "riziko-prikaz",          new[] { "#AFAABE" } },
        // Stav session: jedna barva = jeden stav všude (svitek, pult, velín, plaketa, Nápověda); přiděluje je StateTone a ItemTone níž.
        // Čeká na tebe žlutě, pracuje fialově, hotovo zeleně (a nic jiného), potíž oranžově („riziko-nebezpeci“), čeká na pomocníky
        // tlumeně („pult-tlumene“). Otázka a volba v terminálu jsou pro tebe totéž, proto mají „stav-otazka“ a „stav-ceka“ stejnou hodnotu.
        { "stav-otazka",            new[] { "#F0CD6E" } },
        { "stav-ceka",              new[] { "#F0CD6E" } },
        { "stav-hotovo",            new[] { "#96E1A0" } },
        { "stav-pracuje",           new[] { "#B07CFF" } },   // i svítící rám (PultAlarm.cs); červená by vypadala jako poplach
        // Svitek „zamotaný“ – dvě session zapisují do stejného adresáře (Sessions.cs, Guide.cs Collisions).
        { "srazka",                 new[] { "#FF8C3C" } },
        { "srazka-text",            new[] { "#B4460A" } },
        // Priorita návrhu od session (karta úkolu v pultu).
        { "priorita-vysoka",        new[] { "#FFAA6E" } },
        // Pult (Win+Alt+P) – vlastní tmavé okno.
        { "pult-papir",             new[] { "#1A1320" } },
        { "pult-karta",             new[] { "#281D32" } },
        { "pult-okraj",             new[] { "#765696" } },
        { "pult-tlumene",           new[] { "#AFA5BE" } },
        { "pult-kontext",           new[] { "#D7D0E1" } },
        { "pult-tlacitko",          new[] { "#30243C" } },
        { "pult-tlacitko-silne",    new[] { "#4A3460" } },
        // Pult jako hlavní panel (PultLook.cs, PultTerminal.cs): lišta a nadpisy, hlubší tón rámu, výstup terminálu.
        { "pult-titulek",           new[] { "#C9DDB0","#E2C9F0" } },
        { "pult-hlubina",           new[] { "#100C14" } },
        { "pult-terminal",          new[] { "#0C0A10" } },
        { "pult-terminal-text",     new[] { "#DCD6E6" } },
        { "pult-terminal-ty",       new[] { "#96E1A0","#CDA0FF" } },
        { "pult-terminal-nastroj",  new[] { "#8FB4A0","#A892C8" } },
        { "pult-terminal-vysledek", new[] { "#7E7690" } },
        // Kletba (Haunt.cs) a Abyssina chapadla (i kolem monitoru, EdgeTentacles.cs) – B4: dřív natvrdo v kódu, hodnoty stejné.
        { "kletba-zavoj",           new[] { "#6307251D" } },
        { "kletba-kour",            new[] { "#091814" } },
        { "kletba-mesic",           new[] { "#8FBC8F" } },
        { "kletba-kapka",           new[] { "#1F4439" } },
        { "chapadla-kuze",          new[] { "#2F413A","#3A2F4A" } },
        { "chapadla-kuze-stin",     new[] { "#0B0F13" } },
        { "chapadla-prisavky",      new[] { "#D483998C","#D49A7FA4" } },
        { "chapadla-obrys",         new[] { "#EB0C1114" } },
        { "chapadla-tus",           new[] { "#EB0A1612","#EB1A0E20" } },
        { "chapadla-tus-okraj",     new[] { "#960E221C","#96281430" } },
        // Kostěná ruka z okraje (BoneArm.cs): kost zůstává kostěná, řemínek se řídí Barvou postavy.
        { "ruka-kost",              new[] { "#E0D0AC" } },
        { "ruka-kost-stin",         new[] { "#A98F6A" } },
        { "ruka-kost-obrys",        new[] { "#2A1C14" } },
        { "ruka-reminek",           new[] { "#7A3E24" } },
        // Mlha kolem připnutých oken (Media.cs), Abyssino oko a stín (Status.cs) – dřív natvrdo, hodnoty stejné.
        { "mlha-svetla",            new[] { "#AEC5BB","#C2B0D0" } },
        { "mlha-tmava",             new[] { "#9DB8B1","#B09BBE" } },
        { "mlha-proud",             new[] { "#BECEC6","#C4B4D4" } },
        { "oko",                    new[] { "#8FBC8F","#DDA0DD" } },
        { "stin-kour",              new[] { "#2F4F4F","#483D8B" } },
        { "stin-zare",              new[] { "#778899","#D8BFD8" } },
        // Okno „Změny session“ (PultChanges.cs): přidané / odebrané řádky diffu, hlavička úseku (@@), varování.
        { "zmeny-pridano",          new[] { "#173A22" } },
        { "zmeny-odebrano",         new[] { "#47191F" } },
        { "zmeny-usek",             new[] { "#8FB4D8" } },
        { "zmeny-varovani",         new[] { "#E7B86A" } },
        // Popisek pod postavou („čte · složka“).
        { "popisek-pozadi",         new[] { "#D7162822" } },
        // Rámeček kolem terminálu Clauda a štítek s názvem session (Terminals.cs).
        { "ramecek-terminalu",      new[] { "#1E4234","#4A264E" } },
        // Neon kolem připnutého okna a přehrávače (PinGlow.cs); v technické verzi záře zvoleného akcentu.
        { "pripnuto-neon",          new[] { "#5FE0B0","#C08CFF" } },
        // Svitky session a questů (Sessions.cs, Quests.cs): papír, okraj, písmo, záře při najetí a u okna vpředu.
        { "svitek-papir",           new[] { "#EBECE4C8" } },
        { "svitek-okraj",           new[] { "#2E4F3F" } },
        { "svitek-inkoust",         new[] { "#183026" } },
        { "svitek-tlumene",         new[] { "#465A50" } },
        { "svitek-detail",          new[] { "#283C32" } },
        { "svitek-odkaz",           new[] { "#483D8B" } },
        { "svitek-zare",            new[] { "#F0E6A8" } },
        { "svitek-predni",          new[] { "#B07CF0" } },
        // Technická verze bez postavy (Tech.cs, skins\technicka\skin.txt): linky a podklad doku, karet a panelů.
        // Linky určuje zvolená barva (Vzhled → Barva postavy a oken); tady jen záloha mimo technickou verzi.
        { "tech-linka",             new[] { "#E0203A" } },
        { "tech-zare",              new[] { "#FF4D5E" } },
        { "tech-linka-slaba",       new[] { "#5A1420" } },
        { "tech-podklad",           new[] { "#F00A0A0D" } },
        { "tech-posun",             new[] { "#38E8FF" } },   // efekt Corrupted: posunutá kopie linky (Tech.cs)
        { "tech-text",              new[] { "#E6E1E3" } },
        { "tech-tlumene",           new[] { "#8A8088" } },
        // Okénka na psaní a seznam souborů (světlý papír).
        { "papir",                  new[] { "#F0EAD4" } },
        // Velín (VelinBoard.cs): deska se shrnutím pod stolem a zlaté dráhy „patří k sobě“ mezi svitkem, stolem a kartou.
        { "deska",                  new[] { "#1D2A20","#241B30" } },
        { "deska-titulek",          new[] { "#9FCFA8","#CDA0FF" } },
        { "spojnice",               new[] { "#D9B84A" } },
        { "spojnice-podklad",       new[] { "#3A2F12" } },
    };

    static readonly string tonesPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","barvy.txt");
    static Dictionary<string,string[]> toneOverrides=new Dictionary<string,string[]>();
    static DateTime tonesStamp=DateTime.MinValue;
    static readonly Dictionary<string,SolidColorBrush> toneBrushes=new Dictionary<string,SolidColorBrush>();

    // Barva podle jména pro aktuální paletu Abyssy. Neznámé jméno = chyba v kódu → výjimka hned při vývoji, ne tichá šedá.
    SolidColorBrush Tone(string key) {
        ReloadTones();
        string[] pair;
        bool own=toneOverrides.TryGetValue(key,out pair) || (pair=TechTone(key))!=null;   // barvy.txt a technická verze se nebarví
        if(!own && (pair=SkinTone(key))==null && !toneDefaults.TryGetValue(key,out pair))
            throw new ArgumentException("Neznámá barva: "+key);
        // Fialová dvojice jen pro ručně vyladěnou černofialovou paletu; zvolená barva (SkinTint.cs) vychází ze zelené.
        string hex=pair.Length>1 && violetVisit && SkinTint==null?pair[1]:pair[0];
        if(!own) hex=TintTone(key,hex);   // Barva postavy (SkinTint.cs), bez volby beze změny
        SolidColorBrush brush;
        if(!toneBrushes.TryGetValue(hex,out brush)) {
            brush=new SolidColorBrush(ParseTone(hex) ?? Colors.Magenta);
            brush.Freeze();
            toneBrushes[hex]=brush;
        }
        return brush;
    }

    static Color? ParseTone(string hex) {
        try { return (Color)ColorConverter.ConvertFromString(hex.Trim()); }
        catch(FormatException) { return null; } catch(NotSupportedException) { return null; }
    }

    static void ReloadTones() {
        DateTime stamp;
        try { stamp=File.Exists(tonesPath)?File.GetLastWriteTimeUtc(tonesPath):DateTime.MinValue; }
        catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        if(stamp==tonesStamp) return;
        tonesStamp=stamp;
        var read=new Dictionary<string,string[]>();
        if(stamp!=DateTime.MinValue) {
            try {
                foreach(string raw in File.ReadAllLines(tonesPath)) {
                    string line=raw.Trim();
                    int eq=line.IndexOf('=');
                    if(line.Length==0 || line.StartsWith("#") || eq<1) continue;
                    string key=line.Substring(0,eq).Trim().ToLowerInvariant();
                    // Jen platné barvy: překlep v souboru nesmí shodit kartu – platí pak výchozí.
                    var values=line.Substring(eq+1).Split('/').Select(v => v.Trim()).Where(v => v.Length>0).Take(2).ToArray();
                    if(values.Length>0 && values.All(v => ParseTone(v)!=null)) read[key]=values;
                }
            } catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        }
        toneOverrides=read;
    }

    // Karta povolení: barva podle nejhoršího rizika v otázce. Bez řádků rizik (běžná otázka) = barva palety.
    SolidColorBrush RiskTone(string question,string calm) { return Tone(RiskKey(question,calm)); }
    static string RiskKey(string question,string calm) {
        var lines=(question??"").Split('\n').Skip(1).ToArray();
        if(lines.Any(l => l.StartsWith("⚠"))) return "riziko-nebezpeci";
        return calm;
    }

    // Barva stavu session: svitek, rámeček terminálu, plaketa na stole. Doběhlá session s otázkou není „hotovo“, čeká na tebe.
    SolidColorBrush StateTone(SessionInfo s) { return Tone(StateToneKey(s)); }
    static string StateToneKey(SessionInfo s) {
        if(s.State=="working") return "stav-pracuje";
        if(s.State=="waiting") return "stav-ceka";
        if(s.State=="background" || s.BriefRepeat) return "pult-tlumene";   // čeká na pomocníky / připomínka, kterou už znáš
        if(s.FailKind.Length>0) return "riziko-nebezpeci";
        return s.BriefKind=="question"?"stav-otazka":"stav-hotovo";
    }
    // Barva položky v pultu (štítek a proužek karty, pruh nahoře, fronta „Po jednom“): stejná pravidla, navíc karta povolení
    // (rizikový příkaz oranžově), hlídač zaseknutí a koordinátor, kterému doběhli pomocníci.
    // Jméno barvy (ne barvu) posílá webový pult na mobil (WebPult.cs, app.css „barva-…“).
    SolidColorBrush ItemTone(PultItem i) { return Tone(ItemToneKey(i)); }
    string ItemToneKey(PultItem i) {
        if(i.Ask!=null) return IsPermItem(i)?RiskKey(i.Ask.Question,"stav-ceka"):"stav-otazka";
        if(i.Stable!=null && i.Stable.StartsWith("helpers|")) return "stav-ceka";
        return Health(i.Session)!=null?"riziko-nebezpeci":StateToneKey(i.Session);
    }

    // Obrázek Abyssy v aktuální paletě (zdrojové PNG jsou zelené). Přebarvené se pamatuje k původnímu obrázku.
    static readonly ConditionalWeakTable<BitmapSource,BitmapSource> violetArt=new ConditionalWeakTable<BitmapSource,BitmapSource>();
    BitmapSource PaletteArt(BitmapSource green) {
        if(green==null || !violetVisit) return green;
        return violetArt.GetValue(green,Violet);
    }
}
