using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// Samoaktualizace (quest:291): Abyssa sama pozná novou verzi, nabídne ji proužkem nahoře (nebo rovnou provede) a při chybě se vrátí zpátky.
// Odkud: kopie z gitu (verze.json s repozitářem) bere origin/main, až když tam prošly testy – to dělá konektor
// (connect.py aktualizace). Kopie ze ZIPu (BUILD.txt) bere podepsané vydání z GitHubu. Kopii z aplikace itch.io
// aktualizuje itch sám a spuštěná přímo z pracovní složky se neaktualizuje vůbec.
// Kdy: až nikdo nepracuje a nečeká žádná karta. Samotná výměna a návrat jsou ve Vymena.cs.
// Nastavení aktualizace.txt (vypnuto / navrhnout / provadet), záznam aktualizace\aktualizace.log. Návod: docs/aktualizace.md.
partial class Abyssa {
    // Veřejné klíče k podpisu vydání (tools/podepsat_vydani.py verejny). Víc řádků = přechod na nový klíč.
    // Dokud je seznam prázdný, vydání z GitHubu se neinstalují: nebylo by jak ověřit, že jsou od autora.
    static readonly string[] updateKeys={
        "<RSAKeyValue><Modulus>3NlTDEYtXgy0IZuYpXtX7BHuEmqtaack70LafqAvfBjJVJpocsnufLbBPG7OZuXtsc6NWsiLzwIxy9cfDvODN1mwIex5Kx5VLlShyArwRqOC/vzOWogN6p7CWJMhahgkwHZMwSbaVQx/t1Ft1A+YKiQ3+byic6zURpTAdE0EpPl/SLFzWvjLf2xkXsuFfye+ok55DLi/IyBTtf2i8a0QFFQcXuFDMTj+kpyrMlqYYRVkg3R2FAEva0lGU2Q1uhQ48PbZnDYfxsb/N77AzWJ9NuGcVSNbzMLxwefz1LeVFkmwcxaYKne+ZBagaoONL+aFS4JAUfHJyW+8ugvpXFGDdgdFeVLhdH9I/maQR3bFCD7sHg9xFFdpCAEcoYPj8csX+nLlViNk3OYhtXNgbWP1n83+sT/iS4OT5bTMY7OV62z77Y7Y4VdufuqXC35mtNYLVNTdwZHraU4fKFDrtXMtHwXAwBQ8ODvYcXMQD0Tl+A62OHVFnXSj1oXxCwtNwr2B</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>",
    };
    // Vlastnosti, ne pole: ToolboxHome je pole v jiném souboru a při jiném pořadí překladu by tu ještě bylo prázdné
    // (tests/poradi_souboru_check.py).
    static string updateDir { get { return Path.Combine(ToolboxHome,"aktualizace"); } }
    static string updateSettings { get { return Path.Combine(ToolboxHome,"aktualizace.txt"); } }
    const string UpdateDefault=
"# Abyssa – aktualizace. Změny platí do pár minut.\r\n"+
"# rezim = vypnuto | navrhnout (ukáže proužek, vymění až po kliknutí) | provadet (vymění sama, až bude klid)\r\n"+
"rezim = navrhnout\r\n"+
"# po kolika hodinách se podívat po nové verzi (kopie ze ZIPu tím pošle jeden dotaz na GitHub)\r\n"+
"kontrola_h = 24\r\n"+
"# režim provadet: kolik minut se nikdo nesmí dotknout myši ani klávesnice\r\n"+
"klid_min = 5\r\n"+
"# předběžná vydání (alfa, beta): auto = jen když už předběžnou verzi máš | ano | ne\r\n"+
"predbezne = auto\r\n"+
"# jen kopie z gitu: kontroly na GitHubu, které musí na commitu projít (oddělené čárkou)\r\n"+
"testy = check, scan\r\n";

    string updateMode="navrhnout",updatePre="auto";
    double updateHours=24;int updateCalm=5;
    string updateFound="",updateText="";      // nalezená novější verze a co přináší
    bool updateReady,updateAccepted,updateNow,updateAsked,updateBusy,updateStarted;   // updateNow = uživatel nechce čekat na klid, updateAsked = zeptal se sám
    double updateBorn;
    DispatcherTimer updateTimer;
    Forms.ToolStripMenuItem updateItem;       // „Zkontrolovat teď“, výsledek kontroly se píše přímo k němu
    Forms.ToolStripMenuItem updateBackItem;   // „Vrátit předchozí verzi“, i tady se odpověď píše k němu
    string updateBackAsk="";                  // na návrat z téhle verze se proužek právě ptá
    Window updateBar;                         // proužek nahoře
    string updateNews="",updateBarShown="",updateBarHidden="";   // zpráva, jak to dopadlo; co je v proužku; co dnes člověk zavřel

    static string AppRoot { get { return Path.GetDirectoryName(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')); } }
    // git / zip / itch / "" (neznámá kopie, třeba sestavená v pracovní složce)
    static string UpdateSource(string app) {
        for(var up=new DirectoryInfo(app);up!=null;up=up.Parent) if(Directory.Exists(Path.Combine(up.FullName,".itch"))) return "itch";
        try {
            string stamp=Path.Combine(app,"verze.json");
            if(File.Exists(stamp) && File.ReadAllText(stamp,Encoding.UTF8).Contains("\"repo\"")) return "git";
            if(File.Exists(Path.Combine(app,"BUILD.txt"))) return "zip";
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return "";
    }

    void AddUpdateMenu(Forms.ContextMenuStrip menu) {
        var item=new Forms.ToolStripMenuItem("Aktualizace Gothelperu");
        updateItem=new Forms.ToolStripMenuItem("Zkontrolovat teď");
        updateItem.Click+=delegate { UpdateCheck(true); };
        item.DropDownItems.Add(updateItem);
        updateBackItem=new Forms.ToolStripMenuItem("Vrátit předchozí verzi");
        updateBackItem.Click+=delegate { UpdateBack(); };
        item.DropDownItems.Add(updateBackItem);
        item.DropDownItems.Add(new Forms.ToolStripSeparator());
        item.DropDownItems.Add("Nastavení (sama / navrhnout / vypnuto)…",null,delegate { ReadUpdateSettings();OpenBridgeSetting("aktualizace.txt"); });
        item.DropDownItems.Add("Záznam aktualizací…",null,delegate {
            string log=Path.Combine(updateDir,"aktualizace.log");
            if(!File.Exists(log)) { Say(T("Zatím žádná aktualizace neproběhla."));return; }
            try { Process.Start("notepad.exe","\""+log+"\""); } catch(System.ComponentModel.Win32Exception) {}
        });
        menu.Items.Add(item);
        updateBorn=-1;
        updateTimer=new DispatcherTimer { Interval=TimeSpan.FromSeconds(10) };
        updateTimer.Tick+=delegate { UpdateStep(); };
        updateTimer.Start();
    }

    void ReadUpdateSettings() {
        try {
            if(!File.Exists(updateSettings)) File.WriteAllText(updateSettings,UpdateDefault,new UTF8Encoding(false));
            var data=Vymena.Cti(updateSettings);
            string mode=Vymena.Hodnota(data,"rezim","navrhnout");
            updateMode=mode=="provadet" || mode=="navrhnout"?mode:"vypnuto";   // překlep = raději nic nedělat
            updatePre=Vymena.Hodnota(data,"predbezne","auto");
            double hours;int calm;
            updateHours=double.TryParse(Vymena.Hodnota(data,"kontrola_h","24").Replace(',','.'),System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,out hours) && hours>=.25?hours:24;
            updateCalm=int.TryParse(Vymena.Hodnota(data,"klid_min","5"),out calm) && calm>=0?calm:5;
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    void UpdateStep() { UpdateTick();UpdateBar(); }
    void UpdateTick() {
        // První tik = 10 s po startu: okna běží, ohlásit to výměně, která na to čeká (Vymena.cs, zkouška nové verze).
        if(updateBorn<0) { updateBorn=Now;UpdateAlive();UpdateAfterStart(); }
        // Dívat se pokaždé: výměna zapíše výsledek až po tom ohlášení a po výměně konektoru, při prvním tiku tu ještě není.
        UpdateResult();
        if(updateBusy || updateStarted) return;
        ReadUpdateSettings();
        if(updateMode=="vypnuto") { if(!updateAccepted && !updateAsked) { updateFound="";return; } }
        if(updateFound.Length==0) {
            if(Now-updateBorn<120 || UpdateSource(AppRoot)=="" || UpdateSource(AppRoot)=="itch") return;
            string last=Path.Combine(updateDir,"kontrola.txt");
            try { if(File.Exists(last) && (DateTime.UtcNow-File.GetLastWriteTimeUtc(last)).TotalHours<updateHours) return; } catch(IOException) { return; }
            UpdateCheck(false);return;
        }
        if(!updateAccepted && updateMode!="provadet") return;
        if(!updateReady) { UpdatePrepare();return; }
        if(updateNow || UpdateCalmNow(updateAccepted)) UpdateSwap("vymenit",updateFound);
    }
    static void UpdateAlive() {
        try {
            string wait=Path.Combine(updateDir,"ceka.txt");
            if(File.Exists(wait)) File.WriteAllText(Path.Combine(updateDir,"bezi.txt"),File.ReadAllText(wait));
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void UpdateAfterStart() {
        try {
            if(Vymena.Prerusena(updateDir)) {   // počítač vypadl uprostřed výměny
                Vymena.Zapis(updateDir,"nalezena přerušená výměna");
                UpdateSwap("vratit",Vymena.Hodnota(Vymena.Cti(Path.Combine(updateDir,"denik.txt")),"verze","?"));return;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    // Jak výměna dopadla: říct to jednou a výsledek smazat.
    void UpdateResult() {
        try {
            string path=Path.Combine(updateDir,"vysledek.txt");
            if(!File.Exists(path)) return;
            var result=Vymena.Cti(path);File.Delete(path);
            string version=Vymena.Hodnota(result,"verze","?"),why=Vymena.Hodnota(result,"proc","");
            switch(Vymena.Hodnota(result,"jak","")) {
                case "hotovo": UpdateNews(T("Jsem aktualizovaná na {0}.",version));break;
                case "vraceno": UpdateNews(T("Aktualizace {0} se nepoužila, běží předchozí verze: {1}",version,why));break;
                case "nedokonceno": UpdateNews(T("Návrat z verze {0} se nepovedl celý. Podrobnosti jsou v záznamu aktualizací.",version));break;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    // Klid = žádná session nepracuje ani nečeká na povolení, nečeká karta. asked = uživatel sám kliknul, na myš se nečeká.
    bool UpdateCalmNow(bool asked) {
        if(openAsks.Count>0 || dragging || pressed) return false;
        if(sessions.Values.Any(s => s.State=="working" || s.State=="background" || s.State=="waiting" || s.Children>0)) return false;
        return asked || IdleSeconds()>=updateCalm*60;
    }

    bool UpdateSkipped(string version) {
        try { string path=Path.Combine(updateDir,"vynechane.txt");return File.Exists(path) && File.ReadAllLines(path).Any(l => l.Trim()==version); }
        catch(IOException) { return true; }
    }
    void UpdateCheck(bool asked) {
        string source=UpdateSource(AppRoot);
        if(source=="itch") { if(asked) UpdateSaid(T("Tuhle kopii aktualizuje aplikace itch.io."),false);return; }
        if(source=="") { if(asked) UpdateSaid(T("Tahle kopie není z instalace ani ze ZIPu, sama se neaktualizuje."),false);return; }
        // Na ruční „Zkontrolovat teď“ vždycky něco říct, i když už se pracuje: bez odpovědi není poznat, že klik něco udělal.
        if(updateBusy || updateStarted) { if(asked) UpdateSaid(updateFound.Length>0?T("Připravuji verzi {0}…",updateFound):T("Už se po nové verzi dívám, chvilku počkej."),false);return; }
        ReadUpdateSettings();updateBusy=true;
        if(asked) UpdateSaid(T("Dívám se po nové verzi…"),false);
        try { Directory.CreateDirectory(updateDir);File.WriteAllText(Path.Combine(updateDir,"kontrola.txt"),""); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        Action<string,string,string> done=delegate(string version,string text,string error) {
            updateBusy=false;
            if(error!=null) { Vymena.Zapis(updateDir,"kontrola: "+error);if(asked) UpdateSaid(T("Novou verzi teď nejde zjistit: {0}",error),false);return; }
            if(version.Length==0) { if(asked) UpdateSaid(text.Length>0?text:T("Mám nejnovější verzi."),text.Length==0);return; }
            if(!asked && UpdateSkipped(version)) return;
            if(updateFound!=version) { Vymena.Zapis(updateDir,"nalezena nová verze "+version+" (režim "+updateMode+")");updateReady=false;updateAccepted=false;updateNow=false; }
            updateFound=version;updateText=text;updateAsked=asked;   // i při vypnutých aktualizacích nechat proužek, o kterou si řekl
            if(asked) {
                updateBarHidden="";   // zavřený proužek zase ukázat
                UpdateSaid(updateMode=="provadet" && !updateAccepted?T("Je nová verze {0}. Připravím ji a vyměním se sama, až bude klid.",version)
                    :T("Je nová verze {0}, víc v proužku nahoře.",version),true);
            }
            UpdateBar();
        };
        if(source=="git") {
            RunConnector("aktualizace zkontrolovat",delegate(List<string> lines,string error) {
                var row=error==null?lines.Select(l => l.Split('\t')).LastOrDefault(f => f.Length>=3):null;
                if(error==null && row==null) error="konektor neodpověděl";
                if(error!=null) done("","",error);
                else if(row[0]=="nova") done(row[1],row[2],null);
                else done("",row[2],null);
            });
            return;
        }
        if(updateKeys.Length==0) { done("",T("Podepsaná vydání zatím nejsou, novou verzi stáhni ručně."),null);return; }
        string mine=UpdateInstalled(0);
        bool pre=updatePre=="ano" || updatePre!="ne" && mine.Contains("-");
        UpdateWork(delegate { using(var web=UpdateWeb()) {
            var found=Vydani.Vyber(web.DownloadString("https://api.github.com/repos/Maremic/gothelper/releases?per_page=30"),mine,pre);
            updateRelease=found;return found==null?"":found.Verze; } },delegate(string version,string error) { done(version??"","",error); });
    }
    Vydani.Nalez updateRelease;
    // BUILD.txt: 0 = verze, 1 = commit, 2 = varianta (public / official)
    static string UpdateInstalled(int line) {
        try { var rows=File.ReadAllLines(Path.Combine(AppRoot,"BUILD.txt"));return rows.Length>line?rows[line].Trim():""; } catch(IOException) { return ""; }
    }
    static WebClient UpdateWeb() {
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        var web=new WebClient { Encoding=Encoding.UTF8 };
        web.Headers[HttpRequestHeader.UserAgent]="Gothelper";   // GitHub hlavičku vyžaduje; nic o uživateli neříká
        return web;
    }
    static void UpdateWork(Func<string> work,Action<string,string> done) {
        var dispatcher=Application.Current.Dispatcher;
        new Thread(delegate() {
            string result=null,error=null;
            try { result=work(); } catch(Exception ex) { error=ex.Message; }
            dispatcher.BeginInvoke(new Action(delegate { done(result,error); }));
        }) { IsBackground=true }.Start();
    }

    // Připravit novou verzi do složky nova (stáhnout a ověřit, nebo sestavit z gitu). Běžící Abyssy se to nedotkne.
    void UpdatePrepare() {
        updateBusy=true;
        string version=updateFound,nova=Path.Combine(updateDir,"nova"),app=AppRoot;
        Action<string> done=delegate(string error) {
            updateBusy=false;
            if(error==null) { updateReady=true;Vymena.Zapis(updateDir,"připraveno: "+version);UpdateStep();return; }
            Vymena.Zapis(updateDir,"příprava "+version+" se nepovedla: "+error);
            updateFound="";updateAccepted=false;   // další pokus až při příští kontrole
            UpdateNews(T("Aktualizaci {0} se nepovedlo připravit: {1}",version,error));
        };
        if(UpdateSource(app)=="git") {
            RunConnector("aktualizace pripravit "+version,delegate(List<string> lines,string error) {
                done(error??(lines.Any(l => l.StartsWith("pripraveno\t"+version))?null:"konektor přípravu nepotvrdil"));
            });
            return;
        }
        var release=updateRelease;string variant=UpdateInstalled(2)=="official"?"official":"public";
        UpdateWork(delegate {
            if(release==null || release.Verze!=version) return "vydání se mezitím změnilo";
            string zip=Path.Combine(updateDir,"stazeno.zip");
            try {
                string hash;byte[] signature;
                using(var web=UpdateWeb()) { hash=web.DownloadString(release.Otisk);signature=web.DownloadData(release.Podpis);web.DownloadFile(release.Zip,zip); }
                string problem=Vydani.Over(zip,hash,signature,updateKeys)??Vydani.Rozbal(zip,nova,version,variant);
                if(problem!=null) return problem;
                string icon=Path.Combine(app,"windows","abyssa.ico");
                if(variant=="official" && File.Exists(icon)) Vydani.Ikona(Path.Combine(nova,"windows","Abyssa.exe"),icon);
                return null;
            } finally { File.Delete(zip); }
        },delegate(string problem,string error) { done(error??problem); });
    }

    // Návrat se ptá v proužku nahoře, ne ve vyskakovacím okně (uživatel 29. 12. 2026: po kliknutí se nic nestalo a nebylo poznat proč).
    // Klik i odpověď jsou v záznamu, ať jde poznat, kde to skončilo.
    void UpdateBack() {
        if(updateStarted) { UpdateTell(updateBackItem,T("Výměna už běží, chvilku počkej."),false);return; }
        var log=Vymena.Cti(Path.Combine(updateDir,"denik.txt"));
        if(Vymena.Hodnota(log,"faze","")!="hotovo") { UpdateTell(updateBackItem,T("Není kam se vrátit, záloha předchozí verze tu není."),false);return; }
        updateBackAsk=Vymena.Hodnota(log,"verze","?");updateBarHidden="";
        Vymena.Zapis(updateDir,"návrat z "+updateBackAsk+": čeká na potvrzení");
        UpdateTell(updateBackItem,T("Potvrď to v proužku nahoře."),false);
        UpdateBar();
    }
    void UpdateBackAnswer(bool yes) {
        string version=updateBackAsk;updateBackAsk="";
        if(!yes) Vymena.Zapis(updateDir,"návrat z "+version+": zrušeno");
        UpdateTell(updateBackItem,"",false);
        if(yes) UpdateSwap("vratit",version);
        UpdateBar();
    }
    // Předat práci samostatnému procesu Vymena.exe (kopie tohohle programu). Ten tuhle Abyssu ukončí a pustí novou.
    void UpdateSwap(string action,string version) {
        updateNow=false;   // nepovedený pokus se nesmí sám opakovat bez klidu
        try {
            string helper=Path.Combine(updateDir,"Vymena.exe"),plan=Path.Combine(updateDir,"plan.txt");
            string windowsConnector=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".gothelper","connect.py");
            string distro=RouteDistro()??"";
            File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location,helper,true);
            File.WriteAllText(plan,"akce="+action+"\r\nverze="+version+"\r\naplikace="+AppRoot+"\r\nwsl="+distro+"\r\n"+
                "konektor_windows="+(File.Exists(windowsConnector)?windowsConnector:"")+"\r\n",new UTF8Encoding(false));
            Process.Start(new ProcessStartInfo(helper,"--vymenit \""+plan+"\"") { UseShellExecute=false,WorkingDirectory=updateDir });
            updateStarted=true;
            // Kdyby výměna skončila dřív, než tuhle Abyssu ukončí, po pěti minutách zase normálně pokračovat.
            var retry=new DispatcherTimer { Interval=TimeSpan.FromMinutes(5) };
            retry.Tick+=delegate { retry.Stop();updateStarted=false;updateFound="";updateAccepted=false;UpdateAfterStart(); };retry.Start();
        } catch(Exception ex) {
            if(!(ex is IOException || ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception)) throw;
            Vymena.Zapis(updateDir,"výměnu nejde spustit: "+ex.Message);
            updateFound="";updateAccepted=false;UpdateNews(T("Výměnu nejde spustit: {0}",ex.Message));
        }
    }

    // Odpověď na „Zkontrolovat teď“ patří přímo k tlačítku (uživatel 29. 12. 2026: bublina není vidět, když už tam nějaká je).
    // Popisek i fajfku kreslí okno Nastavení a nástroje z položky nabídky (SettingsHub.cs). done = zjištěno, true dá fajfku.
    void UpdateSaid(string text,bool done) { UpdateTell(updateItem,text,done); }
    void UpdateTell(Forms.ToolStripMenuItem item,string text,bool done) {
        if(item==null) return;
        item.ToolTipText=text+(done?" ("+DateTime.Now.ToString("H:mm")+")":"");
        item.Checked=done;
        if(hubWindow!=null) DrawHub();
    }

    // Proužek nahoře na obrazovce, stejný jako u ranního přehledu (NoticeBar, DayOverview.cs): nabídka nové verze, příprava,
    // výměna a jak to dopadlo. Zůstane, dokud ho člověk nezavře; zavřený se ozve až s dalším krokem, zítra nebo po „Zkontrolovat teď“.
    void UpdateNews(string text) { updateNews=text;updateBarHidden="";UpdateBar(); }
    // Co má proužek říkat: klíč kroku ("" = nic), nadpis, podrobnosti a tlačítka.
    string UpdateNotice(out string title,out string detail,List<KeyValuePair<string,Action>> actions) {
        title=detail="";
        if(updateStarted) return "";
        if(updateBackAsk.Length>0) {
            title=T("Vrátit verzi před aktualizací {0}?",updateBackAsk);
            detail=T("Nastavení a questy zůstanou, session poběží dál. Rozepsané odpovědi v pultu nejdřív odešli.");
            actions.Add(new KeyValuePair<string,Action>(T("Vrátit"),delegate { UpdateBackAnswer(true); }));
            actions.Add(new KeyValuePair<string,Action>(T("Nechat být"),delegate { UpdateBackAnswer(false); }));
            return "zpet-"+updateBackAsk;
        }
        string version=updateFound;
        if(version.Length==0 || updateMode=="provadet" && !updateAccepted) { title=updateNews;return updateNews.Length>0?"zprava":""; }
        if(updateAccepted && !updateReady) { title=T("Připravuji verzi {0}…",version);return "pripravuji-"+version; }
        if(updateAccepted) {
            // Kdo má pořád rozdělaných několik session, klidu se nemusí dočkat. Session běží ve vlastních oknech a restart Abyssy je neukončí.
            title=T("Verze {0} je připravená",version);
            detail=T("Vyměním se, až nikdo nebude pracovat a nebude čekat karta.")+"\n"+
                T("Hned to jde taky: session poběží dál, jen se na chvíli zavřu. Rozepsané odpovědi v pultu nejdřív odešli.");
            actions.Add(new KeyValuePair<string,Action>(T("Vyměnit hned"),delegate { updateNow=true;UpdateStep(); }));
            return "ceka-"+version;
        }
        title=T("Je nová verze {0}",version);
        detail=updateText+(UpdateInstalled(2)=="official"?(updateText.Length>0?"\n":"")+T("Tvoje placená grafika zůstane. Nové obrázky postav jsou v novém ZIPu na itch.io."):"");
        actions.Add(new KeyValuePair<string,Action>(T("Aktualizovat"),delegate { updateNews="";updateAccepted=true;UpdateStep(); }));
        actions.Add(new KeyValuePair<string,Action>(T("Tuhle vynechat"),delegate {
            try { File.AppendAllText(Path.Combine(updateDir,"vynechane.txt"),version+"\r\n"); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            Vymena.Zapis(updateDir,"vynecháno: "+version);updateFound="";UpdateBar();
        }));
        return "nabidka-"+version;
    }
    void UpdateBar() {
        string title,detail;var actions=new List<KeyValuePair<string,Action>>();
        string step=UpdateNotice(out title,out detail,actions);
        string hide=step+"|"+DateTime.Today.ToString("yyyy-MM-dd"),shown=step.Length==0 || updateBarHidden==hide?"":step+"|"+title+"|"+detail;
        if(shown!=updateBarShown) {
            updateBarShown=shown;
            if(updateBar!=null) { updateBar.Close();updateBar=null; }
            if(shown.Length>0) {
                updateBar=NoticeBar(title,detail,"",null,delegate {
                    if(updateBackAsk.Length>0) { UpdateBackAnswer(false);return; }
                    if(step=="zprava") updateNews="";updateBarHidden=hide;UpdateBar();
                },actions);
                ShowNotice(updateBar);
            }
        }
        PlaceNotices();
    }
}
