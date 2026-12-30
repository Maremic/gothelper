using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;

// "Tentacles = sessions": every open Claude Code session holds one scroll beside Abyssa.
// Collapsed it shows the project folder; on hover it unrolls (state, what Claude does, start of the last prompt);
// a click brings back the terminal window of that session.
// Data come from connect.py (session-<key>.txt, child-<key>-<agent>.txt in the bridge folder), nothing leaves this computer.
// Which window belongs to a session is not in the hook data, so Abyssa remembers the window that was in front
// when you sent the prompt (you just pressed Enter there). Tabs inside one terminal window cannot be told apart,
// so sessions opened by Abyssa ("Navázat", "Předat") get a Windows Terminal window of their own.
partial class Abyssa {
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);

    class SessionInfo {
        public string Key,State,Activity,Folder,Prompt,Cwd,Distro,Handoff,HandoffNote,Title,Place,Account="",TmuxPane="",Job=""; // Place = „pracovní adresář|větev“ (hlídač srážek)
        // TmuxPane = panel tmuxu Abyssy (%12), běží-li session ve vestavěném terminálu (connect.py own_tmux_pane, VelinDesk.cs)
        public bool Handed;
        // Uspaná (spi-<klíč>.txt): Claude neběží, zavřela ho Abyssa, protože session dlouho čekala na odpověď. Otázka je dál v pultu
        // a odpověď ji znovu otevře (SessionClose.cs, PultQuiet.cs).
        public bool Asleep;
        public long PromptStamp;
        public int Children;
        public int Context=-1; // % kontextu session ze statusline (context-<key>.txt), -1 = zatím nevíme
        public double StepWarm,StepCold;public long StepExpires; // cena dalšího kroku (cena-<key>.txt, StepPrice.cs), 0 = nevíme
        // Shrnutí poslední odpovědi pro pult (brief-<key>.txt z connect.py): druh question/done, otázka, kontext, čas.
        public string BriefKind="",BriefQuestion="",BriefContext="";
        // Kolo ukončila chyba, ne Claude (connect.py StopFailure, druh „question|fail:rate_limit“): druh chyby, jinak prázdné.
        public string FailKind="";
        public DateTime BriefTime;
        public bool BriefAi;
        // Pořád stejná čekající prosba (connect.py note_question, druh „repeat:<čas>“): BriefKind je pak „question“,
        // BriefRepeat=true a BriefAsked = kdy padla poprvé (pult ji ukáže tlumeně „pořád čeká“, ne jako novou otázku).
        public bool BriefRepeat;
        public DateTime BriefAsked;
        public DateTime Changed;
        // Hlídač smyček (connect.py loop-<klíč>.txt, Health.cs): druh stejne/mnoho, počet, co selhalo, poslední hláška.
        public string LoopKind="",LoopLabel="",LoopError="",Transcript="",SessionId="";
        // Hlídač předávky (connect.py note_milestone, unsaved-<klíč>.txt): milníky od posledního zápisu kontextu.
        public List<string> Unsaved=new List<string>();
        // Překryv souborů (connect.py write_overlaps, prekryv-<klíč>.txt): klíč druhé session, její větev, počet, soubory.
        public List<string[]> Overlaps=new List<string[]>();
        public int LoopCount;
        // Řetěz session (connect.py chain_of, retez-<klíč>.txt): id řetězu, kolikátý díl, složka ve WSL (kontext.md, předávky).
        // ChainParent = začátek klíče session, po které navázala; ChainName = společný název všech dílů (Chains.cs).
        // LiveName = živý název na svitku (nazev-<klíč>.txt), prázdný = platí Title, název z terminálu.
        public string LiveName="";
        public string Chain="",ChainFolder="",ChainParent="",ChainName="";
        public int ChainPart;
    }
    const int MaxScrolls=6;
    readonly Dictionary<string,SessionInfo> sessions=new Dictionary<string,SessionInfo>();
    readonly Dictionary<string,IntPtr> sessionHosts=new Dictionary<string,IntPtr>();
    readonly Dictionary<string,long> sessionPromptSeen=new Dictionary<string,long>();
    // "Předat": waiting for the turn to finish / handoff being written, then a new session opens by itself (you clicked for it).
    readonly HashSet<string> handoffWaiting=new HashSet<string>(),handoffRequested=new HashSet<string>(),continueOffered=new HashSet<string>();
    readonly string scrollsOffPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","scrolls-off");
    Window reel;
    StackPanel reelStack;
    ImageBrush scrollArt;
    BitmapSource scrollBitmap;
    BitmapSource bottleArt,octopusArt;
    string reelSignature="";
    bool reelForce; // a scroll was put away by hand: rebuild now, even with the mouse still over the reel
    bool scrollsEnabled=true,reelRight;

    void BeginSessions() {
        if(!hostsLoaded) { hostsLoaded=true;LoadHosts(); }
        foreach(var s in sessions.Values) s.Children=0;
    }
    // Which window belongs to which session survives a restart of Abyssa (new version, new pictures):
    // the window must still exist and belong to the same program, otherwise it is forgotten.
    readonly string hostsPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","claude-okna.txt");
    bool hostsLoaded;
    string hostsSaved="";
    void LoadHosts() {
        try {
            foreach(string line in File.ReadAllLines(hostsPath)) {
                string[] parts=line.Split('\t');
                long handle;uint pid;
                if(parts.Length!=3 || !long.TryParse(parts[1],out handle) || !uint.TryParse(parts[2],out pid)) continue;
                var h=new IntPtr(handle);
                if(IsWindow(h) && Owner(h)==pid) sessionHosts[parts[0]]=h;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void SaveHosts() {
        string text=string.Join("\n",sessionHosts.Select(p => p.Key+"\t"+p.Value.ToInt64()+"\t"+Owner(p.Value)));
        if(text==hostsSaved) return;
        hostsSaved=text;
        try { File.WriteAllText(hostsPath,text); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    // Called by PollBridge for every session-<key>.txt (lines: state, activity, folder, prompt, prompt time).
    SessionInfo NoteSession(string file,string[] lines,DateTime stamp,HashSet<string> seen) {
        string key=Path.GetFileNameWithoutExtension(file).Substring("session-".Length);
        SessionInfo info;
        if(!sessions.TryGetValue(key,out info)) sessions[key]=info=new SessionInfo { Key=key };
        Func<int,string> line=i => lines.Length>i?lines[i].Trim():"";
        // Konektor píše working / waiting / idle. Cokoli jiného (starší konektor 7.–8. 12. 2026 psal „done“, „child_done“, „end“)
        // bereme jako doběhlou session: jinak nebyla na pultu ani jako hotová, ani jako čekající, a neměla Ukončit.
        string state=line(0);
        info.State=state=="working" || state=="waiting"?state:"idle";info.Activity=line(1);info.Folder=line(2);info.Prompt=line(3);info.Changed=stamp;
        info.Cwd=line(5);info.Distro=line(7);info.Transcript=line(8);info.SessionId=line(6);info.Title=line(9);info.Place=line(10);info.Account=line(11);
        info.Asleep=Asleep(file);info.TmuxPane=info.Asleep?"":line(12);   // panel uspané už neexistuje a jeho číslo může dostat jiná
        // Session na pozadí nebo okno, které po ní zbylo (connect.py sync_background): číslo úlohy. Ukončuje se příkazem, ne klávesami.
        string[] job=ReadMarker("pozadi-"+key+".txt");info.Job=job.Length>0?job[0].Trim():"";
        string[] loop=ReadMarker("loop-"+key+".txt");int loops;
        info.LoopKind=loop.Length>0?loop[0].Trim():"";info.LoopCount=loop.Length>1 && int.TryParse(loop[1].Trim(),out loops)?loops:0;
        info.LoopLabel=loop.Length>2?loop[2].Trim():"";info.LoopError=loop.Length>3?loop[3].Trim():"";
        info.Unsaved=ReadMarker("unsaved-"+key+".txt").Skip(1).Select(l => l.Trim()).Where(l => l.Length>0).ToList();
        info.Overlaps=ReadMarker("prekryv-"+key+".txt").Select(l => l.Trim().Split('\t')).Where(r => r.Length>3).ToList();
        // handoff-<key>.txt from connect.py: writing / ready + path / failed + reason; handed-<key>.txt = a new session took over.
        string[] marker=ReadMarker("handoff-"+key+".txt");
        info.Handoff=marker.Length>0?marker[0].Trim():"";info.HandoffNote=marker.Length>1?marker[1].Trim():"";
        info.Handed=File.Exists(Path.Combine(bridgeDir,"handed-"+key+".txt"));
        string[] chain=ReadMarker("retez-"+key+".txt");int part;
        info.Chain=chain.Length>2?chain[0].Trim():"";info.ChainPart=chain.Length>2 && int.TryParse(chain[1].Trim(),out part)?part:0;
        info.ChainFolder=chain.Length>2?chain[2].Trim():"";info.ChainParent=chain.Length>3?chain[3].Trim():"";info.ChainName=chain.Length>4?chain[4].Trim():"";
        string[] live=ReadMarker("nazev-"+key+".txt");info.LiveName=live.Length>0?live[0].Trim():"";
        string[] brief=ReadMarker("brief-"+key+".txt");
        // Druh „question|ai“ = shrnutí napsal Haiku (connect.py humanize), jinak je bez AI.
        string kind=brief.Length>0?brief[0].Trim():"";info.BriefAi=kind.EndsWith("|ai");
        int failed=kind.IndexOf("|fail:");info.FailKind=failed>=0?kind.Substring(failed+6):"";
        if(failed>=0) kind=kind.Substring(0,failed);
        info.BriefKind=info.BriefAi?kind.Substring(0,kind.Length-3):kind;
        long asked=0;info.BriefRepeat=info.BriefKind.StartsWith("repeat:") && long.TryParse(info.BriefKind.Substring(7),out asked);
        info.BriefAsked=info.BriefRepeat?new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(asked):DateTime.MinValue;
        if(info.BriefKind.StartsWith("repeat")) info.BriefKind="question";info.BriefQuestion=brief.Length>1?brief[1].Trim():"";
        // Předává práci, ale v odpovědi je i otázka na tebe: dokud se nástupce neozve, drží ji pult jako otázku (quest:239).
        if(info.BriefKind=="continue-new" && info.BriefQuestion.Length>0 && !info.Handed) info.BriefKind="question";
        info.BriefContext=brief.Length>2?string.Join("\n",brief.Skip(2)).Trim():"";
        if(brief.Length>0) try { info.BriefTime=File.GetLastWriteTimeUtc(Path.Combine(bridgeDir,"brief-"+key+".txt")); } catch(IOException) {}
        string[] context=ReadMarker("context-"+key+".txt");
        int percent;info.Context=context.Length>0 && int.TryParse(context[0].Trim(),out percent)?percent:-1;
        ReadStepPrice(info,ReadMarker("cena-"+key+".txt"));
        long promptStamp;long.TryParse(line(4),out promptStamp);info.PromptStamp=promptStamp;
        long known;
        if(promptStamp>0 && (!sessionPromptSeen.TryGetValue(key,out known) || known!=promptStamp)) {
            sessionPromptSeen[key]=promptStamp;RememberFolder(info.Distro,info.Cwd);
            // A fresh prompt (a few seconds old): the window in front is the terminal you typed it in.
            double age=(DateTime.UtcNow-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(promptStamp)).TotalSeconds;
            IntPtr front=GetForegroundWindow();
            // Session, která okno ještě nemá a vznikla v okně, které Abyssa právě otevřela (pult, Nový Claude),
            // patří k tomu oknu – i když je vpředu pult nebo jiné okno.
            IntPtr fresh=sessionHosts.ContainsKey(key)?IntPtr.Zero:ClaimFreshTerminal(key);
            if(fresh!=IntPtr.Zero) sessionHosts[key]=fresh;
            // Session ve vestavěném terminálu (tmux Abyssy) žádné okno nemá – vpředu je pult; nepřiřazovat, jinak by ho hlídač
            // velínu (VelinGuardFrame) bral jako terminál a odsouval na druhý monitor.
            else if(age<6 && front!=IntPtr.Zero && info.TmuxPane.Length==0 && Eligible(front)) {
                // Okno vpředu NEMUSÍ být to, kde zadání vzniklo (uživatel 4. 12. 2026: „Ukázat otevře úplně jiné okno“):
                // zpráva napsaná do fronty, zatímco Claude pracoval, odejde až na konci jeho kroku; zprávu od jiné
                // session (koordinátor) nebo z pultu nepíšeš ty – a ty mezitím sedíš v jiném terminálu nebo v Chromu.
                // Dřív se okno přepsalo vždy, i na prohlížeč. Teď: okno, jehož titulek ukazuje název téhle session,
                // platí vždy; jinak jen terminál bez cizího názvu a jen pro session, která okno ještě nemá.
                var shown=SessionShownIn(WindowTitle(front));
                if(shown==info) sessionHosts[key]=front;
                else if(shown==null && !sessionHosts.ContainsKey(key) && IsTerminalExe(ExeOf(front))) sessionHosts[key]=front;
            }
        }
        DeskPullNew(key,info);   // session spuštěná pultem v tmuxu Abyssy přijde sama na stůl (Terminals.cs, K3)
        PultSessionNews(info);   // pruh hlášek v pultu: co se v session změnilo (PultDeck.cs)
        seen.Add(key);
        return info;
    }
    void NoteChild(string file) {
        // child-<session key>-<agent key>.txt
        string name=Path.GetFileNameWithoutExtension(file);
        int dash=name.IndexOf('-',"child-".Length);
        if(dash<0) return;
        SessionInfo info;
        if(sessions.TryGetValue(name.Substring("child-".Length,dash-"child-".Length),out info)) info.Children++;
    }
    string[] ReadMarker(string name) {
        // Check first: a missing file is the normal case, and an exception every second per session costs real CPU.
        string path=Path.Combine(bridgeDir,name);
        if(!File.Exists(path)) return new string[0];
        try { return File.ReadAllLines(path); }
        catch(FileNotFoundException) { return new string[0]; } catch(DirectoryNotFoundException) { return new string[0]; }
    }
    // Doběhlé session, které ve skutečnosti čekají na pomocníky. Totéž pravidlo má pult na Macu (connector/pult_stav.py read_sessions).
    void SettleStates() {
        // Turn finished, but a helper agent still runs in the background and Claude will continue by itself: not "hotovo" yet.
        foreach(var info in sessions.Values) if(info.State=="idle" && info.Children>0) info.State="background";
        // Odpověď končí „Stav: čekám na agenty“ (connect.py answer_status, rozhodnutí 9. 12. 2026): agenti na pozadí Clauda probudí
        // sami, takže session není hotová ani se neptá – pracuje dál, jen čeká na pomocníky (pult ji neukáže jako otázku ani Hotovo).
        foreach(var info in sessions.Values) if(info.State=="idle" && info.BriefKind=="agents") info.State="background";
    }
    void EndSessions(HashSet<string> seen) {
        SettleStates();
        TransitTick();   // převod session: ozvala se nová, nebo to trvá moc dlouho (Transit.cs)
        ResumeHandoffs();
        foreach(string key in handoffWaiting.ToList()) {
            SessionInfo info;
            if(!sessions.TryGetValue(key,out info)) { handoffWaiting.Remove(key);continue; }
            if(info.State!="idle") continue;
            handoffWaiting.Remove(key);
            // Než kolo doběhlo, napsal si předávku Claude sám (continue-), nebo session přebírá limit (prevzeti-, LimitWake.cs).
            // Druhá předávka by otevřela druhého nástupce na tutéž práci (quest:231), proto platí ta, která už je.
            if(File.Exists(Path.Combine(bridgeDir,"prevzeti-"+key+".txt"))) continue;
            if(ReadMarker("continue-"+key+".txt").Length>0) {
                try { File.Delete(Path.Combine(bridgeDir,"continue-"+key+".txt")); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                continueOffered.Remove(key);
                StartContinuation(info,auto:true);
                continue;
            }
            RunHandoff(info);
        }
        // mcp__gothelper__continue (connect.py continue_new): Claude sám napsal předávku a chce navázat v nové session. Až kolo doběhne:
        // „provadet“ = otevřít hned jako klik na Navázat, „navrhnout“ = rada v průvodci s tlačítkem Navázat (Guide.cs GuideContinue).
        foreach(var info in sessions.Values.ToList()) {
            string[] wish=ReadMarker("continue-"+info.Key+".txt");
            if(wish.Length==0 || info.State!="idle" || info.Children>0) continue;
            if(wish[0].Trim()=="provadet") {
                try { File.Delete(Path.Combine(bridgeDir,"continue-"+info.Key+".txt")); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                Say(ScrollLabel(info)+" navazuje v nové session"+(wish.Length>1 && wish[1].Trim().Length>0?": "+wish[1].Trim():"")+".");
                if(!TryContinueHere(info,true)) StartContinuation(info,auto:true);
            }
            else continueOffered.Add(info.Key);
        }
        foreach(string key in handoffRequested.ToList()) {
            SessionInfo info;
            if(!sessions.TryGetValue(key,out info)) { handoffRequested.Remove(key);continue; }
            if(info.Handoff=="ready") { handoffRequested.Remove(key);OfferHandoff(info);StartContinuation(info,auto:true); }
            // Nástupce se mezitím otevřel jinou cestou (connect.py handoff to pozná a předávku nepíše): už není na co čekat.
            else if(info.Handed && info.Handoff.Length==0) handoffRequested.Remove(key);
            else if(info.Handoff=="failed") { handoffRequested.Remove(key);string failed=T("Předávka se nepovedla: {0}",info.HandoffNote);TransitFail(key,failed);Say(failed); }
        }
        foreach(string key in sessions.Keys.ToList()) {
            IntPtr host;
            // Terminal window closed without SessionEnd (Claude killed with the window): forget the session.
            bool gone=sessionHosts.TryGetValue(key,out host) && !IsWindow(host);
            if(seen.Contains(key) && !gone) continue;
            // gone-<klíč>: konektor (SQLite, restore_sessions) svitek schválně smazané session neobnoví, dokud sama nezapíše.
            if(gone) try { File.WriteAllText(Path.Combine(bridgeDir,"gone-"+key+".txt"),"gone");File.Delete(Path.Combine(bridgeDir,"session-"+key+".txt")); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            sessions.Remove(key);sessionHosts.Remove(key);sessionPromptSeen.Remove(key);handoffWaiting.Remove(key);
        }
        foreach(string key in sessionHosts.Keys.ToList()) if(!sessions.ContainsKey(key)) sessionHosts.Remove(key);
        SaveHosts();
        CloseHandedNow();   // předaná session se zavře pár vteřin po tom, co se ozve její nástupce (Chains.cs)
    }

    static readonly Dictionary<string,string> StateText=new Dictionary<string,string> {
        {"working","pracuje"},{"waiting","čeká na tebe"},{"idle","hotovo, čeká na další úkol"},{"background","pomocník ještě běží na pozadí, pak bude pokračovat"}
    };
    static int StateOrder(string state) { return state=="waiting"?0:state=="working" || state=="background"?1:2; }
    static string Ago(DateTime utc) {
        double minutes=(DateTime.UtcNow-utc).TotalMinutes;
        return minutes<1?T("teď"):minutes<60?T("před {0} min",(int)minutes):T("před {0} h",(int)(minutes/60));
    }
    // Stav session slovy (svitek, webový pult WebPult.cs): „pracuje – čte soubory“, „čeká na tebe“, „ptá se“, „hotovo“. Barva: StateTone (Tones.cs).
    string SessionStateText(SessionInfo s) {
        return s.State=="working"?T(ActivityText.ContainsKey(s.Activity)?ActivityText[s.Activity]:ActivityText["think"]):
            s.State=="waiting"?T("čeká na tebe"):s.State=="background"?(s.BriefKind=="agents"?T("čeká na agenty"):T("pomocník běží")):
            s.BriefRepeat?T("pořád čeká"):s.FailKind.Length>0?(s.FailKind=="rate_limit"?T("došel limit"):T("spadla")):s.BriefKind=="question"?T("ptá se"):T("hotovo");
    }
    // Totéž celou větou (rozbalený svitek, rámeček terminálu): „hotovo, čeká na další úkol“; doběhlá s otázkou zůstane „ptá se“.
    string StateWords(SessionInfo s) {
        string brief=SessionStateText(s);
        return s.State=="working" || s.State=="idle" && brief!=T("hotovo") || !StateText.ContainsKey(s.State)?brief:T(StateText[s.State]);
    }
    List<SessionInfo> ShownSessions() {
        return WithTransits(OrderScrolls(sessions.Values));   // díly jednoho řetězu u sebe (Chains.cs)
    }
    // Kde session pracuje (uživatel 4. 12. 2026: „vidět na pultu i u okna a svitku, v jaké složce a větvi co pracuje“):
    // repo, kam naposledy zapisovala (řádek 11 = hlídač srážek), jinak složka, kde začala; větev se čte živě z .git/HEAD
    // přes \\wsl.localhost (jen soubor, žádný git), na pozadí a nejvýš jednou za 5 s, ať čtení z Linuxu nezdržuje kreslení.
    // Výsledek „a ⎇ master“; mimo git jen název složky.
    readonly Dictionary<string,string> whereCache=new Dictionary<string,string>();
    readonly Dictionary<string,double> whereChecked=new Dictionary<string,double>();
    string SessionWhere(SessionInfo s) {
        string top=(s.Place??"").Split(';').Select(e => e.Split('|')[0]).FirstOrDefault(e => e.StartsWith("/"));
        if(string.IsNullOrEmpty(top)) top=s.Cwd;
        if(string.IsNullOrEmpty(top)) return s.Folder;
        string id=s.Distro+"|"+top,known;
        lock(whereCache) {
            double at;
            if(!whereChecked.TryGetValue(id,out at) || Now-at>5) {
                whereChecked[id]=Now;
                string distro=s.Distro,folder=top;
                System.Threading.Tasks.Task.Factory.StartNew(() => { string text=ReadWhere(distro,folder);lock(whereCache) whereCache[id]=text; });
            }
            if(whereCache.TryGetValue(id,out known)) return known;
        }
        return top.TrimEnd('/').Split('/').Last();
    }
    static string ReadWhere(string distro,string top) {
        string name=top.TrimEnd('/').Split('/').Last();
        if(string.IsNullOrEmpty(distro)) return name;
        try {
            // Nejbližší .git směrem nahoru: složka (běžné repo) nebo soubor „gitdir: …“ (worktree).
            string linux=top.TrimEnd('/');
            for(int up=0;up<8 && linux.Length>0;up++) {
                string git=@"\\wsl.localhost\"+distro+(linux+"/.git").Replace('/','\\');
                string head=null;
                if(Directory.Exists(git)) head=Path.Combine(git,"HEAD");
                else if(File.Exists(git)) {
                    string dir=File.ReadAllText(git).Trim();
                    if(dir.StartsWith("gitdir:")) {
                        dir=dir.Substring(7).Trim();
                        if(!dir.StartsWith("/")) dir=linux+"/"+dir;
                        head=@"\\wsl.localhost\"+distro+(dir+"/HEAD").Replace('/','\\');
                    }
                }
                if(head!=null && File.Exists(head)) {
                    string text=File.ReadAllText(head).Trim();
                    string branch=text.StartsWith("ref: refs/heads/")?text.Substring(16):text.Length>=7?text.Substring(0,7)+" "+T("(bez větve)"):text;
                    return linux.Split('/').Last()+" ⎇ "+branch;
                }
                int cut=linux.LastIndexOf('/');
                linux=cut>0?linux.Substring(0,cut):"";
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {} catch(NotSupportedException) {}
        return name;
    }
    // Trvalé označení session do zápisů. Název se může měnit, tohle ne; Claude podle něj session dohledá (connect.py session_ref).
    static string SessionRef(SessionInfo s) { return s.SessionId!=null && s.SessionId.Length>=8?"session:"+s.SessionId.Substring(0,8):""; }
    // Řádek v rozbaleném svitku: id, klik ho i s názvem zkopíruje.
    UIElement SessionIdLine(SessionInfo s) {
        string id=SessionRef(s),text=id+" ("+ChainTitle(s)+")";
        if(id.Length==0) return null;
        var line=new TextBlock { Text=id,FontSize=11,Foreground=Tone("svitek-tlumene"),Cursor=System.Windows.Input.Cursors.Hand,Margin=new Thickness(0,2,0,0),
            HorizontalAlignment=HorizontalAlignment.Left,ToolTip=T("Trvalé id session do zápisů. Klik ho zkopíruje i s názvem.") };
        line.MouseLeftButtonDown+=(o,e) => { e.Handled=true; };
        line.MouseLeftButtonUp+=(o,e) => {
            e.Handled=true;
            try { Clipboard.SetText(text);line.Text=T("Zkopírováno"); } catch(System.Runtime.InteropServices.ExternalException) {}
        };
        return line;
    }
    // Collapsed label: the folder; several sessions in one folder are told apart by the start of their prompt.
    string ScrollLabel(SessionInfo s) {
        // Claude Code names each session itself ("Gothelper chapadla jako sessions"); that says more than the folder.
        if(!string.IsNullOrEmpty(s.Title) || s.ChainName.Length>0 || s.LiveName.Length>0) return SessionName(s);
        string folder=s.Folder.Length>0?s.Folder:"session";
        bool shared=sessions.Values.Count(o => o.Folder==s.Folder)>1;
        return shared && s.Prompt.Length>0?folder+" · "+s.Prompt:folder;
    }

    void CreateReel(string folder) {
        reelStack=new StackPanel();
        reel=Layer(reelStack);
        reel.Width=double.NaN;reel.Height=double.NaN;reel.SizeToContent=SizeToContent.WidthAndHeight;
        // Optional drawn scroll (session-scroll.png, see ANIMACE.md); until then a plain parchment strip.
        try {
            string art=ArtPath(folder,"session-scroll.png");
            if(File.Exists(art)) { scrollBitmap=TrimPose(LoadArt(art));scrollArt=new ImageBrush(scrollBitmap) { Stretch=Stretch.Fill }; }
            art=ArtPath(folder,"handoff-bottle.png");
            if(File.Exists(art)) bottleArt=TrimPose(LoadArt(art));
            art=ArtPath(folder,"terminal-corner.png");
            if(File.Exists(art)) cornerArt=TrimPose(LoadArt(art));
                        art=ArtPath(folder,"handoff-octopus.png");
            if(File.Exists(art)) octopusArt=TrimPose(LoadArt(art));
        } catch(NotSupportedException) {} catch(IOException) {}
        scrollsEnabled=!File.Exists(scrollsOffPath);framesEnabled=!File.Exists(framesOffPath);
    }
    // Drawn scroll as a nine-piece picture: the rolled ends and the tentacle in the corners keep their size, only the
    // middle stretches. Stretching the whole picture made a tall unrolled scroll warp and the text ran off the paper.
    // Cut lines are proportional to the picture height (240 × 40 px: top 10, bottom 6, sides 20), so a redrawn scroll fits too.
    UIElement OnParchment(UIElement content) {
        double w=scrollBitmap.PixelWidth,h=scrollBitmap.PixelHeight,scale=36/h;
        double[] xs={0,Math.Min(w/3,h*.5),w-Math.Min(w/3,h*.5),w},ys={0,h*.25,h*.85,h};
        var grid=new Grid();
        for(int i=0;i<3;i++) {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=i==1?new GridLength(1,GridUnitType.Star):new GridLength((xs[i+1]-xs[i])*scale) });
            grid.RowDefinitions.Add(new RowDefinition { Height=i==1?new GridLength(1,GridUnitType.Star):new GridLength((ys[i+1]-ys[i])*scale) });
        }
        for(int r=0;r<3;r++) for(int c=0;c<3;c++) {
            var piece=new Border { Background=new ImageBrush(scrollBitmap) { ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill,
                Viewbox=new Rect(xs[c],ys[r],xs[c+1]-xs[c],ys[r+1]-ys[r]) } };
            Grid.SetRow(piece,r);Grid.SetColumn(piece,c);grid.Children.Add(piece);
        }
        // The text sits in the middle piece (reaching a little into the edges), so the paper grows with it.
        // Spanning all nine cells did not work: WPF ignores spanning content when it sizes the stretching row, so the paper
        // stayed one line thin and the text stuck out over the rolled ends.
        var holder=new Border { Child=content,Margin=new Thickness(-xs[1]*scale*.25,-ys[1]*scale*.35,-(w-xs[2])*scale*.15,-(h-ys[2])*scale*.2) };
        Grid.SetRow(holder,1);Grid.SetColumn(holder,1);grid.Children.Add(holder);
        return grid;
    }
    // Paper for a scroll: the drawn parchment when there is one (no code-drawn border around it), else a plain strip.
    static void Unframe(Border paper) { paper.Background=null;paper.BorderBrush=null;paper.BorderThickness=new Thickness(0);paper.Padding=new Thickness(0);paper.CornerRadius=new CornerRadius(0); }
    void SetScrolls(bool on) {
        scrollsEnabled=on;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(scrollsOffPath));
            if(on) File.Delete(scrollsOffPath);else File.WriteAllText(scrollsOffPath,"1");
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    string frontSession;
    UIElement Scroll(SessionInfo s) {
        bool front=s.Key==frontSession;
        var dot=new Border { Width=9,Height=9,CornerRadius=new CornerRadius(5),Background=StateTone(s),
            Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center };
        var title=new TextBlock { Text=(front?"▶ ":"")+(s.ChainPart>0?ChainTitle(s):ScrollLabel(s)),FontSize=13,FontWeight=FontWeights.SemiBold,
            Foreground=Tone("svitek-inkoust"),TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=150 };
        var head=new StackPanel { Orientation=Orientation.Horizontal };
        head.Children.Add(dot);
        var project=ProjectOf(s);
        if(project!=null) head.Children.Add(ProjectSeal(project,18));   // pečeť projektu (Projects.cs)
        var badge=AccountBadge(s,false);
        if(badge!=null) head.Children.Add(badge);   // účet Claude (AccountBadge.cs)
        var part=ChainTag(s,11.5);
        if(part!=null) head.Children.Add(part);   // „díl N“ před názvem: dlouhý název se ořízne, štítek nikdy (Chains.cs)
        head.Children.Add(title);
        string tangled=CollisionText(s);
        if(tangled!=null) head.Children.Add(new TextBlock { Text="  "+T("🔗 zamotaná"),FontSize=12,FontWeight=FontWeights.Bold,ToolTip=tangled,
            Foreground=Tone("srazka-text"),VerticalAlignment=VerticalAlignment.Center });
        // Hlídač zaseknutí a smyček (Health.cs): ⏳ stojí / 🔁 točí se v kruhu, podrobnosti v bublině a v pultu.
        if(s.Unsaved.Count>0) head.Children.Add(new TextBlock { Text="  "+T("📝 nezapsáno"),FontSize=12,ToolTip=T("Od posledního zápisu kontextu ({0}): {1}",ContextPlaces(),string.Join("; ",s.Unsaved)),
            Foreground=Tone("srazka-text"),VerticalAlignment=VerticalAlignment.Center });
        var health=Health(s);
        if(health!=null) head.Children.Add(new TextBlock { Text="  "+health.Short,FontSize=12,FontWeight=FontWeights.Bold,ToolTip=health.Text,
            Foreground=Tone("srazka-text"),VerticalAlignment=VerticalAlignment.Center });
        if(bottleArt!=null && (s.Handoff=="writing" || handoffRequested.Contains(s.Key))) {
            // Picture "she rolls the scroll into a bottle" while the handoff is being written.
            var bottle=new Image { Source=bottleArt,Height=40,Margin=new Thickness(6,-8,0,-8) };ArtScaling(bottle,bottleArt);head.Children.Add(bottle);
        }
        // State in words right on the scroll (instead of a caption and a number next to Abyssa).
        string brief=SessionStateText(s);
        if(s.Children>0) brief+=" · "+(s.Children==1?T("{0} pomocník",s.Children):s.Children<5?T("{0} pomocníci",s.Children):T("{0} pomocníků",s.Children));
        // Ve velínu je stav plný barevný štítek, ať jde svitky přejet očima (uživatel 15. 12. 2026: „je míň vidět, že svitek čeká“).
        if(VelinDocked) head.Children.Add(new Border { Background=StateTone(s),CornerRadius=new CornerRadius(8),Padding=new Thickness(7,0,7,1),Margin=new Thickness(7,0,0,0),
            VerticalAlignment=VerticalAlignment.Center,Child=new TextBlock { Text=brief,FontSize=11.5,FontWeight=FontWeights.SemiBold,Foreground=PultCard,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=130 } });
        else head.Children.Add(new TextBlock { Text="  "+brief,FontSize=12,Foreground=Tone("svitek-tlumene"),
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=140 });
        // Kontext session (jak plná je „paměť“ rozhovoru), se slovem „kontext“: samotné „hotovo 9 %“ uživatel četl jako splnění úkolu.
        // Od ContextWarn oranžově, od ContextHigh červeně (Guide.cs).
        // Ve velínu je svitek úzký: jen vysoký kontext, jinak je na desce u stolu.
        if(s.Context>=0 && (!VelinDocked || s.Context>=ContextWarn)) head.Children.Add(new TextBlock { Text="  "+T("kontext {0} %",s.Context),FontSize=11,VerticalAlignment=VerticalAlignment.Center,
            ToolTip=T("Kontext session: {0} % (od {1} % je lepší předat)",s.Context,ContextWarn),FontWeight=s.Context>=ContextWarn?FontWeights.Bold:FontWeights.Normal,
            Foreground=s.Context>=ContextHigh?Brushes.Firebrick:s.Context>=ContextWarn?Brushes.DarkOrange:Tone("svitek-tlumene") });
        // Unrolled part: state, what Claude does, start of the last prompt, how long ago.
        string doing=StateWords(s);
        var detail=new StackPanel { Margin=new Thickness(15,2,0,0),Visibility=Visibility.Collapsed };
        detail.Children.Add(new TextBlock { FontSize=12,Foreground=Tone("svitek-detail"),TextWrapping=TextWrapping.Wrap,MaxWidth=260,
            Text=doing+" · "+Ago(s.Changed)+"\n📁 "+SessionWhere(s)+(s.ChainPart>0 && s.Title.Length>0 && s.Title!=ChainTitle(s)?"\n"+T("Claude ji pojmenoval: {0}",s.Title):"")+(s.Prompt.Length>0?"\n„"+s.Prompt+"“":"")+
                 (tangled!=null?"\n"+tangled:"")+
                 (sessionHosts.ContainsKey(s.Key)?"":"\n"+T("Okno zatím neznám – pošli v session další zprávu."))+
                 (s.Context>=ContextWarn?"\n"+T("Kontext {0} %: Předat = nová session s předávkou, dřív než ji zkrátí kompaktace.",s.Context):"")+
                 (StepPriceText(s).Length>0?"\n"+StepPriceText(s):"")+HandoffText(s),ToolTip=StepPriceText(s).Length>0?StepPriceTip():null });
        var actions=HandoffButtons(s);
        if(actions!=null) detail.Children.Add(actions);
        var ident=SessionIdLine(s);
        if(ident!=null) detail.Children.Add(ident);
        var body=new StackPanel();
        body.Children.Add(head);
        // Převod na jinou session: přesýpací hodiny přímo na svitku, bez rozbalování (Transit.cs).
        var transit=TransitView(s.Key,Tone("svitek-inkoust"));
        if(transit!=null) body.Children.Add(transit);
        body.Children.Add(detail);
        IntPtr own;
        bool here=host!=IntPtr.Zero && sessionHosts.TryGetValue(s.Key,out own) && own==host;
        // Technická verze (Tech.cs): obyčejný tmavý panel s ostrými rohy a písmem terminálu místo pergamenu.
        if(TechMode) TextElement.SetFontFamily(body,techFont);
        var paper=new Border { Child=body,Padding=new Thickness(8,3,10,4),Margin=new Thickness(0,0,0,4),CornerRadius=TechMode?new CornerRadius(1):new CornerRadius(3,9,9,3),
            Background=scrollArt??(Brush)Tone("svitek-papir"),
            BorderBrush=Tone("svitek-okraj"),BorderThickness=new Thickness(reelRight?2.5:1,1,reelRight?1:2.5,1),
            Opacity=ScrollOpacity(s,front),Cursor=Cursors.Hand,HorizontalAlignment=VelinDocked?HorizontalAlignment.Stretch:reelRight?HorizontalAlignment.Left:HorizontalAlignment.Right };
        // The user 3. 12.: unrolling right on hover made the scrolls jump under the mouse and picking one was hard.
        // Hover only lights the scroll up (you see which one you are on); it unrolls after 0.8 s of resting on it
        // and rolls up 0.3 s after you leave (time to reach its buttons).
        System.Windows.Media.Effects.Effect ownGlow=null;
        // Tichý efekt technické verze: bez záře, najetí jen rozsvítí okraj.
        var hoverGlow=TechScrollGlow(new System.Windows.Media.Effects.DropShadowEffect { BlurRadius=12,ShadowDepth=0,Opacity=.9,Color=ColorOf(Tone("svitek-zare")) });
        Brush ownBorder=null;
        OpenOnRest(paper,actions as FrameworkElement,() => detail.Visibility==Visibility.Visible,delegate { detail.Visibility=Visibility.Visible;title.MaxWidth=260; },
            delegate { detail.Visibility=Visibility.Collapsed;title.MaxWidth=150;return true; });   // HoverRest.cs
        paper.MouseEnter+=delegate {
            paper.Opacity=1;
            if(hoverGlow==null) { if(ownBorder==null) { ownBorder=paper.BorderBrush;paper.BorderBrush=Tone("svitek-zare"); } }
            else if(paper.Effect!=hoverGlow) { ownGlow=paper.Effect;paper.Effect=hoverGlow; }
        };
        paper.MouseLeave+=delegate {
            if(ownBorder!=null) { paper.BorderBrush=ownBorder;ownBorder=null; }
            paper.Effect=ownGlow;paper.Opacity=ScrollOpacity(s,front);
        };
        if(scrollBitmap!=null) { paper.Child=null;paper.Child=OnParchment(body);Unframe(paper); }
        if(front) {
            // The window in front: the scroll slides out of the bundle away from Abyssa and glows more.
            paper.Margin=new Thickness(reelRight?18:0,0,reelRight?0:18,4);
            paper.Opacity=1;
            paper.Effect=TechScrollGlow(new System.Windows.Media.Effects.DropShadowEffect { BlurRadius=18,ShadowDepth=0,Opacity=1,Color=ColorOf(Tone("svitek-predni")) });
            if(TechQuiet) { paper.BorderBrush=Tone("svitek-predni");paper.BorderThickness=new Thickness(reelRight?3:1,1,reelRight?1:3,1); }
        } else if(here) {
            // The session whose terminal Abyssa sits on: same glow as its frame, so scroll and window read as one.
            if(scrollBitmap==null) paper.BorderThickness=new Thickness(reelRight?4:2,2,reelRight?2:4,2);
            paper.Effect=TechScrollGlow(new System.Windows.Media.Effects.DropShadowEffect { BlurRadius=10,ShadowDepth=0,Color=StateTone(s).Color });
            if(TechQuiet) paper.BorderBrush=StateTone(s);
        }
        if(tangled!=null && !front) {
            // Zamotaná: oranžová záře (i u kresleného pergamenu) a silnější oranžový okraj u papírového proužku.
            if(scrollBitmap==null) { paper.BorderBrush=Tone("srazka");paper.BorderThickness=new Thickness(3); }
            paper.Effect=TechScrollGlow(new System.Windows.Media.Effects.DropShadowEffect { BlurRadius=16,ShadowDepth=0,Opacity=1,Color=((SolidColorBrush)Tone("srazka")).Color });
            paper.Opacity=1;
        }
        // Ve velínu je svitek kartou pracující session: svítící rám jako na kartě v pultu (PultAlarm.cs). Zamotaná si nechá svou výstrahu.
        if(VelinDocked && s.State=="working" && tangled==null) {
            WorkFrameOn(paper);
            if(!TechMode) paper.CornerRadius=new CornerRadius(5);
        }
        string key=s.Key;
        paper.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e) { e.Handled=true;if(!DeskTake(key)) FocusSession(key); };
        paper.Tag=ScrollTag+s.Key;   // dráha od svitku ke stolu (VelinBoard.cs)
        return paper;
    }
    // „Ukázat“ (svitek, pult, rada Abyssy): okno session dopředu tak, abys ho opravdu viděl a mohl v něm psát nebo ho zavřít.
    // Samotné „aktivuj okno“ nestačilo: 4. 12. 2026 leželo okno session na druhém monitoru celé pod dvěma připnutými okny
    // (Chrome, Brave – ta jsou „vždy navrchu“), aktivovalo se pod nimi a nebylo vidět nic. Proto ho Abyssa na tu chvíli
    // sama dá „navrch“ (nad připnutá okna i nad pult) a vrátí mezi obyčejná okna, jakmile přepneš jinam (ReleaseRaisedHost).
    IntPtr raisedHost;
    void FocusSession(string key) {
        IntPtr host;
        if(!sessionHosts.TryGetValue(key,out host) || !IsWindow(host)) {
            if(PultOpen) PultSay(T("Nevím, ve kterém okně session běží. Pošli v ní zprávu a zapamatuju si to."));
            else Say(T("Nevím, ve kterém okně běží. Pošli v ní zprávu a zapamatuju si to."));
            return;
        }
        if(IsIconic(host)) ShowWindowAsync(host,9);
        VelinPlaceTerminal(host);   // ve velínu terminál zpod pultu na pevné místo (Velin.cs)
        // Allowed: our process just received the click. The tap of a harmless key (F24) counts as our input too,
        // so Windows lets the switch through even when the click came from a card that does not take focus.
        Send(KeyEvent(0x87,0,0),KeyEvent(0x87,0,2));
        SetForegroundWindow(host);
        // Over pinned windows and the pult; a window that is "always on top" by itself (pinned) only moves to the top of them.
        if(raisedHost!=IntPtr.Zero && raisedHost!=host) ReleaseRaisedHost(true);
        if((ReadStyle(host,-20)&8)==0) raisedHost=host;
        SetWindowPos(host,new IntPtr(-1),0,0,0,0,0x13);
        // Several sessions as tabs of one Windows Terminal window: the window is in front, but maybe with another tab.
        SessionInfo s;
        if(sessions.TryGetValue(key,out s) && WrongTab(s,host)!=null) {
            int tabs=sessionHosts.Count(p => p.Value==host && sessions.ContainsKey(p.Key));
            FindTab(s,host,0,Math.Min(12,tabs+4));
        }
    }
    // Hledá záložku session: Windows Terminal přepne na záložku č. 1, 2, 3… („wt -w 0 focus-tab“ = okno, které je
    // naposledy vpředu, tedy to právě ukázané), dokud titulek okna nesedí na session. Ověřeno 4. 12. 2026 na zkušebním
    // okně, krok trvá ~0,4 s. Přestane, když mezitím přepneš jinam; nenajde-li ji, jen řekne, na kterou přepnout.
    void FindTab(SessionInfo s,IntPtr host,int tab,int last) {
        if(!IsWindow(host) || GetForegroundWindow()!=host) return;
        if(WrongTab(s,host)==null) return;
        if(tab>last) {
            string text=T("Okno je vpředu, ale záložku jsem nenašla – přepni na „{0}“.",s.Title.Length>0?s.Title:s.Folder);
            if(PultOpen) PultSay(text); else Say(text);
            return;
        }
        try {
            using(Process.Start(new ProcessStartInfo("wt.exe","-w 0 focus-tab -t "+tab) { UseShellExecute=false,CreateNoWindow=true })) {}
        } catch(System.ComponentModel.Win32Exception) { tab=last; }
        After(400,delegate { FindTab(s,host,tab+1,last); });
    }
    // Twice a second (KeepPinsOnTop): once you switch to another program's window, or the window closed, the raised window
    // goes back among ordinary windows. Abyssa's own windows (pult, menu, card) do not count – you answer there and come back.
    void ReleaseRaisedHost(bool now) {
        if(raisedHost==IntPtr.Zero) return;
        if(!IsWindow(raisedHost)) { raisedHost=IntPtr.Zero;return; }
        var front=GetForegroundWindow();
        if(!now && (front==raisedHost || front==IntPtr.Zero || Owner(front)==ownPid)) return;
        // Pinned meanwhile (Abyssa's pin) = stays on top as a pin.
        if(!IsPin(raisedHost)) SetWindowPos(raisedHost,new IntPtr(-2),0,0,0,0,0x13);
        raisedHost=IntPtr.Zero;
    }
    // Every frame: scrolls hang beside Abyssa while she is on screen, on the side with more room.
    double nextReelCheck,reelBottom;
    Window reelAnchor;
    bool reelOrder;
    // Scrolls on screen = they already tell what Claude does; the number badge and caption by Abyssa then stay hidden.
    bool ScrollsShown { get { return reel!=null && reel.IsVisible; } }
    // Every frame only moves the scrolls with her; the list itself is compared twice a second (sorting, labels, "před 3 min").
    void UpdateReel() {
        if(reel==null) return;
        // Velín se sloupci (Velin.cs): svitky leží v levém sloupci pultu, okno u Abyssy je schované.
        VelinDockCheck();
        VelinGuardFrame();   // terminál vytažený pod velín → na druhý monitor (VelinLive.cs)
        if(VelinDocked) {
            if(reel.IsVisible) reel.Hide();
            if(Now>=nextReelCheck) { nextReelCheck=Now+.5;RebuildReel(true,reelStack.IsMouseOver); }
            return;
        }
        // Hang beside Abyssa, or beside her hat in the corner while she is tucked away (Tuck.cs).
        double anchorLeft,anchorTop,anchorWidth,anchorStart;
        var anchor=ScrollAnchor(out anchorLeft,out anchorTop,out anchorWidth,out anchorStart);
        bool show=scrollsEnabled && bridgeEnabled && (sessions.Count>0 || deliveries.Count>0) && anchor!=null && !cursed && !dragging && !pressed;
        if(!show) { if(reel.IsVisible) reel.Hide();nextReelCheck=0;return; }
        if(anchor!=reelAnchor) { reelAnchor=anchor;nextReelCheck=0; }
        var scale=HwndSource.FromHwnd(new WindowInteropHelper(anchor).EnsureHandle()).CompositionTarget.TransformFromDevice;
        if(Now>=nextReelCheck) {
            nextReelCheck=Now+.5;reelOrder=true;
            var area=Forms.Screen.FromPoint(new System.Drawing.Point((int)(anchorLeft/scale.M11),(int)(anchorTop/scale.M22))).WorkingArea;
            reelBottom=area.Bottom*scale.M22;
            bool right=anchorLeft-area.Left*scale.M11<240;
            RebuildReel(right,reel.IsVisible && reel.IsMouseOver);
        }
        if(!reel.IsVisible) { reel.Show();reelOrder=true; }
        if(reelOrder) {
            // Keep the scrolls just under her in the z-order (checked twice a second), so where they touch, she wins the click.
            reelOrder=false;
            SetWindowPos(new WindowInteropHelper(reel).Handle,new WindowInteropHelper(anchor).Handle,0,0,0,0,0x13);
        }
        // Anchored at the edge next to her, so an unrolled scroll grows away from her. The scrolls start at her tentacles (lower half of the figure).
        // Beside her, not over her tentacles: clicks on her body must reach her, not a scroll.
        double x=reelRight?anchorLeft+anchorWidth+6:anchorLeft-reel.ActualWidth-6;
        double y=Math.Min(anchorStart,reelBottom-reel.ActualHeight);
        if(Math.Abs(reel.Left-x)>.5) reel.Left=x;
        if(Math.Abs(reel.Top-y)>.5) reel.Top=y;
    }

    // Obsah svitků (seznam session, „+N dalších“, dopisy, „Ukončit všechny“). Přestaví se jen při změně a ne pod myší (mouseOver).
    // Volá ho svitek u Abyssy i levý sloupec pultu ve velínu – tentýž panel reelStack, jen jinde (Velin.cs).
    void RebuildReel(bool right,bool mouseOver) {
        var shown=ShownSessions();
        var every=shown;   // „Ukončit všechny“ dál počítá i session, které mají místo svitku kartu
        if(VelinDocked) shown=shown.Where(s => !HasQueueCard(s.Key) && ProjectShown(s)).ToList();   // VelinQueue.cs: každá session jen jednou
        int max=VelinDocked || reelAll?int.MaxValue:MaxScrolls;   // ve velínu (a po kliknutí na „+N dalších“) se ukážou všechny
        // The terminal you are in right now (the user 3. 12.: tab titles often say "abyssa", so the scroll must show it).
        frontSession=SessionOfWindow(GetForegroundWindow());
        if(VelinDocked && frontSession==null) frontSession=pultCurrentKey;   // ve velínu jsi v pultu: svítí jeho aktuální session
        string signature=projectFilter+"|"+right+"|"+reelAll+"|"+host+"|"+frontSession+"|"+string.Join("|",shown.Select(s => s.Key+s.State+s.FailKind+s.BriefKind+s.BriefRepeat+s.Activity+s.Children+"c"+s.Context+StepPriceText(s)+s.Handoff+s.Handed+ChainTitle(s)+ChainBadge(s)+
            TransitMark(s.Key)+handoffWaiting.Contains(s.Key)+handoffRequested.Contains(s.Key)+s.Prompt+s.Title+s.LiveName+s.ChainName+s.Folder+SessionWhere(s)+CollisionText(s)+(Health(s)!=null?Health(s).Short:"")+s.Unsaved.Count+sessionHosts.ContainsKey(s.Key)+Ago(s.Changed)))+"|"+DeliverySignature()+"|"+CloseSignature();
        // Not while the mouse is over a scroll: rebuilding would collapse the one you are reading or clicking.
        if(signature!=reelSignature && (reelForce || !mouseOver)) {
            reelSignature=signature;reelRight=right;reelForce=false;
            reelStack.Children.Clear();
            foreach(var s in shown.Take(max)) reelStack.Children.Add(Scroll(s));
            if(shown.Count>MaxScrolls && !VelinDocked) reelStack.Children.Add(MoreScrollsTab(shown.Count-MaxScrolls));
            foreach(var d in deliveries) reelStack.Children.Add(DeliveryLetter(d));
            // Všechno doběhlo a nic na tebe nečeká: jedním tlačítkem ukončit všechny session (/exit).
            // Dřív „Nový úkol všem“ (/clear): okna pak visela prázdná a Abyssa je neumí znovu použít – nový úkol otevře
            // vždy nové okno (uživatel 7. 12.: „ukončit všechny by bylo lepší“). Jednotlivý „Nový úkol“ u svitku zůstává.
            var clearable=every.Where(z => z.State=="idle" && (sessionHosts.ContainsKey(z.Key) || EndableHere(z))).Select(z => z.Key).ToArray();
            bool allDone=every.All(z => z.State=="idle" && z.Handoff!="writing" && !handoffWaiting.Contains(z.Key) && !handoffRequested.Contains(z.Key));
            if(allDone && clearable.Length>=2) {
                var all=new Button { Content=T("Ukončit všechny ({0}×)",clearable.Length),ToolTip=T("Všechny session mají hotovo: do každého okna napíše /exit. Okna otevřená {0} se zavřou, ručně spuštěný terminál zůstane. Konverzace zůstanou v /resume. Před ukončením se zeptá oknem na ploše.",Jmeno(7)),
                    FontSize=12,Padding=new Thickness(8,2,8,2),Margin=new Thickness(4,2,4,4),Cursor=Cursors.Hand,Focusable=false,
                    HorizontalAlignment=reelRight?HorizontalAlignment.Left:HorizontalAlignment.Right };
                all.Click+=delegate { if(ConfirmEndAll(clearable)) ClearSessions(clearable,"/exit"); };
                reelStack.Children.Add(all);
            }
            // Nepotřebné session (hotové, navázané jinde, čekající na vyřízenou věc) s důvody: SessionClose.cs.
            var close=CloseReelButton();
            if(close!=null) reelStack.Children.Add(close);
            var restore=RestoreReelButton();   // session spadlé s restartem počítače (Restore.cs)
            if(restore!=null) reelStack.Children.Add(restore);
        }
    }

    // „+N dalších“ pod svitky (uživatel 7. 12.: „když je svitků moc, svítí dole +1 další, vypadá nevzhledně“ – dřív holý
    // světlý text). Teď malý štítek ve stylu svitků (stejný papír, okraj a písmo, ztlumený); klik ukáže všechny svitky,
    // další klik je zase sbalí na prvních 6.
    bool reelAll;
    UIElement MoreScrollsTab(int hidden) {
        var text=new TextBlock { Text=reelAll?T("▴ méně"):hidden<5?T("▾ +{0} další",hidden):T("▾ +{0} dalších",hidden),FontSize=11.5,Foreground=Tone("svitek-tlumene") };
        if(TechMode) text.FontFamily=techFont;
        var tab=new Border { Child=text,Padding=new Thickness(8,1,8,2),Margin=new Thickness(0,0,0,4),Opacity=.8,Cursor=Cursors.Hand,
            Background=Tone("svitek-papir"),BorderBrush=Tone("svitek-okraj"),BorderThickness=new Thickness(1),
            CornerRadius=TechMode?new CornerRadius(1):new CornerRadius(3,9,9,3),
            HorizontalAlignment=reelRight?HorizontalAlignment.Left:HorizontalAlignment.Right,
            ToolTip=reelAll?T("Sbalit na prvních {0}",MaxScrolls):T("Ukázat všechny svitky") };
        tab.MouseEnter+=delegate { tab.Opacity=1; };
        tab.MouseLeave+=delegate { tab.Opacity=.8; };
        tab.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e) { e.Handled=true;reelAll=!reelAll;reelForce=true; };
        return tab;
    }

    // Potvrzení „Ukončit všechny“ oknem uprostřed plochy se seznamem session (rozhodnutí 7. 12. z pultu: „můžeme mít ještě
    // potvrzení na ploše“ – dvojklepnutí na tlačítko bylo málo vidět). Topmost + Activate, jinak se okno z Abyssy
    // otevřelo za ostatními (stejně jako výběr oken k připnutí, Media.cs).
    bool ConfirmEndAll(string[] keys) {
        var dialog=new Window { Title=T("Abyssa · ukončit všechny session"),Width=460,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,ResizeMode=ResizeMode.NoResize,Topmost=true,ShowInTaskbar=true };
        dialog.ContentRendered+=delegate { dialog.Activate(); };
        var panel=new StackPanel { Margin=new Thickness(14) };
        panel.Children.Add(new TextBlock { Text=T("Ukončit {0} session? Do každého okna napíšu /exit.",keys.Length),FontSize=15,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap });
        var list=new TextBlock { Margin=new Thickness(0,8,0,8),TextWrapping=TextWrapping.Wrap,
            Text=string.Join("\n",keys.Where(k => sessions.ContainsKey(k)).Select(k => "• "+ScrollLabel(sessions[k])+"  ·  "+SessionWhere(sessions[k]))) };
        if(TechMode) list.FontFamily=techFont;
        panel.Children.Add(list);
        panel.Children.Add(new TextBlock { Text=T("Okna otevřená {0} se zavřou, ručně spuštěný terminál zůstane. Konverzace najdeš v /resume.",Jmeno(7)),
            TextWrapping=TextWrapping.Wrap,Opacity=.75,FontSize=12 });
        var buttons=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0) };
        var yes=new Button { Content=T("Ukončit všechny"),Padding=new Thickness(12,4,12,4),Margin=new Thickness(0,0,8,0) };
        var no=new Button { Content=T("Zrušit"),Padding=new Thickness(12,4,12,4),IsCancel=true,IsDefault=true };
        yes.Click+=delegate { dialog.DialogResult=true; };
        buttons.Children.Add(yes);buttons.Children.Add(no);panel.Children.Add(buttons);
        dialog.Content=panel;
        return dialog.ShowDialog()==true;
    }

    // ---- Předat a navázat ----
    string HandoffText(SessionInfo s) {
        if(s.Handed) return "\n"+T("Předáno nové session.");
        if(handoffWaiting.Contains(s.Key)) return "\n"+T("Předávku napíše, až dokončí tohle kolo.");
        if(s.Handoff=="writing" || handoffRequested.Contains(s.Key)) return "\n"+T("Píše předávku na pozadí…");
        if(s.Handoff=="failed") return "\n"+T("Předávka se nepovedla: {0}",s.HandoffNote);
        return "";
    }
    static bool SafeArg(string value,string pattern) { return !string.IsNullOrEmpty(value) && System.Text.RegularExpressions.Regex.IsMatch(value,pattern); }
    bool CanContinue(SessionInfo s) {
        return SafeArg(s.Key,"^[0-9a-f]{1,64}$") && SafeArg(s.Distro,"^[A-Za-z0-9._-]+$") && SafeArg(s.Cwd,"^/[^\"';&|`$]*$");
    }
    // Akce svitku session na jednom místě: svitek na ploše (HandoffButtons) i webový pult z mobilu (WebPultAkce.cs, uživatel
    // 20. 12. 2026: „na mobilu nevidím akce svitku sessions“). Jen ty, které teď jdou, v pořadí, v jakém je svitek ukazuje.
    // PcOnly = má smysl jen u PC (otevře okno na ploše), web ji nenabízí. Confirm = nevratné, chce druhé klepnutí / potvrzení.
    internal class SessionAction { public string Id,Label,Tip;public bool Confirm,PcOnly;public Action Run; }
    List<SessionAction> SessionScrollActions(SessionInfo s) {
        var list=new List<SessionAction>();
        string key=s.Key;
        Action<string,string,string,bool,bool,Action> add=(id,label,tip,confirm,pcOnly,run) =>
            list.Add(new SessionAction { Id=id,Label=label,Tip=tip,Confirm=confirm,PcOnly=pcOnly,Run=run });
        if(InTransit(key)) return list;   // převádí se: druhé kliknutí by otevřelo druhou session
        bool busy=s.Handoff=="writing" || handoffWaiting.Contains(s.Key) || handoffRequested.Contains(s.Key);
        // A scroll can outlive its session (window killed, computer switched off before Claude said goodbye): let it be put away by hand.
        // If the session is in fact still running, its next step brings the scroll back.
        // „Ukončit“ opravdu ukončí session; pouhé uklizení svitku se dřív jmenovalo „Zavřít“ a pletlo se s tím (rozhodnutí 15. 12. 2026:
        // „nejde session uzavírat ze svitku“). Uklidit zůstává jen tam, kde session nejde ukončit (neznámé okno).
        if(CanEnd(s) && !busy) add("ukoncit",T("Ukončit"),T("Ukončí session (rozhovor zůstane v /resume). Když ještě pracuje, nejdřív ji přeruší. Druhé klepnutí do 4 s potvrdí."),
            true,false,delegate { EndSession(key,new PultRow()); });
        else if(s.State!="working" && !busy) add("uklidit",T("Uklidit svitek"),s.Asleep?T("Otázka zmizí z pultu. Rozhovor zůstane v /resume."):T("Uklidí svitek. Když session ještě běží, vrátí se při její další zprávě."),
            false,false,delegate { ForgetSession(key); });
        // New task in the same window: just /clear (the user 3. 12.), the old conversation stays in /resume.
        if(s.State=="idle" && !busy && sessionHosts.ContainsKey(key))
            add("clear",T("Nový úkol"),T("Přepne do okna a napíše /clear – čistá konverzace pro další úkol (stará zůstane v /resume)."),
                false,false,delegate { ClearSessions(new[]{key}); });
        // Session ve vestavěném terminálu (tmux Abyssy): otevřít i v okně Windows Terminalu (Terminals.cs DetachToWindow, K4).
        if(CanDetach(s)) add("odklopit",T("Odklopit"),T("Otevře tuhle session i v samostatném okně Windows Terminalu (třeba na druhý monitor). Na stole zůstane, obě místa jsou živá."),
            false,true,delegate { SessionInfo info; if(sessions.TryGetValue(key,out info)) DetachToWindow(info); });
        if(s.Handed || !CanContinue(s) || s.State=="waiting" || busy) return list;
        if(s.State=="idle" && TakeOverTarget(s)!=null) add("prevzit",T("Převzít"),TakeOverTip(s),false,false,delegate {
            SessionInfo info; if(sessions.TryGetValue(key,out info)) TakeOver(info); });
        if(s.State=="idle") add("navazat",T("Navázat"),ContinueInSameWindow?
            T("V tomhle okně napíše /clear a vloží kontext (stará konverzace zůstane v /resume). Přepnout jde v menu: Navázat na svitku."):
            T("Otevře novou session v novém okně Windows Terminalu ve stejné složce; naváže podle paměti a předávky."),false,false,delegate {
            SessionInfo info; if(sessions.TryGetValue(key,out info) && !TryContinueHere(info)) StartContinuation(info); });
        add("predat",T("Předat"),s.State=="idle"?T("Session sama napíše předávku (neběží-li, napíše ji kopie na pozadí), pak se otevře nová session."):
            T("Až dokončí tohle kolo, napíše předávku a otevře se nová session."),false,false,delegate { RequestHandoff(key); });
        return list;
    }
    UIElement HandoffButtons(SessionInfo s) {
        var row=new WrapPanel { MaxWidth=290,Margin=new Thickness(0,4,0,1) };
        Func<string,string,Action,Button> make=(text,tip,act) => {
            var b=new Button { Content=text,ToolTip=tip,FontSize=12,Padding=new Thickness(7,1,7,1),Margin=new Thickness(0,0,5,4),Cursor=Cursors.Hand,Focusable=false };
            b.Click+=delegate { act(); };
            return b;
        };
        foreach(var a in SessionScrollActions(s))
            row.Children.Add(a.Id=="ukoncit"?EndButton(s.Key,make):make(a.Label,a.Tip,a.Run));   // Ukončit s druhým klepnutím (VelinQueue.cs)
        return row.Children.Count>0?row:null;
    }
    void ForgetSession(string key) {
        // Uspanou otázku uklízíš ty: zmizí i s kartami, které by jinak smazal konec session (connect.py drop_leftovers).
        bool sleeping=File.Exists(Path.Combine(bridgeDir,"spi-"+key+".txt"));
        foreach(string file in Directory.GetFiles(bridgeDir,"child-"+key+"-*.txt").Concat((sleeping?new[]{"session-","handoff-","handed-","brief-","context-","collide-",
            "loop-","unsaved-","continue-","retez-","nazev-","vzbudit-","spi-","cena-","prekryv-"}:new[]{"session-","handoff-","handed-"}).Select(n => Path.Combine(bridgeDir,n+key+".txt"))))
            try { File.Delete(file); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        // Jinak by konektor svitek běžící session za chvíli doplnil sám (connect.py restore_live_scrolls); značka zmizí s její další zprávou.
        if(!sleeping) try { File.WriteAllText(Path.Combine(bridgeDir,"gone-"+key+".txt"),"gone"); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        sessions.Remove(key);sessionHosts.Remove(key);sessionPromptSeen.Remove(key);handoffWaiting.Remove(key);handoffRequested.Remove(key);transits.Remove(key);
        reelSignature="";reelForce=true;nextReelCheck=0;
    }
    void RequestHandoff(string key) {
        SessionInfo info;
        if(!sessions.TryGetValue(key,out info)) return;
        reelSignature="";
        if(info.State=="idle") RunHandoff(info);
        else { handoffWaiting.Add(key);Say(T("Předávku napíše, až dokončí tohle kolo.")); }
    }
    void RunHandoff(SessionInfo s) {
        if(!CanContinue(s)) return;
        // Stará hotová předávka se nesmí splést s tou, která se teprve píše: nová session by se otevřela hned a ze staré (quest:231).
        try { File.Delete(Path.Combine(bridgeDir,"handoff-"+s.Key+".txt")); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        s.Handoff="writing";s.HandoffNote="";
        // Předávku píše Claude na účtu zvoleném v Abysse (Accounts.cs) – po přepnutí účtu ne na starém, který už může být bez kreditů.
        // Session na limitu: konektor podle téhle předpony pozná, na kterém účtu se bude pokračovat (connect.py handoff).
        var rescue=LimitRescue(s);
        string key=s.Key,script=HandoffScript(Guid.NewGuid().ToString("N").Substring(0,12),
            (rescue!=null?AccountPrefix(rescue):AccountPrefix())+"python3 ~/.gothelper/connect.py handoff "+key);
        handoffRequested.Add(key);reelSignature="";NoteSuccessorDue(key);TransitStart(s,"pise",rescue!=null?rescue.Folder:null);
        Say(T("Píšu předávku na pozadí, pak otevřu novou session."));
        // Do 30. 12. 2026 se tu spustilo nové wsl.exe a nikdo se nepodíval, jestli naběhlo: když WSL došla paměť, předání tiše
        // skončilo (quest:273). Teď jde příkaz stálým spojením (TmuxEnd.cs) a zkouší se dál, dokud ho WSL nepřevezme.
        var shell=EndShell(s.Distro);
        var until=DateTime.UtcNow.AddMinutes(EndRetryMinutes);
        bool noted=false;
        Action attempt=null;
        attempt=delegate {
            Task.Factory.StartNew(() => shell.Run(script,20000)).ContinueWith(task => witch.Dispatcher.BeginInvoke((Action)delegate {
                int code=task.Result;
                if(code==0) { if(noted) TransitNote(key,"");return; }   // píše se; výsledek přijde značkou handoff-
                if(DateTime.UtcNow>=until) {
                    handoffRequested.Remove(key);
                    try { File.Delete(SuccessorFile(key)); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                    string failed=T("WSL {0} minut neodpovídalo, předávka se nenapsala. Zkus Předat znovu.",EndRetryMinutes);
                    TransitFail(key,failed);Say(failed);return;
                }
                if(!noted) { noted=true;ContinueLog("wsl-neodpovida",key,"předávka se zatím nespustila, zkouším to dál"); }
                TransitNote(key,T("WSL neodpovídá, zkouším to dál"));
                After(5000,delegate {
                    SessionInfo now;
                    if(!handoffRequested.Contains(key)) return;   // mezitím uklizeno nebo navázáno jinak
                    // Mezitím dostala práci: předávku napíše, až kolo dokončí (EndSessions).
                    if(sessions.TryGetValue(key,out now) && now.State!="idle") { handoffRequested.Remove(key);transits.Remove(key);handoffWaiting.Add(key);return; }
                    attempt();
                });
            }));
        };
        attempt();
    }
    // Spustit na pozadí ve WSL a hned se vrátit. Složka id = už spuštěno: opakovaný pokus (odpověď se jen nevrátila) nespustí druhou předávku.
    internal static string HandoffScript(string id,string command) {
        string mark="/tmp/abyssa-predat-"+id;
        return "mkdir "+mark+" 2>/dev/null || { [ -d "+mark+" ]; exit; }; setsid -f bash -lc '"+command+"' || { rmdir "+mark+"; exit 9; }";
    }
    // Převzít (uživatel 9. 12. 2026: „session po přepnutí účtu zůstávají na účtu, kde vznikly – nepraktické“): nové okno na
    // zvoleném účtu pokračuje v KOPII celé konverzace (claude --resume --fork-session, connect.py takeover). Na rozdíl od
    // Navázat/Předat nic neshrnuje – nová session ví všechno, co stará. Stará session a její okno zůstanou, svitek ukáže „Předáno“.
    // account = složka účtu, na který převzít (pravidlo projektu u převzetí po limitu); null = účet zvolený v menu.
    void TakeOver(SessionInfo s,string account=null,bool auto=false) {
        if(!CanContinue(s)) { Say("Session nemá uloženou složku – pošli v ní další zprávu.");return; }
        if(InTransit(s.Key)) { Say(T("Session se už převádí."));return; }
        PrepareHandover(s);
        if(account==null) { var rescue=LimitRescue(s);if(rescue!=null) account=rescue.Folder; }
        TransitStart(s,"otevira",account??ChosenFolder());
        OpenClaude(s.Distro,s.Cwd,s.Folder,s.Key,null,true,true,null,account,auto);
    }
    string TakeOverTip(SessionInfo s) {
        var now=TakeOverTarget(s);
        return "Session běží na "+AccountNameOf(s.Account)+". Převzít otevře kopii celé konverzace na "+(now!=null?AccountName(now):"zvoleném účtu")+
               " a pokračuje se vším, co session ví; stará zůstane, jak je."+
               (s.Context>=ContextWarn?"\nKontext "+s.Context+" %: nový účet ho celý načte znovu – úspornější je Předat (jen předávka).":"");
    }
    // Slíbený nástupce: predani-<klíč>.txt v mostu trvá, dokud se nová session opravdu neotevře (značka handed-). Čekání
    // v paměti (handoffRequested) zmizí, když Abyssa spadne nebo ji Windows ukončí – hotová předávka pak zůstala ležet a nikdo
    // nenavázal (26. 12. 2026 dvakrát, quest:238). Po startu Abyssy se proto nedokončené předání zkusí ještě jednou.
    // Dvakrát tutéž práci neotevře: hlídá to connect.py claim_successor.
    const double SuccessorMinutes=30;   // starší předání už se samo neotvírá, mezitím ses mohl rozhodnout jinak
    bool handoffsResumed;
    string SuccessorFile(string key) { return Path.Combine(bridgeDir,"predani-"+key+".txt"); }
    void NoteSuccessorDue(string key) {
        try { File.WriteAllText(SuccessorFile(key),"ceka"); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void ResumeHandoffs() {
        foreach(string file in Directory.GetFiles(bridgeDir,"predani-*.txt")) {
            string key=Path.GetFileNameWithoutExtension(file).Substring("predani-".Length);SessionInfo info;
            bool known=sessions.TryGetValue(key,out info);
            string next=SuccessorStep(known,known && info.Handed,known?info.Handoff:"",(DateTime.UtcNow-File.GetLastWriteTimeUtc(file)).TotalMinutes,handoffsResumed);
            if(next=="smazat") try { File.Delete(file); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            if(next!="navazat") continue;
            handoffRequested.Add(key);   // hotovou předávku otevře smyčka v EndSessions, rozepsanou, až bude
            Say(T("Dokončuji předání, které se před restartem nestihlo otevřít."));
        }
        handoffsResumed=true;
    }
    // Co se slíbeným nástupcem: smazat (otevřel se, předávka selhala, session zmizela, je to staré), navazat (jen poprvé po startu), nic.
    // Samostatně kvůli testu (tests/tmux_start_check.py).
    internal static string SuccessorStep(bool known,bool handed,string handoff,double minutes,bool resumed) {
        if(!known || handed || handoff=="failed" || minutes>SuccessorMinutes) return "smazat";
        return !resumed && (handoff=="ready" || handoff=="writing")?"navazat":"";
    }
    void StartContinuation(SessionInfo s,string account=null,bool auto=false) {
        if(!CanContinue(s)) { Say(T("Session nemá uloženou složku – pošli v ní další zprávu."));return; }
        Transit running;
        if(transits.TryGetValue(s.Key,out running) && running.Stage=="otevira") return;   // nová session už startuje
        NoteSuccessorDue(s.Key);
        PrepareHandover(s);
        // Session na limitu naváže na účtu s rezervou, ne na tom vyčerpaném (Accounts.cs LimitRescue).
        if(account==null) { var rescue=LimitRescue(s);if(rescue!=null) account=rescue.Folder; }
        TransitStart(s,"otevira",account??ChosenFolder());
        OpenClaude(s.Distro,s.Cwd,s.Folder,s.Key,null,true,false,null,account,auto);
    }
    // Pravidla pro Clauda a nastavení navazování: soubory zakládá konektor (connect.py claude_rules / continue_settings)
    // při první zprávě Claudovi, výchozí obsah tam; Notepad, ať je upraví kdokoli bez programátora.
    void OpenBridgeSetting(string name) {
        string path=Path.Combine(Path.GetDirectoryName(bridgeDir),name);
        if(!File.Exists(path)) { Say("Soubor "+name+" založí konektor při první zprávě Claudovi – pošli nějakou a zkus znovu.");return; }
        try { Process.Start("notepad.exe","\""+path+"\""); } catch(System.ComponentModel.Win32Exception) {}
    }
    void OpenHandoffTexts() {
        string folder=Path.Combine(Path.GetDirectoryName(bridgeDir),"pokyny");
        try { Directory.CreateDirectory(folder);Process.Start("explorer.exe","\""+folder+"\""); }
        catch(IOException) {} catch(System.ComponentModel.Win32Exception) {}
    }
    // A little octopus with the bottle swims up and away from Abyssa when a new session opens (only if the picture exists).
    void SwimAway() {
        if(octopusArt==null || !witch.IsVisible || CalmMotion) return;
        var image=new Image { Source=octopusArt,Width=72,Height=72 };ArtScaling(image,octopusArt);
        var swimmer=Layer(image);swimmer.Width=swimmer.Height=72;
        swimmer.Left=witch.Left+Width*.5;swimmer.Top=witch.Top+Height*.5;swimmer.Show();
        var time=new Duration(TimeSpan.FromSeconds(2.4));
        var up=new System.Windows.Media.Animation.DoubleAnimation(swimmer.Top,swimmer.Top-260,time) {
            EasingFunction=new System.Windows.Media.Animation.SineEase { EasingMode=System.Windows.Media.Animation.EasingMode.EaseIn } };
        up.Completed+=delegate { swimmer.Close(); };
        swimmer.BeginAnimation(Window.TopProperty,up);
        swimmer.BeginAnimation(Window.LeftProperty,new System.Windows.Media.Animation.DoubleAnimation(swimmer.Left,swimmer.Left+120,time));
        image.BeginAnimation(UIElement.OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(1,0,time));
    }
}
