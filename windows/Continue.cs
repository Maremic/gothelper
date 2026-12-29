using System.Collections.Generic;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// "Navázat" in the same window (rozhodnutí 3. 12.: he uses Navázat a lot and does not want a new window each time).
// Abyssa asks the connector for the continuation prompt (same text a new window would start with), switches to the session's
// terminal, types /clear (fresh conversation, the old one stays reachable through /resume) and pastes the prompt.
// It takes the keyboard for about three seconds. It only types when the session waits for a prompt ("idle") and its window
// really is in front; otherwise – or when switched off in the menu – it opens a new window as before.
// "Předat" keeps opening a new window: its session is ready later, when uživatel may be typing somewhere else.
partial class Abyssa {
    static readonly string continueModePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","navazat-okno.txt");
    bool continuing;

    bool ContinueInSameWindow {
        get {
            try { return !File.Exists(continueModePath) || File.ReadAllText(continueModePath).Trim()!="nove"; }
            catch(IOException) { return true; } catch(UnauthorizedAccessException) { return true; }
        }
        set { try { File.WriteAllText(continueModePath,value?"stejne":"nove"); } catch(IOException) {} catch(UnauthorizedAccessException) {} }
    }
    void CreateContinueMenu(Forms.ContextMenuStrip menu) {
        var item=new Forms.ToolStripMenuItem("Navázat na svitku");
        var same=new Forms.ToolStripMenuItem("ve stejném okně (/clear a vložit kontext)");
        var fresh=new Forms.ToolStripMenuItem("v novém okně");
        same.Click+=delegate { ContinueInSameWindow=true; };fresh.Click+=delegate { ContinueInSameWindow=false; };
        item.DropDownItems.Add(same);item.DropDownItems.Add(fresh);
        menu.Items.Add(item);
        menu.Opening+=delegate {
            bool on=ContinueInSameWindow,tmux=NewSessionsInTmux;same.Checked=on&&!tmux;fresh.Checked=!on&&!tmux;
            same.Enabled=fresh.Enabled=!tmux;   // při vestavěném terminálu jde navázání vždy na stůl (Nastavení a nástroje → Okna → Terminály session)
            item.Text=tmux?"Navázat na svitku: na stůl (mění se v Nastavení a nástroje → Okna → Terminály session)":"Navázat na svitku";
        };
    }

    // ---- keyboard (SendInput) ----
    [StructLayout(LayoutKind.Sequential)] struct KeyInput { public ushort Vk,Scan; public uint Flags,Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] struct MouseInputSize { public int X,Y; public uint Data,Flags,Time; public IntPtr Extra; }
    // The native INPUT is a union; the mouse member is the largest, so it sets the size Windows checks.
    [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public KeyInput Key; [FieldOffset(0)] public MouseInputSize Mouse; }
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint Type; public InputUnion U; }
    [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] inputs,int size);
    static Input KeyEvent(ushort vk,ushort scan,uint flags) { var i=new Input { Type=1 };i.U.Key=new KeyInput { Vk=vk,Scan=scan,Flags=flags };return i; }
    static void Send(params Input[] inputs) { SendInput((uint)inputs.Length,inputs,Marshal.SizeOf(typeof(Input))); }
    static void TypeText(string text) {
        var keys=new Input[text.Length*2];
        for(int i=0;i<text.Length;i++) { keys[2*i]=KeyEvent(0,text[i],4);keys[2*i+1]=KeyEvent(0,text[i],4|2); }   // KEYEVENTF_UNICODE (+ KEYUP)
        Send(keys);
    }
    static void PressEnter() { Send(KeyEvent(0x0D,0,0),KeyEvent(0x0D,0,2)); }
    // Ctrl+Shift+V = paste in Windows Terminal (Ctrl+V can be rebound to the app); a long paste shows in Claude as one "[Pasted text]".
    static void PressPaste() { Send(KeyEvent(0x11,0,0),KeyEvent(0x10,0,0),KeyEvent(0x56,0,0),KeyEvent(0x56,0,2),KeyEvent(0x10,0,2),KeyEvent(0x11,0,2)); }
    void After(int ms,Action act) {
        var t=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(ms) };
        t.Tick+=delegate { t.Stop();act(); };t.Start();
    }

    // Called from the Navázat click (our process may bring a window to the front only right after the click).
    // auto = navazuje session sama. Bere to klávesnici na ~3 s, takže jen když u počítače zrovna nikdo nepracuje; jinak
    // false → nové okno vzadu (OpenClaude auto).
    bool TryContinueHere(SessionInfo s,bool auto=false) {
        IntPtr host;
        if(auto && IdleSeconds()<DeskCalm) return false;
        // Vestavěný terminál (K3): navazující session jde do tmuxu na stůl, staré okno se /clear nečistí (rozhodnutí 15. 12. 2026).
        // Kdo chce postaru navazovat ve stejném okně, zvolí Nastavení a nástroje → Okna → Terminály session → okna kolem.
        if(NewSessionsInTmux) return false;
        if(!ContinueInSameWindow || continuing || s.State!="idle" || !sessionHosts.TryGetValue(s.Key,out host) || !IsWindow(host)) return false;
        if(WrongTab(s,host)!=null) return false;   // jiná záložka vpředu → raději nové okno
        if(LimitRescue(s)!=null) return false;      // účet je na limitu → nové okno na účtu s rezervou
        if(OnOtherAccount(s)) return false;         // /clear ve starém okně by zůstal na starém účtu → nové okno na zvoleném
        if(IsIconic(host)) ShowWindowAsync(host,9);
        VelinPlaceTerminal(host);   // ve velínu na druhý monitor, ne přes pult
        SetForegroundWindow(host);
        continuing=true;
        TransitStart(s,"otevira");TransitLoose(s.Key);
        string key=s.Key,distro=s.Distro;
        Say("Navazuji v tomhle okně…");
        // connect.py here: 1. řádek pid procesu Claude Code (po /clear zůstává stejný), pak prompt. Starší konektor „here“
        // nezná → prompt jako dřív a vložení přes schránku.
        var job=Task.Factory.StartNew(() => {
            string here=ReadConnector(distro,"here "+key);
            int cut=here.IndexOf('\n');
            if(cut>=0) return new[] { here.Substring(0,cut).Trim(),here.Substring(cut+1).Trim() };
            return new[] { "",ReadConnector(distro,"prompt "+key).Trim() };
        });
        job.ContinueWith(task => witch.Dispatcher.BeginInvoke((Action)delegate { TypeContinuation(s,host,task.Result[1],task.Result[0]); }));
        return true;
    }
    static string ReadConnector(string distro,string args) {
        try {
            var info=new ProcessStartInfo("wsl.exe","-d "+distro+" -- bash -lc \"python3 ~/.gothelper/connect.py "+args+"\"") {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false) };
            using(var p=Process.Start(info)) {
                var text=p.StandardOutput.ReadToEndAsync();
                if(!p.WaitForExit(15000)) { try { p.Kill(); } catch(InvalidOperationException) {} return ""; }
                return p.ExitCode==0?text.Result.Replace("\r\n","\n"):"";
            }
        } catch(System.ComponentModel.Win32Exception) { return ""; } catch(InvalidOperationException) { return ""; }
    }
    void TypeContinuation(SessionInfo s,IntPtr host,string prompt,string pid="") {
        SessionInfo now;
        bool still=sessions.TryGetValue(s.Key,out now) && now.State=="idle";
        if(prompt.Length==0 || !still || GetForegroundWindow()!=host) {
            continuing=false;
            // Nothing typed yet: the usual new window, which builds its prompt itself.
            if(prompt.Length==0 || !still) { Say(prompt.Length==0?"Kontext se nepodařilo načíst, otevírám nové okno.":"Session mezitím začala pracovat, otevírám nové okno."); }
            else Say("Okno se nedostalo dopředu, otevírám nové.");
            PrepareHandover(s);OpenClaude(s.Distro,s.Cwd,s.Folder,s.Key);
            return;
        }
        if(pid.Length>0) { ClearAndRelay(s,pid,prompt);return; }
        string saved=null;
        try { if(Clipboard.ContainsText()) saved=Clipboard.GetText(); } catch(ExternalException) {}
        var before=new HashSet<string>(sessions.Keys);
        TypeText("/clear");PressEnter();
        // /clear ends the old session and starts a new one (SessionStart hooks run, several seconds with a big context).
        // Dřív pevné 2,2 s: vložení přišlo, než nová session vzala vstup, a zapadlo (uživatel 8. 12. 2026: „je tu jen clear
        // a nic nenavázalo“). Teď čekáme, až se nová session ohlásí (nový svitek ve stejném okně / složce, stav idle), max ~15 s.
        WaitForFreshSession(before,host,s.Cwd,DateTime.Now.AddSeconds(15),delegate(bool fresh) {
            bool ok=GetForegroundWindow()==host;
            try { Clipboard.SetText(prompt); } catch(ExternalException) { ok=false; }
            if(!ok || !fresh) {
                continuing=false;
                TransitFail(s.Key,T("Kontext do nové session nedorazil, je ve schránce."));
                // Kontext zůstává ve schránce (původní obsah nevracíme), ať ho jde vložit ručně.
                SayLong(Rod("Udělala","Udělal")+" jsem /clear, ale "+(fresh?"okno mezitím přestalo být vpředu":"nová session se neohlásila")+
                    ". Kontext je ve schránce: vlož ho do okna (Ctrl+Shift+V) a odešli.");
                return;
            }
            After(1000,delegate {
                PressPaste();
                After(700,delegate {
                    if(GetForegroundWindow()==host) PressEnter();
                    else SayLong("Kontext je vložený v okně, jen ho odešli Enterem.");
                    After(1500,delegate {
                        continuing=false;
                        try { if(saved!=null) Clipboard.SetText(saved); } catch(ExternalException) {}
                    });
                });
            });
        });
    }
    // /clear a kontext do schránky zpráv nové session (uživatel 10. 12. 2026: „je tu jen /clear a okénko se žlutým
    // vykřičníkem“). Vložení přes Ctrl+Shift+V mohl zastavit dialog Windows Terminalu (varování před vložením víceřádkového
    // textu) nebo cokoli, co vzalo fokus, a kontext se ztratil. Teď se po /clear už nic nepíše na klávesnici: konektor
    // (connect.py relay) počká, až v témž procesu Claude Code vznikne nová session a čeká na zadání, a pošle jí kontext
    // stejnou cestou jako zprávy z pultu. /clear tak nemůže smazat nic, co ještě nedorazilo – kontext jde až do nové session.
    void ClearAndRelay(SessionInfo s,string pid,string prompt) {
        string id=Guid.NewGuid().ToString("N").Substring(0,12);
        try { File.WriteAllText(Path.Combine(bridgeDir,"relay-"+id+".txt"),pid+" "+s.Key+"\n"+prompt,new UTF8Encoding(false)); }
        catch(IOException) { continuing=false;PrepareHandover(s);OpenClaude(s.Distro,s.Cwd,s.Folder,s.Key);return; }
        catch(UnauthorizedAccessException) { continuing=false;PrepareHandover(s);OpenClaude(s.Distro,s.Cwd,s.Folder,s.Key);return; }
        TypeText("/clear");PressEnter();
        RunConnector("relay "+id,delegate(List<string> lines,string error) {
            continuing=false;
            string answer=lines!=null && lines.Count>0?lines[0]:"error\t"+(error??"konektor neodpověděl");
            if(answer.StartsWith("ok")) return;
            TransitFail(s.Key,T("Kontext do nové session nedorazil, je ve schránce."));
            // Kontext nedorazil: do schránky, ať ho jde vložit ručně (původní obsah schránky se tu nevrací).
            try { Clipboard.SetText(prompt); } catch(ExternalException) {}
            SayLong(Rod("Udělala","Udělal")+" jsem /clear, ale kontext do nové session nedorazil ("+answer.Replace("error\t","")+
                "). Je ve schránce: vlož ho do okna (Ctrl+Shift+V) a odešli.");
        });
    }
    // Po /clear: čekat na nový svitek. Klíč svitku je otisk session_id (connect.py session_start), takže /clear = nový klíč.
    // Nová session = klíč, který před /clear nebyl, čeká na zadání (hooky doběhly) a patří k tomuto oknu (nebo aspoň složce).
    void WaitForFreshSession(HashSet<string> before,IntPtr host,string cwd,DateTime until,Action<bool> done) {
        Action check=null;
        check=delegate {
            foreach(var pair in sessions) {
                if(before.Contains(pair.Key) || pair.Value.State!="idle") continue;
                IntPtr h;
                bool sameWindow=sessionHosts.TryGetValue(pair.Key,out h) && h==host;
                if(sameWindow || (!string.IsNullOrEmpty(cwd) && pair.Value.Cwd==cwd)) { done(true);return; }
            }
            if(DateTime.Now>until) { done(false);return; }
            After(300,check);
        };
        After(800,check);
    }

    // ---- Nový úkol: /clear in the session's own window (and „Ukončit všechny“: /exit the same way) ----
    // One window after another: bring it to the front, and only when it really is in front type /clear + Enter
    // (never into a different window). Windows may refuse to switch to the next window (focus rules for background
    // programs); that one is skipped and reported, nothing is typed elsewhere.
    // afterEach (zavírání nepotřebných session, SessionClose.cs): po každém okně dostane klíč, okno a jestli se napsalo;
    // musí zavolat next, až bude hotový (třeba zavře i záložku s holým shellem). Bez něj se po 1,5 s jde na další okno.
    void ClearSessions(string[] keys,string command="/clear",Action<string,IntPtr,bool,Action> afterEach=null,bool careful=false,Func<string,bool?> beforeEnd=null) {
        if(continuing) { Say("Ještě dokončuji předchozí krok.");return; }
        var queue=new Queue<string>(keys);
        int done=0,skipped=0;
        continuing=true;
        Action next=null;
        next=delegate {
            while(queue.Count>0) {
                string key=queue.Dequeue();
                SessionInfo s;IntPtr host;
                // Vestavěný terminál nemá okno: /exit jde rovnou do jeho panelu (TmuxEnd.cs), nic se nepřepíná. /clear tudy nejde.
                if(command=="/exit" && sessions.TryGetValue(key,out s) && s.State=="idle" && EndableInTmux(s)) {
                    // beforeEnd: těsně před /exit; vrátí, jestli šetrně (careful), nebo null = tuhle nezavírat.
                    bool? gentle=beforeEnd==null?careful:beforeEnd(key);
                    if(gentle==null) { skipped++;if(afterEach!=null) { afterEach(key,IntPtr.Zero,false,next);return; } continue; }
                    EndInTmux(s,ended => { if(ended) done++; else skipped++;
                        if(afterEach!=null) afterEach(key,IntPtr.Zero,ended,next); else next(); },gentle==true);
                    return;
                }
                if(!sessions.TryGetValue(key,out s) || s.State!="idle" || !sessionHosts.TryGetValue(key,out host) || !IsWindow(host) || WrongTab(s,host)!=null) {
                    skipped++;
                    if(afterEach!=null) { afterEach(key,IntPtr.Zero,false,next);return; }
                    continue;
                }
                if(IsIconic(host)) ShowWindowAsync(host,9);
                // A tap of a harmless key (F24) counts as our input, so Windows lets us switch windows again after the first one.
                Send(KeyEvent(0x87,0,0),KeyEvent(0x87,0,2));
                VelinPlaceTerminal(host);   // ve velínu na druhý monitor, ne přes pult
                SetForegroundWindow(host);
                After(350,delegate {
                    bool typed=GetForegroundWindow()==host;
                    if(typed) { TypeText(command);PressEnter();done++; } else skipped++;
                    if(afterEach!=null) { afterEach(key,host,typed,next);return; }
                    // /clear restarts the session (hooks run); give it a moment before the next window.
                    After(queue.Count>0?1500:0,next);
                });
                return;
            }
            continuing=false;
            bool exit=command=="/exit";
            if(keys.Length>1 || skipped>0) Say(skipped==0?(exit?"Hotovo, ukončeno "+done+"×.":"Hotovo, všude čistý start."):
                (exit?"Ukončeno ":"Vyčištěno ")+done+", "+skipped+"× to nešlo (okno se nedostalo dopředu nebo session neskončila).");
        };
        next();
    }
}
