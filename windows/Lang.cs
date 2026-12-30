using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Forms=System.Windows.Forms;

// Překlady Abyssy do dalších jazyků (7. 12. 2026, příprava na sdílení s kolegy; uživatel: „překlad do pár jazyků dáme“).
// Postup jako GNU gettext (standard pro překlady programů): český text v kódu je zároveň klíč. Překlad je
// v souboru windows\lang\<kód>.txt, jeden řádek = „český text<TAB>překlad“; \n v řádku = nový řádek, # = poznámka.
// Klíč končící * je začátek textu („Přepnout na *<TAB>Switch to *“): hodí se pro položky se jménem nebo číslem na konci.
// Co v souboru chybí, zůstane česky, takže překládat jde postupně a nic se nerozbije.
// Jazyk: %LOCALAPPDATA%\Gothelper\jazyk.txt („cs“, „en“ …; při prvním spuštění podle Windows, viz ChooseFirstLanguage), mění se v menu → Jazyk / Language (restart Abyssy).
// Menu se překládá celé najednou (TranslateMenu na konci ArrangeMenu); ostatní texty voláním T(„…“) přímo v kódu.
// Proč ne .resx: ten potřebuje nástroje z .NET SDK (resgen), Abyssa se ale sestavuje jen překladačem zabudovaným ve Windows.
partial class Abyssa {
    // Plná cesta, ne přes teamFolder z Team.cs: statická pole z různých souborů se inicializují v pořadí kompilace
    // (CI kompiluje *.cs abecedně → teamFolder byl ještě null a Abyssa spadla hned při startu).
    static readonly string languagePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","jazyk.txt");
    static Dictionary<string,string> words;
    static List<KeyValuePair<string,string>> wordPrefixes;
    // Podnabídky, které už mají obsluhu pro překlad při otevření (Tag položek používá jiný kód, proto zvlášť).
    readonly HashSet<Forms.ToolStripMenuItem> translatedMenus=new HashSet<Forms.ToolStripMenuItem>();

    static string LangDir { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"lang"); } }

    internal static string Language {
        get { string chosen=ReadSetting(languagePath);return string.IsNullOrEmpty(chosen)?"cs":chosen.Trim().ToLowerInvariant(); }
    }

    // První spuštění u nového člověka: jazyk podle Windows (čeština a slovenština = česky, ostatní anglicky) a hned ho zapsat
    // do jazyk.txt, ať ho stejně čte i konektor ve WSL (connect.py t()). Kdo Abyssu už používá (má uložené oslovení), tomu
    // zůstane čeština jako dřív. Volá se jen z Main, ne z testů – ty počítají s češtinou.
    static void ChooseFirstLanguage() {
        if(File.Exists(languagePath)) return;
        string windows=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        WriteSetting(languagePath,FirstLanguage(windows,File.Exists(userNamePath)));
    }
    internal static string FirstLanguage(string windows,bool usedBefore) {
        return usedBefore || windows=="cs" || windows=="sk"?"cs":"en";
    }

    static void LoadWords() {
        words=new Dictionary<string,string>();
        wordPrefixes=new List<KeyValuePair<string,string>>();
        if(Language=="cs") return;
        // lang\en.txt (menu a název jazyka) + lang\en\*.txt (po částech: pult, karty…), ať se překlady dají psát souběžně.
        var lines=new List<string>();
        var files=new List<string> { Path.Combine(LangDir,Language+".txt") };
        try { if(Directory.Exists(Path.Combine(LangDir,Language))) files.AddRange(Directory.GetFiles(Path.Combine(LangDir,Language),"*.txt").OrderBy(f => f)); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        foreach(string file in files) {
            try { lines.AddRange(File.ReadAllLines(file)); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
        foreach(string raw in lines) {
            if(raw.Length==0 || raw[0]=='#') continue;
            int tab=raw.IndexOf('\t');
            if(tab<=0) continue;
            string key=raw.Substring(0,tab).Replace("\\n","\n"),value=raw.Substring(tab+1).Replace("\\n","\n");
            if(value.Length==0) continue;
            if(key.EndsWith("*")) wordPrefixes.Add(new KeyValuePair<string,string>(key.TrimEnd('*'),value.TrimEnd('*')));
            else words[key]=value;
        }
        // Delší začátek má přednost („Přepnout na účet“ před „Přepnout na“).
        wordPrefixes=wordPrefixes.OrderByDescending(p => p.Key.Length).ToList();
    }

    // Překlad českého textu do zvoleného jazyka; bez překladu vrátí text beze změny.
    internal static string T(string cs) {
        if(string.IsNullOrEmpty(cs)) return cs;
        if(words==null) LoadWords();
        if(words.Count==0 && wordPrefixes.Count==0) return cs;
        string found;
        if(words.TryGetValue(cs,out found)) return found;
        foreach(var prefix in wordPrefixes) if(cs.StartsWith(prefix.Key)) return prefix.Value+cs.Substring(prefix.Key.Length);
        return cs;
    }

    // Text s proměnnými: T("„{0}“ zapsáno do questů.",title). V souboru je klíčem český text i s {0}, {1}…
    // (string.Format – doslovné složené závorky se píšou {{ }}). Vadný překlad (špatné {n}) nespadne, vrátí se česky.
    internal static string T(string cs,params object[] args) {
        try { return string.Format(T(cs),args); }
        catch(FormatException) { return string.Format(cs,args); }
    }

    // Přeloží položky menu včetně podnabídek. Podnabídky, které se plní až při otevření (skiny, účty, rozložení…),
    // se přeloží znovu při každém otevření – obsluha se přidává jako poslední, takže běží až po jejich naplnění.
    void TranslateMenu(Forms.ToolStripItemCollection items) { TranslateItems(items.Cast<Forms.ToolStripItem>().ToList()); }
    void TranslateItems(IEnumerable<Forms.ToolStripItem> items) {
        if(Language=="cs") return;
        foreach(Forms.ToolStripItem item in items) {
            if(item.Text!=null) item.Text=T(item.Text);
            if(!string.IsNullOrEmpty(item.ToolTipText)) item.ToolTipText=T(item.ToolTipText);
            var sub=item as Forms.ToolStripMenuItem;
            if(sub==null) continue;
            TranslateMenu(sub.DropDownItems);
            if(translatedMenus.Add(sub)) sub.DropDownOpening+=delegate { TranslateMenu(sub.DropDownItems); };
        }
    }

    // Jazyky na výběr (kód, název): čeština je v kódu, ostatní podle souborů v lang. Stejný seznam má nabídka i úvodní dotazník.
    static List<KeyValuePair<string,string>> Languages() {
        var all=new List<KeyValuePair<string,string>> { new KeyValuePair<string,string>("cs","Čeština") };
        try {
            foreach(string file in Directory.GetFiles(LangDir,"*.txt")) {
                string code=Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                // Název jazyka je v prvním řádku souboru: „# English“.
                string first=File.ReadLines(file).FirstOrDefault()??"";
                all.Add(new KeyValuePair<string,string>(code,first.StartsWith("#")?first.TrimStart('#',' '):code));
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return all;
    }

    void AddLanguageMenu(Forms.ContextMenuStrip menu) {
        var choose=new Forms.ToolStripMenuItem("Jazyk / Language");
        choose.DropDownItems.Add("…");
        choose.DropDownOpening+=delegate {
            choose.DropDownItems.Clear();
            foreach(var lang in Languages()) {
                string code=lang.Key;
                var item=new Forms.ToolStripMenuItem(lang.Value,null,delegate {
                    if(code==Language) return;
                    WriteSetting(languagePath,code);
                    RestartForArt();   // stejný restart jako po nových obrázcích: nová Abyssa převezme místo staré
                }) { Checked=code==Language };
                choose.DropDownItems.Add(item);
            }
        };
        menu.Items.Add(choose);
    }
}
