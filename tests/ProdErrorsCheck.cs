using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// Kontrola rozdělení laravel.log na záznamy a otisků chyb (windows/ProdErrors.cs) bez oken a bez produ.
//   csc /out:ProdErrorsCheck.exe /main:ProdErrorsCheckEntry windows\ProdErrors.cs windows\ProdSsh.cs tests\ProdErrorsCheck.cs && ProdErrorsCheck.exe
// S cestou k opravdovému logu navíc projde celý soubor a vypíše nejčastější otisky:
//   ProdErrorsCheck.exe \\wsl.localhost\Ubuntu\home\…\storage\logs\laravel.log
// Navazování ze „serveru“ (ProdSshTail + skript) přes falešné ssh ve WSL (tests/fake-ssh.sh), složka ve WSL na pokusný log:
//   ProdErrorsCheck.exe --ssh /home/ja/gothelp/tests/fake-ssh.sh /tmp/abyssa-check
static class ProdErrorsCheckEntry {
    static int failed;

    static int Main(string[] args) {
        Console.OutputEncoding=System.Text.Encoding.UTF8;
        Records();
        Fingerprints();
        PlainMessages();
        Truncation();
        Book();
        Marks();
        Tail();
        if(args.Length>=3 && args[0]=="--ssh") SshTail(args[1],args[2]);
        else if(args.Length>0) RealLog(args[0]);
        Console.WriteLine(failed==0?"ProdErrorsCheck: OK":"ProdErrorsCheck: "+failed+" chyb");
        return failed==0?0:1;
    }

    static List<ProdLogRecord> Parse(string log,ProdLogParser p) {
        var list=new List<ProdLogRecord>();
        foreach(string line in log.Replace("\r\n","\n").Split('\n')) { var r=p.Feed(line);if(r!=null) list.Add(r); }
        var last=p.Flush();if(last!=null) list.Add(last);
        return list;
    }

    const string Sample=
"[2026-12-08 10:00:00] production.INFO: Deploy started\n"+
"[2026-12-08 10:00:05] production.INFO: Deploy: revize abc1234 (před 9f8e7d6) od Jana: Oprava; změny: app\n"+
"[2026-12-08 10:05:00] production.ERROR: Objednávka 123 nenalezena {\"exception\":\"[object] (Illuminate\\\\Database\\\\Eloquent\\\\ModelNotFoundException(code: 0): Objednávka 123 nenalezena at /var/www/html/vendor/laravel/framework/src/Illuminate/Database/Eloquent/Builder.php:621)\n"+
"[stacktrace]\n"+
"#0 /var/www/html/vendor/laravel/framework/src/Illuminate/Support/Traits/ForwardsCalls.php(23): Illuminate\\\\Database\\\\Eloquent\\\\Builder->findOrFail(123)\n"+
"#1 /var/www/html/app/Http/Controllers/OrderController.php(212): Illuminate\\\\Database\\\\Eloquent\\\\Model->forwardCallTo()\n"+
"#2 {main}\n"+
"\"} \n"+
"[2026-12-08 10:05:01] production.INFO: Něco běžného\n"+
"[2026-12-08 10:06:00] production.ERROR: Objednávka 456 nenalezena {\"exception\":\"[object] (Illuminate\\\\Database\\\\Eloquent\\\\ModelNotFoundException(code: 0): Objednávka 456 nenalezena at /var/www/html/vendor/laravel/framework/src/Illuminate/Database/Eloquent/Builder.php:621)\n"+
"[stacktrace]\n"+
"#0 /home/x/web/app/Http/Controllers/OrderController.php(212): Illuminate\\\\Database\\\\Eloquent\\\\Model->forwardCallTo()\n"+
"\"} \n"+
"[2026-12-08 10:07:00] production.CRITICAL: Nepodařilo se odeslat e-mail na jan.novak@example.cz (pokus 3) \n"+
"[2026-12-08 10:08:00] production.ERROR: SQLSTATE[HY000] [2002] Connection refused (Connection: mysql, SQL: select * from `products` where id = 5) {\"exception\":\"[object] (Illuminate\\\\Database\\\\QueryException(code: 2002): SQLSTATE[HY000] [2002] Connection refused (Connection: mysql, SQL: select * from `products` where id = 5) at /var/www/html/vendor/laravel/framework/src/Illuminate/Database/Connection.php:829)\n"+
"[stacktrace]\n"+
"#0 /var/www/html/vendor/laravel/framework/src/Illuminate/Database/Connection.php(783): x()\n"+
"\n"+
"[previous exception] [object] (PDOException(code: 2002): SQLSTATE[HY000] [2002] Connection refused at /var/www/html/app/Fake.php:1)\n"+
"[stacktrace]\n"+
"#0 /var/www/html/app/Models/Product.php(10): y()\n"+
"\"} \n"+
"[2026-12-08 10:09:00] production.WARNING: Varování se nehlídá\n"+
"[2026-12-08 10:10:00] production.ERROR: Chyba ve stránce {\"exception\":\"[object] (ErrorException(code: 0): Undefined variable $x at /var/www/html/storage/framework/views/0a1b2c3d4e.php:14)\n"+
"[stacktrace]\n"+
"#0 /var/www/html/storage/framework/views/0a1b2c3d4e.php(14): z()\n"+
"\"} ";

    static void Records() {
        var p=new ProdLogParser();
        var recs=Parse(Sample,p);
        Check(recs.Count==5,"má najít 5 chybových záznamů (ERROR, ERROR, CRITICAL, ERROR, ERROR), našel "+recs.Count);
        if(recs.Count<5) return;
        var a=recs[0];
        Check(a.Env=="production" && a.Level=="ERROR","prostředí a úroveň z hlavičky");
        Check(a.Time==new DateTime(2026,12,8,10,5,0),"čas z hlavičky");
        Check(a.Message=="Objednávka 123 nenalezena","zpráva bez kontextu JSON, je: "+a.Message);
        Check(a.ExceptionClass==@"Illuminate\Database\Eloquent\ModelNotFoundException","třída výjimky bez zdvojených lomítek, je: "+a.ExceptionClass);
        Check(a.Where=="app/Http/Controllers/OrderController.php:212","první místo v našem kódu, ne ve vendor/, je: "+a.Where);
        Check(a.DeployRevision=="abc1234","chyba nese revizi posledního deploye, je: "+a.DeployRevision);
        Check(a.Text.Contains("[stacktrace]") && a.Text.Contains("#2 {main}") && !a.Text.Contains("Něco běžného"),"text záznamu má celý stack trace a končí před dalším záznamem");
        Check(a.Label()=="ModelNotFoundException v OrderController.php:212","popisek na pult, je: "+a.Label());
        Check(recs[2].Level=="CRITICAL" && recs[2].ExceptionClass=="" && recs[2].Where=="","Log::critical bez výjimky");
        Check(recs[3].Where=="vendor/laravel/framework/src/Illuminate/Database/Connection.php:829",
              "chyba celá v knihovně: místo vyhození, ne místo z „previous exception“, je: "+recs[3].Where);
        Check(recs[3].ExceptionClass==@"Illuminate\Database\QueryException","třída hlavní výjimky, ne předchozí");
        Check(recs[4].Where=="storage/framework/views/*.php:14","zkompilovaná šablona bez hashe v názvu, je: "+recs[4].Where);

        // Proud po kouskách: poslední záznam se uzavře až dalším řádkem nebo Flush().
        var q=new ProdLogParser();
        Check(q.Feed("[2026-12-08 11:00:00] production.ERROR: A")==null,"první hlavička nic neuzavírá");
        Check(q.Feed("#0 /var/www/html/app/A.php(1): a()")==null,"pokračování nic neuzavírá");
        var closed=q.Feed("[2026-12-08 11:00:01] production.INFO: dál");
        Check(closed!=null && closed.Message=="A" && closed.Where=="","další hlavička uzavře předchozí chybu");
        Check(q.Flush()==null,"INFO se jako chyba nedrží");
        Check(q.Feed("řádek mimo záznam")==null && q.Flush()==null,"řádek bez hlavičky mimo chybu se zahodí");
    }

    static void Fingerprints() {
        var recs=Parse(Sample,new ProdLogParser());
        if(recs.Count<5) return;
        Check(recs[0].Fingerprint==recs[1].Fingerprint,"stejná chyba s jiným ID a jiným kořenem projektu má jeden otisk:\n  "+recs[0].Fingerprint+"\n  "+recs[1].Fingerprint);
        var moved=Parse(Sample.Replace("OrderController.php(212)","OrderController.php(215)"),new ProdLogParser());
        Check(moved[0].Where.EndsWith(":215") && moved[0].Fingerprint==recs[0].Fingerprint,"posunutý řádek (úprava souboru) nedělá z chyby novou");
        Check(recs[0].FingerprintId.Length==10 && recs[0].FingerprintId==recs[1].FingerprintId,"krátký otisk");
        Check(recs[0].Fingerprint!=recs[2].Fingerprint,"různé chyby, různé otisky");
        Check(!recs[2].Fingerprint.Contains("novak") && !recs[2].Fingerprint.Contains("3"),"e-mail a čísla z otisku pryč: "+recs[2].Fingerprint);
        Check(!recs[3].Fingerprint.Contains("products"),"SQL s hodnotami do otisku nepatří: "+recs[3].Fingerprint);
        Check(ProdErrorPrint.Normalize("Soubor /var/www/html/storage/app/x.pdf 'abc' neexistuje (id 5)")=="Soubor <cesta> '?' neexistuje (id #)",
              "normalizace: "+ProdErrorPrint.Normalize("Soubor /var/www/html/storage/app/x.pdf 'abc' neexistuje (id 5)"));
    }

    // Záznamy bez výjimky (Log::error z našeho kódu): otisk = zpráva, takže proměnlivé části z ní musí pryč.
    // 9. 12. 2026 svitek: 78 z 83 hlášení byla jedna chyba feedu, každá kniha = jiný otisk.
    static void PlainMessages() {
        const string g="During Google release feed generation I found a release that has no offered products! ";
        const string z="During Zbozi release feed generation I found a release that has no offered products! ";
        var recs=Parse(
"[2026-12-09 01:10:00] production.ERROR: "+g+"Vydání Babička (ID 1234)  \n"+
"[2026-12-09 01:11:00] production.ERROR: "+g+"Vydání Garfield Jím, tedy jsem (č.5) (ID 98765) {\"x\":1}\n"+
"[2026-12-09 01:12:00] production.ERROR: "+g+"Vydání Klassnyje druz'ja 2 (ID 7) \n"+
"[2026-12-09 01:13:00] production.ERROR: "+z+"Release Alone With You in the Ether: A love story (ID 55) \n"+
"[2026-12-09 01:14:00] production.ERROR: "+z+"Vydání „Malý princ“ (ID 56) \n"+
"[2026-12-09 01:15:00] production.ERROR: Nepodařilo se ověřit „Jan Novák“ jan.novak@example.cz na https://www.example.cz/kosik?id=5&token=abc \n"+
"[2026-12-09 01:16:00] production.ERROR: Nepodařilo se ověřit „Eva Malá“ eva@example.com na www.example.cz/kosik?id=9 \n",new ProdLogParser());
        Check(recs.Count==7,"7 záznamů bez výjimky, je "+recs.Count);
        if(recs.Count!=7) return;
        Check(recs[0].Fingerprint==recs[1].Fingerprint && recs[1].Fingerprint==recs[2].Fingerprint,
              "Google feed: jiné vydání (i s čárkou, závorkou, apostrofem v názvu) = stejný otisk:\n  "+recs[0].Fingerprint+"\n  "+recs[1].Fingerprint+"\n  "+recs[2].Fingerprint);
        Check(recs[3].Fingerprint==recs[4].Fingerprint,"Zboží feed: „Release …“ i „Vydání …“ = stejný otisk:\n  "+recs[3].Fingerprint+"\n  "+recs[4].Fingerprint);
        Check(recs[0].Fingerprint.EndsWith("Vydání <název> (ID #)") && !recs[0].Fingerprint.Contains("Babička"),"název vydání z otisku pryč: "+recs[0].Fingerprint);
        Check(recs[5].Fingerprint==recs[6].Fingerprint && !recs[5].Fingerprint.Contains("Novák") && !recs[5].Fingerprint.Contains("example"),
              "jméno v uvozovkách, e-mail a adresa s parametry (i bez https) z otisku pryč:\n  "+recs[5].Fingerprint+"\n  "+recs[6].Fingerprint);
        Check(recs[0].Label().StartsWith("ERROR: During Google release feed") && !recs[0].Label().Contains("Babička"),
              "popisek bez výjimky = začátek zprávy, ne jen „ERROR“: "+recs[0].Label());
        Check(ProdErrorPrint.Normalize("Release 5 selhal")=="Release # selhal","„Release“ bez (ID N) se nechá být");

        // Chyba cizí služby v JSON: jiné pořadí polí a jiný text = stejný otisk, jiný kód chyby = jiný (quest:102).
        Func<string,string> openai=body => "[2026-12-14 06:20:31] production.ERROR: OpenAI 404: {\n  \"error\": {"+body+"}\n} {\"exception\":\"[object] (RuntimeException(code: 0): OpenAI 404: {\n  \\\"error\\\": {"+
            body.Replace("\"","\\\"")+"}\n} at /var/www/html/app/Services/Ai.php:189)\n[stacktrace]\n#0 {main}\n\"} \n";
        var api=Parse(openai("\n \"message\": \"The model `a-1` is gone, see https://example.com/x\",\n \"type\": \"invalid_request_error\",\n \"param\": null,\n \"code\": \"model_not_found\"\n")+
            openai("\n \"code\": \"model_not_found\",\n \"message\": \"Jiný text\",\n \"param\": null,\n \"type\": \"invalid_request_error\"\n")+
            openai("\n \"code\": \"rate_limit\",\n \"message\": \"Jiný text\",\n \"type\": \"invalid_request_error\"\n"),new ProdLogParser());
        Check(api.Count==3 && api[0].FingerprintId==api[1].FingerprintId,"JSON s jiným pořadím polí = stejný otisk:\n  "+api[0].Fingerprint+"\n  "+api[1].Fingerprint);
        Check(api[2].FingerprintId!=api[0].FingerprintId,"jiný kód chyby = jiný otisk: "+api[2].Fingerprint);
        Check(ProdErrorBook.Renormalize(api[0].Fingerprint)==api[0].Fingerprint,"přepočet knihy otisk nemění: "+ProdErrorBook.Renormalize(api[0].Fingerprint));
        Check(ProdErrorPrint.Normalize("API 500: {\"code\":\"server_error\",\"message\":\"useknuto")=="API #: {json code=server_error}","useknutý JSON: "+ProdErrorPrint.Normalize("API 500: {\"code\":\"server_error\",\"message\":\"useknuto"));

        // Stará kniha s otisky spočítanými postaru: při načtení se přepočítají a duplicity sloučí (počty, výskyty, stav).
        string path=Path.Combine(Path.GetTempPath(),"ProdErrorsCheck-rekey.tsv");
        string old="ERROR||"+g.Trim()+" Vydání ";
        string longTitle=new string('x',200);
        File.WriteAllText(path,"# hlavička\n"+
            "aaaaaaaaaa\t2026-12-08 10:00:00\t2026-12-08 11:00:00\t1\tabc1234\t\t2026-12-08 10:00:00\tnew\tERROR\t"+old+"Babička (ID #)\n"+
            "bbbbbbbbbb\t2026-12-07 10:00:00\t2026-12-09 01:00:00\t2\tdef5678\tignore\t2026-12-09 01:00:00\tnew\tERROR\t"+old+"Fahrenheit # (ID #)\n"+
            "cccccccccc\t2026-12-08 12:00:00\t2026-12-08 12:00:00\t1\tabc1234\t\t\t\tERROR\t"+(old+longTitle).Substring(0,"ERROR||".Length+200)+"\n"+
            "eeeeeeeeee\t2026-12-08 12:00:00\t2026-12-08 12:00:00\t1\tabc1234\t\t\t\tERROR\t"+(old+new string('y',190)+" (ID ").Substring(0,"ERROR||".Length+200)+"\n"+
            "dddddddddd\t2026-12-08 12:00:00\t2026-12-08 12:00:00\t4\tabc1234\tignore\t\t\tError v A.php\tError|app/A.php|Jiná chyba\n",
            new System.Text.UTF8Encoding(false));
        var book=new ProdErrorBook();book.Load(path);
        File.Delete(path);
        Check(book.Entries.Count==2,"přepočet otisků sloučí 4 vydání (i ta s ořízlým „(ID N)“) do jednoho, je "+book.Entries.Count+" záznamů");
        var feed=book.Entries.Values.FirstOrDefault(x => x.Fingerprint.Contains("<název>"));
        Check(feed!=null && feed.Count==5 && feed.First==new DateTime(2026,12,7,10,0,0) && feed.FirstDeploy=="def5678" &&
              feed.Last==new DateTime(2026,12,9,1,0,0) && feed.State=="" && feed.Label.StartsWith("ERROR: During"),
              "sloučený záznam: součet, nejdřívější a nejpozdější výskyt, smíšený stav = hlídat, popisek ze zprávy");
        Check(feed!=null && feed.Id==recs[0].FingerprintId,"přepočtený otisk = otisk nového výskytu (další výskyt už nebude „nová chyba“)");
        Check(book.Entries.ContainsKey("dddddddddd") && book.Entries["dddddddddd"].State=="ignore","nedotčený otisk si nechá ID i stav");
        Check(book.Dirty && book.Renamed.Count==4 && !book.Renamed.ContainsKey("dddddddddd"),"přejmenovaná ID pro soubory <otisk>.txt");
    }

    static void Truncation() {
        var p=new ProdLogParser { MaxChars=200 };
        p.Feed("[2026-12-08 12:00:00] production.ERROR: Dlouhá");
        for(int i=0;i<100;i++) p.Feed("#"+i+" /var/www/html/vendor/x/Y.php(1): rekurze()");
        var r=p.Flush();
        Check(r!=null && r.Truncated && r.Text.Length<=200+20 && r.Text.EndsWith("(zkráceno)"),"dlouhý záznam se zkrátí");
    }


    // Kniha otisků (krok 3): kdy hlásit novou chybu, nárůst a návrat; ignorování, učení, uložení.
    static ProdLogRecord Rec(string msg,DateTime t,string where="app/A.php") {
        var r=new ProdLogRecord { Time=t,Level="ERROR",ExceptionClass="App\\Boom",ExceptionMessage=msg,Where=where+":1",DeployRevision="abc1234" };
        r.Fingerprint="App\\Boom|"+where+"|"+ProdErrorPrint.Normalize(msg);
        r.FingerprintId=r.Fingerprint.GetHashCode().ToString("x8");
        return r;
    }

    static void Book() {
        var t=new DateTime(2026,12,8,10,0,0);
        var b=new ProdErrorBook { Threshold=5,WindowMinutes=10,QuietMinutes=60,BackDays=7 };
        var e=b.Add(Rec("Objednávka 1",t),false);
        Check(e!=null && e.AlertKind=="new" && e.FirstDeploy=="abc1234","první výskyt = nová chyba s deployem");
        Check(b.Add(Rec("Objednávka 2",t.AddMinutes(1)),false)==null,"druhý výskyt téže chyby se nehlásí");
        ProdErrorEntry surge=null;
        for(int i=0;i<3;i++) { var x=b.Add(Rec("Objednávka 3",t.AddMinutes(2+i)),false);if(x!=null) surge=x; }
        Check(surge!=null && surge.AlertKind=="surge" && surge.AlertText=="5× za 10 min","5. výskyt v okně = nárůst, je: "+(surge==null?"nic":surge.AlertText));
        Check(b.Add(Rec("Objednávka 4",t.AddMinutes(6)),false)==null,"po hlášení nárůstu je hodinu ticho");
        var spread=new ProdErrorBook { Threshold=5,WindowMinutes=10 };
        ProdErrorEntry none=null;
        for(int i=0;i<10;i++) { var x=spread.Add(Rec("Řídká",t.AddMinutes(i*3)),false);if(x!=null && x.AlertKind=="surge") none=x; }
        Check(none==null,"10× za půl hodiny (pod prahem v každém okně) není nárůst");
        var back=b.Add(Rec("Objednávka 9",t.AddDays(8)),false);
        Check(back!=null && back.AlertKind=="back","chyba po 8 dnech ticha = návrat");

        var learn=new ProdErrorBook();
        Check(learn.Add(Rec("Stará",t),true)==null && learn.Entries.Count==1,"učení: chyba se zapíše potichu");
        Check(learn.Add(Rec("Stará",t.AddMinutes(1)),false)==null,"naučená chyba už není nová");

        var ign=new ProdErrorBook();ign.IgnoreTexts.Add("debugbar");
        Check(ign.Add(Rec("Debugbar selhal",t),false)==null,"text z nastavení „ignorovat“ chybu umlčí");
        var st=b.Add(Rec("Jiná chyba",t,"app/B.php"),false);
        st.State="ignore";
        Check(b.Add(Rec("Jiná chyba",t.AddDays(9),"app/B.php"),false)==null,"tlačítko Ignorovat umlčí i návrat");
        var later=b.Add(Rec("Odložená",t,"app/C.php"),false);
        later.State="later";
        Check(!b.Active(t,24).Contains(later),"Na později: ze svitku pryč");
        ProdErrorEntry again=null;
        for(int i=1;i<=5;i++) { var x=b.Add(Rec("Odložená",t.AddMinutes(i),"app/C.php"),false);if(x!=null) again=x; }
        Check(again==later && later.State=="" && b.Active(t.AddMinutes(5),24).Contains(later),"Na později platí jen do dalšího hlášení");
        Check(!b.Active(t.AddDays(30),24).Any(x => x.Id==e.Id) ,"stará hlášení po 24 h ze svitku zmizí");

        string path=Path.Combine(Path.GetTempPath(),"ProdErrorsCheck-otisky.tsv");
        b.Save(path);
        var loaded=new ProdErrorBook();loaded.Load(path);
        File.Delete(path);
        ProdErrorEntry l;
        Check(loaded.Entries.Count==b.Entries.Count && loaded.Entries.TryGetValue(e.Id,out l) && l.Count==b.Entries[e.Id].Count &&
              l.First==b.Entries[e.Id].First && l.FirstDeploy=="abc1234" && loaded.Entries[st.Id].State=="ignore","uložení a načtení knihy");
        Check(loaded.Add(Rec("Objednávka 10",t.AddDays(8).AddMinutes(1)),false)==null,"po načtení se známá chyba nehlásí jako nová");

        // Vyčistit vše: všechno ze svitku na později, vrátí se až s dalším hlášením.
        var clean=new ProdErrorBook();
        clean.Add(Rec("Jedna",t),false);clean.Add(Rec("Dvě",t,"app/D.php"),false);clean.Dirty=false;
        Check(clean.Active(t,24).Count==2 && clean.LaterAll(t,24)==2 && clean.Active(t,24).Count==0 && clean.Dirty,"Vyčistit vše schová celý svitek");
        Check(clean.Entries.Values.All(x => x.State=="later"),"Vyčistit vše = stav later (jako Na později)");
    }


    // Čtení souboru na pozadí (ProdTail): učení z konce logu, nové řádky, uzavření po tichu, rotace logu.
    static void Tail() {
        string path=Path.Combine(Path.GetTempPath(),"ProdErrorsCheck-tail.log");
        Func<string,string> line=msg => "[2026-12-08 13:00:00] production."+msg+"\n";
        File.WriteAllText(path,"napůl řádek z dřívějška\n"+line("ERROR: Stará chyba")+line("INFO: dál"));
        var tail=ProdTail.Start(path,true);
        Func<int,List<ProdTail.Item>> wait=ms => { System.Threading.Thread.Sleep(ms);var got=new List<ProdTail.Item>();ProdTail.Item it;
            while(tail.Queue.TryDequeue(out it)) got.Add(it);return got; };
        var a=wait(1000);
        Check(a.Count==1 && a[0].Learning && a[0].Record.Message=="Stará chyba","při prvním spuštění se konec logu naučí potichu ("+a.Count+")");
        File.AppendAllText(path,line("ERROR: Nová chyba")+line("INFO: dál"));
        var b=wait(3000);
        Check(b.Count==1 && !b[0].Learning && b[0].Record.Message=="Nová chyba","nový řádek = hlášený záznam ("+b.Count+")");
        File.AppendAllText(path,line("CRITICAL: Poslední v proudu"));
        var c=wait(7000);
        Check(c.Count==1 && c[0].Record.Message=="Poslední v proudu","poslední chyba se po chvíli ticha uzavře sama ("+c.Count+")");
        File.WriteAllText(path,line("ERROR: Po rotaci")+line("INFO: dál"));
        var d=wait(3000);
        Check(d.Count==1 && d[0].Record.Message=="Po rotaci" && !d[0].Learning,"zkrácený soubor (rotace) se čte od začátku ("+d.Count+")");
        tail.Stop();
        System.Threading.Thread.Sleep(2500);
        try { File.Delete(path); } catch(IOException) {}
    }

    // Čtení „ze serveru“ (ProdSshTail + ServerScript) přes falešné ssh: navázání po zastavení, rotace s gzipem (i se stejným
    // inode), strop dohánění a rotace za běhu. Log leží ve WSL (tail -F na \\wsl.localhost spolehlivě funguje jen zevnitř).
    static void SshTail(string fakeSsh,string wslDir) {
        string unc=@"\\wsl.localhost\Ubuntu"+wslDir.Replace('/','\\');
        Directory.CreateDirectory(unc);
        foreach(string f in Directory.GetFiles(unc)) File.Delete(f);
        string log=Path.Combine(unc,"laravel.log"),wslLog=wslDir.TrimEnd('/')+"/laravel.log",conn=Path.Combine(unc,"spojeni.log");
        Func<string,string> line=msg => "[2026-12-08 13:00:00] production."+msg+"\n";
        Action<string> append=text => File.AppendAllText(log,text);
        File.WriteAllText(log,line("ERROR: Stará A")+line("INFO: dál"));
        ProdLogPosition pos=null;
        ProdSshTail tail=null;
        Func<ProdLogPosition,long,ProdSshTail> start=(from,cap) => ProdSshTail.Start("wsl.exe -e "+fakeSsh,"server",wslLog,false,from,cap,conn);
        // Vybere frontu: hotové chyby vrátí, místo v logu si zapamatuje (jako ProdWatch).
        Func<int,List<string>> wait=ms => {
            var got=new List<string>();
            var until=DateTime.Now.AddMilliseconds(ms);
            while(DateTime.Now<until) {
                ProdTail.Item it;
                while(tail.Queue.TryDequeue(out it)) {
                    if(it.Mark!=null) pos=new ProdLogPosition { Mark=it.Mark,Offset=it.Pos,Deploy=it.Deploy??"" };
                    if(it.Record!=null) got.Add(it.Record.Message);
                }
                System.Threading.Thread.Sleep(100);
            }
            return got;
        };
        Action stopTail=delegate { tail.Stop();System.Threading.Thread.Sleep(500);wait(300); };

        tail=start(null,50L*1024*1024);
        var a=wait(4000);
        Check(a.Count==0 && pos!=null && pos.Offset==new FileInfo(log).Length,"první připojení bez místa čte od konce ("+string.Join(",",a)+", pozice "+(pos==null?"-":pos.Offset.ToString())+")");
        append(line("ERROR: Nová B")+line("INFO: dál"));
        var b=wait(5000);
        Check(b.SequenceEqual(new[] { "Nová B" }),"nová chyba za běhu ("+string.Join(",",b)+")");
        Check(pos!=null && pos.Offset==new FileInfo(log).Length,"místo v logu = konec souboru po přečtení");
        stopTail();

        append(line("ERROR: Výpadek C")+line("CRITICAL: Výpadek D"));
        tail=start(pos,50L*1024*1024);
        var c=wait(6000);
        Check(c.SequenceEqual(new[] { "Výpadek C","Výpadek D" }),"po výpadku se dočte, co přibylo, a nic dvakrát ("+string.Join(",",c)+")");
        stopTail();

        append(line("ERROR: Před rotací E"));
        RunWsl("cd '"+wslDir+"' && mv laravel.log laravel.log.1 && gzip laravel.log.1");
        File.WriteAllText(log,line("ERROR: Po rotaci F"));
        tail=start(pos,50L*1024*1024);
        var d=wait(6000);
        Check(d.SequenceEqual(new[] { "Před rotací E","Po rotaci F" }),"rotace během výpadku: zbytek starého souboru + nový ("+string.Join(",",d)+")");
        stopTail();

        var filler=new System.Text.StringBuilder();
        while(filler.Length<1600*1024) filler.Append(line("INFO: výplň výplň výplň výplň výplň výplň"));
        append(line("ERROR: Ztracená G")+filler.ToString()+line("ERROR: Za stropem H"));
        tail=start(pos,1024*1024);
        var e=wait(6000);
        Check(e.SequenceEqual(new[] { "Za stropem H" }),"nad strop dohánění se přeskočí ("+string.Join(",",e)+")");
        Check(File.ReadAllText(conn).Contains("PŘESKOČENO"),"přeskočení je v spojeni.log");
        RunWsl("cd '"+wslDir+"' && mv laravel.log laravel.log.1");
        System.Threading.Thread.Sleep(300);
        File.WriteAllText(log,line("ERROR: Rotace za běhu I"));
        var f2=wait(9000);
        Check(f2.Contains("Rotace za běhu I"),"rotace za běhu: nový soubor se čte ("+string.Join(",",f2)+")");
        Check(File.ReadAllText(conn).Contains("\trotace\t"),"rotace za běhu je v spojeni.log");
        stopTail();
        Console.WriteLine("spojeni.log:\n"+File.ReadAllText(conn));
    }

    static void RunWsl(string cmd) {
        var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("wsl.exe","-e sh -c \""+cmd+"\"") { UseShellExecute=false,CreateNoWindow=true });
        p.WaitForExit();
    }

    // Projde opravdový log: počet chyb musí sedět s počtem hlaviček, vypíše nejčastější otisky.
    static void RealLog(string path) {
        var p=new ProdLogParser();
        var counts=new Dictionary<string,int>();var labels=new Dictionary<string,string>();
        int records=0,headers=0;
        var hdr=new System.Text.RegularExpressions.Regex(@"^\[\d{4}-\d\d-\d\d[ T]\d\d:\d\d:\d\d[^\]]*\] [\w-]+\.(ERROR|CRITICAL|ALERT|EMERGENCY):");
        var t0=DateTime.Now;
        Action<ProdLogRecord> add=delegate(ProdLogRecord r) {
            records++;int c;counts.TryGetValue(r.Fingerprint,out c);counts[r.Fingerprint]=c+1;
            if(!labels.ContainsKey(r.Fingerprint)) labels[r.Fingerprint]=r.Label()+"  ·  "+r.Fingerprint;
        };
        foreach(string line in File.ReadLines(path)) {
            if(hdr.IsMatch(line)) headers++;
            var r=p.Feed(line);if(r!=null) add(r);
        }
        var last=p.Flush();if(last!=null) add(last);
        Check(records==headers,"každá chybová hlavička = jeden záznam ("+records+" vs "+headers+")");
        Console.WriteLine(records+" chyb, "+counts.Count+" otisků, "+(int)(DateTime.Now-t0).TotalMilliseconds+" ms");
        foreach(var kv in counts.OrderByDescending(k => k.Value).Take(15)) {
            string l=labels[kv.Key];if(l.Length>220) l=l.Substring(0,220);
            Console.WriteLine(kv.Value.ToString().PadLeft(6)+"  "+l);
        }
    }

    // Stavy z konektoru (14. 12. 2026): řeší se / opraveno + odkaz, uložení s novými sloupci, slučování otisků.
    static ProdLogRecord RecAt(string msg,DateTime t,string deploy) { var r=Rec(msg,t);r.DeployRevision=deploy;return r; }

    static void Marks() {
        var t=new DateTime(2026,12,14,10,0,0);
        var b=new ProdErrorBook();
        var e=b.Add(RecAt("Fio",t,"aaaaaaa1"),false);
        b.Mark(e,"fixed","61d04cb5e",t);
        Check(e.MarkedDeploy=="aaaaaaa1" && e.StateText()=="opraveno 61d04cb5e","opraveno si pamatuje deploy při označení");
        Check(b.Active(t,24).Count==0,"opravená chyba zhasne ze svitku");
        Check(b.Add(RecAt("Fio",t.AddMinutes(5),"aaaaaaa1"),false)==null && e.State=="fixed","výskyt před nasazením opravy se nehlásí");
        var back=b.Add(RecAt("Fio",t.AddHours(2),"bbbbbbb2"),false);
        Check(back!=null && back.AlertKind=="regress" && back.AlertText=="vrátila se po opravě 61d04cb5e" && back.State=="",
              "výskyt po novějším deployi = návrat po opravě, je: "+(back==null?"nic":back.AlertKind+" "+back.AlertText));

        var c=b.Add(RecAt("Meta",t,"16fd23d7e1"),false);
        b.Mark(c,"fixed","16fd23d7e",t);
        var again=b.Add(RecAt("Meta",t.AddMinutes(1),"16fd23d7e1"),false);
        Check(again!=null && again.AlertKind=="regress","oprava už nasazená (deploy = revize opravy): další výskyt se hlásí");

        var w=b.Add(RecAt("Redis",t,"aaaaaaa1"),false);
        b.Mark(w,"working","#321",t);
        Check(b.Active(t,24).Contains(w) && w.StateText()=="řeší se #321","řeší se zůstává na svitku s odkazem");
        b.Mark(w,"","",t);
        Check(w.State=="" && w.Link=="","hlídat stav i odkaz vrátí");
        b.Mark(w,"working","#321",t);

        string path=Path.Combine(Path.GetTempPath(),"ProdErrorsCheck-marks.tsv");
        b.Save(path);
        var l=new ProdErrorBook();l.Load(path);
        var lw=l.Entries[w.Id];var lc=l.Entries[back.Id];
        Check(lw.State=="working" && lw.Link=="#321" && lw.MarkedAt==t && lw.MarkedDeploy=="aaaaaaa1","uložení a načtení stavu s odkazem");
        Check(lc.AlertKind=="regress" && lc.AlertText=="vrátila se po opravě 61d04cb5e","návrat po opravě přežije uložení");
        // Starý formát (10 sloupců) se načte, nový sloupec je prázdný.
        File.WriteAllText(path,"x\nffffffffff\t2026-12-08 10:00:00\t2026-12-08 11:00:00\t1\tabc1234\tlater\t\tnew\tERROR\tError|app/F.php|F\n");
        l=new ProdErrorBook();l.Load(path);
        Check(l.Entries.ContainsKey("ffffffffff") && l.Entries["ffffffffff"].State=="later" && l.Entries["ffffffffff"].Link=="","starý TSV bez nových sloupců");
        // Slučování: shodný stav zůstane, odkaz z naposledy označeného.
        string old="ERROR||During Google release feed Vydání ";
        File.WriteAllText(path,"#\n"+
            "aaaaaaaaaa\t2026-12-08 10:00:00\t2026-12-08 11:00:00\t1\tabc1234\tworking\t\tnew\tERROR\t"+old+"Babička (ID #)\t#1\t2026-12-10 10:00:00\t\n"+
            "bbbbbbbbbb\t2026-12-07 10:00:00\t2026-12-09 01:00:00\t2\tdef5678\tworking\t\tnew\tERROR\t"+old+"Fahrenheit # (ID #)\t#789\t2026-12-12 10:00:00\tdef5678\n");
        l=new ProdErrorBook();l.Load(path);
        File.Delete(path);
        var m=l.Entries.Values.FirstOrDefault();
        Check(l.Entries.Count==1 && m.State=="working" && m.Link=="#789" && m.MarkedDeploy=="def5678","sloučení: stav i nejnovější odkaz zůstanou");
        Check(ProdErrorBook.SameRevision("16fd23d","16fd23d7e") && !ProdErrorBook.SameRevision("16fd23","16fd23d7e"),"shoda revizí od 7 znaků");
    }

    static void Check(bool ok,string what) { if(!ok) { failed++;Console.WriteLine("CHYBA: "+what); } }
}
