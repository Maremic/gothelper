using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using Forms=System.Windows.Forms;

// Velín (uživatel 7. 12. 2026: „pult přes celou obrazovku jako hlavní pracovní plocha, terminál jen pro nestandardní věci“).
// Zapínatelná předvolba rozložení, ne vlastní terminál: pult se roztáhne přes HLAVNÍ monitor (ten, který má Windows jako
// hlavní – Uživatel: „monitory podle systému“) a přestane být „vždy navrchu“ (je to plocha, ne vyskakovací okno).
// Ostatní monitory jsou volná plocha: nová okna terminálů se rozprostírají jen tam (WindowSpread.cs) a „Ukázat“ přesune
// terminál ležící pod pultem na pevné místo na druhém monitoru. S jedním monitorem jde terminál přes pravou polovinu pultu.
// Zapnutí: nabídka Abyssy → Nastavení a nástroje → Okna → Velín, nebo ▣ v liště pultu. Vypnutí vrátí pult na jeho místo a velikost z minula.
// Na dost širokém monitoru má pult tři sloupce: svitky a questy vlevo, pult uprostřed, trasa a pomocníci vpravo (dole v souboru).
// Nastavení bez programátora: %LOCALAPPDATA%\Gothelper\velin.txt (existuje = zapnuto), řádek „terminal = vlevo | vpravo | cely“
// = kam na druhém monitoru „Ukázat“ dá terminál (výchozí vlevo). Řádek „komunikace = pult | vpravo | vlevo“ = kde ve velínu
// visí tlačítko ✉ Komunikace (uživatel 15. 12. 2026: „aby komunikace mohla být i jinde než pod terminálem“): pult = jako dosud
// v prostředním sloupci pod terminálem, vpravo = pod trasou v pravém sloupci, vlevo = nahoře v levém sloupci nad svitky.
// Řádky „stitek“, „stitek-vyska“, „stitek-pruhlednost“ = plaketa nad oknem na stole a průhlednost štítku pod myší (VelinPlaque.cs).
partial class Abyssa {
    static readonly string velinPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","velin.txt");
    const string VelinDefault="# Velín: pult přes hlavní monitor (Abyssa → Nastavení a nástroje → Okna → Velín). Vypnutý velín = vedle leží velin-vypnuto, tohle nastavení zůstává.\r\n"+
        "# Kam „Ukázat“ dá terminál na druhém monitoru: vlevo | vpravo | cely\r\nterminal = vlevo\r\n"+
        "# Sloupce: vlevo svitky session a questy, uprostřed pult, vpravo trasa a pomocníci (ano | ne)\r\nsloupce = ano\r\n"+
        "# Šířka levého a pravého sloupce v bodech (užší monitor než svitky + panely + 460 = sloupce se nevytvoří)\r\nsvitky = 340\r\npanely = 380\r\n"+
        "# Uprostřed u aktuální session: zivy = živý obraz okna terminálu | prepis = výtažek z rozhovoru\r\nnahled = zivy\r\n"+
        "# Stůl (přepínač Okno v hlavičce Terminál): výška v procentech prostředního sloupce\r\nstul = 55\r\n"+
        "# Co leží na stole: okno = okno Windows Terminalu | vestaveny = terminál v pultu (jen session ve vestavěném terminálu, tmux Abyssy)\r\nstul-terminal = vestaveny\r\n"+
        "# Kde se spustí nová session (Nový Claude, Navázat, úkol z pultu): tmux = na stůl do vestavěného terminálu (jen se stul-terminal = vestaveny, Navázat pak nečistí staré okno) | okno = nové okno Windows Terminalu\r\nnove-session = tmux\r\n"+
        "# Karty těch, kdo na tebe čekají: svitky = vlevo mezi svitky session | pod = pod stolem\r\nfronta = svitky\r\n"+
        "# Výška stolu v procentech, když jsou karty mezi svitky\r\nstul-svitky = 80\r\n"+
        "# Za kolik milisekund klidu myši se karta mezi svitky rozvine (200–1200)\r\nprodleva = 800\r\n"+
        "# Okno, které ze stolu odejde: monitor = zpátky na druhý monitor | slozit = složit na lištu\r\nostatni = monitor\r\n"+
        "# Kde visí ✉ Komunikace: pult = uprostřed pod terminálem | vpravo = pravý sloupec nad trasou | vlevo = levý sloupec nad svitky\r\nkomunikace = vlevo\r\n"+
        "# Nad oknem na stole: plaketa = plaketa nad rámem | puvodni = dřívější štítek přes záložky; výška plakety v bodech\r\nstitek = plaketa\r\nstitek-vyska = 30\r\n"+
        "# Štítek/plaketa pod myší: neprůhlednost v procentech (0 = zmizí, 100 = nezprůhlední)\r\nstitek-pruhlednost = 25\r\n"+
        "# Lišta s celým názvem session nad terminálem v pultu; vypne ji řádek: nazev-nad-terminalem = ne\r\n";

    // Vypnutý velín pozná značka vedle nastavení. Do 28. 12. 2026 se vypínal smazáním velin.txt a zapnutí ho založilo z výchozího:
    // člověk tak o svoje nastavení přišel a terminály session zmizely z pultu (zbyl jen přepis).
    static string VelinOffMark(string path) { return Path.Combine(Path.GetDirectoryName(path),"velin-vypnuto"); }
    bool VelinOn { get { return File.Exists(velinPath) && !File.Exists(VelinOffMark(velinPath)); } }
    // Samostatně kvůli testu (tests/velin_check.py).
    internal static void SwitchVelin(string path,bool on) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        if(!on) { File.WriteAllText(VelinOffMark(path),"vypnuto");return; }
        if(!File.Exists(path)) File.WriteAllText(path,VelinDefault);
        File.Delete(VelinOffMark(path));
    }

    // Start Abyssy, dřív než se cokoli z nastavení přečte. Nový člověk (nic z toho ještě nemá) začíná s velínem a schovanou
    // Abyssou (uživatel 28. 12. 2026); kdo už Abyssu používá, tomu se nic nezapíná. Na úzkém monitoru by velín neměl stůl
    // s terminálem, tam zůstane obyčejný pult.
    void FirstDefaults() {
        try {
            if(!File.Exists(userNamePath) && !File.Exists(velinPath) && !File.Exists(tuckPath)) {
                Directory.CreateDirectory(Path.GetDirectoryName(tuckPath));
                File.WriteAllText(tuckPath,"schovana");
                if(ColumnsFit("ano",SystemParameters.WorkArea.Width,340,380)) SwitchVelin(velinPath,true);
            } else RepairVelin(velinPath);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    // Soubor, který zbyl po starém vypnutí a zapnutí (samé výchozí hodnoty se stolem „okno“), dostane dnešní výchozí terminál v pultu.
    // Jakákoli vlastní změna v souboru = nechat být.
    internal static bool RepairVelin(string path) {
        if(!File.Exists(path)) return false;
        Func<string,string> values=text => string.Join("\n",text.Replace("\r","").Split('\n').Select(l => l.Trim()).Where(l => l.Length>0 && !l.StartsWith("#")));
        if(values(File.ReadAllText(path))!=values(VelinDefault).Replace("stul-terminal = vestaveny","stul-terminal = okno")) return false;
        SetSettingIn(path,"stul-terminal","vestaveny");
        return true;
    }

    void SetVelin(bool on) {
        try {
            SwitchVelin(velinPath,on);
        } catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        if(on) { if(!PultOpen) ShowPult();else ApplyVelin(); }
        else if(pult!=null) {
            velinColumnsWanted=false;velinActive=false;VelinDockCheck();   // svitky zpátky k Abysse, panely zpátky nahoru do pultu
            pult.Topmost=true;
            RestorePultPlace();
            SetWindowPos(new WindowInteropHelper(pult).Handle,new IntPtr(-1),0,0,0,0,0x13);
        }
        Say(on?T("Velín zapnutý: pult přes hlavní monitor, terminály na druhém."):T("Velín vypnutý, pult je zpátky na svém místě."));
    }

    // Pult přes pracovní plochu hlavního monitoru (bez hlavního panelu Windows). Volá ShowPult a zapnutí velínu.
    void ApplyVelin() {
        if(pult==null || !VelinOn) return;
        var scale=HwndSource.FromHwnd(new WindowInteropHelper(pult).EnsureHandle()).CompositionTarget.TransformFromDevice;
        var a=Forms.Screen.PrimaryScreen.WorkingArea;
        pult.Topmost=false;
        pult.WindowState=WindowState.Normal;
        pult.Left=a.Left*scale.M11;pult.Top=a.Top*scale.M22;pult.Width=a.Width*scale.M11;pult.Height=a.Height*scale.M22;
        // „Vždy navrchu“ z dřívějška (SetWindowPos -1) zrušit: -2 = HWND_NOTOPMOST.
        SetWindowPos(new WindowInteropHelper(pult).Handle,new IntPtr(-2),0,0,0,0,0x13);
        // Sloupce: nastavení se čte jen tady (zapnutí velínu, otevření pultu), ne v každém snímku.
        velinActive=true;velinLive=VelinSetting("nahled","zivy")!="prepis";
        ReadPlaqueSettings();
        deskTitleOn=VelinSetting("nazev-nad-terminalem","ano")!="ne";
        velinScrollsWidth=VelinNumber("svitky",340);velinPanelsWidth=VelinNumber("panely",380);
        velinColumnsWanted=ColumnsFit(VelinSetting("sloupce","ano"),a.Width*scale.M11,velinScrollsWidth,velinPanelsWidth);
        // Jiné místo komunikace než při posledním rozložení: sloupce rozebrat, VelinDockCheck je hned složí s novým místem.
        string messagesSide=VelinMessagesSide();
        if(VelinDocked && messagesSide!=velinMessagesSide) VelinUndock();
        velinMessagesSide=messagesSide;
        VelinDockCheck();
    }

    // Pult se drží nad ostatními okny jen mimo velín.
    bool PultKeepsOnTop { get { return !VelinOn; } }

    // Monitory pro nová okna terminálů: ve velínu jen ty bez pultu (s jedním monitorem všechny).
    Forms.Screen[] SpreadScreens() {
        var all=Forms.Screen.AllScreens.OrderBy(s => s.Primary?0:1).ToArray();
        if(!VelinOn || all.Length<2) return all;
        return all.Where(s => !s.Primary).ToArray();
    }

    // „Ukázat“ ve velínu: terminál, který leží pod pultem (na hlavním monitoru) nebo je složený, dostane pevné místo.
    // Okno, které už sis dal na druhý monitor, se nehýbe.
    void VelinPlaceTerminal(IntPtr host) {
        if(!VelinOn || !IsWindow(host) || IsDeskHost(host)) return;   // okno na stole už vidět je (VelinDesk.cs)
        Bounds r;GetWindowRect(host,out r);
        var on=Forms.Screen.FromRectangle(new System.Drawing.Rectangle(r.Left,r.Top,Math.Max(1,r.Right-r.Left),Math.Max(1,r.Bottom-r.Top)));
        var others=Forms.Screen.AllScreens.Where(s => !s.Primary).ToArray();
        if(!IsIconic(host) && !on.Primary) return;
        System.Drawing.Rectangle a;
        if(others.Length==0) {
            var p=Forms.Screen.PrimaryScreen.WorkingArea;   // jeden monitor: pravá polovina, pult zůstane vlevo vidět
            a=new System.Drawing.Rectangle(p.Left+p.Width/2,p.Top,p.Width/2,p.Height);
        } else {
            var w=others[0].WorkingArea;
            string side=VelinSetting("terminal","vlevo");
            a=side=="cely"||side=="celý"?w:new System.Drawing.Rectangle(side=="vpravo"?w.Left+w.Width/2:w.Left,w.Top,w.Width/2,w.Height);
        }
        var place=new Placement { length=Marshal.SizeOf(typeof(Placement)) };
        GetWindowPlacement(host,ref place);
        place.show=1;place.normal=new Bounds { Left=a.Left,Top=a.Top,Right=a.Right,Bottom=a.Bottom };
        SetWindowPlacement(host,ref place);
    }

    string VelinSetting(string name,string fallback) { return SettingIn(velinPath,name,fallback); }

    // Řádek „název = hodnota“ z nastavovacího souboru (# = poznámka), malými písmeny; chybí-li, vrátí fallback.
    // Společné pro velin.txt a pult-hlasky.txt.
    static string SettingIn(string path,string name,string fallback) {
        string value=SettingTextIn(path,name,null);
        return value==null?fallback:value.ToLowerInvariant();
    }

    // Totéž beze změny velikosti písmen: pro jména, která uživatel uvidí (odznaky účtů, projekty; quest:190).
    static string SettingTextIn(string path,string name,string fallback) {
        try {
            foreach(string line in File.ReadAllLines(path)) {
                if(line.TrimStart().StartsWith("#")) continue;
                int eq=line.IndexOf('=');
                if(eq>0 && line.Substring(0,eq).Trim().Equals(name,StringComparison.OrdinalIgnoreCase)) return line.Substring(eq+1).Trim();
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return fallback;
    }

    // Kam ve velínu patří ✉ Komunikace; neznámá nebo chybějící hodnota = vlevo (uživatel 15. 12. 2026: „může být nad svitkama“).
    string VelinMessagesSide() {
        string side=VelinSetting("komunikace","vlevo");
        return side=="pult" || side=="vpravo"?side:"vlevo";
    }

    // Přepíše (nebo doplní na konec) řádek „název = hodnota“ v nastavovacím souboru; poznámky a ostatní řádky nechá.
    // Protějšek SettingIn – aby přepínač v rozhraní a ruční úprava v Notepadu psaly do jednoho souboru.
    static void SetSettingIn(string path,string name,string value) {
        try {
            var lines=File.Exists(path)?File.ReadAllLines(path).ToList():new System.Collections.Generic.List<string>();
            int found=lines.FindIndex(line => !line.TrimStart().StartsWith("#") && line.IndexOf('=')>0 &&
                line.Substring(0,line.IndexOf('=')).Trim().Equals(name,StringComparison.OrdinalIgnoreCase));
            if(found>=0) lines[found]=name+" = "+value;else lines.Add(name+" = "+value);
            File.WriteAllLines(path,lines);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    // Pravý klik na ✉ Komunikace (Messages.cs): kam ji ve velínu dát. Zapíše se do velin.txt a rozložení se hned přeskládá.
    ContextMenu VelinMessagesMenu() {
        var menu=new ContextMenu();
        var head=new MenuItem { Header=T("Místo ve velínu"),IsEnabled=false };
        menu.Items.Add(head);
        foreach(var choice in new[] { new[] { "pult",T("Uprostřed pod terminálem") },new[] { "vpravo",T("Vpravo nad trasou") },new[] { "vlevo",T("Vlevo nad svitky") } }) {
            string value=choice[0];
            var item=new MenuItem { Header=choice[1],IsCheckable=true };
            item.Click+=delegate {
                SetSettingIn(velinPath,"komunikace",value);
                if(VelinOn) ApplyVelin();
                Say(VelinOn?T("Komunikace je ve velínu: {0}.",choice[1].ToLowerInvariant()):T("Uloženo – projeví se po zapnutí velínu (Nastavení a nástroje → Okna → Velín)."));
            };
            menu.Items.Add(item);
        }
        // Zaškrtnout aktuální místo až při otevření (soubor mohl mezitím změnit Notepad).
        menu.Opened+=delegate {
            string now=File.Exists(velinPath)?VelinMessagesSide():"vlevo";
            for(int i=1;i<menu.Items.Count;i++) ((MenuItem)menu.Items[i]).IsChecked=new[] { "pult","vpravo","vlevo" }[i-1]==now;
        };
        return menu;
    }

    double VelinNumber(string name,double fallback) {
        double v;
        return double.TryParse(VelinSetting(name,""),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v) && v>=200 && v<=1200?v:fallback;
    }

    // ---- Sloupce ve velínu (uživatel 7. 12. 2026: „všechno v jednom UI, včetně svitků“) ----
    // Žádné nové komponenty: do pultu se PŘESUNOU tytéž panely, které jinak visí jinde –
    //  • levý sloupec: svitky session (reelStack, Sessions.cs) a svitek questů (questStack, Quests.cs); jejich okna u Abyssy se schovají,
    //  • prostřední: pult tak, jak je (seznam, kdo na tebe čeká, hlášky a tlačítka dole),
    //  • pravý: trasa a pomocníci na pozadí (PultRoute.cs, PultWorkers.cs), které jinak zabírají místo nad seznamem.
    // Sloupce platí jen, když je pult ve velínu opravdu vidět. Složený (Esc) nebo schovaný pult vrátí svitky k Abysse,
    // ať nezmizí z očí. Svitky se v pultu chovají stejně jako u Abyssy (najetí rozsvítí, po 0,8 s se rozvinou).
    bool velinColumnsWanted;
    double velinScrollsWidth=340,velinPanelsWidth=380;
    Grid velinGrid;
    StackPanel velinLeft,velinRight;
    DockPanel pultDock;
    UIElement pultRouteBox,pultWorkerBox;
    int velinRouteAt,velinWorkerAt,velinMessagesAt=-1;
    string velinMessagesSide="pult";   // kde je ✉ Komunikace teď složená (velin.txt „komunikace“, čte se v ApplyVelin)

    // Vejdou se vedle sebe svitky, pult a panely? Bez sloupců není ve velínu ani stůl s terminálem.
    static bool ColumnsFit(string columns,double width,double scrolls,double panels) { return columns!="ne" && width>=scrolls+panels+460; }

    bool VelinDocked { get { return velinGrid!=null && velinGrid.Parent!=null; } }

    // Volá se v každém snímku (UpdateReel) a při zapnutí/vypnutí velínu: srovná sloupce s tím, co má být.
    void VelinDockCheck() {
        bool want=velinColumnsWanted && PultOpen && pult.WindowState!=WindowState.Minimized && pultDock!=null && reelStack!=null && questStack!=null;
        if(want==VelinDocked) return;
        if(want) VelinDock();else VelinUndock();
        reelSignature=null;questSignature=null;nextReelCheck=0;nextQuestPlace=0;   // přestavět hned, jinde se kreslí jinak
    }

    void VelinDock() {
        var whole=pultDock.Parent as Panel;
        if(whole==null) return;
        if(velinGrid==null) {
            velinGrid=new Grid();
            velinLeft=new StackPanel { Margin=new Thickness(10,10,6,10) };
            velinRight=new StackPanel { Margin=new Thickness(6,10,10,10) };
            Func<string,TextBlock> caption=text => new TextBlock { Text=text,FontFamily=new FontFamily("Palatino Linotype, Constantia, Georgia"),FontSize=15,
                Foreground=Tone("pult-titulek"),Margin=new Thickness(2,0,0,6) };
            velinLeft.Children.Add(BuildQueueFrame());   // gotický rám: karty čekajících + svitky session (VelinQueue.cs)
            velinRight.Children.Add(caption(T("✦ Trasa a pomocníci")));
            Func<UIElement,ScrollViewer> scroller=content => QuietScroller(content);   // bez posuvníku, vytrácí se u okraje (VelinQueue.cs)
            var rim=new SolidColorBrush(Color.FromArgb(70,PultRim.Color.R,PultRim.Color.G,PultRim.Color.B));rim.Freeze();
            // Dole v levém sloupci svitek „Chyby z produ“ (ProdWatch.cs) – drží se na místě, svitky session nad ním se posouvají.
            var leftDock=new DockPanel();
            var prod=ProdBoxForVelin();DockPanel.SetDock(prod,Dock.Bottom);leftDock.Children.Add(prod);
            leftDock.Children.Add(scroller(velinLeft));
            var left=new Border { Child=leftDock,BorderBrush=rim,BorderThickness=new Thickness(0,0,1,0) };
            var right=new Border { Child=scroller(velinRight),BorderBrush=rim,BorderThickness=new Thickness(1,0,0,0) };
            Grid.SetColumn(left,0);Grid.SetColumn(right,2);
            velinGrid.Children.Add(left);velinGrid.Children.Add(right);
        }
        velinGrid.ColumnDefinitions.Clear();
        velinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(velinScrollsWidth) });
        velinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) });
        velinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(velinPanelsWidth) });
        // Svitky z oken u Abyssy (okno bez obsahu je schované, UpdateReel/UpdateQuests ho ve velínu neukazují).
        reel.Hide();questReel.Hide();
        reel.Content=null;questReel.Content=null;
        velinQueue.Children.Add(reelStack);velinLeft.Children.Add(questStack);
        // Trasa a pomocníci z horní části pultu doprava; pořadí si pamatujeme kvůli návratu (DockPanel skládá podle pořadí).
        velinRouteAt=pultDock.Children.IndexOf(pultRouteBox);velinWorkerAt=pultDock.Children.IndexOf(pultWorkerBox);
        pultDock.Children.Remove(pultRouteBox);pultDock.Children.Remove(pultWorkerBox);
        velinRight.Children.Add(pultRouteBox);velinRight.Children.Add(pultWorkerBox);
        // ✉ Komunikace (Messages.cs) podle velin.txt: vpravo pod trasu, vlevo nad svitky (hned pod nadpis), jinak zůstane v pultu.
        velinMessagesAt=-1;
        if(velinMessagesSide!="pult" && pultMessagesButton!=null && pultDock.Children.Contains(pultMessagesButton)) {
            velinMessagesAt=pultDock.Children.IndexOf(pultMessagesButton);
            pultDock.Children.Remove(pultMessagesButton);
            VelinMessagesDock(velinMessagesSide=="vpravo"?velinRight:velinLeft);   // úplně nahoře ve sloupci (VelinMessages.cs)
        }
        int at=whole.Children.IndexOf(pultDock);
        whole.Children.Remove(pultDock);
        // Uprostřed stůl pro okno aktuálního terminálu nad pultem (VelinDesk.cs).
        var middle=DeskWrap(pultDock);
        Grid.SetColumn(middle,1);if(!velinGrid.Children.Contains(middle)) velinGrid.Children.Add(middle);
        whole.Children.Insert(at,velinGrid);
    }

    void VelinUndock() {
        var whole=velinGrid.Parent as Panel;
        int at=whole.Children.IndexOf(velinGrid);
        whole.Children.Remove(velinGrid);
        DeskUnwrap(pultDock);
        whole.Children.Insert(at,pultDock);
        velinRight.Children.Remove(pultRouteBox);velinRight.Children.Remove(pultWorkerBox);
        if(velinRouteAt>=0) pultDock.Children.Insert(Math.Min(velinRouteAt,pultDock.Children.Count),pultRouteBox);
        if(velinWorkerAt>=0) pultDock.Children.Insert(Math.Min(velinWorkerAt,pultDock.Children.Count),pultWorkerBox);
        // Komunikace zpátky na své místo v pultu (vrací se až po trase a pomocnících, ať sedí index z VelinDock).
        if(velinMessagesAt>=0) {
            VelinMessagesUndock();
            pultDock.Children.Insert(Math.Min(velinMessagesAt,pultDock.Children.Count),pultMessagesButton);
            velinMessagesAt=-1;
        }
        QueuePlace();   // karty zpátky do pultu (velín už není složený, QueueInScrolls = false)
        velinQueue.Children.Remove(reelStack);velinLeft.Children.Remove(questStack);
        reel.Content=reelStack;questReel.Content=questStack;
    }
}
