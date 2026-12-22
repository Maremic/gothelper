using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

// Nová okna Clauda se rozprostřou, ne přes sebe (uživatel 4. 12. 2026: „při otevírání nových session by se mohly rozprostírat
// do rozvržení na desktopu, aby nebyly přes sebe; může se použít zapamatované rozvržení, pokud se tam sessions vejdou“).
// Když Abyssa otevře nové okno terminálu (Nový Claude, Navázat, nová session z pultu), počká, až se objeví, a posune ho:
//  1. na volné místo terminálu z naposledy uloženého rozložení (Rozložení oken),
//  2. jinak na volnou polovinu / čtvrtinu / šestinu / devítinu monitoru; volné = nezakryje žádný otevřený terminál.
// Vypnutí: soubor %LOCALAPPDATA%\Gothelper\rozprostrit-off. Okna z „Rozmístit“ rozložení si místo určuje rozložení samo.
partial class Abyssa {
    readonly string spreadOffPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","rozprostrit-off");

    static bool IsTerminalExe(string exe) { return Path.GetFileName(exe??"").Equals("WindowsTerminal.exe",StringComparison.OrdinalIgnoreCase); }

    List<Bounds> TerminalRects(IntPtr except) {
        return CurrentLayout().Where(o => o.Key!=except && IsTerminalExe(o.Value.Exe) && o.Value.Place.show!=2 && !IsIconic(o.Key))
            .Select(o => { Bounds r;GetWindowRect(o.Key,out r);return r; }).ToList();
    }
    // Místa terminálů z naposledy uloženého rozložení (normální okna, bez duplicit).
    List<Bounds> LayoutSlots() {
        var slots=new List<Bounds>();
        if(!Directory.Exists(layoutDir)) return slots;
        var file=Directory.GetFiles(layoutDir,"*.txt").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        if(file==null) return slots;
        try {
            foreach(var e in ReadLayout(file).Where(e => IsTerminalExe(e.Exe) && e.Place.show==1 && !e.Pinned)) {
                var r=e.Place.normal;
                if(!slots.Any(s => Math.Abs(s.Left-r.Left)<30 && Math.Abs(s.Top-r.Top)<30)) slots.Add(r);
            }
        } catch(IOException) {}
        return slots;
    }

    // Překryv dvou oken vůči menšímu z nich (malé okno schované pod velkým = plný překryv).
    static double Clash(Bounds a,Bounds b) {
        double w=Math.Max(0,Math.Min(a.Right,b.Right)-Math.Max(a.Left,b.Left)),h=Math.Max(0,Math.Min(a.Bottom,b.Bottom)-Math.Max(a.Top,b.Top));
        double small=Math.Min((double)(a.Right-a.Left)*(a.Bottom-a.Top),(double)(b.Right-b.Left)*(b.Bottom-b.Top));
        return small<=0?1:w*h/small;
    }
    // Uživatel 4. 12. 2026: „minimálně ať nejsou přes sebe“. Okno jde jen tam, kde nezakryje žádný terminál (do 3 % – okraje oken
    // se o pár pixelů přesahují): místa z rozložení, pak poloviny/čtvrtiny/šestiny/devítiny monitorů od největších. Teprve když
    // je všude plno, vybere nejméně zakryté místo.
    // reserved = místa už rozdaná v téže dávce (okno na nich ještě nemusí stát).
    Bounds? FreeSpot(IntPtr window,List<Bounds> reserved=null) {
        var taken=TerminalRects(window);
        if(reserved!=null) taken.AddRange(reserved);
        var candidates=new List<Bounds>(LayoutSlots());
        var screens=SpreadScreens().ToList();   // ve velínu jen monitory bez pultu (Velin.cs)
        if(screens.All(s => !s.Primary))   // místa z rozložení pod pultem nebrat
            candidates.RemoveAll(c => Forms.Screen.FromPoint(new System.Drawing.Point((c.Left+c.Right)/2,(c.Top+c.Bottom)/2)).Primary);
        foreach(var grid in new[]{ new[]{2,1},new[]{1,2},new[]{2,2},new[]{3,2},new[]{3,3} })
            foreach(var screen in screens) {
                var a=screen.WorkingArea;
                for(int row=0;row<grid[1];row++) for(int col=0;col<grid[0];col++) {
                    int x=a.Left+col*a.Width/grid[0],y=a.Top+row*a.Height/grid[1];
                    candidates.Add(new Bounds { Left=x,Top=y,Right=a.Left+(col+1)*a.Width/grid[0],Bottom=a.Top+(row+1)*a.Height/grid[1] });
                }
            }
        foreach(var c in candidates) if(taken.All(t => Clash(c,t)<.03)) return c;
        return candidates.OrderBy(c => taken.Sum(t => Clash(c,t))).FirstOrDefault();
    }

    // Volá OpenClaude hned po spuštění wt.exe: nové okno terminálu = to, které před spuštěním nebylo.
    // Okno, které Abyssa sama otevřela (Nový Claude, Navázat, Nový úkol z pultu), je od té chvíle pracovní
    // a čeká na svou session (ClaimFreshTerminal) – dřív se session k oknu přiřadila až podle okna v popředí při první zprávě,
    // a když zadání z pultu odešlo samo (pult byl vpředu), okno zůstalo cizí → kletba (rozhodnutí 4. 12. 2026).
    // spread=false: okno umístí někdo jiný (Rozmístit rozložení), jen se zapamatuje.
    // claim=false: okno je jen další pohled na session z pultu (Odklopit všechny, TerminalMode.cs), žádná nová session si ho
    // nesmí vzít za své. done = zavolá se jednou, až okno dostane místo (nebo se do 20 s neobjeví).
    // back = okno, ve kterém uživatel pracoval, když se session otevřela sama: nové okno mu nesmí zůstat před ním.
    void WatchNewTerminal(bool spread,bool claim=true,List<Bounds> reserved=null,Action done=null,IntPtr back=default(IntPtr)) {
        spread=spread && !File.Exists(spreadOffPath);
        var known=new HashSet<IntPtr>(CurrentLayout().Where(o => IsTerminalExe(o.Value.Exe)).Select(o => o.Key));
        var older=new HashSet<string>(sessions.Keys);   // session, které běžely už před otevřením okna, ho nedostanou
        double until=Now+20;
        var timer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(back==IntPtr.Zero?400:150) };
        timer.Tick+=delegate {
            var fresh=CurrentLayout().FirstOrDefault(o => IsTerminalExe(o.Value.Exe) && !known.Contains(o.Key));
            if(fresh.Key!=IntPtr.Zero) {
                timer.Stop();
                var h=fresh.Key;
                if(claim) freshTerminals[h]=new FreshTerminal { Opened=Now,Older=older };
                if(!work.ContainsKey(h)) { work[h]=Owner(h);SaveWork(); }
                if(back!=IntPtr.Zero) { GiveFocusBack(h,back);After(400,delegate { GiveFocusBack(h,back); }); }   // Terminal se umí přihlásit o fokus i chvíli po otevření
                var spot=spread?FreeSpot(h,reserved):null;
                if(spot==null) { if(done!=null) done();return; }
                if(reserved!=null) reserved.Add(spot.Value);
                Action put=delegate {
                    if(!IsWindow(h)) return;
                    var place=new Placement { length=Marshal.SizeOf(typeof(Placement)) };
                    GetWindowPlacement(h,ref place);
                    place.show=back==IntPtr.Zero?1:4;place.normal=spot.Value;   // 4 = SW_SHOWNOACTIVATE: jen umístit, nebrat fokus
                    SetWindowPlacement(h,ref place);
                };
                put();
                // Windows Terminal si po startu může okno ještě jednou posunout na svou výchozí pozici.
                var later=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromSeconds(1.5) };
                later.Tick+=delegate { later.Stop();put(); };
                later.Start();
                if(done!=null) done();
            } else if(Now>until) { timer.Stop();if(done!=null) done(); }
        };
        timer.Start();
    }
    // Vrátí dopředu okno, ve kterém uživatel pracoval – jen když ho opravdu vystřídalo to nové (jinam přepnul sám).
    void GiveFocusBack(IntPtr fresh,IntPtr back) {
        if(back==fresh || !IsWindow(back) || GetForegroundWindow()!=fresh) return;
        Send(KeyEvent(0x87,0,0),KeyEvent(0x87,0,2));   // neškodná F24 = náš vstup, Windows pak přepnutí dovolí
        SetForegroundWindow(back);
    }
    // Okna terminálů, která Abyssa sama otevřela, a kdy. Session bez okna si vezme nejnovější z nich, které ještě
    // nemá žádnou session (nejdéle 3 minuty od otevření – pak už platí běžné hledání podle popředí a titulku).
    sealed class FreshTerminal { public double Opened; public HashSet<string> Older; }
    readonly Dictionary<IntPtr,FreshTerminal> freshTerminals=new Dictionary<IntPtr,FreshTerminal>();
    IntPtr ClaimFreshTerminal(string key) {
        foreach(var h in freshTerminals.Keys.ToList())
            if(Now-freshTerminals[h].Opened>180 || !IsWindow(h)) freshTerminals.Remove(h);
        var taken=new HashSet<IntPtr>(sessionHosts.Where(p => sessions.ContainsKey(p.Key)).Select(p => p.Value));
        // Okno, jehož titulek už ukazuje jinou session (v novém okně jsi spustil něco jiného), si nevezme.
        var free=freshTerminals.Where(p => !taken.Contains(p.Key) && !p.Value.Older.Contains(key))
            .Where(p => { var shown=SessionShownIn(WindowTitle(p.Key));return shown==null || shown.Key==key; })
            .OrderByDescending(p => p.Value.Opened).Select(p => p.Key).FirstOrDefault();
        if(free!=IntPtr.Zero) freshTerminals.Remove(free);
        return free;
    }
}
