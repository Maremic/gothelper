using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using UIA=System.Windows.Automation;
using Forms=System.Windows.Forms;

// Ovládání plochy Claudem, D1–D3 („Desktop Bridge“).
// Claude ve WSL nevidí, jaká okna máš otevřená. Nástrojem mcp__gothelper__windows se může zeptat na seznam: název, program, poloha,
// monitor, co je vpředu. D3 má zvláštní nástroj pro prvky jednoho okna. Žádné klikání ani psaní.
// Výchozí stav = vypnuto. Zapíná se v nabídce Abyssy „Ovládání plochy Claudem“ (soubor ovladani.txt, řádek „rezim = cteni“).
// Každé čtení: krátká zpráva u Abyssy (viditelný indikátor) a řádek do ovladani-zaznam.tsv (čas, složka session, akce, počet);
// názvy oken se do záznamu NEpíšou (bývají v nich jména zákazníků a e-maily).
// Most: konektor zapíše okna-<id>.txt (řádek 1 = složka session), Abyssa odpoví okna-<id>.json.
// Identita okna pro další kroky = id (handle) + pid + program: až Claude bude chtít okno ovládat, ověří se, že je to pořád totéž okno.
//
// Krok 2 (D2, 9. 12. 2026): PŘEPNUTÍ DO OKNA. Nástroj mcp__gothelper__window_activate(id, pid, program) pošle žádost aktivace-<id>.txt
// (složka session, id, pid, program). Abyssa ověří, že režim je „plne“ a že okno pořád existuje a patří témuž programu (Windows
// čísla oken po zavření znovu rozdává – bez kontroly by Claude mohl přepnout do úplně jiného okna), a přenese ho dopředu.
// Bez karty souhlasu (uživatel 9. 12.: „půjčuju Abysse databázi, server i web, s plochou nemám problém“) – pojistkou je vypínač,
// záznam do ovladani-zaznam.tsv (bez titulků) a bublina u lišty. Výsledek zpět v aktivace-<id>.json
// (aktivovano / neexistuje / vypnuto / nepovedlo). Další kroky (klik, psaní – D4) půjdou stejnou cestou: režim plne,
// identita okna SameWindow, záznam AuditDesktop.
//
// Krok D4 (14. 12. 2026): KLIK A PSANÍ BEZ PŘEDÁVÁNÍ. Původně musel uživatel okno ručně „předat“ na 2 minuty a pak nesahat
// na myš – v praxi to nešlo (4 pokusy, předání skončilo v téže sekundě). Uživatel: „stačí bezpečnostní zkratka na přerušení, do té
// doby mi nevadí, co si vezme; i jen okno vpředu je nepraktické, klidně všechno“. Proto v režimu „plne“ smí Claude ovládat
// JAKÉKOLI okno, které si právě přečetl (mcp__gothelper__window_inspect vrátí jednorázový „snimek“), i když je vzadu a uživatel pracuje
// jinde – akce jdou přes UI Automation (vzorce Invoke/Value/Toggle), ne přes myš a klávesnici, takže mu nepřeberou kurzor.
// Pojistky: NOUZOVÁ ZKRATKA (výchozí Win+Alt+X, řádek „stop = …“ v ovladani.txt) přepne okamžitě na „jen číst“ a zastaví
// i rozběhnutou akci; dál vypínač v menu, záznam do ovladani-zaznam.tsv a bublina u Abyssy při každé akci.
partial class Abyssa {
    // Read = jen seznam oken. Inspect přidává UIA, Full navíc přepíná okna.
    enum DesktopMode { Off, Read, Full, Inspect }
    DesktopMode desktopMode=DesktopMode.Off;
    DateTime desktopModeStamp=DateTime.MinValue;
    string DesktopModePath { get { return Path.Combine(Path.GetDirectoryName(bridgeDir),"ovladani.txt"); } }
    string DesktopLogPath { get { return Path.Combine(Path.GetDirectoryName(bridgeDir),"ovladani-zaznam.tsv"); } }

    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int cmd);
    [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint attach,uint attachTo,bool on);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);

    // Read the mode file whenever it changed (so a hand edit in Notepad counts too). Anything but "cteni"/"plne" = off.
    void LoadDesktopMode() {
        try {
            if(!File.Exists(DesktopModePath)) { desktopMode=DesktopMode.Off;return; }
            DateTime stamp=File.GetLastWriteTimeUtc(DesktopModePath);
            if(stamp==desktopModeStamp) return;
            desktopModeStamp=stamp;
            var lines=File.ReadAllLines(DesktopModePath);
            var mode=ParseDesktopMode(lines);bool screen=ParseScreenFlag(lines);
            if(mode!=desktopMode || screen!=screenControl) { screenEpoch++;if(mode!=DesktopMode.Full || !screen) screenLease=null; }
            desktopMode=mode;screenControl=screen;
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    static DesktopMode ParseDesktopMode(string[] lines) {
        var mode=DesktopMode.Off;
        foreach(string line in lines) {
            string[] parts=line.Split(new[]{'='},2);
            if(parts.Length==2 && !line.TrimStart().StartsWith("#") && parts[0].Trim().ToLowerInvariant()=="rezim")
            {
                string value=parts[1].Trim().ToLowerInvariant();
                mode=value=="cteni"?DesktopMode.Read:value=="plne"?DesktopMode.Full:value=="prvky"?DesktopMode.Inspect:DesktopMode.Off;
            }
        }
        return mode;
    }
    void SetDesktopMode(DesktopMode mode) {
        StopControl(false);
        if(mode!=desktopMode) { screenEpoch++;screenLease=null; }
        desktopMode=mode;
        try {
            File.WriteAllLines(DesktopModePath,new[]{
                "# Ovládání plochy Claudem (Abyssa). rezim = vypnuto | cteni | prvky | plne",
                "# cteni = Claude smí jen přečíst seznam oken (názvy, programy, polohu). Nic neklikne ani nenapíše.",
                "# prvky = seznam oken a čtení struktury vybraného okna bez hodnot polí.",
                "# plne = Claude smí ovládat jakékoli okno (přepnout, kliknout, psát). Každá akce jde do ovladani-zaznam.tsv.",
                "# stop = nouzová zkratka: okamžitě přepne na „cteni“ (např. Win+Alt+X, Ctrl+Shift+F12).",
                "# obrazovka = ano: v režimu plne smí Claude navíc klikat a psát myší a klávesnicí podle snímku okna (ScreenControl.cs).",
                "rezim = "+ModeName(mode),
                "obrazovka = "+(screenControl?"ano":"ne"),
                // Ruční úpravu řádku „stop =“ zachovat (platí po restartu), nepřepsat ji zkratkou načtenou při startu.
                "stop = "+(StopLine()??StopHotkey)});
            desktopModeStamp=File.GetLastWriteTimeUtc(DesktopModePath);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        AuditDesktop("uzivatel","rezim",ModeName(mode));
        Say(mode==DesktopMode.Read?T("Claude teď smí číst seznam oken (nic neovládá)."):
            mode==DesktopMode.Inspect?T("Claude smí číst seznam oken a jejich prvky bez hodnot polí."):
            mode==DesktopMode.Full?T("Claude smí ovládat okna. {0} ho okamžitě zastaví.",StopHotkey):
            T("Ovládání plochy Claudem je vypnuté."));
    }
    static string ModeName(DesktopMode mode) { return mode==DesktopMode.Read?"cteni":mode==DesktopMode.Full?"plne":mode==DesktopMode.Inspect?"prvky":"vypnuto"; }

    Forms.ToolStripMenuItem desktopItem;   // dotazník na ni otevírá Nastavení (Dotaznik.cs)
    void CreateDesktopMenu(Forms.ContextMenuStrip menu) {
        var item=desktopItem=new Forms.ToolStripMenuItem("Ovládání plochy Claudem");
        var off=new Forms.ToolStripMenuItem("Vypnuto (výchozí)");
        var read=new Forms.ToolStripMenuItem("Jen číst seznam oken");
        var inspect=new Forms.ToolStripMenuItem("Číst seznam oken a prvky");
        inspect.Click+=delegate { SetDesktopMode(DesktopMode.Inspect); };
        var activate=new Forms.ToolStripMenuItem("Plné ovládání (přepínat, klikat, psát)");
        off.Click+=delegate { SetDesktopMode(DesktopMode.Off); };
        read.Click+=delegate { SetDesktopMode(DesktopMode.Read); };
        activate.Click+=delegate { SetDesktopMode(DesktopMode.Full); };
        item.DropDownItems.Add(off);item.DropDownItems.Add(read);item.DropDownItems.Add(inspect);item.DropDownItems.Add(activate);
        // Navíc k plnému ovládání: myš a klávesnice podle snímku okna, pro aplikace bez UI Automation (WhatsApp). ScreenControl.cs.
        var screen=new Forms.ToolStripMenuItem("  + i myší a klávesnicí podle snímku (aplikace bez prvků)");
        screen.Click+=delegate { LoadDesktopMode();SetScreenControl(!screenControl); };
        item.DropDownItems.Add(screen);
        item.DropDownItems.Add(new Forms.ToolStripSeparator());
        var stop=new Forms.ToolStripMenuItem("Nouzová zastávka");
        stop.Click+=delegate { LoadDesktopMode();StopControl(true); };
        item.DropDownItems.Add(stop);
        RegisterStopKey();
        item.DropDownItems.Add("Záznam, co Claude četl a dělal…",null,delegate {
            if(!File.Exists(DesktopLogPath)) { Say("Zatím žádný záznam – Claude nic nečetl.");return; }
            try { Process.Start("notepad.exe","\""+DesktopLogPath+"\""); } catch(System.ComponentModel.Win32Exception) {}
        });
        menu.Opening+=delegate { LoadDesktopMode();off.Checked=desktopMode==DesktopMode.Off;read.Checked=desktopMode==DesktopMode.Read;
            stop.Text=stopHotkeyOk?"Nouzová zastávka ("+stopHotkey+")":"Nouzová zastávka ("+stopHotkey+" – zkratka nejde, je obsazená)";
            stop.Enabled=desktopMode==DesktopMode.Full;
            screen.Enabled=desktopMode==DesktopMode.Full;screen.Checked=screenControl && desktopMode==DesktopMode.Full;
            inspect.Checked=desktopMode==DesktopMode.Inspect;activate.Checked=desktopMode==DesktopMode.Full; };
        menu.Items.Add(item);
    }

    // Called from PollBridge (once a second).
    void PollDesktopBridge() {
        PollControls();
        PollScreen();
        PollActivations();
        PollPins();
        PollInspections();
        string[] files=Directory.GetFiles(bridgeDir,"okna-*.txt");
        if(files.Length==0) return;
        LoadDesktopMode();
        foreach(string file in files) {
            string key=Path.GetFileNameWithoutExtension(file).Substring(5),folder="";
            try {
                if(new FileInfo(file).Length<=512) folder=File.ReadAllText(file).Trim();
                File.Delete(file);
            } catch(IOException) { continue; } catch(UnauthorizedAccessException) { continue; }
            var answer=new Dictionary<string,object>();
            if(desktopMode==DesktopMode.Off) {
                answer["rezim"]="vypnuto";
                AuditDesktop(folder,"okna","odmitnuto (vypnuto)");
            } else {
                var list=ListWindows(ownPid);
                answer["rezim"]=ModeName(desktopMode);answer["okna"]=list;
                AuditDesktop(folder,"okna",list.Count+" oken");
                string who="Claude"+(folder.Length>0?" ("+folder+")":"");
                if(witch.IsVisible) Say(who+" si přečetl seznam oken ("+list.Count+").");
                else tray.ShowBalloonTip(3000,Jmeno(1),who+" si přečetl seznam oken ("+list.Count+").",Forms.ToolTipIcon.Info);
            }
            WriteDesktopAnswer("okna-"+key+".json",answer);
        }
    }

    void WriteDesktopAnswer(string name,Dictionary<string,object> answer) {
        try {
            string path=Path.Combine(bridgeDir,name),temp=path+"."+ownPid+".tmp";
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(answer),new UTF8Encoding(false));
            if(File.Exists(path)) File.Delete(path);
            File.Move(temp,path);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    // D4 – poslední přečtené okno, které smí Claude ovládat. Vzniká při mcp__gothelper__window_inspect v režimu „plne“, ruší ho
    // nouzová zkratka, přepnutí režimu nebo čtení jiného okna. Žádné globální vstupy ani souřadnice.
    sealed class ControlLease {
        public IntPtr Window;
        public uint Pid;
        public string Program,Owner,Snapshot,Filter;
        public List<string> Targets;
    }
    volatile ControlLease controlLease;
    bool actionBusy;
    string actionFile;
    const int StopHotkeyId=0x5139;
    string stopHotkey="Win+Alt+X";
    bool stopHotkeyOk;
    string StopHotkey { get { return stopHotkey; } }

    // Platí, dokud je režim „plne“ a okno pořád existuje – bez ohledu na to, co je vpředu a co uživatel dělá myší.
    bool LeaseCurrent(ControlLease lease) {
        return lease!=null && bridgeEnabled && desktopMode==DesktopMode.Full && InspectionTarget(lease.Window,lease.Pid,lease.Program);
    }

    void StopControl(bool emergency) {
        controlLease=null;
        // Zastávka smí ovládání jen zeslabit: z „vypnuto“ nebo „cteni“ nic nepřepíná.
        // Rozběhnutou akci podle obrazovky zastavit hned; vypínač obrazovky se při zastávce vypne.
        if(emergency) { screenEpoch++;screenLease=null; }
        if(emergency && screenControl) { screenControl=false;AuditDesktop("uzivatel","obrazovka","vypnuto zastavkou"); }
        if(emergency && (desktopMode==DesktopMode.Full || desktopMode==DesktopMode.Inspect)) {
            AuditDesktop("uzivatel","nouzova zastavka",ModeName(desktopMode));
            SetDesktopMode(DesktopMode.Read);
            Say(T("Nouzová zastávka: Claude už nic neovládá (jen čte seznam oken)."));
        }
    }

    // Nouzová zkratka. Čte se z ovladani.txt („stop = Win+Alt+X“), registruje se jednou při startu (jako zkratka questů a pultu).
    string StopLine() {
        string value=null;
        try {
            if(File.Exists(DesktopModePath))
                foreach(string line in File.ReadAllLines(DesktopModePath)) {
                    string[] parts=line.Split(new[]{'='},2);
                    if(parts.Length==2 && !line.TrimStart().StartsWith("#") && parts[0].Trim().ToLowerInvariant()=="stop" && parts[1].Trim().Length>0)
                        value=parts[1].Trim();
                }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return value;
    }
    void RegisterStopKey() {
        stopHotkey=StopLine()??stopHotkey;
        uint modifiers,key;ParseHotkey(stopHotkey,out modifiers,out key);
        var handle=new System.Windows.Interop.WindowInteropHelper(witch).EnsureHandle();
        System.Windows.Interop.HwndSource.FromHwnd(handle).AddHook(StopKeyHook);
        stopHotkeyOk=key!=0 && (modifiers&0xF)!=0 && RegisterHotKey(handle,StopHotkeyId,modifiers,key);
        if(stopHotkeyOk) System.Windows.Application.Current.Exit+=delegate { UnregisterHotKey(handle,StopHotkeyId); };
    }
    IntPtr StopKeyHook(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled) {
        if(message==0x0312 && wParam.ToInt32()==StopHotkeyId) { handled=true;LoadDesktopMode();StopControl(true); }
        return IntPtr.Zero;
    }

    static string TargetIdentity(UIA.AutomationElement el) {
        var kind=el.Current.ControlType;
        bool named=kind==UIA.ControlType.Button || kind==UIA.ControlType.MenuItem || kind==UIA.ControlType.CheckBox ||
                   kind==UIA.ControlType.RadioButton || kind==UIA.ControlType.TabItem || kind==UIA.ControlType.Hyperlink;
        return string.Join(".",el.GetRuntimeId().Select(i=>i.ToString()))+"|"+kind.Id+
            "|"+el.Current.AutomationId+"|"+(named?el.Current.Name:"");
    }

    // Je prvek pole s heslem? Bez druhého parametru (ignoreDefaultValue=false) vrací UIA u prvku, který
    // vlastnost neuvádí, výchozí false. S true vracel „nepodporováno“ a běžná okna (terminál, Chrome,
    // Výstřižky) se kvůli tomu celá přeskočila: čtení prvků i akce hlásily nedostupné/blocked.
    // Skutečná pole s heslem (Win32 ES_PASSWORD, WPF PasswordBox, web input type=password) ho uvádějí.
    static bool IsSecret(UIA.AutomationElement el) {
        object secret=el.GetCurrentPropertyValue(UIA.AutomationElement.IsPasswordProperty);
        return !(secret is bool) || (bool)secret;
    }

    static bool ScrollSteps(string value,out int steps) {
        steps=1;
        string[] parts=value.Split(' ');
        if(parts[0]!="up" && parts[0]!="down") return false;
        return parts.Length==1 || parts.Length==2 && int.TryParse(parts[1],out steps) && steps>=1 && steps<=10;
    }

    // Pole „Název souboru“ v systémovém dialogu Uložit jako / Otevřít (Windows mu říkají pokaždé jinak).
    static bool IsFileName(UIA.AutomationElement el,IntPtr window) {
        if(el.Current.ControlType!=UIA.ControlType.ComboBox || ClassOf(window)!="#32770") return false;
        string id=el.Current.AutomationId;
        return id=="FileNameControlHost" || id=="1148";
    }
    // Obyčejný zápis (SetValue) by v tom poli nový název jen UKÁZAL: dialog ho nevezme a soubor uloží pod původním názvem
    // (ověřeno testem DialogCheck 27. 12. 2026). Proto jako člověk: označit celý text a nahradit ho – toho si dialog všimne.
    // Zprávy jdou přímo poli, bez myši a klávesnice; se stropem 2 s, ať zamrzlý program nezablokuje Abyssu.
    static bool ReplaceFileName(UIA.AutomationElement el,UIA.ValuePattern field,string value) {
        var inner=el.FindFirst(UIA.TreeScope.Descendants,new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.Edit));
        IntPtr h=inner==null?IntPtr.Zero:new IntPtr(inner.Current.NativeWindowHandle),done;
        if(h==IntPtr.Zero || SendTextTimeout(h,0x00B1,IntPtr.Zero,new IntPtr(-1),2,2000,out done)==IntPtr.Zero) return false;   // EM_SETSEL
        if(SendTextTimeout(h,0x00C2,new IntPtr(1),value,2,2000,out done)==IntPtr.Zero) return false;                         // EM_REPLACESEL
        return field.Current.Value==value;
    }
    [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW")] static extern IntPtr SendTextTimeout(IntPtr h,uint msg,IntPtr w,IntPtr l,uint flags,uint ms,out IntPtr result);
    [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW",CharSet=CharSet.Unicode)] static extern IntPtr SendTextTimeout(IntPtr h,uint msg,IntPtr w,string l,uint flags,uint ms,out IntPtr result);

    static string ApplyControl(UIA.AutomationElement el,IntPtr window,string op,string value,Func<bool> valid) {
        object pattern;
        if(IsSecret(el) || !el.Current.IsEnabled || el.Current.IsOffscreen) return "blocked";
        var kind=el.Current.ControlType;
        // Psát jde do pole Edit i do upravitelného ComboBoxu (hledání na YouTube/Googlu je v Chromiu role combobox).
        if(op=="type" && (kind==UIA.ControlType.Edit || kind==UIA.ControlType.ComboBox) && value.Length<=1000 && !value.Any(char.IsControl) &&
           el.TryGetCurrentPattern(UIA.ValuePattern.Pattern,out pattern)) {
            var edit=(UIA.ValuePattern)pattern;
            if(edit.Current.IsReadOnly || !valid()) return "blocked";
            if(IsFileName(el,window)) return ReplaceFileName(el,edit,value)?"ok":"unknown";
            edit.SetValue(value);return "ok";
        }
        // Posun: „down“ = jeden krok, „down 5“ = víc kroků najednou (quest:253: dlouhý seznam stál 10–11 volání po jednom).
        int steps;
        if(op=="scroll" && ScrollSteps(value,out steps) && el.TryGetCurrentPattern(UIA.ScrollPattern.Pattern,out pattern)) {
            var scroll=(UIA.ScrollPattern)pattern;
            if(!scroll.Current.VerticallyScrollable || !valid()) return "blocked";
            bool up=value.StartsWith("up");
            for(int i=0;i<steps;i++) {
                if(i>0) {
                    System.Threading.Thread.Sleep(40);   // okno musí krok stihnout provést, jinak by se kroky ztrácely
                    if(up?scroll.Current.VerticalScrollPercent<=0:scroll.Current.VerticalScrollPercent>=100) break;   // na kraji
                    if(!valid()) return "unknown";   // nouzová zastávka uprostřed: část posunu už proběhla
                }
                scroll.Scroll(UIA.ScrollAmount.NoAmount,up?UIA.ScrollAmount.SmallDecrement:UIA.ScrollAmount.SmallIncrement);
            }
            return "ok";
        }
        // Odeslat (Enter) do pole: hledání na webu nemívá tlačítko. Enter jde přes SendInput vždy do okna, které je
        // VPŘEDU – u okna v pozadí by skončil jinde (třeba v terminálu). Chromium navíc hlásí fokus prvku i v okně
        // v pozadí, takže kontrola fokusu nestačí. Proto: okno dopředu (plné ovládání to smí), fokus do prvku, ověřit
        // fokus i okno vpředu, a teprve pak jeden Enter. Nepovede-li se přepnout, nic se nepošle.
        if(op=="submit") {
            if((kind!=UIA.ControlType.Edit && kind!=UIA.ControlType.ComboBox) || !el.Current.IsKeyboardFocusable || !valid()) return "blocked";
            IntPtr before=GetForegroundWindow();   // okno, kde uživatel pracoval – po Enteru se mu vrátí (14. 12.: „ať se mi neztratí focus“)
            if(before!=window && !ActivateWindow(window)) return "blocked";
            el.SetFocus();
            System.Threading.Thread.Sleep(80);
            var focused=UIA.AutomationElement.FocusedElement;
            if(focused==null || !UIA.Automation.Compare(focused,el) || GetForegroundWindow()!=window || !valid()) return "blocked";
            PressEnter();
            if(before!=window && before!=IntPtr.Zero && IsWindow(before) && IsWindowEnabled(before)) {
                System.Threading.Thread.Sleep(150);   // Enter musí dojít do cílového okna dřív, než se popředí vrátí
                ActivateWindow(before);
            }
            return "ok";
        }
        if(op=="key") {
            if(value.Length==0 || (value!=el.Current.AcceleratorKey && value!=el.Current.AccessKey)) return "blocked";
        } else if(op!="click") return "unsupported";
        if(kind==UIA.ControlType.CheckBox && el.TryGetCurrentPattern(UIA.TogglePattern.Pattern,out pattern)) {
            if(!valid()) return "blocked";
            ((UIA.TogglePattern)pattern).Toggle();return "ok";
        }
        if((kind==UIA.ControlType.TabItem || kind==UIA.ControlType.RadioButton) &&
           el.TryGetCurrentPattern(UIA.SelectionItemPattern.Pattern,out pattern)) {
            if(!valid()) return "blocked";
            ((UIA.SelectionItemPattern)pattern).Select();return "ok";
        }
        if((kind==UIA.ControlType.Button || kind==UIA.ControlType.MenuItem || kind==UIA.ControlType.Hyperlink) &&
           el.TryGetCurrentPattern(UIA.InvokePattern.Pattern,out pattern)) {
            if(!valid()) return "blocked";
            ((UIA.InvokePattern)pattern).Invoke();return "ok";
        }
        return "unsupported";
    }

    void PollControls() {
        foreach(string file in Directory.GetFiles(bridgeDir,"akceui-*.txt")) {
            if(file==actionFile) continue;
            string[] lines;
            try {
                if((DateTime.UtcNow-File.GetLastWriteTimeUtc(file)).TotalSeconds>9) { File.Delete(file);continue; }
                lines=new FileInfo(file).Length<=8192?File.ReadAllLines(file):new string[0];
            } catch(IOException) { continue; } catch(UnauthorizedAccessException) { continue; }
            var lease=controlLease;
            int index;
            if(lines.Length!=5 || actionBusy || !LeaseCurrent(lease) || lease.Owner!=lines[0] ||
               lease.Snapshot!=lines[1] || !int.TryParse(lines[2],out index) || index<0 || index>=lease.Targets.Count) {
                FinishInspection(file,"-","blocked",null);continue;
            }
            lease.Snapshot=null;
            ExecuteControl(file,lease,index,lines[3],lines[4]);
        }
    }

    async void ExecuteControl(string file,ControlLease lease,int index,string op,string encoded) {
        actionBusy=true;actionFile=file;
        string result="unknown";
        Dictionary<string,object> data=null;
        try {
            // Okno drží otevřený dialog: UI Automation by na něj sáhla i tak, jenže člověk by v tu chvíli nemohl. Vrátit, který to je.
            if(!IsWindowEnabled(lease.Window)) { result="zamcene";data=await System.Threading.Tasks.Task.Run(() => LockInfo(lease.Window));return; }
            string target=lease.Targets[index];
            string value=Encoding.UTF8.GetString(Convert.FromBase64String(encoded.Substring(1)));
            if(!new[]{"click","type","key","scroll","submit"}.Contains(op)) throw new FormatException();
            AuditDesktop("-",op,"zahajeno");
            Say("Claude · "+lease.Program+" · "+op+" · "+stopHotkey+" zastaví");
            result=await System.Threading.Tasks.Task.Run(delegate {
                var elements=new List<UIA.AutomationElement>();
                if(InspectTree(lease.Window,lease.Pid,elements,null,lease.Filter)==null || index>=elements.Count) return "stale";
                var el=elements[index];
                if(TargetIdentity(el)!=target) return "stale";
                // Signál ovládání (ControlCue.cs): kde se akce děje a jestli smí uživatel dál klikat. Enter bere okno dopředu →
                // červená „nesahej“ a počkat, až chvíli nebude klikat/psát; jinak to nechat být (zaneprazdnen), fokus mu nebrat.
                bool hold=op=="submit";
                System.Windows.Rect spot=System.Windows.Rect.Empty;
                try { spot=el.Current.BoundingRectangle; } catch(Exception) {}
                ControlCue(lease.Window,spot,lease.Program,op,hold,hold?4.5:5);   // červená musí svítit celé čekání na klid
                if(hold && !UserQuiet()) return "zaneprazdnen";
                return ApplyControl(el,lease.Window,op,value,delegate {
                    if(TargetIdentity(el)!=target) return false;
                    return File.Exists(file) && (DateTime.UtcNow-File.GetLastWriteTimeUtc(file)).TotalSeconds<8 &&
                        ParseDesktopMode(File.ReadAllLines(DesktopModePath))==DesktopMode.Full &&
                        InspectionTarget(lease.Window,lease.Pid,lease.Program) && bridgeEnabled &&
                        controlLease==lease && lease.Window!=IntPtr.Zero && IsWindowEnabled(lease.Window);
                });
            });
        } catch(Exception) { result="unknown"; }
        finally {
            // Po Enteru už se nemusí nesahat: štítek přepnout zpět na tyrkysový.
            if(result=="ok" && op=="submit") ControlCue(lease.Window,System.Windows.Rect.Empty,lease.Program,op,false,3);
            actionBusy=false;actionFile=null;
            FinishInspection(file,"-",result,data);
        }
    }

    // D3: jediná probíhající prohlídka. UIA provider může přestat odpovídat, proto nikdy nečekat na vlákně WPF.
    DateTime nextInspectionCleanup=DateTime.MinValue;
    bool InspectionAllowed() {
        if(!bridgeEnabled) return false;
        LoadDesktopMode();
        if(desktopMode!=DesktopMode.Inspect && desktopMode!=DesktopMode.Full) return false;
        try {
            var mode=ParseDesktopMode(File.ReadAllLines(DesktopModePath));
            return mode==DesktopMode.Inspect || mode==DesktopMode.Full;
        } catch(IOException) { return false; } catch(UnauthorizedAccessException) { return false; }
    }

    bool InspectionTarget(IntPtr h,uint pid,string program) {
        string title;int cloaked;
        // Bez titulku jen dialog (hlášky ho někdy nemají); jiné okno bez titulku je pomocné.
        return SameWindow(h,pid,program,ownPid,out title) && (title.Length>0 || GetWindow(h,4)!=IntPtr.Zero) && IsWindowVisible(h) &&
            h!=GetShellWindow() && (DwmCloaked(h,14,out cloaked,4)!=0 || cloaked==0);
    }

    void FinishInspection(string file,string folder,string status,Dictionary<string,object> data) {
        if(!File.Exists(file)) return;
        if(data==null) data=new Dictionary<string,object>();
        data["vysledek"]=status;
        AuditDesktop(folder,Path.GetFileName(file).StartsWith("akceui-")?"akceui":"prvky",status);
        WriteDesktopAnswer(Path.GetFileNameWithoutExtension(file)+".json",data);
        try { File.Delete(file); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    void PollInspections() {
        // Konektor po převzetí odpověď maže. Po pádu klienta nenechávat snímek v mostě.
        if(DateTime.UtcNow>=nextInspectionCleanup) {
            nextInspectionCleanup=DateTime.UtcNow.AddSeconds(30);
            foreach(string old in Directory.GetFiles(bridgeDir,"prvky-*.json").Concat(Directory.GetFiles(bridgeDir,"akceui-*.json"))) {
                try { if((DateTime.UtcNow-File.GetLastWriteTimeUtc(old)).TotalSeconds>30) File.Delete(old); }
                catch(IOException) {} catch(UnauthorizedAccessException) {}
            }
        }
        foreach(string file in Directory.GetFiles(bridgeDir,"prvky-*.txt")) {
            string[] lines;
            try {
                if((DateTime.UtcNow-File.GetLastWriteTimeUtc(file)).TotalSeconds>9) { File.Delete(file);continue; }
                lines=new FileInfo(file).Length<=1024?File.ReadAllLines(file):new string[0];
            } catch(IOException) { continue; } catch(UnauthorizedAccessException) { continue; }
            if(file==inspectionFile) continue;
            string folder=lines.Length>0?lines[0]:"";
            if(!InspectionAllowed()) { FinishInspection(file,folder,"vypnuto",null);continue; }
            if(inspectionFile!=null) { FinishInspection(file,folder,"obsazeno",null);continue; }
            long handle;uint pid;
            if(lines.Length<4 || lines.Length>6 || !lines[1].StartsWith("0x") || !long.TryParse(lines[1].Substring(2),
               System.Globalization.NumberStyles.HexNumber,null,out handle) || handle<=0 ||
               (IntPtr.Size==4 && handle>int.MaxValue) || !uint.TryParse(lines[2],out pid) || pid==0 || pid>int.MaxValue) {
                FinishInspection(file,folder,"neexistuje",null);continue;
            }
            var h=new IntPtr(handle);
            string program=lines[3];
            if(!InspectionTarget(h,pid,program)) { FinishInspection(file,folder,"neexistuje",null);continue; }
            AuditDesktop(folder,"prvky","zahajeno");
            string notice="Claude čte prvky okna "+program+".";
            if(witch.IsVisible) Say(notice);
            else tray.ShowBalloonTip(2500,Jmeno(1),notice,Forms.ToolTipIcon.Info);
            BeginInspection(file,folder,h,pid,program,lines.Length>=5?lines[4]:"",lines.Length==6?DecodeFilter(lines[5]):null);
        }
    }

    string inspectionFile;
    // Filtr názvu z 6. řádku žádosti: "b" + base64 UTF-8, max 60 znaků. Vadný = bez filtru.
    static string DecodeFilter(string line) {
        try {
            if(line.Length<2 || line[0]!='b') return null;
            string text=Encoding.UTF8.GetString(Convert.FromBase64String(line.Substring(1))).Trim();
            return text.Length==0 || text.Length>60 || text.Any(char.IsControl)?null:text;
        } catch(FormatException) { return null; }
    }

    async void BeginInspection(string file,string folder,IntPtr h,uint pid,string program,string client,string filter) {
        inspectionFile=file;
        try {
            LoadDesktopMode();
            var ids=desktopMode==DesktopMode.Full && client.Length==32?new List<string>():null;
            var data=await System.Threading.Tasks.Task.Run(delegate {
                var tree=InspectTree(h,pid,null,ids,filter);
                if(tree!=null) AddLock(tree,h);
                return tree;
            });
            if(!File.Exists(file)) return;
            if(!InspectionAllowed()) FinishInspection(file,folder,"vypnuto",null);
            else if(!InspectionTarget(h,pid,program)) FinishInspection(file,folder,"neexistuje",null);
            else {
                if(data!=null && ids!=null && !actionBusy && desktopMode==DesktopMode.Full) {
                    var lease=new ControlLease {Window=h,Pid=pid,Program=program,Owner=client,Targets=ids,Filter=filter,Snapshot=Guid.NewGuid().ToString("N")};
                    controlLease=lease;
                    data["snimek"]=lease.Snapshot;
                }
                FinishInspection(file,folder,data==null?"nedostupne":"ok",data);
            }
        } catch(Exception) { FinishInspection(file,folder,"nedostupne",null); }
        finally { inspectionFile=null; }
    }

    // Kandidát na řádek výpisu. Zapíše se až ve chvíli, kdy je potřeba: sám se hodí (ovládací prvek, shoda s filtrem),
    // nebo je předkem zapsaného prvku. Díky tomu výpis vynechá prázdné obaly (Group/Pane bez akce) a „rodic“ je
    // nejbližší zapsaný předek. Rozhodnutí 14. 12. 2026: meze čtení webu (kompaktní výpis, filtr, lišta prohlížeče).
    sealed class InspectNode {
        public UIA.AutomationElement Element;
        public Dictionary<string,object> Data;
        public InspectNode Parent;
        public bool Wrapper,OnPath;
        public int Index=-1;
    }

    static bool NamedKind(UIA.ControlType kind) {
        return kind==UIA.ControlType.Button || kind==UIA.ControlType.MenuItem || kind==UIA.ControlType.CheckBox ||
               kind==UIA.ControlType.RadioButton || kind==UIA.ControlType.TabItem || kind==UIA.ControlType.Hyperlink;
    }

    // Projde strom okna a vrátí nejvýš 180 prvků. Stejnou funkcí (se stejným filtrem) akce znovu najde prvek podle indexu,
    // proto musí být pořadí stálé: kořen, pak cesta ke stránce (max WebBudget prvků), pak lišta prohlížeče (adresní
    // řádek, Zpět/Vpřed/Obnovit, max BarBudget), pak zbytek okna. Mimo obraz se nic nevypisuje ani neprochází
    // (kromě cesty ke stránce), protože na to akce stejně nesmí (ApplyControl odmítne IsOffscreen).
    // filter: jen ovládací prvky, jejichž název obsahuje text (Fold z Toolbox.cs – bez diakritiky), a jejich předci; lišta zůstává.
    // Index = pozice ve výpisu (0–179, souvisle); elements/ids se plní ve stejném pořadí (emit).
    static Dictionary<string,object> InspectTree(IntPtr h,uint pid,List<UIA.AutomationElement> elements=null,List<string> ids=null,string filter=null) {
        var clock=Stopwatch.StartNew();
        var root=UIA.AutomationElement.FromHandle(h);
        if(root==null || root.Current.ProcessId!=(int)pid) return null;
        var walker=UIA.TreeWalker.RawViewWalker;
        var nodes=new List<Dictionary<string,object>>();
        bool limited=false;
        int visited=0,matched=0;
        string wanted=string.IsNullOrEmpty(filter)?null:Fold(filter);
        const int Limit=180,WebBudget=130,BarBudget=30;
        // S filtrem se prochází víc (vypisují se jen shody), čas zůstává 4 s.
        int visits=wanted==null?800:2500;
        UIA.AutomationElement web=null,bar=null;
        try { BrowserParts(root,out web,out bar); } catch(Exception) { web=null;bar=null; }
        var webPath=PathFromRoot(root,web,walker);
        var barPath=PathFromRoot(root,bar,walker);
        // Rozpočet právě procházené oblasti (stránka / lišta); -1 = bez zvláštního rozpočtu.
        int regionStart=-1,regionBudget=0,webDepth=-1;
        bool inBar=false;
        Func<bool> full=delegate {
            return nodes.Count>=Limit || (regionStart>=0 && nodes.Count-regionStart>=regionBudget);
        };
        Func<InspectNode,bool> emit=null;
        emit=delegate(InspectNode n) {
            if(n.Index>=0) return true;
            var p=n.Parent;
            while(p!=null && p.Wrapper) p=p.Parent;
            if(p!=null && !emit(p)) return false;
            if(full()) { limited=true;return false; }
            n.Index=nodes.Count;
            n.Data["index"]=n.Index;
            n.Data["rodic"]=p==null?-1:p.Index;
            nodes.Add(n.Data);
            if(elements!=null) elements.Add(n.Element);
            if(ids!=null) ids.Add(TargetIdentity(n.Element));
            return true;
        };
        Action<UIA.AutomationElement,InspectNode,int> visit=null;
        visit=delegate(UIA.AutomationElement element,InspectNode parent,int depth) {
            if(full() || visited>=visits || clock.ElapsedMilliseconds>=4000) { limited=true;return; }
            visited++;
            if(element.Current.ProcessId!=(int)pid) return;
            // Pole s heslem: nezjišťovat název ani procházet potomky.
            if(IsSecret(element)) return;
            var kind=element.Current.ControlType;
            // Text (popisek bez akce) se nevypisuje – obsah textu Claude stejně nedostane a jen by zabíral místo.
            if(kind==null || kind==UIA.ControlType.Text) return;
            // Řádek souboru (Průzkumník, „Uložit jako“): jeho název, datum… se hlásí jako přepisovatelná pole bez popisku. Zápis
            // do nich by přejmenoval soubor, a Claude by si je spletl s polem „Název souboru“ – nevypisovat.
            if(kind==UIA.ControlType.Edit && (element.Current.AutomationId??"").StartsWith("System.")) return;
            bool isRoot=parent==null;
            bool onPath=isRoot || (parent.OnPath && (InPath(webPath,element) || InPath(barPath,element)));
            bool offscreen=element.Current.IsOffscreen;
            bool editable=kind==UIA.ControlType.Edit || kind==UIA.ControlType.ComboBox;
            bool scrollable=false;
            object scrolling;
            if(!editable && element.TryGetCurrentPattern(UIA.ScrollPattern.Pattern,out scrolling) &&
               ((UIA.ScrollPattern)scrolling).Current.VerticallyScrollable) scrollable=true;
            bool wrapper=!isRoot && !scrollable &&
                (kind==UIA.ControlType.Group || kind==UIA.ControlType.Pane || kind==UIA.ControlType.Custom ||
                 kind==UIA.ControlType.Image);   // obrázek: název nečteme, bez něj nic neříká (YouTube: ikona v každém tlačítku)
            if(offscreen && !onPath) {
                // Obal nulové velikosti mívá viditelné potomky (Chromium), jinak větev mimo obraz přeskočit celou.
                var r=element.Current.BoundingRectangle;
                if(!wrapper || !(r.IsEmpty || r.Width<1 || r.Height<1)) return;
            }
            var data=new Dictionary<string,object> {
                {"typ",kind.ProgrammaticName.Replace("ControlType.","")},
                {"povoleno",element.Current.IsEnabled},{"mimoObraz",offscreen}
            };
            if(scrollable) data["svislyPosun"]=true;
            // Popisky vstupů nečteme, ale pole s názvem souboru v systémovém dialogu se poznat musí (uložit / otevřít).
            if(IsFileName(element,h)) data["pole"]="nazev-souboru";
            string label=null;
            // Nečíst ValuePattern, TextPattern, volný text, popisky vstupů ani titulky – název jen u ovládacích prvků.
            if(NamedKind(kind)) {
                label=element.Current.Name??"";
                if(label.Length>96) label=label.Substring(0,char.IsHighSurrogate(label[95])?95:96);
                data["nazev"]=label;
                string shortcut=element.Current.AcceleratorKey;
                if(string.IsNullOrEmpty(shortcut)) shortcut=element.Current.AccessKey;
                if(!string.IsNullOrEmpty(shortcut) && shortcut.Length<=60) data["zkratka"]=shortcut;
            }
            // Tlačítko bez názvu a zkratky (ikony rozšíření v liště) Claude nerozliší – vypisuje se jen jako předek.
            if(label!=null && label.Trim().Length==0 && !data.ContainsKey("zkratka") && !scrollable) wrapper=true;
            var node=new InspectNode {Element=element,Data=data,Parent=parent,Wrapper=wrapper,OnPath=onPath};
            // Oblast stránky / lišty začíná tímto prvkem; po návratu se obnoví předchozí.
            int savedStart=regionStart,savedBudget=regionBudget,savedWebDepth=webDepth;
            bool savedBar=inBar;
            if(onPath && web!=null && UIA.Automation.Compare(element,web)) { regionStart=nodes.Count;regionBudget=WebBudget;webDepth=depth; }
            else if(onPath && bar!=null && UIA.Automation.Compare(element,bar)) { regionStart=nodes.Count;regionBudget=BarBudget;inBar=true; }
            try {
                bool wantedHere;
                if(wanted==null) wantedHere=!wrapper;
                else {
                    bool hit=label!=null && label.Length>0 && Fold(label).Contains(wanted);
                    if(hit) matched++;
                    wantedHere=isRoot || hit || editable || (inBar && !wrapper);   // pole Edit vždy (popisky vstupů nečteme, hledání by je nenašlo)
                }
                if(wantedHere && !emit(node)) return;
                if(editable) return;
                // Hloubka 12 od okna; uvnitř stránky od jejího začátku (odkazy bývají o 10–15 úrovní níž).
                if(depth>=(webDepth>=0?webDepth+16:12)) { limited=true;return; }
                // Na cestě: nejdřív potomek ke stránce, pak k liště, ostatní potom (a ty už podruhé ne).
                UIA.AutomationElement first=null,second=null;
                if(onPath) {
                    first=NextOnPath(webPath,element,isRoot);
                    second=NextOnPath(barPath,element,isRoot);
                    if(first!=null && second!=null && UIA.Automation.Compare(first,second)) second=null;
                }
                if(first!=null) visit(first,node,depth+1);
                if(second!=null) visit(second,node,depth+1);
                var child=walker.GetFirstChild(element);
                while(child!=null) {
                    if(full() || visited>=visits || clock.ElapsedMilliseconds>=4000) { limited=true;break; }
                    bool done=(first!=null && UIA.Automation.Compare(child,first)) || (second!=null && UIA.Automation.Compare(child,second));
                    if(!done) visit(child,node,depth+1);
                    child=walker.GetNextSibling(child);
                }
            } finally { regionStart=savedStart;regionBudget=savedBudget;webDepth=savedWebDepth;inBar=savedBar; }
        };
        visit(root,null,0);
        if(nodes.Count==0) return null;
        var result=new Dictionary<string,object> { {"prvky",nodes},{"omezeno",limited} };
        if(wanted!=null) result["shody"]=matched;
        return result;
    }

    // Cesta od kořene k prvku (bez kořene, včetně prvku); null = prvek není nebo není pod kořenem.
    static List<UIA.AutomationElement> PathFromRoot(UIA.AutomationElement root,UIA.AutomationElement target,UIA.TreeWalker walker) {
        if(target==null) return null;
        var path=new List<UIA.AutomationElement>();
        for(var e=target;e!=null;e=walker.GetParent(e)) {
            if(UIA.Automation.Compare(e,root)) return path.Count==0?null:path;
            path.Insert(0,e);
            if(path.Count>64) return null;
        }
        return null;
    }

    static bool InPath(List<UIA.AutomationElement> path,UIA.AutomationElement element) {
        return path!=null && path.Any(e => UIA.Automation.Compare(e,element));
    }

    static UIA.AutomationElement NextOnPath(List<UIA.AutomationElement> path,UIA.AutomationElement element,bool isRoot) {
        if(path==null) return null;
        if(isRoot) return path[0];
        int i=path.FindIndex(e => UIA.Automation.Compare(e,element));
        return i>=0 && i+1<path.Count?path[i+1]:null;
    }

    // Okno Chromia (Chrome, Brave, Edge, Slack): web = viditelná stránka (Document s obsahem a největší plochou),
    // bar = lišta s adresním řádkem (ToolBar nad stránkou, který obsahuje pole Edit). Jiná okna = obojí null.
    // Jedno hledání pro obojí – projít celý strom webu je drahé.
    static void BrowserParts(UIA.AutomationElement root,out UIA.AutomationElement web,out UIA.AutomationElement bar) {
        web=null;bar=null;
        if(!(root.Current.ClassName??"").StartsWith("Chrome_WidgetWin")) return;
        var found=root.FindAll(UIA.TreeScope.Descendants,new UIA.OrCondition(
            new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.Document),
            new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.ToolBar)));
        double area=0;
        var bars=new List<UIA.AutomationElement>();
        foreach(UIA.AutomationElement d in found) {
            if(d.Current.IsOffscreen) continue;
            var r=d.Current.BoundingRectangle;
            if(r.IsEmpty || double.IsInfinity(r.Width)) continue;
            if(d.Current.ControlType==UIA.ControlType.ToolBar) { bars.Add(d);continue; }
            if(UIA.TreeWalker.RawViewWalker.GetFirstChild(d)==null) continue;
            double a=r.Width*r.Height;
            if(a>area) { area=a;web=d; }
        }
        double top=web==null?double.MaxValue:web.Current.BoundingRectangle.Top;
        var edit=new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.Edit);
        foreach(var t in bars)
            if(t.Current.BoundingRectangle.Bottom<=top+1 && t.FindFirst(UIA.TreeScope.Descendants,edit)!=null) { bar=t;break; }
    }

    // ---- Krok 2: přepnutí do okna ----
    // Request lines: session folder, id (0x…), pid, program. Answer {"vysledek": aktivovano / neexistuje / vypnuto / nepovedlo}.
    void PollActivations() {
        foreach(string file in Directory.GetFiles(bridgeDir,"aktivace-*.txt")) {
            string key=Path.GetFileNameWithoutExtension(file).Substring(9);
            string[] lines;
            try {
                lines=new FileInfo(file).Length<=1024?File.ReadAllLines(file):new string[0];
                File.Delete(file);
            } catch(IOException) { continue; } catch(UnauthorizedAccessException) { continue; }
            AnswerActivation(key,lines);
        }
    }

    async void AnswerActivation(string key,string[] lines) {
        var result=new Dictionary<string,object>();
        try { result["vysledek"]=await ActivateRequest(lines,result); }
        catch(Exception ex) { AuditDesktop("-","aktivace","chyba "+ex.GetType().Name);result["vysledek"]="nepovedlo"; }
        WriteDesktopAnswer("aktivace-"+key+".json",result);
    }

    // Přepnutí bere uživateli popředí: nejdřív červený signál u cílového okna (ControlCue.cs) a počkat, až chvíli nebude
    // klikat ani psát (max 3,5 s, konektor čeká 8 s). Pracuje-li pořád, okno se nepřepne („zaneprazdnen“).
    async System.Threading.Tasks.Task<string> ActivateRequest(string[] lines,Dictionary<string,object> data) {
        uint pid;long handle;string title;
        string folder=lines.Length>0?lines[0].Trim():"";
        LoadDesktopMode();
        if(lines.Length<4 || !uint.TryParse(lines[2].Trim(),out pid) || !lines[1].Trim().StartsWith("0x") ||
           !long.TryParse(lines[1].Trim().Substring(2),System.Globalization.NumberStyles.HexNumber,null,out handle)) {
            AuditDesktop(folder,"aktivace","vadna zadost");return "neexistuje";
        }
        string program=lines[3].Trim();
        if(actionBusy || desktopMode!=DesktopMode.Full) { AuditDesktop(folder,"aktivace",program+" odmitnuto ("+ModeName(desktopMode)+")");return "vypnuto"; }
        if(!SameWindow(new IntPtr(handle),pid,program,ownPid,out title)) { AuditDesktop(folder,"aktivace",program+" okno neexistuje / nesedi");return "neexistuje"; }
        if(!IsWindowEnabled(new IntPtr(handle))) { await System.Threading.Tasks.Task.Run(() => AddLock(data,new IntPtr(handle)));AuditDesktop(folder,"aktivace",program+" drzi dialog");return "zamcene"; }
        if(GetForegroundWindow()!=new IntPtr(handle)) {
            ControlCue(new IntPtr(handle),System.Windows.Rect.Empty,program,"aktivace",true,4);
            if(!await UserQuietAsync()) { AuditDesktop(folder,"aktivace",program+" uzivatel pracuje");return "zaneprazdnen"; }
            // Během čekání se mohl změnit režim (nouzová zkratka) nebo okno zavřít.
            LoadDesktopMode();
            if(actionBusy || desktopMode!=DesktopMode.Full) { AuditDesktop(folder,"aktivace",program+" odmitnuto ("+ModeName(desktopMode)+")");return "vypnuto"; }
            if(!SameWindow(new IntPtr(handle),pid,program,ownPid,out title)) { AuditDesktop(folder,"aktivace",program+" okno neexistuje / nesedi");return "neexistuje"; }
        }
        string result=ActivateWindow(new IntPtr(handle))?"aktivovano":"nepovedlo";
        ControlCue(new IntPtr(handle),System.Windows.Rect.Empty,program,"aktivace",false,3);
        AuditDesktop(folder,"aktivace",program+" "+result);
        // Viditelná stopa jako u čtení: Uživatel vidí, kdo mu přepnul okno (bez titulku, jen program).
        string who="Claude"+(folder.Length>0?" ("+folder+")":"");
        if(result=="aktivovano") {
            if(witch.IsVisible) Say(who+" přepnul do okna "+program+".");
            else tray.ShowBalloonTip(2000,Jmeno(1),who+" přepnul do okna "+program+".",Forms.ToolTipIcon.Info);
        }
        return result;
    }

    // ---- Připnutí okna nad práci (mcp__gothelper__pin, 14. 12. 2026) ----
    // Proč: Uživatel chtěl „připnutou hudbu nad prací v Abysse“. Claude neměl nástroj, a tak okno dal navrch sám přes PowerShell
    // (SetWindowPos). Okno sice bylo nahoře, ale Abyssa o něm nevěděla: žádná mlha, nešlo vrátit z menu „Připnutá okna“,
    // mcp__gothelper__status hlásil 0 připnutých a obešel se vypínač i záznam. Teď Claude požádá Abyssu a ta použije své vlastní připnutí
    // (PinWindow), stejně jako ruční „Připnout moje otevřené okno…“ nebo „YouTube nad prací → Otevřít v Brave se Shields“.
    // Request lines: session folder, akce (okno / odepnout / youtube), then id, pid, program – or for youtube the link/search text.
    // Answer {"vysledek": pripnuto / odepnuto / neni-pripnuto / neexistuje / vypnuto / nepovedlo / bez-brave, "id", "pid", "program"}.
    // Same rules as switching windows: only in "Plné ovládání", the window must still be the one Claude saw, everything logged.
    void PollPins() {
        foreach(string file in Directory.GetFiles(bridgeDir,"pripnuti-*.txt")) {
            string key=Path.GetFileNameWithoutExtension(file).Substring(9);
            string[] lines;
            try {
                lines=new FileInfo(file).Length<=2048?File.ReadAllLines(file):new string[0];
                File.Delete(file);
            } catch(IOException) { continue; } catch(UnauthorizedAccessException) { continue; }
            PinRequest(key,lines);
        }
    }

    async void PinRequest(string key,string[] lines) {
        var result=new Dictionary<string,object>();
        string folder=lines.Length>0?lines[0].Trim():"",action=lines.Length>1?lines[1].Trim():"";
        string who="Claude"+(folder.Length>0?" ("+folder+")":"");
        LoadDesktopMode();
        try {
            if(actionBusy || desktopMode!=DesktopMode.Full) {
                AuditDesktop(folder,"pripnuti",action+" odmitnuto ("+ModeName(desktopMode)+")");result["vysledek"]="vypnuto";return;
            }
            if(action=="youtube") {
                string brave=BravePath();
                if(brave==null) { AuditDesktop(folder,"pripnuti","youtube bez brave");result["vysledek"]="bez-brave";return; }
                IntPtr pinned=await LaunchPinnedBrave(brave,YouTubeUrl(lines.Length>2?lines[2]:""),false);
                result["vysledek"]=pinned!=IntPtr.Zero?"pripnuto":"nepovedlo";
                if(pinned!=IntPtr.Zero) { result["id"]="0x"+pinned.ToInt64().ToString("X");result["pid"]=Owner(pinned);result["program"]="brave"; }
                AuditDesktop(folder,"pripnuti","youtube "+result["vysledek"]);
                if(pinned!=IntPtr.Zero) Tell(who+" připnul YouTube v Brave nad práci.");
                return;
            }
            uint pid;long handle;string title;
            if((action!="okno" && action!="odepnout") || lines.Length<5 || !uint.TryParse(lines[3].Trim(),out pid) || !lines[2].Trim().StartsWith("0x") ||
               !long.TryParse(lines[2].Trim().Substring(2),System.Globalization.NumberStyles.HexNumber,null,out handle)) {
                AuditDesktop(folder,"pripnuti","vadna zadost");result["vysledek"]="neexistuje";return;
            }
            string program=lines[4].Trim();var h=new IntPtr(handle);
            // Dialog nepřipínat: patří ke svému oknu a za chvíli zmizí.
            if(!SameWindow(h,pid,program,ownPid,out title) || GetWindow(h,4)!=IntPtr.Zero) { AuditDesktop(folder,"pripnuti",program+" okno neexistuje / nesedi");result["vysledek"]="neexistuje";return; }
            if(action=="odepnout") {
                bool was=IsPin(h);Unpin(h);
                result["vysledek"]=was?"odepnuto":"neni-pripnuto";
            } else {
                if(!IsPin(h)) PinWindow(h);
                result["vysledek"]=IsPin(h)?"pripnuto":"nepovedlo";
            }
            AuditDesktop(folder,"pripnuti",program+" "+result["vysledek"]);
            if((string)result["vysledek"]=="pripnuto") { Tell(who+" připnul okno "+program+" nad práci.");ControlCue(h,System.Windows.Rect.Empty,program,"pin",false,3); }
            if((string)result["vysledek"]=="odepnuto") Tell(who+" vrátil připnuté okno "+program+".");
        } catch(Exception ex) {
            AuditDesktop(folder,"pripnuti","chyba "+ex.GetType().Name);result["vysledek"]="nepovedlo";
        } finally { WriteDesktopAnswer("pripnuti-"+key+".json",result); }
    }
    // Visible trace like after switching windows: The user sees who moved his windows (program only, no title).
    void Tell(string text) {
        if(witch.IsVisible) Say(text);
        else tray.ShowBalloonTip(2000,Jmeno(1),text,Forms.ToolTipIcon.Info);
    }

    // Is this still the window Claude saw in the list? Same handle, alive, a normal top-level window, same process id
    // and the same program name. A closed window's number can be given to a new, unrelated window – pid + program catch that.
    static bool SameWindow(IntPtr h,uint pid,string program,uint skipPid,out string title) {
        title="";
        if(h==IntPtr.Zero || !IsWindow(h) || pid==skipPid || Owner(h)!=pid || (GetWindow(h,4)!=IntPtr.Zero && !IsDialog(h))) return false;
        string name=ProgramName(pid);
        if(name.Length==0 || !string.Equals(name,program,StringComparison.OrdinalIgnoreCase)) return false;
        var text=new StringBuilder(512);GetWindowText(h,text,text.Capacity);title=text.ToString();
        return true;
    }

    static string ProgramName(uint pid) {
        try { using(var p=Process.GetProcessById((int)pid)) return p.ProcessName; } catch(ArgumentException) { return ""; } catch(InvalidOperationException) { return ""; }
    }
    static string WindowId(IntPtr h) { return "0x"+h.ToInt64().ToString("X"); }
    static string ClassOf(IntPtr h) { var cls=new StringBuilder(128);GetClassName(h,cls,cls.Capacity);return cls.ToString(); }
    static bool Cloaked(IntPtr h) { int cloaked;return DwmCloaked(h,14,out cloaked,4)==0 && cloaked!=0; }

    // ---- Dialogy („Uložit jako“, „Otevřít“, hlášky; quest:255, 27. 12. 2026) ----
    // Proč: dialog patří jinému oknu (má „vlastníka“) a taková okna jsme dřív ze seznamu vynechávali jako pomocná. Claude tak
    // po kliku na „Stáhnout“ dialog vůbec neviděl a psal do okna, které dialog mezitím zamkl.
    // Dialog = okno s vlastníkem, které má systémovou třídu dialogu (#32770), nebo jeho vlastníka Windows zamkl (nereaguje na
    // myš ani klávesnici, dokud se dialog nezavře). Ostatní okna s vlastníkem (palety, bubliny) zůstávají skrytá.
    // Dialog může běžet v jiném programu než jeho okno (Chrome, WhatsApp) – proto se jde přes vlastníka, ne přes pid.
    static bool IsDialog(IntPtr h) {
        IntPtr owner=GetWindow(h,4);
        return owner!=IntPtr.Zero && (ClassOf(h)=="#32770" || !IsWindowEnabled(owner));
    }
    // Který dialog okno zamyká? Nula = okno zamčené není, nebo se dialog nenašel (zamčené zůstává, viz LockInfo).
    // Pořadí jistoty: systémový dialog → okno s titulkem → okno bez titulku → samostatné okno téhož programu.
    // sure = opravdu dialog (systémová třída, nebo je právě vpředu). Jinak je to jen odhad: Windows okno zamknou o chvíli dřív, než se
    // dialog ukáže, a do té doby se dá splést s bublinou stahování nebo s druhým oknem prohlížeče (zkouška v Brave 28. 12. 2026).
    static IntPtr BlockingDialog(IntPtr window) { bool unused;return BlockingDialog(window,out unused); }
    static IntPtr BlockingDialog(IntPtr window,out bool sure) {
        sure=false;
        if(IsWindowEnabled(window)) return IntPtr.Zero;
        uint unused,thread=GetWindowThreadProcessId(window,out unused);
        IntPtr system=IntPtr.Zero,named=IntPtr.Zero,plain=IntPtr.Zero,sibling=IntPtr.Zero;
        string ownClass=ClassOf(window);
        EnumWindows(delegate(IntPtr h,IntPtr x) {
            if(h==window || !IsWindowVisible(h) || !IsWindowEnabled(h) || Cloaked(h)) return true;
            bool titled=GetWindowText(h,new StringBuilder(8),8)>0;
            bool ours=false;
            IntPtr owner=GetWindow(h,4);
            for(int i=0;i<16 && owner!=IntPtr.Zero && !ours;i++) { ours=owner==window;owner=GetWindow(owner,4); }   // i dialog nad dialogem
            if(ours) {
                if(ClassOf(h)=="#32770") { system=h;return false; }
                if(titled) { if(named==IntPtr.Zero) named=h;return true; }
                // Bez titulku: vynechat bubliny, stíny a rozbalené seznamy (NOACTIVATE, TOOLWINDOW, TRANSPARENT).
                if(plain==IntPtr.Zero && (ReadStyle(h,-20)&0x080000A0)==0) plain=h;
            } else if(titled && sibling==IntPtr.Zero && GetWindowThreadProcessId(h,out unused)==thread && ClassOf(h)!=ownClass) sibling=h;
            // ^ dialog bez vlastníka (WPF). Okno stejné třídy je jen další okno téhož programu (druhé okno prohlížeče), ne dialog.
            return true;
        },IntPtr.Zero);
        IntPtr found=system!=IntPtr.Zero?system:named!=IntPtr.Zero?named:plain!=IntPtr.Zero?plain:sibling;
        sure=found!=IntPtr.Zero && (found==system || found==GetForegroundWindow());
        return found;
    }
    // Pro odpověď Claudovi: kdo okno drží, rovnou s údaji, kterými dialog vyfotí nebo přečte. Prázdné = zamčené, dialog neznámý.
    static Dictionary<string,object> LockInfo(IntPtr window) {
        var data=new Dictionary<string,object>();
        AddLock(data,window);
        return data;
    }
    // Umí čekat až 1,5 s, proto ji volat mimo vlákno, které kreslí Abyssu (Task.Run).
    static void AddLock(Dictionary<string,object> data,IntPtr window) {
        if(IsWindowEnabled(window)) return;
        var info=new Dictionary<string,object>();
        // Dialog se může teprve otevírat: chvíli počkat, až bude jistý, ať Claude nedostane jiné okno. Po 1,5 s platí nejlepší odhad.
        bool sure;
        IntPtr dialog=BlockingDialog(window,out sure);
        for(var clock=Stopwatch.StartNew();!sure && clock.ElapsedMilliseconds<1500;) {
            System.Threading.Thread.Sleep(50);
            if(IsWindowEnabled(window)) return;   // mezitím se zavřel, okno je volné
            dialog=BlockingDialog(window,out sure);
        }
        if(dialog!=IntPtr.Zero) {
            uint pid=Owner(dialog);
            var title=new StringBuilder(512);GetWindowText(dialog,title,title.Capacity);
            string label=title.ToString();
            info["id"]=WindowId(dialog);info["pid"]=pid;info["program"]=ProgramName(pid);
            info["titulek"]=label.Length>200?label.Substring(0,200)+"…":label;
        }
        data["dialog"]=info;
    }

    // Bring the window to the front. Windows lets a program do that only in some cases ("foreground lock": so that
    // a background program cannot steal your typing). Abyssa runs in the background, so we briefly join our input queue
    // to the window in front (AttachThreadInput, the standard way around the lock), then let go again.
    static bool ActivateWindow(IntPtr h) {
        if(IsIconic(h)) ShowWindow(h,9);   // SW_RESTORE, jen u minimalizovaného – maximalizované okno nechá velké
        IntPtr front=GetForegroundWindow();
        uint unused,me=GetCurrentThreadId(),frontThread=front==IntPtr.Zero?0:GetWindowThreadProcessId(front,out unused);
        bool attached=frontThread!=0 && frontThread!=me && AttachThreadInput(me,frontThread,true);
        try { BringWindowToTop(h);SetForegroundWindow(h); }
        finally { if(attached) AttachThreadInput(me,frontThread,false); }
        return GetForegroundWindow()==h;
    }

    // Top-level windows you could switch to (as in Alt+Tab): visible, not on another virtual desktop, with a title,
    // not owned by another window (except dialogs, see IsDialog), not the taskbar/desktop, not Abyssa's own.
    // Front to back (EnumWindows = Z order).
    static List<Dictionary<string,object>> ListWindows(uint skipPid) {
        var list=new List<Dictionary<string,object>>();
        var names=new Dictionary<uint,string>();
        IntPtr front=GetForegroundWindow();
        var screens=Forms.Screen.AllScreens;
        EnumWindows(delegate(IntPtr h,IntPtr unused) {
            uint pid=Owner(h);
            if(pid==skipPid || !IsWindowVisible(h) || h==GetShellWindow()) return true;
            IntPtr parent=GetWindow(h,4);
            if(parent!=IntPtr.Zero && !IsDialog(h)) return true;
            if(Cloaked(h)) return true;
            var title=new StringBuilder(512);GetWindowText(h,title,title.Capacity);
            // Bez titulku jen dialog, který právě drží své okno (třeba uvítací okno prohlížeče).
            if(title.Length==0 && (parent==IntPtr.Zero || BlockingDialog(parent)!=h)) return true;
            string className=ClassOf(h);
            if(className=="Shell_TrayWnd" || className=="Shell_SecondaryTrayWnd" || className=="WorkerW" || className=="Progman") return true;
            string program;
            if(!names.TryGetValue(pid,out program)) {
                program=ProgramName(pid);
                names[pid]=program;
            }
            Bounds b;
            if(DwmGetWindowAttribute(h,9,out b,Marshal.SizeOf(typeof(Bounds)))!=0) GetWindowRect(h,out b);
            bool minimized=IsIconic(h);
            if(!minimized && (b.Right-b.Left<=0 || b.Bottom-b.Top<=0)) return true; // a zero-size helper window, nothing you can see
            string label=title.ToString();
            var entry=new Dictionary<string,object>();
            entry["id"]=WindowId(h);
            entry["pid"]=pid;
            entry["program"]=program;
            entry["titulek"]=label.Length>200?label.Substring(0,200)+"…":label;
            entry["trida"]=className;
            entry["vpredu"]=h==front;
            entry["minimalizovane"]=minimized; // poloha je pak ta, kterou Windows dává minimalizovaným (mimo obraz)
            entry["x"]=b.Left;entry["y"]=b.Top;entry["sirka"]=b.Right-b.Left;entry["vyska"]=b.Bottom-b.Top;
            entry["monitor"]=Array.IndexOf(screens,Forms.Screen.FromHandle(h))+1;
            if(parent!=IntPtr.Zero) entry["dialog_okna"]=WindowId(parent);   // tohle je dialog a patří k tomuhle oknu
            if(!IsWindowEnabled(h)) {
                IntPtr dialog=BlockingDialog(h);
                entry["zamceno_dialogem"]=dialog==IntPtr.Zero?"neznamy":WindowId(dialog);
            }
            list.Add(entry);
            return true;
        },IntPtr.Zero);
        return list;
    }

    // Audit without window titles: time, session folder, action, result. Kept to roughly the last 2000 lines.
    void AuditDesktop(string folder,string action,string result) {
        try {
            string line=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"\t"+(folder.Length>0?folder.Replace('\t',' '):"-")+"\t"+action+"\t"+result;
            File.AppendAllLines(DesktopLogPath,new[]{line});
            if(new FileInfo(DesktopLogPath).Length>200000) {
                var lines=File.ReadAllLines(DesktopLogPath);
                File.WriteAllLines(DesktopLogPath,lines.Skip(Math.Max(0,lines.Length-2000)));
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
}
