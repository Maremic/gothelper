using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Web.Script.Serialization;

// Hlídač chyb z produ, krok 3 (uživatel 8. 12. 2026: „jj začni“): čtení logu na pozadí, kniha otisků (ProdErrors.cs)
// a svitek „Chyby z produ“ vlevo dole ve velínu. Plán: predani-2026-12-08/abyssa-hlidac-chyb-plan.md.
//
// Co to dělá pro uživatele: místo aby se někdo díval do logu chyb na serveru, Abyssa sama čte konec laravel.log, stejné chyby
// sloučí (otisk) a na svitek dá jen novou chybu, prudký nárůst nebo návrat staré chyby. Kredity Clauda se tu nepálí – bez AI.
//
// Zdroj: soubor (třeba lokální laravel.log) nebo `zdroj = ssh <cíl> <cesta>` – log přímo ze serveru přes ssh a ssh-agenta
// (ProdSsh.cs; heslo ani klíč Abyssa nevidí, zamčený klíč = tlačítko „Odemknout klíč“).
// Čte se jen to, co do souboru přibylo (jako `tail -F`); když soubor zkrátí rotace logu, začne se od začátku.
// Při úplně prvním spuštění (prázdná kniha) se hlídač potichu naučí chyby z posledních 20 MB logu, aby každá dávno známá
// chyba nepřišla jako „nová“.
//
// Nastavení bez programátora: %LOCALAPPDATA%\Gothelper\chyby-prod.txt (⚙ na svitku otevře Notepad; hlidac.txt je jiný
// hlídač – zaseknutí session). Data: složka chyby-prod\ vedle – otisky.tsv (kniha), hlaseni.log (záznam všeho, co hlídač
// ohlásil) a <otisk>.txt (celý poslední záznam hlášené chyby pro Kopírovat a později Rozebrat).
// Navazování po výpadku (8. 12. 2026): pozice.txt = kde v logu na serveru hlídač skončil (ukládá se spolu s knihou, aby kniha
// a místo v logu seděly k sobě), spojeni.log = kdy se připojil, odpojil, měl zamčený klíč a co dočítal (ProdSsh.cs).
// Když hlídač nečte déle než `upozornit` minut, Abyssa to řekne kartou (GuideProdWatch) – ne jen řádkem ve velínu.
partial class Abyssa {
    static readonly string prodWatchDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper");
    static readonly string prodWatchPath=Path.Combine(prodWatchDir,"chyby-prod.txt");
    static readonly string prodDataDir=Path.Combine(prodWatchDir,"chyby-prod");
    const string ProdWatchDefault=
"# Abyssa – hlídač chyb z produ (svitek „Chyby z produ“ vlevo dole ve velínu). Změny platí do pár sekund.\r\n"+
"# rezim = vypnuto | svitek\r\n"+
"rezim = vypnuto\r\n"+
"# zdroj = odkud číst log:\r\n"+
"#   soubor:  zdroj = \\\\wsl.localhost\\Ubuntu\\home\\ja\\web\\storage\\logs\\laravel.log\r\n"+
"#   server:  zdroj = ssh <server> <cesta k logu na serveru>, např. zdroj = ssh muj-server.cz /var/www/web/storage/logs/laravel.log\r\n"+
"#            (přihlášení klíčem přes ssh-agenta; heslo ke klíči Abyssa nikdy nevidí ani neukládá)\r\n"+
"zdroj =\r\n"+
"# ssh_prikaz = čím se ssh spouští: wsl.exe -e ssh (ssh a agent ve WSL) | ssh.exe (OpenSSH ve Windows)\r\n"+
"ssh_prikaz = wsl.exe -e ssh\r\n"+
"# ssh_odemknout = co pustí tlačítko „Odemknout klíč“ v terminálu, když klíč v agentovi chybí (heslo píšeš ty do terminálu)\r\n"+
"#   příklad: ssh_odemknout = ssh-add ~/.ssh/id_ed25519_server\r\n"+
"ssh_odemknout = ssh-add\r\n"+
"# upozornit = po kolika minutách bez čtení logu (spadlé spojení, zamčený klíč) dá Abyssa kartu „hlídač nečte“; 0 = nikdy\r\n"+
"upozornit = 15\r\n"+
"# dohanet = po výpadku se dočte, co v logu mezitím přibylo, nejvýš tolik MB (zbytek se přeskočí a zapíše do spojeni.log)\r\n"+
"dohanet = 50\r\n"+
"# prah a okno = prudký nárůst: stejná chyba aspoň „prah“× během „okno“ minut\r\n"+
"prah = 10\r\n"+
"okno = 10\r\n"+
"# ticho = po ohlášení nárůstu se stejná chyba znovu ohlásí nejdřív po tolika minutách\r\n"+
"ticho = 60\r\n"+
"# navrat = chyba, která byla tolik dní pryč (třeba opravená) a objevila se znovu, se ohlásí jako návrat\r\n"+
"navrat = 7\r\n"+
"# zobrazit = jak dlouho (hodiny od posledního výskytu) zůstane hlášená chyba na svitku\r\n"+
"zobrazit = 24\r\n"+
"# ignorovat = text – chyba, jejíž popisek nebo otisk ten text obsahuje, se nehlásí (řádků může být víc)\r\n"+
"#   příklad: ignorovat = Debugbar\r\n"+
"# claude = co smí Claude přes konektor (nástroje mcp__gothelper__prod_errors a mcp__gothelper__prod_error_mark):\r\n"+
"#   vypnuto = nic | cist = jen seznam chyb | oznacovat = i měnit stav (řeší se, opraveno, na později, ignorovat, hlídat);\r\n"+
"#   každá změna jde do chyby-prod\\hlaseni.log\r\n"+
"claude = cist\r\n"+
"# ukol = co udělá tlačítko Úkol u chyby:\r\n"+
"#   claude = nová session Clauda (ve složce ukol_slozka) dostane celý záznam chyby a pokyn ukol_zadani – zapíše úkol tam,\r\n"+
"#            kam patří podle tvého CLAUDE.md (úkolníček, GitHub, Jira…)\r\n"+
"#   odkaz  = otevře ho v prohlížeči; {nazev} a {popis} se nahradí, např. https://github.com/firma/web/issues/new?title={nazev}&body={popis}\r\n"+
"#   vypnuto = tlačítko Úkol se neukáže\r\n"+
"ukol = claude\r\n"+
"# ukol_slozka = složka (ve WSL), kde se session založí; prázdné = složka poslední session\r\n"+
"ukol_slozka =\r\n"+
"ukol_zadani = "+ProdTaskPromptDefault+"\r\n";
    // Výchozí pokyn je obecný (Abyssa půjde i ke kolegům a ven): kam úkol zapsat, ví Claude z CLAUDE.md a paměti uživatele.
    const string ProdTaskPromptDefault="Z hlídače chyb v Abysse: zapiš tuhle chybu z produ jako úkol tam, kam podle mých zásad patří. "+
        "Nejdřív zkontroluj, jestli tam už není (pak jen doplň komentář s počty). Napiš, co chyba znamená pro uživatele, kde v kódu je "+
        "a odkud asi pochází. Nic neopravuj ani nenasazuj, v odpovědi jen číslo nebo odkaz úkolu.";

    readonly ProdErrorBook prodBook=new ProdErrorBook();
    IProdSource prodTail;
    string prodSshCommand="wsl.exe -e ssh",prodSshUnlock="ssh-add";
    string prodClaude="cist";
    string prodMode="vypnuto",prodSource="",prodTask="claude",prodTaskFolder="",prodTaskPrompt=ProdTaskPromptDefault;
    int prodShowHours=24,prodWarnMinutes=15,prodCatchUpMb=50;
    ProdLogPosition prodPos;bool prodPosDirty;string prodPosSource="";
    bool prodDownSaid;
    DateTime prodSettingsTime;
    bool prodBookLoaded;
    double nextProdWatch,nextProdSave;
    Border prodBox;
    string prodSignature="";

    void ReadProdWatchSettings() {
        try {
            Directory.CreateDirectory(prodWatchDir);
            if(!File.Exists(prodWatchPath)) File.WriteAllText(prodWatchPath,ProdWatchDefault,new UTF8Encoding(false));
            var stamp=File.GetLastWriteTimeUtc(prodWatchPath);
            if(stamp==prodSettingsTime) return;
            prodSettingsTime=stamp;
            string mode="vypnuto",source="",sshCommand="wsl.exe -e ssh",sshUnlock="ssh-add",task="claude",taskFolder="",taskPrompt=ProdTaskPromptDefault;int threshold=10,window=10,quiet=60,back=7,show=24,warn=15,catchUp=50;
            string claude="cist";
            prodBook.IgnoreTexts.Clear();
            foreach(string raw in File.ReadAllLines(prodWatchPath,Encoding.UTF8)) {
                if(raw.TrimStart().StartsWith("#")) continue;
                int eq=raw.IndexOf('=');
                if(eq<0) continue;
                string key=raw.Substring(0,eq).Trim().ToLowerInvariant(),value=raw.Substring(eq+1).Trim();
                int n;bool num=int.TryParse(value,out n) && n>0;
                if(key=="rezim") mode=value.ToLowerInvariant();
                else if(key=="zdroj") source=value.Trim('"');
                else if(key=="claude") claude=value.ToLowerInvariant();
                else if(key=="ssh_prikaz" && value.Length>0) sshCommand=value;
                else if(key=="ssh_odemknout" && value.Length>0) sshUnlock=value;
                else if(key=="ukol" && value.Length>0) task=value.Trim('"');
                else if(key=="ukol_slozka") taskFolder=value.Trim('"').TrimEnd('/');
                else if(key=="ukol_zadani" && value.Length>0) taskPrompt=value;
                else if(key=="ignorovat" && value.Length>0) prodBook.IgnoreTexts.Add(value);
                else if(num && key=="prah") threshold=n;
                else if(num && key=="okno") window=n;
                else if(num && key=="ticho") quiet=n;
                else if(num && key=="navrat") back=n;
                else if(num && key=="zobrazit") show=n;
                else if(key=="upozornit" && int.TryParse(value,out n) && n>=0) warn=n;
                else if(num && key=="dohanet") catchUp=n;
            }
            prodBook.Threshold=threshold;prodBook.WindowMinutes=window;prodBook.QuietMinutes=quiet;prodBook.BackDays=back;prodShowHours=show;prodWarnMinutes=warn;prodCatchUpMb=catchUp;prodTask=task;prodTaskFolder=taskFolder;prodTaskPrompt=taskPrompt;
            prodMode=mode=="vypnuto"?"vypnuto":"svitek";
            prodClaude=claude=="vypnuto" || claude=="oznacovat"?claude:"cist";
            if(source!=prodSource || sshCommand!=prodSshCommand || prodMode=="vypnuto") { StopProdTail();prodSource=source;prodSshCommand=sshCommand; }
            prodSshUnlock=sshUnlock;
            prodSignature="";
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    void StopProdTail() { if(prodTail!=null) { prodTail.Stop();prodTail=null; } }

    // Volá ClaudeBridge každý snímek; práce jednou za sekundu. Čtení souboru je ve vlákně na pozadí (ProdTail), tady jen
    // převzetí hotových záznamů, kniha, záznam hlášení a svitek.
    void ProdWatchFrame() {
        if(Now<nextProdWatch) return;
        nextProdWatch=Now+1;
        ReadProdWatchSettings();
        if(!prodBookLoaded) {
            prodBookLoaded=true;
            try {
                prodBook.Load(Path.Combine(prodDataDir,"otisky.tsv"));
                // Po přepočtu otisků (sloučené duplicity) přejmenovat uložené záznamy chyb; u sloučených stačí jeden vzorek.
                foreach(var kv in prodBook.Renamed) {
                    string from=Path.Combine(prodDataDir,kv.Key+".txt"),to=Path.Combine(prodDataDir,kv.Value+".txt");
                    if(!File.Exists(from)) continue;
                    if(File.Exists(to)) File.Delete(from); else File.Move(from,to);
                }
                if(prodBook.Dirty) prodBook.Save(Path.Combine(prodDataDir,"otisky.tsv"));
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
            LoadProdPosition();
            ProdSshTail.ExportScript(prodDataDir);
        }
        if(prodMode!="vypnuto" && prodTail==null && prodSource.Length>0) {
            string target,path;
            if(ProdSshTail.TryParse(prodSource,out target,out path)) {
                try { Directory.CreateDirectory(prodDataDir); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                // Místo v logu platí jen pro stejný zdroj (jiný server nebo log = číst od konce).
                prodTail=ProdSshTail.Start(prodSshCommand,target,path,prodBook.Entries.Count==0,prodPosSource==prodSource?prodPos:null,
                    prodCatchUpMb*1024L*1024,Path.Combine(prodDataDir,"spojeni.log"));
            }
            else if(!prodSource.StartsWith("ssh")) prodTail=ProdTail.Start(prodSource,prodBook.Entries.Count==0);
        }

        if(prodTail!=null) {
            ProdTail.Item item;int taken=0;
            while(taken<2000 && prodTail.Queue.TryDequeue(out item)) {
                taken++;
                if(item.Mark!=null) {
                    if(prodPos==null || prodPosSource!=prodSource) { prodPos=new ProdLogPosition();prodPosSource=prodSource; }
                    prodPos.Mark=item.Mark;prodPos.Offset=item.Pos;prodPos.Deploy=item.Deploy??"";prodPosDirty=true;
                }
                if(item.Record==null) continue;
                var alert=prodBook.Add(item.Record,item.Learning);
                if(alert!=null) NoteProdAlert(alert,item.Record);
            }
            if(taken>0) prodSignature="";
        }
        if(prodPos!=null && prodPosSource==prodSource && prodPos.Deploy.Length>0) prodBook.LastDeploy=prodPos.Deploy;
        PollProdRequests();
        if((prodBook.Dirty || prodPosDirty) && Now>=nextProdSave) {
            nextProdSave=Now+30;
            try {
                Directory.CreateDirectory(prodDataDir);
                if(prodBook.Dirty) prodBook.Save(Path.Combine(prodDataDir,"otisky.tsv"));
                SaveProdPosition();
            }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
        UpdateProdBox();
    }

    // pozice.txt: „zdroj ⇥ značka souboru ⇥ bajt ⇥ poslední deploy“. Zapisuje se přes dočasný soubor, ať po pádu nezůstane půlka.
    void LoadProdPosition() {
        try {
            string file=Path.Combine(prodDataDir,"pozice.txt");
            if(!File.Exists(file)) return;
            var p=File.ReadAllText(file,Encoding.UTF8).TrimEnd('\r','\n').Split('\t');
            long offset;
            if(p.Length>=3 && long.TryParse(p[2],out offset)) {
                prodPosSource=p[0];prodPos=new ProdLogPosition { Mark=p[1],Offset=offset,Deploy=p.Length>3?p[3]:"" };
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    void SaveProdPosition() {
        if(!prodPosDirty || prodPos==null) return;
        string file=Path.Combine(prodDataDir,"pozice.txt"),tmp=file+".tmp";
        File.WriteAllText(tmp,prodPosSource+"\t"+prodPos.Mark+"\t"+prodPos.Offset+"\t"+prodPos.Deploy+"\r\n",new UTF8Encoding(false));
        if(File.Exists(file)) File.Replace(tmp,file,null); else File.Move(tmp,file);
        prodPosDirty=false;
    }

    // Karta „hlídač nečte“ (volá GuideFrame): hlídač je zapnutý, ale déle než `upozornit` minut nečte log (spadlé spojení,
    // zamčený klíč po vypršení 10 h). Dřív to byl jen řádek ve velínu a výpadek přes noc nikdo neviděl.
    void GuideProdWatch(HashSet<string> live) {
        var down=prodTail!=null && prodMode!="vypnuto"?prodTail.DownSince:DateTime.MinValue;
        if(down==DateTime.MinValue || prodWarnMinutes==0 || (DateTime.Now-down).TotalMinutes<prodWarnMinutes) { prodDownSaid=false;return; }
        int minutes=(int)(DateTime.Now-down).TotalMinutes;
        string text="Hlídač chyb z produ nečte log už "+(minutes<120?minutes+" min":(minutes/60)+" h")+": "+
            (prodTail.Locked?"klíč k serveru je zamčený.":"spojení se serverem nejde navázat.")+" Co mezitím padne, dočtu po připojení.";
        if(!prodDownSaid) { prodDownSaid=true;PultSay(text); }
        var hint=Hint(live,"prod-watch-down",80,text);
        if(hint==null) return;
        if(prodTail.Locked) hint.Actions.Add(new KeyValuePair<string,Action>("Odemknout klíč",delegate { UnlockProdKey(); }));
        hint.Actions.Add(new KeyValuePair<string,Action>("Záznam spojení",delegate {
            try { Process.Start("notepad.exe","\""+Path.Combine(prodDataDir,"spojeni.log")+"\""); } catch(System.ComponentModel.Win32Exception) {}
        }));
    }

    // Hlášení: řádek do hlaseni.log (co a kdy hlídač ohlásil – automatika vždy s logem) a celý záznam do <otisk>.txt.
    void NoteProdAlert(ProdErrorEntry e,ProdLogRecord r) {
        try {
            Directory.CreateDirectory(prodDataDir);
            File.AppendAllText(Path.Combine(prodDataDir,"hlaseni.log"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"\t"+r.Time.ToString("yyyy-MM-dd HH:mm:ss")+"\t"+e.AlertKind+"\t"+e.Id+"\t"+
                e.Label+"\t"+e.AlertText+"\t"+(r.DeployRevision.Length>0?r.DeployRevision:"-")+"\r\n",new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(prodDataDir,e.Id+".txt"),r.Text,new UTF8Encoding(false));
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    // Změna stavu chyby (tlačítka na svitku i Claude přes konektor). Automatika vždy s logem: řádek do hlaseni.log
    // ve stejném tvaru jako hlášení, druh „oznaceni“, v textu nový stav a kdo ho změnil.
    void MarkProdError(ProdErrorEntry e,string state,string link,string who) {
        prodBook.Mark(e,state,link,DateTime.Now);
        try {
            Directory.CreateDirectory(prodDataDir);
            File.AppendAllText(Path.Combine(prodDataDir,"hlaseni.log"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"\t-\toznaceni\t"+e.Id+"\t"+e.Label+"\t"+e.StateText()+" ("+who+")\t"+
                (prodBook.LastDeploy.Length>0?prodBook.LastDeploy:"-")+"\r\n",new UTF8Encoding(false));
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        prodSignature="";
    }

    // Konektor (connector/connect.py, nástroje mcp__gothelper__prod_errors a mcp__gothelper__prod_error_mark; rozhodnutí 14. 12. 2026): Claude
    // udržuje přehled chyb bez klikání do oken. Kniha žije v paměti Abyssy a ukládá se z ní, proto konektor do otisky.tsv
    // nepíše: pošle žádost prodchyby-<id>.txt (JSON) do mostu a Abyssa odpoví prodchyby-<id>.json. Co Claude smí, říká
    // řádek „claude“ v chyby-prod.txt (vypnuto / cist / oznacovat).
    static readonly Dictionary<string,string> prodStates=new Dictionary<string,string> {
        {"hlidat",""},{"resi","working"},{"opraveno","fixed"},{"pozdeji","later"},{"ignorovat","ignore"} };
    static string ProdStateName(string state) {
        foreach(var kv in prodStates) if(kv.Value==state) return kv.Key;
        return state;
    }

    void PollProdRequests() {
        string[] files;
        try { files=Directory.GetFiles(bridgeDir,"prodchyby-*.txt"); } catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        foreach(string file in files) {
            string key=Path.GetFileNameWithoutExtension(file).Substring(10),text;
            try {
                text=new FileInfo(file).Length<=16384?File.ReadAllText(file,Encoding.UTF8):"";
                File.Delete(file);
            } catch(IOException) { continue; } catch(UnauthorizedAccessException) { continue; }
            var answer=new Dictionary<string,object>();
            try { ProdRequest(new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(text)??new Dictionary<string,object>(),answer); }
            catch(ArgumentException) { answer["vysledek"]="vadna-zadost"; }
            catch(InvalidOperationException) { answer["vysledek"]="vadna-zadost"; }
            try {
                string path=Path.Combine(bridgeDir,"prodchyby-"+key+".json"),temp=path+".tmp";
                File.WriteAllText(temp,new JavaScriptSerializer { MaxJsonLength=4*1024*1024 }.Serialize(answer),new UTF8Encoding(false));
                if(File.Exists(path)) File.Delete(path);
                File.Move(temp,path);
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
    }

    void ProdRequest(Dictionary<string,object> req,Dictionary<string,object> answer) {
        Func<string,string> str=k => { object v;return req.TryGetValue(k,out v) && v!=null?Convert.ToString(v,System.Globalization.CultureInfo.InvariantCulture).Trim():""; };
        string action=str("akce"),folder=str("slozka");
        answer["rezim"]=prodClaude;
        answer["hlidac"]=ProdStatusLine();
        if(prodClaude=="vypnuto") { answer["vysledek"]="vypnuto";return; }
        if(action=="seznam") {
            int days;if(!int.TryParse(str("dni"),out days) || days<1) days=7;
            answer["vysledek"]="ok";answer["chyby"]=ProdErrorRows(prodBook,DateTime.Now,prodShowHours,days,true);
            answer["znamych"]=prodBook.Entries.Count;answer["posledni_deploy"]=prodBook.LastDeploy;
            return;
        }
        if(action!="oznacit") { answer["vysledek"]="vadna-zadost";return; }
        if(prodClaude!="oznacovat") { answer["vysledek"]="jen-cteni";return; }
        string state,link=str("odkaz");
        if(ProdMarkRefusal(str("stav"),ref link,out state)!=null) { answer["vysledek"]="vadna-zadost";return; }
        object raw;var ids=new List<string>();
        if(req.TryGetValue("id",out raw) && raw is System.Collections.IEnumerable && !(raw is string))
            foreach(object o in (System.Collections.IEnumerable)raw) ids.Add(Convert.ToString(o).Trim());
        var missing=new List<string>();
        var done=MarkProdErrors(ids,state,link,"Claude"+(folder.Length>0?" ("+folder+")":""),missing);
        answer["vysledek"]=done.Count>0?"ok":"nenalezeno";answer["oznaceno"]=done;answer["nenalezeno"]=missing;
    }

    // Řádky přehledu chyb: co je na svitku a k tomu chyby s hlášením nebo stavem za posledních `days` dní, nejčerstvější
    // nahoře, nejvýš 100. Společné pro konektor (prod_errors) a webový pult (WebPult.cs), ať oba ukazují totéž.
    // withFingerprint=false pro web: otisk (zpráva chyby bez čísel a e-mailů) se mimo počítač neposílá – i normalizovaná
    // zpráva může nést jméno nebo název z dat zákazníka.
    internal static List<Dictionary<string,object>> ProdErrorRows(ProdErrorBook book,DateTime now,int showHours,int days,bool withFingerprint) {
        var shown=new HashSet<string>(book.Active(now,showHours).Select(e => e.Id));
        var list=new List<Dictionary<string,object>>();
        foreach(var e in book.Entries.Values.OrderByDescending(x => x.Last)) {
            bool recent=(e.AlertKind.Length>0 || e.State.Length>0) && (now-e.Last).TotalDays<=days;
            if(!shown.Contains(e.Id) && !recent) continue;
            if(list.Count>=100) break;
            var row=new Dictionary<string,object> {
                {"id",e.Id},{"popisek",e.Label},{"misto",e.Where},{"prvni",e.First.ToString("yyyy-MM-dd HH:mm:ss")},
                {"posledni",e.Last.ToString("yyyy-MM-dd HH:mm:ss")},{"pocet",e.Count},{"za_okno",e.InWindow},{"deploy",e.FirstDeploy},
                {"druh",e.AlertKind},{"hlaseni",e.AlertText},{"hlaseno",e.AlertedAt==DateTime.MinValue?"":e.AlertedAt.ToString("yyyy-MM-dd HH:mm:ss")},
                {"stav",ProdStateName(e.State)},{"stav_text",e.StateText()},{"odkaz",e.Link},
                {"oznaceno",e.MarkedAt==DateTime.MinValue?"":e.MarkedAt.ToString("yyyy-MM-dd HH:mm:ss")},
                {"na_svitku",shown.Contains(e.Id)} };
            if(withFingerprint) row["otisk"]=e.Fingerprint;
            list.Add(row);
        }
        return list;
    }

    // Kontrola označení (konektor i web): známý stav, odkaz bez tabulátorů a nejvýš 200 znaků, „opraveno“ jen s revizí
    // opravy (7–40 hex znaků) – podle ní hlídač pozná, kdy je oprava na produ. null = v pořádku, jinak důvod česky.
    internal static string ProdMarkRefusal(string stateName,ref string link,out string state) {
        if(!prodStates.TryGetValue(stateName??"",out state)) return "Neznámý stav chyby.";
        link=(link??"").Trim();
        if(link.Length>200) link=link.Substring(0,200);
        link=link.Replace('\t',' ').Replace('\n',' ').Replace('\r',' ');
        if(state=="fixed" && !System.Text.RegularExpressions.Regex.IsMatch(link,"^[0-9a-fA-F]{7,40}$")) return "Opraveno potřebuje revizi opravy (7–40 znaků 0-9 a-f).";
        return null;
    }

    // Označí chyby podle ID (MarkProdError = záznam do hlaseni.log), uloží knihu, překreslí svitek a řekne to v pruhu hlášek.
    List<Dictionary<string,object>> MarkProdErrors(IEnumerable<string> ids,string state,string link,string who,List<string> missing) {
        var done=new List<Dictionary<string,object>>();
        foreach(string id in ids.Distinct()) {
            ProdErrorEntry e;
            if(!prodBook.Entries.TryGetValue(id,out e)) { if(missing!=null) missing.Add(id);continue; }
            MarkProdError(e,state,link,who);
            done.Add(new Dictionary<string,object> { {"id",e.Id},{"popisek",e.Label},{"stav_text",e.StateText()} });
        }
        if(done.Count>0) {
            try { Directory.CreateDirectory(prodDataDir);prodBook.Save(Path.Combine(prodDataDir,"otisky.tsv")); }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
            UpdateProdBox();
            PultSay(who+" označil "+(done.Count==1?"chybu "+done[0]["popisek"]:done.Count+" chyb")+" z produ: "+done[0]["stav_text"]+".");
        }
        return done;
    }

    string ProdStatusLine() {
        if(prodMode=="vypnuto") return "Hlídač je vypnutý (⚙ → rezim = svitek).";
        if(prodSource.Length==0) return "Nemá zdroj. ⚙ → zdroj = ssh <server> <cesta k logu> nebo cesta k souboru.";
        string target,path;
        bool ssh=ProdSshTail.TryParse(prodSource,out target,out path);
        if(!ssh && prodSource.StartsWith("ssh")) return "Zdroj nečtu: pro server napiš „ssh <server> <cesta k logu>“ (bez mezer a uvozovek v cestě).";
        string status=prodTail!=null?prodTail.Status:"";
        string name=ssh?target:Path.GetFileName(prodSource);
        return (status.Length>0?status:"Sleduji "+name)+" · "+prodBook.Entries.Count+" různých chyb od začátku sledování";
    }

    // Svitek vlevo dole ve velínu: hlavička s ⚙, stav hlídače a hlášené chyby (nejčerstvější nahoře, nejvýš 6).
    void UpdateProdBox() {
        if(prodBox==null) return;
        if(prodMode=="vypnuto" && prodBook.Entries.Count==0) { prodBox.Visibility=Visibility.Collapsed;return; }
        prodBox.Visibility=Visibility.Visible;
        var active=prodBook.Active(DateTime.Now,prodShowHours);
        string status=ProdStatusLine();
        string signature=status+"|"+string.Join(",",active.Take(6).Select(e => e.Id+e.Count+e.AlertText+e.State+e.Link));
        if(signature==prodSignature) return;
        prodSignature=signature;

        var stack=new StackPanel();
        var head=new DockPanel();
        var gear=new Button { Content="⚙",ToolTip="Nastavení hlídače chyb (Notepad): zdroj, prahy, co ignorovat",Padding=new Thickness(5,0,5,0),
            Cursor=Cursors.Hand,FontSize=11.5,Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko") };
        gear.Click+=delegate { try { Process.Start("notepad.exe","\""+prodWatchPath+"\""); } catch(System.ComponentModel.Win32Exception) {} };
        DockPanel.SetDock(gear,Dock.Right);head.Children.Add(gear);
        // „Vyčistit vše“ (rozhodnutí 9. 12. 2026): jako „Na později“ u každého řádku najednou – svitek zplaví, žádná chyba se
        // nezahazuje; kterákoli se vrátí, až ji hlídač znovu ohlásí (nárůst, návrat). Kniha se uloží hned.
        if(active.Count>0) {
            var clear=new Button { Content="Vyčistit vše",ToolTip="Všechny chyby na svitku dát „Na později“: zmizí, dokud je hlídač znovu neohlásí (nárůst nebo návrat).",
                Padding=new Thickness(6,0,6,0),Margin=new Thickness(0,0,4,0),Cursor=Cursors.Hand,FontSize=11.5,Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko") };
            clear.Click+=delegate {
                int n=prodBook.LaterAll(DateTime.Now,prodShowHours);
                try { Directory.CreateDirectory(prodDataDir);prodBook.Save(Path.Combine(prodDataDir,"otisky.tsv")); }
                catch(IOException) {} catch(UnauthorizedAccessException) {}
                prodSignature="";UpdateProdBox();
                PultSay("Svitek chyb z produ je čistý ("+n+"× Na později). Vrátí se jen to, co hlídač znovu ohlásí.");
            };
            DockPanel.SetDock(clear,Dock.Right);head.Children.Add(clear);
        }
        head.Children.Add(new TextBlock { Text="✦ Chyby z produ"+(active.Count>0?" ("+active.Count+")":""),FontFamily=new FontFamily("Palatino Linotype, Constantia, Georgia"),
            FontSize=15,Foreground=Tone("pult-titulek"),ToolTip="Nová chyba, prudký nárůst nebo návrat staré chyby z laravel.log. Bez AI, kredity se nepálí." });
        stack.Children.Add(head);
        stack.Children.Add(new TextBlock { Text=status,Foreground=PultDim,FontSize=11.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2,2,0,4) });
        if(prodTail!=null && prodTail.Locked) {
            var unlock=new Button { Content="Odemknout klíč",HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(6,0,6,0),Margin=new Thickness(2,0,0,4),
                Cursor=Cursors.Hand,FontSize=11.5,Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko"),
                ToolTip="Otevře terminál s „"+prodSshUnlock+"“ – heslo ke klíči napíšeš tam, Abyssa ho nevidí. Pak se hlídač připojí sám." };
            unlock.Click+=delegate { UnlockProdKey(); };
            stack.Children.Add(unlock);
        }
        foreach(var e in active.Take(6)) stack.Children.Add(BuildProdLine(e));
        if(active.Count>6) stack.Children.Add(new TextBlock { Text=T("… a další ")+(active.Count-6),Foreground=PultDim,FontSize=11.5,Margin=new Thickness(2,2,0,0) });
        prodBox.Child=stack;
    }

    UIElement BuildProdLine(ProdErrorEntry e) {
        var brush=e.AlertKind=="new" || e.AlertKind=="surge"?Tone("riziko-nebezpeci"):Tone("stav-ceka");   // nová a prudce rostoucí jsou stejně vážné
        var box=new StackPanel { Margin=new Thickness(2,4,0,2) };
        var text=new TextBlock { TextWrapping=TextWrapping.Wrap,ToolTip=e.Fingerprint };
        text.Inlines.Add(new System.Windows.Documents.Run(e.Label) { FontWeight=FontWeights.SemiBold,Foreground=Tone("pult-kontext"),FontSize=12 });
        text.Inlines.Add(new System.Windows.Documents.Run("  "+e.AlertText) { Foreground=brush,FontSize=12 });
        // Stav z konektoru nebo ruční: „řeší se #789“ (opravené a odložené na svitku nejsou).
        if(e.State=="working") text.Inlines.Add(new System.Windows.Documents.Run(" · "+e.StateText()) { Foreground=Tone("stav-pracuje"),FontSize=12 });
        text.Inlines.Add(new System.Windows.Documents.LineBreak());
        text.Inlines.Add(new System.Windows.Documents.Run("celkem "+e.Count+"× · naposledy "+e.Last.ToString(e.Last.Date==DateTime.Today?"HH:mm":"d. M. HH:mm")+
            (e.FirstDeploy.Length>0?" · od deploye "+e.FirstDeploy.Substring(0,Math.Min(7,e.FirstDeploy.Length)):"")) { Foreground=PultDim,FontSize=11.5 });
        box.Children.Add(text);
        var buttons=new StackPanel { Orientation=Orientation.Horizontal,Margin=new Thickness(0,2,0,0) };
        Func<string,string,Action,Button> button=(caption,tip,act) => {
            var b=new Button { Content=caption,ToolTip=tip,Padding=new Thickness(6,0,6,0),Margin=new Thickness(0,0,4,0),Cursor=Cursors.Hand,FontSize=11.5,
                Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko") };
            b.Click+=delegate { act(); };
            buttons.Children.Add(b);return b;
        };
        button("Zobrazit","Otevře celý záznam chyby (počty, od kdy, stack trace) v Notepadu – na rychlé „aha, to je tohle“.",delegate { ShowProdError(e); });
        if(prodTask!="vypnuto")
            button("Úkol",prodTask=="claude"?"Nová session Clauda zapíše chybu jako úkol (pokyn a složka v ⚙: ukol_zadani, ukol_slozka). Nic neopravuje."
                :"Otevře v prohlížeči odkaz z ⚙ (ukol) s názvem a popisem chyby; zkontroluješ a odešleš sám.",delegate { ProdErrorTask(e); });
        button("Kopírovat","Zkopíruje celý záznam chyby (i stack trace) s počty – můžeš ho vložit Claudovi.",delegate { CopyProdError(e); });
        button("Na později","Schová ji ze svitku, dokud ji hlídač znovu neohlásí (další nárůst nebo návrat).",delegate {
            MarkProdError(e,"later","","ty, svitek");UpdateProdBox(); });
        button("Ignorovat","Tuhle chybu už nikdy nehlásit (jde vrátit: v chyby-prod\\otisky.tsv smazat „ignore“ u jejího řádku).",delegate {
            MarkProdError(e,"ignore","","ty, svitek");UpdateProdBox(); });
        box.Children.Add(buttons);
        return box;
    }

    // Odemknout klíč: terminál, ve kterém člověk sám zadá heslo ke klíči (ssh-add ho předá agentovi). Přes WSL interaktivní bash,
    // aby ~/.bashrc spustil agenta na pevném socketu, kdyby po restartu WSL neběžel. Abyssa heslo nevidí ani neukládá.
    void UnlockProdKey() {
        try {
            bool wsl=prodSshCommand.StartsWith("wsl");
            string inner=prodSshUnlock+"; echo; read -p 'Hotovo, Enter zavře okno.' x";
            string cmd=wsl?"wsl.exe -e bash -ic \""+inner.Replace("\"","\\\"")+"\"":"powershell.exe -NoExit -Command "+prodSshUnlock;
            // Středník je pro wt.exe oddělovač příkazů (nová karta), proto \;.
            Process.Start(new ProcessStartInfo("wt.exe","-w 0 nt --title \"Odemknout klíč\" "+cmd.Replace(";","\\;")) { UseShellExecute=true });
            PultSay("Heslo ke klíči zadej v terminálu „Odemknout klíč“, hlídač se pak připojí sám.");
        } catch(System.ComponentModel.Win32Exception) { PultSay("Terminál nejde otevřít; spusť ve WSL „"+prodSshUnlock+"“."); }
    }

    // Celý text chyby pro Kopírovat, Zobrazit i Úkol: shrnutí (počty, od kdy, po kterém deployi) a poslední záznam z logu se stack trace.
    string ProdErrorText(ProdErrorEntry e) {
        string record="";
        try { record=File.ReadAllText(Path.Combine(prodDataDir,e.Id+".txt"),Encoding.UTF8); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return "Chyba z produ: "+e.Label+" ("+e.AlertText+(e.State.Length>0?", "+e.StateText():"")+")\n"+
            "Celkem "+e.Count+"×, poprvé "+e.First.ToString("d. M. yyyy HH:mm")+", naposledy "+e.Last.ToString("d. M. yyyy HH:mm")+
            (e.FirstDeploy.Length>0?", poprvé po deployi "+e.FirstDeploy:"")+(e.Where.Length>0?"\nMísto v kódu: "+e.Where:"")+"\nOtisk: "+e.Fingerprint+"\n\n"+record;
    }

    void CopyProdError(ProdErrorEntry e) {
        try { System.Windows.Clipboard.SetText(ProdErrorText(e));PultSay("Záznam chyby "+e.Label+" je ve schránce."); }
        catch(System.Runtime.InteropServices.ExternalException) { PultSay("Schránka je zrovna obsazená, zkus to znovu."); }
    }

    // Zobrazit: stejný text jako Kopírovat do souboru vedle záznamu a otevřít v Notepadu (stejně jako ⚙ nastavení, vlastní okno netřeba).
    void ShowProdError(ProdErrorEntry e) {
        try {
            Directory.CreateDirectory(prodDataDir);
            string path=Path.Combine(prodDataDir,"zobrazit-"+e.Id+".txt");
            File.WriteAllText(path,ProdErrorText(e).Replace("\r\n","\n").Replace("\n","\r\n"),new UTF8Encoding(false));
            Process.Start("notepad.exe","\""+path+"\"");
        } catch(IOException) { PultSay("Záznam chyby nejde otevřít."); } catch(UnauthorizedAccessException) {} catch(System.ComponentModel.Win32Exception) {}
    }

    // Úkol podle nastavení `ukol`: „claude“ = nová session se zadáním (stejná cesta jako zadání z pultu, RouteNewSession),
    // jinak odkaz se šablonou {nazev}/{popis} do prohlížeče (GitHub issue, Jira, webový formulář) – Abyssa tak není vázaná na jeden úkolníček.
    void ProdErrorTask(ProdErrorEntry e) {
        string text=ProdErrorText(e);
        if(prodTask=="claude") {
            RouteNewSession(prodTaskFolder,"Úkol z chyby",prodTaskPrompt+"\n\n"+text);
            return;
        }
        if(!prodTask.StartsWith("http://") && !prodTask.StartsWith("https://")) { PultSay("Tlačítko Úkol nemá platné nastavení (⚙ → ukol).");return; }
        // Odkaz má strop délky (servery berou kolem 8 000 znaků): stack trace se krátí, celý záznam je v Zobrazit / Kopírovat.
        if(text.Length>1800) text=text.Substring(0,1800)+"\n… (zkráceno, celý záznam v Abysse: Zobrazit / Kopírovat)";
        string title="Chyba z produ: "+e.Label;
        if(title.Length>200) title=title.Substring(0,200);
        string url=prodTask.Replace("{nazev}",Uri.EscapeDataString(title)).Replace("{popis}",Uri.EscapeDataString(text));
        try { Process.Start(url);PultSay("Úkol pro "+e.Label+" je v prohlížeči – zkontroluj a odešli."); }
        catch(System.ComponentModel.Win32Exception) { PultSay("Prohlížeč nejde otevřít."); }
    }

    // Svitek se drží dole v levém sloupci velínu (Velin.cs volá při stavbě sloupců).
    Border ProdBoxForVelin() {
        if(prodBox==null) {
            var rim=new SolidColorBrush(Color.FromArgb(70,PultRim.Color.R,PultRim.Color.G,PultRim.Color.B));rim.Freeze();
            prodBox=new Border { BorderBrush=rim,BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(10,8,10,10) };
        }
        prodSignature="";
        return prodBox;
    }
}
