using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// Probuzení sessions po obnově limitu účtu (rozhodnutí 17. 12. 2026). Běžnou session rozběhne po 5h limitu sám Claude Code;
// workery na pozadí, týdenní limit a opakované limity ne. Kdo na limitu stojí a jestli už se obnovil, ví konektor
// (`connect.py probudit`, pravidla tam v komentáři). Tady je jen hodinky, menu a zpráva uživateli.
// Nastavení probuzeni.txt (vypnuto / navrhnout / provadet), záznam probuzeni.log.
partial class Abyssa {
    DispatcherTimer wakeTimer;
    bool wakeRunning;
    string wakeOffered="";   // navrhnout: stejnou skupinu připomenout jen jednou

    void AddWakeMenu(Forms.ContextMenuStrip menu) {
        var item=new Forms.ToolStripMenuItem("Probuzení po obnově limitu");
        item.DropDownItems.Add("Probudit čekající teď",null,delegate { WakeCheck(true); });
        item.DropDownItems.Add("Nastavení (samo / navrhnout / vypnuto)…",null,delegate { OpenBridgeSetting("probuzeni.txt"); });
        menu.Items.Add(item);
        // Jednou za 5 minut jedno spuštění pythonu ve WSL; žádné volání Clauda, dokud není koho budit.
        wakeTimer=new DispatcherTimer { Interval=TimeSpan.FromMinutes(5) };
        wakeTimer.Tick+=delegate { WakeCheck(false); };
        wakeTimer.Start();
    }

    void WakeCheck(bool asked) {
        if(wakeRunning || (!asked && sessions.Count==0)) return;   // bez sessions WSL zbytečně nestartovat
        wakeRunning=true;
        RunConnector(asked?"probudit --ted":"probudit",delegate(List<string> lines,string error) {
            wakeRunning=false;
            if(error!=null) { if(asked) Say(T("Konektor ve WSL neodpověděl: {0}",error));return; }
            var rows=lines.Select(l => l.Split('\t')).Where(f => f.Length>=2).ToList();
            Func<string,string[]> named=kind => rows.Where(f => f[0]==kind).Select(f => f[1]).ToArray();
            string[] woken=named("probuzena"),waiting=named("ceka"),failed=named("chyba");
            if(woken.Length>0) SayLong(T("Limit se obnovil, pracují dál: {0}",string.Join(", ",woken)));
            else if(failed.Length>0) SayLong(T("Limit se obnovil, ale nepodařilo se probudit: {0}",string.Join(", ",failed)));
            else if(waiting.Length>0 && string.Join(",",waiting)!=wakeOffered) {
                wakeOffered=string.Join(",",waiting);
                SayLong(T("Limit se obnovil a čekají: {0}. Probudíš je v menu → Probuzení po obnově limitu.",string.Join(", ",waiting)));
            }
            else if(asked) Say(T("Na obnovený limit teď žádná session nečeká."));
        });
    }
}
