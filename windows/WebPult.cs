using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

// Webový pult (plán docs/plan-webovy-pult.md, quest:200, krok 1 = jen ke čtení): pult Abyssy jako webová stránka pro mobil
// a domov. Abyssa servíruje stránku sama (HttpListener z .NET Frameworku, žádná knihovna navíc) jen na 127.0.0.1 – zvenku
// se k ní nikdo nedostane. Ven ji pustí Tailscale Serve (`tailscale serve --bg 127.0.0.1:<port>`) do uživatelovy soukromé
// sítě Tailscale: ten přidá ke každému požadavku ověřené jméno přihlášeného (hlavička Tailscale-User-Login) a server pustí
// jen loginy ze seznamu v nastavení. Vlastní hesla a tokeny tím odpadají.
//
// Nastavení webovy-pult.txt (vedle questy.md, vytvoří se samo s komentáři, mění se za běhu bez restartu):
//   rezim=vypnuto | cist | ovladat   (výchozí vypnuto; „ovladat“ = i odpovídat, povolovat, psát session – WebPultAkce.cs)
//   port=47390                       (port na 127.0.0.1, na který míří tailscale serve)
//   prava, spojeni, nazev, barva, pocitace   (víc počítačů, Zarizeni.cs; výchozí = nic se nemění)
//   loginy=jmeno@example.com, …      (kdo smí; prázdné = nikdo – stránka odmítnutému ukáže jeho login k přidání)
// Záznam webovy-pult-log.tsv: kdy, kdo, co (otevření stránky, odmítnutí, každá akce) – bez obsahu session a textu zpráv.
//
// Data bere ze stejných funkcí jako pult na ploše (PultItems = kdo čeká, PultItemLabel = štítek, ShownSessions, quests),
// nic se nepočítá podruhé. Stav se skládá na vlákně Abyssy jednou za sekundu (z PollBridge); server ho jen rozesílá.
// Živé změny přes Server-Sent Events (prohlížeč se po výpadku připojí sám).
partial class Abyssa {
    static readonly string webPultPath=Path.Combine(settingsDir,"webovy-pult.txt"),webPultLogPath=Path.Combine(settingsDir,"webovy-pult-log.tsv");
    const int WebPultDefaultPort=47390;

    // Přečtené nastavení. Čistá data, ať se dá ověřit testem (tests/WebPultCheck.cs).
    internal sealed class WebPultSettings {
        public string Mode="vypnuto";
        public int Port=WebPultDefaultPort;
        public HashSet<string> Logins=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Chyby z produ na webu (docs/plan-webovy-pult.md §7): vypnuto | cist | oznacovat. Výchozí cist; překlep = vypnuto.
        public string ProdErrors="cist";
        // Víc počítačů (Zarizeni.cs): právo se řídí i zařízením, ne jen loginem. Zapnuté spojení to vždy vynutí, jinak by druhé
        // PC pod stejným loginem smělo totéž co mobil, včetně psaní do terminálu.
        public bool Link,RightsByDevice;
        public bool DeviceRights { get { return RightsByDevice || Link; } }
        public string Name=DeviceName(""),Color="fialova";
        public List<string> Computers=new List<string>();   // adresy ostatních PC, „https://pc.sit.ts.net“
        public bool On { get { return Mode=="cist" || Mode=="ovladat"; } }
        public bool Control { get { return Mode=="ovladat"; } }
    }
    internal static WebPultSettings ParseWebPultSettings(string text) {
        var set=new WebPultSettings();
        foreach(string raw in (text??"").Split('\n')) {
            string line=raw.Trim();int eq=line.IndexOf('=');
            if(line.StartsWith("#") || eq<0) continue;
            string key=line.Substring(0,eq).Trim().ToLowerInvariant(),value=line.Substring(eq+1).Trim();
            if(key=="rezim" || key=="režim") {
                string mode=value.ToLowerInvariant().Replace("č","c").Replace("í","i");
                set.Mode=mode=="cist" || mode=="ovladat"?mode:"vypnuto";   // překlep = vypnuto, ne naopak
            } else if(key=="port") {
                int port;if(int.TryParse(value,out port) && port>1024 && port<65536) set.Port=port;
            } else if(key=="chyby") {
                string mode=value.ToLowerInvariant().Replace("č","c").Replace("í","i");
                set.ProdErrors=mode=="cist" || mode=="oznacovat"?mode:"vypnuto";
            } else if(key=="prava" || key=="práva") {
                set.RightsByDevice=value.ToLowerInvariant()!="login";   // překlep = přísnější varianta
            } else if(key=="spojeni" || key=="spojení") set.Link=value.ToLowerInvariant()=="zapnuto";
            else if(key=="nazev" || key=="název") set.Name=DeviceName(value);
            else if(key=="barva") set.Color=DeviceColor(value);
            else if(key=="pocitace" || key=="počítače") {
                foreach(string address in value.Split(new[]{',',';',' '},StringSplitOptions.RemoveEmptyEntries)) {
                    string origin=DeviceOrigin(address);
                    if(origin!=null && !set.Computers.Contains(origin) && set.Computers.Count<8) set.Computers.Add(origin);
                }
            } else if(key=="loginy") {
                foreach(string login in value.Split(new[]{',',';',' '},StringSplitOptions.RemoveEmptyEntries)) set.Logins.Add(login.Trim());
            }
        }
        return set;
    }
    // Smí požadavek dovnitř? null = ano, jinak důvod pro odmítnutí. Bez hlavičky Tailscale-User-Login požadavek nepřišel přes
    // Tailscale Serve (nebo ze zařízení se štítkem místo člověka) – ten se nepouští ani z tohoto počítače, ať je jediná cesta.
    // Pozn.: místní program na tomto PC by hlavičku podvrhnout mohl; ten ale má i bez webu stejný přístup jako uživatel.
    internal static string WebPultRefusal(WebPultSettings set,string login) {
        if(!set.On) return "Webový pult je vypnutý (webovy-pult.txt: rezim=cist).";
        if(string.IsNullOrEmpty(login)) return "Pult se otevírá jen přes Tailscale (https://<počítač>.<tailnet>.ts.net), ne přímo.";
        if(!set.Logins.Contains(login)) return "Login "+login+" nemá přístup. Přidej ho do webovy-pult.txt na řádek loginy=.";
        return null;
    }

    WebPultServer webPult;
    DateTime webPultStamp=DateTime.MinValue;
    string webPultLastState="";

    // Každou sekundu z PollBridge: nastavení při změně souboru, a běží-li server, nový stav pro stránku.
    void WebPultFrame() {
        DateTime stamp=File.Exists(webPultPath)?File.GetLastWriteTimeUtc(webPultPath):DateTime.MinValue;
        if(stamp!=webPultStamp || webPultStamp==DateTime.MinValue && webPult==null) {
            webPultStamp=stamp;
            if(stamp==DateTime.MinValue) WriteWebPultDefaults();
            string text="";
            try { text=File.ReadAllText(webPultPath,Encoding.UTF8); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            var set=ParseWebPultSettings(text);
            if(webPult!=null && (!set.On || webPult.Port!=set.Port)) { webPult.Stop();webPult=null; }
            if(set.On && webPult==null) {
                webPult=new WebPultServer(set,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"webovy-pult"),webPultLogPath);
                webPult.Act=WebPultDispatch;
                webPult.TermSource=WebPultTermSource;
                webPult.ChangesSource=WebPultChangesSource;
                webPult.SaveImage=WebPultSaveImage;
                string error=webPult.Start();
                if(error!=null) { webPult=null;WebPultLogTo(webPultLogPath,"-","start","chyba: "+error); }
                else System.Windows.Application.Current.Exit+=delegate { if(webPult!=null) webPult.Stop(); };
            }
            if(webPult!=null) webPult.Settings=set;
        }
        if(webPult==null) return;
        string state=WebPultState();
        if(state!=webPultLastState) { webPultLastState=state;webPult.Publish(state); }
        if(webPult.Settings.Link) webPult.Overview=DeviceOverview(webPult.Settings);
        WebPultFigureFrame();
    }

    void WriteWebPultDefaults() {
        try {
            File.WriteAllText(webPultPath,
                "# Webový pult Abyssy pro mobil a domov (docs/webovy-pult.md). Změny platí hned, bez restartu.\r\n"+
                "# rezim: vypnuto | cist (jen ke čtení) | ovladat (i odpovídat na karty, povolit jednou, psát session, questy)\r\n"+
                "rezim=vypnuto\r\n"+
                "# port na 127.0.0.1, na který míří: tailscale serve --bg 127.0.0.1:"+WebPultDefaultPort+"\r\n"+
                "port="+WebPultDefaultPort+"\r\n"+
                "# kdo smí: přihlašovací jména Tailscale oddělená čárkou (odmítnutá stránka ukáže, jaké poslat)\r\n"+
                "loginy=\r\n"+
                "# chyby z produkce: vypnuto | cist | oznacovat (z mobilu Na později, Řeší se, Ignorovat, Opraveno; jen při rezim=ovladat)\r\n"+
                "chyby=cist\r\n"+
                "# víc počítačů (docs/vice-pocitacu.md): spojeni=vypnuto | zapnuto; pocitace = adresy ostatních (https://pc.sit.ts.net) čárkou\r\n"+
                "spojeni=vypnuto\r\n"+
                "pocitace=\r\n"+
                "# jméno a barva tohoto počítače (fialova, modra, zelena, zluta, ruzova, tyrkysova); prázdné jméno = jméno z Windows\r\n"+
                "nazev=\r\n"+
                "barva=fialova\r\n"+
                "# prava: login | zarizeni (co smí konkrétní zařízení, určí pravidla Tailscale; spojeni=zapnuto to vynutí vždy)\r\n"+
                "prava=login\r\n",new UTF8Encoding(false));
            webPultStamp=File.GetLastWriteTimeUtc(webPultPath);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    // Stav pultu jako JSON pro stránku: kdo čeká (stejné řádky a štítky jako pult), všechny session, otevřené questy.
    // Bez „at“ uvnitř, ať se stejný stav neposílá znovu jen kvůli času; čas posílá stránka sama.
    string WebPultState() {
        LoadQuests(false);
        var waiting=PultItems().Select(i => {
            var s=i.Session;var ask=i.Ask;
            return new Dictionary<string,object> {
                {"key",i.Key},
                {"name",s!=null?SessionName(s):ask.Folder},
                {"where",s!=null?SessionWhere(s):""},
                {"label",PultItemLabel(i)},{"tone",ItemToneKey(i)},
                {"kind",ask!=null?(ask.Key.StartsWith("perm")?"perm":"ask"):s.BriefKind},
                {"question",ask!=null?ask.Question:s.BriefQuestion},
                {"context",ask==null && s!=null?s.BriefContext:""},
                {"options",ask!=null && ask.Options!=null?ask.Options.Where(o => !(ask.Key.StartsWith("perm") && o=="Povolit vždy")).ToArray():new string[0]},
                {"ask",ask!=null?ask.Key:""},
                {"session",s!=null?s.Key:""},
                {"state",s!=null?s.State:""},
                {"shot",ask!=null && (ask.Options==null || ask.Options.Length==0)},
                {"mail",ask!=null && mailProposals.ContainsKey(ask.Key)},
                // Celý navržený mail, ať je na mobilu vidět, co přesně odejde (odeslání po druhém klepnutí).
                {"mailDraft",ask!=null && mailProposals.ContainsKey(ask.Key)?WebPultMailDraft(mailProposals[ask.Key]):null},
                {"badges",WebPultBadges(s)},
                {"later",s!=null && ask==null},   // „Na později“ jako v pultu (PultCompact.cs) – jen u session bez karty
                // Pro „Po jednom“ na mobilu (app.js drz()): akutní = povolení nebo otázka (Order 0) dostane ❗, čas jako ve frontě na PC.
                {"urgent",i.Order==0},{"since",i.Since.ToLocalTime().ToString("HH:mm")},
            };
        }).ToList();
        var all=ShownSessions().Select(s => new Dictionary<string,object> {
            {"key",s.Key},{"name",SessionName(s)},{"where",SessionWhere(s)},{"state",s.State},
            {"label",SessionStateText(s)},{"tone",StateToneKey(s)},
            {"since",s.Changed.ToLocalTime().ToString("HH:mm")},
            {"context",s.Context},
            // „Vidět víc“ (uživatel 20. 12. 2026): po klepnutí na session zadání a shrnutí poslední odpovědi.
            {"prompt",Shorten(s.Prompt,400)},
            {"briefKind",s.BriefKind},{"briefQuestion",s.BriefQuestion},{"briefContext",s.BriefContext},
            {"briefTime",s.BriefKind.Length>0?s.BriefTime.ToLocalTime().ToString("HH:mm"):""},
            {"typing",WebPultCanType(s)},
            {"badges",WebPultBadges(s)},{"folder",s.Cwd},
            {"unsaved",s.Unsaved.ToArray()},   // nezapsaný kontext (📝, tlačítko Ať zapíše kontext)   // jde psát do terminálu z mobilu (tmux nebo okno, WebPultAkce.cs)
            // Akce svitku (Sessions.cs SessionScrollActions) bez těch, které mají smysl jen u PC.
            {"actions",SessionScrollActions(s).Where(a => !a.PcOnly).Select(a => new Dictionary<string,object> {
                {"id",a.Id},{"label",a.Label},{"tip",a.Tip},{"confirm",a.Confirm} }).ToList()},
        }).ToList();
        // Questy jako svitek a karta připomínky na PC (Quests.cs): odkaz (Otevřít), právě připomínaný (Vyřízeno / Za 10 min)
        // a posledních 15 hotových s Vrátit mezi otevřené.
        Func<Quest,Dictionary<string,object>> questRow=q => new Dictionary<string,object> {
            {"id",q.Id},{"text",q.Text},{"stamp",q.Stamp},{"key",q.Key},
            {"url",(q.Url??"").StartsWith("https://")?q.Url:""},
            {"due",!q.Done && questDue.Contains(q.Key)},
            {"dueTitle",questDueTitle.ContainsKey(q.Key)?questDueTitle[q.Key]:""} };
        var open=quests.Where(q => !q.Done).Select(questRow).ToList();
        var done=quests.Where(q => q.Done && q.Id>0).OrderByDescending(q => q.Id).Take(15).Select(questRow).ToList();
        return new JavaScriptSerializer { MaxJsonLength=8*1024*1024 }.Serialize(new Dictionary<string,object> {
            {"waiting",waiting},{"sessions",all},{"quests",open},{"questsDone",done},
            {"computer",webPult!=null && webPult.Settings.Link?new Dictionary<string,object> {
                {"id",DeviceId()},{"nazev",webPult.Settings.Name},{"barva",webPult.Settings.Color},{"ostatni",webPult.Settings.Computers} }:null},
            {"control",webPult!=null && webPult.Settings.Control},
            {"routes",WebPultRoutes()},
            {"newTask",WebPultNewTask()},
            {"settings",new Dictionary<string,object> { {"haiku",File.Exists(pultHaikuPath)} }},
            {"workers",WebPultWorkers()},
            {"messages",WebPultMessages()},
            {"prod",WebPultProd()},
            {"feed",webPultFeed.Select(f => f.Key.ToString("HH:mm:ss")+" · "+f.Value).ToList()} });
    }

    // Chyby z produkce pro stránku: řádek hlídače a stejné řádky jako konektor, ale bez otisku (ProdErrorRows).
    // null = sekce se neukáže (chyby=vypnuto nebo hlídač vypnutý). „mark“ = smí se označovat (ovladat + chyby=oznacovat).
    // Za kolik dní ukazuje mobil i vyřízené chyby (zašedlé pod těmi na svitku); stránka podle toho píše „za týden“.
    const int WebPultProdDays=7;
    Dictionary<string,object> WebPultProd() {
        if(webPult==null || webPult.Settings.ProdErrors=="vypnuto" || prodMode=="vypnuto") return null;
        return new Dictionary<string,object> {
            {"status",ProdStatusLine()},
            {"rows",ProdErrorRows(prodBook,DateTime.Now,prodShowHours,WebPultProdDays,false)},{"dni",WebPultProdDays},
            {"mark",webPult.Settings.Control && webPult.Settings.ProdErrors=="oznacovat"} };
    }

    static Dictionary<string,object> WebPultMailDraft(Dictionary<string,object> mail) {
        var d=new Dictionary<string,object>();
        foreach(string name in new[]{"source","to","cc","subject","text"}) d[name]=MessagesField(mail,name);
        return d;
    }

    static string Shorten(string text,int max) { text=text??"";return text.Length>max?text.Substring(0,max)+"…":text; }

    // Samotný server. Běží na vláknech .NET (ne na vlákně Abyssy): čte jen hotový řetězec stavu a soubory stránky.
    internal sealed class WebPultServer {
        public volatile WebPultSettings Settings;
        // Provedení akce (Abyssa: WebPultDispatch → její vlákno); vrací „ok\t…“ / „chyba\t…“. Test sem dá náhradu.
        public Func<string,Dictionary<string,object>,string> Act;
        // Odkud číst terminál session (WebPultTermSource v WebPultAkce.cs): { tmux|okno|prepis, a, b, cesta k přepisu }.
        public Func<string,string[]> TermSource;
        // Distribuce WSL session pro „Zobrazit změny“ (connect.py changes, PultChanges.cs); null = session neznám.
        public Func<string,string> ChangesSource;
        // Uložení fotky z mobilu (WebPultSaveImage): bajty JPEG/PNG → cesta v Linuxu pro Clauda, nebo null.
        public Func<byte[],string> SaveImage;
        // Úzký výpis pro ostatní počítače (Zarizeni.cs), obnovuje se se stavem.
        public volatile string Overview="";
        volatile byte[] figure;
        int figureVersion;
        public bool HasClients { get { lock(streams) return streams.Count>0; } }
        // Nový obrázek postavy; verze se zvedne, jen když se opravdu změnil (stránka pak stáhne nový).
        public void SetFigure(byte[] png) {
            var old=figure;
            if(png==null ? old==null : old!=null && old.Length==png.Length && old.SequenceEqual(png)) return;
            figure=png;Interlocked.Increment(ref figureVersion);
        }
        readonly Dictionary<string,KeyValuePair<long,string>> termCache=new Dictionary<string,KeyValuePair<long,string>>();
        readonly Queue<DateTime> recentActs=new Queue<DateTime>();
        const int MaxActsPerMinute=30;
        public int Port { get { return port; } }
        readonly int port;
        readonly string pageDir,logPath;
        readonly HttpListener listener=new HttpListener();
        readonly List<HttpListenerResponse> streams=new List<HttpListenerResponse>();
        volatile string state="{}";
        Timer heartbeat;
        const int MaxStreams=8;
        readonly Dictionary<string,DateTime> refusalLogged=new Dictionary<string,DateTime>();

        public WebPultServer(WebPultSettings set,string pageDir,string logPath) {
            Settings=set;port=set.Port;this.pageDir=pageDir;this.logPath=logPath;
            // Jen 127.0.0.1: http.sys tuhle adresu povolí i bez práv správce a bez netsh urlacl (ověřeno 20. 12. 2026)
            // a přijme i hlavičku Host pc….ts.net, kterou Tailscale Serve předává beze změny.
            listener.Prefixes.Add("http://127.0.0.1:"+port+"/");
        }
        public string Start() {
            try { listener.Start(); } catch(HttpListenerException e) { return e.Message; }
            listener.BeginGetContext(Accept,null);
            // SSE: prázdný komentář každých 20 s, ať spojení přes Tailscale a mobilní síť nezavře nečinnost.
            heartbeat=new Timer(delegate { Send(": ping\n\n"); },null,20000,20000);
            return null;
        }
        public void Stop() {
            if(heartbeat!=null) heartbeat.Dispose();
            lock(streams) { foreach(var r in streams) try { r.Abort(); } catch(Exception) {} streams.Clear(); }
            try { listener.Close(); } catch(Exception) {}
        }
        public void Publish(string json) { state=json;Send("data: "+json+"\n\n"); }

        void Send(string text) {
            byte[] data=Encoding.UTF8.GetBytes(text);
            ThreadPool.QueueUserWorkItem(delegate {
                lock(streams) {
                    foreach(var r in streams.ToList()) {
                        try { r.OutputStream.Write(data,0,data.Length);r.OutputStream.Flush(); }
                        catch(Exception) { streams.Remove(r);try { r.Abort(); } catch(Exception) {} }
                    }
                }
            });
        }

        void Accept(IAsyncResult result) {
            HttpListenerContext context;
            try { context=listener.EndGetContext(result); } catch(Exception) { return; }   // zastaveno
            try { listener.BeginGetContext(Accept,null); } catch(Exception) {}
            try { Handle(context); } catch(Exception) { try { context.Response.Abort(); } catch(Exception) {} }
        }

        void Handle(HttpListenerContext context) {
            var request=context.Request;var response=context.Response;
            string login=request.Headers["Tailscale-User-Login"]??"",path=request.Url.AbsolutePath;
            // Ochrana stránky: žádný cizí skript, žádné vložení do cizí stránky, nic do mezipaměti, odkazy bez adresy pultu.
            response.Headers["Content-Security-Policy"]="default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'"+(Settings.Link?string.Concat(Settings.Computers.Select(c => " "+c)):"")+"; img-src 'self'; manifest-src 'self'; worker-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
            response.Headers["X-Content-Type-Options"]="nosniff";
            response.Headers["Referrer-Policy"]="no-referrer";
            response.Headers["Cache-Control"]="no-store";
            string refusal=WebPultRefusal(Settings,login);
            if(refusal!=null) {
                LogRefusal(login,request.HttpMethod+" "+path);
                Reply(response,403,"text/plain; charset=utf-8",refusal);
                return;
            }
            // Až po loginu: co smí tohle konkrétní zařízení (Zarizeni.cs). Platí pro všechno, i pro soubory stránky a akce.
            string origin=request.Headers["Origin"];
            if(path=="/prehled" && !string.IsNullOrEmpty(origin)) {
                // Stránka pultu z druhého PC se ptá z prohlížeče mobilu; jiné stránky odpověď nepřečtou ani nedostanou.
                if(!Settings.Link || !Settings.Computers.Contains(origin)) { LogRefusal(login,"přehled z cizí stránky"+Device(request));Reply(response,403,"text/plain; charset=utf-8","Tahle stránka není v pocitace=.");return; }
                response.Headers["Access-Control-Allow-Origin"]=origin;response.Headers["Vary"]="Origin";
            }
            refusal=DeviceRefusal(Settings,path,request.Headers["Tailscale-App-Capabilities"]);
            if(refusal!=null) {
                LogRefusal(login,request.HttpMethod+" "+path+Device(request));
                Reply(response,403,"text/plain; charset=utf-8",refusal);
                return;
            }
            if(path=="/prehled") {
                if(request.HttpMethod!="GET") { Reply(response,405,"text/plain; charset=utf-8","Jen GET.");return; }
                if(Overview.Length==0) { Reply(response,503,"text/plain; charset=utf-8","Přehled se připravuje.");return; }
                LogSometimes(login,"přehled"+Device(request),"ok");
                Reply(response,200,"application/json; charset=utf-8",Overview);return;
            }
            if(request.HttpMethod=="POST" && path=="/akce") { HandleAction(request,response,login);return; }
            if(request.HttpMethod=="POST" && path=="/obrazek") { HandleImage(request,response,login);return; }
            if(request.HttpMethod!="GET") { Reply(response,405,"text/plain; charset=utf-8","Jen GET (a POST /akce).");return; }
            string staticType;
            if(WebPultStaticFiles.TryGetValue(path.TrimStart('/'),out staticType)) { SendFile(response,path.TrimStart('/'),staticType);return; }
            switch(path) {
                case "/":
                    WebPultLogTo(logPath,login,"otevřel pult","ok");
                    SendFile(response,"index.html","text/html; charset=utf-8");return;
                case "/stav": Reply(response,200,"application/json; charset=utf-8",state);return;
                case "/udalosti": Stream(response);return;
                case "/zmeny": Reply(response,200,"application/json; charset=utf-8",Changes(request.QueryString["klic"]??""));return;
                case "/terminal": Reply(response,200,"application/json; charset=utf-8",Terminal(request.QueryString["klic"]??""));return;
                case "/postava-verze": Reply(response,200,"text/plain; charset=utf-8",figure!=null?figureVersion.ToString():"0");return;
                case "/postava.png": {
                    var png=figure;
                    if(png==null) Reply(response,404,"text/plain; charset=utf-8","Postava teď není vidět.");
                    else Reply(response,200,"image/png",png);
                    return;
                }
                default: Reply(response,404,"text/plain; charset=utf-8","Není.");return;
            }
        }

        // Akce z mobilu (WebPultAkce.cs). Odpověď JSON {ok, zprava}; do záznamu kdo, co, klíč, výsledek – bez textu.
        void HandleAction(HttpListenerRequest request,HttpListenerResponse response,string login) {
            Func<int,bool,string,bool> answer=(code,success,message) => {
                Reply(response,code,"application/json; charset=utf-8",new JavaScriptSerializer().Serialize(new Dictionary<string,object> { {"ok",success},{"zprava",message} }));
                return success;
            };
            if(!Settings.Control) { WebPultLogTo(logPath,login,"akce","odmítnuto: jen ke čtení");answer(403,false,"Pult je jen ke čtení (webovy-pult.txt: rezim=ovladat).");return; }
            string forgery=WebPultForgery(request.Headers["X-Abyssa-Pult"],request.ContentType,request.Headers["Sec-Fetch-Site"],request.Headers["Origin"],request.Headers["Host"]);
            if(forgery!=null) { WebPultLogTo(logPath,login,"akce","odmítnuto: "+forgery);answer(403,false,forgery);return; }
            lock(recentActs) {
                while(recentActs.Count>0 && (DateTime.Now-recentActs.Peek()).TotalSeconds>60) recentActs.Dequeue();
                if(recentActs.Count>=MaxActsPerMinute) { answer(429,false,"Moc akcí za minutu – chvilku počkej.");return; }
                recentActs.Enqueue(DateTime.Now);
            }
            if(request.ContentLength64>16384) { answer(413,false,"Moc dlouhé.");return; }
            Dictionary<string,object> data;
            try {
                using(var reader=new StreamReader(request.InputStream,Encoding.UTF8))
                    data=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(reader.ReadToEnd());
            } catch(ArgumentException) { data=null; } catch(InvalidOperationException) { data=null; }
            if(data==null) { answer(400,false,"Nečitelná akce.");return; }
            object co,klic;data.TryGetValue("co",out co);data.TryGetValue("klic",out klic);
            string result=Act!=null?Act(login,data):"chyba\tAkce nejsou zapojené.";
            bool ok=result!=null && result.StartsWith("ok\t");
            string text=result!=null && result.IndexOf('\t')>=0?result.Substring(result.IndexOf('\t')+1):"Neznámý výsledek.";
            WebPultLogTo(logPath,login,"akce "+Convert.ToString(co),Convert.ToString(klic)+" · "+(ok?"ok":"chyba: "+text));
            answer(ok?200:409,ok,text);
        }

        // Fotka z mobilu do zprávy session nebo Nového úkolu (jako fotoaparát / Ctrl+V obrázku v pultu na PC): stránka ji
        // zmenší a pošle jako JSON { data: base64 }, stejné ochrany jako akce (režim ovladat, hlavička, limit za minutu).
        // Uloží se na PC a vrátí se cesta, kterou stránka vloží do pole – Claude si obrázek otevře. Jen JPEG/PNG, nejvýš 6 MB.
        void HandleImage(HttpListenerRequest request,HttpListenerResponse response,string login) {
            var json=new JavaScriptSerializer { MaxJsonLength=12*1024*1024 };
            Func<int,bool,string,string,bool> answer=(code,success,message,cesta) => {
                Reply(response,code,"application/json; charset=utf-8",json.Serialize(new Dictionary<string,object> { {"ok",success},{"zprava",message},{"cesta",cesta} }));
                return success;
            };
            if(!Settings.Control) { answer(403,false,"Pult je jen ke čtení (webovy-pult.txt: rezim=ovladat).","");return; }
            string forgery=WebPultForgery(request.Headers["X-Abyssa-Pult"],request.ContentType,request.Headers["Sec-Fetch-Site"],request.Headers["Origin"],request.Headers["Host"]);
            if(forgery!=null) { WebPultLogTo(logPath,login,"obrázek","odmítnuto: "+forgery);answer(403,false,forgery,"");return; }
            lock(recentActs) {
                while(recentActs.Count>0 && (DateTime.Now-recentActs.Peek()).TotalSeconds>60) recentActs.Dequeue();
                if(recentActs.Count>=MaxActsPerMinute) { answer(429,false,"Moc akcí za minutu – chvilku počkej.","");return; }
                recentActs.Enqueue(DateTime.Now);
            }
            if(request.ContentLength64>9*1024*1024) { answer(413,false,"Fotka je moc velká.","");return; }
            byte[] bytes=null;
            try {
                using(var reader=new StreamReader(request.InputStream,Encoding.UTF8)) {
                    var data=json.Deserialize<Dictionary<string,object>>(reader.ReadToEnd());
                    object b64;
                    if(data!=null && data.TryGetValue("data",out b64) && b64 is string) bytes=Convert.FromBase64String((string)b64);
                }
            } catch(ArgumentException) {} catch(InvalidOperationException) {} catch(FormatException) {}
            string bad=WebPultImageRefusal(bytes);
            if(bad!=null) { answer(400,false,bad,"");return; }
            string path=SaveImage!=null?SaveImage(bytes):null;
            WebPultLogTo(logPath,login,"obrázek",path!=null?bytes.Length/1024+" kB · ok":"chyba");
            if(path==null) answer(500,false,"Fotku se nepodařilo uložit na PC.","");
            else answer(200,true,"Fotka je na PC – připiš komentář a odešli.",path);
        }

        // Terminál session na mobilu (uživatel 20. 12. 2026: „bylo by fajn vidět i terminál, teď si připadám naslepo“): konec
        // přepisu rozhovoru, stejný výtah jako terminál v pultu na ploše (ReadTranscriptTail, PultTerminal.cs). Čte se tady na
        // vlákně serveru; znovu jen když přepis narostl. Jen ke čtení, platí i v režimu cist.
        string Terminal(string key) {
            string[] source=TermSource!=null && key.Length>0?TermSource(key):null;
            var json=new JavaScriptSerializer { MaxJsonLength=8*1024*1024 };
            if(source==null) return json.Serialize(new Dictionary<string,object> { {"lines",new object[0]},{"info","Session neznám (běží ještě?)."} });
            // Živě: obrazovka panelu tmuxu nebo text z okna. Nejde-li (jiná záložka vpředu, okno zmizelo), spadne se na přepis.
            string screen=null;
            if(source[0]=="tmux") screen=ReadTmuxScreen(source[1],source[2]);
            else if(source[0]=="okno") { long handle;if(long.TryParse(source[1],out handle)) screen=ReadWindowText(new IntPtr(handle)); }
            if(screen!=null) return json.Serialize(new Dictionary<string,object> { {"mode",source[0]},{"screen",screen},{"info",""} });
            string path=source[3];
            if(path.Length==0) return json.Serialize(new Dictionary<string,object> { {"lines",new object[0]},{"info","Přepis session neznám."} });
            try {
                long length=new FileInfo(path).Length;
                lock(termCache) { KeyValuePair<long,string> hit;if(termCache.TryGetValue(path,out hit) && hit.Key==length) return hit.Value; }
                var lines=ReadTranscriptTail(path,WebPultTermLines).Select(l => new Dictionary<string,object> { {"kind",l.Kind},{"text",l.Text} }).ToList();
                string result=json.Serialize(new Dictionary<string,object> { {"mode","prepis"},{"lines",lines},{"info",""} });
                lock(termCache) { if(termCache.Count>50) termCache.Clear();termCache[path]=new KeyValuePair<long,string>(length,result); }
                return result;
            } catch(IOException e) { return TermFailed(json,e); } catch(UnauthorizedAccessException e) { return TermFailed(json,e); }
            catch(ArgumentException e) { return TermFailed(json,e); } catch(NotSupportedException e) { return TermFailed(json,e); }
        }
        // „Zobrazit změny“ na mobilu: stejný výstup connect.py changes jako okno Změny na PC (RunChanges + ParseChanges v
        // PultChanges.cs), jen ke čtení. Diff každého souboru nejvýš 300 řádků, ať stránka na mobilu nezamrzne.
        string Changes(string key) {
            var json=new JavaScriptSerializer { MaxJsonLength=8*1024*1024 };
            string distro=ChangesSource!=null && System.Text.RegularExpressions.Regex.IsMatch(key,"^[0-9a-f]{1,64}$")?ChangesSource(key):null;
            if(distro==null) return json.Serialize(new Dictionary<string,object> { {"repos",new object[0]},{"notes",new[]{"Session neznám (běží ještě?)."}} });
            string text=RunChanges(distro,key);
            var notes=new List<string>();
            if(text==null) return json.Serialize(new Dictionary<string,object> { {"repos",new object[0]},{"notes",new[]{"Změny se nepodařilo načíst (connect.py changes)."}} });
            var repos=ParseChanges(text,notes).Select(r => new Dictionary<string,object> {
                {"top",r.Top},{"branch",r.NowBranch.Length>0?r.NowBranch:r.Branch},{"more",r.More},
                {"files",r.Files.Select(f => new Dictionary<string,object> {
                    {"path",f.Path},{"kind",KindName(f.Kind)},{"added",f.Added},{"removed",f.Removed},{"earlier",f.Earlier},
                    {"diff",f.Diff.Take(300).ToArray()},{"cut",Math.Max(0,f.Diff.Count-300)} }).ToList()} }).ToList();
            return json.Serialize(new Dictionary<string,object> { {"repos",repos},{"notes",notes} });
        }
        // Obrazovka panelu tmuxu Abyssy i s barvami (-e = ANSI kódy, stránka je převede), posledních ~300 řádků historie.
        // Argumenty jsou ověřené (CanDetach: panel %číslo, distribuce bez zvláštních znaků). null = nejde.
        static string ReadTmuxScreen(string distro,string pane) {
            if(!System.Text.RegularExpressions.Regex.IsMatch(pane??"","^%[0-9]+$") || !System.Text.RegularExpressions.Regex.IsMatch(distro??"","^[A-Za-z0-9._-]+$")) return null;
            try {
                var start=new System.Diagnostics.ProcessStartInfo("wsl.exe","-d "+distro+" -e tmux -u -L abyssa capture-pane -p -e -J -S -300 -t "+pane) {
                    UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8 };
                using(var p=System.Diagnostics.Process.Start(start)) {
                    var output=p.StandardOutput.ReadToEndAsync();
                    if(!p.WaitForExit(4000)) { try { p.Kill(); } catch(Exception) {} return null; }
                    if(p.ExitCode!=0) return null;
                    string text=output.Result.Replace("\r\n","\n").TrimEnd('\n',' ');
                    return text.Length>0?text:null;
                }
            } catch(System.ComponentModel.Win32Exception) { return null; } catch(InvalidOperationException) { return null; }
        }
        static string TermFailed(JavaScriptSerializer json,Exception e) {
            return json.Serialize(new Dictionary<string,object> { {"lines",new object[0]},{"info","Přepis nejde přečíst: "+e.Message} });
        }

        void Stream(HttpListenerResponse response) {
            lock(streams) {
                if(streams.Count>=MaxStreams) { Reply(response,503,"text/plain; charset=utf-8","Moc otevřených stránek.");return; }
                response.ContentType="text/event-stream; charset=utf-8";
                response.SendChunked=true;
                response.Headers["X-Accel-Buffering"]="no";
                byte[] first=Encoding.UTF8.GetBytes("retry: 3000\ndata: "+state+"\n\n");
                response.OutputStream.Write(first,0,first.Length);response.OutputStream.Flush();
                streams.Add(response);
            }
        }

        // Soubory stránky ve windows\webovy-pult, které server vydá (nic jiného z té složky). Kromě index.html, ta jde na „/“.
        // manifest + sw.js + ikony = PWA (krok 3): pult jde přidat na plochu mobilu a bez PC ukáže „PC nedostupné“.
        // Test WebPultCheck ověří, že každý z nich ve složce je.
        internal static readonly Dictionary<string,string> WebPultStaticFiles=new Dictionary<string,string> {
            {"app.js","text/javascript; charset=utf-8"},{"app.css","text/css; charset=utf-8"},
            {"sw.js","text/javascript; charset=utf-8"},{"manifest.webmanifest","application/manifest+json; charset=utf-8"},
            {"ikona-192.png","image/png"},{"ikona-512.png","image/png"}
        };

        void SendFile(HttpListenerResponse response,string name,string type) {
            string path=Path.Combine(pageDir,name);
            if(!System.IO.File.Exists(path)) { Reply(response,500,"text/plain; charset=utf-8","Chybí soubor stránky "+name+" (windows\\webovy-pult).");return; }
            Reply(response,200,type,System.IO.File.ReadAllBytes(path));
        }
        static void Reply(HttpListenerResponse response,int code,string type,string text) { Reply(response,code,type,Encoding.UTF8.GetBytes(text)); }
        static void Reply(HttpListenerResponse response,int code,string type,byte[] data) {
            response.StatusCode=code;response.ContentType=type;response.ContentLength64=data.Length;
            response.OutputStream.Write(data,0,data.Length);response.Close();
        }

        // Odmítnutí do záznamu, ale stejný login a cesta nejvýš jednou za 10 min (stránka se sama znovu připojuje).
        void LogRefusal(string login,string what) { LogSometimes(login,what,"odmítnuto"); }
        // Které zařízení se ptalo: adresa v síti Tailscale, kterou Serve vždy přepíše svou. Jen do záznamu, práva na ní nestojí.
        static string Device(HttpListenerRequest request) {
            IPAddress address;return IPAddress.TryParse(request.Headers["X-Forwarded-For"]??"",out address)?" · "+address:"";
        }
        void LogSometimes(string login,string what,string result) {
            string key=login+"|"+what;
            lock(refusalLogged) {
                DateTime last;
                if(refusalLogged.TryGetValue(key,out last) && (DateTime.Now-last).TotalMinutes<10) return;
                refusalLogged[key]=DateTime.Now;
            }
            WebPultLogTo(logPath,login.Length>0?login:"(bez Tailscale)",what,result);
        }
    }
    static void WebPultLogTo(string path,string login,string what,string result) {
        try { System.IO.File.AppendAllText(path,DateTime.Now.ToString("s")+"\t"+login+"\t"+what+"\t"+result+"\r\n",new UTF8Encoding(false)); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
}
