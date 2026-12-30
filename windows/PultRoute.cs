using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// Pult „Nový úkol“ (rozhodnutí 4. 12. 2026): „občas popisuju problém a u toho narazím na jiný menší, nebo někdo přiběhne“.
// Do pole nahoře v pultu napíšeš, co tě napadlo, klidně víc věcí najednou. Claude (connect.py route, pár sekund) to rozdělí
// na samostatné úkoly a ke každému navrhne, kam patří:
//   • do běžící session, která má stejné téma (Abyssa se přepne do jejího okna a zadání vloží – jako odpověď z pultu),
//   • do nové session ve vhodné složce (nové okno terminálu, zadání je rovnou první zpráva),
//   • jen zapsat do questů (na později).
// Každý úkol dostane kartu se stále stejnými tlačítky (Nová session · Vypustit agenta · Předat session… · Jen zapsat · Zahodit),
// doporučené je zvýrazněné a u tvého úkolu se po 8 s potvrdí samo; zadání jde před odesláním upravit. Stejnou kartu
// dostane i návrh, který pošle sama session (nástroj mcp__gothelper__propose_session) – ten ale vždy čeká na tvé kliknutí.
// Tak se odbočka nemíchá do session, která drží jiné téma, a ty nemusíš přehazovat okna a pamatovat si, co kde běží.
partial class Abyssa {
    // Úkol na kartě v pultu. Target = kam ho Claude doporučil (note / new / klíč session), Recommend = zvýrazněné tlačítko
    // (u tvého úkolu vždy new, u návrhu od session new / agent / note), Origin = session, která úkol navrhla (mcp__gothelper__propose_session; u tvého Nového úkolu prázdné),
    // Pending = už rozhodnuto, jen čeká, až bude cílová session volná.
    sealed class RouteTask {
        public readonly string Id=Guid.NewGuid().ToString("N").Substring(0,10);   // pro webový pult (WebPultAkce.cs „rozhodit“)
        public string Title,Target,Folder,Why,Prompt,Recommend="",Origin="",Priority="";public bool Pending;
        public TextBox Edit;public Border View;public DispatcherTimer Countdown;
        public string Account="";public ComboBox AccountBox;   // účet Claude pro novou session ("" = auto, Accounts.cs AccountBox)
        public ComboBox FolderBox;public CheckBox Coordinator;   // volba složky a „jako koordinátor“ na kartě (7. 12. 2026)
        // Průvodce zadáním (7. 12. 2026): otázky od rozdělovače a pole na odpovědi; odpovědi se připojí k zadání.
        public string[] Questions=new string[0];public List<KeyValuePair<string,TextBox>> Answers=new List<KeyValuePair<string,TextBox>>();
    }
    static readonly string routeGuidePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-pruvodce");
    StackPanel routeList;
    TextBox routeInput;
    // „Jako koordinátor“ přímo u Nového úkolu (uživatel 11. 12. 2026: „nemůžu nastavit koordinátora, dokud průvodci nedám zadání“).
    // Dřív byla volba jen na kartě po rozdělení – a bez průvodce karta za 8 s sama otevřela session BEZ koordinátora.
    // Zaškrtnuto = zadání nejde rozdělovači (koordinátor si úkol rozdělí sám, rozpis ti dá ke schválení), rovnou se otevře
    // nová session se /koordinator ve vybrané složce. Platí jen pro jedno zadání, pak se samo odškrtne (koordinátor je těžší
    // kalibr – pouští workery –, nemá zůstat zapnutý omylem pro další úkoly).
    CheckBox routeCoordinator;
    ComboBox routeFolder;
    CheckBox routeGuide;   // „Průvodce zadáním“ u Nového úkolu (SetRouteGuide)
    ComboBox routeAccount;   // účet pro úkoly z tohohle zadání; po odeslání se vrátí na auto
    // Složku vybírá Abyssa (uživatel 11. 12. 2026: „výběr složky by měla podle zadání najít Abyssa, já se v nich nevyznám“):
    // výchozí položka „podle zadání“ = text projde stejným rozdělovačem jako Rozhodit (zná běžící session a známé složky),
    // jeho úkoly se ale nezobrazí – vezme se jen složka a koordinátor dostane celý původní text (rozdělí si ho sám).
    string routeCoordinatorText;   // čeká na rozdělovač kvůli složce; null = běžné Rozhodit
    string RouteAutoFolder { get { return T("podle zadání (vybere Abyssa)"); } }
    Button routeButton;
    string routeWaiting;      // id běžícího rozdělení (route-out-<id>.txt ještě nepřišel)
    DateTime routeSince;
    readonly List<RouteTask> routeTasks=new List<RouteTask>();

    UIElement BuildRouteBox() {
        var panel=new StackPanel { Margin=new Thickness(12,2,12,6) };
        panel.Children.Add(new TextBlock { Text=T("Nový úkol – napiš, co tě napadlo (i víc věcí najednou)"),Foreground=Brushes.Ivory,FontWeight=FontWeights.SemiBold,FontSize=13 });
        routeInput=new TextBox { FontSize=13.5,Padding=new Thickness(4,3,4,3),Margin=new Thickness(0,4,0,4),TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,
            MinHeight=44,MaxHeight=120,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Tone("papir"),
            ToolTip=T("Enter = rozhodit · Shift+Enter = nový řádek. Claude rozdělí text na úkoly a sám je pošle tam, kam patří.") };
        routeInput.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
            if(e.Key!=Key.Enter || (Keyboard.Modifiers&ModifierKeys.Shift)!=0) return;
            e.Handled=true;StartRoute();
        };
        AllowImagePaste(routeInput);
        panel.Children.Add(WithPhoto(routeInput,StartRoute));
        routeButton=new Button { Content=T("Rozhodit"),ToolTip=T("Claude text rozdělí na samostatné úkoly a ke každému navrhne, kam patří (nová session, běžící session, jen zapsat). Nic neodejde bez karty."),HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(10,2,10,2),Cursor=Cursors.Hand,
            Foreground=Brushes.Ivory,BorderBrush=PultRim,FontWeight=FontWeights.SemiBold,Background=Tone("pult-tlacitko-silne") };
        routeButton.Click+=delegate { StartRoute(); };
        // Průvodce zadáním: Claude se při rozdělení rovnou doptá na to, co v zadání chybí (connect.py ROUTE_GUIDE).
        var guide=routeGuide=new CheckBox { Content=T("Průvodce zadáním – Claude se doptá, co chybí"),Foreground=PultDim,FontSize=11.5,VerticalAlignment=VerticalAlignment.Center,
            Margin=new Thickness(12,0,0,0),IsChecked=File.Exists(routeGuidePath),
            ToolTip=T("Ke každému úkolu přidá 0–3 upřesňující otázky (cíl, kdy je hotovo, rozsah, příklad). Odpovíš na kartě a odpovědi se připojí k zadání. "+
                    "Úkol s otázkami se nepotvrdí sám, počká na tebe. Bez volání navíc – dělá to stejný Claude, který úkoly rozděluje.") };
        guide.Click+=delegate { SetRouteGuide(guide.IsChecked==true); };
        var under=new WrapPanel();
        under.Children.Add(routeButton);under.Children.Add(guide);
        routeCoordinator=new CheckBox { Content=T("jako koordinátor"),Foreground=PultDim,FontSize=11.5,VerticalAlignment=VerticalAlignment.Center,
            Margin=new Thickness(12,0,0,0),
            ToolTip=T("Zadání se nerozděluje na karty: rovnou se otevře nová session jako koordinátor. Ta úkol rozdělí, rozpis ti ukáže ke schválení "+
                    "a pak pustí workery na pozadí (každý ve vlastní git worktree). Platí pro jedno zadání.") };
        routeFolder=new ComboBox { IsEditable=true,MinWidth=200,MaxWidth=300,FontSize=11.5,Margin=new Thickness(6,0,0,0),Visibility=Visibility.Collapsed,
            ToolTip=T("Kde se otevře koordinátor a jeho workeři. „Podle zadání“ = složku najde Abyssa podle textu a běžících session; jinak vyber nebo napiš cestu v Linuxu (WSL).") };
        routeCoordinator.Click+=delegate { SetRouteCoordinator(routeCoordinator.IsChecked==true); };
        under.Children.Add(routeCoordinator);under.Children.Add(routeFolder);
        under.Children.Add(new TextBlock { Text=T("Účet:"),Foreground=PultDim,FontSize=11.5,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,5,0) });
        routeAccount=AccountBox("","");
        under.Children.Add(routeAccount);
        panel.Children.Add(under);
        routeList=new StackPanel { Margin=new Thickness(0,6,0,0) };
        panel.Children.Add(routeList);
        return panel;
    }

    // Průvodce zadáním zapnout/vypnout – zaškrtávátko v pultu i přepínač na webovém pultu (WebPultAkce.cs „pruvodce“).
    // Stav je soubor pult-pruvodce (čte ho connect.py route), zaškrtávátko se srovná, ať PC ukazuje totéž co mobil.
    void SetRouteGuide(bool on) {
        try { if(on) File.WriteAllText(routeGuidePath,"1");else File.Delete(routeGuidePath); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        if(routeGuide!=null) routeGuide.IsChecked=on;
        PultSay(on?T("Průvodce zadáním zapnutý – Claude se u Nového úkolu doptá."):T("Průvodce zadáním vypnutý."));
    }
    // „jako koordinátor“ u Nového úkolu: ukáže výběr složky a přejmenuje tlačítko. Z pultu i z webu (WebPultAkce.cs „ukol“).
    void SetRouteCoordinator(bool on) {
        routeCoordinator.IsChecked=on;
        if(on) { FillFolders(routeFolder,"");routeFolder.Items.Insert(0,RouteAutoFolder);routeFolder.Text=RouteAutoFolder; }
        routeFolder.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        if(routeWaiting==null) routeButton.Content=on?T("Spustit koordinátora"):T("Rozhodit");
    }

    // Distribuce WSL, ve které běží Claude: z běžící session, jinak z naposledy použitých složek.
    string RouteDistro() {
        var s=sessions.Values.FirstOrDefault(i => !string.IsNullOrEmpty(i.Distro));
        if(s!=null) return s.Distro;
        var recent=RecentFolders();
        return recent.Count>0?recent[0].Split('\t')[0]:"";
    }

    void StartRoute() {
        string text=routeInput.Text.Trim();
        if(text.Length==0) return;
        if(routeWaiting!=null) { PultSay(T("Ještě rozděluji předchozí text…"));return; }
        if(routeCoordinator.IsChecked==true && routeFolder.Text.Trim()!=RouteAutoFolder) {
            // Složku jsi vybral sám: bez rozdělovače rovnou nová session.
            if(!RouteNewSession(routeFolder.Text.Trim(),RouteShortTitle(text),"/koordinator "+text,AccountPicked(routeAccount))) return;
            RouteCoordinatorReset();
            return;
        }
        string distro=RouteDistro();
        if(!SafeArg(distro,"^[A-Za-z0-9._-]+$")) { PultSay(T("Nevím, ve kterém Linuxu (WSL) běží Claude – spusť nejdřív aspoň jednu session."));return; }
        // Rozdělení samo volá Clauda: na účtu bez limitu by spadlo dřív, než by se ukázala karta s nabídkou jiného účtu
        // (22. 12. 2026). Pak se nerozděluje a celý text jde rovnou na jednu kartu, kde vybereš účet i složku.
        var all=ReadAccounts();
        string chosen=AccountPicked(routeAccount);
        var splitter=all.FirstOrDefault(a => a.Folder==chosen) ?? ChosenAccount(all);
        if(AccountTrouble(splitter).Length>0) {
            RouteAccountCard("",RouteShortTitle(text),(routeCoordinator.IsChecked==true?"/koordinator ":"")+text,chosen);
            RouteCoordinatorReset();
            return;
        }
        string id=Guid.NewGuid().ToString("N").Substring(0,12);
        try { File.WriteAllText(Path.Combine(bridgeDir,"route-in-"+id+".txt"),text,new UTF8Encoding(false)); }
        catch(IOException ex) { PultSay(T("Text se nepodařilo předat: {0}",ex.Message));return; }
        catch(UnauthorizedAccessException ex) { PultSay(T("Text se nepodařilo předat: {0}",ex.Message));return; }
        // Rozdělení běží na účtu vybraném u úkolu, jinak zvoleném v Abysse (Accounts.cs), ne na výchozím ~/.claude.
        try {
            Process.Start(new ProcessStartInfo("wsl.exe","-d "+distro+" -- bash -lc \""+AccountPrefix(splitter)+"python3 ~/.gothelper/connect.py route "+id+"\"") {
                UseShellExecute=false,CreateNoWindow=true });
        } catch(System.ComponentModel.Win32Exception ex) { PultSay(T("Nepodařilo se spustit rozdělení: {0}",ex.Message));return; }
        routeCoordinatorText=routeCoordinator.IsChecked==true?text:null;   // „podle zadání“: složku najde rozdělovač (RouteFrame)
        routeWaiting=id;routeSince=DateTime.Now;
        WaitButton(routeButton,T("Claude rozděluje…"));
        PultSay(routeCoordinatorText!=null?T("Abyssa hledá složku pro koordinátora (pár sekund)."):T("Claude rozděluje text na úkoly (pár sekund)."));
    }

    string RouteShortTitle(string text) {
        string title=text.Split('\n')[0].Trim();
        return title.Length>40?title.Substring(0,40).TrimEnd()+"…":title;
    }
    void RouteCoordinatorReset() {
        routeInput.Clear();routeCoordinatorText=null;FillAccountBox(routeAccount,"","");
        routeCoordinator.IsChecked=false;routeFolder.Visibility=Visibility.Collapsed;routeButton.Content=T("Rozhodit");
    }
    // Koordinátor se složkou „podle zadání“: z odpovědi rozdělovače jen složka (první úkol, který ji má, nebo složka session,
    // kam by úkol předal); nadpis z úkolu, je-li jediný. Nenajde-li nic, zadání počká na kartě a složku vybereš ty.
    void RouteCoordinatorStart(List<RouteTask> tasks) {
        string text=routeCoordinatorText,folder="";
        foreach(var t in tasks) {
            SessionInfo s;
            if(t.Folder.Length>0) { folder=t.Folder;break; }
            if(sessions.TryGetValue(t.Target,out s) && !string.IsNullOrEmpty(s.Cwd)) { folder=TargetLabel(s.Distro,s.Cwd,KnownFolders());break; }
        }
        string title=tasks.Count==1?tasks[0].Title:RouteShortTitle(text);
        if(RouteNewSession(folder,title,"/koordinator "+text,AccountPicked(routeAccount))) RouteCoordinatorReset();
        else routeCoordinatorText=null;
    }
    // Z PultFrame (každou sekundu, když je pult otevřený): došlo rozdělení?
    void RouteFrame() {
        RetryPending();
        TakeProposals();
        if(routeWaiting==null) return;
        string path=Path.Combine(bridgeDir,"route-out-"+routeWaiting+".txt");
        if(!File.Exists(path)) {
            if((DateTime.Now-routeSince).TotalSeconds>180) { RouteDone();routeCoordinatorText=null;PultSay(T("Rozdělení nedoběhlo – zkus to znovu.")); }
            return;
        }
        string[] lines;
        try { lines=File.ReadAllLines(path,Encoding.UTF8);File.Delete(path); }
        catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        RouteDone();
        if(lines.Length==0 || lines[0]!="ok") { routeCoordinatorText=null;PultSay(T("Rozdělení se nepovedlo: {0}",lines.Length>0?lines[0].Replace("error\t",""):T("prázdná odpověď")));return; }
        // Karta s odpočtem: doporučené se samo potvrdí (uživatel 4. 12. 2026: „ať mozek sám vyhodnotí, kam to poslat“), ale vidíš,
        // co se chystá, a jedním klikem to změníš. Do session, která pracuje, úkol počká na řádku „čeká“ a odejde, až to půjde.
        var report=new List<string>();
        var parsed=new List<RouteTask>();
        foreach(string line in lines.Skip(1)) {
            var p=line.Split('\t');
            if(p.Length<5) continue;
            string prompt;
            try { prompt=Encoding.UTF8.GetString(Convert.FromBase64String(p[4])); } catch(FormatException) { continue; }
            var task=new RouteTask { Title=p[0],Target=p[1],Folder=p[2],Why=p[3],Prompt=prompt };
            if(p.Length>5)
                try { task.Questions=Encoding.UTF8.GetString(Convert.FromBase64String(p[5])).Split('\n').Select(q => q.Trim()).Where(q => q.Length>0).ToArray(); }
                catch(FormatException) {}
            parsed.Add(task);
        }
        if(routeCoordinatorText!=null) { RouteCoordinatorStart(parsed);return; }
        foreach(var task in parsed) { task.Account=AccountPicked(routeAccount);report.Add(AutoRoute(task)); }
        routeInput.Clear();FillAccountBox(routeAccount,"","");
        bool asks=routeTasks.Any(t => t.Questions.Length>0);
        PultSay(report.Count==0?T("Claude v textu žádný úkol nenašel."):T("Úkoly: {0}",string.Join(" · ",report))+
            (asks?T(" – Claude se doptává, odpověz na kartě (úkol s otázkami počká na tebe)."):
            report.Count>0 && !routeTasks.Any(t => t.Countdown!=null)?T(" – samo se nic neotevře, na kartě vyber účet."):T(" – za 8 s se otevře nová session (předat jinam = klik), klik do karty odpočet zastaví.")));
    }
    // Tvůj Nový úkol (rozhodnutí 4. 12. 2026, varianta B+C): stejná karta jako návrh od session, doporučená volba se po 8 s
    // potvrdí sama (klik nebo úprava zadání odpočet zastaví). Dřív se rozeslal hned bez karty.
    // Výchozí volba je VŽDY „Nová session“ (rozhodnutí 7. 12. 2026). Zvýrazněné tlačítko i odpočet ukazují na ni; co radí rozdělovač
    // (předat běžící session / jen zapsat), zůstane v t.Target a karta to napíše jako radu („Claude radí: …“) – potvrdit klikem.
    // Dřív se zvýraznilo doporučení rozdělovače, takže to vypadalo, že je předvolené předání, i když odpočet běžel na novou session.
    string AutoRoute(RouteTask t) {
        if(t.Target!="note" && t.Target!="new" && !sessions.ContainsKey(t.Target)) t.Target="new";
        t.Recommend="new";
        // S otázkami průvodce se nic nepotvrdí samo, a ani když by session na svém účtu nemohla začít (limit, odhlášený).
        routeTasks.Add(t);BuildRouteRow(t,t.Questions.Length>0 || RouteAccountTrouble(t,RouteNewFolder(t)).Length>0?0:8);
        return "„"+t.Title+"“";
    }
    // Návrhy od session (connect.py, nástroj mcp__gothelper__propose_session → propose-<id>.txt v mostě): klíč session, která navrhuje,
    // priorita (high/normal/low), doporučení (new/agent/note), složka, nadpis, proč, zadání v base64. Převezmou se, když je pult
    // otevřený; zavřený pult jen jednou ohlásí, že něco čeká (ProposalsWaiting).
    void TakeProposals() {
        string[] files;
        try { files=Directory.GetFiles(bridgeDir,"propose-*.txt"); } catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        foreach(string path in files.OrderBy(File.GetLastWriteTime)) {
            string[] p;
            try { p=File.ReadAllLines(path,Encoding.UTF8);File.Delete(path); }
            catch(IOException) { continue; } catch(UnauthorizedAccessException) { continue; }
            if(p.Length<7) continue;
            string prompt;
            try { prompt=Encoding.UTF8.GetString(Convert.FromBase64String(p[6])); } catch(FormatException) { continue; }
            var t=new RouteTask { Origin=p[0],Priority=p[1],Recommend=p[2],Folder=p[3],Title=p[4],Why=p[5],Prompt=prompt,Target=p[2]=="note"?"note":"new" };
            if(t.Recommend=="agent" && !sessions.ContainsKey(t.Origin)) t.Recommend="new";
            routeTasks.Add(t);BuildRouteRow(t,0);
            PultSay(T("Session navrhuje: „{0}“ – rozhodni na kartě.",t.Title));
        }
        proposalsAnnounced=0;
    }
    int proposalsAnnounced;
    double nextProposalCheck;
    // Z hlavní smyčky: zavřený pult – ozve se jednou na každý nový návrh (bublina Abyssy), otevírat pult nebude.
    void ProposalsWaiting() {
        if(PultOpen || Now<nextProposalCheck) return;
        nextProposalCheck=Now+2;
        int count;
        try { count=Directory.GetFiles(bridgeDir,"propose-*.txt").Length; } catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        if(count>proposalsAnnounced) Say(count==1?T("Session navrhuje nový úkol – je v pultu ({0}).",pultHotkey):T("Session navrhují {0} nové úkoly – jsou v pultu ({1}).",count,pultHotkey));
        proposalsAnnounced=count;
    }
    // Úkoly pro běžící session odcházejí po jednom (psaní do okna bere klávesnici), jen když je pult vpředu a session volná.
    void RetryPending() {
        if(continuing || pult==null || GetForegroundWindow()!=new System.Windows.Interop.WindowInteropHelper(pult).Handle) return;
        foreach(var t in routeTasks.Where(i => i.Pending).ToList()) {
            SessionInfo s;IntPtr host;
            if(!sessions.TryGetValue(t.Target,out s)) { RouteRemove(t);RouteNewSession(t.Folder,t.Title,t.Prompt);return; }
            if(s.State!="idle" || !sessionHosts.TryGetValue(s.Key,out host) || !IsWindow(host) || WrongTab(s,host)!=null) continue;
            // Jen přes terminál: tichou cestu už RouteDecide zkusil. Dřív se tu poslalo potichu, úkol v seznamu zůstal a odcházel pořád dokola.
            SendToSession(s.Key,t.Prompt,new PultRow(),viaTerminal:true);
            if(continuing) RouteRemove(t);
            return;
        }
    }
    void BuildPendingRow(RouteTask t,SessionInfo s) {
        t.Pending=true;
        var body=new DockPanel();
        var buttons=new StackPanel { Orientation=Orientation.Horizontal };
        DockPanel.SetDock(buttons,Dock.Right);body.Children.Add(buttons);
        Func<string,Action,Button> button=(text,act) => {
            var b=new Button { Content=text,Padding=new Thickness(6,1,6,1),Margin=new Thickness(4,0,0,0),Cursor=Cursors.Hand,Foreground=Brushes.Ivory,
                BorderBrush=PultRim,Background=Tone("pult-tlacitko"),FontSize=11.5 };
            b.Click+=delegate { act(); };buttons.Children.Add(b);return b;
        };
        button(T("Nová session"),delegate { RouteRemove(t);RouteNewSession(t.Folder.Length>0?t.Folder:TargetLabel(s.Distro,s.Cwd,KnownFolders()),t.Title,t.Prompt); });
        button(T("Zrušit"),delegate { RouteRemove(t);PultSay(T("Úkol „{0}“ zrušen.",t.Title)); });
        body.Children.Add(new TextBlock { Text=T("⏳ „{0}“ → {1} (odejde, až bude volná a vpředu její záložka)",t.Title,PlainName(s)),
            Foreground=PultDim,FontSize=12,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center });
        t.View=new Border { Child=body,Padding=new Thickness(6,4,6,4),Margin=new Thickness(0,0,0,4),Background=PultCard,CornerRadius=new CornerRadius(4) };
        routeList.Children.Add(t.View);
    }
    void RouteDone() { routeWaiting=null;WaitButtonDone(routeButton,routeCoordinator.IsChecked==true?T("Spustit koordinátora"):T("Rozhodit")); }

    // Session, která má pustit agenta: ta, co úkol navrhla, jinak doporučená běžící session. Bez ní je tlačítko šedé.
    string AgentSession(RouteTask t) {
        if(t.Origin.Length>0 && sessions.ContainsKey(t.Origin)) return t.Origin;
        return sessions.ContainsKey(t.Target)?t.Target:null;
    }
    string RouteAccountTrouble(RouteTask t,string folder) {
        string picked=t.AccountBox!=null?AccountPicked(t.AccountBox):t.Account;
        return AccountTrouble(picked.Length>0?ReadAccounts().FirstOrDefault(a => a.Folder==picked):AutoAccount(folder));
    }
    // Účet s rezervou, který karta (i webový pult) nabídne tlačítkem, když ten její teď nejde použít. null = nic nenabízet.
    ClaudeAccount RouteOffer(RouteTask t) {
        var all=ReadAccounts();
        string picked=t.AccountBox!=null?AccountPicked(t.AccountBox):t.Account;
        var blocked=picked.Length>0?all.FirstOrDefault(a => a.Folder==picked):
            RuleAccount(all,ProjectAccountRule(RouteNewFolder(t))) ?? ChosenAccount(all);
        return AccountTrouble(blocked).Length>0?FreeAccount(all,blocked,AccountReserve()):null;
    }
    // Popisek nabídky. Projekt s přiděleným účtem to připomene: na jiném (třeba firemním) účtu úkol uvidí i jeho správci.
    string RouteOfferText(RouteTask t,ClaudeAccount offer) {
        string rule=ProjectAccountRule(RouteNewFolder(t));
        return T("Nová session na {0}",AccountName(offer))+AccountCredits(offer)+(rule.Length>0?T(" (projekt má přidělený účet {0})",rule):"");
    }
    // Karta místo tichého otevření session na účtu, na kterém teď nejde začít. „/koordinator “ na začátku = zaškrtnout koordinátora.
    bool RouteAccountCard(string folder,string title,string prompt,string account) {
        return RouteCardBack(folder,title,prompt,account,T("účet teď nejde použít, vyber jiný."));
    }
    // Zadání (zpátky) na kartu bez odpočtu, s důvodem. Tudy jde každý nepovedený start, aby se text nikdy neztratil.
    bool RouteCardBack(string folder,string title,string prompt,string account,string why) {
        if(routeList==null) ShowPult();   // seznam karet vzniká s oknem pultu
        if(routeList==null) return false;
        const string lead="/koordinator ";
        bool coordinator=prompt.StartsWith(lead,StringComparison.Ordinal);
        var t=new RouteTask { Title=title,Target="new",Folder=folder??"",Why=why,Prompt=coordinator?prompt.Substring(lead.Length):prompt,Account=account,Recommend="new" };
        routeTasks.Add(t);BuildRouteRow(t,0);
        t.Coordinator.IsChecked=coordinator;
        PultSay(T("„{0}“ čeká na kartě: {1}",title,why));
        return true;
    }
    string RouteNewFolder(RouteTask t) {
        SessionInfo o=null;
        if(t.FolderBox!=null && t.FolderBox.Text.Trim().Length>0) return t.FolderBox.Text.Trim();
        bool from=t.Origin.Length>0 && sessions.TryGetValue(t.Origin,out o);
        // Návrh od session pro její vlastní složku míří do stejného Linuxu, ve kterém ta session běží.
        if(t.Folder.Length>0) return from && t.Folder==o.Cwd?TargetLabel(o.Distro,o.Cwd,KnownFolders()):t.Folder;
        return from?TargetLabel(o.Distro,o.Cwd,KnownFolders()):"";
    }

    // Karta úkolu – vždy stejná, tlačítka vždy na stejném místě (rozhodnutí 4. 12. 2026):
    //   Nová session · Vypustit agenta · Předat session… · Jen zapsat · Zahodit; doporučené je zvýrazněné.
    // autoSeconds>0 = tvůj vlastní úkol: doporučené se po té době samo potvrdí. Návrh od session čeká vždy na tebe.
    void BuildRouteRow(RouteTask t,int autoSeconds) {
        var body=new StackPanel();
        var head=new TextBlock { TextWrapping=TextWrapping.Wrap };
        head.Inlines.Add(new System.Windows.Documents.Run(t.Title) { FontWeight=FontWeights.Bold,FontSize=14,Foreground=Brushes.Ivory });
        SessionInfo origin;
        if(t.Origin.Length>0 && sessions.TryGetValue(t.Origin,out origin))
            head.Inlines.Add(new System.Windows.Documents.Run(T("  návrh od „{0}“",SessionName(origin))) { Foreground=PultDim,FontSize=12 });
        if(t.Priority.Length>0) {
            string pr=t.Priority=="high"?T("vysoká"):t.Priority=="low"?T("nízká"):T("běžná");
            head.Inlines.Add(new System.Windows.Documents.Run(T("  · priorita {0}",pr)) {
                Foreground=t.Priority=="high"?Tone("priorita-vysoka"):PultDim,FontSize=12 });
        }
        body.Children.Add(head);
        var advice=new TextBlock { Foreground=Tone("stav-otazka"),FontSize=12.5,TextWrapping=TextWrapping.Wrap };
        body.Children.Add(advice);
        // Nejasnou složku ukazuje červené varování níž (a zmizí, jakmile ji opravíš); podruhé ji nepsat.
        if(t.Why.Length>0 && t.Why!=TargetProblem(TargetOf(RouteNewFolder(t)))) body.Children.Add(new TextBlock { Text=t.Why,Foreground=PultDim,FontSize=11.5,TextWrapping=TextWrapping.Wrap });
        t.Edit=new TextBox { Text=t.Prompt,FontSize=12.5,Padding=new Thickness(4,3,4,3),Margin=new Thickness(0,5,0,0),TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,
            MaxHeight=120,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Tone("papir"),
            ToolTip=T("Zadání, které se pošle – můžeš ho upravit") };
        AllowImagePaste(t.Edit);
        if(t.Questions.Length>0) body.Children.Add(BuildRouteQuestions(t));
        body.Children.Add(WithPhoto(t.Edit));
        bool unsure=RouteNewFolder(t).Length==0 && FolderChoices("").Count>1;
        body.Children.Add(BuildRouteOptions(t));
        var trouble=new TextBlock { Foreground=Tone("riziko-nebezpeci"),FontSize=12,TextWrapping=TextWrapping.Wrap };
        // Jedno kliknutí místo hledání v seznamu účtů: otevře session rovnou na účtu s rezervou.
        var offerButton=new Button { Padding=new Thickness(10,2,10,2),Margin=new Thickness(0,4,0,0),Cursor=Cursors.Hand,HorizontalAlignment=HorizontalAlignment.Left,
            Foreground=Brushes.Ivory,BorderBrush=PultRim,FontWeight=FontWeights.SemiBold,Background=Tone("pult-tlacitko-silne") };
        ClaudeAccount offer=null;
        offerButton.Click+=delegate {
            if(offer==null) return;
            FillAccountBox(t.AccountBox,RouteNewFolder(t),offer.Folder);
            if(AccountPicked(t.AccountBox).Length>0) RouteDecide(t,"new",null);
        };
        Action check=delegate {
            string why=RouteAccountTrouble(t,RouteNewFolder(t)),where=TargetProblem(TargetOf(RouteNewFolder(t)));
            trouble.Text=string.Join("\n",new[]{ where.Length>0?"⚠ "+where:"",why.Length>0?T("⚠ {0} – vyber jiný účet, nebo počkej na obnovu.",why):"" }.Where(x => x.Length>0));
            trouble.Visibility=trouble.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
            offer=why.Length>0?RouteOffer(t):null;
            if(offer!=null) offerButton.Content=new TextBlock { Text=RouteOfferText(t,offer),TextWrapping=TextWrapping.Wrap };
            offerButton.Visibility=offer!=null?Visibility.Visible:Visibility.Collapsed;
        };
        t.AccountBox.SelectionChanged+=delegate { if(t.AccountBox.SelectedItem!=null) check(); };
        t.FolderBox.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,new TextChangedEventHandler(delegate { check(); }));
        check();
        // Složku nikdo neurčil a na výběr je jich víc: první z nabídky je jen návrh, sama se neotevře.
        if(unsure) autoSeconds=0;
        // Složka se mohla doplnit až v poli na kartě (úkol bez složky), a s ní i účet projektu: rozhoduje to, co karta ukazuje.
        if(trouble.Text.Length>0) autoSeconds=0;
        body.Children.Add(trouble);body.Children.Add(offerButton);
        var buttons=new WrapPanel { Margin=new Thickness(0,6,0,0) };
        var made=new Dictionary<string,Button>();
        Action stop=delegate { if(t.Countdown!=null) { t.Countdown.Stop();t.Countdown=null;foreach(var b in made) b.Value.Content=b.Value.Tag; } };
        Func<string,string,string,Action,Button> button=(id,text,tip,act) => {
            bool strong=id==t.Recommend;
            var b=new Button { Content=text,Tag=text,ToolTip=tip,Padding=new Thickness(strong?10:7,2,strong?10:7,2),Margin=new Thickness(0,0,6,4),Cursor=Cursors.Hand,
                Foreground=Brushes.Ivory,BorderBrush=PultRim,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
                Background=Tone(strong?"pult-tlacitko-silne":"pult-tlacitko") };
            b.Click+=delegate { stop();act(); };
            buttons.Children.Add(b);made[id]=b;return b;
        };
        string agentKey=AgentSession(t);
        string folder=RouteNewFolder(t);
        button("new",T("Nová session"),folder.Length>0?T("Otevře nové okno s vlastním Claudem ve složce {0}; zadání bude jeho první zpráva.",folder):T("Otevře nové okno s vlastním Claudem; zadání bude jeho první zpráva."),
            delegate { RouteDecide(t,"new",null); });
        var agent=button("agent",T("Vypustit agenta"),agentKey==null?T("Není session, která by agenta pustila (hodí se pro věc, která patří k práci běžící session)."):
            T("Session „{0}“ pustí pomocníka (subagenta) na pozadí – věc patří k její práci, výsledek uvidíš u ní.",SessionName(sessions[agentKey])),
            delegate { RouteDecide(t,"agent",agentKey); });
        agent.IsEnabled=agentKey!=null;
        if(agentKey==null) ToolTipService.SetShowOnDisabled(agent,true);
        Button hand=null;
        hand=button("session",T("Předat session…"),T("Vloží zadání do jiné běžící session (když pracuje, počká, až bude volná)."),delegate {
            var menu=new ContextMenu();
            foreach(var s in sessions.Values.Where(i => i.Key!=t.Origin).OrderBy(i => i.Title)) {
                string key=s.Key;
                var item=new MenuItem { Header="„"+SessionName(s)+"“"+(s.State=="idle"?"":T(" (pracuje – počká)"))+(key==t.Target?T("  ← doporučeno"):"") };
                item.Click+=delegate { RouteDecide(t,"session",key); };
                menu.Items.Add(item);
            }
            if(menu.Items.Count==0) { PultSay(T("Jiná běžící session není."));return; }
            menu.PlacementTarget=hand;menu.IsOpen=true;
        });
        button("note",T("Jen zapsat"),T("Zapíše do questů na později."),delegate { RouteDecide(t,"note",null); });
        button("drop",T("Zahodit"),T("Úkol zahodit – nikam se neposílá ani nezapisuje."),delegate { RouteRemove(t);PultSay(T("„{0}“ zahozeno.",t.Title)); });
        SessionInfo target;
        // Vlastní úkol (s odpočtem nebo s otázkami průvodce): výchozí je nová session, rada rozdělovače jen jako poznámka.
        string hint=t.Origin.Length==0 && t.Target=="note"?T("jen zapsat"):
            t.Origin.Length==0 && sessions.TryGetValue(t.Target,out target)?T("předat „{0}“",SessionName(target))+(target.State=="idle"?"":T(" (teď pracuje, počká)")):"";
        if(t.Origin.Length==0) advice.Text=T("Výchozí: nová session")+(folder.Length>0?" · "+folder:"")+
            (unsure?T(" – složka je jen návrh, zkontroluj ji a klikni na Nová session."):autoSeconds>0?T(" – otevře se sama za {0} s (klik do karty odpočet zastaví).",autoSeconds):".")+
            (hint.Length>0?T(" Claude radí: {0} – chceš-li, klikni na to.",hint):"");
        else advice.Text=T("Doporučuji: {0}",t.Recommend=="new"?T("nová session")+(folder.Length>0?" · "+folder:""):
            t.Recommend=="agent"?(agentKey!=null?T("agent v „{0}“",SessionName(sessions[agentKey])):T("agent")):
            t.Recommend=="session"?(sessions.TryGetValue(t.Target,out target)?T("předat „{0}“",SessionName(target))+(target.State=="idle"?"":T(" (teď pracuje, počká)")):T("předat session")):
            t.Recommend=="note"?T("jen zapsat"):T("vyber sám"));
        body.Children.Add(buttons);
        t.Edit.TextChanged+=delegate { stop(); };
        t.View=new Border { Child=body,Background=PultCard,BorderBrush=Tone("stav-otazka"),BorderThickness=new Thickness(3,0,0,0),
            CornerRadius=new CornerRadius(4),Padding=new Thickness(10,8,10,6),Margin=new Thickness(0,0,0,8) };
        t.View.PreviewMouseDown+=delegate { stop(); };
        routeList.Children.Add(t.View);
        // Odpočet běží VŽDY na „Nová session“ (uživatel 7. 12. 2026: „default s odpočtem má být nová session, občas předává
        // automaticky, ale špatně“). Dřív se samo potvrdilo doporučení rozdělovače – i „Předat session…“ do běžící session,
        // a když Claude session netrefil, zadání skončilo v cizím rozhovoru. Předat / agenta / zapsat jen zvýrazní a radí,
        // potvrdit to musíš klikem. Nová session nic nepokazí (zavřeš ji), špatné předání ano.
        Button chosen;
        if(autoSeconds>0 && made.TryGetValue("new",out chosen) && chosen.IsEnabled) {
            int left=autoSeconds;
            chosen.Content=chosen.Tag+" · "+left;
            t.Countdown=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
            t.Countdown.Tick+=delegate {
                if(--left>0) { chosen.Content=chosen.Tag+" · "+left;return; }
                stop();
                check();
                if(trouble.Text.Length>0) return;   // limit došel během odpočtu: počkat na volbu účtu
                RouteDecide(t,"new",null);
            };
            t.Countdown.Start();
        }
    }
    // Pod zadáním (rozhodnutí 7. 12. 2026): složka nové session (běžící session a naposledy použité, jde i napsat cestu)
    // a „jako koordinátor“ – nová session úkol jen rozdělí, rozpis ti dá ke schválení a pak pustí workery na pozadí,
    // každého ve vlastní git worktree; uvidíš je tady v pultu pod ní (PultWorkers.cs), ne jako nová okna.
    UIElement BuildRouteOptions(RouteTask t) {
        var row=new WrapPanel { Margin=new Thickness(0,5,0,0) };
        row.Children.Add(new TextBlock { Text=T("Složka:"),Foreground=PultDim,FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0) });
        t.FolderBox=new ComboBox { IsEditable=true,MinWidth=220,MaxWidth=320,FontSize=12,Margin=new Thickness(0,0,10,0),
            ToolTip=T("Kde se otevře nová session (koordinátor i jeho workeři). Vyber nebo napiš cestu v Linuxu (WSL). Když je stejná složka ve dvou Linuxech, napiš před ni jméno: Debian:/home/…") };
        FillFolders(t.FolderBox,RouteNewFolder(t));
        row.Children.Add(t.FolderBox);
        row.Children.Add(new TextBlock { Text=T("Účet:"),Foreground=PultDim,FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0) });
        t.AccountBox=AccountBox(t.FolderBox.Text.Trim(),t.Account);t.AccountBox.Margin=new Thickness(0,0,10,0);
        row.Children.Add(t.AccountBox);
        // Jiná složka = jiný projekt: „auto“ se přepočítá, ručně zvolený účet zůstane.
        t.FolderBox.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,new TextChangedEventHandler(delegate {
            FillAccountBox(t.AccountBox,t.FolderBox.Text.Trim(),AccountPicked(t.AccountBox)); }));
        t.Coordinator=new CheckBox { Content=T("jako koordinátor"),Foreground=Brushes.Ivory,FontSize=12,VerticalAlignment=VerticalAlignment.Center,
            ToolTip=T("Nová session úkol rozdělí na části, rozpis ti ukáže ke schválení a pak pustí workery na pozadí (každý ve vlastní git worktree). "+
                    "Workeři se ukážou v pultu pod ní – stav, povolení, výsledek; okno otevřeš jen když chceš.") };
        row.Children.Add(t.Coordinator);
        // Viditelně, ne jen v bublině (uživatel 7. 12. 2026: „aby člověk věděl, co to znamená“).
        row.Children.Add(new TextBlock { Text=T("ⓘ rozdělí úkol na části a každou pustí jako pomocníka na pozadí"),Foreground=PultDim,FontSize=11,
            VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,0,0),ToolTip=t.Coordinator.ToolTip,Cursor=Cursors.Help });
        return row;
    }
    // Nabídka složek pro novou session: běžící session a naposledy použité; initial (je-li) nahoře a předvybraná,
    // jinak první z nabídky. Společné pro kartu úkolu i „jako koordinátor“ u Nového úkolu.
    void FillFolders(ComboBox box,string initial) {
        var folders=FolderChoices(initial);
        box.Items.Clear();
        foreach(string f in folders) box.Items.Add(f);
        box.Text=initial.Length>0?initial:folders.FirstOrDefault()??"";
    }
    // Stejná nabídka pro webový pult (WebPult.cs) – běžící session a naposledy použité složky, initial nahoře.
    List<string> FolderChoices(string initial) {
        var known=KnownFolders();
        var folders=known.Select(l => l.Split('\t')).Where(p => p[1].StartsWith("/")).Select(p => TargetLabel(p[0],p[1],known)).Distinct().Take(12).ToList();
        if(initial.Length>0 && !folders.Contains(initial)) folders.Insert(0,initial);
        return folders;
    }
    // Průvodce zadáním: otázky nad zadáním, ke každé pole. Enter skočí na další otázku (Shift+Enter = nový řádek);
    // na co neodpovíš, to se do zadání nepřipíše.
    UIElement BuildRouteQuestions(RouteTask t) {
        var box=new StackPanel { Margin=new Thickness(0,6,0,0) };
        box.Children.Add(new TextBlock { Text=T("✦ Claude se doptává – doplň, co víš (nepovinné, prázdné se vynechá):"),Foreground=Tone("pult-titulek"),FontSize=12.5 });
        foreach(string q in t.Questions) {
            box.Children.Add(new TextBlock { Text=q,Foreground=Brushes.Ivory,FontSize=12.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,2) });
            var answer=new TextBox { FontSize=12.5,Padding=new Thickness(4,2,4,2),TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,MaxHeight=80,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Tone("papir") };
            answer.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.Key!=Key.Enter || (Keyboard.Modifiers&ModifierKeys.Shift)!=0) return;
                e.Handled=true;
                int at=t.Answers.FindIndex(a => a.Value==answer);
                if(at+1<t.Answers.Count) t.Answers[at+1].Value.Focus();else t.Edit.Focus();
            };
            AllowImagePaste(answer);
            t.Answers.Add(new KeyValuePair<string,TextBox>(q,answer));
            box.Children.Add(WithPhoto(answer));
        }
        box.Children.Add(new TextBlock { Text=T("Zadání (odpovědi se k němu připojí při odeslání):"),Foreground=PultDim,FontSize=11.5,Margin=new Thickness(0,6,0,0) });
        // Kurzor do první otázky jen když nepíšeš jinde (pole Nový úkol, nebo nikde v pultu) – nebrat ho z rozepsané odpovědi.
        bool free=routeInput.IsKeyboardFocusWithin || !pult.IsKeyboardFocusWithin;
        if(free && t.Answers.Count>0) t.Answers[0].Value.Dispatcher.BeginInvoke(new Action(delegate { t.Answers[0].Value.Focus(); }),DispatcherPriority.Input);
        return box;
    }
    string RouteFullPrompt(RouteTask t) {
        string prompt=t.Edit.Text.Trim();
        var filled=t.Answers.Where(a => a.Value.Text.Trim().Length>0).ToList();
        if(filled.Count==0) return prompt;
        return prompt+"\n\n"+T("Upřesnění:")+"\n"+string.Join("\n",filled.Select(a => "- "+a.Key+" → "+a.Value.Text.Trim()));
    }
    void RouteRemove(RouteTask t) {
        if(t.Countdown!=null) t.Countdown.Stop();
        bool had=t.View!=null && t.View.IsKeyboardFocusWithin;
        routeTasks.Remove(t);routeList.Children.Remove(t.View);
        // Odeslaný/zahozený úkol zmizel i s polem, kde byl kurzor → fokus dál (Pult.cs PultRefocus).
        if(had) { pultRefocus=true;PultRefocus(null); }
    }

    // Provedení volby z karty. Do běžící session (předat i agent) jde zadání stejnou cestou jako odpověď z pultu;
    // když session pracuje nebo nemá vpředu svou záložku, karta se změní na řádek „čeká“ a odejde sama, až to půjde.
    void RouteDecide(RouteTask t,string action,string key) {
        string prompt=RouteFullPrompt(t);
        if(prompt.Length==0) { PultSay(T("Zadání je prázdné."));return; }
        if(action=="note") { AddQuest(t.Title+": "+prompt);RouteRemove(t);PultSay(T("„{0}“ zapsáno do questů.",t.Title));return; }
        bool coordinator=t.Coordinator!=null && t.Coordinator.IsChecked==true;
        if(coordinator && action!="new") { PultSay(T("Koordinátor je vždy nová session – klikni Nová session."));return; }
        // Koordinátor = nová session se skillem /koordinator (connector/skills): rozpis ke schválení, pak workery na pozadí.
        if(coordinator) prompt="/koordinator "+prompt;
        if(action=="new") { if(RouteNewSession(RouteNewFolder(t),t.Title,prompt,AccountPicked(t.AccountBox),true)) RouteRemove(t);return; }
        SessionInfo s;
        if(key==null || !sessions.TryGetValue(key,out s)) { PultSay(T("Ta session už neběží – vyber jinou volbu."));return; }
        if(action=="agent")
            prompt=T("{0} z pultu Abyssy: tohle patří k tvé práci – pusť na to subagenta (nástroj Agent), ať tvoje hlavní práce běží dál, "+
                   "a výsledek mu pak stručně shrň.\n\nÚkol „{1}“:\n{2}",UserName,t.Title,prompt);
        // Tichou cestou (PultQuiet.cs) zpráva dojde i session, která pracuje nebo nemá vlastní okno (vestavěný terminál). Do 30. 12. 2026
        // se tu čekalo na její okno; session na stole žádné nemá, takže klik vypadal, že nic neudělal, a zadání neodešlo nikdy (quest:219).
        IntPtr host;
        bool window=sessionHosts.TryGetValue(key,out host) && IsWindow(host);
        string way=RouteWay(QuietSendOn && !prompt.StartsWith("/"),window,s.State=="idle" && !continuing && window && WrongTab(s,host)==null);
        if(way=="nejde") { PultSay(T("Do „{0}“ to odsud poslat nejde – vyber Nová session.",SessionName(s)));return; }
        // Karta se dá vrátit i s tím, co jsi na ní upravil.
        t.Prompt=RouteFullPrompt(t);t.Questions=new string[0];t.Folder=RouteNewFolder(t);t.Account=AccountPicked(t.AccountBox);
        RouteRemove(t);
        if(way=="zprava") {
            Action<string> back=reason => {
                t.Answers.Clear();routeTasks.Add(t);BuildRouteRow(t,0);
                PultSay(T("„{0}“ se nedoručilo ({1}). Karta je zpátky, vyber znovu.",t.Title,reason));
            };
            if(!TrySendQuiet(key,prompt,new PultRow { Undelivered=reason => {
                if(sessionHosts.TryGetValue(key,out host) && IsWindow(host)) RouteQueue(t,key,prompt);else back(reason);
            } },null)) back(T("zprávu se nepodařilo zapsat"));
            return;
        }
        if(way=="terminal") { SendToSession(key,prompt,new PultRow());return; }
        RouteQueue(t,key,prompt);
    }
    // Kudy zadání do běžící session: zprava = tichou cestou hned, terminal = napsat do okna hned, ceka = do okna, až to půjde,
    // nejde = nemá okno a tichá cesta je vypnutá. Samostatně kvůli testu (tests/prevod_check.py).
    internal static string RouteWay(bool quiet,bool window,bool ready) { return quiet?"zprava":!window?"nejde":ready?"terminal":"ceka"; }
    void RouteQueue(RouteTask t,string key,string prompt) {
        SessionInfo s;
        if(!sessions.TryGetValue(key,out s)) return;
        var queued=new RouteTask { Title=t.Title,Target=key,Folder=RouteNewFolder(t),Prompt=prompt,Edit=new TextBox { Text=prompt } };
        routeTasks.Add(queued);BuildPendingRow(queued,s);
        PultSay(T("„{0}“ počká na „{1}“ a odejde, až bude volná.",t.Title,SessionName(s)));
    }

    // Nová session s hotovým zadáním: zadání do begin-<id>.txt, nové okno terminálu spustí `connect.py begin <id>` → claude "zadání".
    // confirmed = klikl jsi na kartě, která na limit upozorňuje. Jinak se na účtu bez limitu nic neotevře a úkol dostane kartu.
    bool RouteNewSession(string folder,string title,string prompt,string account="",bool confirmed=false) {
        // Kam přesně: při nejasnosti se nic neotevře a zadání počká na kartě (Launch.cs PickTarget).
        var target=TargetOf(folder);
        if(target.Problem.Length>0) {
            if(confirmed) { PultSay(TargetProblem(target));return false; }   // karta zůstává, vyber na ní
            return RouteCardBack(folder,title,prompt,account,TargetProblem(target));
        }
        string cwd=target.Cwd,label=TargetLabel(target.Distro,cwd,KnownFolders());
        if(!confirmed && AccountTrouble(account.Length>0?ReadAccounts().FirstOrDefault(a => a.Folder==account):AutoAccount(cwd)).Length>0)
            return RouteAccountCard(label,title,prompt,account);
        PultSay(T("Ověřuji složku {0}…",label));
        CheckTarget(target.Distro,cwd,delegate(string problem,string distro,bool connector) {
            if(problem==null && !connector) problem=T("V Linuxu {0} není připojený konektor Abyssy. Připoj ho v prvním nastavení a připojení.",distro);
            if(problem!=null) { RouteCardBack(label,title,prompt,account,problem);return; }
            if(!StartLaunch(distro,cwd,title,prompt,account)) { RouteCardBack(label,title,prompt,account,T("zadání se nepodařilo zapsat."));return; }
            var on=account.Length>0?ReadAccounts().FirstOrDefault(a => a.Folder==account):AutoAccount(cwd);
            PultSay(on==null?T("Otevírám novou session ve složce {0}.",label):T("Otevírám novou session ve složce {0} na účtu {1}.",label,AccountName(on)));
        });
        return true;
    }

    // Obrázek do pultu jako do terminálu (rozhodnutí 4. 12. 2026): Ctrl+V obrázku ze schránky (výstřižek, screenshot) nebo
    // přetažení obrázku uloží PNG mezi snímky (%LOCALAPPDATA%\Gothelper\snimky, maže se po 7 dnech) a do textu vloží
    // jeho cestu z pohledu Linuxu (/mnt/c/…). Claude si obrázek podle cesty otevře, ať zpráva skončí v kterékoli session.
    void AllowImagePaste(TextBox box) {
        box.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
            if(e.Key!=Key.V || (Keyboard.Modifiers&ModifierKeys.Control)==0) return;
            string path=null;
            try {
                if(Clipboard.ContainsImage()) path=SaveImage(Clipboard.GetImage());
                else if(Clipboard.ContainsFileDropList()) path=Clipboard.GetFileDropList().Cast<string>().FirstOrDefault(IsImageFile);
            } catch(System.Runtime.InteropServices.ExternalException) { return; }
            if(path==null) return;   // obyčejný text vloží TextBox sám
            e.Handled=true;InsertImagePath(box,path);
        };
        box.AllowDrop=true;
        box.PreviewDragOver+=delegate(object sender,DragEventArgs e) {
            if(e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects=DragDropEffects.Copy;e.Handled=true; }
        };
        box.PreviewDrop+=delegate(object sender,DragEventArgs e) {
            var files=e.Data.GetData(DataFormats.FileDrop) as string[];
            if(files==null) return;
            foreach(string file in files.Where(IsImageFile)) InsertImagePath(box,file);
            e.Handled=true;
        };
    }
    // 📷 vedle pole (uživatel 4. 12. 2026: „vyfotit u inputu, kam pro to jdu“): snímek toho, co chceš ukázat – výřez, okno, ve kterém
    // jsi byl před pultem (třeba chat), nebo celá obrazovka – se uloží mezi snímky a jeho cesta se vloží do tohohle pole,
    // stejně jako obrázek vložený přes Ctrl+V. Pak připíšeš komentář a odešleš jako obvykle.
    // send = co v tom poli dělá Enter; po diktování (🎤, Hlas.cs) ho nahradí tlačítko Odeslat.
    UIElement WithPhoto(TextBox box,Action send=null) {
        var dock=new DockPanel();
        var camera=new Button { Content="📷",ToolTip=T("Vyfotit a vložit sem: výřez, okno před pultem nebo celá obrazovka"),Cursor=Cursors.Hand,
            Padding=new Thickness(6,0,6,0),Margin=new Thickness(4,box.Margin.Top,0,box.Margin.Bottom),VerticalAlignment=VerticalAlignment.Stretch,
            Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko"),FontSize=14 };
        DockPanel.SetDock(camera,Dock.Right);
        dock.Children.Add(camera);AddVoice(dock,box,send);dock.Children.Add(box);
        camera.Click+=delegate {
            var menu=new ContextMenu();
            Action<string,Action> item=(text,act) => { var m=new MenuItem { Header=text };m.Click+=delegate { act(); };menu.Items.Add(m); };
            item(T("Výřez… (táhni obdélník, Esc = zpět)"),delegate {
                pult.Hide();
                PickRegion(delegate(string path) { ShowPult();if(path!=null) PhotoDone(box,path); });
            });
            if(lastForeign!=IntPtr.Zero && IsWindow(lastForeign)) {
                var text=new StringBuilder(80);GetWindowText(lastForeign,text,text.Capacity);
                string title=text.Length>40?text.ToString(0,40)+"…":text.ToString();
                item(title.Length>0?T("Okno před pultem („{0}“)",title):T("Okno před pultem"),delegate {
                    string path=ShootWindow(lastForeign);
                    if(path!=null) PhotoDone(box,path);else PultSay(T("Okno vyfotit nešlo (je minimalizované?) – zkus výřez."));
                });
            }
            item(T("Celá obrazovka (monitor s myší)"),delegate {
                ShootScreenSoon(delegate(string path) { if(path!=null) PhotoDone(box,path);else PultSay(T("Obrazovku vyfotit nešlo.")); });
            });
            menu.PlacementTarget=camera;menu.IsOpen=true;
        };
        return dock;
    }
    void PhotoDone(TextBox box,string path) {
        box.CaretIndex=box.Text.Length;
        InsertImagePath(box,path);
        box.Focus();
        PultSay(T("Snímek vložen – připiš komentář a odešli."));
    }
    static bool IsImageFile(string f) { return new[]{".png",".jpg",".jpeg",".gif",".webp",".bmp"}.Contains(Path.GetExtension(f).ToLowerInvariant()); }
    string SaveImage(System.Windows.Media.Imaging.BitmapSource image) {
        if(image==null) return null;
        string path=ShotFile();
        try {
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            using(var file=File.Create(path)) encoder.Save(file);
            return path;
        } catch(IOException ex) { PultSay(T("Obrázek se nepodařilo uložit: {0}",ex.Message));return null; }
        catch(UnauthorizedAccessException ex) { PultSay(T("Obrázek se nepodařilo uložit: {0}",ex.Message));return null; }
    }
    void InsertImagePath(TextBox box,string path) {
        string text=WslPath(path);
        int at=box.CaretIndex;
        string before=at>0 && !char.IsWhiteSpace(box.Text[at-1])?" ":"";
        box.Text=box.Text.Insert(at,before+text+" ");
        box.CaretIndex=at+before.Length+text.Length+1;
        PultSay(T("Obrázek vložen jako cesta – Claude si ho otevře."));
    }

    // Víc session v záložkách jednoho okna Windows Terminalu (rozhodnutí 4. 12. 2026: odpověď z pultu pro „Abyssin pult“ skončila
    // v jiné session): okno je pro všechny stejné a psát se smí jen tehdy, když je vpředu záložka té správné session.
    // Titulek okna = titulek aktivní záložky, Claude Code do něj dává název session (ai-title). Nesedí-li, nepíše se nic.
    string WrongTab(SessionInfo s,IntPtr host) {
        bool shared=sessionHosts.Any(p => p.Value==host && p.Key!=s.Key && sessions.ContainsKey(p.Key));
        if(!shared) return null;
        var text=new StringBuilder(512);GetWindowText(host,text,text.Capacity);
        string title=text.ToString().ToLowerInvariant();
        string mine=(s.Title??"").ToLowerInvariant();
        if(mine.Length>0 && title.Contains(mine.Length>30?mine.Substring(0,30):mine)) return null;
        return T("„{0}“ je záložka v okně s jinými session a vpředu je teď jiná záložka. "+
               "Přepni na její záložku (nebo ji měj v samostatném okně) a pošli znovu – nic jsem nenapsala.",s.Title.Length>0?s.Title:s.Folder);
    }
}
