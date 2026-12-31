using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Kontrola webového pultu (windows/WebPult.cs) bez spuštění Abyssy: čtení nastavení, kdo smí dovnitř, a skutečný server
// na volném portu 127.0.0.1 – odmítnutí bez Tailscale a cizího loginu, stránka s ochrannými hlavičkami, stav, SSE,
// akce (krok 2: jen v režimu ovladat, ochrana proti podvrženému požadavku, pravidla odpovědí a zpráv), vypnutí za běhu a záznam.
// Překládá se se všemi zdroji windows/*.cs a přepínačem /main:WebPultCheckEntry:
//   WebPultCheck.exe <složka windows\webovy-pult> <složka tests\pult-stav>
// Pouští ji tests/webovy_pult_check.py. Příklady tests/pult-stav jsou společné s pultem na Macu (tests/test_pult_stav.py):
// tytéž soubory mostu musí na obou stranách dát tytéž řádky.
partial class Abyssa {
    static void WebExpect(bool ok,string what) { if(!ok) throw new Exception("WebPultCheck: "+what); }

    // Časy v příkladu: {ts-300} = číslo, {-300} = 14:05, {d-300} = i s datem; sekundy proti „teď“.
    static object ExampleValue(object value,DateTime now) {
        var list=value as System.Collections.ArrayList;
        if(list!=null) return list.Cast<object>().Select(v => ExampleValue(v,now)).ToArray();
        return value is string?Regex.Replace((string)value,@"\{(ts|d|)(-?\d+)\}",m => {
            DateTime at=now.AddSeconds(int.Parse(m.Groups[2].Value));
            return m.Groups[1].Value=="ts"?new DateTimeOffset(at).ToUnixTimeSeconds().ToString():at.ToLocalTime().ToString(m.Groups[1].Value=="d"?"d. M. HH:mm":"HH:mm");
        }):value;
    }
    public static int WebPultExamplesMain(string folder) {
        var bad=new List<string>();var json=new JavaScriptSerializer();
        words=new Dictionary<string,string>();wordPrefixes=new List<KeyValuePair<string,string>>();   // česky bez ohledu na nastavení počítače
        var files=Directory.GetFiles(folder,"*.json");
        if(files.Length<4) bad.Add("chybí příklady: "+folder);
        foreach(string path in files) {
            var example=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path,Encoding.UTF8));
            // Konstruktor by spustil celou Abyssu; vezme se prázdný objekt a doplní se prázdné seznamy (jako PultAlarmCheck.cs).
            var a=(Abyssa)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Abyssa));
            foreach(var f in typeof(Abyssa).GetFields(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public))
                if(f.FieldType.IsGenericType && f.FieldType.GetConstructor(Type.EmptyTypes)!=null && f.GetValue(a)==null) f.SetValue(a,Activator.CreateInstance(f.FieldType));
            typeof(Abyssa).GetField("clock",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(a,System.Diagnostics.Stopwatch.StartNew());
            string bridge=Path.Combine(Path.GetTempPath(),"abyssa-webpultcheck-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(bridge);
            typeof(Abyssa).GetField("bridgeDir",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(a,bridge);
            try { a.WebPultExample(Path.GetFileName(path),example,bridge,bad); } finally { Directory.Delete(bridge,true); }
        }
        foreach(string b in bad) Console.WriteLine("CHYBA: "+b);
        return bad.Count==0?0:1;
    }
    void WebPultExample(string title,Dictionary<string,object> example,string bridge,List<string> bad) {
        projectsRead=1e9;pultLoadedAway=true;   // nečíst projekty ani odložené řádky tohoto počítače
        healthStall=10;healthCommand=20;healthSettingsTime=File.GetLastWriteTimeUtc(healthPath);   // ani jeho nastavení hlídače
        DateTime now=DateTime.UtcNow;now=now.AddTicks(-(now.Ticks%TimeSpan.TicksPerMinute));
        foreach(var file in (Dictionary<string,object>)example["soubory"]) {
            var data=(Dictionary<string,object>)file.Value;string path=Path.Combine(bridge,file.Key);
            File.WriteAllText(path,(string)ExampleValue(data["text"],now),new UTF8Encoding(false));
            DateTime at=now.AddSeconds(Convert.ToInt32(data["cas"]));File.SetCreationTimeUtc(path,at);File.SetLastWriteTimeUtc(path,at);
        }
        // Totéž pořadí jako PollBridge (ClaudeBridge.cs), jen bez oken, karet a ukládání nastavení.
        var seen=new HashSet<string>();
        foreach(string file in Directory.GetFiles(bridge,"session-*.txt")) NoteSession(file,File.ReadAllLines(file),File.GetLastWriteTimeUtc(file),seen);
        foreach(string file in Directory.GetFiles(bridge,"child-*.txt")) NoteChild(file);
        SettleStates();
        foreach(string key in ((System.Collections.ArrayList)example["pracuje"]).Cast<string>()) claudeStatus[key]=new KeyValuePair<DateTime,string>(DateTime.UtcNow,"busy");
        openAsks=ReadAsks();HealthFrame();
        foreach(var part in new[]{"ceka","session"}) {
            var rows=part=="ceka"?PultItems().Select(WebPultWaitingRow).ToList():ShownSessions().Select(WebPultSessionRow).ToList();
            var wanted=((System.Collections.ArrayList)example[part]).Cast<Dictionary<string,object>>().ToList();
            string order=string.Join(",",rows.Select(r => (string)r["key"])),expected=string.Join(",",wanted.Select(r => (string)r["key"]));
            if(order!=expected) { bad.Add(title+" "+part+": pořadí "+order+", má být "+expected);continue; }
            var json=new JavaScriptSerializer();
            for(int i=0;i<rows.Count;i++) foreach(var field in wanted[i]) {
                string got=json.Serialize(rows[i][field.Key]),want=json.Serialize(ExampleValue(field.Value,now));
                if(got!=want) bad.Add(title+" "+part+" "+wanted[i]["key"]+" "+field.Key+": "+got+", má být "+want);
            }
        }
    }

    public static int WebPultCheckMain(string pageDir) {
        // Nastavení: výchozí vypnuto, překlep v režimu = vypnuto, čeština s háčky, loginy bez ohledu na velikost písmen.
        var set=ParseWebPultSettings("");
        WebExpect(set.Mode=="vypnuto" && !set.On && set.Port==WebPultDefaultPort,"bez souboru má být vypnuto na výchozím portu");
        WebExpect(ParseWebPultSettings("rezim=cist").On,"rezim=cist zapíná");
        WebExpect(ParseWebPultSettings("režim=Číst").Mode=="cist","režim=Číst s háčky");
        WebExpect(!ParseWebPultSettings("rezim=zapnuto").On,"neznámý režim = vypnuto");
        WebExpect(ParseWebPultSettings("port=80").Port==WebPultDefaultPort,"port pod 1024 se nepřijme");
        set=ParseWebPultSettings("# komentář\r\nrezim=cist\r\nport=47391\r\nloginy=Ja@example.com, druhy@example.com\r\n");
        WebExpect(set.Port==47391 && set.Logins.Count==2 && set.Logins.Contains("ja@example.com"),"loginy a port");
        WebExpect(ParseWebPultSettings("#rezim=cist").Mode=="vypnuto","zakomentovaný řádek neplatí");

        // Kdo smí.
        WebExpect(WebPultRefusal(set,"")!=null,"bez hlavičky Tailscale se nepouští");
        WebExpect(WebPultRefusal(set,"cizi@example.com")!=null,"cizí login se nepouští");
        WebExpect(WebPultRefusal(set,"JA@example.com")==null,"povolený login projde");
        WebExpect(WebPultRefusal(ParseWebPultSettings("loginy=ja@example.com"),"ja@example.com")!=null,"vypnutý pult nepouští nikoho");

        // Akce: ochrana proti požadavku z cizí stránky (CSRF).
        string host="pc.tailnet.ts.net";
        WebExpect(WebPultForgery("1","application/json; charset=utf-8","same-origin","https://"+host,host)==null,"naše stránka projde");
        WebExpect(WebPultForgery("1","application/json",null,null,host)==null,"bez Origin a Sec-Fetch-Site (starší prohlížeč) projde");
        WebExpect(WebPultForgery(null,"application/json","same-origin","https://"+host,host)!=null,"bez X-Abyssa-Pult ne");
        WebExpect(WebPultForgery("1","text/plain","same-origin","https://"+host,host)!=null,"formulář (text/plain) ne");
        WebExpect(WebPultForgery("1","application/json","cross-site","https://"+host,host)!=null,"cizí stránka ne");
        WebExpect(WebPultForgery("1","application/json","same-origin","https://zlo.example",host)!=null,"cizí Origin ne");
        // Pravidla odpovědí: povolení jen jednou a po potvrzení, navržený mail po druhém klepnutí, výřez jen na PC.
        var perm=new[]{"Povolit","Povolit vždy","Zamítnout"};
        WebExpect(WebPultAnswerRefusal(perm,true,false,"option","Povolit",false)!=null,"povolení bez druhého klepnutí ne");
        WebExpect(WebPultAnswerRefusal(perm,true,false,"option","Povolit",true)==null,"povolení po potvrzení ano");
        WebExpect(WebPultAnswerRefusal(perm,true,false,"option","Povolit vždy",true)!=null,"Povolit vždy z webu ne");
        WebExpect(WebPultAnswerRefusal(perm,true,false,"option","Zamítnout",false)==null,"Zamítnout hned");
        WebExpect(WebPultAnswerRefusal(perm,true,false,"option","Smazat vše",true)!=null,"volba, která na kartě není, ne");
        WebExpect(WebPultAnswerRefusal(perm,true,false,"text","dělej to jinak",false)==null,"vlastní text u povolení = nepovolit + pokyn");
        WebExpect(WebPultAnswerRefusal(new[]{"Povolit","Zamítnout"},false,false,"option","Povolit",false)==null,"otázka ask jedním klepnutím");
        WebExpect(WebPultAnswerRefusal(new[]{"Odeslat","Zamítnout"},false,true,"option","Odeslat",false)!=null,"navržený mail bez potvrzení neodejde");
        WebExpect(WebPultAnswerRefusal(new[]{"Odeslat","Zamítnout"},false,true,"option","Odeslat",true)==null,"navržený mail po druhém klepnutí odejde");
        var boxes=new List<string>{"gmail"};
        WebExpect(WebPultNewMailRefusal("send",boxes,"gmail","a@b.cz","Ahoj","Text",true)==null,"nový mail po potvrzení");
        WebExpect(WebPultNewMailRefusal("send",boxes,"gmail","a@b.cz","Ahoj","Text",false)!=null,"nový mail bez potvrzení ne");
        WebExpect(WebPultNewMailRefusal("read",boxes,"gmail","a@b.cz","Ahoj","Text",true)!=null,"nový mail jen v režimu send");
        WebExpect(WebPultNewMailRefusal("send",boxes,"gmail:soukromy","a@b.cz","Ahoj","Text",true)!=null,"jen přihlášená schránka");
        WebExpect(WebPultNewMailRefusal("send",boxes,"gmail","","Ahoj","Text",true)!=null,"Komu povinné");
        WebExpect(WebPultAnswerRefusal(new string[0],false,false,"declined","",false)==null,"snímek: Nefotit ano");
        WebExpect(WebPultAnswerRefusal(new string[0],false,false,"shot","C:\\x.png",false)!=null,"snímek: cesta z webu ne");
        WebExpect(WebPultAnswerRefusal(perm,true,false,"terminal","",false)!=null,"neznámý druh ne");
        WebExpect(WebPultMessageRefusal("ahoj")==null && WebPultMessageRefusal("  ")!=null,"zpráva / prázdná");
        WebExpect(WebPultTypeRefusal("ahoj",null)==null && WebPultTypeRefusal(null,"Escape")==null,"terminál: text nebo klávesa");
        WebExpect(WebPultTypeRefusal("ahoj","Enter")!=null && WebPultTypeRefusal(null,null)!=null,"terminál: obojí / nic ne");
        WebExpect(WebPultTypeRefusal(null,"C-c")!=null && WebPultTypeRefusal(null,"Enter; rm")!=null,"terminál: jen klávesy ze seznamu");
        WebExpect(WebPultMessageRefusal("!rm -rf ~")!=null && WebPultMessageRefusal("/clear")!=null,"! a / z webu ne");
        WebExpect(WebPultMessagesRefusal("off","skryt","",false)!=null && WebPultMessagesRefusal("read","skryt","",false)==null,"komunikace: vypnutá / skrýt jde i ve čtení");
        WebExpect(WebPultMessagesRefusal("read","odeslat","ahoj",true)!=null && WebPultMessagesRefusal("read","navrh","",false)!=null,"komunikace: ve čtení nic neodejde");
        WebExpect(WebPultMessagesRefusal("send","odeslat","ahoj",false)!=null && WebPultMessagesRefusal("send","odeslat","ahoj",true)==null,"komunikace: odeslat jen potvrzené");
        WebExpect(WebPultMessagesRefusal("send","odeslat","  ",true)!=null && WebPultMessagesRefusal("send","smazat","",true)!=null,"komunikace: prázdné / neznámé ne");
        // Chyby z produ (plán §7): nastavení, pravidla označení z webu, řádky bez otisku.
        WebExpect(ParseWebPultSettings("rezim=cist").ProdErrors=="cist","chyby: výchozí cist");
        WebExpect(ParseWebPultSettings("chyby=Označovat").ProdErrors=="oznacovat","chyby: označovat s háčky");
        WebExpect(ParseWebPultSettings("chyby=zapnuto").ProdErrors=="vypnuto","chyby: překlep = vypnuto");
        WebExpect(WebPultProdRefusal("cist","pozdeji",true)!=null,"chyby: ve čtení nic neoznačí");
        WebExpect(WebPultProdRefusal("oznacovat","pozdeji",false)==null && WebPultProdRefusal("oznacovat","resi",false)==null,"chyby: Na později / Řeší se hned");
        WebExpect(WebPultProdRefusal("oznacovat","ignorovat",false)!=null && WebPultProdRefusal("oznacovat","ignorovat",true)==null,"chyby: Ignorovat po potvrzení");
        WebExpect(WebPultProdRefusal("oznacovat","opraveno",false)!=null,"chyby: Opraveno bez potvrzení ne");
        string link="ne-revize",st;
        WebExpect(ProdMarkRefusal("opraveno",ref link,out st)!=null,"chyby: Opraveno bez revize ne");
        link=" 16fd23d7e ";
        WebExpect(ProdMarkRefusal("opraveno",ref link,out st)==null && st=="fixed" && link=="16fd23d7e","chyby: Opraveno s revizí");
        link="#1468\tx";
        WebExpect(ProdMarkRefusal("resi",ref link,out st)==null && st=="working" && link=="#1468 x","chyby: odkaz bez tabulátoru");
        WebExpect(ProdMarkRefusal("smazat",ref link,out st)!=null,"chyby: neznámý stav ne");
        var book=new ProdErrorBook();
        var now=new DateTime(2026,12,20,15,0,0);
        book.Entries["a1"]=new ProdErrorEntry { Id="a1",Label="QueryException v OrderController.php:212",Fingerprint="QueryException|app/x.php|jan.novak tajne",
            First=now.AddHours(-2),Last=now.AddMinutes(-5),Count=3,AlertKind="new",AlertText="nová chyba" };
        book.Entries["b2"]=new ProdErrorEntry { Id="b2",Label="stará",Fingerprint="x",First=now.AddDays(-30),Last=now.AddDays(-20),Count=1,AlertKind="new" };
        var rows=ProdErrorRows(book,now,24,7,false);
        WebExpect(rows.Count==1 && (string)rows[0]["id"]=="a1" && (bool)rows[0]["na_svitku"],"chyby: na webu jen čerstvá chyba ze svitku");
        WebExpect(!rows[0].ContainsKey("otisk"),"chyby: otisk na web nejde");
        WebExpect(ProdErrorRows(book,now,24,7,true)[0].ContainsKey("otisk"),"chyby: konektor otisk dostane");

        // Skutečný server.
        var probe=new TcpListener(IPAddress.Loopback,0);probe.Start();int port=((IPEndPoint)probe.LocalEndpoint).Port;probe.Stop();
        set=ParseWebPultSettings("rezim=cist\nport="+port+"\nloginy=ja@example.com");
        string log=Path.Combine(Path.GetTempPath(),"webovy-pult-check-"+port+".tsv");
        var server=new WebPultServer(set,pageDir,log);
        string error=server.Start();
        WebExpect(error==null,"server nenastartoval: "+error);
        try {
            server.Publish("{\"waiting\":[],\"sessions\":[{\"name\":\"zkouška\"}],\"quests\":[]}");
            string url="http://127.0.0.1:"+port;
            WebExpect(Get(url+"/",null).Code==403,"bez Tailscale 403");
            WebExpect(Get(url+"/",null).Body.Contains("Tailscale"),"odmítnutí vysvětlí proč");
            var foreign=Get(url+"/stav","cizi@example.com");
            WebExpect(foreign.Code==403 && foreign.Body.Contains("cizi@example.com"),"cizí login 403 a ukáže login k přidání");
            var page=Get(url+"/","ja@example.com");
            WebExpect(page.Code==200 && page.Body.Contains("/app.js"),"stránka pro povolený login");
            WebExpect((page.Csp??"").Contains("default-src 'none'") && (page.Csp??"").Contains("script-src 'self'"),"Content-Security-Policy");
            WebExpect(Get(url+"/app.js","ja@example.com").Code==200 && Get(url+"/app.css","ja@example.com").Code==200,"skript a styl");
            // PWA (krok 3): každý vydávaný soubor ve složce je a jde stáhnout; manifest míří na existující ikony; stránka odkazuje na manifest.
            foreach(var f in WebPultServer.WebPultStaticFiles.Keys) WebExpect(Get(url+"/"+f,"ja@example.com").Code==200,"soubor stránky "+f);
            // Stránka v jazyce Abyssy: překlad, když je; jinak základní český soubor. Jazyk je ze souboru nastavení, nesmí vyvést ze složky.
            WebExpect(WebPultServer.WebPultPageFile(pageDir,"slova.txt","en")=="slova-en.txt" && WebPultServer.WebPultPageFile(pageDir,"manifest.webmanifest","en")=="manifest-en.webmanifest","anglický slovník a manifest");
            foreach(string lang in new[]{"cs","de","","..\\x"}) WebExpect(WebPultServer.WebPultPageFile(pageDir,"slova.txt",lang)=="slova.txt","bez překladu česky: "+lang);
            WebExpect(WebPultServer.WebPultPageFile(pageDir,"app.js","en")=="app.js","kód stránky je společný");
            string manifest=Get(url+"/manifest.webmanifest","ja@example.com").Body;
            var mf=(Dictionary<string,object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(manifest);
            foreach(Dictionary<string,object> icon in (object[])mf["icons"]) WebExpect(WebPultServer.WebPultStaticFiles.ContainsKey(((string)icon["src"]).TrimStart('/')),"ikona v manifestu se vydává");
            WebExpect(page.Body.Contains("/manifest.webmanifest") && (page.Csp??"").Contains("manifest-src 'self'") && (page.Csp??"").Contains("worker-src 'self'"),"stránka s manifestem a CSP pro PWA");
            string sw=Get(url+"/sw.js","ja@example.com").Body;
            foreach(var f in WebPultServer.WebPultStaticFiles.Keys) if(f!="sw.js") WebExpect(sw.Contains("\"/"+f+"\""),"sw.js ukládá kostru "+f);
            WebExpect(!sw.Contains("\"/stav\"") && !sw.Contains("\"/terminal\""),"sw.js neukládá data");
            WebExpect(Get(url+"/stav","ja@example.com").Body.Contains("zkouška"),"stav pultu");
            WebExpect(Get(url+"/nic","ja@example.com").Code==404,"neznámá cesta 404");
            WebExpect(Post(url+"/stav","ja@example.com")==405,"POST v kroku 1 nejde");
            WebExpect(Events(url+"/udalosti","ja@example.com").Contains("zkouška"),"SSE pošle stav hned po připojení");
            // Terminál: konec přepisu session (stejný výtah jako pult na ploše); neznámá session = vysvětlení.
            string transcript=Path.Combine(Path.GetTempPath(),"webovy-pult-check-"+port+".jsonl");
            File.WriteAllText(transcript,"{\"type\":\"user\",\"message\":{\"role\":\"user\",\"content\":\"udělej web\"}}\n"+
                "{\"type\":\"assistant\",\"message\":{\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":\"Hotovo, PR je venku.\"}]}}\n",new UTF8Encoding(false));
            server.TermSource=k => k=="s1"?new[] { "prepis","","",transcript }:null;
            var term=Get(url+"/terminal?klic=s1","ja@example.com");
            WebExpect(term.Code==200 && term.Body.Contains("udělej web") && term.Body.Contains("Hotovo, PR je venku."),"terminál ukáže přepis");
            WebExpect(Get(url+"/terminal?klic=zadna","ja@example.com").Body.Contains("neznám"),"terminál neznámé session");
            WebExpect(Get(url+"/terminal?klic=s1","cizi@example.com").Code==403,"terminál cizímu loginu ne");
            File.Delete(transcript);
            // Postava: bez obrázku verze 0 a 404; nový obrázek zvedne verzi, stejný ne.
            WebExpect(Get(url+"/postava-verze","ja@example.com").Body=="0" && Get(url+"/postava.png","ja@example.com").Code==404,"bez postavy");
            server.SetFigure(new byte[] { 1,2,3 });server.SetFigure(new byte[] { 1,2,3 });
            WebExpect(Get(url+"/postava-verze","ja@example.com").Body=="1" && Get(url+"/postava.png","ja@example.com").Code==200,"postava, stejná verze se nezvedá");
            // Akce: v režimu cist ne; v ovladat jen s hlavičkou; výsledek akce → kód a JSON; do záznamu bez textu.
            Dictionary<string,object> got=null;
            server.Act=(who,data) => { got=data;return Convert.ToString(data["co"])=="spatne"?"chyba\tNejde.":"ok\tHotovo."; };
            string json="{\"co\":\"zprava\",\"klic\":\"s1\",\"text\":\"TAJNY-TEXT\"}";
            WebExpect(Act(url,"ja@example.com",json,true,null).Code==403 && got==null,"v režimu cist akce ne");
            server.Settings=ParseWebPultSettings("rezim=ovladat\nloginy=ja@example.com");
            WebExpect(Act(url,"ja@example.com",json,false,null).Code==403 && got==null,"bez X-Abyssa-Pult ne");
            WebExpect(Act(url,"ja@example.com",json,true,"https://zlo.example").Code==403 && got==null,"cizí Origin ne");
            WebExpect(Act(url,"cizi@example.com",json,true,null).Code==403 && got==null,"cizí login ne");
            var done=Act(url,"ja@example.com",json,true,"http://127.0.0.1:"+port);
            WebExpect(done.Code==200 && done.Body.Contains("Hotovo") && got!=null && Convert.ToString(got["text"])=="TAJNY-TEXT","akce projde a dorazí celá");
            WebExpect(Act(url,"ja@example.com","{\"co\":\"spatne\"}",true,null).Code==409,"neúspěch akce = 409");
            WebExpect(Act(url,"ja@example.com","tohle není json",true,null).Code==400,"nečitelná akce = 400");
            server.Settings=ParseWebPultSettings("rezim=vypnuto\nloginy=ja@example.com");
            WebExpect(Get(url+"/","ja@example.com").Code==403,"vypnutí za běhu");
        } finally { server.Stop(); }
        string written=File.ReadAllText(log);
        WebExpect(written.Contains("odmítnuto") && written.Contains("cizi@example.com") && written.Contains("otevřel pult"),"záznam");
        WebExpect(written.Contains("akce zprava") && written.Contains("s1 · ok") && !written.Contains("TAJNY-TEXT"),"záznam akce bez textu zprávy");
        File.Delete(log);
        // Složka nové session z mobilu (Nový úkol jako koordinátor, karta úkolu): jen cesta v Linuxu, nic do příkazu.
        WebExpect(WebPultFolderRefusal("")==null && WebPultFolderRefusal("/home/user/projekt")==null,"prázdná složka a běžná cesta projdou");
        WebExpect(WebPultFolderRefusal("Debian:/home/user/projekt")==null && WebPultFolderRefusal("C:/Users")!=null,"distribuce před cestou projde, disk ne");
        WebExpect(WebPultFolderRefusal("C:\\Users")!=null && WebPultFolderRefusal("a/b")!=null,"jen cesta od /");
        WebExpect(WebPultFolderRefusal("/home/x\"; rm -rf /")!=null && WebPultFolderRefusal("/home/$(id)")!=null &&
            WebPultFolderRefusal("/srv/a`b`")!=null && WebPultFolderRefusal("/srv/a\nb")!=null,"uvozovky, $, `, nový řádek se odmítnou");
        // Fotka z mobilu: jen JPEG/PNG podle prvních bajtů, ne cokoli s příponou.
        WebExpect(WebPultImageRefusal(new byte[]{0xFF,0xD8,0xFF,0xE0,0,0,0,0,0})==null,"JPEG projde");
        WebExpect(WebPultImageRefusal(new byte[]{0x89,0x50,0x4E,0x47,0x0D,0x0A,0x1A,0x0A,0})==null,"PNG projde");
        WebExpect(WebPultImageRefusal(Encoding.UTF8.GetBytes("<script>alert(1)</script>"))!=null,"HTML se odmítne");
        WebExpect(WebPultImageRefusal(null)!=null && WebPultImageRefusal(new byte[3])!=null,"prázdná fotka se odmítne");
        Console.WriteLine("WEBPULT-OK");
        return 0;
    }

    sealed class WebAnswer { public int Code; public string Body="",Csp; }
    static HttpWebRequest Request(string url,string login,string method) {
        var r=(HttpWebRequest)WebRequest.Create(url);r.Method=method;r.Timeout=5000;r.Proxy=null;
        if(login!=null) r.Headers["Tailscale-User-Login"]=login;
        return r;
    }
    static WebAnswer Get(string url,string login) {
        HttpWebResponse response;
        try { response=(HttpWebResponse)Request(url,login,"GET").GetResponse(); }
        catch(WebException e) { response=(HttpWebResponse)e.Response;if(response==null) throw; }
        using(response) using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8))
            return new WebAnswer { Code=(int)response.StatusCode,Body=reader.ReadToEnd(),Csp=response.Headers["Content-Security-Policy"] };
    }
    static int Post(string url,string login) {
        var r=Request(url,login,"POST");r.ContentLength=0;
        try { using(var response=(HttpWebResponse)r.GetResponse()) return (int)response.StatusCode; }
        catch(WebException e) { var response=(HttpWebResponse)e.Response;if(response==null) throw;using(response) return (int)response.StatusCode; }
    }
    static WebAnswer Act(string url,string login,string json,bool marker,string origin) {
        var r=Request(url+"/akce",login,"POST");r.ContentType="application/json; charset=utf-8";
        if(marker) r.Headers["X-Abyssa-Pult"]="1";
        if(origin!=null) r.Headers["Origin"]=origin;
        byte[] body=Encoding.UTF8.GetBytes(json);r.ContentLength=body.Length;
        using(var s=r.GetRequestStream()) s.Write(body,0,body.Length);
        HttpWebResponse response;
        try { response=(HttpWebResponse)r.GetResponse(); }
        catch(WebException e) { response=(HttpWebResponse)e.Response;if(response==null) throw; }
        using(response) using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8))
            return new WebAnswer { Code=(int)response.StatusCode,Body=reader.ReadToEnd() };
    }
    // Přečte jen první událost (spojení zůstává otevřené, proto ne ReadToEnd).
    static string Events(string url,string login) {
        using(var response=(HttpWebResponse)Request(url,login,"GET").GetResponse())
        using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)) {
            WebExpect(response.ContentType.StartsWith("text/event-stream"),"SSE typ");
            var text=new StringBuilder();string line;
            while((line=reader.ReadLine())!=null) { if(line.StartsWith("data:")) return line; text.Append(line); }
            return text.ToString();
        }
    }
}
static class WebPultCheckEntry { [STAThread] static int Main(string[] a) { Console.OutputEncoding=Encoding.UTF8;int bad=Abyssa.WebPultExamplesMain(a[1]);return bad!=0?bad:Abyssa.WebPultCheckMain(a[0]); } }
