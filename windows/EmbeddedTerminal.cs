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
        readonly TextBlock info;
        dynamic web;
        Pty pty;
        bool closed,flushQueued,ended;
        bool syncing,syncAgain;   // srovnání terminálu s cílem právě běží / má se po doběhnutí zopakovat
        int syncMisses;           // kolikrát za sebou se WSL neozvalo včas
        string clientMark;        // volba tmuxu, kam si náš klient při připojení zapsal číslo svého procesu (Start)
        int cols=120,rows=30;
        readonly StringBuilder pending=new StringBuilder();

        public EmbeddedTerminal(string distro,string target,bool existing) {
            Distro=distro;this.target=target;this.existing=existing;
            View=new DockPanel { Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0f,0x0d,0x14)) };
            info=new TextBlock { Text=T("Připravuji terminál (WebView2)…"),Margin=new Thickness(12),TextWrapping=TextWrapping.Wrap,
                Foreground=System.Windows.Media.Brushes.Gainsboro };
            View.Children.Add(info);
        }

        public bool Closed { get { return closed; } }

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
            target=newTarget;syncMisses=0;
            draft=false;lastInput=DateTime.MinValue;   // rozepsané bylo v předchozí session, ne v téhle
            Sync();
        }

        // Srovná terminál s cílem: co je na stole, musí být session, ke které vede zlatá dráha od svitku.
        // Příkaz běží vždy jen jeden a po doběhnutí se zkontroluje, jestli se cíl mezitím nezměnil. Dřív každé přepnutí pustilo
        // vlastní wsl.exe (start trvá 200–300 ms, pokaždé jinak) a klik na svitek přepíná často dvakrát hned po sobě
        // (stisk myši = session, kterou pult ukazuje; puštění = kliknutá). Když první příkaz doběhl až druhý, zůstal
        // v terminálu někdo jiný než na svitku a už se to nesrovnalo (22. 12. 2026).
        void Sync() {
            if(closed || web==null) return;
            if(pty==null || ended) { Start(cols,rows);return; }
            if(syncing) { syncAgain=true;return; }
            syncing=true;syncAgain=false;
            var current=pty;string wanted=target,script=SwitchScript("abyssa",clientMark,wanted);
            Task.Run((Action)delegate {
                int code=RunTmux(script);
                View.Dispatcher.BeginInvoke((Action)delegate {
                    syncing=false;
                    if(closed) return;
                    if(syncAgain || wanted!=target || pty!=current) { syncAgain=false;if(!ended) Sync();else if(wanted!=target) Start(cols,rows);return; }
                    if(code<0) { if(++syncMisses<3) Sync();return; }   // WSL neodpovědělo: zkusit znovu, ale ne donekonečna
                    syncMisses=0;
                    if(code!=0) Start(cols,rows);   // náš klient nebo přepnutí selhalo → připojit znovu
                });
            });
        }

        // Přepne na panel jen klienta, který patří tomuto terminálu (podle čísla procesu, ne podle tty: tty po skončeném
        // klientovi dostane klidně jiné okno). Na zápis čísla po připojení chvíli počká. 0 = klient panel opravdu ukazuje.
        // server = jméno serveru tmuxu; test tests/stul_shoda_check.py ho pouští nad vlastním.
        internal static string SwitchScript(string server,string mark,string pane) {
            string tmux="tmux -L "+server+" ";
            return "for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15; do p=$("+tmux+"show -gqv "+mark+"); [ -n \"$p\" ] && break; sleep 0.2; done; "+
                "[ -n \"$p\" ] || exit 1; on() { "+tmux+"list-clients -F '#{client_pid} #{pane_id}' | grep -qx \"$p "+pane+"\"; }; on && exit 0; "+
                "c=$("+tmux+"list-clients -F '#{client_pid} #{client_tty}' | sed -n \"s/^$p //p\"); [ -n \"$c\" ] || exit 1; "+
                tmux+"switch-client -c \"$c\" -t '"+pane+"' || exit 1; on";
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

        // Spustí příkaz tmuxu ve WSL a počká na výsledek (nejvýš 10 s): 0 = povedlo se, jinak tmux skončil chybou.
        // Nejde-li wsl.exe spustit nebo nestihne doběhnout, vrátí -1 (nevíme → nic nepřepojovat). Volat mimo vlákno okna.
        int RunTmux(string script) {
            try {
                var start=new System.Diagnostics.ProcessStartInfo("wsl.exe",(Distro.Length>0?"-d "+Distro+" ":"")+"-e sh -c \""+script.Replace("\"","\\\"")+"\"") {
                    UseShellExecute=false,CreateNoWindow=true };
                using(var process=System.Diagnostics.Process.Start(start)) {
                    if(!process.WaitForExit(10000)) { process.Kill();return -1; }   // opožděný příkaz by přepnul na starý cíl
                    return process.ExitCode;
                }
            } catch(Exception) { return -1; }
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
            if(kind=='i') { NoteInput(body);if(pty!=null && !ended) pty.Write(body); }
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
            var old=pty;pty=null;ended=false;
            clientMark="@abyssa-klient-"+Guid.NewGuid().ToString("N");   // každé připojení má svou, ať se terminály nepřepisují
            if(old!=null) Task.Run((Action)old.Dispose);
            // tmux -u = vždy UTF-8 (wsl -e nespouští přihlašovací shell, takže LANG může chybět a diakritika by se rozpadla).
            // new-session -A = připojit se k existující session, jinak ji založit; attach -t = jen k existující (stůl velínu).
            // source-file = konfigurace platí i pro už běžící server; clientMark = číslo procesu tohoto klienta pro Sync.
            string conf=WslPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"terminal","abyssa-tmux.conf"));
            string command="wsl.exe"+(Distro.Length>0?" -d "+Distro:"")+" --cd ~ -e tmux -u -L abyssa -f \""+conf+"\" "+
                (existing?"attach -t "+target:"new-session -A -s "+target)+
                " ; source-file \""+conf+"\" ; set -gF "+clientMark+" \"#{client_pid}\"";
            Pty created;
            try { created=new Pty(command,c,r); }
            catch(Exception ex) { Fail("Nepodařilo se spustit WSL v pseudokonzoli: "+ex.Message);return; }
            pty=created;
            created.Output+=OnOutput;
            created.Exited+=delegate { View.Dispatcher.BeginInvoke((Action)delegate {
                if(closed || pty!=created) return;
                ended=true;
                Post("\r\n\x1b[2m[odpojeno – session v tmuxu běží dál, pokud neskončila; přepni v pultu na session nebo okno zavři a otevři znovu]\x1b[0m\r\n");
            }); };
            created.Begin();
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
