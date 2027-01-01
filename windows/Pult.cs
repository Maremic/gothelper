using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Abyssin pult (uživatel 3. 12. 2026: „ušetří lítání mezi okny“). Jedno posuvné okno se všemi session, které na tebe čekají:
//  • povolení nástroje (karta z connect.py, hook PermissionRequest) – rovnou Povolit / Povolit vždy / Zamítnout,
//  • otázka od Clauda (nástroj mcp__gothelper__ask) – volby nebo vlastní text,
//  • session čeká v terminálu (volba, na kterou karta není) – jen Ukázat,
//  • hotová odpověď – na co se Claude na konci ptá + krátce, co dělal a co navrhuje (brief-<key>.txt; bez AI, nebo lidsky od Haiku).
// K hotové session jde napsat krátkou odpověď: Abyssa přepne do jejího terminálu, vepíše text, odešle Enterem a vrátí tě
// do pultu (vezme si klávesnici asi na sekundu, stejně jako „Navázat ve stejném okně“ v Continue.cs).
// Píše jen do okna, které je opravdu vpředu, a jen když session čeká na zadání (stav idle); jinak nic nenapíše a řekne proč.
// „Odložit“ schová řádek, dokud se v session něco nezmění. 📷 u každého pole vloží snímek (výřez, okno, obrazovka),
// „Ukončit“ (dvě klepnutí) pošle session /exit. Pult je jen pro tebe, nic neposílá ven.
// Otevřený pult nahrazuje velkou kartu s otázkou (Asks.cs), ať se tatáž otázka neukazuje dvakrát.
// Zkratka Win+Alt+P (změna v pult-zkratka.txt, stejně jako questy).
partial class Abyssa {
    // Lidské shrnutí od Haiku (rozhodnutí 4. 12. 2026): soubor pult-haiku zapne, jeho obsah = model (výchozí haiku). Čte ho connect.py.
    // Každá hotová odpověď = jedno krátké volání Haiku na účtu té session (pár sekund, malá spotřeba kreditů). Výchozí vypnuto.
    CheckBox pultHaikuBox;   // zaškrtávátko v pultu; SetPultHaiku ho srovná i po změně z webového pultu
    // Shrnutí od Haiku zapnout/vypnout – zaškrtávátko v pultu i přepínač ⚙ na webovém pultu (WebPultAkce.cs „nastaveni-haiku“).
    void SetPultHaiku(bool on) {
        try { if(on) { if(!File.Exists(pultHaikuPath)) File.WriteAllText(pultHaikuPath,"haiku"); } else File.Delete(pultHaikuPath); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        if(pultHaikuBox!=null) pultHaikuBox.IsChecked=on;
        PultSay(on?T("Haiku shrnuje od příští hotové odpovědi."):T("Shrnutí zase bez AI."));
    }
    static readonly string pultHaikuPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-haiku");
    static readonly string pultKeyPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-zkratka.txt");
    const int PultHotkeyId=0x5138;
    Window pult;
    StackPanel pultList;
    TextBlock pultStatus,pultEmpty,pultQueue;
    Border pultQueueBox;   // rámeček kolem řádku fronty: vidět jen, když ve frontě něco je
    Forms.ToolStripMenuItem pultMenuItem;
    string pultHotkey="Win+Alt+P";
    bool pultHotkeyOk;
    List<AskInfo> openAsks=new List<AskInfo>();
    // Řádky podle klíče: přestaví se jen při změně, rozepsaná odpověď se nesmaže.
    // Body + Anchor: kam se vkládá výstup terminálu (PultTerminal.cs) – nad pole pro odpověď, jinak nad tlačítka.
    // Live = obnova štítku stavu každou sekundu (řádek, ve kterém píšeš, se nepřestavuje, ale stav session se mění).
    sealed class PultRow { public bool SessionReply; public string Signature; public Border View; public TextBox Input; public StackPanel Body; public UIElement Anchor; public Action Live; public Action<string> Undelivered; public WrapPanel Buttons; public string Name;
        public bool Compact,Hover,Paper; }   // Compact = krátká karta ve velínu (VelinBoard.cs), Hover = myš nad ní, Paper = mezi svitky (VelinQueue.cs)
    // Undelivered = tichá cesta (PultQuiet.cs) zprávu nedoručila; kdo ho nastaví, rozhodne sám, co se zadáním dál (PultRoute.cs).
    readonly Dictionary<string,PultRow> pultRows=new Dictionary<string,PultRow>();
    readonly Dictionary<string,string> pultPutAway=new Dictionary<string,string>();
    sealed class PultItem { public string Key,Signature,Stable; public int Order; public DateTime Since; public SessionInfo Session; public AskInfo Ask; }
    // Odložené řádky přežijí restart Abyssy (pult-odlozeno.txt: klíč<TAB>podpis). Uživatel 4. 12. 2026: „jedna zpráva prostě nemizí“ –
    // odložení se dřív drželo jen v paměti a podpis obsahoval i barevnou paletu, takže se řádek vracel.
    static readonly string pultPutAwayPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-odlozeno.txt");
    // „Po jednom“ (uživatel 4. 12. 2026: „jeden terminál, jeden input, pokaždé jedna otázka … podávané postupně ze všech oken,
    // ať nejsem přehlcený a jednu nedělám víc než ostatní“). Vypnutí: smazat pult-po-jednom (výchozí zapnuto, soubor = vypnuto).
    static readonly string pultAllPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-vse");
    readonly Dictionary<string,DateTime> pultServed=new Dictionary<string,DateTime>();   // kdy jsi naposledy obsloužil session (střídání)
    bool pultLoadedAway;
    void LoadPutAway() {
        if(pultLoadedAway) return;
        pultLoadedAway=true;
        try { foreach(var l in File.ReadAllLines(pultPutAwayPath)) { var p=l.Split('\t');if(p.Length==2) pultPutAway[p[0]]=p[1]; } }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void PutAway(string key,string stable) {
        pultPutAway[key]=stable;pultServed[key]=DateTime.Now;
        try { File.WriteAllLines(pultPutAwayPath,pultPutAway.Select(p => p.Key+"\t"+p.Value)); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    bool PultOpen { get { return pult!=null && pult.IsVisible; } }

    void CreatePultMenu(Forms.ContextMenuStrip menu) {
        RegisterPultKey();
        pultMenuItem=new Forms.ToolStripMenuItem("Pult – kdo na tebe čeká…",null,delegate { ShowPult(); });
        menu.Items.Add(pultMenuItem);
        menu.Opening+=delegate {
            int waiting=PultItems().Count(i => !ItemDone(i));   // hotové nečekají (quest:335)
            string count=waiting>0?" ("+waiting+")":"";
            pultMenuItem.Text=pultHotkeyOk?T("Pult – kdo na tebe čeká{0}… ({1})",count,pultHotkey):T("Pult – kdo na tebe čeká{0}… ({1} – zkratka nejde, je obsazená)",count,pultHotkey);
        };
    }
    void RegisterPultKey() {
        try { if(File.Exists(pultKeyPath)) { string text=File.ReadAllText(pultKeyPath).Trim();if(text.Length>0) pultHotkey=text; } }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        uint modifiers,key;ParseHotkey(pultHotkey,out modifiers,out key);
        var handle=new WindowInteropHelper(witch).EnsureHandle();
        HwndSource.FromHwnd(handle).AddHook(PultKeyHook);
        pultHotkeyOk=key!=0 && (modifiers&0xF)!=0 && RegisterHotKey(handle,PultHotkeyId,modifiers,key);
        int error=Marshal.GetLastWin32Error();
        if(pultHotkeyOk) Application.Current.Exit+=delegate { UnregisterHotKey(handle,PultHotkeyId); };
        // Proč zkratka nejde (4. 12. 2026 se Win+Alt+P nezaregistrovala a nebylo poznat proč): výsledek do souboru vedle nastavení.
        try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(pultKeyPath),"pult-zkratka-stav.txt"),
            DateTime.Now.ToString("s")+" "+pultHotkey+" mod="+modifiers+" key="+key+" ok="+pultHotkeyOk+" chyba="+error); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    IntPtr PultKeyHook(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled) {
        if(message==0x0312 && wParam.ToInt32()==PultHotkeyId) { handled=true;PultHotkeyPressed(); }
        return IntPtr.Zero;
    }

    // ---- co čeká ----
    // Hotová session je v pultu jen na vědomí, nic nechce: do počtu čekajících nepatří (quest:335). Prosba, kterou už znáš
    // („pořád čeká“), se sice řadí až za nové otázky, ale čeká dál. Totéž pro Mac: connector/pult_stav.py urgency == 3.
    static bool ItemDone(PultItem i) { return i.Order==3 && !(i.Session!=null && i.Session.BriefRepeat); }
    List<PultItem> PultItems() {
        var items=new List<PultItem>();
        var attached=new HashSet<string>();
        ReadWorkersSoon();
        foreach(var s in sessions.Values) {
            // Karta povolení („perm<klíč session>-…“) i otázka mcp__gothelper__ask („ask<klíč session>-…“, connect.py) patří k řádku své
            // session: pult u ní pak ukáže terminál a tlačítka session. Povolení má přednost (bez něj session stojí).
            var ask=openAsks.Where(a => AskOfSession(a,s.Key)).OrderBy(a => a.Key.StartsWith("perm")?0:1).ThenBy(a => a.Created).FirstOrDefault();
            if(ask!=null) attached.Add(ask.Key);
            if(QuietWorker(s,ask)) continue;   // worker koordinátora: řádek v bloku koordinátora (PultWorkers.cs)
            if(ask==null && InTransit(s.Key)) continue;   // převádí se: svitek nebo karta mezi pracujícími (Transit.cs), nečeká na tebe
            bool done=s.State=="idle" && !s.Handed && s.BriefKind.Length>0;
            // Koordinátor, jehož pomocníci všichni doběhli (PultWorkers.cs HelpersFinished): čeká na pokyn ke shrnutí.
            var helpers=ask==null?HelpersFinished(s):null;
            // Zasekla se nebo se točí v kruhu (Health.cs): taky čeká na tebe, i když se tváří, že pracuje.
            var health=ask==null?Health(s):null;
            if(ask==null && s.State!="waiting" && !done && health==null && helpers==null) continue;
            if(helpers!=null && health==null) {
                // Vlastní Stable s časem posledního pomocníka: dřívější „Odložit“ (stará odpověď koordinátora) tenhle řádek neschová.
                items.Add(new PultItem { Key=s.Key,Session=s,Order=2,Since=helpers.Value,Stable="helpers|"+helpers.Value.Ticks,
                    Signature="helpers|"+helpers.Value.Ticks+"|"+s.PromptStamp+"|"+violetVisit+"|"+s.Unsaved.Count+"|"+string.Join(";",OverlapTexts(s)) });
                continue;
            }
            // Pořád táž prosba (s.BriefRepeat): řadí se za nové otázky, čas = kdy padla poprvé, a odložený řádek
            // („Stable“ bez času odpovědi a zadání) se kvůli dalšímu zopakování znovu neukáže.
            bool repeat=ask==null && health==null && done && s.BriefRepeat;
            int order=ask!=null?0:s.State=="waiting" || health!=null?1:s.BriefKind=="question" && !repeat?2:3;
            string sick=health!=null?health.Kind:"";
            items.Add(new PultItem { Key=s.Key,Session=s,Ask=ask,Order=order,Since=ask!=null?ask.Created:repeat?s.BriefAsked:done?s.BriefTime:s.Changed,
                Stable=repeat?"repeat|"+s.BriefAsked.Ticks:s.State+"|"+(ask!=null?ask.Key:"")+"|"+s.BriefTime.Ticks+"|"+s.PromptStamp+"|"+sick,
                Signature=s.State+"|"+s.Asleep+"|"+(ask!=null?ask.Key:"")+"|"+s.BriefTime.Ticks+"|"+s.BriefAi+"|"+s.PromptStamp+"|"+violetVisit+"|"+(health!=null?health.Text:"")+"|"+s.Unsaved.Count+"|"+string.Join(";",OverlapTexts(s))+"|"+SkepticLabel(s.Key)+"|"+TransitMark(s.Key) });
        }
        // Otázky přes mcp__gothelper__ask nevědí, ze které session jsou (MCP server session nezná): samostatný řádek se složkou.
        foreach(var ask in openAsks.Where(a => !attached.Contains(a.Key)))
            items.Add(new PultItem { Key="ask:"+ask.Key,Ask=ask,Order=0,Since=ask.Created,Stable=ask.Key,Signature=ask.Key+"|"+violetVisit });
        LoadPutAway();
        items.RemoveAll(i => { string away;return pultPutAway.TryGetValue(i.Key,out away) && away==i.Stable; });
        // Povolení první (bez nich session stojí), pak dotazy, volby a chyby, potom prosby, které už znáš, a až nakonec hotové: dotaz
        // ani pád nesmí zapadnout mezi hotovými (quest:332). Uvnitř skupiny se session střídají: nejdřív ta, kterou jsi nejdéle
        // neobsloužil, při shodě nejstarší. Stejně řadí connector/pult_stav.py (urgency), shodu hlídají příklady tests/pult-stav.
        DateTime never=DateTime.MinValue;
        return items.OrderBy(i => i.Order==0?0:i.Order<3?1:i.Stable.StartsWith("repeat|")?2:3)
            .ThenBy(i => { DateTime d;return pultServed.TryGetValue(i.Key,out d)?d:never; })
            .ThenBy(i => i.Since).ToList();
    }

    // ---- okno ----
    // Barvy pultu z Tones.cs (klíče pult-*), přepsatelné v barvy.txt.
    SolidColorBrush PultPaper { get { return Tone("pult-papir"); } }
    SolidColorBrush PultCard { get { return Tone("pult-karta"); } }
    SolidColorBrush PultRim { get { return Tone("pult-okraj"); } }
    SolidColorBrush PultDim { get { return Tone("pult-tlumene"); } }
    // Pult se po startu Abyssy otevře sám (uživatel 28. 12. 2026). Vypíná se v Nastavení a nástroje → Nastavení; soubor
    // pult-po-startu.txt s „ne“ = vypnuto. Klávesnici si při tom nevezme: Abyssa se spouští i sama po přihlášení a po aktualizaci
    // a rozepsaná věta by skončila v pultu.
    static readonly string pultStartPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-po-startu.txt");
    static bool PultAtStart { get { return ReadSetting(pultStartPath)!="ne"; } }
    void AddStartPultMenu(Forms.ContextMenuStrip menu) {
        var item=new Forms.ToolStripMenuItem("Otevřít pult po startu") { Checked=PultAtStart,CheckOnClick=true,
            ToolTipText="Po spuštění se pult ukáže sám. Vypnuto: otevřeš ho klikem na klobouk nebo zkratkou" };
        item.Click+=delegate { WriteSetting(pultStartPath,item.Checked?"ano":"ne"); };
        menu.Items.Add(item);
    }
    // Nový člověk nejdřív řekne, jak mu Abyssa má říkat; pult mu otevře až dotazník (Dotaznik.cs). Otevřený zároveň by okénko
    // s otázkou zakryl (na velkém monitoru celé, protože pult ve velínu zabírá celou plochu).
    void OpenPultAtStart() {
        if(!PultAtStart || FirstRun) return;
        Application.Current.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(delegate { if(!PultOpen) ShowPult(true); }));
    }
    // quiet = ukázat, ale nebrat klávesnici oknu, ve kterém se zrovna píše.
    void ShowPult(bool quiet=false) {
        if(pult==null) {
            pultList=new StackPanel { Margin=new Thickness(10,6,10,6) };
            pultEmpty=new TextBlock { Text=T("Nikdo na tebe nečeká. Až se Claude zeptá, bude chtít povolení nebo doběhne, objeví se tady."),
                Foreground=PultDim,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(14,20,14,0) };
            pultStatus=new TextBlock { Foreground=PultDim,FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(12,4,12,8) };
            var head=pultHead=new TextBlock { Text=T("Kdo na tebe čeká"),FontSize=18,FontWeight=FontWeights.Bold,Foreground=Brushes.Ivory,Margin=new Thickness(12,10,12,2) };
            var hint=new TextBlock { Foreground=PultDim,FontSize=11.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(12,0,12,4),
                Tag="pult-napoveda",   // podle Tagu ji najde PultCompactTop (text se překládá)
                Text=T("Odpověď napiš rovnou sem: Enter ji vepíše do terminálu session a odešle (Shift+Enter = nový řádek). Esc nebo {0} pult složí do lištičky, stejná zkratka ho vrátí.",pultHotkey) };
            var haiku=pultHaikuBox=new CheckBox { Content=T("Lidské shrnutí od Haiku (stojí trochu kreditů, chybu zapíše do ~/.gothelper/brief-ai.log)"),
                Foreground=PultDim,FontSize=11.5,Margin=new Thickness(12,0,12,6),IsChecked=File.Exists(pultHaikuPath),
                ToolTip=T("Po každé hotové odpovědi napíše malý model Haiku lidsky, na co se Claude ptá a co navrhuje. Bez něj pult bere začátek a konec odpovědi.") };
            haiku.Click+=delegate { SetPultHaiku(haiku.IsChecked==true); };
            var oneByOne=new CheckBox { Content=T("Po jednom – vždy jen jedna věc, session se střídají"),Foreground=PultDim,FontSize=11.5,
                ToolTip=T("Zapnuto: pult ukazuje vždy jen jednu session, další čekají ve frontě (ať nejsi zahlcený). Vypnuto: všechny pod sebou."),
                Margin=new Thickness(12,0,12,4),IsChecked=!File.Exists(pultAllPath) };
            oneByOne.Click+=delegate {
                try { if(oneByOne.IsChecked==true) File.Delete(pultAllPath);else File.WriteAllText(pultAllPath,"1"); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                PultFrame();
            };
            // Fronta výrazně (uživatel 9. 12. 2026: „fronta s tím, co čeká, může být výraznější“): rámeček v barvě otázek, větší písmo.
            pultQueue=new TextBlock { Foreground=Brushes.Ivory,FontSize=14,TextWrapping=TextWrapping.Wrap };
            var queueTone=Tone("stav-otazka");
            pultQueueBox=new Border { Child=pultQueue,Margin=new Thickness(12,4,12,8),Padding=new Thickness(10,6,10,7),CornerRadius=new CornerRadius(6),
                BorderBrush=queueTone,BorderThickness=new Thickness(1.5),Visibility=Visibility.Collapsed,
                Background=new SolidColorBrush(Color.FromArgb(0x38,queueTone.Color.R,queueTone.Color.G,queueTone.Color.B)) };
            var voice=BuildVoiceBox();   // Hlas.cs
            var dock=new DockPanel();
            DockPanel.SetDock(head,Dock.Top);dock.Children.Add(head);
            DockPanel.SetDock(hint,Dock.Top);dock.Children.Add(hint);
            DockPanel.SetDock(haiku,Dock.Top);dock.Children.Add(haiku);
            DockPanel.SetDock(oneByOne,Dock.Top);dock.Children.Add(oneByOne);
            DockPanel.SetDock(voice,Dock.Top);dock.Children.Add(voice);
            var voiceChoice=BuildVoiceChoice();DockPanel.SetDock(voiceChoice,Dock.Top);dock.Children.Add(voiceChoice);
            var routeBox=BuildRouteBox();pultRouteBox=routeBox;   // ve velínu se přesouvají do pravého sloupce (Velin.cs)
            DockPanel.SetDock(routeBox,Dock.Top);dock.Children.Add(routeBox);
            var messagesBox=BuildPultMessagesButton();   // ✉ Komunikace · N nových (Messages.cs), jen když je zapnutá
            DockPanel.SetDock(messagesBox,Dock.Top);dock.Children.Add(messagesBox);
            var restoreBox=BuildPultRestoreButton();   // ⟲ Obnovit N session po restartu (Restore.cs), jen když je co
            DockPanel.SetDock(restoreBox,Dock.Top);dock.Children.Add(restoreBox);
            var workerBox=BuildWorkersBox();pultWorkerBox=workerBox;
            DockPanel.SetDock(workerBox,Dock.Top);dock.Children.Add(workerBox);
            DockPanel.SetDock(pultStatus,Dock.Bottom);dock.Children.Add(pultStatus);
            var alarm=BuildPultAlarm();DockPanel.SetDock(alarm,Dock.Top);dock.Children.Insert(dock.Children.IndexOf(head)+1,alarm);   // co teď hoří (PultAlarm.cs)
            var deck=BuildPultDeck();DockPanel.SetDock(deck,Dock.Bottom);dock.Children.Add(deck);   // hlášky + tlačítka dole (PultDeck.cs)
            var body=new StackPanel();body.Children.Add(pultQueueBox);body.Children.Add(pultEmpty);body.Children.Add(pultList);
            pultWork=new StackPanel();   // kdo pracuje: vkládá se mezi karty v pultList (PultAlarm.cs)
            dock.Children.Add(new ScrollViewer { Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
            pult=new Window { Title=T("Abyssa · pult"),Width=480,MinWidth=340,MinHeight=260,Topmost=true,ShowInTaskbar=true,
                WindowStyle=WindowStyle.ToolWindow,Background=PultPaper,Content=dock,WindowStartupLocation=WindowStartupLocation.Manual };
            pult.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) { if(deskTerm==null || !deskTerm.Owns(e.OriginalSource)) VoiceKey(e); };
            pult.IsVisibleChanged+=delegate { if(!pult.IsVisible) VoiceStop(); };   // schovaný pult nemluví
            // Zavřít = schovat (znovu otevřít je rychlé a rozepsané odpovědi zůstanou).
            pult.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) { e.Cancel=true;pult.Hide(); };
            // Esc schová pult, ale ne když píšeš ve vestavěném terminálu na stole velínu: tam Esc patří session (EmbeddedTerminal.Owns).
            pult.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.Key!=Key.Escape || (deskTerm!=null && deskTerm.Owns(e.OriginalSource))) return;
                e.Handled=true;MinimizePult();
            };
            // Návrat do pultu (po odeslání do terminálu): fokus do pole, ať jde hned psát dál.
            pult.Activated+=delegate { pult.Dispatcher.BeginInvoke(new Action(delegate { PultRefocus(null); }),System.Windows.Threading.DispatcherPriority.Input); };
            var scale=HwndSource.FromHwnd(new WindowInteropHelper(pult).EnsureHandle()).CompositionTarget.TransformFromDevice;
            var area=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
            pult.Height=Math.Min(820,area.Height*scale.M22*.8);
            pult.Left=area.Right*scale.M11-pult.Width-16;pult.Top=area.Top*scale.M22+(area.Height*scale.M22-pult.Height)/2;
            pultDock=dock;
            DressPult(dock);   // vzhled, šířka a místo z minula (PultLook.cs)
        }
        pultStatus.Text="";
        pult.ShowActivated=!quiet;
        pult.Show();if(!quiet) pult.Activate();
        // Nad připnutá okna (ta jsou také „vždy navrchu“ a klik do nich by je vytáhl nad pult); KeepPinsOnTop ho tam pak drží.
        // Ve velínu (Velin.cs) je pult plocha přes hlavní monitor, ne okno navrchu.
        if(PultKeepsOnTop) SetWindowPos(new WindowInteropHelper(pult).Handle,new IntPtr(-1),0,0,0,0,0x13);
        else ApplyVelin();
        // Karta s otázkou, která už visí, se schová: odpovídá se v pultu.
        if(askCard!=null && askCard.IsVisible) { askCard.Hide();askShown=null; }
        PultFrame();
    }

    // Každou sekundu z PollBridge: jen když je pult vidět.
    void PultFrame() {
        PultMiniFrame();
        if(!PultOpen) return;
        // Kde je teď kurzor: když je v poli pultu a řádek se přestaví nebo zmizí, předá se fokus dál (PultRefocus).
        var focusedBox=pult.IsKeyboardFocusWithin?Keyboard.FocusedElement as TextBox:null;
        if(focusedBox!=null) pultRefocus=true;
        RouteFrame();
        WorkersFrame();
        QueuePlace();   // ve velínu karty mezi svitky (VelinQueue.cs)
        bool inScrolls=QueueInScrolls;
        var items=PultItems();
        var everyone=items;
        bool oneByOne=!File.Exists(pultAllPath) && !inScrolls;
        // Mezi svitky jsou vidět všechny: nahoře ti, kdo něco chtějí, hotové až pod nimi.
        ProjectRowFrame(new HashSet<string>(items.Where(i => i.Order!=3).Select(i => i.Key)));   // pečetě, počty a filtr projektů (Projects.cs)
        // Filtr projektu schová karty ostatních; povolení a otázky z karty (Order 0) zůstanou vždy, session bez nich stojí.
        if(inScrolls) items=QueueOrder(items.Where(i => i.Order==0 || i.Session==null || ProjectShown(i.Session)).ToList());
        QueueCount(items);
        int waiting=items.Count;
        string fresh=PultHold(ref items);
        if(oneByOne) items=items.Take(1).ToList();
        if(inScrolls) fresh="";   // nové karty jsou vidět samy
        // Povolení se řadí do fronty jako ostatní (rozhodnutí 7. 12. 2026 večer: „mělo by se zařadit do fronty na pultu“ – dřív
        // skákalo nahoru před to, na čem pracuješ). Aby nečekalo nepozorovaně, ukáže ho řádek fronty s ❗ (PultQueueLine).
        if(pultQueue!=null) {
            if(!inScrolls && items.Count==1 && waiting>1) PultQueueLine(pultLastAll.Where(i => i.Key!=items[0].Key).ToList());
            else { pultQueueSignature=null;pultQueue.Text=fresh.StartsWith(" · ")?fresh.Substring(3):fresh; }
            pultQueueBox.Visibility=!inScrolls && pultQueue.Inlines.Count>0 && (items.Count==1 && waiting>1 || fresh.Length>0)?Visibility.Visible:Visibility.Collapsed;
        }
        PultWorkFrame(new HashSet<string>(everyone.Select(i => i.Key)),oneByOne);
        bool nobody=items.Count==0 && workCards.Count==0;
        pultEmpty.Visibility=nobody && !inScrolls?Visibility.Visible:Visibility.Collapsed;
        PultBackdropShow(nobody);
        var keep=new HashSet<string>(items.Select(i => i.Key));
        foreach(string key in pultRows.Keys.ToList()) if(!keep.Contains(key)) {
            // Rozepsaný text schovat, ať se vrátí, až se řádek ukáže znovu (dřív zmizel i s řádkem).
            var gone=pultRows[key].Input;
            if(gone!=null && gone.Text.Trim().Length>0) pultDrafts[key]=gone.Text;
            pultRows.Remove(key);
        }
        var order=new List<UIElement>();
        foreach(var item in items) {
            PultRow row;
            bool typing=pultRows.TryGetValue(item.Key,out row) && row.Input!=null && (row.Input.IsKeyboardFocusWithin || row.Input.Text.Length>0);
            // Velín se zapnul/vypnul nebo se přepnul stůl: karta se přestaví na krátkou / plnou (VelinBoard.cs CardsCompact).
            bool compactNow=CardsCompact && item.Ask==null && item.Session!=null;
            if(row==null || ((row.Signature!=item.Signature || row.Compact!=compactNow || row.Paper!=inScrolls) && !typing)) {
                string draft=row!=null && row.Input!=null?row.Input.Text:"";
                string saved;
                if(draft.Length==0 && pultDrafts.TryGetValue(item.Key,out saved)) { draft=saved;pultDrafts.Remove(item.Key); }
                bool open=row!=null && row.Hover;
                pultRows[item.Key]=row=BuildPultRow(item);
                if(open && row.Paper && row.Compact) { row.Hover=true;row.Buttons.Visibility=Visibility.Visible; }   // přestavěná pod myší zůstane rozvinutá
                if(row.Input!=null) row.Input.Text=draft;
                else if(draft.Length>0) pultDrafts[item.Key]=draft;   // krátká karta pole nemá: text počká na plnou
            }
            if(row.Live!=null) row.Live();
            if(inScrolls) QueueHeading(order,item);   // „Čeká na tebe“ / „Hotovo“
            order.Add(row.View);
        }
        if(!inScrolls && workCards.Count>0) order.Insert(WorkPlace(items,oneByOne),pultWork);
        // Přeskládat jen při změně pořadí (každé přestavění by vzalo fokus z rozepsané odpovědi).
        if(!pultList.Children.Cast<UIElement>().SequenceEqual(order)) {
            pultList.Children.Clear();
            foreach(var view in order) pultList.Children.Add(view);
        }
        WorkEndFrame(items);
        PultAlarmFrame(everyone,items,oneByOne);
        PultRefocus(focusedBox);
        PultDeckFrame();
        PultTerminalFrame(items);
        VelinBoardFrame();
    }

    // Vada 7. 12. 2026 (uživatel: „mám tu něco rozepsaný a skočí mi sem pokaždý hotovo a smaže se mi to z pultu“).
    // Pořadí v PultItems: povolení první, pak session, kterou jsi nejdéle neobsloužil – právě doběhlá session nemá v pultServed
    // nic (DateTime.MinValue), takže skočí před tu, které jsi už dřív odpovídal. V režimu „Po jednom“ (Take(1)) pak PultFrame
    // řádek s rozepsanou odpovědí zahodil i s textem (pultRows.Remove), ukázal novou session a PultRefocus dal kurzor do jejího
    // pole – další písmena šla jinam. Stejně skočila dopředu každá nová karta povolení (Order 0).
    // Oprava (uživatel 12:45: „jen se to má vrstvit do fronty, nebo nechat moji větu rozepsanou v okně a ne ji mazat“):
    //  • „Po jednom“: zobrazená položka zůstane, dokud na ni nezareaguješ (odpověď, Odložit, Zapsat) nebo dokud nezmizí sama
    //    (vyřízená, session začala pracovat). Nově doběhlé – i povolení a otázky – se jen zařadí do fronty („čeká ještě N“,
    //    „Nově čeká: … (povolení)“); dopředu jdou, až zobrazenou vyřídíš (Order 0 = první na řadě).
    //  • „Vše“: řádek s kurzorem nebo textem drží místo, nic se nepřeskládá, nové přibudou dospod.
    // Nové se jen ohlásí. Kdyby řádek přesto zmizel, text se schová v pultDrafts a vrátí se, až se řádek ukáže znovu.
    // Vrací text ohlášení (prázdný, když se nic nedrží).
    readonly Dictionary<string,string> pultDrafts=new Dictionary<string,string>();
    static bool IsPermItem(PultItem i) { return i.Ask!=null && i.Ask.Key.StartsWith("perm"); }
    // Karta (povolení nebo otázka), kterou poslala session s tímhle klíčem – connect.py jí dá klíč „perm<klíč>-…“ / „ask<klíč>-…“.
    // Starší otázky (a ty, u kterých konektor session nenašel) mají klíč bez session a v pultu mají vlastní řádek.
    static bool AskOfSession(AskInfo a,string sessionKey) { return a.Key.StartsWith("perm"+sessionKey+"-") || a.Key.StartsWith("ask"+sessionKey+"-"); }
    readonly HashSet<string> pultKnownKeys=new HashSet<string>();   // co čekalo, když se řádek začal držet (zbytek = nové)
    string pultShownKey;                                              // co je v „Po jednom“ právě vidět
    // Přeskočení fronty klikem na čekající položku v řádku fronty (PultQueueLine). pultJumpFrom = kam se vrátit, až ji vyřídíš.
    string pultJump,pultJumpFrom;
    List<PultItem> pultLastAll=new List<PultItem>();
    string PultHold(ref List<PultItem> items) {
        var all=items;
        pultLastAll=all;
        if(pultJump!=null && !all.Any(i => i.Key==pultJump)) { pultJump=null;if(pultJumpFrom!=null && all.Any(i => i.Key==pultJumpFrom)) pultShownKey=pultJumpFrom;pultJumpFrom=null; }
        bool oneByOne=!File.Exists(pultAllPath) && !QueueInScrolls;
        string typing=null;
        foreach(var pair in pultRows) {
            var input=pair.Value.Input;
            if(input==null || !all.Any(i => i.Key==pair.Key)) continue;
            if(input.IsKeyboardFocusWithin) { typing=pair.Key;break; }
            if(typing==null && input.Text.Trim().Length>0) typing=pair.Key;
        }
        string held=pultJump ?? typing;
        // Zobrazená položka se drží, i když přijde povolení nebo otázka – ty se zařadí do fronty (rozhodnutí 7. 12. 2026 večer).
        if(held==null && oneByOne && pultShownKey!=null && all.Any(i => i.Key==pultShownKey)) held=pultShownKey;
        if(held==null) {
            pultKnownKeys.Clear();
            foreach(var i in all) pultKnownKeys.Add(i.Key);
            pultShownKey=all.Count>0?all[0].Key:null;
            return "";
        }
        // Držený první, pak ostatní v dosavadním pořadí na obrazovce, nové až za nimi.
        var onScreen=pultList.Children.Cast<UIElement>().Select(v => pultRows.FirstOrDefault(r => r.Value.View==v).Key).ToList();
        items=all.OrderBy(i => i.Key==held && !QueueInScrolls?0:1)
            .ThenBy(i => { int at=onScreen.IndexOf(i.Key);return at<0?int.MaxValue:at; }).ToList();
        pultShownKey=held;
        var fresh=all.Where(i => !pultKnownKeys.Contains(i.Key)).ToList();
        if(fresh.Count==0) return "";
        var names=fresh.Select(i => (i.Session!=null?PlainName(i.Session):T("otázka"))+(IsPermItem(i)?T(" (povolení)"):"")).Take(3);
        return " · "+(fresh.Count==1?T("Nově čeká: {0} – přijde na řadu, až tuhle vyřídíš.",string.Join(", ",names)):T("Nově čekají: {0} – přijde na řadu, až tuhle vyřídíš.",string.Join(", ",names)));
    }

    // Řádek fronty v režimu „Po jednom“ (uživatel 7. 12. 2026: „může se ukázat vykřičníček, že něco čeká … tak budu vědět, že
    // tam čeká něco akutního, a když si to bude pamatovat moji rozepsanou stránku, tak se tam klidně kliknutím na něj přepnu“).
    // Každá čekající položka je odkaz; povolení a otázky (akutní, Order 0) mají ❗, nové od chvíle, kdy píšeš, jsou tučně.
    // Klik ji ukáže hned; rozepsaný text se schová (pultDrafts) a po vyřízení se pult vrátí k původní položce i s textem.
    string pultQueueSignature;
    void PultQueueLine(List<PultItem> others) {
        string signature=string.Join("|",others.Select(i => i.Key+i.Order+pultKnownKeys.Contains(i.Key)));
        if(signature==pultQueueSignature) return;
        pultQueueSignature=signature;
        pultQueue.Inlines.Clear();
        bool urgent=others.Any(i => i.Order==0);
        if(urgent) pultQueue.Inlines.Add(new System.Windows.Documents.Run("❗ ") { Foreground=Tone("stav-ceka"),FontWeight=FontWeights.Bold });
        pultQueue.Inlines.Add(new System.Windows.Documents.Run(T("Po jednom · čeká ještě {0}: ",others.Count)));
        bool first=true;
        foreach(var i in others.Take(5)) {
            if(!first) pultQueue.Inlines.Add(new System.Windows.Documents.Run(", "));
            first=false;
            string name=i.Session!=null?SessionName(i.Session):T("otázka");
            var link=new System.Windows.Documents.Hyperlink { Foreground=ItemTone(i),Cursor=Cursors.Hand,
                ToolTip=T("Ukázat teď – rozepsaný text u té, kterou máš otevřenou, zůstane schovaný a vrátí se.") };
            if(i.Order==0) link.Inlines.Add(new System.Windows.Documents.Run("❗"));
            link.Inlines.Add(new System.Windows.Documents.Run(name+(IsPermItem(i)?T(" (povolení)"):i.Order==0?T(" (otázka)"):"")) {
                FontWeight=pultKnownKeys.Contains(i.Key)?FontWeights.Normal:FontWeights.Bold });
            link.Inlines.Add(new System.Windows.Documents.Run(" "+i.Since.ToLocalTime().ToString("HH:mm")) { Foreground=PultDim,FontSize=12 });
            string key=i.Key;
            link.Click+=delegate { PultJumpTo(key); };
            pultQueue.Inlines.Add(link);
        }
        if(others.Count>5) pultQueue.Inlines.Add(new System.Windows.Documents.Run(T(" a další")));
        pultQueue.Inlines.Add(new System.Windows.Documents.Run(T(" – klik = přepnout (rozepsané zůstane), jinak přijdou po řadě.")));
    }

    // Ukázat položku hned (klik ve frontě, „Ukázat“ v pruhu nahoře); po vyřízení se pult vrátí k té předchozí.
    void PultJumpTo(string key) {
        if(pultJump==null) pultJumpFrom=pultShownKey;
        pultJump=key;pultShownKey=key;pultQueueSignature=null;
        PultFrame();
    }

    // Fokus po potvrzení (uživatel 4. 12. 2026: „po Enteru by měl kurzor zůstat v poli a mělo by jít hned psát dál“).
    // Po odeslání/odpovědi řádek pultu zmizí nebo se přestaví (session začne pracovat, otázka je vyřízená, „Po jednom“
    // ukáže další) a pole, ve kterém byl kurzor, s ním. Návrat z terminálu (SendToSession) navíc jen aktivuje okno.
    // WPF pak fokus nikam nedá → psaní nejde. Tady se fokus vrátí: do pole, kde byl (pokud ještě je vidět), jinak do pole
    // první položky v pultu, jinak do „Nový úkol“. Jen když byl kurzor v poli pultu nebo po potvrzení (pultRefocus) –
    // klik do zaškrtávátka nebo jinam se nepřebíjí.
    bool pultRefocus;
    void PultRefocus(TextBox was) {
        if(!pultRefocus || !PultOpen) return;
        // Mezitím jsi klikl do terminálu na stole: kurzor nebrat. Přeskočil by do první karty a s ním i session na stole.
        if(deskTerm!=null && deskTerm.HasKeyboard) { pultRefocus=false;return; }
        var now=Keyboard.FocusedElement as TextBox;
        if(pult.IsActive && now!=null && now.IsVisible && pult.IsKeyboardFocusWithin && (was==null || now==was)) { pultRefocus=false;return; }
        TextBox target=was!=null && was.IsVisible?was:null;
        if(target==null)
            foreach(UIElement view in pultList.Children) {
                var row=pultRows.Values.FirstOrDefault(r => r.View==view);
                if(row!=null && row.Input!=null && row.Input.IsVisible) { target=row.Input;break; }
            }
        if(target==null && routeInput!=null && routeInput.IsVisible) target=routeInput;
        if(target==null) return;
        // Neaktivní okno (návrat z terminálu ještě neproběhl): Focus() nastaví logický fokus, WPF ho při aktivaci obnoví.
        target.Focus();
        if(target!=was) target.CaretIndex=target.Text.Length;
        if(pult.IsActive) pultRefocus=false;
    }

    // Štítek karty („ptá se · 14:05“, „chce povolení · …“): pult i webový pult (WebPult.cs) ho berou odsud, ať se texty nerozejdou.
    string PultItemLabel(PultItem item) {
        var s=item.Session;var ask=item.Ask;
        bool perm=ask!=null && ask.Key.StartsWith("perm");
        var health=ask==null?Health(s):null;
        bool helpers=item.Stable.StartsWith("helpers|");
        bool repeat=!helpers && ask==null && health==null && s.State=="idle" && s.BriefRepeat;
        string since=item.Since.ToLocalTime().ToString("HH:mm"),briefAt=s!=null?s.BriefTime.ToLocalTime().ToString("HH:mm"):"";
        if(s!=null && s.Asleep && ask==null && !helpers) return T("ptá se · zavřená, odpověď ji otevře · {0}",(s.BriefRepeat?s.BriefAsked:s.BriefTime).ToLocalTime().ToString("d. M. HH:mm"));
        return helpers?T("pomocníci hotovi · {0}",since):perm?T("chce povolení · {0}",since):ask!=null?T("ptá se · {0}",since):health!=null?(health.Kind=="loop"?T("točí se v kruhu · od {0}",since):T("stojí? · od {0}",since)):s.State=="waiting"?T("čeká v terminálu · od {0}",since):
            s.FailKind.Length>0 && s.State=="idle"?(s.FailKind=="rate_limit"?T("došel limit · {0}",briefAt):T("spadla · {0}",briefAt)):
            repeat?T("pořád čeká · od {0}",s.BriefAsked.ToLocalTime().ToString("HH:mm")):s.BriefKind=="question"?T("ptá se · {0}",briefAt):
            // Řádek „Stav: navazuji…“ na konci odpovědi (pravidla-claude.md, connect.py answer_status).
            s.BriefKind=="continue-new"?T("navazuje v nové session · {0}",briefAt):
            s.BriefKind=="continue"?T("pokračuje sám · {0}",briefAt):
            // „Stav: čekám na agenty“: řádek se v pultu ukáže jen s kartou (povolení, otázka) – pak ať nevypadá jako hotovo.
            // quest:206: s pomocníky na pozadí i průběh („doběhlo 2/4“), ať je vidět, že se něco děje.
            s.BriefKind=="agents"?T("pracuje · čeká na agenty · {0}",briefAt)+AgentsProgress(s):T("hotovo · {0}",briefAt);
    }

    PultRow BuildPultRow(PultItem item) {
        var s=item.Session;var ask=item.Ask;
        var row=new PultRow { Signature=item.Signature };
        var body=new StackPanel();
        bool perm=ask!=null && ask.Key.StartsWith("perm");
        var health=ask==null?Health(s):null;
        bool repeat=ask==null && health==null && s.State=="idle" && s.BriefRepeat;
        // Krátká karta ve velínu (VelinBoard.cs): bez pole pro odpověď, podrobností a shrnutí – to vše je na stole.
        bool compact=CardsCompact && s!=null && ask==null;
        row.Compact=compact;
        // Karta mezi svitky (VelinQueue.cs) leží na pergamenu: text inkoustem, štítek a příkazy na tmavém podkladu.
        bool paper=QueueInScrolls;
        row.Paper=paper;
        SolidColorBrush ink=paper?Tone("svitek-inkoust"):Brushes.Ivory,dim=paper?Tone("svitek-tlumene"):PultDim;
        // Koordinátor s doběhlými pomocníky (PultItems): štítek a otázka říkají, že má shrnout, ne jeho starou odpověď.
        bool helpers=item.Stable.StartsWith("helpers|");
        if(helpers) repeat=false;
        // Každý štítek nese čas (uživatel 9. 12. 2026: „může tam být čas, jak dlouho nebo kdy to doběhlo“): od kdy čeká povolení,
        // otázka nebo volba v terminálu, kdy session doběhla. Pevný čas, ne „před 5 min“ – řádek se nepřestavuje každou minutu.
        string since=item.Since.ToLocalTime().ToString("HH:mm"),briefAt=s!=null?s.BriefTime.ToLocalTime().ToString("HH:mm"):"";
        string label=PultItemLabel(item);
        // Jedna barva = jeden stav (ItemTone v Tones.cs); rizikové povolení (⚠) oranžově.
        var labelBrush=ItemTone(item);
        // Přehlednost (uživatel 7. 12. 2026: „je toho na pultu moc … důležité věci líp viditelné“). Vzor inbox / notifikační centrum:
        // nahoře jen kdo + výrazný štítek stavu, pod tím na co se ptá, pole pro odpověď a 2–3 hlavní tlačítka. Složka, zadání,
        // shrnutí, kontext % a Haiku jsou pod „podrobnosti“ (rozbalí klik; soubor pult-podrobnosti = vždy rozbalené),
        // akce Navázat, Předat, Na později, Ukončit jako tlačítka, vzácné pod „⋯“ (PultCompact.cs).
        var head=new WrapPanel();
        string name=s!=null?ChainTitle(s):ask.Folder;
        var project=ProjectOf(s);
        if(project!=null) head.Children.Add(ProjectSeal(project,20));   // ke kterému projektu patří (Projects.cs)
        var badge=AccountBadge(s,true);
        if(badge!=null) head.Children.Add(badge);   // na kterém účtu Claude běží (AccountBadge.cs)
        var part=s!=null?ChainTag(s,12):null;
        if(part!=null) head.Children.Add(part);   // kolikátý díl řetězu (Chains.cs)
        head.Children.Add(new TextBlock { Text=name.Length>0?name:"session",FontWeight=FontWeights.Bold,FontSize=paper?13.5:15,Foreground=ink,
            VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0) });
        var chipText=new TextBlock { Text=label,FontWeight=FontWeights.SemiBold,FontSize=12,Foreground=paper?PultCard:labelBrush };   // mezi svitky plný štítek, ať je stav vidět na první pohled
        var chip=new Border { Child=chipText,CornerRadius=new CornerRadius(9),Padding=new Thickness(8,1,8,2),VerticalAlignment=VerticalAlignment.Center,
            Background=paper?labelBrush:new SolidColorBrush(Color.FromArgb(0x30,labelBrush.Color.R,labelBrush.Color.G,labelBrush.Color.B)),BorderBrush=labelBrush,BorderThickness=new Thickness(1) };
        chip.ToolTip=T("Stav session: hotovo = doběhla a čeká na další zadání · ptá se = na konci se tě na něco ptá · chce povolení = stojí, dokud nepovolíš · "+
            "čeká v terminálu = volba, kterou je nutné udělat v okně · pracuje = text z pole se zařadí do fronty · stojí? / točí se v kruhu = hlídač, mrkni do okna");
        head.Children.Add(chip);
        head.Children.Add(SpeakButton(item));   // 🔊 přečíst otázku (Hlas.cs), vidět jen se zapnutým hlasem
        if(s!=null && ask==null && s.Unsaved.Count>0)
            head.Children.Add(new TextBlock { Text="📝",FontSize=13,Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center,
                ToolTip=T("Nezapsaný kontext po: {0} (tlačítko Ať zapíše kontext)",string.Join("; ",s.Unsaved)) });
        var overlaps=s!=null?OverlapTexts(s):new List<string>();
        if(overlaps.Count>0)
            head.Children.Add(new TextBlock { Text="🔀",FontSize=13,Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center,
                ToolTip=T("Stejné soubory mění i {0}. Při slučování se změny potkají.",string.Join("; ",overlaps)) });
        body.Children.Add(head);
        // Nepovedený převod na jinou session: řádek zůstal a řekne proč (Transit.cs).
        var transit=s!=null?TransitView(s.Key,ink):null;
        if(transit!=null) body.Children.Add(transit);
        // Štítek drží skutečný stav i u řádku, který se zrovna nepřestavuje (píšeš v něm).
        if(s!=null && ask==null) {
            string key0=s.Key,first=label;var firstBrush=labelBrush;
            row.Live=delegate {
                SessionInfo now;
                if(!sessions.TryGetValue(key0,out now)) return;
                Action<string,Brush> show=(text,tone) => { chipText.Text=text;if(paper) chip.Background=chip.BorderBrush=tone;else chipText.Foreground=tone; };
                if(now.State=="working") show(T(paper?"pracuje":"pracuje · Enter zařadí do fronty"),Tone("stav-pracuje"));
                else if(now.State=="waiting") show(T("čeká na volbu v terminálu"),Tone("stav-ceka"));
                else show(first,firstBrush);
            };
        }
        var details=new StackPanel { Visibility=File.Exists(pultDetailsPath)?Visibility.Visible:Visibility.Collapsed };
        if(s!=null && (s.Folder.Length>0 || s.Prompt.Length>0))
            details.Children.Add(new TextBlock { Foreground=PultDim,FontSize=11.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,1,0,0),
                Text="📁 "+SessionWhere(s)+(s.Prompt.Length>0?" · "+T("zadání: {0}",s.Prompt):"") });
        if(s!=null && (s.Context>=0 || (ask==null && s.State=="idle" && s.BriefAi)))
            details.Children.Add(new TextBlock { Foreground=PultDim,FontSize=11.5,
                Text=(s.Context>=0?T("kontext {0} %",s.Context):"")+(ask==null && s.State=="idle" && s.BriefAi?(s.Context>=0?" · ":"")+T("shrnutí ✦ Haiku"):"") });
        if(s!=null) {
            // Cena dalšího kroku se mění i u stojící session (cache vychladne), proto se text obnovuje za běhu (StepPrice.cs).
            var cost=new TextBlock { Foreground=PultDim,FontSize=11.5,TextWrapping=TextWrapping.Wrap,ToolTip=StepPriceTip() };details.Children.Add(cost);
            string costKey=s.Key;
            row.Live+=delegate { SessionInfo now;string text=sessions.TryGetValue(costKey,out now)?StepPriceText(now):"";if(cost.Text!=text) cost.Text=text;cost.Visibility=text.Length>0?Visibility.Visible:Visibility.Collapsed; };
        }
        // Řetěz session (navazující session sdílí složku s kontext.md a předávkami): klik otevře složku v Průzkumníku.
        if(s!=null && s.Chain.Length>0 && s.ChainFolder.StartsWith("/")) {
            string chainPath=@"\\wsl.localhost\"+s.Distro+s.ChainFolder.Replace('/','\\');
            var link=new TextBlock { Foreground=PultDim,FontSize=11.5,Cursor=Cursors.Hand,TextDecorations=TextDecorations.Underline,
                Text=T("řetěz · {0}. díl",s.ChainPart),ToolTip=T("Složka řetězu {0} (kontext.md, předávky, pracovní soubory) – otevřít",s.Chain) };
            link.MouseLeftButtonUp+=delegate { try { System.Diagnostics.Process.Start("explorer.exe","\""+chainPath+"\""); } catch(System.ComponentModel.Win32Exception) {} };
            details.Children.Add(link);
        }

        // Na co se ptá: karta (povolení s riziky / otázka), jinak otázka z konce odpovědi.
        var question=new TextBlock { Foreground=paper && ask==null?ink:Brushes.Ivory,FontSize=paper?13:14,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,0) };
        if(ask!=null) FillQuestion(question,ask.Options.Length==0?T("Claude chce vidět obrazovku: {0}",ask.Question):ask.Question);
        else if(health!=null) question.Text=health.Text;
        else if(helpers) {
            int count=workers.Values.Count(w => w.Coordinator==s.Key);
            question.Text=T("Všichni pomocníci doběhli ({0}). Koordinátor se sám nevzbudí – napiš mu „shrň“ a sloučí jejich závěry.",count);
            question.FontWeight=FontWeights.SemiBold;
        }
        else if(s.State=="waiting") question.Text=T("Čeká na tebe v terminálu (volba nebo povolení, které {0} nevidí). Ukázat přepne do okna.",Jmeno(1));
        // Opakovaná prosba tlumeně: už ji jednou viděl, jen připomínka, že pořád visí.
        else if(repeat && s.BriefQuestion.Length>0) { question.Text=T("pořád čeká: {0}",s.BriefQuestion);question.Foreground=dim;question.FontSize=13; }
        else if(s.BriefQuestion.Length>0) { question.Text=s.BriefQuestion;question.FontWeight=FontWeights.SemiBold; }
        if(compact) {
            // Jeden řádek: na co se ptá, jinak co naposled udělala (první řádek shrnutí). Celý text v bublině a na desce u stolu.
            if(string.IsNullOrEmpty(question.Text) && s.BriefContext.Length>0) {
                question.Text=s.BriefContext.Split('\n')[0];question.Foreground=dim;question.FontSize=12.5;question.FontWeight=FontWeights.Normal;
            }
            if(!string.IsNullOrEmpty(question.Text)) question.ToolTip=question.Text;
            // Otázka z konce odpovědi se nezkracuje (na tu odpovídáš), ostatní texty jen na řádek.
            if(!(s.BriefKind=="question" && !repeat && question.Text==s.BriefQuestion)) {
                question.TextWrapping=TextWrapping.NoWrap;question.TextTrimming=TextTrimming.CharacterEllipsis;
            }
            question.Margin=new Thickness(0,3,0,0);
        }
        if(question.Inlines.Count>0 || !string.IsNullOrEmpty(question.Text)) {
            // Barvy rizik a příkaz (FillQuestion) jsou na tmavé pozadí: na pergamenu dostanou tmavou tabulku.
            if(paper && ask!=null) body.Children.Add(new Border { Child=question,Background=PultCard,CornerRadius=new CornerRadius(3),Padding=new Thickness(8,0,8,6),Margin=new Thickness(0,5,0,0) });
            else body.Children.Add(question);
        }
        // Hlídač předávky: milníky bez zápisu kontextu (uživatelovo pravidlo „kontext zapisuj průběžně“).
        if(s!=null && ask==null && s.Unsaved.Count>0)
            details.Children.Add(new TextBlock { Text=T("📝 Nezapsaný kontext po: {0}",string.Join("; ",s.Unsaved)),Foreground=Tone("riziko-zmena"),FontSize=12.5,
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0) });
        if(ask==null && overlaps.Count>0)
            details.Children.Add(new TextBlock { Text=T("🔀 Stejné soubory mění i {0}",string.Join("; ",overlaps)),Foreground=Tone("riziko-zmena"),FontSize=12.5,
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0) });
        // Kontext: co dělal a co navrhuje (začátek a konec poslední odpovědi).
        if(s!=null && ask==null && s.State=="idle" && s.BriefContext.Length>0)
            details.Children.Add(new TextBlock { Text=s.BriefContext,Foreground=Tone("pult-kontext"),FontSize=12.5,
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0) });
        if(details.Children.Count>0 && !compact && !paper) {   // mezi svitky jsou podrobnosti na desce u stolu
            var toggle=new TextBlock { Foreground=PultDim,FontSize=11.5,Cursor=Cursors.Hand,Margin=new Thickness(0,4,0,0),
                ToolTip=T("Klik = rozbalit / sbalit. Vždy rozbalené: soubor pult-podrobnosti v %LOCALAPPDATA%\\Gothelper."),
                Text=details.Visibility==Visibility.Visible?T("▾ podrobnosti"):T("▸ podrobnosti (co dělala, složka, zadání)") };
            toggle.MouseLeftButtonUp+=delegate {
                bool open=details.Visibility!=Visibility.Visible;
                details.Visibility=open?Visibility.Visible:Visibility.Collapsed;
                toggle.Text=open?T("▾ podrobnosti"):T("▸ podrobnosti (co dělala, složka, zadání)");
            };
            body.Children.Add(toggle);body.Children.Add(details);
        }

        var buttons=new WrapPanel { Margin=new Thickness(0,7,0,0) };
        Func<string,string,bool,Action,Button> button=(text,tip,strong,act) => {
            var b=new Button { Content=text,ToolTip=tip,Padding=new Thickness(strong?10:7,2,strong?10:7,2),Margin=new Thickness(0,0,6,4),Cursor=Cursors.Hand,
                Foreground=Brushes.Ivory,BorderBrush=PultRim,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
                Background=Tone(strong?"pult-tlacitko-silne":"pult-tlacitko") };
            if(act!=null) b.Click+=delegate { act(); };
            int at=buttons.Children.Count;
            while(at>0 && Equals(((Button)buttons.Children[at-1]).Tag,"stranou")) at--;   // „⋯“ a Ukončit hotové session zůstanou poslední (PultCompact.cs)
            buttons.Children.Insert(at,b);return b;
        };
        IntPtr host;
        bool hasWindow=s!=null && sessionHosts.TryGetValue(s.Key,out host) && IsWindow(host);
        Action<string> send=null;
        if(ask!=null) {
            string askKey=ask.Key;
            if(ask.Options.Length==0) {
                button(T("Vyfotit okno"),T("Okno, ve kterém jsi pracoval před pultem"),true,delegate {
                    string path=ShootWindow(lastForeign);
                    if(path!=null) PultAnswer(askKey,"shot",path);else PultSay(T("Okno vyfotit nešlo – zkus výřez."));
                });
                button(T("Výřez"),T("Táhni obdélník na obrazovce, Esc = zpět"),true,delegate {
                    pult.Hide();PickRegion(delegate(string path) { if(path!=null) PultAnswer(askKey,"shot",path);ShowPult(); });
                });
                button(T("Nefotit"),T("Claude snímek nedostane a pokračuje bez něj"),false,delegate { PultAnswer(askKey,"declined",""); });
            } else {
                foreach(string option in ask.Options) { string chosen=option;button(option,null,true,delegate { PultAnswer(askKey,"option",chosen); }); }
                // Vlastní text i u povolení (uživatel 7. 12. 2026: „povolit, zamítnout, nebo něco připsat“): konektor akci
                // nepovolí a Claude dostane tvůj text jako pokyn – stejně jako „No, and tell Claude what to do differently“ v terminálu.
                send=text => PultAnswer(askKey,"text",text);
                button(T("Odpovím v terminálu"),T("Karta zmizí a Claude se zeptá v terminálu"),false,delegate { PultAnswer(askKey,"terminal",""); });
            }
        } else if((s.State=="idle" || s.State=="working") && (hasWindow || QuietSendOn) && !(compact && hasWindow)) {   // bez okna: PultQuiet.cs (i workery); krátká karta: píše se do terminálu na stole
            // I u session, která pracuje: Claude Code text za běhu zařadí do fronty a vezme ho po dokončení kola.
            string key=s.Key;
            row.SessionReply=true;
            send=text => SendToSession(key,text,row);
        }
        if(hasWindow) { string key=s.Key;button(T("Ukázat"),T("Přepnout do okna session"),false,delegate { FocusSession(key); }); }
        // Přerušit zaseknutou / zacyklenou session: Esc do jejího okna (Health.cs). Druhé klepnutí do 4 s potvrdí.
        if((hasWindow || QuietSendOn) && health!=null) {
            string key=s.Key;
            Button stop=null;DateTime armed=DateTime.MinValue;
            stop=button(T("Přerušit (Esc)"),T("Claude přestane a počká na tebe (jako Esc, okno může zůstat vzadu). Rozhovor zůstane."),false,delegate {
                if(DateTime.Now-armed>TimeSpan.FromSeconds(4)) {
                    armed=DateTime.Now;stop.Content=T("Opravdu přerušit?");
                    After(4000,delegate { stop.Content=T("Přerušit (Esc)"); });
                    return;
                }
                InterruptSession(key);
            });
        }
        string itemKey=item.Key,signature=item.Signature;
        string stable=item.Stable;
        button(T("Odložit"),T("Schovat, dokud se v session něco nezmění"),false,delegate { PutAway(itemKey,stable);pultRows.Remove(itemKey);PultFrame(); });
        if(s!=null && ask==null) PultRowActions(button,s,item,row,hasWindow,send!=null);
        if(send!=null) {
            var input=new TextBox { FontSize=13.5,Padding=new Thickness(4,3,4,3),Margin=new Thickness(0,7,0,0),TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,
                MaxHeight=140,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Tone("papir"),
                ToolTip=perm?T("Připsat Claudovi: akce se neprovede a Claude dostane tvůj text jako pokyn (Enter odešle)"):ask!=null?T("Vlastní odpověď, Enter odešle"):T("Enter pošle session (okno může zůstat vzadu) · !příkaz = bash jako v terminálu · Shift+Enter = nový řádek") };
            Action sendTyped=delegate { if(input.Text.Trim().Length>0) send(input.Text.Trim()); };
            input.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.Key!=Key.Enter || (Keyboard.Modifiers&ModifierKeys.Shift)!=0) return;
                e.Handled=true;sendTyped();
            };
            AllowImagePaste(input);
            row.Input=input;
            // Povolení: Povolit / Zamítnout hned pod terminálem (náhled se vkládá před Anchor), pole na připsání pod nimi.
            if(perm || paper) {
                var box=WithPhoto(input,sendTyped);
                FoldInput(input,box,button);   // pole až po „✎ připsat“
                body.Children.Add(row.Anchor=buttons);body.Children.Add(box);
            }
            else body.Children.Add(row.Anchor=WithPhoto(input,sendTyped));
        }
        if(row.Anchor==null) row.Anchor=buttons;
        if(!body.Children.Contains(buttons)) body.Children.Add(buttons);
        row.Buttons=buttons;row.Name=name.Length>0?name:"session";PultDeckFollow(row);
        if(compact) buttons.Visibility=Visibility.Collapsed;   // ukáže je VelinBoard.cs u session na stole a pod myší
        row.Body=body;
        row.View=paper?QueueCard(body,labelBrush,s!=null?s.Key:null):new Border { Child=body,Background=PultCard,BorderBrush=labelBrush,BorderThickness=new Thickness(3,0,0,0),CornerRadius=new CornerRadius(4),
            Padding=compact?new Thickness(10,5,10,4):new Thickness(10,8,10,6),Margin=new Thickness(0,0,0,compact?5:8) };
        if(compact) QueueHover(row);
        return row;
    }

    // Ukončit: jako Ukázat (okno dopředu, najít záložku), pak vepsat /exit stejnou cestou jako odpověď z pultu.
    // Session, která pracuje nebo čeká na volbu, /exit nepřijme (text by spadl do dialogu), tu ukončí ForceEndSession.
    void EndSession(string key,PultRow row) {
        SessionInfo s;IntPtr host;
        if(!sessions.TryGetValue(key,out s)) { PultSay(T("Session už neběží – není co ukončit."));return; }
        if(s.Asleep) { ForgetSession(key);PultSay(T("Otázka je pryč z pultu. Rozhovor zůstal v /resume."));return; }
        if(EndableHere(s)) { EndInTmux(s);return; }   // vestavěný terminál: žádné okno není, klávesy jdou do tmuxu (TmuxEnd.cs)
        if(!sessionHosts.TryGetValue(key,out host) || !IsWindow(host)) { PultSay(T("Nevím, ve kterém okně session běží – nic jsem neukončila."));return; }
        TransitStart(s,"konci");   // přesýpací hodiny, dokud session nezmizí (Transit.cs)
        FocusSession(key);
        string name=PlainName(s);
        if(s.State!="idle") { ForceEndSession(s,host,name);return; }
        int tries=0;Action wait=null;
        wait=delegate {
            if(WrongTab(s,host)==null) { SendToSession(key,"/exit",row,T("Ukončeno: „{0}“. Okno otevřené {1} se zavře samo, ručně spuštěný terminál zůstane.",name,Jmeno(7)));return; }
            if(++tries>30 || GetForegroundWindow()!=host) { TransitFail(key,T("Záložku session jsem nenašla – nic jsem neukončila."));PultSay(T("Záložku session jsem nenašla – nic jsem neukončila."));return; }
            After(400,wait);
        };
        After(300,wait);
    }
    // Ukončit session, která pracuje nebo čeká na volbu: Esc ji přeruší (u volby = „ne“, Claude nic neprovede), pak Ctrl+C
    // v prázdném řádku Claude Code ukončí (první vypíše „znovu pro ukončení“, druhé ukončí; třetí pro případ, že v řádku
    // byl rozepsaný text, který první Ctrl+C jen smaže). Každá klávesa jde jen do správné záložky vpředu: jakmile Claude
    // skončí a titulek se změní, další se už nepošle (do shellu by Ctrl+C nevadilo, do jiného okna ano).
    void ForceEndSession(SessionInfo s,IntPtr host,string name) {
        Func<bool> ready=() => GetForegroundWindow()==host && WrongTab(s,host)==null;
        int tries=0;Action wait=null;
        wait=delegate {
            if(!ready()) {
                if(++tries>30) { TransitFail(s.Key,T("Záložku session jsem nenašla – nic jsem neukončila."));PultSay("Záložku session jsem nenašla – nic jsem neukončila.");return; }
                After(400,wait);return;
            }
            Send(KeyEvent(0x1B,0,0),KeyEvent(0x1B,0,2));
            int presses=0;Action ctrlC=null;
            ctrlC=delegate {
                if(presses>=3 || !ready()) { PultSay("Ukončeno: „"+name+"“ (přerušena a ukončena). Okno otevřené "+Jmeno(7)+" se zavře samo, ručně spuštěný terminál zůstane.");return; }
                presses++;
                Send(KeyEvent(0x11,0,0),KeyEvent(0x43,0,0),KeyEvent(0x43,0,2),KeyEvent(0x11,0,2));
                After(350,ctrlC);
            };
            After(600,ctrlC);
        };
        After(300,wait);
    }
    // Hláška pultu jde do výrazného pruhu dole (PultDeck.cs), ne do šedého řádku, který se přepisoval.
    void PultSay(string text) { PultFeed(text);WebPultNote(text); }   // i do webového pultu (WebPultAkce.cs)
    void PultAnswer(string askKey,string kind,string text) {
        pultServed["ask:"+askKey]=DateTime.Now;
        foreach(var s in sessions.Values) if(askKey.StartsWith("perm"+s.Key+"-") || askKey.StartsWith("ask"+s.Key+"-")) pultServed[s.Key]=DateTime.Now;
        Answer(askKey,kind,text);
        pultRefocus=true;
        PultSay(kind=="terminal"?T("Claude se zeptá v terminálu."):kind=="declined"?T("Bez snímku."):kind=="shot"?T("Snímek předán."):T("Předáno: {0}",text.Length>60?text.Substring(0,60)+"…":text));
        if(kind=="text" || kind=="shot") SentToast("ok",kind=="shot"?T("✓ Snímek předán Claudovi"):T("✓ Odpověď předána Claudovi"),kind=="shot"?"":SentPreview(text));
        PultFrame();
    }

    // Doručeno = session zadání opravdu převzala: hook UserPromptSubmit přepsal čas zadání (PromptStamp) nebo začala pracovat.
    // Dřív pult hlásil „Odesláno“ už podle toho, že okno bylo vpředu – a zpráva mohla zůstat viset nedopsaná v terminálu.
    // Most se čte každou sekundu; po ~5 s bez změny pult řekne, ať se uživatel podívá do okna.
    // Výrazně v okénku nad pultem (PultSent.cs), malá hláška dole zůstává jako záznam.
    void ConfirmDelivery(string key,long stampBefore,string sentNote,string text,int patience=20) {   // patience = kolikrát se podívat (po 0,25 s)
        SessionInfo s;
        string name=sessions.TryGetValue(key,out s)?PlainName(s):"session";
        string preview=SentPreview(text);
        PultSay(T("Odesílám do „{0}“…",name));SentToast("sending",T("Odesílám do „{0}“…",name),preview);
        int tries=0;
        Action check=null;
        check=delegate {
            SessionInfo now;
            bool taken=sessions.TryGetValue(key,out now) && (now.PromptStamp!=stampBefore || now.State=="working");
            if(taken) { PultSay((sentNote??T("Doručeno do „{0}“",name))+" ✓");SentToast("ok","✓ "+(sentNote??T("Doručeno do „{0}“ – Claude pracuje",name)),preview);return; }
            if(++tries>=patience) {
                PultSay(T("„{0}“ zadání zatím nepřevzala – mrkni do okna (Ukázat), jestli tam text nevisí neodeslaný.",name));
                SentToast("fail",T("⚠ „{0}“ zadání nepřevzala",name),T("Mrkni do okna (Ukázat), jestli tam text nevisí neodeslaný: {0}",preview));return;
            }
            After(250,check);
        };
        After(250,check);
    }

    // Krátká odpověď do terminálu session: přepnout, vepsat, Enter, zpátky do pultu.
    // Jednořádkový text se píše po znacích (schránka zůstane netknutá), delší nebo víceřádkový se vloží přes schránku
    // (Ctrl+Shift+V jako u Navázat) – psaný Enter uprostřed by zprávu odeslal napůl.
    void SendToSession(string key,string text,PultRow row,string sentNote=null,bool tabSearched=false,bool viaTerminal=false) {
        SessionInfo s;IntPtr host;
        // Běžný text jde bez okna (schránka zpráv session, PultQuiet.cs); terminál jen pro „/…“, „!…“ a když schránka nejde.
        if(!viaTerminal && !continuing && TrySendQuiet(key,text,row,sentNote)) return;
        if(continuing) { PultSay(T("Ještě dokončuji předchozí krok, zkus to za chvilku."));return; }
        if(!sessions.TryGetValue(key,out s)) { PultSay(T("Session už neběží – nic jsem nenapsala."));return; }
        // Čeká na volbu / povolení v terminálu: text by spadl do dialogu (třeba jako „ano“). Tam nikdy.
        if(s.State!="idle" && s.State!="working") { PultSay(T("„{0}“ čeká na volbu v terminálu – text by spadl do ní. Odpověz tam (Ukázat).",PlainName(s)));return; }
        // Pracuje: Claude Code text zařadí do fronty a vezme ho, až dokončí kolo (doručení se pak nedá hned potvrdit).
        bool queued=s.State=="working";
        if(!sessionHosts.TryGetValue(key,out host) || !IsWindow(host)) { PultSay(T("Nevím, ve kterém okně session běží – nic jsem nenapsala."));return; }
        pultServed[key]=DateTime.Now;
        long stampBefore=s.PromptStamp;
        string wrong=WrongTab(s,host);
        // Session je záložka ve sdíleném okně a vpředu je jiná (rozhodnutí 7. 12. 2026: dřív jen hláška „přepni a pošli znovu“).
        // Teď stejně jako Ukázat: okno dopředu, najít záložku (FindTab), a jakmile titulek sedí, odeslat. Nenajde-li ji, hláška.
        if(wrong!=null) {
            if(tabSearched) { PultSay(wrong);return; }
            PultSay(T("Hledám záložku „{0}“ a pak odešlu…",s.Title.Length>0?s.Title:s.Folder));
            FocusSession(key);
            int tries=0;Action wait=null;
            wait=delegate {
                SessionInfo now;
                if(!sessions.TryGetValue(key,out now)) return;
                if(WrongTab(now,host)==null) { SendToSession(key,text,row,sentNote,tabSearched:true,viaTerminal:true);return; }
                if(++tries>30 || GetForegroundWindow()!=host) { PultSay(wrong);return; }
                After(400,wait);
            };
            After(300,wait);
            return;
        }
        if(IsIconic(host)) ShowWindowAsync(host,9);
        VelinPlaceTerminal(host);   // ve velínu nejdřív na druhý monitor, ať nevyskočí přes pult (Velin.cs)
        // Allowed: the pult is in front and just got your Enter.
        SetForegroundWindow(host);
        continuing=true;
        IntPtr back=new WindowInteropHelper(pult).Handle;
        After(300,delegate {
            if(GetForegroundWindow()!=host) { continuing=false;PultSay(T("Okno session se nedostalo dopředu – nic jsem nenapsala."));return; }
            bool paste=text.Contains("\n") || text.Length>300;
            string saved=null;
            if(paste) {
                try { if(Clipboard.ContainsText()) saved=Clipboard.GetText();Clipboard.SetText(text); }
                catch(ExternalException) { continuing=false;PultSay(T("Schránka je zrovna obsazená – nic jsem nenapsala."));return; }
                PressPaste();
            } else TypeText(text);
            After(paste?700:250,delegate {
                bool sent=GetForegroundWindow()==host;
                if(sent) { PressEnter();if(row.Input!=null) row.Input.Clear();
                    // Příkaz Claude Code (/exit) hook zadání nespustí – tam se doručení poznat nedá.
                    if(text.StartsWith("/")) PultSay(sentNote??T("Odesláno do „{0}“.",PlainName(s)));
                    else if(queued) { string qn=T("Zařazeno do „{0}“ – vezme to, až dokončí, na čem pracuje",PlainName(s));
                        PultSay(qn+".");SentToast("ok","⏳ "+qn,SentPreview(text)); }
                    else ConfirmDelivery(key,stampBefore,sentNote,text); }
                else PultSay(T("Text je v okně session, jen ho tam odešli Enterem."));
                After(600,delegate {
                    continuing=false;
                    try { if(saved!=null) Clipboard.SetText(saved); } catch(ExternalException) {}
                    // Zpátky do pultu (klepnutí na neškodnou F24 se počítá jako náš vstup, takže Windows přepnutí dovolí).
                    if(PultOpen) { pultRefocus=true;Send(KeyEvent(0x87,0,0),KeyEvent(0x87,0,2));SetForegroundWindow(back);PultRefocus(null); }
                });
            });
        });
    }
}
