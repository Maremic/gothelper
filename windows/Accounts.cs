using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Forms=System.Windows.Forms;

// Dva účty Claude (uživatel 3. 12. 2026: „přepínám mezi dvěma účty, přihlašování je zdlouhavé a zapomínám, na kterém jsem“).
// Každý účet má vlastní složku nastavení v Linuxu (~/.claude a ~/.claude-<jméno>, viz connect.py account-setup), obě zůstávají
// přihlášené. Abyssa jen volí, se kterou složkou spustí nového Clauda (CLAUDE_CONFIG_DIR) – běžící session zůstávají, jak jsou.
// Kde to vidíš: v nabídce u „Nový Claude“ (· jana@…) a v jeho podnabídce s kredity obou účtů. Žádný odznak navíc (uživatel).
// accounts.txt (složka<TAB>e-mail účtu<TAB>konec přihlášení v Unix ms<TAB>kdo je v ní přihlášený teď) píše konektor (note_accounts),
// limits-<složka>.txt kredity každého účtu, ucet.txt = zvolená složka.
// Účet nikdy nezmizí (rozhodnutí 9. 12. 2026): odhlášený nebo omylem přihlášený na jiný e-mail se ukáže s „Přihlásit znovu“.
partial class Abyssa {
    sealed class ClaudeAccount {
        public string Folder,Email,Current; public double Five=-1,Week=-1; public DateTime LoginUntil=DateTime.MinValue;
        public bool Same;   // jiná složka je přihlášená na stejný e-mail (jedna z nich omylem)
        // Opravdu přihlášený na svůj účet: jde na něm otevřít nové okno a nabízet ho v radách.
        public bool LoggedIn { get { return Email.Length>0 && Current==Email && !Same && (LoginUntil==DateTime.MinValue || LoginUntil>DateTime.Now); } }
    }

    List<ClaudeAccount> ReadAccounts() {
        var list=new List<ClaudeAccount>();
        try {
            foreach(var line in File.ReadAllLines(Path.Combine(bridgeDir,"accounts.txt"))) {
                var p=line.Split('\t');
                if(p.Length<2 || !SafeArg(p[0],"^/[A-Za-z0-9._/-]+$")) continue;
                var a=new ClaudeAccount { Folder=p[0],Email=p[1].Trim() };
                // Starší konektor píše jen dva sloupce: kdo je přihlášený = e-mail účtu.
                a.Current=p.Length>=4?p[3].Trim():a.Email;
                long until;
                if(p.Length>=3 && long.TryParse(p[2].Trim(),out until) && until>0) a.LoginUntil=FromUnix(until/1000);
                // Kredity: jen čerstvé (12 h), jinak nevíme. Okno, které se mezitím obnovilo, je prázdné.
                string limits=Path.Combine(bridgeDir,"limits-"+System.Text.RegularExpressions.Regex.Replace(Path.GetFileName(a.Folder),"[^A-Za-z0-9._-]","")+".txt");
                if(File.Exists(limits) && DateTime.UtcNow-File.GetLastWriteTimeUtc(limits)<TimeSpan.FromHours(12)) {
                    var l=File.ReadAllLines(limits);var c=System.Globalization.CultureInfo.InvariantCulture;
                    double v;long t;
                    if(l.Length>=4) {
                        if(double.TryParse(l[0],System.Globalization.NumberStyles.Float,c,out v)) a.Five=long.TryParse(l[1],out t) && FromUnix(t)<=DateTime.Now?0:v;
                        if(double.TryParse(l[2],System.Globalization.NumberStyles.Float,c,out v)) a.Week=long.TryParse(l[3],out t) && FromUnix(t)<=DateTime.Now?0:v;
                    }
                }
                list.Add(a);
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        foreach(var a in list) a.Same=a.Current.Length>0 && list.Any(b => b!=a && b.Current==a.Current);
        return list;
    }

    // Zvolený účet pro nová okna (prázdné = výchozí ~/.claude). Neexistující volba (smazaná složka) = výchozí.
    // Bez výslovné volby (ucet.txt) = účet nejnověji založené session (uživatel 4. 12. 2026: „už jsme na infu a ona
    // pořád radí a otevírá okna ze starého účtu“ – dřív to byl vždy výchozí ~/.claude).
    ClaudeAccount ChosenAccount(List<ClaudeAccount> all) {
        string chosen=CurrentAccountFolder();
        return all.FirstOrDefault(a => a.Folder==chosen) ?? all.FirstOrDefault();
    }
    string CurrentAccountFolder() {
        string chosen="";
        try { chosen=File.ReadAllText(Path.Combine(bridgeDir,"ucet.txt")).Trim(); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        if(chosen.Length>0) return chosen;
        // Nejnověji ZALOŽENÁ session (ne poslední zadání: úkol poslaný z pultu do staré session by účet přepínal tam a zpět).
        var last=sessions.Values.Where(s => s.Account.Length>0)
            .OrderByDescending(s => { try { return File.GetCreationTimeUtc(Path.Combine(bridgeDir,"session-"+s.Key+".txt")); } catch(IOException) { return DateTime.MinValue; } })
            .FirstOrDefault();
        return last!=null?last.Account:"";
    }
    string AccountLimitsPath(string folder) {
        return Path.Combine(bridgeDir,"limits-"+System.Text.RegularExpressions.Regex.Replace(Path.GetFileName(folder),"[^A-Za-z0-9._-]","")+".txt");
    }
    void ChooseAccount(ClaudeAccount a) {
        try { File.WriteAllText(Path.Combine(bridgeDir,"ucet.txt"),a.Folder); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        Say("Nová okna Clauda: "+AccountName(a)+". Běžící session zůstávají na svém účtu – na svitku nebo v pultu je jde Převzít.");
    }
    // Session běží na jiném účtu, než je teď zvolený pro nová okna → nabídnout „Převzít“ (connect.py takeover).
    // Prázdný účet = session ze starší verze konektoru, nevíme → nic nenabízet.
    bool OnOtherAccount(SessionInfo s) {
        var now=ChosenAccount(ReadAccounts());
        return s.Account.Length>0 && now!=null && now.Folder!=s.Account;
    }
    // Kam převzít session, která stojí na limitu svého účtu (28. 12. 2026: Převzít se ukázalo, až když uživatel účet přepnul ručně).
    // Zvolený účet, když je jiný a má rezervu, jinak nejvolnější (FreeAccount). Projekt s pravidlem účtu smí jen na svůj účet.
    // null = není kam, session počká na obnovu. Čistá funkce: kontroluje ji tests/ProjectAccountCheck.cs.
    static ClaudeAccount RescueAccount(List<ClaudeAccount> all,ClaudeAccount chosen,string own,string rule,double reserve) {
        var allowed=all.Where(a => a.Folder!=own && (rule.Length==0 || a==RuleAccount(all,rule))).ToList();
        if(chosen!=null) { var first=FreeAccount(allowed.Where(a => a==chosen).ToList(),null,reserve);if(first!=null) return first; }
        return FreeAccount(allowed,null,reserve);
    }
    ClaudeAccount LimitRescue(SessionInfo s) {
        if(s.FailKind!="rate_limit" || s.Account.Length==0) return null;
        var all=ReadAccounts();
        return RescueAccount(all,ChosenAccount(all),s.Account,ProjectAccountRule(s.Cwd),AccountReserve());
    }
    // Účet, na který session převezme tlačítko Převzít; null = tlačítko se neukáže.
    ClaudeAccount TakeOverTarget(SessionInfo s) { return LimitRescue(s) ?? (OnOtherAccount(s)?ChosenAccount(ReadAccounts()):null); }
    string AccountNameOf(string folder) {
        var a=ReadAccounts().FirstOrDefault(x => x.Folder==folder);
        return a!=null?AccountName(a):Path.GetFileName(folder);
    }
    static string AccountName(ClaudeAccount a) { return a.Email.Length>0?a.Email:Path.GetFileName(a.Folder)+" (zatím nepřihlášený)"; }
    static string AccountCredits(ClaudeAccount a) {
        var parts=new List<string>();
        if(a.Five>=0) parts.Add("5 h "+Math.Round(a.Five)+" %");
        if(a.Week>=0) parts.Add("týden "+Math.Round(a.Week)+" %");
        return parts.Count>0?" · "+string.Join(", ",parts):"";
    }
    // Stav přihlášení za jménem účtu: „přihlášený do 23. 12.“ (~30 dní od /login, pak znovu s dvoufázovým ověřením, viz GuideLogins),
    // „odhlášený“, „teď přihlášený jako info@…“ (/login vybral jiný účet).
    static string AccountLogin(ClaudeAccount a) {
        if(a.Email.Length==0) return "";
        if(a.Current.Length==0) return " · odhlášený";
        if(a.Current!=a.Email) return " · teď přihlášený jako "+a.Current;
        if(a.Same) return " · stejný účet jako jiná složka";
        if(a.LoginUntil==DateTime.MinValue) return "";
        return a.LoginUntil<=DateTime.Now?" · přihlášení vypršelo":" · přihlášený do "+a.LoginUntil.ToString("d. M.");
    }
    // Potřebuje nové přihlášení: odhlášený, na cizím účtu, vypršelý nebo končí do LoginWarnDays (Guide.cs).
    static bool AccountNeedsLogin(ClaudeAccount a) {
        return !a.LoggedIn || (a.LoginUntil!=DateTime.MinValue && a.LoginUntil<=DateTime.Now.AddDays(LoginWarnDays));
    }

    // ---- Účet podle projektu a volba u Nového úkolu (uživatel 17. 12. 2026: „easy přepínač, auto, nebo každému přidělit jeden projekt“) ----
    // Pravidlo projektu = 4. pole v projekty.txt (Projects.cs), platí pro každou novou session v jeho složce. Auto = pravidlo projektu,
    // jinak účet zvolený v menu. Na jiný účet se kvůli vyčerpanému limitu nic nepřehazuje samo: karta počká,
    // nabídne tlačítkem účet s rezervou (FreeAccount) a rozhodneš ty.
    // Navázat, Předat a Převzít jdou dál na účet zvolený v menu, obnova po restartu taky.
    static string ProjectAccountRule(string cwd) {
        string key=ProjectKey(cwd);
        if(key.Length==0) return "";
        var parts=SettingIn(projectsPath,key,"").Split('|');
        return parts.Length>3?parts[3].Trim():"";
    }
    static ClaudeAccount RuleAccount(List<ClaudeAccount> all,string rule) {
        return rule.Length==0?null:all.FirstOrDefault(a => Path.GetFileName(a.Folder).Equals(rule,StringComparison.OrdinalIgnoreCase));
    }
    ClaudeAccount AutoAccount(string cwd) {
        var all=ReadAccounts();
        return RuleAccount(all,ProjectAccountRule(cwd)) ?? ChosenAccount(all);
    }
    // Proč na účtu teď nejde začít ("" = jde): odhlášený nebo vyčerpaný limit.
    string AccountTrouble(ClaudeAccount a) {
        if(a==null) return "";
        if(!a.LoggedIn) return T("{0} není přihlášený",AccountName(a));
        return a.Five>=100 || a.Week>=100?T("{0} má vyčerpaný limit",AccountName(a)):"";
    }
    // Účet, který karta nabídne místo zablokovaného: přihlášený, 5h i týdenní limit pod rezervou, nejméně vyčerpaný první.
    // Účet, u kterého čísla neznáme, až nakonec. null = není kam. Stejné pravidlo má převzetí po limitu (connect.py
    // takeover_target) – měnit obojí. Čistá funkce: kontroluje ji tests/ProjectAccountCheck.cs.
    static ClaudeAccount FreeAccount(List<ClaudeAccount> all,ClaudeAccount blocked,double reserve) {
        return all.Where(a => a!=blocked && a.LoggedIn && a.Five<reserve && a.Week<reserve)
            .OrderBy(a => a.Five<0?1:0).ThenBy(a => a.Five).ThenBy(a => a.Folder,StringComparer.Ordinal).FirstOrDefault();
    }
    // Od kolika procent se účet už nenabízí: společné nastavení s převzetím po limitu (prevzeti.txt, rezerva_procent).
    double AccountReserve() {
        int percent;
        string value=SettingIn(Path.Combine(Path.GetDirectoryName(bridgeDir),"prevzeti.txt"),"rezerva_procent","90").Split('#')[0].Trim();
        return int.TryParse(value,out percent)?Math.Max(1,Math.Min(100,percent)):90;
    }
    // Nový text projekty.txt s účtem projektu ("" = bez pravidla). Ostatní řádky, pole i poznámky zůstanou, jak jsou.
    static string WithProjectAccount(string text,string key,string account) {
        var lines=text.Replace("\r\n","\n").TrimEnd('\n').Split('\n').ToList();
        int at=lines.FindIndex(l => !l.TrimStart().StartsWith("#") && l.IndexOf('=')>0 && l.Substring(0,l.IndexOf('=')).Trim().Equals(key,StringComparison.OrdinalIgnoreCase));
        if(at<0 && account.Length==0) return text;
        var parts=(at<0?key:lines[at].Substring(lines[at].IndexOf('=')+1)).Split('|').Select(p => p.Trim()).ToList();
        while(parts.Count<4) parts.Add("");
        parts[3]=account;
        while(parts.Count>1 && parts[parts.Count-1].Length==0) parts.RemoveAt(parts.Count-1);
        string line=key+" = "+string.Join(" | ",parts);
        if(at<0) lines.Add(line);else lines[at]=line;
        return string.Join("\r\n",lines)+"\r\n";
    }
    void SetProjectAccount(string key,string name,ClaudeAccount a) {
        try {
            string text=File.Exists(projectsPath)?File.ReadAllText(projectsPath):ProjectsDefault;
            File.WriteAllText(projectsPath,WithProjectAccount(text,key,a==null?"":Path.GetFileName(a.Folder)),new System.Text.UTF8Encoding(true));
        } catch(IOException ex) { Say(T("Nepodařilo se uložit: {0}",ex.Message));return; }
        catch(UnauthorizedAccessException ex) { Say(T("Nepodařilo se uložit: {0}",ex.Message));return; }
        Say(a==null?T("Projekt {0}: nové session půjdou na zvolený účet.",name):T("Projekt {0}: nové session půjdou na {1}.",name,AccountName(a)));
    }
    // Menu Nový Claude → Účty projektů: projekty z běžících session, naposledy použitých složek a projekty.txt.
    void FillProjectAccounts(Forms.ToolStripMenuItem menu,List<ClaudeAccount> all) {
        var keys=sessions.Values.Select(s => ProjectKey(s.Cwd)).Concat(RecentFolders().Select(l => ProjectKey(l.Split('\t')[1]))).ToList();
        try { keys.AddRange(File.ReadAllLines(projectsPath).Where(l => !l.TrimStart().StartsWith("#") && l.IndexOf('=')>0).Select(l => l.Substring(0,l.IndexOf('=')).Trim())); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        var group=new Forms.ToolStripMenuItem(T("Účty projektů"));
        foreach(string one in keys.Where(k => k.Length>0 && !k.StartsWith(".")).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(k => k)) {
            string key=one,rule=ProjectAccountRule("/home/x/"+key),name=SettingTextIn(projectsPath,key,"").Split('|')[0].Trim();
            if(name.Length==0) name=key;
            var now=RuleAccount(all,rule);
            var item=new Forms.ToolStripMenuItem(name+(now!=null?" · "+AccountName(now):""));
            item.DropDownItems.Add(new Forms.ToolStripMenuItem(T("podle zvoleného účtu"),null,delegate { SetProjectAccount(key,name,null); }) { Checked=now==null });
            foreach(var each in all) {
                var a=each;
                item.DropDownItems.Add(new Forms.ToolStripMenuItem(AccountName(a)+AccountCredits(a),null,delegate { SetProjectAccount(key,name,a); }) { Checked=a==now });
            }
            group.DropDownItems.Add(item);
        }
        if(group.DropDownItems.Count>0) menu.DropDownItems.Add(group);
    }
    // Výběr účtu v pultu (pole Nový úkol i karta úkolu). Prázdný Tag = auto; popisek auta ukazuje, kam to teď půjde.
    System.Windows.Controls.ComboBox AccountBox(string cwd,string picked) {
        var box=new System.Windows.Controls.ComboBox { MinWidth=150,MaxWidth=290,FontSize=11.5,VerticalAlignment=System.Windows.VerticalAlignment.Center,
            ToolTip=T("Na kterém účtu Claude se nová session otevře. Auto = účet přidělený projektu (menu Nový Claude → Účty projektů), jinak zvolený účet.") };
        FillAccountBox(box,cwd,picked);
        box.DropDownOpened+=delegate { if(box.Tag is string) FillAccountBox(box,(string)box.Tag,AccountPicked(box)); };   // čerstvé kredity
        return box;
    }
    void FillAccountBox(System.Windows.Controls.ComboBox box,string cwd,string picked) {
        box.Tag=cwd??"";
        box.Items.Clear();
        foreach(var c in AccountChoices(cwd))
            box.Items.Add(new System.Windows.Controls.ComboBoxItem { Tag=c.Item1,Content=c.Item2,IsEnabled=c.Item3 });
        int at=box.Items.Cast<System.Windows.Controls.ComboBoxItem>().ToList().FindIndex(i => (string)i.Tag==(picked??"") && i.IsEnabled);
        box.SelectedIndex=Math.Max(0,at);
    }
    // Volby účtu pro novou session: (složka účtu, popisek, jde vybrat). První je „auto“ (složka ""). Společné pro výběr
    // v pultu na PC (AccountBox) i pro webový pult na mobilu (WebPult.cs), ať obě místa nabízejí totéž.
    List<Tuple<string,string,bool>> AccountChoices(string cwd) {
        var auto=string.IsNullOrEmpty(cwd)?null:AutoAccount(cwd);
        var list=new List<Tuple<string,string,bool>> { Tuple.Create("",auto==null?T("auto (podle projektu)"):T("auto → {0}",AccountName(auto)),true) };
        foreach(var a in ReadAccounts()) list.Add(Tuple.Create(a.Folder,AccountName(a)+AccountCredits(a)+(a.LoggedIn?"":" · "+T("odhlášený")),a.LoggedIn));
        return list;
    }
    static string AccountPicked(System.Windows.Controls.ComboBox box) {
        var item=box==null?null:box.SelectedItem as System.Windows.Controls.ComboBoxItem;
        return item==null?"":(string)item.Tag;
    }

    // Předpona příkazu pro nové okno: CLAUDE_CONFIG_DIR jen u jiného než výchozího účtu.
    string AccountPrefix() { return AccountPrefix(ChosenAccount(ReadAccounts())); }
    static string AccountPrefix(ClaudeAccount a) {
        if(a==null || a.Folder.EndsWith("/.claude") || !SafeArg(a.Folder,"^/[A-Za-z0-9._/-]+$")) return "";
        return "CLAUDE_CONFIG_DIR="+a.Folder+" ";
    }

    // Konec podnabídky „Nový Claude“: na kterém účtu se otevře, kredity a přepnutí na druhý.
    void FillAccountMenu(Forms.ToolStripMenuItem menu) {
        var all=ReadAccounts();
        var chosen=ChosenAccount(all);
        string baseText=menu.Text.Split('·')[0].TrimEnd();
        menu.Text=chosen!=null && chosen.Email.Length>0?baseText+" · "+chosen.Email:baseText;
        menu.DropDownItems.Add(new Forms.ToolStripSeparator());
        if(chosen!=null) menu.DropDownItems.Add(new Forms.ToolStripMenuItem("Účet: "+AccountName(chosen)+AccountCredits(chosen)+AccountTempo(chosen.Folder)+AccountLogin(chosen)) { Enabled=false });
        foreach(var other in all.Where(a => a!=chosen)) {
            var a=other;
            menu.DropDownItems.Add("Přepnout na "+AccountName(a)+AccountCredits(a)+AccountTempo(a.Folder)+AccountLogin(a),null,delegate { ChooseAccount(a); });
        }
        FillProjectAccounts(menu,all);
        if(all.Count>1) menu.DropDownItems.Add(T("Odznaky účtů (jména, barvy)…"),null,delegate { BadgesEdit(); });
        foreach(var need in all.Where(AccountNeedsLogin)) {
            var a=need;
            menu.DropDownItems.Add("Přihlásit znovu: "+AccountName(a)+"…",null,delegate { OpenAccountLogin(a); });
        }
        menu.DropDownItems.Add("Přidat účet Claude…",null,delegate { AddAccount(); });
        RefreshAccounts(menu);
    }

    // Seznam účtů obnoví konektor (connect.py accounts) na pozadí, když otevřeš nabídku: přihlášení v terminálu (/login)
    // nespouští žádný háček, takže by se jinak projevilo až při dalším zadání. Nejvýš jednou za 20 s; když se seznam
    // změnil a nabídka je pořád otevřená, překreslí se.
    double nextAccountsRefresh;
    void RefreshAccounts(Forms.ToolStripMenuItem menu) {
        if(Now<nextAccountsRefresh) return;
        nextAccountsRefresh=Now+20;
        string path=Path.Combine(bridgeDir,"accounts.txt"),before=ReadText(path);
        RunConnector("accounts",delegate(List<string> lines,string error) {
            if(error!=null || ReadText(path)==before) return;
            var parent=menu.GetCurrentParent();
            if(parent!=null && parent.Visible) FillNewClaudeMenu(menu);
        });
    }
    static string ReadText(string path) {
        try { return File.ReadAllText(path); } catch(IOException) { return ""; } catch(UnauthorizedAccessException) { return ""; }
    }

    // Přihlášení účtu v novém okně terminálu: konektor spustí standardní `claude auth login` s předvyplněným e-mailem toho
    // účtu (connect.py account-login) – stačí dokončit v prohlížeči, omylem jiný účet se tak nepřihlásí.
    void OpenAccountLogin(ClaudeAccount a) {
        if(!SafeArg(a.Folder,"^/[A-Za-z0-9._/-]+$")) return;
        OpenConnectorWindow("account-login "+a.Folder,"Claude · přihlášení "+Path.GetFileName(a.Folder),"Otevírám přihlášení účtu "+AccountName(a)+".");
    }
    // Nový účet Claude bez Linuxu: krátké jméno → složka ~/.claude-<jméno> (connect.py account-setup, sdílí paměť a nastavení)
    // a rovnou přihlášení v novém okně. Pak ho volíš v nabídce „Nový Claude“.
    void AddAccount() {
        AskLine("Abyssa · nový účet Claude","Krátké jméno účtu (malá písmena, číslice a pomlčka, např. info). Složka bude ~/.claude-<jméno>.","",delegate(string text) {
            string name=text.Trim();
            // Stejné pravidlo jako connect.py account_setup.
            if(!SafeArg(name,"^[a-z0-9][a-z0-9-]{0,20}$")) { Say("Jméno účtu: malá písmena, číslice a pomlčka, např. info.");return; }
            OpenConnectorWindow("account-setup "+name+" --login","Claude · nový účet "+name,"Zakládám účet "+name+" – dokonči přihlášení v okně terminálu.");
        });
    }
    void OpenConnectorWindow(string args,string title,string say) {
        string distro=RouteDistro();
        if(!SafeArg(distro,"^[A-Za-z0-9._-]+$")) { ClaudeSetupProblem("Přidat účet slouží pro další přihlášení. Nejdřív připoj první projekt ve WSL a pošli zprávu.");return; }
        try {
            Process.Start(new ProcessStartInfo("wt.exe","-w new nt --title \""+title+"\" wsl.exe -d "+distro+
                " -- bash -lc \"python3 ~/.gothelper/connect.py "+args+"\"") { UseShellExecute=true });
            nextAccountsRefresh=0;
            Say(say);
        } catch(System.ComponentModel.Win32Exception ex) { ClaudeSetupProblem("Nepodařilo se otevřít Windows Terminal. "+ex.Message); }
    }
}
