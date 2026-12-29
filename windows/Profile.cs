using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// Jak Abyssa a Claude oslovují člověka u počítače.
// Dřív bylo v textech pro Clauda natvrdo křestní jméno autora – u kolegy by Claude psal „<autor> z pultu Abyssy“ a ptal se autora
// (příprava na sdílení s kolegy, 7. 12. 2026). Jméno je v %LOCALAPPDATA%\Gothelper\jmeno.txt (jeden řádek, první pád),
// čte ho i konektor (connector/connect.py, user_name()). Bez souboru se Abyssa při prvním spuštění zeptá; dokud
// nikdo nic nezadá, píše se „uživatel“. Změna: menu → „Jak tě oslovuji…“.
partial class Abyssa {
    // Plná cesta, ne přes teamFolder (pořadí inicializace statických polí mezi soubory, viz Lang.cs).
    static readonly string userNamePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","jmeno.txt");
    static string userName;

    // Jméno v prvním pádě („Jana“), nebo „uživatel“, když není nastavené.
    internal static string UserName {
        get {
            if(userName==null) userName=ReadSetting(userNamePath)??"";
            return userName.Length>0?userName:"uživatel";
        }
    }

    void AddProfileMenu(Forms.ContextMenuStrip menu) {
        menu.Items.Add("Jak tě oslovuji…",null,delegate { AskUserName(); });
        // První spuštění: zeptat se, až bude Abyssa na ploše (dialog se staví vedle ní).
        if(!File.Exists(userNamePath))
            System.Windows.Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate { AskUserName(true); }));
    }

    void AskUserName(bool first=false) {
        string now=ReadSetting(userNamePath);
        if(string.IsNullOrEmpty(now)) now=ReadSetting(teamNickPath)??"";
        AskLine("Abyssa · oslovení","Jak ti mám říkat?\nTohle jméno uvidí Claude ve zprávách z pultu a na kartách s otázkami.",now,
            delegate(string value) { userName=value.Trim();WriteSetting(userNamePath,userName);
                if(first && !bridgeEnabled && !File.Exists(SetupFile("pruvodce"))) OpenSetup(); },
            // Zavřením otázky (i přes Esc) začíná práce: teprve teď pult, a průvodce nastavením se otevře až nad ním.
            closed:delegate { if(first && PultAtStart && !PultOpen) ShowPult(true); });
    }
}

partial class Abyssa {
    Window setupWindow;
    string SetupFile(string name) { return Path.Combine(Path.GetDirectoryName(userNamePath),name+".txt"); }
    // Index označuje další nabídku, nikdy oprávnění ani ověřený účet.
    static readonly string[] setupTopics={"GitHub","kalendář","pošta","prohlížeč"};
    static readonly string[] setupUses={"přečíst stav vybraného pull requestu","najít příští schůzku",
        "najít předmět jedné vybrané zprávy","ověřit nadpis na testovací stránce"};
    int setupNext=-1;
    DateTime setupAfter=DateTime.MaxValue;

    void SaveSetup(int next) {
        setupNext=next;
        WriteSetting(SetupFile("pruvodce"),next.ToString());
        setupAfter=DateTime.UtcNow.AddMinutes(20);
        WriteSetting(SetupFile("pruvodce-cas"),setupAfter.Ticks.ToString());
    }
    void GuideSetup(HashSet<string> live) {
        if(setupNext<0) {
            int n;long ticks;
            setupNext=int.TryParse(ReadSetting(SetupFile("pruvodce")),out n) && n>=0?n:setupTopics.Length;
            if(long.TryParse(ReadSetting(SetupFile("pruvodce-cas")),out ticks) && ticks>0 && ticks<DateTime.MaxValue.Ticks)
                setupAfter=new DateTime(ticks,DateTimeKind.Utc);
        }
        if(setupWindow!=null || setupNext>=setupTopics.Length || DateTime.UtcNow<setupAfter ||
           !sessions.Values.Any(s=>s.Changed>=bridgeStarted && s.PromptStamp>0) || agentCount>0 || agentWaiting) return;
        int topic=setupNext;
        var hint=Hint(live,"setup-"+topic,3,T("Chceš připojit: {0}? Claude by pak mohl {1}.",T(setupTopics[topic]),T(setupUses[topic])));
        if(hint==null) return;
        hint.Actions.Add(new KeyValuePair<string,Action>(T("Ukázat"),delegate { OpenSetup(topic); }));
        hint.Actions.Add(new KeyValuePair<string,Action>(T("Přeskočit"),delegate { SaveSetup(topic+1); }));
        hint.Actions.Add(new KeyValuePair<string,Action>(T("Už nenabízet"),delegate { SaveSetup(setupTopics.Length); }));
    }

    static void SetupText(Panel panel,string text,bool title=false) {
        text=T(text);
        panel.Children.Add(new TextBlock { Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,7,0,3),
            FontSize=title?16:14,FontWeight=title?FontWeights.SemiBold:FontWeights.Normal,
            Foreground=title?Brushes.PaleGreen:Brushes.WhiteSmoke });
    }
    static void SetupButton(Panel panel,string label,Action action) {
        var b=new Button { Content=T(label),Margin=new Thickness(0,5,8,2),Padding=new Thickness(10,5,10,5) };
        b.Click+=delegate { action(); };
        panel.Children.Add(b);
    }
    static void SetupCopy(Panel panel,string value) {
        var box=new TextBox { Text=value,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(6),FontSize=14 };
        panel.Children.Add(box);
        var row=new WrapPanel();
        panel.Children.Add(row);
        var result=new TextBlock { VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.PaleGreen };
        SetupButton(row,"Kopírovat",delegate {
            try { Clipboard.SetText(value);result.Text=T("Zkopírováno"); }
            catch(System.Runtime.InteropServices.ExternalException) { box.Focus();box.SelectAll();result.Text=T("Stiskni Ctrl+C"); }
        });
        row.Children.Add(result);
    }
    static string SetupQuote(string path) { return "'"+path.Replace("'","'\"'\"'")+"'"; }
    void OpenSetup(int topic=-1) {
        ClaudeDiscovery.Translate=T;
        if(setupWindow!=null) { setupWindow.WindowState=WindowState.Normal;setupWindow.Activate();return; }
        var body=new StackPanel { Margin=new Thickness(20,12,20,20) };
        var scroll=new ScrollViewer { Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        var win=setupWindow=new Window { Title=T("Abyssa · První nastavení a připojení"),Width=610,Height=690,
            MaxWidth=SystemParameters.WorkArea.Width,MaxHeight=SystemParameters.WorkArea.Height,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Content=scroll,
            Background=new SolidColorBrush(Color.FromRgb(20,29,30)) };
        var timer=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
        win.Closed+=delegate { timer.Stop();setupWindow=null; };
        var pages=new ComboBox { FontSize=16,Padding=new Thickness(6) };
        pages.Items.Add("1   Claude Code");
        foreach(string name in setupTopics) pages.Items.Add((pages.Items.Count+1)+"   "+T(name));
        body.Children.Add(pages);
        var page=new StackPanel();
        body.Children.Add(page);
        var footer=new WrapPanel();
        body.Children.Add(footer);
        SetupButton(footer,"Později",delegate { if(setupNext>=0 && setupNext<setupTopics.Length) SaveSetup(setupNext);win.Close(); });
        SetupButton(footer,"Vypnout další nabídky",delegate { SaveSetup(setupTopics.Length);win.Close(); });
        pages.SelectionChanged+=delegate {
            timer.Stop();page.Children.Clear();scroll.ScrollToTop();
            int i=pages.SelectedIndex-1;
            if(i<0) {
                SetupClaudePage(page,timer,win);
                return;
            }
            SetupText(page,T("Chceš {0}?",T(setupUses[i])),true);
            SetupText(page,"Zkopíruj zadání do připojeného Clauda. Přihlášení proveď přímo u služby. Hesla ani tokeny do chatu neposílej.");
            SetupCopy(page,"Pomoz mi v Abysse zapojit "+setupTopics[i]+". Použij mcp__gothelper__profile pro čtení katalogu a profilu. Nejdřív ověř stávající připojení. Ptej se po jednom kroku, vysvětli oprávnění a před každou změnou si vyžádej souhlas. Po mém potvrzení zkus pouze "+setupUses[i]+".");
            SetupText(page,"Pokračování jen posune další nabídku. Připojení ověř s Claudem.");
            SetupButton(page,i+1==setupTopics.Length?"Dokončit nabídky":T("Příště nabídnout: {0}",T(setupTopics[i+1])),delegate { SaveSetup(i+1);win.Close(); });
        };
        pages.SelectedIndex=topic+1;
        win.Show();win.Activate();
    }

    void AddSetupScan(StackPanel page,ComboBox env,Window win) {
        var row=new WrapPanel();
        page.Children.Add(row);
        var scan=new Button { Content=T("Najít Clauda v počítači"),Padding=new Thickness(10,5,10,5),Margin=new Thickness(0,5,8,2) };
        row.Children.Add(scan);
        SetupText(page,"Hledání může spustit distribuce WSL. V jejich Bashi a v běžících místních kontejnerech ověří dostupnost příkazu claude. Nic neinstaluje.");
        var report=new TextBlock { Foreground=Brushes.PaleGreen,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,6) };
        page.Children.Add(report);
        scan.Click+=delegate {
            scan.IsEnabled=false;
            report.Text=T("Kontroluji Windows, WSL a Docker…");
            var ui=win.Dispatcher;
            var cancel=new System.Threading.CancellationTokenSource();
            RoutedEventHandler stop=delegate { cancel.Cancel(); };
            scan.Unloaded+=stop;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                var notes=new List<string>();
                var targets=new List<ClaudeDiscovery.Target>();
                try {
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    string wsl=Path.Combine(Environment.SystemDirectory,"wsl.exe");
                    string docker=ClaudeDiscovery.FindExe("docker.exe");
                    bool windows=ClaudeDiscovery.FindExe("claude.exe")!=null || ClaudeDiscovery.FindExe("claude.cmd")!=null;
                    targets=ClaudeDiscovery.Scan(delegate(string tool,string args) {
                        if(cancel.IsCancellationRequested) return null;
                        return ClaudeDiscovery.Run(tool=="docker"?docker:wsl,args,25000-(int)clock.ElapsedMilliseconds);
                    },windows,notes);
                    if(clock.ElapsedMilliseconds>=24900) notes.Add("Čas vypršel. Některá prostředí se nestihla ověřit.");
                } catch(Exception) { notes.Add("Kontrola se nezdařila. Vyber prostředí ručně."); }
                if(cancel.IsCancellationRequested || ui.HasShutdownStarted) return;
                ui.BeginInvoke(new Action(delegate {
                    if(cancel.IsCancellationRequested || setupWindow!=win || !page.Children.Contains(report)) return;
                    scan.Unloaded-=stop;
                    scan.IsEnabled=true;
                    scan.Content=T("Hledat znovu");
                    row.Children.Clear();row.Children.Add(scan);
                    foreach(var item in targets) {
                        var target=item;
                        SetupButton(row,target.Label,delegate {
                            if(target.Kind==0) WriteSetting(SetupFile("claude-wsl"),target.Distro);
                            env.Tag=target;
                            if(env.SelectedIndex==target.Kind) env.SelectedIndex=-1;
                            env.SelectedIndex=target.Kind;
                        });
                    }
                    report.Text=(targets.Count>0?T("Vyber nalezené prostředí výše."):T("Claude se nepotvrdil. Vyber prostředí ručně, pokud ho spouštíš jiným způsobem."))+
                        "\n"+string.Join(" ",notes);
                }));
            });
        };
    }

    void SetupClaudePage(StackPanel page,DispatcherTimer timer,Window win) {
        SetupText(page,"Kde spouštíš příkaz claude?",true);
        var env=new ComboBox { FontSize=14,Padding=new Thickness(5) };
        env.Items.Add(T("Ve WSL přímo v Linuxu"));
        env.Items.Add(T("Uvnitř Docker kontejneru"));
        env.Items.Add(T("Přímo ve Windows (PowerShell)"));
        AddSetupScan(page,env,win);
        page.Children.Add(env);
        var enabled=new CheckBox { Content=T("Místní konektor pro Claude Code"),IsChecked=bridgeEnabled,
            Foreground=Brushes.White,Margin=new Thickness(0,10,0,2),FontSize=15 };
        page.Children.Add(enabled);
        SetupText(page,"Konektor čte místní stav relací včetně začátku zadání. Síť ani ovládání plochy tím nezapínáš.");
        var instructions=new StackPanel();
        page.Children.Add(instructions);
        var status=new TextBlock { TextWrapping=TextWrapping.Wrap,Foreground=Brushes.PaleGreen,FontSize=14,Margin=new Thickness(0,8,0,3) };
        page.Children.Add(status);
        var done=new WrapPanel();
        page.Children.Add(done);
        SetupButton(done,"Otevřít pult",delegate { win.Close();ShowPult(); });
        SetupButton(done,"Nabízet další propojení od GitHubu",delegate { SaveSetup(0);win.Close(); });
        string challenge="",verified=null;
        Action refresh=delegate {
            var match=sessions.Values.FirstOrDefault(s=>s.Prompt==challenge && s.Changed>=bridgeStarted);
            if(!bridgeEnabled) verified=null;
            else if(match!=null) verified=match.Cwd;
            done.IsEnabled=verified!=null;
            status.Text=!bridgeEnabled?T("Zapni místní konektor."):
                verified==null?T("Čekám na zkušební zprávu. Pokud nedorazí, ověř v nové session /hooks (connect.py) a /mcp (gothelper)."):
                T("Zpráva dorazila z {0}. Hook funguje. Spojení MCP ověř zvlášť přes /mcp.",verified);
        };
        enabled.Click+=delegate {
            bool on=enabled.IsChecked==true;
            string file=SetupFile("claude-bridge"),value=on?"on":"off";
            WriteSetting(file,value);
            if(ReadSetting(file)!=value) { enabled.IsChecked=bridgeEnabled;MessageBox.Show(win,T("Nastavení se nepodařilo uložit."));return; }
            EnableBridge(on);refresh();
        };
        env.SelectionChanged+=delegate {
            if(env.SelectedIndex<0) return;
            var target=env.Tag as ClaudeDiscovery.Target;
            env.Tag=null;
            instructions.Children.Clear();verified=null;
            int choice=env.SelectedIndex;
            WriteSetting(SetupFile("claude-prostredi"),choice.ToString());
            string script=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\connector\connect.py"));
            string command=null;
            SetupText(instructions,"1 · Připoj projekt",true);
            SetupText(instructions,"Otevři terminál ve složce projektu, kde funguje claude a Python 3.8+. Instalace přidá místní hooky a MCP, může doplnit stavový řádek a aktualizuje sdílený ~/.gothelper. Pokud už projekt funguje, přejdi k testu.");
            if(!File.Exists(script)) SetupText(instructions,T("Chybí {0}. Rozbal celý balíček včetně složky connector.",script));
            else if(choice==1) {
                if(target!=null && target.Kind==1) {
                    SetupText(instructions,"Vybrán kontejner "+target.Container+". Po nastavení sdílených složek otevři jeho terminál "+
                        (target.Distro==""?"z PowerShellu":"z WSL · "+target.Distro)+" a přejdi do projektu.");
                    SetupCopy(instructions,"docker "+(target.Distro==""?ClaudeDiscovery.Pipe:ClaudeDiscovery.Socket)+"exec -it "+target.Container+" sh");
                }
                SetupText(instructions,"Pouze pro důvěryhodný kontejner. Připoj "+Path.GetDirectoryName(script)+" jen pro čtení do /abyssa/connector a "+bridgeDir+" pro zápis do /abyssa/data/bridge. Nastav v kontejneru GOTHELPER_BRIDGE_DIR=/abyssa/data/bridge. Instalaci i claude spusť uvnitř pod stejným uživatelem. Nový Claude spouští jen WSL.");
                command="if [ \"$GOTHELPER_BRIDGE_DIR\" != /abyssa/data/bridge ]; then echo 'Nastav GOTHELPER_BRIDGE_DIR=/abyssa/data/bridge v kontejneru.' >&2; false; "+
                    "elif [ ! -r /abyssa/connector/connect.py ]; then echo 'Chybí složka connector v /abyssa/connector.' >&2; false; "+
                    "elif [ ! -r /abyssa/data/bridge/status.txt ]; then echo 'Zapni místní konektor a ověř připojení složky bridge.' >&2; false; "+
                    "elif [ ! -w /abyssa/data/bridge ] || [ ! -w /abyssa/data ]; then echo 'Chybí právo zápisu do /abyssa/data nebo bridge.' >&2; false; "+
                    "else python3 /abyssa/connector/connect.py";
            } else if(choice==2) {
                SetupText(instructions,"Použij PowerShell. Novou relaci spusť ručně příkazem claude.");
                command="py -3 '"+script.Replace("'","''")+"'";
            } else {
                string distro=ReadSetting(SetupFile("claude-wsl"));
                if(ClaudeDiscovery.ValidName(distro)) {
                    SetupText(instructions,T("Pro složky Windows použije Nový Claude distribuci {0}. Otevři ji z PowerShellu a přejdi do projektu.",distro));
                    SetupCopy(instructions,"wsl.exe -d "+distro);
                    SetupButton(instructions,"Vrátit automatický výběr WSL",delegate {
                        WriteSetting(SetupFile("claude-wsl"),"");env.SelectedIndex=-1;env.SelectedIndex=0;
                    });
                }
                SetupText(instructions,"Použij stejnou distribuci WSL jako pro projekt. Pokud claude funguje až po docker exec, vyber Docker.");
                command="python3 \"$(wslpath -u "+SetupQuote(script)+")\"";
            }
            if(command!=null) SetupCopy(instructions,command+" install --bez-skills"+(choice==1?"; fi":""));
            SetupText(instructions,"2 · Ověř nové spojení",true);
            SetupText(instructions,"Po instalaci spusť ve stejné složce novou session příkazem claude a vlož do ní tuto zprávu. Samotné spuštění terminálu nestačí.");
            challenge=T("Odpověz pouze OK bez použití nástrojů. Test Abyssy ")+Guid.NewGuid().ToString("N").Substring(0,10);
            SetupCopy(instructions,challenge);
            refresh();
        };
        int saved;
        env.SelectedIndex=int.TryParse(ReadSetting(SetupFile("claude-prostredi")),out saved) && saved>=0 && saved<=2?saved:0;
        EventHandler check=null;
        check=delegate {
            if(!page.Children.Contains(status)) { timer.Tick-=check;return; }
            refresh();
        };
        timer.Tick+=check;timer.Start();
    }
}

// Samostatně testovatelné bez spuštění postavy. Názvy z výpisů nejsou příkazy.
internal static class ClaudeDiscovery {
    // Překlad hlášek dodá aplikace (OpenSetup); sama třída na zbytku Abyssy nezávisí, aby šla testovat zvlášť.
    internal static Func<string,string> Translate=s=>s;
    internal sealed class Target {
        internal int Kind;
        internal string Distro="", Container="", Id="", Label;
        public override string ToString() { return Label; }
    }
    internal const string Pipe="--host npipe:////./pipe/docker_engine ";
    internal const string Socket="--host unix:///var/run/docker.sock ";
    internal static bool ValidName(string s) {
        return s!=null && System.Text.RegularExpressions.Regex.IsMatch(s,@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,127}\z");
    }
    static string[] Lines(string s) {
        return (s??"").Replace("\0","").TrimStart('\ufeff').Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
    }
    internal static string FindExe(string file) {
        foreach(string dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')) {
            string root=dir.Trim().Trim('"');
            if(root.Length<3 || root[1]!=':' || root[2]!='\\') continue;
            try {
                string path=Path.Combine(root,file);
                if(File.Exists(path)) return path;
            } catch(ArgumentException) {}
        }
        return null;
    }
    internal static string Run(string file,string args,int timeout) {
        if(timeout<100 || file==null) return null;
        try {
            var info=new System.Diagnostics.ProcessStartInfo(file,args) {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,
                WorkingDirectory=Environment.SystemDirectory,StandardOutputEncoding=System.Text.Encoding.UTF8 };
            info.EnvironmentVariables.Remove("DOCKER_CONTEXT");
            info.EnvironmentVariables.Remove("DOCKER_HOST");
            using(var p=System.Diagnostics.Process.Start(info)) {
                p.StandardInput.Close();
                p.BeginErrorReadLine();
                var result=p.StandardOutput.ReadToEndAsync();
                if(!p.WaitForExit(Math.Min(timeout,5000))) { p.Kill();return null; }
                return p.ExitCode==0 && result.Wait(500)?result.Result:null;
            }
        } catch(System.ComponentModel.Win32Exception) {} catch(InvalidOperationException) {}
          catch(IOException) {} catch(AggregateException) {}
        return null;
    }
    internal static List<Target> Scan(Func<string,string,string> run,bool windows,List<string> notes) {
        var found=new List<Target>();
        if(windows) found.Add(new Target { Kind=2,Label="Windows · Claude v PATH" });
        var ids=new HashSet<string>();
        Action<string> docker=delegate(string distro) {
            string host=distro==""?"Windows":distro;
            string tool=distro==""?"docker":"wsl";
            string prefix=distro==""?Pipe:"-d "+distro+" -- docker "+Socket;
            string listing=run(tool,prefix+"ps --no-trunc --format \"{{.ID}} {{.Names}}\"");
            if(listing==null) { notes.Add("Docker ("+host+")"+Translate(" není dostupný."));return; }
            int checkedCount=0,unavailable=0;
            foreach(string row in Lines(listing)) {
                string[] parts=row.Trim().Split(' ');
                if(parts.Length!=2 || !System.Text.RegularExpressions.Regex.IsMatch(parts[0],@"\A[0-9a-f]{64}\z") || !ValidName(parts[1]) || ids.Contains(parts[0])) continue;
                if(checkedCount>=20) { notes.Add("Docker ("+host+") zkontroloval prvních 20 kontejnerů.");break; }
                checkedCount++;
                string response=run(tool,prefix+"exec "+parts[0]+" sh -c \"command -v claude >/dev/null && echo ABYSSA_CLI\"");
                if(!Lines(response).Contains("ABYSSA_CLI")) { unavailable++;continue; }
                ids.Add(parts[0]);
                found.Add(new Target { Kind=1,Distro=distro,Container=parts[1],Id=parts[0],
                    Label="Docker · "+parts[1]+" ("+host+")" });
            }
            if(unavailable>0) notes.Add("Docker ("+host+") · bez potvrzeného Clauda: "+unavailable+".");
            if(string.IsNullOrWhiteSpace(listing)) notes.Add("Docker ("+host+") nemá běžící kontejnery.");
        };
        string list=run("wsl","--list --quiet");
        var distros=Lines(list).Select(s=>s.Trim()).Where(s=>ValidName(s) &&
            !s.StartsWith("docker-desktop",StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
        if(distros.Count==0) notes.Add(Translate("Nenašla jsem běžnou distribuci WSL."));
        foreach(string d in distros) {
            string cli=run("wsl","-d "+d+" -- bash -lc \"command -v claude >/dev/null && echo ABYSSA_CLI\"");
            if(Lines(cli).Contains("ABYSSA_CLI")) found.Add(new Target { Kind=0,Distro=d,Label="WSL · "+d });
            else notes.Add("WSL · "+d+Translate(" – Bash nepotvrdil příkaz claude."));
        }
        docker("");
        foreach(string d in distros) docker(d);
        return found;
    }
}
