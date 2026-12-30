using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// Hlídač chyb z produ, krok 2: rozdělení proudu laravel.log na záznamy a otisk chyby (plán
// predani-2026-12-08/abyssa-hlidac-chyb-plan.md). Tady není žádné okno ani spojení, jen čistá logika,
// aby šla vyzkoušet na vzorku logu bez přístupu na prod (tests/ProdErrorsCheck.cs).
//
// Jak vypadá laravel.log: každý záznam začíná hlavičkou „[2026-12-08 10:12:33] production.ERROR: zpráva {kontext}“,
// za ní u výjimky (chyby, kterou PHP „vyhodilo“) následuje stack trace = seznam míst v kódu, kudy chyba prošla
// („#0 /var/www/html/app/…php(212): …“). Záznam končí až hlavičkou dalšího záznamu, proto poslední chybu v proudu
// uzavře až další řádek, nebo Flush(), když je chvíli ticho.
//
// Otisk = stejná chyba poznaná napříč výskyty: třída výjimky + první soubor v našem kódu (ne ve vendor/, tj. v cizích
// knihovnách; bez čísla řádku, to se posune každou úpravou souboru a stará chyba by se tvářila jako nová) + zpráva bez čísel, ID, cest a hodnot v uvozovkách. „Objednávka 123 nenalezena“ a „Objednávka 456
// nenalezena“ tak mají jeden otisk, na pult přijde jednou s počtem, ne stokrát.

sealed class ProdLogRecord {
    public DateTime Time;
    public string Env="";        // production, local, testing… (podle APP_ENV)
    public string Level="";      // ERROR, CRITICAL, ALERT, EMERGENCY
    public string Message="";    // zpráva z hlavičky bez kontextu {…}
    public string ExceptionClass=""; // celé jméno třídy, např. Illuminate\Database\QueryException; prázdné u Log::error bez výjimky
    public string ExceptionMessage="";
    public string Where="";      // první místo v našem kódu, relativně: app/Http/Controllers/OrderController.php:212
    public string Text="";       // celý záznam (pro Rozebrat), oříznutý na MaxChars
    public bool Truncated;
    public string DeployRevision=""; // poslední deploy, který byl v proudu vidět před touto chybou (prázdné = neznámý)
    public string Fingerprint="";
    public string FingerprintId=""; // krátký hash otisku (pro soubory a odkazy)

    // Krátký popisek na pult: „QueryException v OrderController.php:212“. Záznam bez výjimky a bez místa v kódu
    // (Log::error('…') z našeho kódu) by měl popisek jen „ERROR“ – pak raději začátek zprávy bez proměnlivých částí.
    public string Label() {
        string cls=ExceptionClass.Length>0?ShortName(ExceptionClass):Level;
        string where=Where.Length>0?Where.Substring(Where.LastIndexOf('/')+1):"";
        if(where.Length>0) return cls+" v "+where;
        return ExceptionClass.Length>0?cls:MessageLabel(Level,ProdErrorPrint.Normalize(Message));
    }
    public static string MessageLabel(string level,string normalized) {
        if(normalized.Length==0) return level;
        return level+": "+(normalized.Length>90?normalized.Substring(0,89)+"…":normalized);
    }
    static string ShortName(string cls) { int i=cls.LastIndexOf('\\');return i>=0?cls.Substring(i+1):cls; }
}

sealed class ProdLogParser {
    // Jeden záznam může mít stovky řádků (rekurze, dlouhé SQL). Víc než 64 kB Claude při rozboru stejně nepotřebuje.
    public int MaxChars=64*1024;
    public string LastDeployRevision="";
    public DateTime LastDeployAt;

    static readonly Regex header=new Regex(@"^\[(\d{4}-\d\d-\d\d[ T]\d\d:\d\d:\d\d)[^\]]*\] ([\w-]+)\.([A-Z]+): ?(.*)$",RegexOptions.Compiled);
    // řádek deploye zapisuje deploy/deployer/deploy.sh: „Deploy: revize abc1234 (před …)“
    static readonly Regex deployLine=new Regex(@"^Deploy: revize ([0-9a-f]{6,40})\b",RegexOptions.Compiled);

    StringBuilder cur;
    ProdLogRecord curRec;
    // Pro navazování po výpadku (ProdSsh.cs): rozepsaný záznam a počet započatých záznamů – hlídač si ukládá místo v logu
    // před rozepsanou chybou, aby ji po novém připojení přečetl celou.
    public bool Pending { get { return curRec!=null; } }
    public int Started;

    static bool IsError(string level) { return level=="ERROR" || level=="CRITICAL" || level=="ALERT" || level=="EMERGENCY"; }

    // Přidá jeden řádek proudu. Vrátí uzavřený chybový záznam (ten předchozí), jinak null.
    public ProdLogRecord Feed(string line) {
        if(line==null) return null;
        line=line.TrimEnd('\r','\n');
        Match m=header.Match(line);
        if(!m.Success) {
            if(cur!=null) Append(line);
            return null;
        }
        ProdLogRecord done=Flush();
        string level=m.Groups[3].Value,msg=m.Groups[4].Value;
        DateTime t;DateTime.TryParse(m.Groups[1].Value.Replace('T',' '),System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out t);
        Match d=deployLine.Match(msg);
        if(d.Success) { LastDeployRevision=d.Groups[1].Value;LastDeployAt=t; }
        if(IsError(level)) {
            Started++;
            curRec=new ProdLogRecord { Time=t,Env=m.Groups[2].Value,Level=level,DeployRevision=LastDeployRevision };
            cur=new StringBuilder();
            Append(line);
        }
        return done;
    }

    void Append(string line) {
        if(curRec.Truncated) return;
        if(cur.Length+line.Length+1>MaxChars) {
            cur.Append(line,0,Math.Max(0,Math.Min(line.Length,MaxChars-cur.Length)));
            cur.Append("\n… (zkráceno)");
            curRec.Truncated=true;
            return;
        }
        if(cur.Length>0) cur.Append('\n');
        cur.Append(line);
    }

    // Uzavře rozepsaný záznam (volat, když proud chvíli mlčí nebo končí). Vrátí ho, nebo null.
    public ProdLogRecord Flush() {
        if(curRec==null) return null;
        ProdLogRecord r=curRec;
        r.Text=cur.ToString();
        curRec=null;cur=null;
        ProdErrorPrint.Fill(r);
        return r;
    }
}

static class ProdErrorPrint {
    // „{"exception":"[object] (Illuminate\\Database\\QueryException(code: 2002): SQLSTATE… at /var/www/html/vendor/…/Connection.php:829)“
    static readonly Regex exc=new Regex(@"\[object\] \((?<cls>[A-Za-z_][\w\\]*)\(code: [^)]*\): (?<msg>.*) at (?<file>/[^\s()]+?\.php):(?<line>\d+)\)",RegexOptions.Compiled|RegexOptions.Singleline);
    // „#3 /var/www/html/app/Http/Controllers/OrderController.php(212): …“
    static readonly Regex frame=new Regex(@"^#\d+ (?<file>/[^\s()]+?\.php)\((?<line>\d+)\)",RegexOptions.Compiled|RegexOptions.Multiline);
    // Od kterého adresáře je cesta „naše“ (kořen projektu se na produ a lokálně liší).
    static readonly Regex projectDir=new Regex(@"/(app|routes|resources|database|config|packages|bootstrap|storage|public|tests)/",RegexOptions.Compiled);
    // Pro zkrácení cesty i ve vendor/: „vendor/predis/…“ místo „/var/www/html/vendor/predis/…“.
    static readonly Regex anyDir=new Regex(@"/(vendor|app|routes|resources|database|config|packages|bootstrap|storage|public|tests)/",RegexOptions.Compiled);

    public static void Fill(ProdLogRecord r) {
        string text=r.Text;
        int nl=text.IndexOf('\n');
        string first=nl>=0?text.Substring(0,nl):text;
        // zpráva z hlavičky: bez „[čas] env.LEVEL: “ a bez kontextu (JSON na konci řádku)
        int colon=first.IndexOf(": ",first.IndexOf(']'));
        string msg=colon>=0?first.Substring(colon+2):first;
        int ctx=msg.IndexOf(" {\"");
        if(ctx<0) ctx=msg.IndexOf(" {");
        if(ctx>=0) msg=msg.Substring(0,ctx);
        if(msg.EndsWith(" []")) msg=msg.Substring(0,msg.Length-3);
        r.Message=msg.Trim();

        // Jen hlava záznamu (před stack trace a před „předchozí výjimkou“), ať se nechytí místo z jiné výjimky.
        string head=text;
        int st=head.IndexOf("\n[stacktrace]");if(st>=0) head=head.Substring(0,st);
        int pe=head.IndexOf("\n[previous exception]");if(pe>=0) head=head.Substring(0,pe);
        string excFile="";int excLine=0;
        Match m=exc.Match(head);
        if(m.Success) {
            r.ExceptionClass=m.Groups["cls"].Value.Replace(@"\\",@"\");
            r.ExceptionMessage=m.Groups["msg"].Value.Trim();
            excFile=m.Groups["file"].Value;int.TryParse(m.Groups["line"].Value,out excLine);
        }

        // První místo v našem kódu: místo vyhození, je-li naše, jinak první rámec stack trace mimo vendor/.
        string where="";
        if(excFile.Length>0 && Ours(excFile)) where=Relative(excFile)+":"+excLine;
        else {
            string stack=st>=0?text.Substring(st):"";
            int pe2=stack.IndexOf("\n[previous exception]");if(pe2>=0) stack=stack.Substring(0,pe2);
            foreach(Match f in frame.Matches(stack)) {
                if(Ours(f.Groups["file"].Value)) { where=Relative(f.Groups["file"].Value)+":"+f.Groups["line"].Value;break; }
            }
            // Celá chyba je v cizí knihovně (např. výpadek spojení s DB při startu): aspoň místo vyhození.
            if(where.Length==0 && excFile.Length>0) where=Relative(excFile)+":"+excLine;
        }
        r.Where=where;

        string basis=r.ExceptionMessage.Length>0?r.ExceptionMessage:r.Message;
        int lc=where.LastIndexOf(':');
        string file=lc>0?where.Substring(0,lc):where;
        r.Fingerprint=(r.ExceptionClass.Length>0?r.ExceptionClass:r.Level)+"|"+file+"|"+Normalize(basis);
        r.FingerprintId=Hash(r.Fingerprint);
    }

    static bool Ours(string path) { return path.IndexOf("/vendor/",StringComparison.Ordinal)<0 && projectDir.IsMatch(path); }

    static string Relative(string path) {
        Match m=anyDir.Match(path);
        string rel=m.Success?path.Substring(m.Index+1):path;
        // Zkompilované Blade šablony mají v názvu hash obsahu, který se mění s každou úpravou šablony.
        if(rel.StartsWith("storage/framework/views/")) rel="storage/framework/views/*.php";
        return rel;
    }

    // Záznamy bez výjimky (Log::error z našeho kódu) skládají zprávu z hodnot bez uvozovek, např. feed Googlu/Zboží:
    // „…has no offered products! Vydání Babička (ID 123)“. Název se s každou knihou liší, proto se celý úsek od „Vydání “
    // (anglicky „Release “) po „(ID N)“ nahradí zástupcem. 9. 12. 2026 jinak dělal z jedné chyby feedu 700 různých.
    // „Release …“ i „Vydání …“ dávají stejný zástupce: obě znění hlásí totéž.
    internal static readonly Regex namedRecord=new Regex(@"\b(Vydání|Release) (?:(?!\(ID\b).)+?\s*\(ID:? ?[\d#]+\)",RegexOptions.Singleline);
    static readonly Regex[] scrub={
        new Regex(@"\s*\((SQL|Connection): .*$",RegexOptions.Singleline),            // SQL s hodnotami: liší se každým výskytem
        namedRecord,                                                                  // název vydání / produktu před „(ID N)“
        new Regex(@"https?://\S+|\bwww\.[\w-]+\.\S+"),                             // adresy i s parametry (?id=…&…)
        new Regex(@"„[^“”\n]*[“”]|“[^”\n]*”|»[^«\n]*«"),                            // české a typografické uvozovky
        new Regex(@"[\w.+-]+@[\w-]+\.[\w.-]+"),                                      // e-maily zákazníků
        new Regex(@"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b"),
        new Regex(@"(/[\w.@-]+){2,}/?"),                                             // cesty k souborům
        new Regex(@"'[^']*'|""[^""]*""|`[^`]*`"),                                     // hodnoty v uvozovkách
        new Regex(@"\b(0x)?[0-9a-fA-F]*\d[0-9a-fA-F]*\b"),                           // čísla, ID, hashe
    };
    static readonly string[] scrubWith={"","Vydání <název> (ID #)","<url>","'?'","<email>","<uuid>","<cesta>","'?'","#"};
    static readonly Regex spaces=new Regex(@"\s+");
    // Odpověď cizí služby v JSON uvnitř zprávy („OpenAI 404: { "error": … }“). Služba pokaždé pošle jiné pořadí polí a jiný text, takže
    // tatáž chyba měla víc otisků a na svitku byla dvakrát (14. 12. 2026, quest:102). Z JSON zůstanou jen druh a kód chyby, seřazené.
    // Závorka na konci může chybět: dlouhá odpověď bývá v logu useknutá.
    static readonly Regex json=new Regex(@"\{\s*\\*""[\w.-]+\\*""\s*:(?:.*\}|.*)",RegexOptions.Singleline);
    static readonly Regex jsonKind=new Regex(@"\\*""(?<key>code|type|status|reason)\\*""\s*:\s*(?:\\*""(?<value>[\w.-]{1,60})\\*""|(?<value>\d{1,9})\b)");
    static string JsonKinds(Match m) {
        var kinds=new SortedSet<string>(StringComparer.Ordinal);
        foreach(Match k in jsonKind.Matches(m.Value)) kinds.Add(k.Groups["key"].Value+"="+k.Groups["value"].Value);
        return "{json"+string.Concat(kinds.Select(k => " "+k))+"}";
    }

    // Zpráva bez proměnlivých částí, aby se stejná chyba s jinými hodnotami sešla pod jedním otiskem.
    public static string Normalize(string msg) {
        if(msg==null) return "";
        string s=msg.Replace(@"\\",@"\").Replace("\\n"," ");
        s=json.Replace(s,JsonKinds);
        for(int i=0;i<scrub.Length;i++) s=scrub[i].Replace(s,scrubWith[i]);
        s=spaces.Replace(s," ").Trim();
        return s.Length>200?s.Substring(0,200):s;
    }

    public static string Hash(string s) {
        using(SHA1 sha=SHA1.Create()) {
            byte[] h=sha.ComputeHash(Encoding.UTF8.GetBytes(s));
            var sb=new StringBuilder();
            for(int i=0;i<5;i++) sb.Append(h[i].ToString("x2"));
            return sb.ToString();
        }
    }
}

// Krok 3: kniha otisků. Pamatuje si každou chybu, kterou hlídač kdy viděl (první a poslední výskyt, počet, deploy, po kterém
// začala), a rozhoduje, kdy o ní dát vědět. Hlásí se jen:
//  • nová chyba – otisk, který ještě nikdy nebyl vidět (typicky po deployi),
//  • prudký nárůst – stejná chyba „prah“× během „okno“ minut (výchozí 10× za 10 min); znovu nejdřív po „ticho“ minutách,
//  • návrat – chyba, která byla „navrat“ dní pryč (třeba opravená), se objevila znovu.
// Čas se bere z logu (kdy chyba nastala), ne z hodin počítače: pak se počítá správně i dávka dohnaná po výpadku spojení.
// Učení: při prvním spuštění se hlídač naučí chyby z konce logu potichu (learning=true), aby každá dávno známá chyba
// nepřišla jako „nová“.
sealed class ProdErrorEntry {
    public string Id="",Fingerprint="",Label="",Where="";
    public DateTime First,Last;
    public int Count;
    public string FirstDeploy="";   // revize deploye, po kterém se chyba objevila poprvé
    // Stav chyby: "" = hlídat, "ignore" = nikdy nehlásit (tlačítko Ignorovat), "later" = schované do dalšího hlášení,
    // "working" = řeší se (Link = položka úkolníčku nebo text; na svitku zůstává s odkazem),
    // "fixed" = opraveno (Link = commit/revize opravy; zhasne a znovu se ohlásí, až chyba přijde po nasazení opravy).
    public string State="";
    public string Link="";          // odkaz ke stavu: „#789“, „Web #456“, u opraveno revize „16fd23d7e“
    public DateTime MarkedAt;       // kdy stav kdo naposledy změnil (hodiny počítače)
    public string MarkedDeploy="";  // poslední deploy, který hlídač znal v okamžiku označení (pro „opraveno“)
    public DateTime AlertedAt;      // kdy hlídač naposledy hlásil (čas z logu)
    public string AlertKind="";     // new / surge / back
    public string AlertText="";     // jedna věta na svitek: „nová chyba“, „14× za 10 min“…
    public readonly Queue<DateTime> Recent=new Queue<DateTime>();   // výskyty v posledním okně (neukládá se)

    public int InWindow { get { return Recent.Count; } }

    // Stav lidsky, pro svitek, záznam hlášení i konektor: „řeší se #789“, „opraveno 16fd23d7e“.
    public string StateText() {
        switch(State) {
            case "working": return "řeší se"+(Link.Length>0?" "+Link:"");
            case "fixed": return "opraveno"+(Link.Length>0?" "+Link:"");
            case "later": return "na později";
            case "ignore": return "ignorovat";
            default: return "hlídat";
        }
    }
}

sealed class ProdErrorBook {
    public int Threshold=10,WindowMinutes=10,QuietMinutes=60,BackDays=7;
    public readonly List<string> IgnoreTexts=new List<string>();   // z nastavení: chyba s tímhle textem v popisku/otisku se nehlásí
    public readonly Dictionary<string,ProdErrorEntry> Entries=new Dictionary<string,ProdErrorEntry>();
    public bool Dirty;
    // Poslední deploy, o kterém hlídač ví (z chyb v proudu nebo z místa v logu, ProdWatch.cs). Potřeba pro „opraveno“.
    public string LastDeploy="";

    // Zapíše výskyt chyby. Vrátí záznam, když je důvod o něm dát vědět (pak má vyplněné AlertKind a AlertText), jinak null.
    public ProdErrorEntry Add(ProdLogRecord r,bool learning) {
        ProdErrorEntry e;
        bool known=Entries.TryGetValue(r.FingerprintId,out e);
        DateTime previous=known?e.Last:DateTime.MinValue;
        if(!known) {
            e=new ProdErrorEntry { Id=r.FingerprintId,Fingerprint=r.Fingerprint,First=r.Time,FirstDeploy=r.DeployRevision };
            Entries[e.Id]=e;
        }
        e.Label=r.Label();e.Where=r.Where;
        e.Count++;
        if(r.Time>e.Last) e.Last=r.Time;
        e.Recent.Enqueue(r.Time);
        while(e.Recent.Count>0 && (r.Time-e.Recent.Peek()).TotalMinutes>WindowMinutes) e.Recent.Dequeue();
        if(r.DeployRevision.Length>0) LastDeploy=r.DeployRevision;
        Dirty=true;
        if(learning || e.State=="ignore" || Ignored(e)) return null;

        string kind=null,text=null;
        if(e.State=="fixed") {
            // Opravená chyba: dokud oprava není na produ, další výskyty jsou čekané a nehlásí se. Na produ je, když chyba
            // přišla po deployi té revize, nebo po jakémkoli novějším deployi, než byl při označení (deploy revize je obvykle
            // poslední commit v main, ne samotný commit opravy – ten v něm už je). Pak je to návrat chyby po opravě.
            if(!Deployed(e,r.DeployRevision)) return null;
            kind="regress";text=RegressText(e.Link);
            e.State="";
        }
        else if(!known) { kind="new";text="nová chyba"; }
        else if(previous>DateTime.MinValue && (r.Time-previous).TotalDays>=BackDays) {
            kind="back";text="znovu po "+(int)(r.Time-previous).TotalDays+" dnech";
        }
        else if(e.InWindow>=Threshold && (e.AlertKind!="surge" || (r.Time-e.AlertedAt).TotalMinutes>=QuietMinutes)) {
            kind="surge";text=e.InWindow+"× za "+WindowMinutes+" min";
        }
        if(kind==null) return null;
        e.AlertKind=kind;e.AlertText=text;e.AlertedAt=r.Time;
        if(e.State=="later") e.State="";   // „Na později“ platí do dalšího hlášení
        return e;
    }

    static bool Deployed(ProdErrorEntry e,string deploy) {
        if(deploy.Length==0) return false;
        return SameRevision(deploy,e.Link) || deploy!=e.MarkedDeploy;
    }
    // Revize se píšou různě dlouhé (16fd23d vs 16fd23d7e…): shoda, když jedna začíná druhou (aspoň 7 znaků).
    public static bool SameRevision(string a,string b) {
        if(a.Length<7 || b.Length<7) return false;
        return a.StartsWith(b,StringComparison.OrdinalIgnoreCase) || b.StartsWith(a,StringComparison.OrdinalIgnoreCase);
    }
    static string RegressText(string link) { return "vrátila se po opravě"+(link.Length>0?" "+link:""); }

    // Změna stavu chyby (tlačítka na svitku i nástroj konektoru mcp__gothelper__prod_error_mark). „hlídat“ ("") odkaz maže.
    // Záznam do hlaseni.log dělá volající (ProdWatch.cs MarkProdError), ať je u něj vidět, kdo stav změnil.
    public void Mark(ProdErrorEntry e,string state,string link,DateTime now) {
        e.State=state;
        e.Link=state==""?"":(link??"").Trim();
        e.MarkedAt=now;
        e.MarkedDeploy=LastDeploy;
        Dirty=true;
    }

    bool Ignored(ProdErrorEntry e) {
        foreach(string t in IgnoreTexts)
            if(e.Label.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0 || e.Fingerprint.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0) return true;
        return false;
    }

    // Co patří na svitek: hlášené chyby za posledních „hours“ hodin (podle času logu „now“), bez ignorovaných a odložených,
    // nejčerstvější nahoře.
    public List<ProdErrorEntry> Active(DateTime now,int hours) {
        var list=new List<ProdErrorEntry>();
        foreach(var e in Entries.Values)
            if(e.AlertKind.Length>0 && (e.State=="" || e.State=="working") && !Ignored(e) && (now-e.Last).TotalHours<=hours) list.Add(e);
        list.Sort((a,b) => b.Last.CompareTo(a.Last));
        return list;
    }

    // „Vyčistit vše“ na svitku: všechno, co na svitku teď je, dostane „Na později“ (zmizí, dokud ho hlídač znovu neohlásí).
    // Vrátí, kolik řádků schoval.
    public int LaterAll(DateTime now,int hours) {
        var list=Active(now,hours);
        foreach(var e in list) e.State="later";
        if(list.Count>0) Dirty=true;
        return list.Count;
    }

    // Uložení do jednoho textového souboru (řádek = otisk, hodnoty oddělené tabulátorem), ať jde i ručně prohlédnout.
    // Sloupce odkaz/označeno/deploy při označení (14. 12. 2026) jsou na konci: starší Abyssa je přečte i bez nich.
    const string Stamp="yyyy-MM-dd HH:mm:ss";
    public void Save(string path) {
        var sb=new StringBuilder();
        sb.Append("# id\tprvní\tposlední\tpočet\tdeploy\tstav\thlášeno\tdruh\tpopisek\totisk\todkaz\toznačeno\tdeploy při označení\n");
        foreach(var e in Entries.Values)
            sb.Append(e.Id).Append('\t').Append(e.First.ToString(Stamp)).Append('\t').Append(e.Last.ToString(Stamp)).Append('\t')
              .Append(e.Count).Append('\t').Append(e.FirstDeploy).Append('\t').Append(e.State).Append('\t')
              .Append(e.AlertedAt==DateTime.MinValue?"":e.AlertedAt.ToString(Stamp)).Append('\t').Append(e.AlertKind).Append('\t')
              .Append(Clean(e.Label)).Append('\t').Append(Clean(e.Fingerprint)).Append('\t').Append(Clean(e.Link)).Append('\t')
              .Append(e.MarkedAt==DateTime.MinValue?"":e.MarkedAt.ToString(Stamp)).Append('\t').Append(e.MarkedDeploy).Append('\n');
        string tmp=path+".tmp";
        System.IO.File.WriteAllText(tmp,sb.ToString(),new UTF8Encoding(false));
        if(System.IO.File.Exists(path)) System.IO.File.Replace(tmp,path,null);else System.IO.File.Move(tmp,path);
        Dirty=false;
    }
    static string Clean(string s) { return (s??"").Replace('\t',' ').Replace('\n',' ').Replace('\r',' '); }

    public void Load(string path) {
        Entries.Clear();
        if(!System.IO.File.Exists(path)) return;
        foreach(string line in System.IO.File.ReadAllLines(path,Encoding.UTF8)) {
            if(line.StartsWith("#")) continue;
            var p=line.Split('\t');
            if(p.Length<10) continue;
            var e=new ProdErrorEntry { Id=p[0],FirstDeploy=p[4],State=p[5],AlertKind=p[7],Label=p[8],Fingerprint=p[9] };
            DateTime.TryParse(p[1],System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out e.First);
            DateTime.TryParse(p[2],System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out e.Last);
            if(p[6].Length>0) DateTime.TryParse(p[6],System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out e.AlertedAt);
            int.TryParse(p[3],out e.Count);
            if(p.Length>=13) {
                e.Link=p[10];e.MarkedDeploy=p[12];
                if(p[11].Length>0) DateTime.TryParse(p[11],System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out e.MarkedAt);
            }
            if(e.AlertKind=="new") e.AlertText="nová chyba";
            else if(e.AlertKind=="surge") e.AlertText="prudce přibývala";
            else if(e.AlertKind=="back") e.AlertText="vrátila se";
            else if(e.AlertKind=="regress") e.AlertText=RegressText(e.Link);
            Entries[e.Id]=e;
        }
        Dirty=false;
        Rekey();
    }

    // Přepočet otisků po změně normalizace (ProdErrorPrint.Normalize): stará kniha má otisky spočítané postaru, takže by
    // stejná chyba po aktualizaci přišla znovu jako „nová“ a staré duplicity by zůstaly. Otisk se proto znovu prožene
    // normalizací a záznamy, které se tím sejdou, se sloučí: počty sečíst, první/poslední výskyt rozšířit, poslední hlášení
    // nechat. Stav (Ignorovat / Na později / řeší se / opraveno) zůstane, jen když ho měly všechny slučované záznamy – jinak
    // se chyba hlídá. Odkaz (položka, revize opravy) se vezme z naposledy označeného záznamu.
    // Vrací staré ID → nové ID, ať jde přejmenovat i uložené záznamy <otisk>.txt (ProdWatch.cs).
    public readonly Dictionary<string,string> Renamed=new Dictionary<string,string>();
    void Rekey() {
        Renamed.Clear();
        var merged=new Dictionary<string,ProdErrorEntry>();
        var states=new Dictionary<string,string>();
        foreach(var e in Entries.Values) {
            string fp=Renormalize(e.Fingerprint);
            string id=fp==e.Fingerprint?e.Id:ProdErrorPrint.Hash(fp);
            if(id!=e.Id) Renamed[e.Id]=id;
            ProdErrorEntry m;
            if(!merged.TryGetValue(id,out m)) {
                e.Id=id;e.Fingerprint=fp;merged[id]=e;states[id]=e.State;
                continue;
            }
            m.Count+=e.Count;
            if(e.First<m.First) { m.First=e.First;m.FirstDeploy=e.FirstDeploy; }
            if(e.Last>m.Last) { m.Last=e.Last;m.Label=e.Label;m.Where=e.Where; }
            if(e.AlertedAt>m.AlertedAt) { m.AlertedAt=e.AlertedAt;m.AlertKind=e.AlertKind;m.AlertText=e.AlertText; }
            if(e.MarkedAt>m.MarkedAt) { m.MarkedAt=e.MarkedAt;m.Link=e.Link;m.MarkedDeploy=e.MarkedDeploy; }
            if(states[id]!=e.State) states[id]="";
        }
        if(Renamed.Count==0 && merged.Count==Entries.Count) return;
        Entries.Clear();
        foreach(var m in merged.Values) {
            m.State=states[m.Id];
            // Popisek „ERROR“ u záznamu bez výjimky nahradit začátkem zprávy (jako ProdLogRecord.Label pro nové výskyty).
            var p=m.Fingerprint.Split(new[]{'|'},3);
            if(p.Length==3 && p[1].Length==0 && m.Label==p[0]) m.Label=ProdLogRecord.MessageLabel(p[0],p[2]);
            Entries[m.Id]=m;
        }
        Dirty=true;
    }

    // Otisk „třída|soubor|zpráva“ znovu přes normalizaci zprávy. Zpráva v otisku je oříznutá na 200 znaků; když ořez spolkl
    // konec „(ID N)“ u dlouhého názvu vydání, doplní se, aby se i takový záznam sešel s ostatními.
    internal static string Renormalize(string fingerprint) {
        var p=(fingerprint??"").Split(new[]{'|'},3);
        if(p.Length<3) return fingerprint??"";
        string msg=p[2];
        if(msg.Length>=200 && !ProdErrorPrint.namedRecord.IsMatch(msg) && Regex.IsMatch(msg,@"\b(Vydání|Release) "))
            msg=Regex.Replace(msg,@"\s*\((I(D\s*)?)?$","")+" (ID #)";   // ořez mohl skončit i uprostřed „(ID “
        return p[0]+"|"+p[1]+"|"+ProdErrorPrint.Normalize(msg);
    }
}

// Čtení logu ve vlákně na pozadí (čtení přes \\wsl.localhost umí na chvíli zamrznout – okno Abyssy nesmí).
// Hotové chybové záznamy jdou do fronty, odkud si je bere ProdWatchFrame.
sealed class ProdTail : IProdSource {
    // Record = hotová chyba, nebo null = jen nové místo v logu (Mark+Pos), kam se dá po výpadku navázat (zdroj ssh).
    // Mark = značka souboru na serveru (inode + otisk začátku), null = zdroj místo neposílá; Deploy = poslední deploy v proudu.
    public struct Item { public ProdLogRecord Record;public bool Learning;public string Mark;public long Pos;public string Deploy; }
    readonly ConcurrentQueue<Item> queue=new ConcurrentQueue<Item>();
    public ConcurrentQueue<Item> Queue { get { return queue; } }
    volatile string status="";
    public string Status { get { return status; } }
    public bool Locked { get { return false; } }
    public DateTime DownSince { get { return DateTime.MinValue; } }
    const long LearnBytes=20L*1024*1024;
    const int Chunk=4*1024*1024;
    readonly string path;
    readonly bool learn;
    volatile bool stop;
    readonly ProdLogParser parser=new ProdLogParser();

    ProdTail(string path,bool learn) { this.path=path;this.learn=learn; }

    public static ProdTail Start(string path,bool learn) {
        var t=new ProdTail(path,learn);
        new Thread(t.Run) { IsBackground=true,Name="Abyssa chyby z produ",Priority=ThreadPriority.BelowNormal }.Start();
        return t;
    }
    public void Stop() { stop=true; }

    void Run() {
        long pos=-1,learnUntil=0,learnStart=0;
        var partial=new MemoryStream();
        var buffer=new byte[Chunk];
        DateTime lastData=DateTime.Now;
        bool skipFirstLine=false;
        while(!stop) {
            try {
                var info=new FileInfo(path);
                if(!info.Exists) { status="Soubor "+path+" nenalezen.";Thread.Sleep(5000);continue; }
                long length=info.Length;
                if(pos<0) {
                    // Začátek: jen nové řádky (jako tail -n 0), při prvním spuštění navíc potichu konec logu.
                    pos=learn?Math.Max(0,length-LearnBytes):length;
                    learnUntil=learn?length:0;learnStart=pos;
                    skipFirstLine=pos>0 && learn;   // uprostřed souboru začínáme v půlce řádku
                }
                if(length<pos) { pos=0;partial.SetLength(0);learnUntil=0; }   // rotace: soubor je nový a kratší
                if(length>pos) {
                    using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                        fs.Seek(pos,SeekOrigin.Begin);
                        int read=fs.Read(buffer,0,(int)Math.Min(buffer.Length,length-pos));
                        int start=0;
                        for(int i=0;i<read;i++) {
                            if(buffer[i]!=(byte)'\n') continue;
                            partial.Write(buffer,start,i-start);
                            long lineEnd=pos+i;
                            string line=Encoding.UTF8.GetString(partial.GetBuffer(),0,(int)partial.Length);
                            partial.SetLength(0);
                            start=i+1;
                            if(skipFirstLine) { skipFirstLine=false;continue; }
                            var rec=parser.Feed(line);
                            if(rec!=null) Queue.Enqueue(new Item { Record=rec,Learning=lineEnd<learnUntil });
                        }
                        partial.Write(buffer,start,read-start);
                        pos+=read;
                    }
                    lastData=DateTime.Now;
                    status=pos<learnUntil?"Učím se známé chyby z konce logu ("+(pos-learnStart)*100/Math.Max(1,learnUntil-learnStart)+" %)…":"";
                    // Velký skok (učení, dohánění) čti bez pauzy, ať se fronta plní plynule.
                    if(length-pos>0) continue;
                }
                else if((DateTime.Now-lastData).TotalSeconds>=3) {
                    // Chvíli ticho: poslední chybu uzavřít, jinak by čekala na další řádek logu.
                    var rec=parser.Flush();
                    if(rec!=null) Queue.Enqueue(new Item { Record=rec,Learning=false });
                    lastData=DateTime.Now;
                }
                status="";
                Thread.Sleep(2000);
            } catch(IOException ex) { status="Log nejde číst: "+ex.Message;Thread.Sleep(5000); }
            catch(UnauthorizedAccessException ex) { status="Log nejde číst: "+ex.Message;Thread.Sleep(5000); }
        }
    }
}
