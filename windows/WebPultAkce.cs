using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Threading;

// Akce z webového pultu (plán docs/plan-webovy-pult.md, quest:200, krok 2). Jen v režimu „ovladat“ (webovy-pult.txt).
// Z mobilu jde totéž co tlačítky pultu na ploše a stejnými metodami (nic se nedělá podruhé):
//   odpověď na kartu Clauda (PultAnswer → Asks.cs), povolení nástroje JEN JEDNOU a až po druhém klepnutí
//   („Povolit vždy“ zapisuje pravidla natrvalo – to jen na PC), zpráva do session bez okna (TrySendQuiet, PultQuiet.cs),
//   Přerušit (InterruptSession, Health.cs), quest přidat / odškrtnout (Quests.cs).
//   Komunikace (Messages.cs): Skrýt, Navrhnout, Odeslat (jen po druhém klepnutí), Stáhnout teď.
// Z webu NE: „!příkaz“ (spuštění příkazu na PC), „/příkaz“ Claude Code (jde jen přes terminál), odeslání navrženého mailu
// (stránka ho neukazuje celý), snímek obrazovky (jen „Nefotit“), „Povolit vždy“.
// Ochrana proti podvrženému požadavku z cizí stránky (CSRF): akce chodí jen jako POST s hlavičkou X-Abyssa-Pult: 1 a JSON –
// takový požadavek cizí stránka bez svolení serveru (CORS) poslat nemůže; navíc se kontroluje Sec-Fetch-Site a Origin.
// Každá akce jde do webovy-pult-log.tsv: kdy, kdo, co, ke které session, výsledek – bez textu zprávy.
partial class Abyssa {
    // Vypadá požadavek, že ho poslala naše stránka? null = ano, jinak důvod. Čistá funkce kvůli testu (tests/WebPultCheck.cs).
    internal static string WebPultForgery(string marker,string contentType,string fetchSite,string origin,string host) {
        if(marker!="1") return "Chybí hlavička X-Abyssa-Pult – akce posílá jen stránka pultu.";
        if(!(contentType??"").StartsWith("application/json",StringComparison.OrdinalIgnoreCase)) return "Akce se posílají jako JSON.";
        if(!string.IsNullOrEmpty(fetchSite) && fetchSite!="same-origin") return "Požadavek přišel z cizí stránky ("+fetchSite+").";
        if(!string.IsNullOrEmpty(origin) && origin!="https://"+host && origin!="http://"+host) return "Požadavek přišel z cizí adresy ("+origin+").";
        return null;
    }

    // Smí se z webu takhle odpovědět na kartu? null = ano. options = volby karty (prázdné = žádost o snímek obrazovky).
    internal static string WebPultAnswerRefusal(string[] options,bool perm,bool mail,string kind,string text,bool confirmed) {
        options=options??new string[0];
        if(options.Length==0) return kind=="declined"?null:"Snímek obrazovky jde vyfotit jen na PC – z mobilu jen „Nefotit“.";
        if(kind=="option") {
            if(Array.IndexOf(options,text)<0) return "Taková volba na kartě není (karta se mezitím změnila?).";
            if(perm && text=="Povolit vždy") return "„Povolit vždy“ zapisuje pravidlo natrvalo – to jen na PC. Z mobilu Povolit (jednou).";
            if(perm && text=="Povolit" && !confirmed) return "Povolení potvrď druhým klepnutím.";
            // Navržený mail od session: na mobilu je vidět celý (komu, kopie, předmět, text) a odejde až po druhém klepnutí.
            if(mail && text=="Odeslat" && !confirmed) return "Odeslání mailu potvrď druhým klepnutím.";
            return null;
        }
        if(kind=="text") {
            string t=(text??"").Trim();
            return t.Length==0?"Prázdná odpověď.":t.Length>4000?"Odpověď je moc dlouhá (nejvýš 4000 znaků).":null;
        }
        return "Neznámý druh odpovědi.";
    }

    // Zpráva do session z webu: null = smí. „!“ by spustil příkaz na PC, „/“ jde jen přes terminál.
    internal static string WebPultMessageRefusal(string text) {
        string t=(text??"").Trim();
        if(t.Length==0) return "Prázdná zpráva.";
        if(t.Length>4000) return "Zpráva je moc dlouhá (nejvýš 4000 znaků).";
        if(t.StartsWith("!")) return "Příkazy „!…“ se z webu nespouštějí – jen na PC.";
        if(t.StartsWith("/")) return "Příkazy „/…“ jdou jen přes terminál na PC.";
        return null;
    }

    // Poslední hlášky pultu (PultSay) i pro web: výsledek odeslání a přerušení přijde až po chvíli (konektor), ne v odpovědi na POST.
    readonly List<KeyValuePair<DateTime,string>> webPultFeed=new List<KeyValuePair<DateTime,string>>();
    void WebPultNote(string text) {
        if(string.IsNullOrWhiteSpace(text)) return;
        webPultFeed.Insert(0,new KeyValuePair<DateTime,string>(DateTime.Now,text.Replace("\r","").Replace("\n"," ").Trim()));
        if(webPultFeed.Count>5) webPultFeed.RemoveRange(5,webPultFeed.Count-5);
    }

    // Most mezi vlákny: server běží na vláknech .NET, akce sahají na pult a soubory Abyssy → provést na jejím vlákně.
    string WebPultDispatch(string login,Dictionary<string,object> data) {
        var app=System.Windows.Application.Current;
        if(app==null) return "chyba\tAbyssa se zavírá.";
        data["login"]=login;   // ověřený login z Tailscale přepíše, co by poslala stránka (kdo označil chybu z produ)
        try {
            return app.Dispatcher.Invoke(new Func<string>(() => WebPultAct(data)),DispatcherPriority.Normal,CancellationToken.None,TimeSpan.FromSeconds(10))
                ??"chyba\tAbyssa do 10 s neodpověděla – zkus to znovu.";
        } catch(TimeoutException) { return "chyba\tAbyssa do 10 s neodpověděla – zkus to znovu."; }
        catch(OperationCanceledException) { return "chyba\tAbyssa se zavírá."; }   // Dispatcher při zavírání ruší úlohy
    }

    // Terminál na stránce (uživatel 20. 12. 2026: „radši živý terminál, co je na PC, nebo co nejblíž“). Odkud se čte, rozhodne
    // vlákno Abyssy (zná okna a panely); samotné čtení dělá server na svém vlákně:
    //   tmux  = session ve vestavěném terminálu velínu: obrazovka panelu i s barvami (tmux capture-pane),
    //   okno  = session v okně Windows Terminalu s její záložkou vpředu: text z okna (UI Automation, jako režim Text v pultu),
    //   prepis = jinak výtah z přepisu rozhovoru (PultTerminal.cs). Vrací { druh, a, b, cesta k přepisu } nebo null.
    const int WebPultTermLines=40;
    string[] WebPultTermSource(string key) {
        var app=System.Windows.Application.Current;
        if(app==null) return null;
        try {
            return app.Dispatcher.Invoke(new Func<string[]>(() => {
                SessionInfo s;
                if(!sessions.TryGetValue(key,out s)) return null;
                string transcript=s.Transcript.Length>0 && s.Distro.Length>0?@"\\wsl.localhost\"+s.Distro+s.Transcript.Replace('/','\\'):"";
                if(CanDetach(s)) return new[] { "tmux",s.Distro,s.TmuxPane,transcript };
                IntPtr host=TermTextHost(s);
                if(host!=IntPtr.Zero) return new[] { "okno",host.ToInt64().ToString(),"",transcript };
                return new[] { "prepis","","",transcript };
            }),DispatcherPriority.Normal,CancellationToken.None,TimeSpan.FromSeconds(5));
        } catch(TimeoutException) { return null; } catch(OperationCanceledException) { return null; }
    }

    string WebPultChangesSource(string key) {
        var app=System.Windows.Application.Current;
        if(app==null) return null;
        try {
            return app.Dispatcher.Invoke(new Func<string>(() => { SessionInfo s;return sessions.TryGetValue(key,out s) && CanContinue(s)?s.Distro:null; }),
                DispatcherPriority.Normal,CancellationToken.None,TimeSpan.FromSeconds(5));
        } catch(TimeoutException) { return null; } catch(OperationCanceledException) { return null; }
    }

    // Štítky jako v řádku pultu (Pult.cs): pečeť projektu (Projects.cs) a účet Clauda (AccountBadge.cs).
    static string WebColor(System.Windows.Media.Color c) { return "#"+c.R.ToString("X2")+c.G.ToString("X2")+c.B.ToString("X2"); }
    Dictionary<string,object> WebPultBadges(SessionInfo s) {
        var result=new Dictionary<string,object>();
        if(s==null) return result;
        var p=ProjectOf(s);
        if(p!=null) result["project"]=new Dictionary<string,object> { {"name",p.Name},{"mark",p.Mark},{"color",WebColor(p.Wax.Color)} };
        var b=AccountBadgeInfo(s);
        if(b!=null) result["account"]=new Dictionary<string,object> { {"name",b.Name},{"color",WebColor(b.Color)},{"tip",b.Tip} };
        return result;
    }

    // Živá postava na stránce: obrázek přesně toho, co je teď na ploše (póza, chapadla, vape), jednou za 2 s a jen když je
    // stránka otevřená. Stránka si hlídá číslo verze (/postava-verze) a obrázek stáhne, jen když se změnil.
    double webPultFigureAt;
    void WebPultFigureFrame() {
        if(webPult==null || !webPult.HasClients || Now<webPultFigureAt) return;
        webPultFigureAt=Now+2;
        var art=witch.Content as System.Windows.FrameworkElement;
        if(art==null || !witch.IsVisible || art.ActualWidth<2 || art.ActualHeight<2) { webPult.SetFigure(null);return; }
        try {
            var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(art.ActualWidth),(int)Math.Ceiling(art.ActualHeight),96,96,System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(art);
            var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using(var memory=new System.IO.MemoryStream()) { png.Save(memory);webPult.SetFigure(memory.ToArray()); }
        } catch(InvalidOperationException) {} catch(ArgumentException) {} catch(OutOfMemoryException) {}
    }

    // Karty Nového úkolu (PultRoute.cs) pro mobil: stejné údaje, jaké ukazuje karta v pultu. Odložené úkoly (čekají na
    // volnou session, Pending) tlačítka nemají – ty se nevracejí.
    List<Dictionary<string,object>> WebPultRoutes() {
        return routeTasks.Where(t => !t.Pending && t.Edit!=null).Select(t => {
            SessionInfo origin;
            return new Dictionary<string,object> {
                {"id",t.Id},{"title",t.Title},{"why",t.Why},{"prompt",t.Edit.Text},{"recommend",t.Recommend},
                {"origin",t.Origin.Length>0 && sessions.TryGetValue(t.Origin,out origin)?SessionName(origin):""},
                {"questions",t.Answers.Select(a => a.Key).ToArray()},{"answers",t.Answers.Select(a => a.Value.Text).ToArray()},
                {"countdown",t.Countdown!=null},{"folder",RouteNewFolder(t)},{"agent",AgentSession(t)!=null},
                // Jako na kartě v pultu (PultRoute.cs BuildRouteRow): priorita od session, složka, účet, „jako koordinátor“
                // a varování, že účtu došel limit.
                {"priority",t.Priority},
                {"folders",WebPultChoices("f|"+RouteNewFolder(t),() => FolderChoices(RouteNewFolder(t)).Cast<object>().ToList())},
                {"accounts",WebPultAccounts(RouteNewFolder(t))},
                {"account",t.AccountBox!=null?AccountPicked(t.AccountBox):t.Account},
                {"coordinator",t.Coordinator!=null && t.Coordinator.IsChecked==true},
                {"trouble",RouteAccountTrouble(t,RouteNewFolder(t))},
                {"offer",WebPultOffer(t)},   // účet s rezervou na jedno klepnutí (PultRoute.cs RouteOffer), null = nic
            };
        }).ToList();
    }
    Dictionary<string,object> WebPultOffer(RouteTask t) {
        var offer=RouteOffer(t);
        return offer==null?null:new Dictionary<string,object> { {"id",offer.Folder},{"label",RouteOfferText(t,offer)} };
    }
    // Volby pod polem Nový úkol (PultRoute.cs BuildRouteInput): průvodce zadáním, „jako koordinátor“ se složkou, účet.
    Dictionary<string,object> WebPultNewTask() {
        return new Dictionary<string,object> {
            {"guide",File.Exists(routeGuidePath)},
            {"folders",WebPultChoices("f|",() => FolderChoices("").Cast<object>().ToList())},
            {"accounts",WebPultAccounts("")},
        };
    }
    List<object> WebPultAccounts(string cwd) {
        return WebPultChoices("a|"+cwd,() => AccountChoices(cwd).Select(c => (object)new Dictionary<string,object> {
            {"id",c.Item1},{"label",c.Item2},{"enabled",c.Item3} }).ToList());
    }
    // Stav pultu se skládá každou sekundu; složky a účty (čtení souborů, kredity) stačí jednou za 10 s.
    readonly Dictionary<string,KeyValuePair<DateTime,List<object>>> webPultChoices=new Dictionary<string,KeyValuePair<DateTime,List<object>>>();
    List<object> WebPultChoices(string key,Func<List<object>> make) {
        KeyValuePair<DateTime,List<object>> hit;
        if(webPultChoices.TryGetValue(key,out hit) && (DateTime.Now-hit.Key).TotalSeconds<10) return hit.Value;
        if(webPultChoices.Count>40) webPultChoices.Clear();
        var list=make();
        webPultChoices[key]=new KeyValuePair<DateTime,List<object>>(DateTime.Now,list);
        return list;
    }

    // Pomocníci na pozadí (PultWorkers.cs) na mobilu: koordinátor, jeho workeři se stavem jedním slovem a začátkem závěru.
    // Terminál a Změny pomocníka používají stejné /terminal a /zmeny jako session; Zastavit = StopWorker (claude stop,
    // worktree s prací zůstane) po druhém klepnutí. Hotový worker na kartu „Čeká na tebe“ nepatří – tady je jen přehled.
    List<Dictionary<string,object>> WebPultWorkers() {
        ReadWorkersSoon();
        return workers.Values.GroupBy(w => w.Coordinator).OrderBy(g => g.Min(w => w.Started)).Select(g => {
            SessionInfo c;
            return new Dictionary<string,object> {
                {"coordinator",sessions.TryGetValue(g.Key,out c)?SessionName(c):"(session skončila)"},
                {"label",CoordinatorLabel(g.Key)},{"summary",GroupSummary(g)},{"progress",HelpersProgress(g.Key)},
                {"workers",g.OrderBy(w => w.Started).Select(w => {
                    SessionInfo s;sessions.TryGetValue(w.Key,out s);
                    string label=WorkerLabel(w);
                    string result=s!=null && s.State=="idle"?(s.BriefQuestion.Length>0?s.BriefQuestion:s.BriefContext).Replace("\n"," "):"";
                    return new Dictionary<string,object> {
                        {"key",w.Key},{"name",w.Name},{"model",w.Model},{"label",label},
                        {"tone",label.StartsWith("chce") || label.StartsWith("ptá") || label.StartsWith("čeká na tebe")?"otazka":
                                label.StartsWith("točí") || label.StartsWith("stojí")?"riziko":label.StartsWith("hotovo")?"hotovo":s!=null && s.State=="working"?"pracuje":""},
                        {"result",Shorten(result,300)},{"running",s!=null},
                        {"started",w.Started.ToString("HH:mm")},
                    };
                }).ToList()},
            };
        }).ToList();
    }
    // Nový mail z mobilu (jako okno Nový mail na PC, Messages.cs ShowNewMail): jen v režimu send, schránka z přihlášených,
    // Komu, Předmět a text povinné; odejde až po druhém klepnutí, kde je vidět celý. Adresy a odeslání hlídá ještě konektor.
    internal static string WebPultNewMailRefusal(string mode,IList<string> boxes,string box,string to,string subject,string text,bool confirmed) {
        if(mode!="send") return "Nový mail jde poslat jen v režimu odesílání (komunikace.txt: mode = send).";
        if(boxes==null || !boxes.Contains(box)) return "Taková schránka v Komunikaci není přihlášená.";
        if((to??"").Trim().Length==0 || (subject??"").Trim().Length==0 || (text??"").Trim().Length==0) return "Vyplň Komu, Předmět a text.";
        if((to??"").Length>1000 || (subject??"").Length>300 || (text??"").Length>20000) return "Mail je moc dlouhý.";
        return confirmed?null:"Odeslání potvrď druhým klepnutím.";
    }

    // Fotka z mobilu: jen JPEG nebo PNG (podle prvních bajtů), nejvýš 6 MB. null = v pořádku. Čistá funkce kvůli testu.
    internal static string WebPultImageRefusal(byte[] data) {
        if(data==null || data.Length<8) return "Fotka nedorazila.";
        if(data.Length>6*1024*1024) return "Fotka je moc velká (nejvýš 6 MB).";
        bool jpeg=data[0]==0xFF && data[1]==0xD8 && data[2]==0xFF;
        bool png=data[0]==0x89 && data[1]==0x50 && data[2]==0x4E && data[3]==0x47;
        return jpeg || png?null:"Poslat jde jen fotka (JPEG nebo PNG).";
    }
    // Uloží fotku do složky snímků (jako snímek obrazovky, Shots.cs) a vrátí cestu v Linuxu. Běží na vlákně serveru –
    // sahá jen na disk. Staré fotky z mobilu (přes 7 dní) se při tom smažou.
    string WebPultSaveImage(byte[] data) {
        try {
            Directory.CreateDirectory(shotDir);
            foreach(var old in Directory.GetFiles(shotDir,"mobil-*.*").Where(f => DateTime.Now-File.GetLastWriteTime(f)>TimeSpan.FromDays(7)))
                try { File.Delete(old); } catch(IOException) {}
            string path=Path.Combine(shotDir,"mobil-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+(data[0]==0x89?".png":".jpg"));
            File.WriteAllBytes(path,data);
            return WslPath(path);
        } catch(IOException) { return null; } catch(UnauthorizedAccessException) { return null; }
    }

    // Složka nové session zadaná z webu: jen cesta v Linuxu bez znaků, které by šly do příkazu (stejně hlídá PickTarget v Launch.cs); před ní smí být jméno distribuce (Debian:/home/…).
    internal static string WebPultFolderRefusal(string folder) {
        if(string.IsNullOrEmpty(folder)) return null;
        if(!System.Text.RegularExpressions.Regex.IsMatch(folder,"\\A([A-Za-z0-9._-]{2,}:)?/") || folder.Length>300 || System.Text.RegularExpressions.Regex.IsMatch(folder,@"[""'`$;&|<>\\\r\n]")) return "Složka musí být cesta v Linuxu (/home/…).";
        return null;
    }

    // Psaní do terminálu z mobilu (uživatel 20. 12. 2026: „dá se na mobilu do terminálu i psát?“) – jen u session ve vestavěném
    // terminálu velínu (tmux): text se vloží jako při Ctrl+Shift+V (tmux paste-buffer, ne po znacích) a odešle Enterem, nebo
    // jedna klávesa ze seznamu (Esc, šipky, Tab, Enter, Backspace) – tím jde z mobilu vybrat i volbu v dialogu terminálu.
    // Je to totéž jako psát do terminálu na PC (i „!příkaz“), proto jen v režimu ovladat a se záznamem.
    static readonly string[] WebPultKeys={ "Escape","Enter","Up","Down","Tab","BSpace" };
    internal static string WebPultTypeRefusal(string text,string key) {
        bool hasText=!string.IsNullOrEmpty(text),hasKey=!string.IsNullOrEmpty(key);
        if(hasText==hasKey) return "Pošli buď text, nebo jednu klávesu.";
        if(hasKey && Array.IndexOf(WebPultKeys,key)<0) return "Tuhle klávesu z webu poslat nejde.";
        if(hasText && text.Length>4000) return "Text je moc dlouhý (nejvýš 4000 znaků).";
        return null;
    }
    // true = tmux text převzal (wsl.exe doběhl s kódem 0). false = nejde (20. 12. 2026: wsl.exe z Windows padal na E_UNEXPECTED).
    static bool WebPultTmuxType(string distro,string pane,string text,string key) {
        string t="tmux -u -L abyssa ";
        string script=key!=null && key.Length>0?t+"send-keys -t '"+pane+"' "+key
            :t+"load-buffer -b web - && "+t+"paste-buffer -p -d -b web -t '"+pane+"' && sleep 0.2 && "+t+"send-keys -t '"+pane+"' Enter";
        try {
            var start=new System.Diagnostics.ProcessStartInfo("wsl.exe","-d "+distro+" -e sh -c \""+script+"\"") {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true };
            using(var p=System.Diagnostics.Process.Start(start)) {
                if(key==null || key.Length==0) { var input=new System.IO.StreamWriter(p.StandardInput.BaseStream,new System.Text.UTF8Encoding(false));input.Write(text);input.Close(); }
                else p.StandardInput.Close();
                return p.WaitForExit(5000) && p.ExitCode==0;
            }
        } catch(System.ComponentModel.Win32Exception) {} catch(InvalidOperationException) {} catch(System.IO.IOException) {}
        return false;
    }
    // Psaní do terminálu se nepovedlo (okno/záložka ani tmux): text nesmí tiše zmizet (uživatel 20. 12. 2026: „chci pokaždé
    // přístup tam i tam, nebo by se to nemělo nabízet“) – pošle se jako zpráva do schránky session, jako pole Napsat session.
    // Klávesu (Esc, šipky…) tak poslat nejde, to se řekne v hláškách.
    void WebPultTypeFailed(string key,string text,string press,string why) {
        SessionInfo s;
        if(!sessions.TryGetValue(key,out s)) return;
        if(press.Length==0 && (s.State=="idle" || s.State=="working") && TrySendQuiet(key,text.Trim(),new PultRow(),null))
            PultSay(T("Do terminálu „{0}“ psát nešlo ({1}) – text jsem poslala jako zprávu do session.",SessionName(s),why));
        else PultSay(T("Do terminálu „{0}“ psát nešlo ({1}) – {2} nenapsáno.",SessionName(s),why,press.Length>0?T("klávesa"):T("text")));
    }

    // Session v okně Windows Terminalu (uživatel 20. 12. 2026: „pořád nemůžu psát do terminálu na mobilu“): stejná cesta jako
    // Přerušit (Health.cs InterruptSession) – okno dopředu, a teprve když je vpředu správná záložka, klávesy přes SendInput.
    // Text se vypíše jako jeden řádek (konce řádků = mezery, Enter by ho odeslal předčasně) a odešle Enterem.
    // Na PC si okno na chvíli vezme klávesnici; při zamčené obrazovce to nejde – hláška to řekne.
    bool WebPultCanType(SessionInfo s) { IntPtr host;return CanDetach(s) || sessionHosts.TryGetValue(s.Key,out host) && IsWindow(host); }
    static readonly Dictionary<string,ushort> WebPultVk=new Dictionary<string,ushort> { {"Escape",0x1B},{"Enter",0x0D},{"Up",0x26},{"Down",0x28},{"Tab",0x09},{"BSpace",0x08} };
    void WebPultWindowType(SessionInfo s,IntPtr host,string text,string press) {
        FocusSession(s.Key);
        int tries=0;Action wait=null;
        wait=delegate {
            if(GetForegroundWindow()==host && WrongTab(s,host)==null) {
                if(press.Length>0) {
                    ushort vk=WebPultVk[press];uint ext=(uint)(vk==0x26 || vk==0x28?1:0);   // šipky = rozšířené klávesy
                    Send(KeyEvent(vk,0,ext),KeyEvent(vk,0,ext|2));
                } else { TypeText(text.Replace("\r\n"," ").Replace("\n"," ").Replace("\r"," "));After(150,PressEnter); }
                return;
            }
            if(++tries>30) { WebPultTypeFailed(s.Key,text,press,T("záložka se na PC nedostala dopředu – zamčeno nebo jiné okno vpředu"));return; }
            After(400,wait);
        };
        After(300,wait);
    }

    // Komunikace na mobilu (uživatel 20. 12. 2026: „na mobilu nemáme komunikaci“): stejné zprávy jako okno Komunikace
    // (Messages.cs MessagesVisible – už bez skrytých), stejný režim (komunikace.txt) a stejné metody: Skrýt (MessagesHide),
    // Navrhnout (MessagesRequestDraft), Odeslat (MessagesSendReply) – odeslání jen po druhém klepnutí, kde je vidět kam a
    // přesný text. Odkaz jen https:// (slack:// by na mobilu nemusel jít). Nový mail z mobilu: akce mail-novy (WebPultNewMailRefusal).
    Dictionary<string,object> WebPultMessages() {
        var errors=messagesSources.Where(x => !(x.ContainsKey("ok") && x["ok"] is bool && (bool)x["ok"]))
            .Select(x => MessagesField(x,"name")+": "+MessagesField(x,"error")).ToList();
        var items=messagesMode=="off"?new List<Dictionary<string,object>>():MessagesVisible().Select(i => {
            string id=MessagesField(i,"id"),link=MessagesField(i,"link"),draft;
            double ts;double.TryParse(MessagesField(i,"time"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out ts);
            return new Dictionary<string,object> {
                {"id",id},{"source",MessagesField(i,"source")},{"conversation",MessagesField(i,"conversation")},{"from",MessagesField(i,"from")},
                {"when",ts>0?new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(ts).ToLocalTime().ToString("d. M. H:mm"):""},
                {"count",MessagesField(i,"count")},{"subject",MessagesField(i,"subject")},{"text",Shorten(MessagesField(i,"text"),3000)},
                {"link",link.StartsWith("https://")?link:""},{"target",MessagesTarget(i)},
                {"draft",messagesDrafts.TryGetValue(id,out draft)?draft:""},
                {"drafting",messagesDrafting.Contains(id)},{"sending",messagesSending.Contains(id)},
            };
        }).ToList();
        return new Dictionary<string,object> { {"mode",messagesMode},{"fetching",messagesFetching},{"errors",errors},{"items",items},
            {"mailboxes",messagesMode=="send"?MessagesMailboxes():new List<string>()},
            {"sources",messagesSources.Select(x => MessagesField(x,"name")).ToArray()} };
    }
    // Smí se z webu tohle udělat se zprávou? null = ano. Čistá funkce kvůli testu.
    internal static string WebPultMessagesRefusal(string mode,string what,string text,bool confirmed) {
        if(mode=="off") return "Komunikace je vypnutá (komunikace.txt).";
        if(what=="skryt" || what=="stahnout") return null;
        if(mode!="send") return "Komunikace je jen ke čtení (komunikace.txt: mode = send zapne odpovídání).";
        if(what=="navrh") return (text??"").Length>4000?"Pokyn je moc dlouhý (nejvýš 4000 znaků).":null;
        if(what=="odeslat") {
            string t=(text??"").Trim();
            if(t.Length==0) return "Prázdnou odpověď neposílám.";
            if(t.Length>8000) return "Odpověď je moc dlouhá (nejvýš 8000 znaků).";
            return confirmed?null:"Odeslání potvrď druhým klepnutím.";
        }
        return "Neznámá akce se zprávou.";
    }

    // Označení chyby z produ z webu: jen chyby=oznacovat, Ignorovat a Opraveno po druhém klepnutí (Ignorovat chybu
    // natrvalo umlčí, Opraveno ji zhasne až do návratu po nasazení opravy). Revizi a odkaz hlídá ProdMarkRefusal.
    internal static string WebPultProdRefusal(string prodErrors,string stateName,bool confirmed) {
        if(prodErrors!="oznacovat") return "Chyby z produ jsou na webu jen ke čtení (webovy-pult.txt: chyby=oznacovat).";
        if((stateName=="ignorovat" || stateName=="opraveno") && !confirmed) return "Potvrď druhým klepnutím.";
        return null;
    }

    // Jedna akce na vlákně Abyssy. Vrací „ok\t<hláška>“ nebo „chyba\t<hláška>“.
    string WebPultAct(Dictionary<string,object> data) {
        Func<string,string> field=name => { object v;return data.TryGetValue(name,out v) && v!=null?Convert.ToString(v):""; };
        string what=field("co"),key=field("klic"),text=field("text");
        bool confirmed=field("potvrzeno").Equals("true",StringComparison.OrdinalIgnoreCase);
        SessionInfo s;
        switch(what) {
            case "odpoved": {
                var ask=openAsks.FirstOrDefault(a => a.Key==key);
                if(ask==null) return "chyba\tKarta už neplatí (vyřízená jinde nebo vypršela).";
                string kind=field("druh");
                string refusal=WebPultAnswerRefusal(ask.Options,ask.Key.StartsWith("perm"),mailProposals.ContainsKey(ask.Key),kind,text,confirmed);
                if(refusal!=null) return "chyba\t"+refusal;
                PultAnswer(ask.Key,kind,kind=="text"?text.Trim():text);
                return "ok\t"+(kind=="declined"?"Bez snímku.":kind=="text"?"Odpověď předána.":"Předáno: "+text);
            }
            case "zprava": {
                string refusal=WebPultMessageRefusal(text);
                if(refusal!=null) return "chyba\t"+refusal;
                if(!sessions.TryGetValue(key,out s)) return "chyba\tSession už neběží.";
                if(s.State!="idle" && s.State!="working") return "chyba\tSession čeká na volbu v terminálu – text by spadl do ní.";
                if(!TrySendQuiet(key,text.Trim(),new PultRow(),null)) return "chyba\tBez okna to nejde (pult-bez-okna-off) – pošli to na PC.";
                return "ok\tOdesílám do „"+SessionName(s)+"“…";
            }
            case "prerusit":
                if(!sessions.TryGetValue(key,out s) || s.State!="working") return "chyba\tSession nepracuje – není co přerušit.";
                InterruptSession(key);
                return "ok\tPřerušuji „"+SessionName(s)+"“…";
            case "ukol": {
                // Nový úkol z mobilu = totéž, jako když ho napíšeš do pole Nový úkol v pultu (PultRoute.cs): Claude ho rozdělí
                // a doporučené se po 8 s samo potvrdí (nová session). Karta s volbami se ukáže na PC; na mobilu jsou hlášky.
                string t=text.Trim();
                if(t.Length==0 || t.Length>4000) return "chyba\tÚkol musí mít 1–4000 znaků.";
                if(routeInput==null) ShowPult();   // pole Nový úkol vzniká s oknem pultu
                if(routeInput==null) return "chyba\tPult na PC nejde otevřít.";
                if(routeWaiting!=null) return "chyba\tClaude ještě rozděluje předchozí úkol – zkus to za chvilku.";
                // Volby pod polem jako na PC: „jako koordinátor“ se složkou (prázdná = podle zadání) a účet.
                bool coordinator=field("koordinator").Equals("true",StringComparison.OrdinalIgnoreCase);
                string folder=field("slozka").Trim(),account=field("ucet");
                string bad=WebPultFolderRefusal(folder);
                if(bad!=null) return "chyba\t"+bad;
                SetRouteCoordinator(coordinator);
                if(coordinator && folder.Length>0) routeFolder.Text=folder;
                FillAccountBox(routeAccount,"",account);
                if(AccountPicked(routeAccount)!=account) return "chyba\tTen účet teď vybrat nejde (odhlášený?).";
                routeInput.Text=t;
                int cards=routeTasks.Count;
                StartRoute();
                if(routeTasks.Count>cards) return "ok\tÚkol čeká na kartě: "+routeTasks[routeTasks.Count-1].Why;
                if(routeWaiting!=null) return "ok\t"+(coordinator?"Abyssa hledá složku pro koordinátora (pár sekund).":"Claude úkol rozděluje (pár sekund); nová session se otevře sama – sleduj hlášky.");
                return routeInput.Text.Length==0?"ok\tOtevírám koordinátora ve složce "+folder+".":"chyba\tÚkol se nepodařilo předat – viz hlášky.";
            }
            case "terminal": {
                if(!sessions.TryGetValue(key,out s)) return "chyba\tSession už neběží.";
                string press=field("klavesa");
                string refusal=WebPultTypeRefusal(text,press);
                if(refusal!=null) return "chyba\t"+refusal;
                if(!CanDetach(s)) {
                    IntPtr host;
                    if(!sessionHosts.TryGetValue(key,out host) || !IsWindow(host)) return "chyba\tNevím, ve kterém okně session běží – tady použij pole Napsat session.";
                    WebPultWindowType(s,host,text,press);
                    pultServed[key]=DateTime.Now;
                    return "ok\t"+(press.Length>0?"Klávesa "+press+" → okno „"+SessionName(s)+"“.":"Píšu do okna „"+SessionName(s)+"“.");
                }
                string distro=s.Distro,pane=s.TmuxPane,typed=text;
                string sessionKey=key;var ui=System.Windows.Application.Current.Dispatcher;
                ThreadPool.QueueUserWorkItem(delegate {
                    if(!WebPultTmuxType(distro,pane,typed,press))
                        ui.BeginInvoke(new Action(delegate { WebPultTypeFailed(sessionKey,typed,press,T("PC teď nemůže do WSL/tmuxu")); }));
                });
                pultServed[key]=DateTime.Now;
                return "ok\t"+(press.Length>0?"Klávesa "+press+" → „"+SessionName(s)+"“.":"Napsáno do terminálu „"+SessionName(s)+"“.");
            }
            case "rozhodit": {
                // Karta Nového úkolu z mobilu: stejné volby jako na PC (RouteDecide), zadání a odpovědi na otázky z mobilu.
                var t=routeTasks.FirstOrDefault(x => x.Id==key && !x.Pending && x.Edit!=null);
                if(t==null) return "chyba\tÚkol už na pultu není (rozhodnutý nebo zahozený).";
                if(t.Countdown!=null) { t.Countdown.Stop();t.Countdown=null; }
                string choice=field("volba");
                if(choice=="zastavit") return "ok\tOdpočet zastaven – vyber, kam úkol poslat.";
                object prompt;
                if(data.TryGetValue("zadani",out prompt) && prompt is string && ((string)prompt).Trim().Length>0) t.Edit.Text=((string)prompt).Trim();
                object answers;
                if(data.TryGetValue("odpovedi",out answers) && answers is System.Collections.IEnumerable && !(answers is string)) {
                    int i=0;
                    foreach(object a in (System.Collections.IEnumerable)answers) { if(i<t.Answers.Count && a is string) t.Answers[i].Value.Text=(string)a;i++; }
                }
                // Složka, účet a „jako koordinátor“ z karty na mobilu – nastaví se do karty v pultu a rozhodne RouteDecide jako na PC.
                string folder=field("slozka").Trim(),account=field("ucet");
                string bad=WebPultFolderRefusal(folder);
                if(bad!=null) return "chyba\t"+bad;
                if(folder.Length>0 && t.FolderBox!=null) t.FolderBox.Text=folder;
                if(data.ContainsKey("ucet") && t.AccountBox!=null) {
                    FillAccountBox(t.AccountBox,RouteNewFolder(t),account);
                    if(AccountPicked(t.AccountBox)!=account) return "chyba\tTen účet teď vybrat nejde (odhlášený?).";
                }
                if(data.ContainsKey("koordinator") && t.Coordinator!=null) t.Coordinator.IsChecked=field("koordinator").Equals("true",StringComparison.OrdinalIgnoreCase);
                if(t.Coordinator!=null && t.Coordinator.IsChecked==true && choice!="new" && choice!="drop") return "chyba\tKoordinátor je vždy nová session – zvol Nová session.";
                if(choice=="drop") { RouteRemove(t);PultSay(T("„{0}“ zahozeno.",t.Title));return "ok\tZahozeno."; }
                if(choice=="new" || choice=="note") { RouteDecide(t,choice,null);return "ok\t"+(choice=="new"?"Otevírám novou session…":"Zapsáno do questů."); }
                if(choice=="agent") {
                    string agent=AgentSession(t);
                    if(agent==null) return "chyba\tNení session, která by agenta pustila.";
                    RouteDecide(t,"agent",agent);return "ok\tPředáno session na agenta.";
                }
                if(choice=="session") {
                    string target=field("cil");
                    if(!sessions.ContainsKey(target)) return "chyba\tTa session už neběží.";
                    RouteDecide(t,"session",target);return "ok\tPředáno do session.";
                }
                return "chyba\tNeznámá volba.";
            }
            case "odlozit":
            case "pozdeji": {
                // Odložit / Na později z řádku „Čeká na tebe“ – totéž jako tlačítka v pultu (Pult.cs, PultCompact.cs).
                var item=PultItems().FirstOrDefault(i => i.Key==key);
                if(item==null) return "chyba\tŘádek už na pultu není.";
                if(what=="pozdeji") {
                    if(item.Session==null || item.Ask!=null) return "chyba\tNa později jde jen u session bez otevřené karty.";
                    AddQuest(LaterNote(item.Session));
                }
                PutAway(item.Key,item.Stable);pultRows.Remove(item.Key);PultFrame();
                return "ok\t"+(what=="pozdeji"?"Zapsáno do questů a schováno.":"Odloženo, dokud se v session něco nezmění.");
            }
            case "zapsat-kontext": {
                if(!sessions.TryGetValue(key,out s)) return "chyba\tSession už neběží.";
                if(s.State!="idle" && s.State!="working") return "chyba\tSession čeká na volbu v terminálu.";
                if(!TrySendQuiet(key,ContextRequest(),new PultRow(),null)) return "chyba\tBez okna to nejde (pult-bez-okna-off) – pošli to na PC.";
                return "ok\tProsba o zápis kontextu odeslána do „"+SessionName(s)+"“.";
            }
            case "svitek": {
                // Akce svitku session z mobilu (Ukončit, Uklidit, Nový úkol /clear, Převzít, Navázat, Předat): stejný seznam
                // a stejné metody jako svitek na ploše (Sessions.cs SessionScrollActions). Co teď nejde, v seznamu není.
                if(!sessions.TryGetValue(key,out s)) return "chyba\tSession už neběží.";
                string id=field("akce");
                var a=SessionScrollActions(s).FirstOrDefault(x => x.Id==id && !x.PcOnly);
                if(a==null) return "chyba\tTahle akce teď u „"+SessionName(s)+"“ nejde (stav se mezitím změnil).";
                if(a.Confirm && !confirmed) return "chyba\tNevratná akce – potvrď ji.";
                a.Run();
                pultServed[key]=DateTime.Now;
                return "ok\t"+a.Label+": „"+SessionName(s)+"“ – průběh v hláškách.";
            }
            case "zpravy-skryt":
            case "zpravy-navrh":
            case "zpravy-odeslat":
            case "zpravy-stahnout": {
                string kind=what.Substring(7);
                string refusal=WebPultMessagesRefusal(messagesMode,kind,text,confirmed);
                if(refusal!=null) return "chyba\t"+refusal;
                if(kind=="stahnout") {
                    if(messagesFetching) return "ok\tUž stahuji…";
                    MessagesFetch();return "ok\tStahuji nové zprávy…";
                }
                var item=MessagesItem(key);
                if(item==null || MessagesHidden().Contains(key)) return "chyba\tZpráva už v Komunikaci není (skrytá nebo odeslaná).";
                if(kind=="skryt") { messagesDrafts.Remove(key);MessagesHide(key);return "ok\tSkryto."; }
                if(kind=="navrh") {
                    if(messagesDrafting.Contains(key)) return "chyba\tNávrh se už píše.";
                    MessagesRequestDraft(item,text,delegate(string draft,string error) {
                        WebPultNote(error==null?"Návrh odpovědi hotový ("+MessagesField(item,"conversation")+").":"Návrh nevyšel: "+error);
                    });
                    return "ok\tClaude píše návrh odpovědi (nic neodešle)…";
                }
                if(messagesSending.Contains(key)) return "chyba\tOdpověď se už odesílá.";
                MessagesSendReply(item,text,delegate(string error) {
                    WebPultNote(error==null?"Odesláno ("+MessagesField(item,"conversation")+").":"Neodešlo se: "+error);
                    if(error==null) Say("Odesláno z mobilu.");
                });
                return "ok\tOdesílám…";
            }
            case "pruvodce": {
                bool on=field("zapnout").Equals("true",StringComparison.OrdinalIgnoreCase);
                if(routeGuide==null) ShowPult();   // zaškrtávátko vzniká s oknem pultu
                SetRouteGuide(on);
                return "ok\t"+(on?"Průvodce zadáním zapnutý – Claude se u Nového úkolu doptá.":"Průvodce zadáním vypnutý.");
            }
            case "nastaveni-haiku": {
                bool on=field("zapnout").Equals("true",StringComparison.OrdinalIgnoreCase);
                SetPultHaiku(on);
                return "ok\t"+(on?"Haiku shrnuje od příští hotové odpovědi (stojí trochu kreditů).":"Shrnutí zase bez AI.");
            }
            case "snimek": {
                // Karta „Claude chce vidět“ z mobilu: vyfotí se PC – okno, ve kterém jsi naposledy pracoval, nebo celá
                // obrazovka (monitor s myší). Výřez jde jen na PC (táhne se myší). Stejné PultAnswer jako tlačítka v pultu.
                var ask=openAsks.FirstOrDefault(a => a.Key==key && (a.Options==null || a.Options.Length==0));
                if(ask==null) return "chyba\tKarta už neplatí (vyřízená jinde nebo vypršela).";
                string where=field("kde"),askKey=ask.Key;
                if(where=="okno") {
                    string path=ShootWindow(lastForeign);
                    if(path==null) return "chyba\tOkno vyfotit nešlo (je minimalizované?) – zkus celou obrazovku.";
                    PultAnswer(askKey,"shot",path);
                    return "ok\tSnímek okna předán Claudovi.";
                }
                if(where!="obrazovka") return "chyba\tNeznámý snímek.";
                ShootScreenSoon(delegate(string path) {
                    if(path!=null) PultAnswer(askKey,"shot",path);
                    WebPultNote(path!=null?"Snímek obrazovky předán Claudovi.":"Obrazovku vyfotit nešlo.");
                });
                return "ok\tFotím obrazovku…";
            }
            case "worker-zastavit": {
                WorkerInfo w;
                ReadWorkersSoon();
                if(!workers.TryGetValue(key,out w) || !sessions.TryGetValue(key,out s)) return "chyba\tPomocník už neběží.";
                if(!confirmed) return "chyba\tZastavení potvrď druhým klepnutím.";
                StopWorker(w,s);
                return "ok\tZastavuji pomocníka "+w.Name+" (jeho worktree s prací zůstává).";
            }
            case "quest": {
                string t=text.Trim();
                if(t.Length==0 || t.Length>1000) return "chyba\tQuest musí mít 1–1000 znaků.";
                AddQuest(t);
                return "ok\tZapsáno do questů.";
            }
            case "quest-hotovo": {
                int id;
                if(!int.TryParse(key,out id) || id<=0) return "chyba\tNeznámý quest.";
                LoadQuests(false);
                var q=quests.FirstOrDefault(x => x.Id==id && !x.Done);
                if(q==null) return "chyba\tQuest #"+id+" už je hotový nebo není.";
                ToggleQuest(q);
                return "ok\tQuest #"+id+" odškrtnut.";
            }
            case "mail-novy": {
                string box=field("schranka"),to=field("komu").Trim(),cc=field("kopie").Trim(),subject=field("predmet").Trim();
                string refusal=WebPultNewMailRefusal(messagesMode,MessagesMailboxes(),box,to,subject,text,confirmed);
                if(refusal!=null) return "chyba\t"+refusal;
                var mail=new Dictionary<string,object>{{"source",box},{"to",to},{"cc",cc},{"subject",subject},{"text",text.Trim()}};
                MessagesSendNew(mail,delegate(string error) {
                    WebPultNote(error==null?"Mail odeslán ("+subject+").":"Mail neodešel: "+error);
                    if(error==null) Say("Mail odeslán z mobilu.");
                });
                return "ok\tOdesílám mail…";
            }
            case "quest-vratit": {
                int id;
                if(!int.TryParse(key,out id) || id<=0) return "chyba\tNeznámý quest.";
                LoadQuests(false);
                var q=quests.FirstOrDefault(x => x.Id==id && x.Done);
                if(q==null) return "chyba\tQuest #"+id+" už je otevřený nebo není.";
                ToggleQuest(q);
                return "ok\tQuest #"+id+" vrácen mezi otevřené.";
            }
            case "quest-pripominka": {
                // Karta připomínky na PC: Vyřízeno (příště zase podle času) nebo Za 10 min (ConfirmQuest, Quests.cs).
                LoadQuests(false);
                var q=quests.FirstOrDefault(x => x.Key==key && !x.Done);
                if(q==null || !questDue.Contains(q.Key)) return "chyba\tPřipomínka už je vyřízená.";
                bool later=field("volba")=="pozdeji";
                ConfirmQuest(q.Key,later);
                return "ok\t"+(later?"Připomenu znovu za 10 minut.":"Vyřízeno, příště zase podle času.");
            }
            case "prod-oznacit": {
                string stateName=field("stav"),link=field("odkaz"),state;
                string refusal=WebPultProdRefusal(webPult!=null?webPult.Settings.ProdErrors:"vypnuto",stateName,confirmed);
                if(refusal==null) refusal=ProdMarkRefusal(stateName,ref link,out state);else state="";
                if(refusal!=null) return "chyba\t"+refusal;
                var done=MarkProdErrors(new[]{key},state,link,"web ("+field("login")+")",null);
                if(done.Count==0) return "chyba\tChybu už hlídač nezná.";
                return "ok\t"+done[0]["popisek"]+": "+done[0]["stav_text"]+".";
            }
            default: return "chyba\tNeznámá akce.";
        }
    }
}
