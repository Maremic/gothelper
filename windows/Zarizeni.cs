using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

// Abyssa na více počítačích, etapa 1 (plán docs/plan-vice-zarizeni.md, quest:305): společný přehled, jen ke čtení.
// Každé PC má svou Abyssu a jen ta na něm něco dělá. Ostatní se jí přes soukromou síť Tailscale zeptají na adresu /prehled
// a dostanou úzký výpis: jméno PC, session (název, složka, stav) a otevřené questy. Nic víc – žádné zadání, odpovědi,
// terminál, zprávy ani chyby z produkce (ty má jen /stav pro vlastní mobil).
//
// PRÁVA PODLE ZAŘÍZENÍ. Přihlašovací jméno Tailscale je na všech zařízeních uživatele stejné, takže samo nepozná mobil od
// druhého PC. Proto Tailscale ke každému požadavku přidá, co smí KONKRÉTNÍ zařízení (hlavička Tailscale-App-Capabilities;
// uděluje se v pravidlech sítě, podvrženou hlavičku Serve zahodí):
//   cist    = jen /prehled (druhé PC)
//   ovladat = celý webový pult podle rezim= (mobil)
// Zapnuté spojení (spojeni=zapnuto) práva podle zařízení vždy vynutí. Chybějící nebo nečitelné právo = žádné právo.
//
// Nastavení je ve webovy-pult.txt (WebPult.cs): prava=, spojeni=, nazev=, barva=, pocitace=. Výchozí je vše jako dřív.
partial class Abyssa {
    // Jméno oprávnění v pravidlech Tailscale (tvar doména/cesta) a v `tailscale serve --accept-app-caps=…`.
    internal const string DeviceCapability="maremic.github.io/cap/gothelper";
    static readonly string deviceIdPath=Path.Combine(settingsDir,"zarizeni-id.txt");

    // Barvy štítku PC. Na web jde jen jméno (app.css „pc-…“), aby cizí PC nemohlo poslat nic než jméno ze seznamu.
    static readonly Dictionary<string,Color> deviceColors=new Dictionary<string,Color> {
        {"fialova",Color.FromRgb(0xB0,0x7C,0xFF)},{"modra",Color.FromRgb(0x6F,0xB3,0xFF)},{"zelena",Color.FromRgb(0x6F,0xBF,0x8A)},
        {"zluta",Color.FromRgb(0xE8,0xB0,0x4B)},{"ruzova",Color.FromRgb(0xF0,0x8F,0xC0)},{"tyrkysova",Color.FromRgb(0x5F,0xD0,0xD0)} };
    internal static string DeviceColor(string name) {
        name=(name??"").Trim().ToLowerInvariant().Replace("á","a").Replace("é","e").Replace("ů","u").Replace("ž","z").Replace("ý","y");
        return deviceColors.ContainsKey(name)?name:"fialova";
    }
    // Název PC do štítku: krátký, jen písmena, číslice, mezera, tečka, pomlčka. Prázdný = jméno počítače ve Windows.
    internal static string DeviceName(string name) {
        name=Regex.Replace(name??"",@"[^\p{L}\p{N} ._-]","").Trim();
        if(name.Length==0) name=Environment.MachineName.ToLowerInvariant();
        return name.Length>24?name.Substring(0,24):name;
    }
    // Adresa druhého PC → „https://pc.sit.ts.net“, nebo null. Jen adresy Tailscale; http://127.0.0.1:port je pro zkoušku dvou
    // Abyss na jednom počítači. Přísně, protože adresa jde do ochranné hlavičky stránky (connect-src).
    internal static string DeviceOrigin(string address) {
        address=(address??"").Trim().TrimEnd('/').ToLowerInvariant();
        if(Regex.IsMatch(address,@"^[a-z0-9-]+(\.[a-z0-9-]+)+\.ts\.net$")) address="https://"+address;
        return Regex.IsMatch(address,@"^https://[a-z0-9-]+(\.[a-z0-9-]+)+\.ts\.net(:[0-9]{2,5})?$") ||
            Regex.IsMatch(address,@"^http://127\.0\.0\.1:[0-9]{4,5}$")?address:null;
    }

    // Co smí zařízení podle hlavičky od Tailscale. Tvar: {"maremic.github.io/cap/gothelper":[{"prava":["cist"]}]}.
    // Cokoli nečekaného (chybí, není JSON, jiný tvar, neznámé právo) = nic nepřidá, nikdy ne „asi může“.
    internal static HashSet<string> ParseDeviceRights(string header) {
        var rights=new HashSet<string>();
        if(string.IsNullOrEmpty(header) || header.Length>16384) return rights;
        Dictionary<string,object> all;
        try { all=new JavaScriptSerializer().DeserializeObject(header) as Dictionary<string,object>; }
        catch(ArgumentException) { return rights; } catch(InvalidOperationException) { return rights; }
        object grants;
        if(all==null || !all.TryGetValue(DeviceCapability,out grants) || !(grants is object[])) return rights;
        foreach(object grant in (object[])grants) {
            var map=grant as Dictionary<string,object>;object list;
            if(map==null || !map.TryGetValue("prava",out list) || !(list is object[])) continue;
            foreach(object right in (object[])list) if("cist".Equals(right) || "ovladat".Equals(right)) rights.Add((string)right);
        }
        return rights;
    }
    // Smí zařízení na tuhle adresu? null = ano, jinak důvod. Volá se až po kontrole loginu (WebPultRefusal).
    internal static string DeviceRefusal(WebPultSettings set,string path,string header) {
        bool overview=path=="/prehled";
        if(overview && !set.Link) return "Spojení počítačů je tady vypnuté (webovy-pult.txt: spojeni=zapnuto).";
        if(!set.DeviceRights) return null;   // dnešní chování: rozhoduje jen login
        var rights=ParseDeviceRights(header);
        if(rights.Contains("ovladat") || overview && rights.Contains("cist")) return null;
        return rights.Count>0?"Tohle zařízení smí jen číst přehled, ne otevřít pult.":
            "Tohle zařízení nemá v pravidlech Tailscale žádné právo k Abysse (docs/vice-pocitacu.md).";
    }

    // Trvalé id tohoto PC (jméno se může změnit). Podle něj stránka pozná, že dvě adresy vedou na stejný počítač.
    static string deviceId;
    static string DeviceId() {
        if(deviceId!=null) return deviceId;
        try {
            string old=File.Exists(deviceIdPath)?File.ReadAllText(deviceIdPath).Trim():"";
            if(!Regex.IsMatch(old,"^[0-9a-f]{32}$")) { old=Guid.NewGuid().ToString("N");File.WriteAllText(deviceIdPath,old); }
            deviceId=old;
        } catch(IOException) { deviceId=Guid.NewGuid().ToString("N"); } catch(UnauthorizedAccessException) { deviceId=Guid.NewGuid().ToString("N"); }
        return deviceId;
    }

    // Úzký výpis pro ostatní počítače. Nové pole sem přidávej jen vědomě: odchází z tohoto PC bez ptaní.
    internal const int OverviewSessions=60,OverviewQuests=100;
    string DeviceOverview(WebPultSettings set) {
        return DeviceOverviewJson(DeviceId(),set,PultItems().Count(),
            ShownSessions().Select(s => new[]{ SessionName(s),SessionWhere(s),SessionStateText(s),StateToneKey(s),s.Changed.ToLocalTime().ToString("HH:mm") }),
            quests.Where(q => !q.Done).Select(q => new KeyValuePair<int,string>(q.Id,q.Text)));
    }
    internal static string DeviceOverviewJson(string id,WebPultSettings set,int waiting,IEnumerable<string[]> sessionRows,IEnumerable<KeyValuePair<int,string>> questRows) {
        return new JavaScriptSerializer { MaxJsonLength=8*1024*1024 }.Serialize(new Dictionary<string,object> {
            {"verze",1},{"id",id},{"nazev",set.Name},{"barva",set.Color},{"ceka",waiting},
            {"sessions",sessionRows.Take(OverviewSessions).Select(r => new Dictionary<string,object> {
                {"name",Shorten(r[0],120)},{"where",Shorten(r[1],160)},{"label",Shorten(r[2],120)},{"tone",r[3]},{"since",r[4]} }).ToList()},
            {"quests",questRows.Take(OverviewQuests).Select(q => new Dictionary<string,object> { {"id",q.Key},{"text",Shorten(q.Value,300)} }).ToList()} });
    }

    // ---- Druhé PC v pultu na ploše ----
    internal sealed class RemoteComputer {
        public string Address,Id="",Name,Color="fialova",Error="";
        public int Waiting;
        public DateTime LastOk=DateTime.MinValue;
        public List<string[]> Sessions=new List<string[]>();   // název, složka, stav, barva, od kdy
        public List<KeyValuePair<int,string>> Quests=new List<KeyValuePair<int,string>>();
        public bool Fresh { get { return Error.Length==0 && LastOk!=DateTime.MinValue; } }
    }
    static string RemoteText(Dictionary<string,object> map,string key,int max) {
        object value;return map.TryGetValue(key,out value) && value is string?Shorten((string)value,max):"";
    }
    // Odpověď druhého PC → stav. Bere se jako cizí text: kontroluje se tvar, délky i počty. false = nečitelná odpověď.
    internal static bool ReadOverview(RemoteComputer pc,string json) {
        Dictionary<string,object> map;
        try { map=new JavaScriptSerializer { MaxJsonLength=2*1024*1024 }.DeserializeObject(json) as Dictionary<string,object>; }
        catch(ArgumentException) { return false; } catch(InvalidOperationException) { return false; }
        object sessionList,questList,waiting;
        if(map==null || !map.TryGetValue("sessions",out sessionList) || !(sessionList is object[]) ||
            !map.TryGetValue("quests",out questList) || !(questList is object[])) return false;
        pc.Id=RemoteText(map,"id",40);pc.Name=DeviceName(RemoteText(map,"nazev",60));pc.Color=DeviceColor(RemoteText(map,"barva",20));
        pc.Waiting=map.TryGetValue("ceka",out waiting) && waiting is int?Math.Max(0,(int)waiting):0;
        pc.Sessions=((object[])sessionList).OfType<Dictionary<string,object>>().Take(OverviewSessions).Select(s => new[]{
            RemoteText(s,"name",120),RemoteText(s,"where",160),RemoteText(s,"label",120),RemoteText(s,"tone",40),RemoteText(s,"since",10) }).ToList();
        pc.Quests=((object[])questList).OfType<Dictionary<string,object>>().Take(OverviewQuests).Select(q => {
            object id;return new KeyValuePair<int,string>(q.TryGetValue("id",out id) && id is int?(int)id:0,RemoteText(q,"text",300)); }).ToList();
        return true;
    }
    // Zeptá se jednoho PC (na vlákně na pozadí). Když neodpoví, vrátí starý stav s důvodem – nikdy „nikdo nečeká“.
    internal static RemoteComputer FetchOverview(RemoteComputer old,int timeout) {
        var pc=new RemoteComputer { Address=old.Address,Id=old.Id,Name=old.Name,Color=old.Color,Waiting=old.Waiting,LastOk=old.LastOk,Sessions=old.Sessions,Quests=old.Quests };
        try {
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            var request=(HttpWebRequest)WebRequest.Create(pc.Address+"/prehled");
            request.Timeout=timeout;request.ReadWriteTimeout=timeout;request.AllowAutoRedirect=false;request.Proxy=null;
            using(var response=(HttpWebResponse)request.GetResponse())
            using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)) {
                // Nejvýš 2 MB, ať porouchaný protějšek nezahltí paměť.
                var text=new StringBuilder();var part=new char[8192];int got;
                while((got=reader.Read(part,0,part.Length))>0 && text.Length<2*1024*1024) text.Append(part,0,got);
                if(response.StatusCode!=HttpStatusCode.OK || !ReadOverview(pc,text.ToString())) pc.Error="odpověděl nečitelně";
                else pc.LastOk=DateTime.Now;
            }
        } catch(WebException e) {
            using(var response=e.Response as HttpWebResponse)
                pc.Error=response==null?"neodpovídá":response.StatusCode==HttpStatusCode.Forbidden?"spojení odmítl":(int)response.StatusCode>=502?"Abyssa tam neběží":"chyba "+(int)response.StatusCode;
        } catch(IOException) { pc.Error="neodpovídá"; }
        return pc;
    }

    const int RemoteEverySeconds=15;
    readonly Dictionary<string,RemoteComputer> remotes=new Dictionary<string,RemoteComputer>();   // adresa → poslední známý stav
    DateTime remoteAsked=DateTime.MinValue;
    int remoteRunning;
    StackPanel computersBox;
    string computersSignature="";
    bool computersOpen;

    StackPanel BuildComputersBox() { computersBox=new StackPanel();computersSignature="";return computersBox; }
    // Z PultFrame (každou sekundu, jen když je pult otevřený): jednou za 15 s se zeptá ostatních a ukáže, co se vrátilo.
    void ComputersFrame() {
        if(computersBox==null) return;
        var set=webPult!=null?webPult.Settings:null;
        var addresses=set!=null && set.Link?set.Computers:new List<string>();
        foreach(string gone in remotes.Keys.Where(a => !addresses.Contains(a)).ToList()) remotes.Remove(gone);
        foreach(string address in addresses) if(!remotes.ContainsKey(address))
            remotes[address]=new RemoteComputer { Address=address,Name=DeviceName(new Uri(address).Host.Split('.')[0]) };
        if(remotes.Count>0 && (DateTime.Now-remoteAsked).TotalSeconds>=RemoteEverySeconds && Interlocked.CompareExchange(ref remoteRunning,1,0)==0) {
            remoteAsked=DateTime.Now;
            var ask=remotes.Values.ToList();
            ThreadPool.QueueUserWorkItem(delegate {
                var done=new List<RemoteComputer>();
                try { foreach(var pc in ask) done.Add(FetchOverview(pc,6000)); }
                finally {
                    computersBox.Dispatcher.BeginInvoke(new Action(delegate {
                        foreach(var pc in done) if(remotes.ContainsKey(pc.Address)) remotes[pc.Address]=pc;
                        Interlocked.Exchange(ref remoteRunning,0);
                    }));
                }
            });
        }
        var all=addresses.Select(a => remotes[a]).ToList();
        string signature=computersOpen+"|"+string.Join("\n",all.Select(pc => pc.Address+pc.Name+pc.Color+RemoteStatus(pc)+
            string.Join(";",pc.Sessions.Select(s => string.Join("|",s)))+string.Join(";",pc.Quests.Select(q => q.Key+q.Value))));
        if(signature==computersSignature) return;
        computersSignature=signature;
        computersBox.Children.Clear();
        if(all.Count==0) return;
        var section=new StackPanel { Margin=new Thickness(8,3,8,6) };
        var title=new TextBlock { TextWrapping=TextWrapping.Wrap,Cursor=Cursors.Hand,FontSize=11.5,Foreground=PultDim,
            ToolTip=T("Session a questy z tvých dalších počítačů, jen ke čtení. Ovládá je Abyssa, která na nich běží.") };
        title.Inlines.Add(new System.Windows.Documents.Run((computersOpen?"▾":"▸")+T(" DALŠÍ POČÍTAČE")) { FontWeight=FontWeights.SemiBold });
        foreach(var pc in all) {
            title.Inlines.Add(new System.Windows.Documents.Run("  ·  "+pc.Name) { Foreground=new SolidColorBrush(deviceColors[pc.Color]),FontWeight=FontWeights.SemiBold });
            title.Inlines.Add(new System.Windows.Documents.Run(" "+RemoteStatus(pc)));
        }
        title.MouseLeftButtonUp+=delegate { computersOpen=!computersOpen;ComputersFrame(); };
        section.Children.Add(title);
        if(computersOpen) {
            var rows=new StackPanel();
            foreach(var pc in all) {
                var tint=new SolidColorBrush(deviceColors[pc.Color]);
                rows.Children.Add(new TextBlock { Text=pc.Name+" · "+RemoteStatus(pc),Foreground=tint,FontSize=12,Margin=new Thickness(0,6,0,0),TextWrapping=TextWrapping.Wrap });
                foreach(var s in pc.Sessions) rows.Children.Add(RemoteLine(s[0]+"  ",s[2]+" · "+s[4]+(s[1].Length>0?" · "+s[1]:""),pc.Fresh));
                foreach(var q in pc.Quests) rows.Children.Add(RemoteLine(pc.Name+"/quest:"+q.Key+"  ",q.Value,pc.Fresh));
            }
            section.Children.Add(new ScrollViewer { Content=rows,MaxHeight=260,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        }
        computersBox.Children.Add(section);
    }
    TextBlock RemoteLine(string name,string rest,bool fresh) {
        var line=new TextBlock { TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(8,2,0,0),Opacity=fresh?1:.55 };
        line.Inlines.Add(new System.Windows.Documents.Run(name) { Foreground=Brushes.Ivory });
        line.Inlines.Add(new System.Windows.Documents.Run(rest) { Foreground=PultDim });
        return line;
    }
    // Stav PC jednou větou. „Zjišťuji“ a „neodpovídá“ musí být vidět: prázdný seznam by jinak vypadal jako klid.
    static string RemoteStatus(RemoteComputer pc) {
        if(pc.Error.Length>0) return T(pc.Error)+(pc.LastOk!=DateTime.MinValue?T(", stav z {0}",pc.LastOk.ToString(pc.LastOk.Date==DateTime.Today?"HH:mm":"d. M. HH:mm")):"");
        if(pc.LastOk==DateTime.MinValue) return T("zjišťuji…");
        return pc.Waiting>0?T("čeká na tebe {0}",pc.Waiting):T("nic nečeká");
    }
}
