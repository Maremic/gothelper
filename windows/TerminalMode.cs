using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Forms=System.Windows.Forms;

// Jak se pracuje s okny session (uživatel 22. 12. 2026: někdo chce všechno rovnou v pultu, někdo okna volně kolem
// a z pultu si je jen přitahovat na stůl). Nabídka Abyssy → Nastavení a nástroje → Okna → Terminály session:
//  • rovnou v pultu = nová session běží ve vestavěném terminálu na stole velínu (Terminals.cs OpenClaudeInTmux),
//  • okna kolem = nová session dostane vlastní okno Windows Terminalu; na stůl jde klikem na svitek a pak se vrátí na své místo.
// Volba jen přepíše řádky ve velin.txt (poznámky a ostatní řádky zůstanou), takže jde dál měnit i ručně v Notepadu.
// Pod volbou jsou dvě jednorázové akce: Odklopit všechny (každá session z pultu dostane i své okno) a opak,
// Vrátit odklopená okna (okna se zavřou, session běží dál a zůstanou v pultu).
partial class Abyssa {
    bool detachingAll;

    void CreateTerminalModeMenu(Forms.ContextMenuStrip menu) {
        var item=new Forms.ToolStripMenuItem("Terminály session");
        var desk=new Forms.ToolStripMenuItem("rovnou v pultu") { ToolTipText="Nové session se otevřou ve vestavěném terminálu na stole velínu" };
        var around=new Forms.ToolStripMenuItem("okna kolem, pult si je tahá na stůl") { ToolTipText="Nové session dostanou vlastní okno; na stůl přijde klikem na svitek" };
        var detach=new Forms.ToolStripMenuItem("Odklopit všechny do oken") { ToolTipText="Každá session z pultu se otevře i ve vlastním okně, v pultu zůstane" };
        var back=new Forms.ToolStripMenuItem("Vrátit odklopená okna do pultu") { ToolTipText="Odklopená okna se zavřou, session běží dál v pultu" };
        desk.Click+=delegate { SetTerminalMode(true); };
        around.Click+=delegate { SetTerminalMode(false); };
        detach.Click+=delegate { DetachAll(); };
        back.Click+=delegate { ReturnDetached(); };
        item.DropDownItems.AddRange(new Forms.ToolStripItem[] { desk,around,new Forms.ToolStripSeparator(),detach,back });
        menu.Items.Add(item);
        menu.Opening+=delegate {
            bool inDesk=NewSessionsInTmux;
            desk.Checked=inDesk;around.Checked=!inDesk;
            detach.Enabled=!detachingAll && sessions.Values.Any(CanDetach);
            back.Enabled=!detachingAll && sessions.Values.Any(CanDetach);
        };
    }

    // Změní jen to, kde se otevřou PŘÍŠTÍ session; běžící zůstanou, kde jsou (na to jsou Odklopit / Vrátit).
    void SetTerminalMode(bool inDesk) {
        if(!inDesk) {
            // Bez velínu se okna otevírají vždycky; velin.txt nezakládat, tím by se velín zapnul.
            if(VelinOn) WriteTerminalMode(velinPath,false);
            Say(NewSessionsInTmux?T("Nastavení se nepodařilo uložit (velin.txt)."):T("Nové session se otevřou ve vlastních oknech. Na stůl si je přitáhneš klikem na svitek."));
            return;
        }
        // Session v pultu potřebuje velín (stůl je v něm).
        if(!VelinOn) SetVelin(true);
        if(!VelinOn) { Say(T("Nastavení se nepodařilo uložit (velin.txt)."));return; }
        WriteTerminalMode(velinPath,true);
        ApplyVelin();
        Say(NewSessionsInTmux?T("Nové session se otevřou rovnou v pultu."):
            T("Uloženo, ale monitor je na stůl v pultu moc úzký – session se zatím otevřou v oknech."));
    }
    // Řádky velin.txt pro obě volby (samostatně kvůli testu). U oken kolem zůstává stul-terminal, jak je: session, které už
    // běží ve vestavěném terminálu, by jinak neměly kde být vidět. „ostatni = monitor“ = okno se ze stolu vrátí na své místo,
    // ne na lištu.
    internal static void WriteTerminalMode(string path,bool inDesk) {
        var lines=inDesk?new[] { new[] { "sloupce","ano" },new[] { "stul-terminal","vestaveny" },new[] { "nove-session","tmux" } }
            :new[] { new[] { "nove-session","okno" },new[] { "ostatni","monitor" } };
        foreach(var line in lines) SetSettingIn(path,line[0],line[1]);
    }

    // Odklopená okna = připojení k tmuxu Abyssy, která nejsou stůl ani zkušební terminál (ty si své číslo procesu
    // zapisují do voleb @abyssa-klient-…, EmbeddedTerminal.cs Start).
    static string DetachedClients(string server,string each) {
        string tmux="tmux -L "+server+" ";
        return "m=$("+tmux+"show -g | sed -n 's/^@abyssa-klient-[^ ]* //p' | tr -d '\"'); "+
            tmux+"list-clients -F '#{client_pid} #{client_tty} #{pane_id}' | while read p c n; do echo \"$m\" | grep -qx \"$p\" || "+each+"; done";
    }
    // Vypíše panely, které ještě žádné vlastní okno nemají (session, které mezitím skončily, v seznamu nejsou).
    internal static string UndetachedScript(string server) {
        return "a=$(tmux -L "+server+" list-panes -a -F '#{pane_id}') || exit 1; d=$("+DetachedClients(server,"echo \"$n\"")+"); "+
            "for x in $a; do echo \"$d\" | grep -qx \"$x\" || echo \"$x\"; done";
    }
    // Odpojí odklopená okna (Windows Terminal je tím zavře) a za každé vypíše řádek. Session v tmuxu běží dál.
    internal static string ReturnScript(string server) {
        return DetachedClients(server,"{ tmux -L "+server+" detach-client -t \"$c\" && echo \"$n\"; }");
    }

    // Pustí skript v každé distribuci, kde session běží, mimo vlákno okna; done dostane řádky „distribuce<TAB>řádek“, null = chyba.
    void TmuxLines(string script,Action<List<string>> done) {
        var distros=sessions.Values.Where(CanDetach).Select(s => s.Distro).Distinct().ToList();
        var ui=Application.Current.Dispatcher;
        ThreadPool.QueueUserWorkItem(delegate {
            var lines=new List<string>();bool any=false;
            foreach(string distro in distros) {
                try {
                    using(var p=Process.Start(new ProcessStartInfo("wsl.exe","-d "+distro+" -e sh -c \""+script.Replace("\"","\\\"")+"\"") {
                        UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true })) {
                        var output=p.StandardOutput.ReadToEndAsync();
                        if(!p.WaitForExit(10000)) { try { p.Kill(); } catch(InvalidOperationException) {} continue; }
                        if(p.ExitCode!=0 || !output.Wait(1000)) continue;
                        any=true;
                        lines.AddRange(output.Result.Split('\n').Select(l => l.Trim()).Where(l => l.Length>0).Select(l => distro+"\t"+l));
                    }
                } catch(System.ComponentModel.Win32Exception) {}
            }
            ui.BeginInvoke(new Action(delegate { done(any?lines:null); }));
        });
    }

    void DetachAll() {
        if(detachingAll) return;
        detachingAll=true;
        TmuxLines(UndetachedScript("abyssa"),lines => {
            if(lines==null) { detachingAll=false;Say(T("Vestavěný terminál neodpověděl, okna jsem neotevřela."));return; }
            var free=new HashSet<string>(lines);
            var queue=new Queue<SessionInfo>(sessions.Values.Where(s => CanDetach(s) && free.Contains(s.Distro+"\t"+s.TmuxPane))
                .GroupBy(s => s.Distro+"\t"+s.TmuxPane).Select(g => g.First()));
            if(queue.Count==0) { detachingAll=false;Say(T("Všechny session z pultu už své okno mají."));return; }
            Say(T("Odklápím do oken: {0}. V pultu zůstávají taky.",queue.Count));
            DetachNext(queue,new List<Bounds>());
        });
    }
    // Jedno okno po druhém: další se otevře, až to předchozí stojí na svém místě, jinak by si obě vybrala stejné.
    void DetachNext(Queue<SessionInfo> queue,List<Bounds> reserved) {
        if(queue.Count==0 || !OpenDetached(queue.Dequeue())) { detachingAll=false;return; }
        WatchNewTerminal(true,false,reserved,delegate { DetachNext(queue,reserved); });
    }

    void ReturnDetached() {
        if(detachingAll) return;
        TmuxLines(ReturnScript("abyssa"),lines => Say(lines==null?T("Vestavěný terminál neodpověděl, okna zůstala."):
            lines.Count==0?T("Žádné odklopené okno tu není."):T("Zavřená odklopená okna: {0}. Session běží dál v pultu.",lines.Count)));
    }
}
