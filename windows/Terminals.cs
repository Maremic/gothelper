using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;

// Claude terminals as part of the work: every window where a Claude prompt was sent counts as a work window
// (so Abyssa does not curse you for looking at it), gets a thin frame in Abyssa's colours with the session name,
// and the scroll of the session she sits on is highlighted. "Nový Claude" opens a fresh session in a recent folder.
partial class Abyssa {
    readonly Dictionary<IntPtr,TerminalFrame> terminalFrames=new Dictionary<IntPtr,TerminalFrame>();
    readonly string recentFoldersPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","claude-slozky.txt");
    readonly string framesOffPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","ramecky-off");
    bool framesEnabled=true;
    // Frame size from the menu (tenký / střední / výrazný), remembered in ramecek-velikost.txt. Default: střední.
    static readonly string[] FrameSizeNames={"tenký","střední","výrazný"};
    readonly string frameSizePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","ramecek-velikost.txt");
    int frameSize=-1;
    int FrameSize {
        get {
            if(frameSize<0) {
                frameSize=1;
                try { if(File.Exists(frameSizePath)) { int i=Array.IndexOf(FrameSizeNames,File.ReadAllText(frameSizePath).Trim());if(i>=0) frameSize=i; } }
                catch(IOException) {} catch(UnauthorizedAccessException) {}
            }
            return frameSize;
        }
    }
    void SetFrameSize(int size) {
        frameSize=size;
        try { File.WriteAllText(frameSizePath,FrameSizeNames[size]); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        // Frames are rebuilt in the new size on the next frame.
        foreach(var frame in terminalFrames.Values) frame.Close();
        terminalFrames.Clear();
    }
    void FillFrameSizeMenu(Forms.ToolStripMenuItem menu) {
        menu.DropDownItems.Clear();
        for(int i=0;i<FrameSizeNames.Length;i++) {
            int size=i;
            var item=new Forms.ToolStripMenuItem(FrameSizeNames[i]) { Checked=FrameSize==i };
            item.Click+=delegate { SetFrameSize(size); };
            menu.DropDownItems.Add(item);
        }
    }
    BitmapSource cornerArt,cornerViolet;
    static SolidColorBrush Frozen(Color color) { var brush=new SolidColorBrush(color);brush.Freeze();return brush; }
    double nextFrames;

    // Called from PollBridge: windows of Claude sessions are always work windows.
    void EnsureTerminalWork() {
        foreach(var pair in sessionHosts) if(sessions.ContainsKey(pair.Key) && IsWindow(pair.Value) && !work.ContainsKey(pair.Value)) work[pair.Value]=Owner(pair.Value);
    }
    // Work windows (window + program) survive a restart of Abyssa, like the Claude windows.
    readonly string workPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pracovni-okna.txt");
    string workSaved;
    int LoadWork() {
        try {
            foreach(string line in File.ReadAllLines(workPath)) {
                string[] parts=line.Split('\t');
                long handle;uint pid;
                if(parts.Length!=2 || !long.TryParse(parts[0],out handle) || !uint.TryParse(parts[1],out pid)) continue;
                var h=new IntPtr(handle);
                if(IsWindow(h) && Owner(h)==pid && !work.ContainsKey(h)) work.Add(h,pid);
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        workSaved=null;
        return work.Count;
    }
    void SaveWork() {
        string text=string.Join("\n",work.Select(p => p.Key.ToInt64()+"\t"+p.Value));
        if(text==workSaved) return;
        workSaved=text;
        try { File.WriteAllText(workPath,text); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    // Claude Code puts the session name into the terminal title ("✳ Pokračování podle předávky"); Windows Terminal shows
    // the title of the active tab as the window title. Every 3 s: a session without a window gets the one Abyssa opened
    // for it (WindowSpread.cs ClaimFreshTerminal), and every session whose name exactly one terminal window shows now
    // belongs to that window – also when it had another one (uživatel 4. 12. 2026: „Ukázat“ opened a window with
    // a different session, because the window used to be taken from whatever was in front when a prompt arrived).
    // A session in a tab that is not active keeps its window: its name is not on screen, so nothing proves otherwise.
    double nextTitleSearch;
    void FindHostsByTitle() {
        if(Now<nextTitleSearch) return;
        nextTitleSearch=Now+3;
        foreach(var s in sessions.Values.Where(s => !sessionHosts.ContainsKey(s.Key)).ToList()) {
            IntPtr fresh=ClaimFreshTerminal(s.Key);
            if(fresh!=IntPtr.Zero) sessionHosts[s.Key]=fresh;
        }
        if(!sessions.Values.Any(s => NameOf(s).Length>=6)) return;
        var shownIn=new Dictionary<string,List<IntPtr>>();
        EnumWindows(delegate(IntPtr h,IntPtr data) {
            if(!IsWindowVisible(h) || Owner(h)==ownPid) return true;
            var s=SessionShownIn(WindowTitle(h));
            if(s!=null) { List<IntPtr> list;if(!shownIn.TryGetValue(s.Key,out list)) shownIn[s.Key]=list=new List<IntPtr>();list.Add(h); }
            return true;
        },IntPtr.Zero);
        foreach(var pair in shownIn) {
            IntPtr host;
            if(pair.Value.Count!=1 || (sessionHosts.TryGetValue(pair.Key,out host) && host==pair.Value[0])) continue;
            var h=pair.Value[0];
            // A session without a window takes any window showing its name (as before); moving a session that already
            // has one needs a terminal, so a browser tab or a document with the same words cannot steal it.
            if(Eligible(h) && (!sessionHosts.ContainsKey(pair.Key) || IsTerminalExe(ExeOf(h)))) sessionHosts[pair.Key]=h;
        }
    }
    static string WindowTitle(IntPtr h) { var text=new System.Text.StringBuilder(512);GetWindowText(h,text,text.Capacity);return text.ToString(); }
    // Name of the session as Claude Code shows it in the title (first 30 characters are enough and survive shortening).
    static string NameOf(SessionInfo s) { string t=(s.Title??"").Trim();return t.Length>30?t.Substring(0,30):t; }
    // The session whose name a window title shows, or null. Short names (under 6 characters) prove nothing; when one name
    // is the start of another, the longer one wins; two sessions with the same name = nobody (can't tell them apart).
    SessionInfo SessionShownIn(string windowTitle) {
        if(string.IsNullOrEmpty(windowTitle)) return null;
        var hits=sessions.Values.Where(s => NameOf(s).Length>=6 && windowTitle.IndexOf(NameOf(s),StringComparison.CurrentCultureIgnoreCase)>=0)
            .OrderByDescending(s => NameOf(s).Length).Take(2).ToList();
        if(hits.Count==0) return null;
        if(hits.Count==2 && NameOf(hits[0]).Length==NameOf(hits[1]).Length) return null;
        return hits[0];
    }
    // Recent folders for "Nový Claude" (distribution and path per line, newest first, at most 8).
    void RememberFolder(string distro,string cwd) {
        if(string.IsNullOrEmpty(distro) || string.IsNullOrEmpty(cwd)) return;
        string line=distro+"\t"+cwd;
        var lines=RecentFolders();
        if(lines.Count>0 && lines[0]==line) return;
        lines.Remove(line);lines.Insert(0,line);
        try { File.WriteAllLines(recentFoldersPath,lines.Take(8)); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    List<string> RecentFolders() {
        try { return File.ReadAllLines(recentFoldersPath).Where(l => l.Contains("\t")).ToList(); }
        catch(IOException) { return new List<string>(); } catch(UnauthorizedAccessException) { return new List<string>(); }
    }
    void FillNewClaudeMenu(Forms.ToolStripMenuItem menu) {
        menu.DropDownItems.Clear();
        // Folders of sessions running right now come first, then the remembered ones.
        var lines=sessions.Values.Where(i => !string.IsNullOrEmpty(i.Distro) && !string.IsNullOrEmpty(i.Cwd)).Select(i => i.Distro+"\t"+i.Cwd)
            .Concat(RecentFolders()).Distinct().Take(10).ToList();
        foreach(string line in lines) {
            string[] parts=line.Split('\t');
            string distro=parts[0],cwd=parts[1];
            menu.DropDownItems.Add(cwd,null,delegate { LaunchFromMenu(distro,cwd); });
        }
        if(menu.DropDownItems.Count>0) menu.DropDownItems.Add(new Forms.ToolStripSeparator());
        if(!bridgeEnabled) menu.DropDownItems.Add("První nastavení a připojení…",null,delegate { OpenSetup(); });   // jinak je v Nastavení
        menu.DropDownItems.Add("Vybrat nebo založit složku…",null,delegate { ChooseClaudeFolder(lines); });
        FillAccountMenu(menu);
    }
    // Standard Windows folder dialog (with "Make New Folder"); a WSL folder (\\wsl.localhost\<distribution>\...) or
    // a Windows folder (C:\... → /mnt/c/...) both work.
    void ChooseClaudeFolder(List<string> known) {
        string distro=known.Count>0?known[0].Split('\t')[0]:"";
        string start=known.Count>0?@"\\wsl.localhost\"+distro+known[0].Split('\t')[1].Replace('/','\\'):@"\\wsl.localhost\";
        string preferred=ReadSetting(SetupFile("claude-wsl"));
        if(ClaudeDiscovery.ValidName(preferred) && preferred!=distro) {
            distro=preferred;start=@"\\wsl.localhost\"+distro+@"\";
        }
        using(var dialog=new Forms.FolderBrowserDialog { Description="Složka pro nového Clauda (tlačítkem níž jde i založit novou)",
                ShowNewFolderButton=true,SelectedPath=start }) {
            if(dialog.ShowDialog()!=Forms.DialogResult.OK) return;
            string chosen=dialog.SelectedPath,cwd;
            var wsl=System.Text.RegularExpressions.Regex.Match(chosen,@"^\\\\wsl(?:\.localhost|\$)\\([^\\]+)(.*)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if(wsl.Success) { distro=wsl.Groups[1].Value;cwd=wsl.Groups[2].Value.Replace('\\','/');if(cwd.Length==0) cwd="/"; }
            else if(chosen.Length>=2 && chosen[1]==':') cwd="/mnt/"+char.ToLowerInvariant(chosen[0])+chosen.Substring(2).Replace('\\','/');
            else { Say("Tuhle složku neumím otevřít.");return; }
            cwd=cwd.TrimEnd('/');if(cwd.Length==0) cwd="/";
            LaunchFromMenu(distro,cwd);
        }
    }
    void ClaudeSetupProblem(string message) {
        if(MessageBox.Show(T(message)+"\n\n"+T("Otevřít první nastavení a připojení?"),"Abyssa · "+T("Nový Claude"),
                MessageBoxButton.YesNo,MessageBoxImage.Information)==MessageBoxResult.Yes) OpenSetup();
    }

    // Jen ručně otevřené nové okno. Předání a workery mají vlastní životní cyklus.
    void LaunchFromMenu(string distro,string cwd) {
        bool standalone=!bridgeEnabled;
        if(standalone) {
            var answer=MessageBox.Show(T("Konektor je vypnutý. Otevřít nastavení? Volba Ne spustí Clauda bez pultu."),
                "Abyssa · Nový Claude",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
            if(answer==MessageBoxResult.Yes) OpenSetup();
            if(answer!=MessageBoxResult.No) return;
        }
        string environment=ReadSetting(SetupFile("claude-prostredi"));
        if((environment=="1" || environment=="2") && MessageBox.Show(
            (environment=="1"?"V Dockeru spusť claude uvnitř kontejneru.":"Ve Windows spusť claude přes PowerShell.")+
            " Tato volba otevírá přímo WSL. Pokračovat do WSL?","Abyssa · Nový Claude",
            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        if((distro.Length>0 && !SafeArg(distro,@"\A[A-Za-z0-9._-]+\z")) ||
           !SafeArg(cwd,"\\A/[^\\x00-\\x1f\\\\\"';&|`$]*\\z")) {
            ClaudeSetupProblem("Cestu neumím bezpečně předat terminálu. Otevři projekt ručně.");return;
        }
        var ui=Application.Current.Dispatcher;
        Say("Ověřuji složku a příkaz claude ve WSL…");
        System.Threading.ThreadPool.QueueUserWorkItem(delegate {
            string problem=null;
            try {
                string args=(distro.Length==0?"":"-d "+distro+" ")+"--cd \""+cwd+"\" -- bash -lc \"command -v claude >/dev/null || exit 42; printenv WSL_DISTRO_NAME\"";
                using(var p=Process.Start(new ProcessStartInfo("wsl.exe",args) {
                    CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true })) {
                    p.BeginErrorReadLine();
                    var output=p.StandardOutput.ReadToEndAsync();
                    if(!p.WaitForExit(15000)) {
                        try { p.Kill(); } catch(InvalidOperationException) {}
                        problem="WSL do 15 sekund neodpovědělo. Ověř distribuci pomocí wsl -l -v.";
                    } else if(p.ExitCode==42) problem="Bash ve WSL nenašel claude. Ověř PATH pro bash -lc. Pokud běží jen v Dockeru, otevři ho v kontejneru.";
                    else if(p.ExitCode!=0 || !output.Wait(1000)) problem="WSL neotevřelo "+cwd+". Zkontroluj distribuci a cestu ve složkách Linuxu v Průzkumníku.";
                    else if(distro.Length==0) {
                        distro=output.Result.Trim().Split('\n').Last().Trim();
                        if(!SafeArg(distro,@"\A[A-Za-z0-9._-]+\z")) problem="Neznám výchozí distribuci. Vyber projekt přímo přes Linux v Průzkumníku.";
                    }
                }
            } catch(Exception ex) { problem="Kontrola WSL selhala. "+ex.Message; }
            ui.BeginInvoke(new Action(delegate {
                if(problem!=null) { ClaudeSetupProblem(problem);return; }
                if(!standalone && !bridgeEnabled) return;
                RememberFolder(distro,cwd);
                OpenClaude(distro,cwd,Path.GetFileName(cwd.TrimEnd('/')),null);
            }));
        });
    }

    // New Windows Terminal window running claude (with a first prompt built by connect.py, or empty for a fresh session).
    // begin = zadání z pultu (PultRoute.cs, begin-<id>.txt v mostu): nová session ho dostane jako první zprávu.
    // spread=false: okno umístí někdo jiný (Rozmístit rozložení).
    // takeover: místo navázání se shrnutím převezme celou konverzaci session key na zvoleném účtu (connect.py takeover).
    // restore = klíč session z obnova.json (Restore.cs): `connect.py obnovit` ji vrátí přes claude --resume (nebo z předávky).
    // auto = session se otevírá sama (navázání, předávka, převzetí po limitu), ne tvým klikem: nesmí si vzít klávesnici.
    void OpenClaude(string distro,string cwd,string folder,string key,string begin=null,bool spread=true,bool takeover=false,string restore=null,string account=null,bool auto=false) {
        if(!SafeArg(distro,"^[A-Za-z0-9._-]+$") || !SafeArg(cwd,"^/[^\"';&|`$]*$") || (key!=null && !SafeArg(key,"^[0-9a-f]{1,64}$"))
           || (begin!=null && !SafeArg(begin,"^[0-9a-f]{6,32}$")) || (restore!=null && !SafeArg(restore,"^[0-9a-f]{32}$"))) {
            TransitFail(key,T("Tuhle složku neumím otevřít."));
            Say("Tuhle složku neumím otevřít.");return;
        }
        string title=System.Text.RegularExpressions.Regex.Replace(folder??"","[^A-Za-z0-9._ -]","");
        bool tmux=spread && NewSessionsInTmux;
        // Prázdná session ve vestavěném terminálu jde taky přes konektor (begin 000000 = bez zadání): ten pohlídá dialog
        // „Trust this folder?“ a ukáže ho v pultu, jinak by session neviditelně stála (quest:259). V okně je dialog vidět.
        // Účet zvolený v nabídce (Accounts.cs): jiná složka nastavení = jiný přihlášený účet, paměť a session sdílené.
        // account = výslovně vybraný u úkolu; nová session bez volby jde na účet projektu (AutoAccount), navázání a obnova na zvolený.
        var picked=string.IsNullOrEmpty(account)?null:ReadAccounts().FirstOrDefault(a => a.Folder==account);
        string command=(picked!=null?AccountPrefix(picked):key==null && restore==null?AccountPrefix(AutoAccount(cwd)):AccountPrefix())+(restore!=null?"python3 ~/.gothelper/connect.py obnovit "+restore:
            begin!=null?"python3 ~/.gothelper/connect.py begin "+begin:key==null?(tmux && bridgeEnabled?"python3 ~/.gothelper/connect.py begin 000000":"claude"):"python3 ~/.gothelper/connect.py "+(takeover?"takeover ":"start ")+key);
        // Obnovené session si stůl nebere (byla by jich řada a přeskakovaly by) – zůstanou na svitcích.
        if(tmux) {
            OpenClaudeInTmux(distro,cwd,title,command,restore==null,key,auto,opened => {
                if(!opened) OpenClaudeWindow(distro,cwd,title,command,key,spread,restore,auto);
                else if(key!=null) SwimAway();
            });
            return;
        }
        OpenClaudeWindow(distro,cwd,title,command,key,spread,restore,auto);
    }
    void OpenClaudeWindow(string distro,string cwd,string title,string command,string key,bool spread,string restore,bool auto) {
        IntPtr back=auto?GetForegroundWindow():IntPtr.Zero;   // kde právě pracuješ; Windows dají nové okno samy dopředu
        try {
            // Own window per session: Abyssa remembers it at the first prompt, so the scroll and frame find exactly this session.
            Process.Start(new ProcessStartInfo("wt.exe","-w new nt --title \"Claude · "+title+"\" wsl.exe -d "+distro+" --cd \""+cwd+
                "\" -- bash -lc \""+command+"\"") { UseShellExecute=true });
            WatchNewTerminal(spread,back:back);
            TransitLoose(key);
            if(restore==null) Say(key==null?"Otevírám nového Clauda.":"Otevírám novou session ve Windows Terminalu.");
            if(key!=null) SwimAway();
        } catch(System.ComponentModel.Win32Exception ex) { TransitFail(key,T("Nepodařilo se otevřít Windows Terminal: {0}",ex.Message));ClaudeSetupProblem("Nepodařilo se otevřít Windows Terminal (wt.exe). "+ex.Message); }
    }
    // Vestavěný terminál K4 – Odklopit: tutéž session z tmuxu Abyssy otevře i v samostatném okně Windows Terminalu
    // (třeba na druhý monitor). Obě místa jsou živě zároveň – tmux k jedné session pustí víc „klientů“, co napíšeš
    // v jednom, vidíš v druhém. Zavřením okna session neskončí (běží dál v tmuxu a na stole).
    // Okno si session nepřivlastní (connect.py u session v tmuxu okno nezapisuje), takže ho velín neskládá ani nepřesouvá.
    bool CanDetach(SessionInfo s) {
        return SafeArg(s.TmuxPane,"^%[0-9]+$") && SafeArg(s.Distro,"^[A-Za-z0-9._-]+$");
    }
    void DetachToWindow(SessionInfo s) {
        if(OpenDetached(s)) Say("Odklápím session do okna Windows Terminalu – na stole zůstává taky.");
    }
    // Jen otevře okno, bez hlášky (Odklopit všechny, TerminalMode.cs). false = nejde.
    bool OpenDetached(SessionInfo s) {
        if(!CanDetach(s)) return false;
        string title=System.Text.RegularExpressions.Regex.Replace(s.Title.Length>0?s.Title:s.Folder,"[^\\p{L}0-9._ -]","");
        try {
            // attach -t %12 = připoj se k session, ve které je ten panel (a ukaž jeho okno); -u = UTF-8 i bez LANG.
            Process.Start(new ProcessStartInfo("wt.exe","-w new nt --title \"Claude · "+title+"\" wsl.exe -d "+s.Distro+
                " -e tmux -u -L abyssa attach -t "+s.TmuxPane) { UseShellExecute=true });
            return true;
        } catch(System.ComponentModel.Win32Exception ex) { Say("Nepodařilo se otevřít Windows Terminal: "+ex.Message);return false; }
    }
    // Vestavěný terminál K3 (plán docs/plan-vestaveny-terminal.md): při velin.txt „nove-session = tmux“ se nová session
    // (Nový Claude, Navázat, Převzít, nový úkol z pultu) nespustí v novém okně Windows Terminalu, ale na pozadí v tmuxu
    // Abyssy (vlastní server -L abyssa, uživatelova běžného tmuxu se netýká) – a pult ji sám vytáhne na stůl, jakmile
    // se ozve první zprávou (connect.py zapíše její panel, Sessions.cs DeskPullNew). tmux drží session naživu i bez okna.
    // Jen když ji je kde ukázat: velín s vestavěným terminálem na stole (stul-terminal = vestaveny); jinak by session
    // běžela neviditelně, a tak se otevře postaru okno. Rozmístit rozložení (spread=false) chce okna, tmux nebere.
    // Rozhoduje nastavení, ne to, jestli je pult zrovna otevřený: zavřený nebo složený pult (třeba hned po přeinstalaci)
    // dřív potichu pouštěl okna na plochu. Session teď počká na svitku a na stole je, jakmile pult otevřeš.
    // Vrací false = nejde, volající otevře okno.
    // Session spuštěná v tmuxu, která se ještě neozvala: kdy se spustila, po které session navazuje (null = nová),
    // jestli sama, a co v tu chvíli leželo na stole.
    sealed class DeskPending { public double Started; public string From,Desk; public bool Auto; }
    readonly Dictionary<string,DeskPending> deskPending=new Dictionary<string,DeskPending>();   // klíč = panel tmuxu (%12)
    // Výchozí je tmux (uživatel 15. 12. 2026: „default bych dal tmux“); okno Windows Terminalu zůstává jako volba nove-session = okno.
    bool NewSessionsInTmux {
        get { return SessionGoesToTmux(VelinOn,VelinSetting("nove-session","tmux"),VelinSetting("stul-terminal","okno"),
            ColumnsFit(VelinSetting("sloupce","ano"),SystemParameters.WorkArea.Width,VelinNumber("svitky",340),VelinNumber("panely",380))); }
    }
    // Samostatně kvůli testu (tests/stul_shoda_check.py).
    internal static bool SessionGoesToTmux(bool velin,string newSession,string deskTerminal,bool columnsFit) {
        return velin && newSession=="tmux" && deskTerminal=="vestaveny" && columnsFit;
    }
    // done(false) = nejde, volající otevře okno. Všechno, co čeká na WSL, běží mimo vlákno okna: 26. 12. 2026 WSL došla paměť,
    // wsl.exe neodpovídal, Abyssa na něj čekala bez limitu, zamrzla a Windows ji ukončily i s rozdělaným předáním (quest:238).
    void OpenClaudeInTmux(string distro,string cwd,string title,string command,bool pull,string from,bool auto,Action<bool> done) {
        // Jméno session v tmuxu: složka + čas + pořadí (stejná složka dvakrát = dvě session); tečka a dvojtečka v tmuxu oddělují
        // okno a panel. Musí být jedinečné: podle něj další pokus pozná, že session už běží (TmuxStartScript).
        string name=System.Text.RegularExpressions.Regex.Replace(title,"[^A-Za-z0-9_-]","-").Trim('-');
        name=(name.Length>0?name.Substring(0,Math.Min(name.Length,30)):"claude")+"-"+DateTime.Now.ToString("HHmmss")+"-"+(++tmuxStarts);
        string conf=WslPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"terminal","abyssa-tmux.conf"));
        if(!SafeArg(conf,"^/[^\"';&|`$]*$")) { done(false);return; }
        string script=TmuxStartScript("abyssa",conf,name,cwd,command);
        // Stálé spojení do WSL (TmuxEnd.cs): nové wsl.exe se při plné paměti nespustí, už otevřené jede dál.
        var shell=EndShell(distro);
        double clicked=Now;string desk=deskKey;   // co leželo na stole při kliknutí, ne až WSL odpoví
        var ui=Application.Current.Dispatcher;
        // Jedna po druhé: při obnově jich přijde řada najednou a server tmuxu má založit jen první.
        // Nástupce předané session se zkouší dál, dokud WSL mlčí, nejdéle 10 minut (quest:273): záložní okno by bez WSL taky nešlo.
        // Mezi pokusy se fronta uvolní, ať na něj nečekají ostatní. Dva Claudy to neotevře: jméno v tmuxu je pořád stejné.
        int tries=0;var until=DateTime.UtcNow.AddMinutes(EndRetryMinutes);
        Action attempt=null;
        attempt=() => tmuxQueue=tmuxQueue.ContinueWith(before => {
            string error;int code;string pane=StartInTmux(shell,script,12000,out code,out error);
            ui.BeginInvoke(new Action(delegate {
                SessionInfo old;
                if(pane==null && StartTryAgain(from!=null,code,++tries,DateTime.UtcNow<until)) {
                    if(from!=null && code==-1) {
                        if(tries==1) ContinueLog("wsl-neodpovida",from,"nová session se zatím neotevřela, zkouším to dál");
                        TransitNote(from,T("WSL neodpovídá, zkouším to dál"));
                    }
                    After(code==-1 && from!=null?5000:2000,delegate {
                        // Mezitím navázal někdo jiný (značka handed-): druhá session by dělala totéž.
                        if(from!=null && sessions.TryGetValue(from,out old) && old.Handed) { done(true);return; }
                        attempt();
                    });
                    return;
                }
                if(pane==null && from!=null && code==-1) {
                    string failed=T("WSL {0} minut neodpovídalo, nová session se neotevřela. Zkus to znovu.",EndRetryMinutes);
                    TransitFail(from,failed);Say(failed);return;
                }
                if(pane==null) { Say("Session v tmuxu se nespustila"+(error.Length>0?": "+error:"")+" – otevírám okno.");done(false);return; }
                TransitPane(from,pane);
                if(pull) {
                    deskPending[pane]=new DeskPending { Started=clicked,From=from,Desk=desk,Auto=auto };
                    Say(DeskAvailable?"Spouštím session ve vestavěném terminálu – na stole se ukáže, jakmile se ozve.":
                        "Spouštím session ve vestavěném terminálu – uvidíš ji na stole, až otevřeš pult.");
                }
                done(true);
            }));
        },System.Threading.CancellationToken.None,System.Threading.Tasks.TaskContinuationOptions.None,System.Threading.Tasks.TaskScheduler.Default);
        attempt();
    }
    // Zkusit spuštění ještě jednou? Každá session třikrát; nástupce (successor) i dál, dokud WSL neodpovídá (kód -1) a je čas.
    internal static bool StartTryAgain(bool successor,int code,int tries,bool time) { return tries<3 || successor && code==-1 && time; }
    int tmuxStarts;
    System.Threading.Tasks.Task tmuxQueue=System.Threading.Tasks.Task.FromResult(0);
    // -d = na pozadí (bez okna), -P -F = vypiš panel, ve kterém Claude běží; bash -lc = PATH a účet jako v okně.
    // Za || : první pokus mohl session založit, jen se odpověď nevrátila včas. Totéž jméno tmux podruhé nezaloží
    // a skript vypíše panel té, která už běží – opakování tak nikdy neotevře dva Claudy.
    internal static string TmuxStartScript(string server,string conf,string name,string cwd,string command) {
        return "tmux -u -L "+server+" -f '"+conf+"' new-session -d -P -F '#{pane_id}' -s '"+name+"' -c '"+cwd+"' \"bash -lc '"+command+
            "'\" || tmux -L "+server+" list-panes -t '="+name+":' -F '#{pane_id}'";
    }
    // Jeden pokus: vrátí panel tmuxu (%12), nebo null; code -1 = WSL neodpovědělo, jinak tmux odmítl (error = proč).
    // Nikdy nevolat z vlákna okna. Samostatně kvůli testu (tests/tmux_start_check.py).
    internal static string StartInTmux(WslShell shell,string script,int ms,out int code,out string error) {
        string text;
        code=shell.Run(script,ms,true,out text);
        error=code==-1?T("WSL neodpovídá"):text;
        // U opakovaného pokusu je před panelem ještě hláška tmuxu „duplicate session“, proto poslední řádek.
        string pane=text.Split('\n').Last().Trim();
        if(code!=0 || !SafeArg(pane,"^%[0-9]+$")) return null;
        error="";return pane;
    }
    // Volá Sessions.cs u každé session: ta, kterou pult právě spustil v tmuxu (OpenClaudeInTmux), přijde sama na stůl.
    // Čeká se nejdéle 3 minuty (pak už session žije svým životem a na stůl ji dá klik na svitek).
    // Nepřebije ale session, která na stole leží s přednostkou (uživatel 15. 12. 2026: „navázalo, ale vyhraje pak nad oknem,
    // co mělo prio“): když stůl ukazuje session, která v pultu na tebe čeká (má řádek – otázka, povolení), nebo ve které
    // právě píšeš, nová session zůstane jen na svitku a postava řekne, že je připravená. Na stůl ji dá klik na svitek.
    // Do 22. 12. 2026 se hlídala jen ta čekající; do pracující session šlo psát a nová ji stejně vyměnila i s klávesnicí.
    void DeskPullNew(string key,SessionInfo info) {
        if(deskPending.Count==0) return;
        foreach(var old in deskPending.Where(p => Now-p.Value.Started>180).Select(p => p.Key).ToList()) deskPending.Remove(old);
        if(!DeskAvailable) return;   // pult je zavřený: počkat, až bude stůl (do 3 minut, pak klik na svitek)
        DeskPending start;
        if(info.TmuxPane.Length==0 || !deskPending.TryGetValue(info.TmuxPane,out start)) return;
        deskPending.Remove(info.TmuxPane);
        bool empty=deskKey==null || deskKey==key || !sessions.ContainsKey(deskKey);
        bool waits=!empty && deskWaiting.Contains(deskKey);
        // Rozepsaný text v poli pultu (odpověď, Nový úkol) je taky rozdělaná práce.
        var field=pult.IsActive?System.Windows.Input.Keyboard.FocusedElement as TextBox:null;
        // Otevřel-li jsi ji sám, počítá se jen to, co děláš od té chvíle (kliknutí na Navázat hned po psaní není „pracuje jinde“).
        bool busy=(field!=null && field.Text.Trim().Length>0) || DeskBusy(start.Auto?DeskCalm:Math.Min(DeskCalm,Now-start.Started));
        if(!NewSessionTakesDesk(empty,waits,busy,start.From!=null && start.From==deskKey,!start.Auto && start.Desk==deskKey)) {
            Say("Nová session ve vestavěném terminálu je připravená – na stůl ji dá klik na její svitek.");
            return;
        }
        DeskTake(key,!start.Auto && pult.IsActive && field==null);
    }
    // Smí nová session na stůl? Prázdný stůl ano. Obsazený jen, když tam nic nečeká a nikdo nepracuje, a to nástupce místo
    // své předchůdkyně (successor), nebo session, kterou sis otevřel a od té doby stůl nepřepnul (asked). Samostatně kvůli testu.
    internal static bool NewSessionTakesDesk(bool empty,bool waits,bool busy,bool successor,bool asked) {
        return empty || (!waits && !busy && (successor || asked));
    }
    // Session na stole právě předala práci a nástupce se ještě neozval.
    bool DeskAwaitsSuccessor() { return deskPending.Values.Any(p => p.From!=null && p.From==deskKey && Now-p.Started<=180); }
    void SetFrames(bool on) {
        framesEnabled=on;
        try { if(on) File.Delete(framesOffPath);else File.WriteAllText(framesOffPath,"1"); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    string SessionOfWindow(IntPtr h) {
        foreach(var pair in sessionHosts) if(pair.Value==h && sessions.ContainsKey(pair.Key)) return pair.Key;
        return null;
    }
    // Every ~50 ms: a frame hugging each visible Claude terminal, just above it in the z-order, clicks pass through.
    int restacks;double restackMs;   // measurement only (mereni.txt)
    void UpdateTerminalFrames() {
        if(Now<nextFrames) return;
        nextFrames=Now+.05;
        var alive=new HashSet<IntPtr>();
        if(framesEnabled && bridgeEnabled && !editing && !sessionLocked)
            // Several sessions in one window (terminal tabs): one frame, the most urgent session named, "+N" for the rest.
            foreach(var group in sessionHosts.Where(p => sessions.ContainsKey(p.Key) && IsWindow(p.Value)).GroupBy(p => p.Value)) {
                var shown=group.Select(p => sessions[p.Key]).OrderBy(i => StateOrder(i.State)).ToList();
                alive.Add(group.Key);PaintTerminalFrame(group.Key,shown[0],shown.Count-1);
            }
        foreach(IntPtr h in terminalFrames.Keys.ToList()) if(!alive.Contains(h)) { terminalFrames[h].Close();terminalFrames.Remove(h); }
    }
    // The frame is made of small click-through windows along the edges (plus the name tab and optional corners),
    // not one transparent window over the whole terminal: Windows then only redraws a few thousand pixels.
    sealed class TerminalFrame {
        // Band width (line + glow), solid line, name tab height and font, drawn corner – per size tenký / střední / výrazný.
        internal readonly double Line,Core,Tab,Font,Corner;
        internal TerminalFrame(int size) {
            Line=new[]{5.0,10,15}[size];Core=new[]{2.0,4,6}[size];Tab=new[]{20.0,26,32}[size];Font=new[]{11.0,13.5,16}[size];Corner=new[]{56.0,110,160}[size];
        }
        internal readonly Window[] Edges=new Window[4];   // top, bottom, left, right
        internal readonly Border[] Cores=new Border[4],Glows=new Border[4];
        internal Window TabWindow;
        internal Border Badge;
        internal TextBlock Label;
        internal Plaque Plaque;    // plaketa místo štítku, když okno leží na stole velínu (VelinPlaque.cs)
        internal bool OnDesk;
        internal readonly List<Window> Corners=new List<Window>();
        internal Bounds LastBox;
        internal double NextCheck,HerLeft,HerTop;
        internal List<IntPtr> Handles;
        internal IEnumerable<Window> All { get { return Edges.Concat(new[]{TabWindow}).Concat(Corners); } }
        internal void Close() { foreach(var w in All) w.Close(); }
        internal void Hide() { foreach(var w in All) if(w.IsVisible) w.Hide(); }
    }
    Window ClickThrough(UIElement art) {
        var w=Layer(art);w.Topmost=false;
        var handle=new WindowInteropHelper(w).EnsureHandle();
        WriteStyle(handle,-20,ReadStyle(handle,-20)|0x20|0x80|0x08000000);
        return w;
    }
    TerminalFrame CreateTerminalFrame() {
        var f=new TerminalFrame(FrameSize);
        for(int i=0;i<4;i++) {
            // Inner 2 px line in Abyssa's colour, outer soft band in the state colour (instead of a costly blur effect).
            bool horizontal=i<2;
            f.Glows[i]=new Border { Opacity=.35 };
            f.Cores[i]=new Border { Width=horizontal?double.NaN:f.Core,Height=horizontal?f.Core:double.NaN,
                HorizontalAlignment=i==2?HorizontalAlignment.Left:i==3?HorizontalAlignment.Right:HorizontalAlignment.Stretch,
                VerticalAlignment=i==0?VerticalAlignment.Top:i==1?VerticalAlignment.Bottom:VerticalAlignment.Stretch };
            var grid=new Grid { IsHitTestVisible=false };grid.Children.Add(f.Glows[i]);grid.Children.Add(f.Cores[i]);
            f.Edges[i]=ClickThrough(grid);
        }
        f.Label=new TextBlock { FontSize=f.Font,FontWeight=FontWeights.SemiBold,Foreground=Brushes.Honeydew,TextTrimming=TextTrimming.CharacterEllipsis };
        f.Badge=new Border { HorizontalAlignment=HorizontalAlignment.Left,Height=f.Tab,MaxWidth=320,Padding=new Thickness(8,2,9,1),
            CornerRadius=new CornerRadius(6,6,0,0),Opacity=.88,Child=f.Label,IsHitTestVisible=false };
        f.TabWindow=ClickThrough(f.Badge);f.TabWindow.SizeToContent=SizeToContent.Width;f.TabWindow.Width=double.NaN;f.TabWindow.Height=f.Tab;
        // Optional drawn tentacle hugging each corner (terminal-corner.png = top-left; the others are mirrored).
        if(cornerArt!=null) for(int i=0;i<4;i++) {
            var corner=new Image { Source=cornerArt,Width=f.Corner,Height=f.Corner,Opacity=.9,IsHitTestVisible=false,
                RenderTransformOrigin=new Point(.5,.5),RenderTransform=new ScaleTransform(i%2==1?-1:1,i>1?-1:1) };
            ArtScaling(corner,cornerArt);
            var w=ClickThrough(corner);w.Width=w.Height=f.Corner;f.Corners.Add(w);
        }
        return f;
    }
    bool FramePiece(IntPtr target,IntPtr handle) {
        TerminalFrame frame;
        return terminalFrames.TryGetValue(target,out frame) && frame.Handles!=null && frame.Handles.Contains(handle);
    }
    static void PlaceExact(Window w,double x,double y,double width,double height) {
        if(!double.IsNaN(width) && w.Width!=width) w.Width=width;
        if(!double.IsNaN(height) && w.Height!=height) w.Height=height;
        if(!w.IsVisible || w.Left!=x || w.Top!=y) Place(w,x,y);
    }
    void PaintTerminalFrame(IntPtr target,SessionInfo info,int more) {
        TerminalFrame frame;
        terminalFrames.TryGetValue(target,out frame);
        Bounds box;
        if(!IsWindowVisible(target) || IsIconic(target) || !VisibleFrame(target,out box) || box.Right<=box.Left || box.Bottom<=box.Top) {
            if(frame!=null) frame.Hide();
            return;
        }
        if(frame==null) terminalFrames.Add(target,frame=CreateTerminalFrame());
        // Abyssa's dark green (plum in the violet palette); the state colour of the scroll glows around it.
        var main=Tone("ramecek-terminalu");
        var glow=StateTone(info);
        for(int i=0;i<4;i++) {
            if(frame.Cores[i].Background!=main) frame.Cores[i].Background=main;
            if(frame.Glows[i].Background!=glow) frame.Glows[i].Background=glow;
        }
        if(frame.Badge.Background!=main) frame.Badge.Background=main;
        // The drawn corner tentacles follow the palette too (they stayed green when Abyssa was violet).
        if(frame.Corners.Count>0) {
            if(violetVisit && cornerViolet==null) cornerViolet=Violet(cornerArt);
            var art=violetVisit?cornerViolet:cornerArt;
            foreach(var w in frame.Corners) { var img=(Image)w.Content;if(img.Source!=art) img.Source=art; }
        }
        string state=StateWords(info);
        string text=SkinValue("znak","🐙")+" "+ScrollLabel(info)+" · "+state+" · 📁 "+SessionWhere(info)+(more>0?"  +"+more:"");
        if(frame.Label.Text!=text) frame.Label.Text=text;
        // Na stole velínu plaketa nad rámem místo štítku (VelinPlaque.cs); vyměňuje se jen obsah okénka.
        bool onDesk=PlaqueFor(target);
        if(onDesk && (frame.Plaque==null || frame.Plaque.Root.Height!=velinPlaqueHeight)) { frame.Plaque=BuildPlaque(velinPlaqueHeight);frame.OnDesk=false; }
        if(onDesk!=frame.OnDesk) {
            frame.OnDesk=onDesk;
            frame.TabWindow.Content=onDesk?(UIElement)frame.Plaque.Root:frame.Badge;
            frame.TabWindow.Height=onDesk?velinPlaqueHeight:frame.Tab;
            frame.NextCheck=0;
        }
        if(onDesk && FillPlaque(frame.Plaque,PlaqueLookNow(),ScrollLabel(info),state,StateTone(info),SessionWhere(info),more,
                deskSpot.ActualWidth-2*frame.Corner*.62-3*velinPlaqueHeight))
            frame.NextCheck=0;   // jiná délka textu = plaketu znovu vycentrovat
        FadeTabUnderMouse(frame.TabWindow,onDesk?(UIElement)frame.Plaque.Root:frame.Badge,onDesk?1:.88);
        // Geometry and z-order only when the terminal moved/resized, or twice a second (something may have covered the frame).
        bool moved=Math.Abs(witch.Left-frame.HerLeft)>3 || Math.Abs(witch.Top-frame.HerTop)>3 || box.Left!=frame.LastBox.Left || box.Top!=frame.LastBox.Top || box.Right!=frame.LastBox.Right || box.Bottom!=frame.LastBox.Bottom;
        if(!moved && Now<frame.NextCheck && frame.Edges[0].IsVisible) return;
        frame.LastBox=box;frame.NextCheck=Now+.5;frame.HerLeft=witch.Left;frame.HerTop=witch.Top;
        var scale=HwndSource.FromHwnd(new WindowInteropHelper(frame.Edges[0]).Handle).CompositionTarget.TransformFromDevice;
        double l=box.Left*scale.M11,t=box.Top*scale.M22,r=box.Right*scale.M11,b=box.Bottom*scale.M22,line=frame.Line;
        // The lines lie on the inner edge of the terminal; the name tab sits above it, or inside when the window is maximised.
        var area=Forms.Screen.FromHandle(target).WorkingArea;
        bool outside=t-area.Top*scale.M22>=frame.Tab;
        PlaceExact(frame.Edges[0],l,t,r-l,line);
        PlaceExact(frame.Edges[1],l,b-line,r-l,line);
        PlaceExact(frame.Edges[2],l,t+line,line,b-t-2*line);
        PlaceExact(frame.Edges[3],r-line,t+line,line,b-t-2*line);
        // The name tab avoids Abyssa when she sits on this window's edge: left end, else right end.
        // Corner tentacles stick out of the window, so they hug it from outside (kept on screen for a maximised window).
        double reach=frame.Corners.Count>0?frame.Corner*.15:0;
        double cl=Math.Max(area.Left*scale.M11,l-reach),ct=Math.Max(area.Top*scale.M22,t-reach);
        double cr=Math.Min(area.Right*scale.M11,r+reach),cb=Math.Min(area.Bottom*scale.M22,b+reach);
        double tabTop=outside?t-frame.Tab:t+line,tabWidth=Math.Max(120,frame.TabWindow.ActualWidth),tabLeft=l+Math.Max(14,frame.Corner*.62);
        bool coversHer=witch.IsVisible && witch.Left<tabLeft+tabWidth && witch.Left+Width>tabLeft && witch.Top<tabTop+frame.Tab && witch.Top+Height>tabTop;
        if(coversHer) tabLeft=Math.Max(l+14,r-Math.Max(14,frame.Corner*.62)-tabWidth);
        // Plaketa: uprostřed nad horní hranou rámu stolu, spodkem na lince rámu (stůl pro ni nechal místo, VelinDesk.cs).
        if(frame.OnDesk) { tabTop=t-1-velinPlaqueHeight;tabLeft=(l+r)/2-frame.TabWindow.ActualWidth/2; }
        PlaceExact(frame.TabWindow,tabLeft,tabTop,double.NaN,double.NaN);
        for(int i=0;i<frame.Corners.Count;i++)
            PlaceExact(frame.Corners[i],i%2==1?cr-frame.Corner:cl,i>1?cb-frame.Corner:ct,double.NaN,double.NaN);
        // Keep the pieces just above the terminal in the z-order (not above other windows). Only re-stack when something
        // else got between the terminal and the frame (e.g. you clicked the terminal) – re-stacking every tick costs CPU.
        if(frame.Handles==null) frame.Handles=frame.All.Select(w => new WindowInteropHelper(w).Handle).ToList();
        var handles=frame.Handles;
        // Abyssa's own windows right above the terminal (mist of a pinned window, another frame, Abyssa herself) do not
        // count as covering it: re-stacking because of them happened 5× a second and cost ~4 ms a frame (measured 3. 12. 2026).
        var above=GetWindow(target,3);
        if(!handles.Contains(above) && Owner(above)!=ownPid) {
            var clock=Stopwatch.StartNew();
            foreach(var handle in handles) { SetWindowPos(handle,above==IntPtr.Zero?new IntPtr(-1):above,0,0,0,0,0x13);above=handle; }
            restacks++;restackMs+=clock.Elapsed.TotalMilliseconds;
        }
    }
}
