using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

// Vestavěný terminál (plán docs/plan-vestaveny-terminal.md; K1 zkušební okno, K2 stůl ve velínu – VelinDesk.cs).
// Co to dělá pro uživatele: terminál přímo v okně Abyssy, ne cizí okno Windows Terminalu, které se přesouvá po ploše.
// Jak (stejná skladba jako terminál ve VS Code):
//  - kreslení: xterm.js ve WebView2 (windows\terminal\terminal.html; WebView2 se stahuje jako u přehrávače, Media.cs),
//  - spojení s programem: ConPTY = „pseudokonzole“ Windows, kterou používá i Windows Terminal; program si myslí,
//    že běží v obyčejném terminálu, a my čteme a píšeme jeho text,
//  - program: wsl.exe → tmux (vlastní server Abyssy `-L abyssa`, konfigurace windows\terminal\abyssa-tmux.conf).
//    tmux drží session naživu i po zavření okna; okno se jen připojuje a odpojuje.
// EmbeddedTerminal je ovládací prvek (View), který jde dát do okna (zkouška z menu postavy) i na stůl velínu.
partial class Abyssa {
    EmbeddedTerminal trialTerminal;
    // Pro tests/StulShodaCheck.cs (EmbeddedTerminal je vnitřní třída).
    internal static int TerminalInputKind(string data) { return EmbeddedTerminal.InputKind(data); }
    public static string DeskSwitchScript(string server,string mark,string pane) { return EmbeddedTerminal.SwitchScript(server,mark,pane); }

    void OpenTrialTerminal() {
        if(trialTerminal!=null) { var w=Window.GetWindow(trialTerminal.View);if(w!=null) { w.WindowState=WindowState.Normal;w.Activate(); } return; }
        string distro=RouteDistro();
        if(!SafeArg(distro,"^[A-Za-z0-9._-]+$")) distro="";   // neznámý Linux → výchozí distribuce WSL
        var term=trialTerminal=new EmbeddedTerminal(distro,"zkouska",false);
        var win=new Window { Title="Abyssa · terminál (zkouška) · zkouska",Width=980,Height=600,MinWidth=360,MinHeight=200,
            Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0f,0x0d,0x14)),Content=term.View };
        term.TitleChanged+=title => win.Title="Abyssa · terminál · "+title;
        win.Closed+=delegate { term.Close();trialTerminal=null; };
        win.Show();
        term.Open();
    }

    sealed class EmbeddedTerminal {
        public readonly DockPanel View;
        public event Action<string> TitleChanged;
        public readonly string Distro;
        // Kam se připojit: existing=false → tmux session s tímto jménem (založí se, když není); existing=true → cíl tmuxu,
        // který už běží (%12 = panel, ve kterém běží Claude dané session; tmux z něj najde session i okno).
        string target;
        readonly bool existing;
        readonly string server;   // server tmuxu; jiný než „abyssa“ jen v testu
        readonly TextBlock info;
        dynamic web;
        Pty pty;
        bool closed,flushQueued,ended;
        bool syncing,syncAgain;   // srovnání terminálu s cílem právě běží / má se po doběhnutí zopakovat
        int syncMisses;           // kolikrát za sebou se srovnání nepovedlo (podle toho roste pauza před dalším pokusem)
        string shownTarget;       // co terminál prokazatelně ukazuje (potvrdil tmux); jiné než target = ještě se přepíná
        DateTime started;         // kdy se spustilo současné připojení (Start)
        readonly StringBuilder held=new StringBuilder();   // klávesy napsané během přepínání (OnMessage)
        readonly DispatcherTimer retry=new DispatcherTimer(),late=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1.5) };
        readonly TextBlock notice;   // proužek nad terminálem: přepnutí se zdrželo, pod ním je ještě předchozí session
        readonly WslShell shell;     // stálé spojení do WSL pro příkazy tmuxu
        string clientMark;        // volba tmuxu, kam si náš klient při připojení zapsal číslo svého procesu (Start)
        int cols=120,rows=30;
        readonly StringBuilder pending=new StringBuilder();

        public EmbeddedTerminal(string distro,string target,bool existing,string server="abyssa") {
            Distro=distro;this.server=server;this.target=target;this.existing=existing;
            View=new DockPanel { Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0f,0x0d,0x14)) };
            info=new TextBlock { Text=T("Připravuji terminál (WebView2)…"),Margin=new Thickness(12),TextWrapping=TextWrapping.Wrap,
                Foreground=System.Windows.Media.Brushes.Gainsboro };
            notice=new TextBlock { Padding=new Thickness(10,5,10,5),TextWrapping=TextWrapping.Wrap,Visibility=Visibility.Collapsed,
                Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x5a,0x3a,0x12)),
                Foreground=System.Windows.Media.Brushes.White };
            DockPanel.SetDock(notice,Dock.Top);
            View.Children.Add(notice);View.Children.Add(info);
            shell=new WslShell(distro);
            retry.Tick+=delegate { retry.Stop();Sync(); };
            late.Tick+=delegate { late.Stop();if(!closed && shownTarget!=target) Notice(T("Přepínám na vybranou session – WSL zatím neodpovídá, zkouším to dál. Pod tímto řádkem může být ještě předchozí session; klávesy se teď neposílají.")); };
        }
        void Notice(string text) {
            if(text==null) { notice.Visibility=Visibility.Collapsed;return; }
            held.Clear();   // po delší prodlevě už by dopsané klávesy přišly nečekaně
            notice.Text=text;notice.Visibility=Visibility.Visible;
        }

        public bool Closed { get { return closed; } }
        // Pro tests/StulShodaCheck.cs: potvrdil tmux vybranou session, svítí proužek, kolikrát se otevřelo spojení, přerušit ho.
        public string Target { get { return target; } }   // panel, který má terminál ukazovat (Chains.cs LeaveDesk)
        internal bool Settled { get { return shownTarget==target; } }
        internal bool NoticeShown { get { return notice.Visibility==Visibility.Visible; } }
        internal int ShellStarts { get { return shell.Starts; } }
        internal void BreakShell(string program) { WslShell.Program=program;shell.Break(); }

        public async void Open() {
            try {
                string folder=await Task.Run((Func<string>)PrepareSdk);
                if(closed) return;
                web=NewWebView(folder,"terminal");
                View.Children.Remove(info);View.Children.Add((UIElement)web);
                await (Task)web.EnsureCoreWebView2Async(null,null);
                if(closed) return;
                object core=web.CoreWebView2;
                EventInfo received=core.GetType().GetEvent("WebMessageReceived");
                received.AddEventHandler(core,Delegate.CreateDelegate(received.EventHandlerType,this,
                    typeof(EmbeddedTerminal).GetMethod("OnMessage",BindingFlags.Instance|BindingFlags.NonPublic)));
                web.CoreWebView2.Settings.AreDefaultContextMenusEnabled=false;
                web.CoreWebView2.Settings.IsStatusBarEnabled=false;
                web.CoreWebView2.Settings.IsZoomControlEnabled=false;
                string page=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"terminal","terminal.html");
                if(!File.Exists(page)) throw new FileNotFoundException("Chybí "+page);
                web.Source=new Uri(page);
                // Terminál se spustí až s první zprávou o velikosti (OnMessage "r…"), ať program hned ví, kolik má sloupců.
            } catch(Exception ex) { Fail("Terminál se nepodařilo otevřít. Poprvé je potřeba internet a Microsoft Edge WebView2 Runtime.\n"+ex.GetBaseException().Message); }
        }

        // Stůl ve velínu přepnul na jinou session (K2). Běží-li připojení, tmux jen přepne tohoto klienta na jiný panel
        // (switch-client, okamžité, bez nového okna); spadlo-li (session skončila), připojí se znovu rovnou k nové.
        // Klient tmuxu ale může skončit, aniž se to dozvíme: 21. 12. 2026 převzetí po limitu zavřelo starou tmux session,
        // na stole zůstalo „[exited]“ a konec připojení nedorazil, takže switch-client mířil na klienta, který už nebyl,
        // a stůl dál ukazoval „[exited]“, i když nová session běžela. Proto: switch-client selže → připojit se znovu.
        // Pult (karta, dráha) podle deskKey ukazuje novou session hned, terminál ji musí dohnat – o to se stará Sync.
        public void SwitchTo(string newTarget) {
            if(closed || newTarget==target) return;
            target=newTarget;syncMisses=0;held.Clear();
            shownTarget="";   // než tmux přepnutí potvrdí, nevíme, kam by klávesa došla
            Notice(null);late.Stop();late.Start();   // běžné přepnutí trvá desítky ms; proužek se ukáže, jen když se zdrží
            draft=false;lastInput=DateTime.MinValue;   // rozepsané bylo v předchozí session, ne v téhle
            Sync();
        }

        // Srovná terminál s cílem: co je na stole, musí být session, ke které vede zlatá dráha od svitku.
        // Příkaz běží vždy jen jeden a po doběhnutí se zkontroluje, jestli se cíl mezitím nezměnil. Dřív každé přepnutí pustilo
        // vlastní wsl.exe (start trvá 200–300 ms, pokaždé jinak) a klik na svitek přepíná často dvakrát hned po sobě
        // (stisk myši = session, kterou pult ukazuje; puštění = kliknutá). Když první příkaz doběhl až druhý, zůstal
        // v terminálu někdo jiný než na svitku a už se to nesrovnalo (22. 12. 2026).
        // Nepovedené přepnutí se zkouší dál, dokud se nepovede. Do 26. 12. 2026 to Abyssa po třech pokusech potichu vzdala a na
        // stole zůstala předchozí session (WSL při plné paměti odmítalo nová spojení); psaní přitom šlo do ní.
        void Sync() {
            if(closed || web==null) return;
            if(pty==null) { Start(cols,rows);return; }
            if(syncing) { syncAgain=true;return; }
            retry.Stop();
            syncing=true;syncAgain=false;
            var current=pty;string wanted=target,script=SwitchScript(server,clientMark,wanted);
            Task.Run((Action)delegate {
                int code=shell.Run(script,10000);
                View.Dispatcher.BeginInvoke((Action)delegate {
                    syncing=false;
                    if(closed) return;
                    if(syncAgain || wanted!=target || pty!=current) { syncAgain=false;Sync();return; }
                    if(code==0 && !ended) { Synced();return; }
                    if(code==3) {   // panel už neexistuje: session skončila, další pokusy nemají smysl
                        late.Stop();Notice(T("Tahle session v tmuxu už skončila. Vyber v pultu jinou."));return;
                    }
                    syncMisses++;
                    // Připojení skončilo, nebo se ani za půl minuty neohlásilo → připojit znovu. Jinak jen počkat a zkusit to zas.
                    bool lost=ended || code==2 || (code==1 && (DateTime.UtcNow-started).TotalSeconds>30);
                    if(lost && syncMisses==1) { Start(cols,rows);return; }
                    if(lost) { pty=null;Task.Run((Action)current.Dispose); }   // Sync po pauze spustí nové
                    Again();
                });
            });
        }
        void Again() { retry.Stop();retry.Interval=TimeSpan.FromSeconds(Math.Min(15,Math.Max(1,syncMisses*2)));retry.Start(); }
        // tmux potvrdil, že terminál ukazuje vybranou session: sundat proužek a poslat klávesy, které mezitím čekaly.
        void Synced() {
            syncMisses=0;shownTarget=target;late.Stop();
            string keys=held.ToString();held.Clear();
            notice.Visibility=Visibility.Collapsed;
            if(keys.Length>0 && pty!=null && !ended) pty.Write(keys);
        }

        // Přepne na panel jen klienta, který patří tomuto terminálu (podle čísla procesu, ne podle tty: tty po skončeném
        // klientovi dostane klidně jiné okno). Na zápis čísla po připojení chvíli počká. 0 = klient panel opravdu ukazuje,
        // 1 = klient se ještě nepřipojil, 2 = klient skončil nebo přepnutí selhalo, 3 = panel už neexistuje.
        // server = jméno serveru tmuxu; test tests/stul_shoda_check.py ho pouští nad vlastním.
        internal static string SwitchScript(string server,string mark,string pane) {
            string tmux="tmux -L "+server+" ";
            return "for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15; do p=$("+tmux+"show -gqv "+mark+"); [ -n \"$p\" ] && break; sleep 0.2; done; "+
                tmux+"list-panes -a -F '#{pane_id}' | grep -qx '"+pane+"' || exit 3; [ -n \"$p\" ] || exit 1; on() { "+tmux+"list-clients -F '#{client_pid} #{pane_id}' | grep -qx \"$p "+pane+"\"; }; on && exit 0; "+
                "c=$("+tmux+"list-clients -F '#{client_pid} #{client_tty}' | sed -n \"s/^$p //p\"); [ -n \"$c\" ] || exit 2; "+
                tmux+"switch-client -c \"$c\" -t '"+pane+"' || exit 2; on || exit 2";
        }

        // Přišla klávesa z tohoto terminálu? WebView2 posílá „zkratkové“ klávesy (Esc, F1–F12, Ctrl+…) i do WPF jako KeyDown,
        // který probublá až do okna. Okno (pult) je pak nesmí brát za své: Esc patří programu v terminálu (zavře třeba /mcp
        // v Claude Code), ne pultu. Označit KeyDown jako vyřízený by klávesu terminálu navíc vzalo.
        public bool Owns(object source) {
            var visual=source as System.Windows.Media.Visual;
            return visual!=null && (visual==View || View.IsAncestorOf(visual));
        }

        // Pracuje uživatel zrovna v terminálu? Podle toho pult pozná, že mu nesmí vyměnit session pod rukama (VelinDesk.cs DeskBusy).
        DateTime lastInput=DateTime.MinValue;   // poslední klávesa nebo myš v terminálu
        bool draft;                             // napsal text a ještě ho neodeslal (Enter) ani nesmazal (Ctrl+C, Ctrl+U)
        public double QuietSeconds { get { return (DateTime.UtcNow-lastInput).TotalSeconds; } }
        // Je myš nad terminálem? IsMouseOver to u WebView2 nepozná (je to vlastní okno Windows), proto podle polohy kurzoru.
        public bool MouseOver {
            get {
                if(!View.IsVisible || PresentationSource.FromVisual(View)==null) return false;
                var c=System.Windows.Forms.Cursor.Position;
                var p=View.PointFromScreen(new Point(c.X,c.Y));
                return p.X>=0 && p.Y>=0 && p.X<View.ActualWidth && p.Y<View.ActualHeight;
            }
        }
        public bool Draft { get { return draft; } }
        public bool HasKeyboard { get { return View.IsKeyboardFocusWithin; } }
        void NoteInput(string data) {
            int kind=InputKind(data);
            if(kind==0) return;
            lastInput=DateTime.UtcNow;
            if(kind==2) draft=true;else if(kind==3) draft=false;
        }
        // Co terminál poslal: 0 = odpověděl sám (hlášení fokusu, dotaz na vlastnosti nebo polohu kurzoru) – uživatel nic neudělal,
        // 1 = uživatel něco dělá (šipky, kolečko, mazání), 2 = píše nebo vkládá text, 3 = odeslal nebo smazal řádek.
        internal static int InputKind(string data) {
            if(data.Length==0 || data=="\x1b[I" || data=="\x1b[O") return 0;
            if(System.Text.RegularExpressions.Regex.IsMatch(data,"^\x1b(\\[[?>=][0-9;]*\\$?[a-zA-Z]|\\[[0-9]+;[0-9]+R|\\[[0-9]*n|\\[[0-9;]+t|\\]|P)")) return 0;
            if(data.StartsWith("\x1b[200~")) return 2;   // vložený blok; Enter uvnitř nic neodesílá
            if(data[0]=='\x1b') return 1;
            if(data.EndsWith("\r") || data=="\x03" || data=="\x15") return 3;
            return data[0]<' ' || data[0]=='\x7f'?1:2;
        }

        // Klávesnice do terminálu (pult ho dal na stůl, ať se dá hned psát).
        public void FocusTerminal() {
            try { if(web!=null) { ((UIElement)web).Focus();web.CoreWebView2.ExecuteScriptAsync("window.focus()"); } } catch(Exception) { }
        }

        void Fail(string text) {
            if(closed) return;
            View.Children.Clear();info.Text=text;View.Children.Add(info);
        }

        // Zpráva ze stránky (terminal.html): první znak říká, co to je.
        void OnMessage(object sender,object e) {
            string text;
            try { text=((dynamic)e).TryGetWebMessageAsString(); } catch(Exception) { return; }
            if(string.IsNullOrEmpty(text) || closed) return;
            char kind=text[0];string body=text.Substring(1);
            if(kind=='i') {
                NoteInput(body);
                // Připojení ještě ukazuje předchozí session: klávesa patří až té vybrané. Krátce počká, za proužkem se zahodí.
                if(existing && shownTarget!=null && shownTarget!=target) { if(notice.Visibility!=Visibility.Visible) held.Append(body); }
                else if(pty!=null && !ended) pty.Write(body);
            }
            else if(kind=='r') {
                string[] parts=body.Split(',');int c,r;
                if(parts.Length!=2 || !int.TryParse(parts[0],out c) || !int.TryParse(parts[1],out r)) return;
                cols=Math.Max(10,Math.Min(c,1000));rows=Math.Max(3,Math.Min(r,500));
                if(pty==null) Start(cols,rows);else if(!ended) pty.Resize(cols,rows);
            }
            else if(kind=='c') { try { Clipboard.SetText(body); } catch(Exception) { } }   // schránku může mít chvíli zamčenou jiný program
            else if(kind=='t') {
                // Titulek = jméno session v tmuxu (abyssa-tmux.conf). Změnil se = klient ukazuje jinou session: ověřit, že tu správnou
                // (přepnout ji jde i klávesami tmuxu přímo v terminálu, o tom by se pult jinak nedozvěděl).
                if(existing && pty!=null && !ended) Sync();
                var changed=TitleChanged;if(changed!=null) changed(body.Length>0?body:target);
            }
        }

        void Start(int c,int r) {
            var old=pty;pty=null;ended=false;started=DateTime.UtcNow;
            shownTarget=null;   // nové připojení míří rovnou na target; klávesy a odpovědi terminálu potřebuje tmux hned
            clientMark="@abyssa-klient-"+Guid.NewGuid().ToString("N");   // každé připojení má svou, ať se terminály nepřepisují
            if(old!=null) Task.Run((Action)old.Dispose);
            // tmux -u = vždy UTF-8 (wsl -e nespouští přihlašovací shell, takže LANG může chybět a diakritika by se rozpadla).
            // new-session -A = připojit se k existující session, jinak ji založit; attach -t = jen k existující (stůl velínu).
            // source-file = konfigurace platí i pro už běžící server; clientMark = číslo procesu tohoto klienta pro Sync;
            // zapisuje se první, protože po chybě (nečitelná konfigurace) tmux další příkazy přeskočí.
            string conf=WslPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"terminal","abyssa-tmux.conf"));
            string command="wsl.exe"+(Distro.Length>0?" -d "+Distro:"")+" --cd ~ -e tmux -u -L "+server+" -f \""+conf+"\" "+
                (existing?"attach -t "+target:"new-session -A -s "+target)+
                " ; set -gF "+clientMark+" \"#{client_pid}\" ; source-file \""+conf+"\"";
            Pty created;
            try { created=new Pty(command,c,r); }
            catch(Exception ex) { Fail("Nepodařilo se spustit WSL v pseudokonzoli: "+ex.Message);return; }
            pty=created;
            created.Output+=OnOutput;
            created.Exited+=delegate { View.Dispatcher.BeginInvoke((Action)delegate {
                if(closed || pty!=created) return;
                ended=true;
                if(existing) { Sync();return; }   // zjistit, jestli session skončila, nebo se jen přerušilo spojení (připojí se znovu)
                Post("\r\n\x1b[2m[odpojeno – session v tmuxu běží dál, pokud neskončila; přepni v pultu na session nebo okno zavři a otevři znovu]\x1b[0m\r\n");
            }); };
            created.Begin();
            if(existing) { late.Stop();late.Start();Sync(); }   // ověřit, že se připojení povedlo
        }

        // Výstup chodí z vlákna čtení po kouscích; slepíme je a pošleme stránce najednou (rychlý výpis tak nezahltí okno).
        void OnOutput(string text) {
            lock(pending) {
                pending.Append(text);
                if(flushQueued) return;
                flushQueued=true;
            }
            View.Dispatcher.BeginInvoke((Action)Flush,DispatcherPriority.Background);
        }
        void Flush() {
            string text;
            lock(pending) { text=pending.ToString();pending.Clear();flushQueued=false; }
            if(text.Length>0) Post(text);
        }
        void Post(string text) {
            if(closed || web==null) return;
            try { web.CoreWebView2.PostWebMessageAsString(text); } catch(Exception) { }
        }

        public void Close() {
            if(closed) return;
            closed=true;
            retry.Stop();late.Stop();Task.Run((Action)shell.Dispose);
            var p=pty;pty=null;
            // Zavření pseudokonzole ukončí jen připojení (klienta tmuxu); session v tmuxu běží dál.
            if(p!=null) Task.Run((Action)p.Dispose);
            try { if(web!=null) ((IDisposable)web).Dispose(); } catch(Exception) { }
            var parent=View.Parent as Panel;if(parent!=null) parent.Children.Remove(View);
            var border=View.Parent as Decorator;if(border!=null) border.Child=null;
        }

        // C:\Users\x\... → /mnt/c/Users/x/... (výchozí umístění disků Windows ve WSL).
        static string WslPath(string path) {
            string full=Path.GetFullPath(path);
            if(full.Length<3 || full[1]!=':') return full.Replace('\\','/');
            return "/mnt/"+char.ToLowerInvariant(full[0])+full.Substring(2).Replace('\\','/');
        }
    }

    // Stálé spojení do WSL: jeden skrytý shell, kterému se příkazy posílají po řádcích. Proč ne nové wsl.exe na každý příkaz:
    // start trvá 200–500 ms a jádro WSL pro něj potřebuje kus souvislé paměti; když je paměť plná, start visí nebo selže
    // (26. 12. 2026: většina pokusů, „page allocation failure“ ve vmbus_alloc_ring), i když tmux sám odpovídá za 10 ms.
    // Spadne-li spojení, další příkaz otevře nové.
    internal sealed class WslShell : IDisposable {
        internal static string Program="wsl.exe";   // test sem dá program, který hned skončí (= WSL neodpovídá)
        readonly string arguments;
        readonly object gate=new object();
        System.Diagnostics.Process process;
        System.Collections.Concurrent.BlockingCollection<string> lines;
        volatile bool disposed;
        int number;
        internal int Starts;   // kolikrát se spojení otevřelo (test)

        public WslShell(string distro) { arguments=(distro.Length>0?"-d "+distro+" ":"")+"-e sh"; }

        // Vrátí návratový kód příkazu; -1 = WSL neodpovědělo (nevíme). Volat mimo vlákno okna.
        public int Run(string script,int timeout) { string ignored;return Run(script,timeout,false,out ignored); }
        // read = vrátit i to, co příkaz vypsal (výstup i chyby).
        public int Run(string script,int timeout,bool read,out string text) {
            text="";
            lock(gate) {
                if(disposed) return -1;
                try {
                    if(process==null || process.HasExited) Open();
                    string mark="abyssa-"+(++number)+":";
                    // Závorky = vlastní podshell, aby „exit“ ve skriptu neukončil celé spojení.
                    byte[] data=new UTF8Encoding(false).GetBytes("( "+script+(read?" ) </dev/null 2>&1; r=$?; echo; echo "+mark+"$r\n":" ) </dev/null >/dev/null 2>&1; echo "+mark+"$?\n"));
                    var pipe=process.StandardInput.BaseStream;
                    pipe.Write(data,0,data.Length);pipe.Flush();
                    var until=DateTime.UtcNow.AddMilliseconds(timeout);var said=new StringBuilder();
                    while(true) {
                        int left=(int)(until-DateTime.UtcNow).TotalMilliseconds;string line;int code;
                        if(left<=0 || !lines.TryTake(out line,left) || line==null) break;
                        if(line.StartsWith(mark) && int.TryParse(line.Substring(mark.Length),out code)) { text=said.ToString().Trim();return code; }
                        said.Append(line).Append('\n');
                    }
                } catch(IOException) { } catch(InvalidOperationException) { } catch(System.ComponentModel.Win32Exception) { }
                Drop();   // zavřít: opožděný příkaz by přepnul na starý cíl
                return -1;
            }
        }
        void Open() {
            Drop();
            var fresh=new System.Collections.Concurrent.BlockingCollection<string>();
            var p=new System.Diagnostics.Process { StartInfo=new System.Diagnostics.ProcessStartInfo(Program,arguments) {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false) } };
            p.OutputDataReceived+=delegate(object sender,System.Diagnostics.DataReceivedEventArgs e) { fresh.Add(e.Data??""); if(e.Data==null) fresh.CompleteAdding(); };
            p.Start();process=p;lines=fresh;Starts++;
            p.BeginOutputReadLine();
        }
        void Drop() {
            var p=process;process=null;
            if(p==null) return;
            try { if(!p.HasExited) p.Kill(); } catch(InvalidOperationException) { } catch(System.ComponentModel.Win32Exception) { }
            p.Dispose();
        }
        internal void Break() { lock(gate) Drop(); }
        public void Dispose() { disposed=true;lock(gate) Drop(); }
    }

    // ConPTY: pseudokonzole Windows (CreatePseudoConsole, od Windows 10 1809). Program běží „v terminálu“,
    // jeho výstup čteme z roury a stisky kláves píšeme do druhé roury.
    sealed class Pty : IDisposable {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct STARTUPINFO {
            public int cb;public string lpReserved,lpDesktop,lpTitle;
            public int dwX,dwY,dwXSize,dwYSize,dwXCountChars,dwYCountChars,dwFillAttribute,dwFlags;
            public short wShowWindow,cbReserved2;public IntPtr lpReserved2,hStdInput,hStdOutput,hStdError;
        }
        [StructLayout(LayoutKind.Sequential)] struct STARTUPINFOEX { public STARTUPINFO StartupInfo;public IntPtr lpAttributeList; }
        [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr hProcess,hThread;public int dwProcessId,dwThreadId; }

        [DllImport("kernel32.dll",SetLastError=true)] static extern bool CreatePipe(out SafeFileHandle read,out SafeFileHandle write,IntPtr attributes,int size);
        [DllImport("kernel32.dll")] static extern int CreatePseudoConsole(int size,SafeFileHandle input,SafeFileHandle output,uint flags,out IntPtr console);
        [DllImport("kernel32.dll")] static extern int ResizePseudoConsole(IntPtr console,int size);
        [DllImport("kernel32.dll")] static extern void ClosePseudoConsole(IntPtr console);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool InitializeProcThreadAttributeList(IntPtr list,int count,int flags,ref IntPtr size);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool UpdateProcThreadAttribute(IntPtr list,uint flags,IntPtr attribute,IntPtr value,IntPtr size,IntPtr previous,IntPtr returned);
        [DllImport("kernel32.dll")] static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
        static extern bool CreateProcess(string application,StringBuilder commandLine,IntPtr processAttributes,IntPtr threadAttributes,bool inherit,
            uint flags,IntPtr environment,string directory,ref STARTUPINFOEX startup,out PROCESS_INFORMATION info);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle,uint milliseconds);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

        const uint ExtendedStartupInfoPresent=0x00080000;
        static readonly IntPtr PseudoConsoleAttribute=(IntPtr)0x00020016;

        public event Action<string> Output;
        public event Action Exited;
        IntPtr console,attributes,process,thread;
        FileStream input,output;
        int disposed;

        static int Size(int cols,int rows) { return (rows<<16)|(cols&0xffff); }   // struktura COORD (X = sloupce, Y = řádky) v jednom čísle

        public Pty(string commandLine,int cols,int rows) {
            SafeFileHandle inRead,inWrite,outRead,outWrite;
            if(!CreatePipe(out inRead,out inWrite,IntPtr.Zero,0) || !CreatePipe(out outRead,out outWrite,IntPtr.Zero,0))
                throw new System.ComponentModel.Win32Exception();
            int hr=CreatePseudoConsole(Size(cols,rows),inRead,outWrite,0,out console);
            // Konce rour na straně pseudokonzole si ConPTY zduplikovala; naše kopie zavřít, jinak by čtení nikdy neskončilo.
            inRead.Dispose();outWrite.Dispose();
            if(hr!=0) { inWrite.Dispose();outRead.Dispose();throw new System.ComponentModel.Win32Exception(hr); }
            input=new FileStream(inWrite,FileAccess.Write,1);
            output=new FileStream(outRead,FileAccess.Read,1);

            IntPtr size=IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero,1,0,ref size);
            attributes=Marshal.AllocHGlobal(size);
            if(!InitializeProcThreadAttributeList(attributes,1,0,ref size)) throw new System.ComponentModel.Win32Exception();
            if(!UpdateProcThreadAttribute(attributes,0,PseudoConsoleAttribute,console,(IntPtr)IntPtr.Size,IntPtr.Zero,IntPtr.Zero))
                throw new System.ComponentModel.Win32Exception();
            var startup=new STARTUPINFOEX();
            startup.StartupInfo.cb=Marshal.SizeOf(typeof(STARTUPINFOEX));
            startup.lpAttributeList=attributes;
            // Bez zděděných vstupů/výstupů: kdyby Abyssa sama měla přesměrovaný výstup (spuštění z WSL, ze skriptu),
            // program by psal tam místo do pseudokonzole a hned skončil (microsoft/terminal #11276).
            startup.StartupInfo.dwFlags=0x00000100;   // STARTF_USESTDHANDLES, ovladače zůstávají prázdné
            PROCESS_INFORMATION info;
            if(!CreateProcess(null,new StringBuilder(commandLine),IntPtr.Zero,IntPtr.Zero,false,ExtendedStartupInfoPresent,IntPtr.Zero,null,ref startup,out info)) {
                var error=new System.ComponentModel.Win32Exception();Dispose();throw error;
            }
            process=info.hProcess;thread=info.hThread;
        }

        public void Begin() {
            var reader=new Thread(ReadLoop) { IsBackground=true,Name="Abyssa terminál – čtení" };reader.Start();
            var waiter=new Thread(delegate() {
                WaitForSingleObject(process,0xFFFFFFFF);
                var exited=Exited;if(exited!=null) exited();
                Dispose();   // program skončil → zavřít pseudokonzoli, aby čtení doběhlo
            }) { IsBackground=true,Name="Abyssa terminál – konec" };
            waiter.Start();
        }

        void ReadLoop() {
            var decoder=Encoding.UTF8.GetDecoder();   // drží rozpůlené znaky (UTF-8 má víc bajtů) mezi dvěma čteními
            var bytes=new byte[65536];var chars=new char[65537];
            try {
                while(true) {
                    int n=output.Read(bytes,0,bytes.Length);
                    if(n<=0) break;
                    int c=decoder.GetChars(bytes,0,n,chars,0);
                    var handler=Output;
                    if(c>0 && handler!=null) handler(new string(chars,0,c));
                }
            } catch(IOException) { } catch(ObjectDisposedException) { }
        }

        public void Write(string text) {
            var stream=input;if(stream==null) return;
            try { byte[] data=Encoding.UTF8.GetBytes(text);stream.Write(data,0,data.Length);stream.Flush(); }
            catch(IOException) { } catch(ObjectDisposedException) { }
        }

        public void Resize(int cols,int rows) { if(console!=IntPtr.Zero && disposed==0) ResizePseudoConsole(console,Size(cols,rows)); }

        public void Dispose() {
            if(Interlocked.Exchange(ref disposed,1)!=0) return;
            // Pořadí podle dokumentace Microsoftu: nejdřív pseudokonzole (ukončí program), pak roury a ostatní.
            if(console!=IntPtr.Zero) ClosePseudoConsole(console);
            if(input!=null) input.Dispose();
            if(output!=null) output.Dispose();
            if(attributes!=IntPtr.Zero) { DeleteProcThreadAttributeList(attributes);Marshal.FreeHGlobal(attributes); }
            if(process!=IntPtr.Zero) CloseHandle(process);
            if(thread!=IntPtr.Zero) CloseHandle(thread);
        }
    }
}
