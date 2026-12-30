using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// Zavírání session, které už nejsou potřeba (uživatel 10. 12. 2026: „Abyssa ať umí sama zavírat session, které už nejsou potřeba“).
// Co jde zavřít, rozhoduje konektor ve WSL (`connect.py zavirani`, pravidla tam v komentáři): jen on vidí složky řetězů
// (předávky, kontext.md) a umí se zeptat GitHubu na sloučené PR. Tady se jen čte jeho verdikt (zavřít / nechat / nejisté
// + důvod) a zavírá se stejnou cestou jako „Ukončit všechny“ (Continue.cs ClearSessions): okno dopředu, /exit, Enter.
// /exit = Claude Code skončí řádně, proběhne SessionEnd a konverzace zůstane – vrátí ji `claude --resume <id>`.
// Okno otevřené Abyssou se pak zavře samo; v ručně spuštěném terminálu zůstane shell, ten zavře „exit“ (zavrit_shell).
// Automatika podle zásad: režim vypnuto / navrhnout / provadet v %LOCALAPPDATA%\Gothelper\zavirani.txt (výchozí navrhnout =
// svitek „Zavřít nepotřebné“ s kartou a důvody, zavírá se klikem), každé zavření jde do zavirani.log vedle (čas, kdo, výsledek,
// název, složka, důvod, jak vrátit).
// Výjimka (rozhodnutí 15. 12. 2026): session, která jen předala práci nové session (Stav: navazuji v nové session), zavře Abyssa
// sama i v režimu navrhnout – řádek „navazane = provadet“ (výchozí), klid „navazane_klid_min“ (2 min). Viz connect.py.
// Čekající na odpověď (quest:244, 27. 12. 2026): po cekajici_h hodinách klidu ji v režimu provadet zavře taky, ale „uspí“ – těsně před
// /exit zapíše spi-<klíč>.txt, konektor pak svitek i otázku v mostu nechá a odpověď z pultu ji znovu otevře (PultQuiet.cs).
// Nepovedené zavření téže session zkouší nejvýš CloseTriesMax×, pak to jednou ohlásí a dá pokoj, dokud se v session něco nezmění.
partial class Abyssa {
    class CloseItem { public string Key,Verdict,Reason,Title,Cwd,Id; public int Quiet; public bool HandedOnly,Sleep; }
    List<CloseItem> closeItems=new List<CloseItem>();
    readonly Dictionary<string,string> closeSettings=new Dictionary<string,string>();
    readonly HashSet<string> closeNudged=new HashSet<string>();
    DispatcherTimer closeTimer;
    DateTime closeNext=DateTime.MinValue;
    bool closeRunning;
    string CloseHome { get { return Path.GetDirectoryName(bridgeDir); } }

    void AddCloseMenu(Forms.ContextMenuStrip menu) {
        var item=new Forms.ToolStripMenuItem("Zavírání nepotřebných session");
        item.DropDownItems.Add("Ukázat, co můžu zavřít…",null,delegate { CloseCheck(true); });
        item.DropDownItems.Add("Nastavení (samo / navrhnout / vypnuto)…",null,delegate { OpenBridgeSetting("zavirani.txt"); });
        item.DropDownItems.Add("Záznam zavřených…",null,delegate { OpenCloseLog(); });
        menu.Items.Add(item);
        // Tiká po minutě, ale konektor se ptá jen jednou za kontrola_min (výchozí 10 min): stojí to jedno spuštění pythonu ve WSL.
        closeTimer=new DispatcherTimer { Interval=TimeSpan.FromMinutes(1) };
        closeTimer.Tick+=delegate { CloseCheck(false); };
        closeTimer.Start();
    }

    // Nastavení čte Abyssa sama jen pro rozhodnutí, jestli se konektoru vůbec ptát; zbytek přijde z jeho řádku @nastaveni.
    string CloseSetting(string name,string fallback) {
        string value;
        if(closeSettings.TryGetValue(name,out value)) return value;
        try {
            foreach(string raw in File.ReadAllLines(Path.Combine(CloseHome,"zavirani.txt"))) {
                string line=raw.Trim();int eq=line.IndexOf('=');
                if(line.StartsWith("#") || eq<1 || line.Substring(0,eq).Trim()!=name) continue;
                string v=line.Substring(eq+1).Trim().Split(' ')[0].ToLowerInvariant();
                if(v.Length>0) return v;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return fallback;
    }
    int CloseNumber(string name,int fallback) { int n;return int.TryParse(CloseSetting(name,""),out n) && n>=0?n:fallback; }

    // now = předaná session čeká jen na verdikt (Chains.cs CloseHandedNow), neptat se až za kontrola_min.
    void CloseCheck(bool show,bool now=false) {
        if(closeRunning) { if(show) Say("Ještě procházím session, zkus to za chvilku.");return; }
        closeSettings.Clear();   // soubor se mohl změnit; do další odpovědi konektoru platí to, co je v něm
        string mode=CloseSetting("rezim","navrhnout");
        if(!show && (mode=="vypnuto" || (!now && DateTime.Now<closeNext) || sessionLocked)) return;
        string distro=sessions.Values.Select(s => s.Distro).FirstOrDefault(d => SafeArg(d,"^[A-Za-z0-9._-]+$"));
        if(distro==null) { if(show) Say("Žádná session neběží – není co zavírat.");return; }
        closeRunning=true;
        Task.Factory.StartNew(() => RunCloseScript(distro)).ContinueWith(task => witch.Dispatcher.BeginInvoke((Action)delegate {
            closeRunning=false;
            closeNext=DateTime.Now.AddMinutes(Math.Max(1,CloseNumber("kontrola_min",10)));
            if(task.Result==null) { if(show) Say("Konektor ve WSL neodpověděl – nevím, co jde zavřít.");return; }
            ParseClose(task.Result);
            reelSignature="";
            if(show) { ShowCloseCard();return; }
            mode=CloseSetting("rezim","navrhnout");
            if(mode=="provadet") CloseAutomatically(false);
            else if(mode=="navrhnout") {
                // Čistě navázané (jen předaly práci nové session) zavře sama i tady, když navazane = provadet; ostatní jen nabídne.
                if(CloseSetting("navazane","provadet")=="provadet") CloseAutomatically(true);
                CloseNudge();
            }
        }));
    }

    static string RunCloseScript(string distro) {
        try {
            var info=new ProcessStartInfo("wsl.exe","-d "+distro+" -- bash -lc \"python3 ~/.gothelper/connect.py zavirani\"") {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false) };
            using(var p=Process.Start(info)) {
                var text=p.StandardOutput.ReadToEndAsync();
                // gh se může ptát GitHubu u několika session (každé nejvýš 20 s).
                if(!p.WaitForExit(90000)) { try { p.Kill(); } catch(InvalidOperationException) {} return null; }
                return p.ExitCode==0?text.Result:null;
            }
        } catch(System.ComponentModel.Win32Exception) { return null; } catch(InvalidOperationException) { return null; }
    }

    // Výstup: „@nastaveni\tjmeno=hodnota…“, pak řádky klíč, verdikt, minut v klidu, důvod, název, složka, id session,
    // navázaná (ano/ne; starší konektor sloupec nemá = ne).
    void ParseClose(string text) {
        var items=new List<CloseItem>();
        foreach(string raw in text.Replace("\r","").Split('\n')) {
            var f=raw.Split('\t');
            if(f[0]=="@nastaveni") {
                foreach(string pair in f.Skip(1)) { int eq=pair.IndexOf('=');if(eq>0) closeSettings[pair.Substring(0,eq)]=pair.Substring(eq+1); }
                continue;
            }
            int quiet;
            if(f.Length<7 || !SafeArg(f[0],"^[0-9a-f]{1,64}$") || !int.TryParse(f[2],out quiet)) continue;
            items.Add(new CloseItem { Key=f[0],Verdict=f[1],Quiet=quiet,Reason=f[3],Title=f[4],Cwd=f[5],Id=f[6],HandedOnly=f.Length>7 && f[7]=="ano",Sleep=f.Length>8 && f[8]=="ano" });
        }
        closeItems=items;
    }

    // Jde zavřít teď: session pořád běží, je v klidu a Abyssa zná její okno (bez okna nemá kam napsat /exit).
    bool CloseReady(CloseItem c) {
        SessionInfo s;
        // Uspat jde jen ve vestavěném terminálu a jen když pult umí odpovědět bez okna (jinak by se k ní odpověď nedostala).
        if(c.Sleep) return sessions.TryGetValue(c.Key,out s) && s.State=="idle" && EndableInTmux(s) && s.Job.Length==0 && QuietSendOn;
        return sessions.TryGetValue(c.Key,out s) && s.State=="idle" && (sessionHosts.ContainsKey(c.Key) || EndableHere(s));
    }
    // Smí ji Abyssa zavřít sama, bez kliknutí? Session ve vestavěném terminálu ano (quest:239, 26. 12. 2026): /exit jde rovnou do
    // jejího panelu a okna se nepřepínají (TmuxEnd.cs). Jen ne, když má v témž panelu být i jiná session (zůstal po ní starý
    // záznam) – /exit by dostala ta, která v něm opravdu běží.
    bool CloseAlone(CloseItem c) {
        SessionInfo s;
        return !sessions.TryGetValue(c.Key,out s) || !EndableInTmux(s) || s.Job.Length>0 ||
            !sessions.Values.Any(o => o.Key!=s.Key && o.TmuxPane==s.TmuxPane && o.Distro==s.Distro);
    }
    // Tu, na kterou se právě díváš (leží na stole nebo je její okno vpředu), Abyssa sama nezavře; počká, až z ní odejdeš.
    bool CloseWatched(CloseItem c) { return c.Key==deskKey || c.Key==SessionOfWindow(GetForegroundWindow()); }
    CloseItem[] CloseOffers() { return closeItems.Where(c => c.Verdict!="nechat" && sessions.ContainsKey(c.Key)).ToArray(); }
    string CloseSignature() { return string.Join(",",CloseOffers().Select(c => c.Key.Substring(0,Math.Min(6,c.Key.Length))+c.Verdict)); }

    // ---- Kolikrát to zkoušet ----
    const int CloseTriesMax=3;
    internal class CloseTry { public DateTime Changed;public int Count; }
    readonly Dictionary<string,CloseTry> closeTries=new Dictionary<string,CloseTry>();
    // Další nepovedený pokus: true = tohle byl poslední, teď to ohlásit. Počítá se od poslední změny session (nová zpráva = znovu od nuly).
    internal static bool CloseTryFailed(Dictionary<string,CloseTry> tries,string key,DateTime changed) {
        CloseTry t;
        if(!tries.TryGetValue(key,out t) || t.Changed!=changed) tries[key]=t=new CloseTry { Changed=changed };
        return ++t.Count==CloseTriesMax;
    }
    internal static bool CloseTriesSpent(Dictionary<string,CloseTry> tries,string key,DateTime changed) {
        CloseTry t;
        return tries.TryGetValue(key,out t) && t.Changed==changed && t.Count>=CloseTriesMax;
    }
    bool CloseGivenUp(SessionInfo s) { return CloseTriesSpent(closeTries,s.Key,s.Changed); }
    static string CloseWhy(int code) {
        return code==0?"mezitím ožila nebo nešla zapsat značka":code==5?"je v ní rozepsaný text nebo jiná obrazovka":code==6?"běží v ní práce na pozadí (třeba karta s otázkou), Claude se před koncem ptá, co s ní":
            code==7?"máš ji otevřenou v terminálu":code==-1?"WSL neodpovídá":code==3?"v terminálu už Claude neběží":"Claude po /exit neskončil";
    }
    void CloseFailed(SessionInfo s,CloseItem c,string who,int code) {   // code = endCode, 0 = k /exit vůbec nedošlo
        string why=CloseWhy(code);
        // Otevřenou v terminálu nepočítat: není to závada, jen se na ni díváš. Zapsat to stačí jednou.
        if(code==7) { if(closeWatchedLogged.Add(s.Key)) CloseLog(who,"nezavřeno – "+why+"; zkusím to, až ji zavřeš",c);return; }
        // Výpadek WSL není vada session: pokusy nepočítat, jinak by ji Abyssa po třech vzdala natrvalo.
        if(code==-1) { CloseLog(who,"nezavřeno – "+why,c);return; }
        bool last=CloseTryFailed(closeTries,s.Key,s.Changed);
        CloseLog(who,"nezavřeno – "+why+(last?"; "+CloseTriesMax+". pokus, dál to nezkouším, dokud se v ní něco nezmění":""),c);
        if(last) SayLong(T("Session „{0}“ se mi nedaří zavřít: {1}. Už to nezkouším, zavři ji prosím sám.",SessionName(s),why));
    }
    readonly HashSet<string> closeWatchedLogged=new HashSet<string>();

    // ---- Uspat ----
    string SleepMark(string key) { return Path.Combine(bridgeDir,"spi-"+key+".txt"); }
    bool MarkSleep(string key,bool on) {
        try { if(on) File.WriteAllText(SleepMark(key),"uspana");else File.Delete(SleepMark(key));return true; }
        catch(IOException) { return false; } catch(UnauthorizedAccessException) { return false; }
    }

    void CloseNudge() {
        // Navázané, které zavře sama (hned, nebo až chvíli nebudeš u počítače), nehlásit – není co klikat.
        bool own=CloseSetting("navazane","provadet")=="provadet";
        var fresh=CloseOffers().Where(c => c.Verdict=="zavrit" && !(own && c.HandedOnly && CloseAlone(c)) && CloseReady(c) && !closeNudged.Contains(c.Key)).ToArray();
        if(fresh.Length==0) return;
        foreach(var c in fresh) closeNudged.Add(c.Key);
        int all=CloseOffers().Count(c => c.Verdict=="zavrit" && !(own && c.HandedOnly && CloseAlone(c)));
        SayLong(all==1?"Jedna session už není potřeba – svitek „Zavřít nepotřebné“ ukáže, která a proč.":
            all+" session už nejsou potřeba – svitek „Zavřít nepotřebné“ ukáže, které a proč.");
    }

    // provadet: jen jisté (zavrit), po klid_min minutách klidu, ne ta, kterou máš vpředu nebo na stole, a jen když na počítači chvíli
    // nic neděláš (necinnost_min) – zavírání přepíná okna a píše do nich, nesmí se míchat s tvým psaním.
    // Předané ve vestavěném terminálu na tohle nečekají, zavře je hned po ozvání nástupce CloseHandedNow (Chains.cs).
    // handedOnly: jen čistě navázané (rozhodnutí 15. 12. 2026), s vlastním kratším klidem navazane_klid_min (výchozí 2 min).
    void CloseAutomatically(bool handedOnly) {
        if(IdleSeconds()<CloseNumber("necinnost_min",3)*60 || continuing) return;
        int calm=handedOnly?CloseNumber("navazane_klid_min",2):CloseNumber("klid_min",20);
        var pick=CloseOffers().Where(c => c.Verdict=="zavrit" && (!handedOnly || c.HandedOnly) && c.Quiet>=calm && CloseReady(c) &&
            CloseAlone(c) && !CloseWatched(c) && !CloseGivenUp(sessions[c.Key])).ToArray();
        if(pick.Length>0) CloseSessions(pick,"samo");
    }

    void CloseSessions(CloseItem[] picked,string who) {
        if(continuing) { Say("Ještě dokončuji předchozí krok – zkus to za chvilku.");return; }
        var byKey=picked.ToDictionary(c => c.Key);
        bool shell=CloseSetting("zavrit_shell","ano")=="ano";
        int closed=0;
        var slept=new HashSet<string>();   // těm se značka opravdu zapsala a /exit poslal
        ClearSessions(picked.Select(c => c.Key).ToArray(),"/exit",(key,host,typed,next) => {
            CloseItem c=byKey[key];
            SessionInfo now;
            if(c.Sleep) {   // svitek zůstává schválně, na jeho zmizení nečekat
                if(typed) { closed++;CloseLog(who,"uspáno – otázka zůstala v pultu, odpověď ji znovu otevře",c); }
                else {
                    MarkSleep(key,false);
                    if(sessions.TryGetValue(key,out now)) CloseFailed(now,c,who,slept.Contains(key)?endCode:0);
                }
                After(800,next);return;
            }
            if(!typed && host==IntPtr.Zero && sessions.TryGetValue(key,out now) && EndableHere(now) && now.State=="idle") {
                CloseFailed(now,c,who,endCode);After(300,next);return;
            }
            if(!typed) { CloseLog(who,host==IntPtr.Zero?"nezavřeno – session mezitím ožila, okno zmizelo nebo v terminálu neskončila":"nezavřeno – okno se nedostalo dopředu",c);After(300,next);return; }
            closed++;
            string before=WindowTitle(host);
            // Počkat, až Claude skončí (SessionEnd smaže session-<klíč>.txt → zmizí ze sessions), nejvýš ~8 s.
            int tries=0;Action wait=null;
            wait=delegate {
                if(sessions.ContainsKey(key) && ++tries<20) { After(400,wait);return; }
                string shellNote=sessions.ContainsKey(key)?" (Claude zatím neskončil – mrkni do okna)":"";
                if(shellNote.Length==0 && shell && IsWindow(host)) After(700,delegate {
                    bool done=CloseShellTab(host,before,c);
                    CloseLog(who,done?"zavřeno i se záložkou":"zavřeno (záložka se shellem zůstala)",c);
                    After(800,next);
                });
                else { CloseLog(who,"zavřeno"+shellNote,c);After(800,next); }
            };
            After(600,wait);
        },who=="samo",key => {   // sama nikdy nesmaže rozepsaný text; u uspané ani po kliknutí, vrátila by se bez něj
            if(!byKey[key].Sleep) return who=="samo";
            if(!MarkSleep(key,true)) return null;   // bez značky by otázka z pultu zmizela: nezavírat
            slept.Add(key);return true;
        });
        SayLong((who=="samo"?Rod("Zavřela","Zavřel")+" jsem ":"Zavírám ")+picked.Length+"× nepotřebnou session. Konverzace zůstanou v claude --resume, záznam v Nastavení a nástroje → Session → Zavírání nepotřebných session.");
    }

    // V ručně spuštěném terminálu po /exit zůstane shell. „exit“ se napíše, jen když je jisté, že vpředu je pořád ta záložka:
    // okno nesdílí jiná živá session, je vpředu, titulek se po konci Clauda změnil, nevypadá jako Claude a obsahuje složku
    // session (výchozí titulek bashe „uživatel@počítač: ~/složka“). Jinak se nic nepíše – záložka zůstane, nic se nerozbije.
    bool CloseShellTab(IntPtr host,string before,CloseItem c) {
        if(!IsWindow(host) || GetForegroundWindow()!=host) return false;
        if(sessionHosts.Any(p => p.Value==host && sessions.ContainsKey(p.Key))) return false;
        string title=WindowTitle(host);
        string folder=(c.Cwd??"").TrimEnd('/');folder=folder.Substring(folder.LastIndexOf('/')+1);
        bool claudeLike=title.ToLowerInvariant().Contains("claude") || title.StartsWith("✳") || (title.Length>0 && title[0]>='⠀' && title[0]<='⣿');
        if(title.Length==0 || title==before || claudeLike || folder.Length==0 || !title.Contains(folder)) return false;
        TypeText("exit");PressEnter();
        return true;
    }

    void CloseLog(string who,string result,CloseItem c) {
        try {
            File.AppendAllText(Path.Combine(CloseHome,"zavirani.log"),string.Join("\t",new[] { DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),who,result,c.Title,c.Cwd,c.Reason,
                "cd "+c.Cwd+" && claude --resume "+c.Id }.Select(v => (v??"").Replace('\t',' ').Replace('\n',' ')))+"\r\n",new UTF8Encoding(false));
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void OpenCloseLog() {
        string path=Path.Combine(CloseHome,"zavirani.log");
        if(!File.Exists(path)) { Say("Zatím jsem nic nezavřela.");return; }
        try { Process.Start("notepad.exe","\""+path+"\""); } catch(System.ComponentModel.Win32Exception) {}
    }

    // Svitek pod ostatními (Sessions.cs RebuildReel), jen když je co nabídnout.
    UIElement CloseReelButton() {
        var offers=CloseOffers();
        if(offers.Length==0 || CloseSetting("rezim","navrhnout")=="vypnuto") return null;
        int sure=offers.Count(c => c.Verdict=="zavrit");
        var b=new Button { Content=sure>0?"Zavřít nepotřebné ("+sure+")…":"Možná zavřít ("+offers.Length+")…",
            ToolTip="Session, které už nejsou potřeba (hotové, navázané jinde, čekající na vyřízenou věc). Ukáže seznam s důvody, zavřeš vybrané.",
            FontSize=12,Padding=new Thickness(8,2,8,2),Margin=new Thickness(4,2,4,4),Cursor=Cursors.Hand,Focusable=false,
            HorizontalAlignment=reelRight?HorizontalAlignment.Left:HorizontalAlignment.Right };
        b.Click+=delegate { ShowCloseCard(); };
        return b;
    }

    // Karta „Tyhle session můžu zavřít“: jisté zaškrtnuté, nejisté nezaškrtnuté, pod tím co nechávám a proč.
    void ShowCloseCard() {
        var dialog=new Window { Title="Abyssa · session, které můžu zavřít",Width=620,SizeToContent=SizeToContent.Height,MaxHeight=720,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,ResizeMode=ResizeMode.CanResize,Topmost=true,ShowInTaskbar=true };
        dialog.ContentRendered+=delegate { dialog.Activate(); };
        var panel=new StackPanel { Margin=new Thickness(14) };
        var offers=CloseOffers();
        panel.Children.Add(new TextBlock { Text=offers.Length==0?"Teď není nic k zavření.":"Tyhle session můžu zavřít",FontSize=15,FontWeight=FontWeights.SemiBold });
        var picks=new List<KeyValuePair<CheckBox,CloseItem>>();
        Func<CloseItem,string> name=c => { SessionInfo s;return sessions.TryGetValue(c.Key,out s)?ScrollLabel(s)+"  ·  "+SessionWhere(s):c.Title; };
        foreach(var c in offers.OrderBy(c => c.Verdict=="zavrit"?0:1)) {
            bool ready=CloseReady(c);
            var text=new TextBlock { TextWrapping=TextWrapping.Wrap };
            text.Inlines.Add(new System.Windows.Documents.Run(name(c)) { FontWeight=FontWeights.SemiBold });
            text.Inlines.Add(new System.Windows.Documents.LineBreak());
            text.Inlines.Add(new System.Windows.Documents.Run((c.Verdict=="zavrit"?"":"nejisté – ")+c.Reason+
                (ready?"":" · okno neznám nebo pracuje – zavři ji ručně")) { Foreground=Brushes.DimGray });
            var box=new CheckBox { Content=text,IsChecked=ready && c.Verdict=="zavrit",IsEnabled=ready,Margin=new Thickness(0,8,0,0) };
            picks.Add(new KeyValuePair<CheckBox,CloseItem>(box,c));
            panel.Children.Add(box);
        }
        var kept=closeItems.Where(c => c.Verdict=="nechat" && sessions.ContainsKey(c.Key)).ToArray();
        if(kept.Length>0) {
            var list=new TextBlock { TextWrapping=TextWrapping.Wrap,Foreground=Brushes.DimGray,Margin=new Thickness(0,4,0,0),
                Text=string.Join("\n",kept.Select(c => "• "+name(c)+" – "+c.Reason)) };
            panel.Children.Add(new Expander { Header="Nechávám ("+kept.Length+")",Content=list,Margin=new Thickness(0,12,0,0),
                IsExpanded=kept.Any(c => c.Reason.Contains("nezavírám")) });
        }
        panel.Children.Add(new TextBlock { TextWrapping=TextWrapping.Wrap,Opacity=.75,FontSize=12,Margin=new Thickness(0,12,0,0),
            Text=T("Zavírám šetrně: do okna napíšu /exit, Claude se řádně ukončí. Konverzace zůstane – vrátíš ji v té složce příkazem ")+
                 "claude --resume (příkaz s id je v záznamu). Okno otevřené "+Jmeno(7)+" se zavře samo, u ručního terminálu zavřu i záložku se shellem." });
        var buttons=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0) };
        Func<string,Button> button=t => { var b=new Button { Content=t,Padding=new Thickness(12,4,12,4),Margin=new Thickness(8,0,0,0) };buttons.Children.Add(b);return b; };
        var go=button("Zavřít vybrané");go.IsEnabled=picks.Any(p => p.Key.IsChecked==true);
        foreach(var p in picks) { p.Key.Checked+=delegate { go.IsEnabled=true; };p.Key.Unchecked+=delegate { go.IsEnabled=picks.Any(q => q.Key.IsChecked==true); }; }
        button("Nastavení…").Click+=delegate { OpenBridgeSetting("zavirani.txt"); };
        button("Záznam…").Click+=delegate { OpenCloseLog(); };
        var cancel=button("Zrušit");cancel.IsCancel=true;
        go.Click+=delegate {
            var chosen=picks.Where(p => p.Key.IsChecked==true).Select(p => p.Value).ToArray();
            dialog.Close();
            if(chosen.Length>0) CloseSessions(chosen,"ručně");
        };
        panel.Children.Add(buttons);
        dialog.Content=new ScrollViewer { Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        dialog.Show();
    }
}
