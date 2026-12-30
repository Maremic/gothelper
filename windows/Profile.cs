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
// čte ho i konektor (connector/connect.py, user_name()). Bez souboru se Abyssa při prvním spuštění zeptá (úvodní dotazník, Dotaznik.cs); dokud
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
    }

    // Uložené jméno, jinak přezdívka z týmu jako návrh.
    static string NameNow { get { string now=ReadSetting(userNamePath);return string.IsNullOrEmpty(now)?ReadSetting(teamNickPath)??"":now; } }
    static void SaveUserName(string value) { userName=value.Trim();WriteSetting(userNamePath,userName); }
    void AskUserName() {
        AskLine("Abyssa · oslovení","Jak ti mám říkat?\nTohle jméno uvidí Claude ve zprávách z pultu a na kartách s otázkami.",NameNow,SaveUserName);
    }
}

partial class Abyssa {
    Window setupWindow;
    string SetupFile(string name) { return Path.Combine(Path.GetDirectoryName(userNamePath),name+".txt"); }
    // Index označuje další nabídku, nikdy oprávnění ani ověřený účet.
    // Samo se nabízejí jen první čtyři (setupOffered). Další jsou v seznamu stránek a v posledním kroku dotazníku (Dotaznik.cs);
    // kdo nabídky dokončil nebo vypnul, má uložené číslo 4, takže nová položka na konci ho znovu neobtěžuje.
    const int setupOffered=4;
    static readonly string[] setupTopics={"GitHub","kalendář","pošta","prohlížeč","Slack","pult v mobilu"};
    static readonly string[] setupUses={"přečíst stav vybraného pull requestu","najít příští schůzku",
        "najít předmět jedné vybrané zprávy","ověřit nadpis na testovací stránce","najít jednu zprávu ve vybraném kanálu","otevřít pult v prohlížeči telefonu"};
    const int setupPhone=5;
    int setupShown=-1;   // stránka, se kterou je okno připojení otevřené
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
            setupNext=int.TryParse(ReadSetting(SetupFile("pruvodce")),out n) && n>=0?n:setupOffered;
            if(long.TryParse(ReadSetting(SetupFile("pruvodce-cas")),out ticks) && ticks>0 && ticks<DateTime.MaxValue.Ticks)
                setupAfter=new DateTime(ticks,DateTimeKind.Utc);
        }
        if(setupWindow!=null || setupNext>=setupOffered || DateTime.UtcNow<setupAfter ||
           !sessions.Values.Any(s=>s.Changed>=bridgeStarted && s.PromptStamp>0) || agentCount>0 || agentWaiting) return;
        int topic=setupNext;
        var hint=Hint(live,"setup-"+topic,3,T("Chceš připojit: {0}? Claude by pak mohl {1}.",T(setupTopics[topic]),T(setupUses[topic])));
        if(hint==null) return;
        hint.Actions.Add(new KeyValuePair<string,Action>(T("Ukázat"),delegate { OpenSetup(topic); }));
        hint.Actions.Add(new KeyValuePair<string,Action>(T("Přeskočit"),delegate { SaveSetup(topic+1); }));
        hint.Actions.Add(new KeyValuePair<string,Action>(T("Už nenabízet"),delegate { SaveSetup(setupOffered); }));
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
    // search = člověk právě klikl na „Připojit Claude Code“: hledání začne samo a jediný nález se rovnou vybere.
    void OpenSetup(int topic=-1,bool search=false) {
        ClaudeDiscovery.Translate=T;
        if(setupWindow!=null && setupShown==topic) { setupWindow.WindowState=WindowState.Normal;setupWindow.Activate();return; }
        if(setupWindow!=null) setupWindow.Close();   // otevřená je jiná stránka
        setupShown=topic;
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
        SetupButton(footer,"Později",delegate { if(setupNext>=0 && setupNext<setupOffered) SaveSetup(setupNext);win.Close(); });
        SetupButton(footer,"Vypnout další nabídky",delegate { SaveSetup(setupOffered);win.Close(); });
        pages.SelectionChanged+=delegate {
            timer.Stop();page.Children.Clear();scroll.ScrollToTop();
            int i=pages.SelectedIndex-1;
            if(i<0) {
                SetupClaudePage(page,timer,win,search);search=false;
                return;
            }
            SetupText(page,T("Chceš {0}?",T(setupUses[i])),true);
            SetupText(page,"Zkopíruj zadání do připojeného Clauda. Přihlášení proveď přímo u služby. Hesla ani tokeny do chatu neposílej.");
            SetupCopy(page,i==setupPhone?
                T("Pomoz mi zapojit pult Abyssy v mobilu podle návodu {0}. Ptej se po jednom kroku, vysvětli, kdo se k pultu dostane, a před každou změnou si vyžádej souhlas. Začni režimem jen ke čtení.",
                    "https://github.com/Maremic/gothelper/blob/main/docs/"+(Language=="cs"?"webovy-pult.md":"en/web-panel.md")):
                T("Pomoz mi v Abysse zapojit: {0}. Použij mcp__gothelper__profile pro čtení katalogu a profilu. Nejdřív ověř stávající připojení. Ptej se po jednom kroku, vysvětli oprávnění a před každou změnou si vyžádej souhlas. Po mém potvrzení zkus pouze {1}.",
                    T(setupTopics[i]),T(setupUses[i])));
            if(i>=setupOffered) return;
            SetupText(page,"Pokračování jen posune další nabídku. Připojení ověř s Claudem.");
            SetupButton(page,i+1==setupOffered?"Dokončit nabídky":T("Příště nabídnout: {0}",T(setupTopics[i+1])),delegate { SaveSetup(i+1);win.Close(); });
        };
        pages.SelectedIndex=topic+1;
        win.Show();win.Activate();
    }

    void AddSetupScan(StackPanel page,ComboBox env,Window win,bool auto) {
        var row=new WrapPanel();
        page.Children.Add(row);
        var scan=new Button { Content=T("Najít Clauda v počítači"),Padding=new Thickness(10,5,10,5),Margin=new Thickness(0,5,8,2) };
        row.Children.Add(scan);
        SetupText(page,"Hledání může spustit distribuce WSL. Ve Windows, v distribucích a v běžících místních kontejnerech zkusí spustit claude, zjistí verzi Pythonu a jestli je účet přihlášený. Nic neinstaluje a údaje o účtu nečte ven.");
        var report=new TextBlock { Foreground=Brushes.PaleGreen,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,6) };
        page.Children.Add(report);
        var fixes=new StackPanel();   // příkazy k opravě nálezů, ke zkopírování
        page.Children.Add(fixes);
        scan.Click+=delegate {
            scan.IsEnabled=false;
            int before=env.SelectedIndex;
            fixes.Children.Clear();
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
                    bool inPath;
                    string claude=ClaudeDiscovery.FindWindowsClaude(out inPath);
                    targets=ClaudeDiscovery.Scan(delegate(string tool,string args) {
                        if(cancel.IsCancellationRequested) return null;
                        if(tool=="docker" && docker==null) return ClaudeDiscovery.NoDocker;
                        string exe=tool=="docker"?docker:tool=="wsl"?wsl:tool=="claude"?claude:ClaudeDiscovery.FindExe(tool+".exe");
                        // Nepřihlášený claude auth status skončí kódem 1, i to je odpověď.
                        return ClaudeDiscovery.Run(exe,args,25000-(int)clock.ElapsedMilliseconds,args=="auth status");
                    },claude!=null,inPath,notes);
                    if(clock.ElapsedMilliseconds>=24900) notes.Add(T("Čas vypršel. Některá prostředí se nestihla ověřit."));
                } catch(Exception) { notes.Add(T("Kontrola se nezdařila. Vyber prostředí ručně.")); }
                if(cancel.IsCancellationRequested || ui.HasShutdownStarted) return;
                ui.BeginInvoke(new Action(delegate {
                    if(cancel.IsCancellationRequested || setupWindow!=win || !page.Children.Contains(report)) return;
                    scan.Unloaded-=stop;
                    scan.IsEnabled=true;
                    scan.Content=T("Hledat znovu");
                    row.Children.Clear();row.Children.Add(scan);
                    ShowScan(row,report,fixes,env,targets,notes);
                    // Jen po samočinném hledání: ruční výběr ani zkopírovanou zkušební zprávu nesmí nic přepsat.
                    if(auto && targets.Count==1 && env.SelectedIndex==before) PickTarget(env,targets[0]);
                    auto=false;
                }));
            });
        };
        if(auto) scan.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    void PickTarget(ComboBox env,ClaudeDiscovery.Target target) {
        if(target.Kind==0) WriteSetting(SetupFile("claude-wsl"),target.Distro);
        env.Tag=target;
        if(env.SelectedIndex==target.Kind) env.SelectedIndex=-1;
        env.SelectedIndex=target.Kind;
    }
    // Výsledek hledání: tlačítko pro každé použitelné prostředí, pod nimi co kde chybí a příkazy k opravě.
    void ShowScan(Panel row,TextBlock report,Panel fixes,ComboBox env,List<ClaudeDiscovery.Target> targets,List<string> notes) {
        foreach(var item in targets) {
            var target=item;
            SetupButton(row,target.Label,delegate { PickTarget(env,target); });
        }
        report.Text=(targets.Count>0?T("Vyber nalezené prostředí výše."):T("Claude se nepotvrdil. Vyber prostředí ručně, pokud ho spouštíš jiným způsobem."))+
            string.Concat(notes.Select(n => "\n• "+n.Split('\t')[0]));
        foreach(string fix in notes.Where(n => n.Contains("\t")).Select(n => n.Split('\t')[1]).Distinct()) {
            SetupText(fixes,"Oprava: spusť v terminálu té distribuce a hledej znovu.");
            SetupCopy(fixes,fix);
        }
    }

    void SetupClaudePage(StackPanel page,DispatcherTimer timer,Window win,bool search) {
        AddWslNotice(page,text => SetupText(page,text),SetupButton);
        SetupText(page,"Kde spouštíš příkaz claude?",true);
        var env=new ComboBox { FontSize=14,Padding=new Thickness(5) };
        env.Items.Add(T("Ve WSL přímo v Linuxu"));
        env.Items.Add(T("Uvnitř Docker kontejneru"));
        env.Items.Add(T("Přímo ve Windows (PowerShell)"));
        AddSetupScan(page,env,win,search);
        page.Children.Add(env);
        var enabled=new CheckBox { Content=T("Místní konektor pro Claude Code"),IsChecked=bridgeEnabled,
            Foreground=Brushes.White,Margin=new Thickness(0,10,0,2),FontSize=15 };
        page.Children.Add(enabled);
        SetupText(page,"Konektor čte místní stav relací včetně začátku zadání. Síť ani ovládání plochy tím nezapínáš.");
        var instructions=new StackPanel();
        page.Children.Add(instructions);
        SetupText(page,"Stav připojení",true);
        var status=new StackPanel();
        page.Children.Add(status);
        var done=new WrapPanel();
        page.Children.Add(done);
        SetupButton(done,"Zkusit první úkol",delegate {
            if(env.SelectedIndex==0) { var f=new SetupFacts();SetupRecall(ReadSetting(SetupFile("pripojeni")),SetupKey(0),f);win.Close();OfferFirstTask(f.Distro,f.Cwd);return; }
            // V Dockeru a ve Windows nové session z pultu neotevřeme, zadání si člověk vloží sám.
            try { Clipboard.SetText(FirstTask);MessageBox.Show(win,T("Zadání je ve schránce. Vlož ho do Clauda v ověřeném projektu:")+"\n\n"+FirstTask,"Abyssa"); }
            catch(System.Runtime.InteropServices.ExternalException) { MessageBox.Show(win,FirstTask,"Abyssa"); }
        });
        SetupButton(done,"Otevřít pult",delegate { win.Close();ShowPult(); });
        SetupButton(done,"Nabízet další propojení od GitHubu",delegate { SaveSetup(0);win.Close(); });
        string challenge="";DateTime sent=DateTime.UtcNow;
        ClaudeDiscovery.Probe scanned=null;
        Action refresh=delegate {
            var facts=ReadSetupFacts(env.SelectedIndex,challenge,sent,scanned);
            ShowSetupSteps(status,SetupStepList(facts));
            done.IsEnabled=facts.Bridge && facts.Cwd.Length>0 && !facts.Foreign;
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
            instructions.Children.Clear();
            int choice=env.SelectedIndex;
            // Ověření patří prostředí: po ruční změně se nález z hledání zapomene a uložené ověření platí jen pro stejný klíč.
            scanned=target!=null?target.Found:null;
            if(target!=null && target.Kind==1) WriteSetting(SetupFile("claude-docker"),target.Container);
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
                // Některá Windows nemají spouštěč py. Přednost má příkaz, který hledání opravdu vyzkoušelo.
                string python=target!=null && target.Python.Length>0?target.Python:ClaudeDiscovery.FindExe("py.exe")!=null?"py -3":"python";
                command=python+" '"+script.Replace("'","''")+"'";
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
            SetupText(instructions,"Po instalaci spusť ve stejné složce novou session příkazem claude a vlož do ní tuto zprávu. Když se Claude zeptá, povol mu nástroj gothelper: jen přečte stav Abyssy.");
            // Konektor předává jen prvních 120 znaků zadání, delší zpráva by se nepoznala.
            challenge=T("Zavolej nástroj mcp__gothelper__status a odpověz jen OK. Test Abyssy ")+Guid.NewGuid().ToString("N").Substring(0,10);sent=DateTime.UtcNow;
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
