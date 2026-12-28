using System;
using System.Collections.Generic;
using System.IO;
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
        // Převzetí na jiném účtu (quest:212): konektor kartu položí sám, tady se jen spustí na pozadí (karta čeká až 30 min).
        item.DropDownItems.Add(new Forms.ToolStripSeparator());
        item.DropDownItems.Add("Převzít čekající na jiném účtu teď",null,delegate {
            RunConnector("prevzeti --pozadi --ted",delegate(List<string> lines,string error) {
                Say(error!=null?T("Konektor ve WSL neodpověděl: {0}",error):T("Hledám session na limitu a účet s rezervou – když najdu, ukážu kartu."));
            }); });
        item.DropDownItems.Add("Nastavení převzetí po limitu…",null,delegate { OpenBridgeSetting("prevzeti.txt"); });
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
                SayLong(T("Limit se obnovil a čekají: {0}. Probudíš je v Nastavení a nástroje → Session → Probuzení po obnově limitu.",string.Join(", ",waiting)));
            }
            else if(asked) Say(T("Na obnovený limit teď žádná session nečeká."));
        });
    }

    // Převzetí po limitu účtu (quest:212): konektor (connect.py limit_takeover) po souhlasu na kartě přepne nová okna na účet
    // s rezervou (ucet.txt) a ke každé zaseknuté session zapíše prevzeti-<klíč>.txt: „prevzit“ = celá konverzace (jako tlačítko
    // Převzít), „navazat“ = dlouhá session naváže z předávky, kterou konektor připravil (jako Navázat). Okna otevírá Abyssa,
    // protože jen ona ví, kde session běží (tmux na stole / okno). Neznámá session: soubor počká, po hodině se zahodí.
    double takeoverNextPoll;
    void LimitTakeoverFrame() {
        if(Now<takeoverNextPoll) return;
        takeoverNextPoll=Now+2;
        foreach(string file in Directory.GetFiles(bridgeDir,"prevzeti-*.txt")) {
            string key=Path.GetFileNameWithoutExtension(file).Substring(9);
            SessionInfo info;
            if(!sessions.TryGetValue(key,out info)) {
                if(File.GetLastWriteTimeUtc(file)<DateTime.UtcNow.AddHours(-1)) File.Delete(file);
                continue;
            }
            string way=File.ReadAllText(file).Trim();
            File.Delete(file);
            // Rozdělané Předat tím končí: převzetí otevře nástupce samo, druhý by dělal totéž (quest:231).
            handoffWaiting.Remove(key);handoffRequested.Remove(key);
            // Projekt s pravidlem účtu (projekty.txt, 4. pole – třeba soukromý projekt jen na osobním účtu) se převezme jen na
            // svůj účet: kopie konverzace na jiném (firemním) účtu by ji ukázala i jeho správcům (quest:215, 21. 12. 2026).
            // Když jeho účet sám stojí na limitu nebo není přihlášený, session počká na obnovu, místo aby přešla jinam.
            string rule=ProjectAccountRule(info.Cwd);
            var own=RuleAccount(ReadAccounts(),rule);
            if(rule.Length>0 && (own==null || AccountTrouble(own).Length>0 || own.Folder==info.Account)) {
                SayLong(T("Limit účtu: „{0}“ nepřebírám – projekt má účet {1}, který teď nejde použít. Počká na obnovu.",SessionName(info),rule));
                continue;
            }
            if(way=="navazat") StartContinuation(info,own!=null?own.Folder:null,true); else TakeOver(info,own!=null?own.Folder:null,true);
            SayLong(T("Limit účtu: přebírám „{0}“ na druhém účtu ({1}).",SessionName(info),way=="navazat"?T("z předávky"):T("celou konverzaci")));
        }
    }
}
