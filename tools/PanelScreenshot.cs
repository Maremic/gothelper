using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Snímek pultu do README na vymyšlených datech. Sestavuje a pouští ho tools/panel_screenshot.py (tam je i proč).
// Okno stojí mimo obrazovku, neběží žádné časovače ani most ke Claudovi: session, povolení a pomocníci jsou jen tady v kódu.
partial class Abyssa {
    static SessionInfo Sample(string key,string title,string folder,string state,int minutes) {
        DateTime at=DateTime.UtcNow.AddMinutes(-minutes);
        return new SessionInfo { Key=key,Title=title,Folder=folder,Cwd="/home/user/"+folder,Place="/home/user/"+folder+"|main",
            State=state,Activity="",Prompt="",Distro="Ubuntu",Handoff="",HandoffNote="",TmuxPane="%1",Context=30,Changed=at,BriefTime=at };
    }
    internal static void PanelScreenshot(string output,bool cs,string kind) {
        new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        if(kind=="karty-technicka") File.WriteAllText(skinChoicePath,"technicka");
        LoadSkin(AppDomain.CurrentDomain.BaseDirectory);
        var app=new Abyssa(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"abyssa.png"));
        app.frames.Stop();
        Directory.CreateDirectory(app.bridgeDir);
        if(kind.StartsWith("karty")) { app.CardLanguageCheck();Environment.Exit(0); }
        if(kind.StartsWith("jmeno")) { app.IntroCheck(kind.Substring(5),output);Environment.Exit(0); }
        if(kind=="nastaveni") { app.HubCheck();app.OpenHub();Capture(app.hubWindow,output);Environment.Exit(0); }
        if(kind=="barvy") { app.ColorCheck(output);Environment.Exit(0); }
        if(kind=="ruka") { app.BoneCheck(output);Environment.Exit(0); }
        if(kind.StartsWith("napoveda")) { app.HelpCheck();int.TryParse(kind.Substring(8),out app.helpChapter);app.OpenHelp();Capture(app.helpWindow,output);Environment.Exit(0); }
        File.WriteAllText(pultAllPath,"1");       // všechny karty pod sebou, ne po jedné
        File.WriteAllText(workersOpenPath,"1");   // rozbalení pomocníci

        var pay=Sample("a1",cs?"Platba kartou":"Card payments","shop","waiting",3);
        var docs=Sample("a2",cs?"Návod k API":"API guide","docs","idle",6);
        docs.BriefKind="question";
        docs.BriefQuestion=cs?"Příklady v návodu mám napsat v Pythonu, nebo v TypeScriptu?":"Should the examples in the guide be in Python or TypeScript?";
        var search=Sample("a3",cs?"Rychlejší hledání":"Faster search","shop","idle",12);
        search.BriefKind="done";
        search.BriefQuestion=cs?"Hledání má nový index, všech 48 testů prošlo.":"Search has a new index; all 48 tests pass.";
        var lead=Sample("a4",cs?"Přechod na novou verzi":"Framework upgrade","shop","working",1);
        foreach(var s in new[]{pay,docs,search,lead}) app.sessions[s.Key]=s;
        app.openAsks=new List<AskInfo> { new AskInfo { Key="perma1-1",Folder="shop",Created=pay.Changed,
            Options=cs?new[]{"Povolit","Zamítnout"}:new[]{"Allow","Deny"},
            Question=cs?"Spustit příkaz\nPříkaz: npm run test:payments":"Run a command\nCommand: npm run test:payments" } };
        // Pomocníci přes stejný soubor, jaký píše connect.py – čte ho ReadWorkers.
        var lines=new List<string>();
        string[] names=cs?new[]{"Košík","Přihlášení","E-maily"}:new[]{"Cart","Sign-in","Emails"};
        for(int i=0;i<names.Length;i++) {
            string id="sample-worker-"+i,key=SessionKeyOf(id);
            var worker=Sample(key,names[i],"shop",i==0?"idle":"working",4-i);
            if(i==0) worker.BriefKind="done";
            app.sessions[key]=worker;
            lines.Add(string.Join("\t",names[i],"w"+i,id,"/home/user/shop",DateTimeOffset.UtcNow.AddMinutes(-9+i).ToUnixTimeSeconds().ToString()));
        }
        File.WriteAllLines(Path.Combine(app.bridgeDir,"workers-"+lead.Key+".txt"),lines);

        if(kind=="start") { app.LaunchCheck();Capture(app.pult,output,1);Environment.Exit(0); }
        if(kind=="wsl") { app.OpenSetup();Capture(app.setupWindow,output,1.3);Environment.Exit(0); }
        if(kind=="hledani") { app.ScanCheck(output);Environment.Exit(0); }
        if(kind=="pripojeni") { app.SetupCheck(cs,output);Environment.Exit(0); }
        if(kind=="prehlednost") { app.ClarityCheck(cs,pay,docs,search);Capture(app.pult,output,1);Environment.Exit(0); }
        if(kind=="poznamky") { app.NotesCheck(cs,docs,search);Capture(app.changesWindow,output,1.5);Environment.Exit(0); }
        if(kind=="velin") { app.ControlRoom(cs,pay,docs,search);Capture(app.pult,output,1);Environment.Exit(0); }
        app.ShowPult();
        app.pult.Width=700;app.pult.Height=810;
        app.PultFrame();
        Capture(app.pult,output);
        Environment.Exit(0);
    }
    // Stav připojení po krocích (tests/pripojeni_check.py, GH-03): zkušební zpráva → odpověď → MCP → uložené ověření → první úkol.
    void SetupCheck(bool cs,string output) {
        Action<bool,string> need=(ok,what) => { if(!ok) throw new InvalidOperationException(what); };
        Func<SetupFacts,string> states=f => string.Join(",",SetupStepList(f).Select(s => s.State.ToString()));
        // Bez důkazu nic zeleného; vypnutý konektor je problém i se starým ověřením.
        need(states(new SetupFacts { Bridge=true })=="0,0,1,0,0,0","prázdný stav "+states(new SetupFacts { Bridge=true }));
        need(states(new SetupFacts { Cwd="/x",Reply=true,Mcp=true })=="0,0,-1,0,0,0","vypnutý konektor");
        need(states(new SetupFacts { Bridge=true,Scan=new ClaudeDiscovery.Probe { Cli="ok",Python="neni" } })=="1,-1,1,0,0,0","nález bez Pythonu");
        need(states(new SetupFacts { Bridge=true,Cwd="/x",Foreign=true,Reply=true,Mcp=true })=="0,0,1,-1,0,0","cizí prostředí");
        need(states(new SetupFacts { Bridge=true,Cwd="/x" })=="1,1,1,1,0,0","čeká na odpověď");
        need(states(new SetupFacts { Bridge=true,Cwd="/x",Failed=true })=="1,1,1,1,-1,0","chyba odpovědi");
        need(states(new SetupFacts { Bridge=true,Cwd="/x",Reply=true })=="1,1,1,1,1,-1","bez MCP");
        need(states(new SetupFacts { Bridge=true,Cwd="/x",Reply=true,Mcp=true })=="1,1,1,1,1,1","vše");
        // Uložené ověření patří prostředí.
        string saved=SetupRecord("wsl:Ubuntu","/home/user/web","30. 12. 2026",true,true);
        need(SetupRecall(saved,"wsl:Ubuntu",new SetupFacts()) && SetupRecall(saved,"wsl:",new SetupFacts()),"stejné prostředí");
        foreach(string other in new[]{ "wsl:Debian","docker:","docker:app","windows" }) need(!SetupRecall(saved,other,new SetupFacts()),"ověření platí i pro "+other);
        need(!SetupRecall("","windows",new SetupFacts()) && !SetupRecall(null,"windows",new SetupFacts()),"prázdný záznam");
        need(SetupForeign("windows","Ubuntu") && SetupForeign("docker:app","Ubuntu") && SetupForeign("wsl:Debian","Ubuntu") && SetupForeign("wsl:",""),"cizí");
        need(!SetupForeign("windows","") && !SetupForeign("wsl:","Ubuntu") && !SetupForeign("wsl:Ubuntu","Ubuntu"),"vlastní");
        need(SetupMcp(new[]{"k1","/jinde"},"k1","/x") && !SetupMcp(new[]{"k2","/x"},"k1","/x") && SetupMcp(new[]{"","/x"},"k1","/x") && !SetupMcp(new string[0],"k1","/x"),"MCP jiné session");
        foreach(string message in new[]{ T("Zavolej nástroj mcp__gothelper__status a odpověz jen OK. Test Abyssy ") }) need(message.Length+10<=120,"konektor předává jen 120 znaků");
        // Živě: zpráva dorazí, Claude odpoví a zavolá nástroj; po zmizení session zůstane uložené ověření.
        bridgeEnabled=true;WriteSetting(SetupFile("claude-wsl"),"");
        DateTime sent=DateTime.UtcNow.AddMinutes(-1);
        var s1=Sample("test1","Test","web","working",0);s1.Prompt="zkouska";s1.Changed=DateTime.UtcNow.AddSeconds(5);sessions["test1"]=s1;
        need(states(ReadSetupFacts(0,"zkouska",sent,null))=="1,1,1,1,0,0","zpráva dorazila");
        need(states(ReadSetupFacts(2,"zkouska",sent,null))=="0,0,1,-1,0,0","zpráva z WSL potvrdila Windows");
        File.WriteAllText(Path.Combine(bridgeDir,"mcp-overeni.txt"),"test1\n"+s1.Cwd+"\n");s1.State="idle";
        need(states(ReadSetupFacts(0,"zkouska",sent,null))=="1,1,1,1,1,1","odpověď a MCP");
        sessions.Remove("test1");
        var kept=ReadSetupFacts(0,"nova",DateTime.UtcNow,null);
        need(states(kept)=="1,1,1,1,1,1" && kept.Date.Length>0 && kept.Distro=="Ubuntu","uložené ověření "+states(kept));
        WriteSetting(SetupFile("claude-wsl"),"Debian");
        need(states(ReadSetupFacts(0,"nova",DateTime.UtcNow,null))=="0,0,1,0,0,0","po změně distribuce ověření neplatí");
        WriteSetting(SetupFile("claude-wsl"),"");
        // Okno a první úkol na kartě.
        OpenSetup();setupWindow.Height=1250;setupWindow.MaxHeight=1300;setupWindow.UpdateLayout();
        Capture(setupWindow,output,1.2);
        int before=routeTasks.Count;
        OfferFirstTask(kept.Distro,kept.Cwd);
        need(routeTasks.Count==before+1 && routeTasks.Last().Prompt==FirstTask && routeTasks.Last().Folder.EndsWith("/home/user/web"),"první úkol na kartě");
        need(launches.Count==0,"první úkol se sám nespouští");
    }
    // Hledání Clauda v průvodci připojením (tests/hledani_okno_check.py): skutečné hledání doběhne, okno při něm žije a jde ho
    // pustit znovu. Obrázek = připravené nálezy, ať nezávisí na počítači.
    void ScanCheck(string output) {
        Action<bool,string> need=(ok,what) => { if(!ok) throw new InvalidOperationException(what); };
        OpenSetup();
        var page=(Panel)((Panel)((ScrollViewer)setupWindow.Content).Content).Children[1];
        var scan=page.Children.OfType<WrapPanel>().SelectMany(p => p.Children.OfType<Button>()).First(b => (string)b.Content==T("Najít Clauda v počítači"));
        int ticks=0;var frame=new DispatcherFrame();var clock=System.Diagnostics.Stopwatch.StartNew();long last=0,gap=0;
        var watch=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(50) };
        watch.Tick+=delegate {
            ticks++;gap=Math.Max(gap,clock.ElapsedMilliseconds-last);last=clock.ElapsedMilliseconds;
            if(scan.IsEnabled || clock.ElapsedMilliseconds>35000) frame.Continue=false;
        };
        scan.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        need(!scan.IsEnabled,"při hledání nejde spustit druhé");
        watch.Start();Dispatcher.PushFrame(frame);watch.Stop();
        need(scan.IsEnabled && (string)scan.Content==T("Hledat znovu"),"hledání nedoběhlo do 35 s");
        need(gap<2000,"okno při hledání stálo "+gap+" ms");
        var body=new StackPanel { Margin=new Thickness(20) };
        var row=new WrapPanel();var report=new TextBlock { Foreground=Brushes.PaleGreen,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,6) };
        var fixes=new StackPanel();body.Children.Add(row);body.Children.Add(report);body.Children.Add(fixes);
        var notes=new List<string> {
            ClaudeDiscovery.Problem("WSL · Ubuntu",new ClaudeDiscovery.Probe { Cli="domov",Python="neni",Account="ne" }),
            ClaudeDiscovery.Problem("WSL · Debian",new ClaudeDiscovery.Probe { Cli="interaktivni",Path="/home/user/.nvm/versions/node/v22.1.0/bin/claude" }),
            ClaudeDiscovery.Problem("Docker · app (Ubuntu)",new ClaudeDiscovery.Probe { Cli="rozbity",Path="/usr/local/bin/claude" }) };
        ShowScan(row,report,fixes,new ComboBox(),new List<ClaudeDiscovery.Target> { new ClaudeDiscovery.Target { Distro="Ubuntu",Label="WSL · Ubuntu" } },notes);
        need(row.Children.Count==1 && fixes.Children.Count>=2 && !report.Text.Contains("mkdir"),"příkaz k opravě patří do pole ke zkopírování");
        var win=new Window { Content=new ScrollViewer { Content=body },Width=610,Height=400,Left=-20000,WindowStartupLocation=WindowStartupLocation.Manual,ShowActivated=false,ShowInTaskbar=false,Background=setupWindow.Background };
        win.Show();win.UpdateLayout();Capture(win,output,1.3);
    }
    // Poznámky k řádkům změn (tests/poznamky_diff_check.py): poznámky ze dvou souborů jdou do odpovědi jako jedna zpráva,
    // za rozepsaný text a té správné session; nic se samo neodešle a nic se neztratí. Obrázek = okno se dvěma poznámkami.
    void NotesCheck(bool cs,SessionInfo docs,SessionInfo search) {
        Action<bool,string> need=(ok,what) => { if(!ok) throw new InvalidOperationException(what); };
        ShowPult();pult.Width=700;pult.Height=810;PultFrame();pult.UpdateLayout();
        TextBox docsReply=pultRows[docs.Key].Input,searchReply=pultRows[search.Key].Input;
        need(docsReply!=null && docsReply.IsVisible && searchReply!=null,"zkouška má mít dvě session s polem odpovědi");
        docsReply.Text="Rozepsáno.";
        BuildChangesWindow();
        changesWindow.WindowStartupLocation=WindowStartupLocation.Manual;changesWindow.Left=-20000;changesWindow.ShowActivated=false;changesWindow.ShowInTaskbar=false;
        changesKey=docs.Key;changesReply.Visibility=Visibility.Visible;
        string snapshot="@repo\t/home/user/docs\tmain\tabc1234\t1767000000\t\tmain\tabc1234\n"+
            "@file\tM\tsrc/cart.ts\t\t0\t2\t1\n|@@ -4,3 +8,4 @@\n| export function total(cart) {\n|-  return sum(cart.items);\n|+  const items = cart.items;\n|+  return sum(items) + shipping(cart.address);\n| }\n"+
            "@file\tM\tsrc/mail.ts\t\t0\t1\t0\n|@@ -1 +1,2 @@\n| import { send } from './smtp';\n|+send(order);\n@tests\tok\t42\t0\t\tsrc/mail.ts\n";
        FillChanges(snapshot,null);
        need(changesTests.Visibility==Visibility.Visible && changesTests.Text.Contains("42") && changesTests.Text.Contains("src/mail.ts"),"výsledek testů není nahoře v okně: "+changesTests.Text);
        changesWindow.Show();changesWindow.UpdateLayout();
        Action<int,int> click=(file,line) => {
            changesList.SelectedIndex=file;
            var run=((Paragraph)changesDiff.Document.Blocks.FirstBlock).Inlines.OfType<Run>().First(r => r.Tag is int && (int)r.Tag==line);
            changesDiff.Selection.Select(run.ContentStart,run.ContentStart);
        };
        Func<string> diff=() => new TextRange(changesDiff.Document.ContentStart,changesDiff.Document.ContentEnd).Text;
        need(noteSend.Visibility==Visibility.Collapsed && noteCopy.Visibility==Visibility.Collapsed,"bez poznámek není co vložit");
        noteInput.Text="nikam";click(0,0);AddNote();
        need(NotesOf(docs.Key).Count==0 && noteInput.Text=="nikam","řádek @@ není kód: poznámka nesmí vzniknout ani zmizet");
        click(0,4);noteInput.Text=cs?"Co když objednávka nemá adresu?":"What if the order has no address?";AddNote();
        need(NotesOf(docs.Key).Count==1 && noteInput.Text=="","první poznámka");
        need(diff().Contains("✎ "+NotesOf(docs.Key)[0].Text),"poznámka není vidět pod řádkem");
        noteInput.Text="druhá ke stejnému řádku";AddNote();
        need(NotesOf(docs.Key).Count==2,"řádek má po přidání zůstat vybraný");
        NotesOf(docs.Key).RemoveAt(1);NotesChanged();
        click(1,2);need(!diff().Contains("✎"),"poznámka patří jinému souboru");
        noteInput.Text=cs?"Posílej až po zaplacení.":"Send only after the payment.";AddNote();
        FillChanges(snapshot,null);
        need(NotesOf(docs.Key).Count==2 && diff().Contains("✎"),"Obnovit nesmí poznámky ztratit");

        // Jiná session má vlastní poznámky.
        changesKey=search.Key;ShowNotes();
        need(noteList.Children.Count==0,"poznámky jiné session");
        changesKey=docs.Key;ShowNotes();
        need(noteList.Children.Count==2 && noteSend.Visibility==Visibility.Visible,"poznámky se mají vrátit");

        // Session se mezitím zeptala / v poli je příkaz: nic se nevloží a poznámky zůstanou.
        docs.State="waiting";UseNotes(false);docs.State="idle";
        need(NotesOf(docs.Key).Count==2 && docsReply.Text=="Rozepsáno.","čekající session: poznámky mají zůstat");
        docsReply.Text="/exit";UseNotes(false);
        need(NotesOf(docs.Key).Count==2 && docsReply.Text=="/exit","k příkazu se poznámky nepřidávají");
        docsReply.Text="Rozepsáno.";
        var kept=NotesOf(docs.Key).ToList();
        UseNotes(false);
        string sent=docsReply.Text;
        need(sent.StartsWith("Rozepsáno.\r\n\r\n") && sent.Contains("(2)"),"rozepsaný text má zůstat první: "+sent);
        need(sent.Contains("1. /home/user/docs · src/cart.ts · řádek 10\r\n> +  return sum(items) + shipping(cart.address);\r\n"+kept[0].Text),"první poznámka: "+sent);
        need(sent.Contains("2. /home/user/docs · src/mail.ts · řádek 2\r\n> +send(order);\r\n"+kept[1].Text),"druhá poznámka: "+sent);
        need(NotesOf(docs.Key).Count==0 && searchReply.Text=="" && !changesWindow.IsVisible,"po vložení prázdný seznam, jiná session beze změny");
        need(Directory.GetFiles(bridgeDir,"send-*").Length==0,"nic se nesmí samo odeslat");

        NotesOf(docs.Key).AddRange(kept);
        changesWindow.Show();click(0,4);NotesChanged();changesStatus.Text="";
    }
    // Velín: svitky a karty vlevo, terminál uprostřed, trasa a pomocníci vpravo. Terminál na stole je jen vymyšlený text;
    // „stul-terminal = okno“ zaručí, že se snímek nepřipojí ke skutečnému tmuxu.
    void ControlRoom(bool cs,SessionInfo pay,SessionInfo docs,SessionInfo search) {
        File.WriteAllText(velinPath,VelinDefault.Replace("stul-terminal = vestaveny","stul-terminal = okno").Replace("nove-session = tmux","nove-session = okno"));
        File.WriteAllLines(questPath,cs?new[]{"- [ ] 2026-01-12 09:10 · Zkontrolovat zálohy","- [ ] 2026-01-12 10:25 · Napsat poznámky k vydání"}:
            new[]{"- [ ] 2026-01-12 09:10 · Check the backups","- [ ] 2026-01-12 10:25 · Write release notes"});
        LoadQuests(true);
        foreach(var s in sessions.Values) s.Context=12;
        docs.BriefContext=cs?"Návod je hotový kromě příkladů. Popisuje přihlášení, stránkování a chyby.":"The guide is finished except for the examples. It covers sign-in, paging and errors.";
        ShowPult();
        Action settle=delegate { pult.Dispatcher.Invoke(new Action(delegate {}),System.Windows.Threading.DispatcherPriority.ApplicationIdle); };
        settle();
        deskKey=docs.Key;pultCurrentKey=docs.Key;deskByClick=true;
        PultFrame();UpdateReel();UpdateQuests();settle();
        var text=new System.Windows.Controls.TextBlock { FontFamily=new FontFamily("Consolas"),FontSize=15,Foreground=Tone("pult-terminal-text"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(18,14,18,14) };
        Action<string,string> say=(tone,line) => text.Inlines.Add(new System.Windows.Documents.Run(line+"\n") { Foreground=Tone(tone) });
        say("pult-terminal-ty",cs?"> Napiš návod k našemu API pro nové vývojáře.\n":"> Write a guide to our API for new developers.\n");
        say("pult-terminal-nastroj","● Read(src/api/routes.ts)");
        say("pult-terminal-vysledek",cs?"  ⎿  Přečteno 214 řádků\n":"  ⎿  Read 214 lines\n");
        say("pult-terminal-nastroj","● Write(docs/api-guide.md)");
        say("pult-terminal-vysledek",cs?"  ⎿  Zapsáno 126 řádků do docs/api-guide.md\n":"  ⎿  Wrote 126 lines to docs/api-guide.md\n");
        say("pult-terminal-text",(cs?"● Návod je hotový kromě příkladů. Popisuje přihlášení, stránkování a chyby.\n\n  ":"● The guide is finished except for the examples. It covers sign-in, paging and errors.\n\n  ")+docs.BriefQuestion);
        deskSpot.Child=text;deskSpot.Background=Tone("pult-terminal");
        deskKey=docs.Key;DeskHeight();VelinBoardTick();settle();QueueRest();VelinBoardTick();
    }
    // Start nové session z pultu (tests/spusteni_check.py): nejasný cíl nic neotevře a zadání nikdy nezmizí. Terminál se tu nespouští.
    void LaunchCheck() {
        Action<bool,string> need=(ok,what) => { if(!ok) throw new InvalidOperationException(what); };
        ShowPult();
        var web=Sample("b1","Web","web","idle",5);web.Distro="Ubuntu";web.Cwd="/home/user/web";sessions[web.Key]=web;
        var twin=Sample("b2","Web 2","web","idle",5);twin.Distro="Debian";twin.Cwd="/home/user/web";sessions[twin.Key]=twin;
        Func<string,RouteTask> card=title => routeTasks.FirstOrDefault(t => t.Title==title);
        foreach(string folder in new[]{ "","/home/user/web","C:/web" }) {
            string title="Úkol "+folder;
            need(RouteNewSession(folder,title,"/koordinator Uprav ceník"),"zadání se odmítlo: "+folder);
            need(launches.Count==0 && Directory.GetFiles(bridgeDir,"begin-*.txt").Length==0,"nejasný cíl se otevřel: "+folder);
            var t=card(title);
            need(t!=null && t.Edit.Text=="Uprav ceník" && t.Coordinator.IsChecked==true && t.Why.Length>0 && t.Countdown==null,"zadání není na kartě: "+folder);
            if(folder=="/home/user/web") continue;   // tahle karta zůstane na snímku
            RouteRemove(t);
        }
        var twins=card("Úkol /home/user/web");
        RouteDecide(twins,"new",null);
        need(routeTasks.Contains(twins) && launches.Count==0,"klik na kartě s nejasnou složkou kartu zahodil");
        need(FolderChoices("").Contains("Debian:/home/user/web") && FolderChoices("").Contains("Ubuntu:/home/user/web"),"nabídka nerozlišuje distribuce");

        // Potvrzení startu: zadání nikdo nevzal → chyba → zpět na kartu; soubor pryč, ať ho opožděný terminál nedostane.
        var lost=new Launch { Id="aaaaaaaaaaaa",Title="Ceník",Folder="Ubuntu:/home/user/web",Prompt="Uprav ceník",Account="",Started=DateTime.UtcNow.AddSeconds(-61) };
        File.WriteAllText(LaunchFile("begin",lost.Id),lost.Prompt);launches.Add(lost);LaunchTick();
        need(lost.Shown=="terminal" && lost.View!=null,"mlčící terminál se neohlásil");
        LaunchRemove(lost,true);RouteCardBack(lost.Folder,lost.Title,lost.Prompt,lost.Account,"x");
        need(card("Ceník").Edit.Text=="Uprav ceník" && !File.Exists(LaunchFile("begin",lost.Id)),"zadání se nevrátilo");
        RouteRemove(card("Ceník"));
        var fine=new Launch { Id="bbbbbbbbbbbb",Title="Hotový",Folder="",Prompt="x",Account="" };
        File.WriteAllText(LaunchFile("starting",fine.Id),"x");launches.Add(fine);LaunchTick();
        need(fine.Shown=="otevira" && fine.View!=null,"čekání není vidět");
        File.Delete(LaunchFile("starting",fine.Id));LaunchTick();
        need(launches.Count==0 && !routeList.Children.Contains(fine.View),"potvrzený start z pultu nezmizel");
        // Na snímek: čekání a session, která se neohlásila.
        foreach(int ago in new[]{ 20,70 }) {
            var l=new Launch { Id=ago+"cccccccccc",Title=ago==20?"Platba kartou":"Rychlejší hledání",Folder="",Prompt="x",Account="",Started=DateTime.UtcNow.AddSeconds(-ago) };
            File.WriteAllText(LaunchFile("starting",l.Id),"x");launches.Add(l);
        }
        LaunchTick();
    }
    // Přehlednost pultu (tests/prehlednost_check.py): barvy stavů kostlivce, karta hotové session, pruh ve velínu jen pro to, co
    // vlevo není vidět, a klid při vypnutých animacích Windows.
    void ClarityCheck(bool cs,SessionInfo pay,SessionInfo docs,SessionInfo search) {
        Action<bool,string> need=(ok,what) => { if(!ok) throw new InvalidOperationException(what); };
        need(Tone("stav-otazka").Color==Tone("stav-ceka").Color,"otázka a volba mají jinou barvu");
        need(new[]{"stav-ceka","stav-pracuje","stav-hotovo","riziko-nebezpeci"}.Select(k => Tone(k).Color).Distinct().Count()==4,"dva stavy mají stejnou barvu");

        // Karta hotové session: Navázat první a výrazné, Ukončit poslední a stranou, zbytek pod „⋯“. Karta s otázkou beze změny.
        Func<string,List<System.Windows.Controls.Button>> buttons=key => ((System.Windows.Controls.Panel)BuildPultRow(PultItems().First(i => i.Key==key)).Buttons).Children.OfType<System.Windows.Controls.Button>().ToList();
        var done=buttons(search.Key);
        string names=string.Join(",",done.Select(b => b.Content));
        need((string)done[0].Content==T("Navázat") && done[0].FontWeight==FontWeights.SemiBold,"první má být Navázat: "+names);
        need((string)done[done.Count-1].Content==T("Ukončit") && done[done.Count-1].Margin.Left>10,"Ukončit má být stranou na konci: "+names);
        need((string)done[done.Count-2].Content=="⋯" && done.Count<=6,"méně časté patří pod ⋯: "+names);
        foreach(string rare in new[]{T("Předat"),T("Prověřit"),T("Na později")}) {
            need(!names.Contains(rare),rare+" má být v nabídce: "+names);
            need(((string)done[done.Count-2].ToolTip).Contains(rare),rare+" v nabídce chybí");
        }
        need(names.Contains(T("Změny a testy")),"změny a testy mají být na kartě jedním klepnutím: "+names);
        need(buttons(docs.Key).Any(b => (string)b.Content==T("Předat")),"karta s otázkou se změnila");

        // Velín: karty vlevo jsou vidět → pruh není; odrolovaná karta ho vrátí, stejně tak filtr projektu.
        ControlRoom(cs,pay,docs,search);
        Action look=delegate { pult.Dispatcher.Invoke(new Action(delegate {}),System.Windows.Threading.DispatcherPriority.ApplicationIdle);PultFrame(); };
        look();
        need(QueueInScrolls && Alarms(PultItems()).Count==2,"zkouška má mít velín a dvě čekající");
        need(pultAlarm.Visibility==Visibility.Collapsed,"karty jsou vidět a pruh je opakuje");
        DependencyObject up=velinQueue;while(!(up is System.Windows.Controls.ScrollViewer)) up=VisualTreeHelper.GetParent(up);
        var column=(System.Windows.Controls.ScrollViewer)up;
        velinQueue.Margin=new Thickness(8,8,8,3000);look();   // dlouhý sloupec, ať je kam rolovat
        column.ScrollToVerticalOffset(2000);look();
        need(pultAlarm.Visibility==Visibility.Visible && pultAlarm.Children.Count==1,"odrolované karty: pruh chybí a čekající session není nikde vidět");
        column.ScrollToVerticalOffset(0);look();
        need(pultAlarm.Visibility==Visibility.Collapsed,"po návratu nahoru má pruh zmizet");
        projectFilter=ProjectOf(search).Key;look();   // jen shop: otázka z docs zmizí ze sloupce
        need(pultAlarm.Visibility==Visibility.Visible,"filtr projektu schoval otázku a pruh ji neukázal");
        projectFilter=null;velinQueue.Margin=new Thickness(8);look();look();

        // Vypnuté animace: ruka stojí a neukáže se napůl; se zapnutými se hýbe.
        var arm=NewEdgeArm(0,0);arm.Win.Left=-20000;arm.Win.Top=0;arm.Win.Width=arm.Win.Height=100;arm.Reach=1;
        Func<byte[]> pose=delegate {
            arm.Bones=new RenderTargetBitmap(100,100,96,96,PixelFormats.Pbgra32);arm.Clean=arm.Bones;arm.Glitched=new BitmapSource[]{arm.Bones,arm.Bones};arm.NextPose=0;arm.Bend=1;
            PaintEdgeArm(arm,false);var px=new byte[40000];arm.Bones.CopyPixels(px,400,0);return px;
        };
        foreach(bool calm in new[]{true,false}) {
            calmForced=calm;
            var first=pose();System.Threading.Thread.Sleep(400);var second=pose();
            need(first.Any(b => b>0) && first.SequenceEqual(second)==calm,calm?"ruka se hýbe i při vypnutých animacích":"ruka se nehýbe");
            need((MotionNow==0)==calm && (Reveal(.5,9)==1)==calm,"postava nerespektuje nastavení animací");
        }
        calmForced=null;arm.Win.Close();
    }
    // Nech WPF okno rozložit a vykreslit, pak ho převeď na obrázek ve dvojnásobném rozlišení.
    static void Capture(Window window,string output,double zoom=2) {
        window.Dispatcher.Invoke(new Action(delegate {}),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var view=(FrameworkElement)window.Content;
        var picture=new RenderTargetBitmap((int)(view.ActualWidth*zoom),(int)(view.ActualHeight*zoom),96*zoom,96*zoom,PixelFormats.Pbgra32);
        var back=new DrawingVisual();
        using(var d=back.RenderOpen()) d.DrawRectangle(window.Background,null,new Rect(0,0,view.ActualWidth,view.ActualHeight));
        picture.Render(back);picture.Render(view);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(picture));
        using(var file=File.Create(output)) png.Save(file);
    }
    // Barva postavy (tests/barva_postavy_check.py): kostlivci se obarví oděv a kosti ne, barva se volí na jediném místě
    // a technická verze umí i vlastní. Výstup: všechny obrázky kostlivce, řádky původní a tři barvy.
    void ColorCheck(string output) {
        Action<bool,string> need=(ok,what) => { if(!ok) throw new InvalidOperationException(what); };
        var colors=toolGroups.SelectMany(g => g.Items).Where(i => i.Text!=null && (i.Text.StartsWith("Barva") || i.Text.Contains("colour"))).ToList();
        need(colors.Count==1,"položek s barvou: "+string.Join(", ",colors.Select(i => i.Text)));
        need(skinId=="kostlivec","skin "+skinId);
        Func<BitmapSource,byte[]> bytes=art => {
            var flat=new FormatConvertedBitmap(art,PixelFormats.Bgra32,null,0);
            var px=new byte[flat.PixelWidth*flat.PixelHeight*4];flat.CopyPixels(px,flat.PixelWidth*4,0);return px;
        };
        var files=Directory.GetFiles(skinDirs[0],"*.png").OrderBy(f => f).ToArray();
        string[] tones={null,"#E0203A","#A66BFF","#38C8FF"};
        const int cell=150,row=165,across=11;
        int rows=(files.Length+across-1)/across;
        var visual=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.NearestNeighbor);
        using(var d=visual.RenderOpen()) {
            d.DrawRectangle(new SolidColorBrush(Color.FromRgb(50,60,70)),null,new Rect(0,0,cell*across,row*rows*tones.Length));
            for(int t=0;t<tones.Length;t++) for(int i=0;i<files.Length;i++) {
                skinTintRead=true;skinTint=null;
                var plain=LoadArtRaw(files[i]);
                if(tones[t]!=null) skinTint=ParseTone(tones[t]);
                var art=LoadArtRaw(files[i]);
                string name=Path.GetFileNameWithoutExtension(files[i]);
                byte[] was=bytes(plain),now=bytes(art);
                int seen=0,changed=0,bone=0,skull=0;
                for(int p=0;p<was.Length;p+=4) {
                    if(was[p+3]==0) continue;
                    seen++;
                    if(was[p]==now[p] && was[p+1]==now[p+1] && was[p+2]==now[p+2]) continue;
                    changed++;
                    double h,s,l;ToHsl(Color.FromRgb(was[p+2],was[p+1],was[p]),out h,out s,out l);
                    if(h>38 && h<46) bone++;
                    if(p/4/plain.PixelWidth<10) skull++;
                }
                if(tones[t]==null) need(changed==0,name+" se mění i bez zvolené barvy");
                else {
                    need(bone==0,name+": obarvilo se "+bone+" bodů kosti");
                    if(name.StartsWith("idle") || name.StartsWith("claude-") || name.StartsWith("finished") || name.StartsWith("povoleni") || name=="peek-hat" || name=="visit")
                        need(changed>seen*.08,name+": obarvilo se jen "+changed+" bodů z "+seen);
                    if(name.StartsWith("idle")) need(skull<=6,name+": obarvená lebka ("+skull+")");
                }
                double k=Math.Min((cell-6.0)/art.PixelWidth,(row-6.0)/art.PixelHeight);
                d.DrawImage(art,new Rect(i%across*cell+3,(t*rows+i/across)*row+3,art.PixelWidth*k,art.PixelHeight*k));
            }
        }
        skinTint=null;
        var sheet=new RenderTargetBitmap(cell*across,row*rows*tones.Length,96,96,PixelFormats.Pbgra32);sheet.Render(visual);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(sheet));
        using(var file=File.Create(output)) png.Save(file);
        need(ParseAreas("17 14 0.28 0.6; nesmysl; 1 2").Count==1,"oblast s překlepem");
        // Technická verze: předvolba i vlastní barva, nesmysl v souboru = výchozí.
        string skinWas=skinId;
        File.WriteAllText(skinChoicePath,"technicka");LoadSkin(AppDomain.CurrentDomain.BaseDirectory);
        need(TechMode,"technická verze nenaběhla");
        techAccent="#123456";need(ParseTone(TechColors.Shift)!=null && Tone("tech-linka").Color!=ParseTone("#E0203A"),"vlastní barva technické verze");
        need(TintMenu().DropDownItems.OfType<System.Windows.Forms.ToolStripMenuItem>().Count(i => i.Checked)==1,"vlastní barva není v nabídce zaškrtnutá");
        techAccent="ledova";need(TintCurrent()==techAccents["ledova"].Line,"předvolba technické verze");
        techAccent="#nesmysl";need(TechAccent=="krvava","neplatná barva technické verze");
        techAccent=null;File.Delete(skinChoicePath);LoadSkin(AppDomain.CurrentDomain.BaseDirectory);need(skinId==skinWas,"návrat ke kostlivci");
    }
    // Kostěná ruka (tests/ruka_check.py): kosti drží délku, ruka vyrůstá z okraje a nesahá na protější, u všech čtyř stran.
    // Výstup: 40 snímků pohybu po řádcích, vysunutí a potom plazení.
    void BoneCheck(string output) {
        Action<bool,string> need=(ok,what) => { if(!ok) throw new InvalidOperationException(what); };
        need(BoneArms,"kostlivec nemá zapnuté kostěné ruce");
        foreach(double bend in new[]{-1.0,1}) for(int x=-90;x<=90;x+=15) for(int y=-20;y<=120;y+=10) {
            var shoulder=new Point(0,0);var wrist=new Point(x,y);
            var elbow=Elbow(shoulder,ref wrist,40,34,bend);
            need(Math.Abs((elbow-shoulder).Length-40)<.01 && Math.Abs((wrist-elbow).Length-34)<.01,"kost změnila délku u "+x+","+y);
        }
        const int size=170;
        Func<RenderTargetBitmap,Int32Rect,int> filled=(b,r) => { var px=new byte[r.Width*r.Height*4];b.CopyPixels(r,px,r.Width*4,0);return px.Where((v,i) => i%4==3 && v>40).Count(); };
        var arm=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
        var near=new[]{new Int32Rect(0,0,size,3),new Int32Rect(0,size-3,size,3),new Int32Rect(0,0,3,size),new Int32Rect(size-3,0,3,size)};
        int[] far={1,0,3,2};
        for(int side=0;side<4;side++) for(int k=0;k<60;k++) {
            PaintBoneArm(arm,side,1,k*.7,1,k%2==0?1:-1);
            need(filled(arm,near[side])>10,"ruka nevyrůstá z okraje "+side);
            need(filled(arm,near[far[side]])==0,"ruka je useknutá o protější stranu, okraj "+side+", čas "+k*.7);
        }
        var idle=System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime;var watch=System.Diagnostics.Stopwatch.StartNew();
        for(int k=0;k<200;k++) PaintBoneArm(arm,0,1,k*.08,1,1);
        Console.WriteLine("ruka: "+(watch.Elapsed.TotalMilliseconds/200).ToString("0.00")+" ms, procesor "+((System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime-idle).TotalMilliseconds/200).ToString("0.00")+" ms na překreslení");
        var film=new RenderTargetBitmap(size*10,size*4,96,96,PixelFormats.Pbgra32);var strip=new DrawingVisual();
        using(var dc=strip.RenderOpen()) {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(58,66,74)),null,new Rect(0,0,size*10,size*4));
            for(int k=0;k<40;k++) {
                double e=Math.Min(1,k/12.0);e=e*e*(3-2*e);
                int x=k%10*size,y=k/10*size;
                var frame=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);PaintBoneArm(frame,0,1,3+k*.32,e,1);
                dc.PushClip(new RectangleGeometry(new Rect(x,y,size,size)));dc.DrawImage(frame,new Rect(x,y-(1-e)*size,size,size));dc.Pop();
            }
        }
        film.Render(strip);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(film));
        using(var file=File.Create(output)) png.Save(file);
    }
    // Texty na ploše (tests/karty_jazyk_check.py): karta „Hotovo“ po dokončené session, klobouk v rohu a dok technické verze.
    // Anglicky v nich nesmí zbýt čeština: 29. 12. 2026 ukazovala anglická Abyssa dál „Hotovo“ a dok „1 čeká na tebe“.
    void CardLanguageCheck() {
        var texts=new List<string>();
        Action<DependencyObject> collect=null;
        collect=o => {
            var t=o as System.Windows.Controls.TextBlock;if(t!=null) texts.Add(t.Text);
            var e=o as FrameworkElement;if(e!=null && e.ToolTip is string) texts.Add((string)e.ToolTip);
            foreach(var child in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) collect(child);
        };
        completedCount=1;lastDoneUtc=DateTime.UtcNow;ShowFinished(true);collect(finishCard);finishCard.Hide();
        foreach(string state in new[]{"","idle","working","waiting"}) {   // dok: prázdno, hotovo, práce, čekání
            sessions.Clear();if(state!="") sessions["zkouska"]=Sample("zkouska","","shop",state,0);
            nextTechDock=0;TechDockFrame();collect(peekHat);
        }
        foreach(bool on in new[]{true,false}) { tuckMode=on;UpdateHatTip();collect(peekHat); }
        sessions.Clear();
        if(!texts.Contains(Language=="cs"?"Hotovo":"Done")) throw new InvalidOperationException("karta nemá nadpis v jazyce aplikace: "+string.Join(" | ",texts));
        if(Language!="cs") foreach(string t in texts)
            if(System.Text.RegularExpressions.Regex.IsMatch(t,"[ěščřžýáíéúůďťňĚŠČŘŽÝÁÍÉÚŮĎŤŇ]") && !t.Contains("Hřbetník")) throw new InvalidOperationException("nepřeložený text: "+t);
    }
    // Nápověda (tests/napoveda_check.py): každá kapitola má obsah, anglicky v ní nezbyla čeština a karta ji nabídne jen jednou.
    void HelpCheck() {
        Action<bool,string> need=(ok,what) => { if(!ok) throw new InvalidOperationException(what); };
        var texts=new List<string>();
        Action<DependencyObject> collect=null;
        collect=o => {
            var t=o as System.Windows.Controls.TextBlock;if(t!=null) texts.Add(t.Text);
            foreach(var child in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) collect(child);
        };
        for(helpChapter=0;helpChapter<helpTitles.Length;helpChapter++) {
            OpenHelp();need(helpPage.Children.Count>5,"prázdná kapitola "+helpTitles[helpChapter]);collect(helpWindow);
        }
        helpChapter=0;helpWindow.Close();
        if(Language!="cs") foreach(string t in texts)
            need(!System.Text.RegularExpressions.Regex.IsMatch(t,"[ěščřžýáíéúůďťňĚŠČŘŽÝÁÍÉÚŮĎŤŇ]"),"nepřeložený text: "+t);
        sessions["zkouska"]=Sample("zkouska","","shop","idle",0);
        var live=new HashSet<string>();
        GuideHelp(live);need(!live.Contains("help"),"nabídka před prvním zadáním");
        sessions["zkouska"].PromptStamp=1;sessions["zkouska"].Changed=bridgeStarted.AddMinutes(1);
        GuideHelp(live);need(guideHints.ContainsKey("help"),"nabídka nápovědy nepřišla");
        guideHints["help"].Seen=true;live.Clear();GuideHelp(live);need(live.Contains("help"),"ukázaná nabídka zmizela sama");
        helpOffered=null;live.Clear();GuideHelp(live);need(!live.Contains("help"),"nabídka se po restartu vrátila");   // jako po restartu
        sessions.Clear();guideHints.Clear();
    }
    // Okno Nastavení a nástroje nad skutečnou nabídkou (tests/nastaveni_okno_check.py): výjimka = chyba.
    // Nový člověk (bez jmeno.txt): nejdřív jen úvodní dotazník, pult až po něm (dřív se pult otevřel přes otázku a zakryl ji).
    // how = "" jen zavřít, "projit" projít celý se změnou postavy i barvy, číslo = obrázek kroku (4 = konec posledního).
    void IntroCheck(string how,string output) {
        Action<bool,string> need=(ok,what) => { if(!ok) throw new InvalidOperationException("dotazník: "+what); };
        Action settle=delegate {
            var frame=new System.Windows.Threading.DispatcherFrame();
            Application.Current.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.SystemIdle,new Action(delegate { frame.Continue=false; }));
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        };
        Func<DependencyObject,IEnumerable<DependencyObject>> inside=null;
        inside=o => LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => new[]{c}.Concat(inside(c)));
        Func<string,System.Windows.Controls.Button> button=text => inside(introWindow).OfType<System.Windows.Controls.Button>()
            .FirstOrDefault(b => { var t=b.Content as System.Windows.Controls.TextBlock;
                return t!=null && t.Text==T(text) || System.Windows.Automation.AutomationProperties.GetName(b)==T(text); });
        Action<string> click=text => { var b=button(text);need(b!=null,"chybí „"+text+"“");
            b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); };
        Action translated=delegate { if(Language!="cs") foreach(var t in inside(introWindow).OfType<System.Windows.Controls.TextBlock>())
            need(!System.Text.RegularExpressions.Regex.IsMatch(t.Text.Replace("Hřbetník","").Replace("Čeština",""),"[ěščřžýáíéúůďťňĚŠČŘŽÝÁÍÉÚŮĎŤŇ]"),"nepřeložený text: "+t.Text); };
        settle();
        need(introWindow!=null && introWindow.IsVisible,"nový člověk ho nedostal");
        need(!PultOpen,"pult se otevřel dřív");
        int step;
        if(int.TryParse(how,out step)) { for(int i=0;i<step && i<3;i++) click("Přeskočit");translated();
            if(step==4) { introWindow.Height=900;introScroll.ScrollToEnd();settle(); }   // zbytek posledního kroku: přehled, co jde připojit
            Capture(introWindow,output);return; }
        if(how=="") {
            introWindow.Close();settle();
            need(PultOpen,"po zavření se pult neotevřel");need(restarts==0,"zavření restartovalo");
            need(!File.Exists(userNamePath) && !File.Exists(skinChoicePath),"zavření něco uložilo");
            need(!FirstRun,"příště by se ptal znovu");
            // Potvrzený krok platí i po zavření, nepotvrzený ne.
            OpenIntro();introPage.Children.OfType<System.Windows.Controls.TextBox>().Single().Text=" Jana ";click("Další");
            click("Technická – bez postavy");introWindow.Close();
            need(UserName=="Jana" && File.ReadAllText(userNamePath)=="Jana","jméno: "+UserName);
            need(restarts==0 && !File.Exists(skinChoicePath),"nepotvrzená postava se uložila");
            // Přeskočení všeho nic nemění a „Připojit“ otevře průvodce hned, bez restartu.
            OpenIntro();click("Přeskočit");click("Přeskočit");click("Přeskočit");click("Připojit Claude Code");
            need(restarts==0 && UserName=="Jana","přeskočení něco změnilo");need(setupWindow!=null,"průvodce připojením se neotevřel");
            setupWindow.Close();
            // Poslední krok ukazuje všechno, co jde připojit; tlačítka otevřou příslušné okno a dotazník nechají být.
            OpenIntro();click("Přeskočit");click("Přeskočit");click("Přeskočit");
            foreach(string name in new[]{"GitHub","Kalendář","Pošta","Prohlížeč","Slack","Ovládání plochy","Pult v mobilu","Hlas","Víc účtů Claude","Koordinátor"})
                need(inside(introFeatures).OfType<System.Windows.Controls.TextBlock>().Any(t => t.Text==name || t.Text.StartsWith(name+" · ")),"v přehledu chybí "+name);
            need(!VoiceOn && desktopMode==DesktopMode.Off && webPult==null,"něco je zapnuté bez ptaní");
            click("Slack: Nastavit");need(setupWindow!=null && setupShown==4,"Slack neotevřel svou stránku");
            click("Pult v mobilu: Nastavit");need(setupShown==setupPhone && inside(setupWindow).OfType<System.Windows.Controls.TextBox>().Any(b => b.Text.Contains("docs/webovy-pult.md")),"mobil nemá návod");
            click("Ovládání plochy: Nastavit");
            need(hubWindow!=null && inside(hubWindow).OfType<System.Windows.Controls.TextBlock>().Any(t => t.Text=="Vypnuto (výchozí)"),"ovládání plochy se neukázalo rozbalené");
            hubWindow.Close();need(desktopMode==DesktopMode.Off,"otevření nastavení zapnulo ovládání plochy");
            click("Hlas: Zapnout");need(VoiceOn && button("Hlas: Vypnout")!=null,"hlas se nezapnul");click("Hlas: Vypnout");need(!VoiceOn,"hlas se nevypnul");
            click("Připojit Claude Code");need(setupWindow!=null && setupShown==-1,"připojení zůstalo na stránce mobilu");setupWindow.Close();
            setupNext=setupOffered;sessions.Clear();
            // Jen změna jazyka: jeden restart a připojení počká na novou Abyssu.
            OpenIntro();click("English");click("Přeskočit");click("Přeskočit");click("Přeskočit");click("Připojit Claude Code");
            need(restarts==1 && File.Exists(introNextPath) && setupWindow==null,"změna jazyka nerestartovala");
            need(!vapeEnabled && fogEnabled,"vapík má být ve výchozím stavu vypnutý");
            return;
        }
        // Jazyk platí hned a nic jiného nezmění; vrácený na původní nerestartuje (restarts se kontroluje na konci).
        string before=Language,other=before=="cs"?"en":"cs";
        click(other=="en"?"English":"Čeština");
        need(File.ReadAllText(languagePath)==other && Language==other,"jazyk se neuložil");translated();
        need(button("Další")!=null && introWindow.Title==T("Abyssa · Úvodní dotazník"),"dotazník se nepřeložil");
        click(before=="en"?"English":"Čeština");need(Language==before && restarts==0,"návrat jazyka");
        need(introLooks.Count==2,"postav: "+string.Join(", ",introLooks.Select(l => l.Title)));
        translated();click("Další");translated();
        need(!introLooks.Any(l => l.Id=="aaa"),"nabízí zamčenou postavu");
        // Náhled barvy: kostlivec se obarví, aniž by se cokoli uložilo.
        click("Další");
        Func<byte[]> pixels=delegate { var art=new FormatConvertedBitmap(IntroArt(introKept,introTint),PixelFormats.Bgra32,null,0);
            var px=new byte[art.PixelWidth*art.PixelHeight*4];art.CopyPixels(px,art.PixelWidth*4,0);return px; };
        var plain=pixels();click("Ledová (modrá)");need(!plain.SequenceEqual(pixels()),"náhled nemění barvu");
        need(!File.Exists(skinTintPath),"náhled uložil barvu");
        click("Zpět");click("Technická – bez postavy");click("Další");translated();
        need(introTint==techAccents["krvava"].Line,"barva jiné postavy: "+introTint);
        click("Jantarová");click("Další");translated();
        click("Připojit Claude Code");
        need(restarts==1,"restartů: "+restarts);need(File.ReadAllText(skinChoicePath)=="technicka","postava");
        need(File.ReadAllText(techAccentPath)=="jantarova" && !File.Exists(skinTintPath),"barva");
        need(File.Exists(introNextPath) && setupWindow==null,"připojení nečeká na restart");need(!FirstRun,"po restartu by se ptal znovu");
    }
    void HubCheck() {
        Action<bool,string> need=(ok,what) => { if(!ok) throw new InvalidOperationException(what); };
        var top=mainMenu.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().ToList();
        need(top.Count<=10,"hlavní nabídka má "+top.Count+" položek");
        need(!toolGroups.Any(g => g.Name=="Ostatní"),"položky mimo plán");
        OpenHub();
        foreach(var g in toolGroups) { hubGroup=g.Name;DrawHub();need(hubPage.Children.Count>1,"prázdná skupina "+g.Name); }
        Func<int> found=() => hubPage.Children.OfType<System.Windows.Controls.Button>().Count();
        hubSearch.Text="PULT PO STARTU";
        bool cs=Language=="cs";
        if(cs) {
            need(found()==1,"hledání položky: "+found());
            hubPage.Children.OfType<System.Windows.Controls.Button>().First().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            need(!PultAtStart,"klik nevypnul volbu");
            hubSearch.Text="tenky";need(found()>=2,"hledání v podnabídce bez diakritiky: "+found());
        }
        // Výsledek „Zkontrolovat teď“ je vidět přímo na jeho řádku: fajfka a popisek.
        UpdateSaid("vysledek-kontroly",true);hubSearch.Text="vysledek-kontroly";
        var answer=hubPage.Children.OfType<System.Windows.Controls.Button>().LastOrDefault();
        need(answer!=null && ((System.Windows.Controls.Grid)answer.Content).Children.OfType<System.Windows.Controls.TextBlock>().First().Text=="✓","u tlačítka chybí fajfka");
        updateItem.ToolTipText=null;updateItem.Checked=false;
        hubSearch.Text="qqqq";need(found()==0,"hledání nesmyslu");
        hubWindow.Close();
        hubGroup=null;
        // Skiny: dodaná postava mimo nabídku je zamčená, vlastní ne, vybraná zůstane a bez Abyssy naběhne kostlivec.
        string app=AppDomain.CurrentDomain.BaseDirectory;
        Action<string,string> skin=(folder,name) => { Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"skin.txt"),"nazev = "+name); };
        skin(Path.Combine(app,"skins","aaa"),"Dodana");skin(Path.Combine(ArtDir,"skins","moje"),"Moje");
        Func<string,System.Windows.Forms.ToolStripItem> find=text => SkinMenu(app).DropDownItems.Cast<System.Windows.Forms.ToolStripItem>().FirstOrDefault(i => i.Text==text);
        need(FirstSkin(app)=="kostlivec","bez Abyssy naběhne "+FirstSkin(app));
        need(find("🔒 Dodana")!=null && !find("🔒 Dodana").Enabled,"dodaná postava není zamčená");
        need(find("Moje")!=null && find("Moje").Enabled,"vlastní skin je zamčený");
        need(SkinMenu(app).DropDownItems.OfType<System.Windows.Forms.ToolStripMenuItem>().Count(i => i.Text.StartsWith("🔒"))==1,"zamčené je i něco z nabídky");
        string was=skinId;skinId="aaa";need(find("Dodana")!=null && find("Dodana").Enabled,"vybraná postava se zamkla");skinId=was;
        File.WriteAllText(skinOfferPath,"nabizet = vse");need(find("Dodana")!=null,"odemčení v skiny.txt neplatí");File.Delete(skinOfferPath);
    }
}
static class PanelScreenshotEntry {
    [STAThread] static int Main(string[] a) {
        try { Abyssa.PanelScreenshot(a[0],a[1]=="cs",a.Length>2?a[2]:"panel"); } catch(Exception e) { Console.Error.WriteLine(e);return 1; }
        return 0;
    }
}
