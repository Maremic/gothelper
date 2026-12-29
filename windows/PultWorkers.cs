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

// Koordinátor a jeho workeři v pultu (uživatel 7. 12. 2026: „řádky pod koordinátorem, ne nová okna“).
// Koordinátor je běžná session; po uživatelově schválení rozpisu pouští workery – session Claude Code na pozadí, každou ve
// vlastní git worktree (`claude --bg --worktree`, přes connect.py worker). Worker nemá okno, ale háčky konektoru mu svitek
// zapisují stejně jako každé jiné session, takže Abyssa zná jeho stav. Kdo komu patří, je v mostě: workers-<klíč
// koordinátora>.txt (jméno, id na pozadí, sessionId, složka, čas spuštění – zapisuje connect.py).
// Pult nahoře ukáže pro každého koordinátora blok: jeho stav a pod ním řádek na workera (pracuje / chce povolení / čeká na
// tebe / hotovo + začátek závěru). „Otevřít“ = nová záložka s `claude attach` (vidíš ho celého a můžeš psát), „Ukončit“ =
// `claude stop` (worktree s prací zůstane). Povolení a otázka workera dál chodí jako běžná položka pultu (karta);
// hotový worker do fronty „kdo na tebe čeká“ nepatří – jeho závěr čte koordinátor.
//
// Vzhled (rozhodnutí 7. 12. 2026 15:16: „nevím moc, co s tím, i když tam bylo Otevřít a Ukončit, nevím přesně, co to je,
// a často vypadá jako hlavní nadpis, když je nadpis problému schovaný“): blok je teď nenápadná sekce, ne karta –
// nadpis „Pomocníci na pozadí“ s vysvětlivkou (najetí myší), tlumené písmo, tečkovaný okraj. Výchozí je sbalená na jeden
// řádek se souhrnem („Web e-maily: 1 pracuje, 2 hotovo“); klik rozbalí řádky workerů s tlačítky „Terminál“ a „Zastavit“.
// Rozbalení se pamatuje (soubor %LOCALAPPDATA%\Gothelper\pult-pomocnici-rozbalene). Když se worker na něco ptá
// nebo chce povolení, sekce se rozbalí sama (a jeho karta je stejně v seznamu níž).
partial class Abyssa {
    static readonly string workersOpenPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-pomocnici-rozbalene");
    sealed class WorkerInfo { public string Name,Id,SessionId,Cwd,Coordinator,Key,Model="",Step=""; public DateTime Started; }
    readonly Dictionary<string,WorkerInfo> workers=new Dictionary<string,WorkerInfo>();   // klíč session workera → info
    // Pomocníci v řetězu (--po), kteří ještě nezačali (zatím bez session): koordinátor → kolik jich čeká. Jen pro průběh „doběhlo 2/4“.
    readonly Dictionary<string,int> workersQueued=new Dictionary<string,int>();
    StackPanel workersBox;
    string workersSignature="";
    readonly HashSet<string> workerStopAsked=new HashSet<string>();

    static string SessionKeyOf(string sessionId) {
        using(var sha=System.Security.Cryptography.SHA256.Create()) {
            var hash=sha.ComputeHash(Encoding.UTF8.GetBytes(sessionId));
            return string.Concat(hash.Take(16).Select(b => b.ToString("x2")));   // = connect.py sha256(...)[:32]
        }
    }

    void ReadWorkers() {
        workers.Clear();workersQueued.Clear();
        string[] files;
        try { files=Directory.GetFiles(bridgeDir,"workers-*.txt"); } catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        foreach(string path in files) {
            string coordinator=Path.GetFileNameWithoutExtension(path).Substring("workers-".Length);
            string[] lines;
            try { lines=File.ReadAllLines(path,Encoding.UTF8); } catch(IOException) { continue; } catch(UnauthorizedAccessException) { continue; }
            var mine=new List<WorkerInfo>();
            int queued=0;
            foreach(string line in lines) {
                var p=line.Split('\t');
                // 7. sloupec = stav kroku z connect.py (čeká / běží / hotovo / selhalo / zrušeno); „čeká“ ještě nemá session.
                if(p.Length>6 && p[2].Length==0 && p[6].Trim()=="čeká") queued++;
                if(p.Length<5 || p[2].Length==0) continue;
                long unix;long.TryParse(p[4],out unix);
                // 9. sloupec = model, který workerovi vybral koordinátor (U2, connect.py worker_model; prázdný = výchozí model).
                mine.Add(new WorkerInfo { Name=p[0],Id=p[1],SessionId=p[2],Cwd=p[3],Coordinator=coordinator,Key=SessionKeyOf(p[2]),Model=p.Length>8?p[8].Trim():"",Step=p.Length>6?p[6].Trim():"",
                    Started=DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime });
            }
            // Úklid: koordinátor i všichni jeho workeři skončili a od posledního spuštění uběhly 2 hodiny → blok zmizí.
            if(!sessions.ContainsKey(coordinator) && mine.All(w => !sessions.ContainsKey(w.Key)) &&
               (mine.Count==0 || (DateTime.Now-mine.Max(w => w.Started)).TotalHours>2)) {
                try { File.Delete(path); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                continue;
            }
            foreach(var w in mine) workers[w.Key]=w;
            if(queued>0) workersQueued[coordinator]=queued;
        }
    }

    // quest:206 (uživatel 20. 12. 2026): u „Stav: čekám na agenty“ nebylo vidět, jestli pomocníci pracují, nebo visí –
    // koordinátor se ozval až po 8 hodinách. Proto průběh skupiny („doběhlo 2/4“) a u každého pomocníka, kdy naposledy
    // udělal krok. Krok = novější z času, kdy se změnil jeho svitek v mostě (Changed), a kdy se zapsal přepis rozhovoru
    // (TranscriptWritten z hlídače, čte síťovou cestu do WSL nejvýš jednou za 20 s). Změny souborů ve worktree se nečtou:
    // procházet celou kopii repa přes \\wsl.localhost každých pár sekund by bylo pomalé a přepis se mění s každým krokem stejně.
    DateTime WorkerLastStep(SessionInfo s) {
        DateTime last=s.Changed,written=TranscriptWritten(s);
        return written>last?written:last;
    }
    // Hotový = doběhl (svitek „hotovo“), skončil, nebo ho connect.py vede jako hotový / selhaný / zrušený.
    bool WorkerFinished(WorkerInfo w) {
        if(w.Step=="hotovo" || w.Step=="selhalo" || w.Step=="zrušeno") return true;
        string label=WorkerLabel(w);
        return label.StartsWith("hotovo") || label.StartsWith("skončil");
    }
    // „doběhlo 2/4“ pro koordinátora; "" když žádné pomocníky nemá. Počítají se i ti, kdo v řetězu teprve čekají na start.
    string HelpersProgress(string coordinator) {
        var mine=workers.Values.Where(w => w.Coordinator==coordinator).ToList();
        int queued;workersQueued.TryGetValue(coordinator,out queued);
        int total=mine.Count+queued;
        return total==0?"":T("doběhlo {0}/{1}",mine.Count(WorkerFinished),total);
    }

    // Seznam workerů čerstvý i pro PultItems mimo otevřený pult (složená lištička, menu): WorkersFrame běží jen při otevřeném
    // pultu, takže bez tohohle by lištička nevěděla, kdo je worker a čí pomocníci doběhli. Nejvýš jednou za 2 s (čte složku mostu).
    DateTime workersReadAt=DateTime.MinValue;
    void ReadWorkersSoon() {
        if((DateTime.Now-workersReadAt).TotalSeconds<2) return;
        workersReadAt=DateTime.Now;
        ReadWorkers();
    }

    // Vada 7. 12. 2026 (uživatel: „koordinátor doběhl i se svými pomocníky, ale v pultu nevyskočil“): koordinátor po spuštění
    // workerů skončí tah („až doběhnou, sloučím…“) a sám se už neprobudí – Claude Code mu o konci session na pozadí nic neřekne
    // a skill /koordinator mu říká nekontrolovat v kruhu. Hotoví workeři jsou v pultu schválně tiší (QuietWorker) a řádek
    // koordinátora se nezměnil (pořád jeho stará odpověď, často už odložená „Odložit“), takže nevyskočilo nic.
    // Tohle vrátí čas, kdy doběhl poslední pomocník, když jsou hotoví všichni a koordinátor od té doby nic neřekl; jinak null.
    // Pult z toho udělá novou položku „pomocníci hotovi“ (obejde i dřívější odložení), stačí koordinátorovi napsat „shrň“.
    DateTime? HelpersFinished(SessionInfo s) {
        if(s==null || s.State!="idle") return null;
        var mine=workers.Values.Where(w => w.Coordinator==s.Key).ToList();
        if(mine.Count==0) return null;
        DateTime last=DateTime.MinValue;
        foreach(var w in mine) {
            SessionInfo ws;
            // Session workera už v mostě není: buď teprve startuje (počkat), nebo skončila (claude stop) – ta se počítá jako hotová.
            if(!sessions.TryGetValue(w.Key,out ws)) { if((DateTime.Now-w.Started).TotalMinutes<2) return null;continue; }
            if(ws.State!="idle" || openAsks.Any(a => AskOfSession(a,ws.Key)) || Health(ws)!=null) return null;
            if(ws.BriefTime>last) last=ws.BriefTime;
        }
        // Všichni zastavení bez závěru, nebo koordinátor už po posledním z nich odpověděl (= závěry zpracoval): nic nového.
        return last>s.BriefTime?last:(DateTime?)null;
    }

    // Hotový nebo pracující worker do fronty pultu nepatří (výsledek čte koordinátor); povolení, otázka a zaseknutí ano.
    bool QuietWorker(SessionInfo s,AskInfo ask) { return ask==null && workers.ContainsKey(s.Key) && s.State!="waiting" && Health(s)==null; }

    UIElement BuildWorkersBox() {
        workersBox=new StackPanel { Margin=new Thickness(12,0,12,4) };
        return workersBox;
    }

    // Z PultFrame (každou sekundu, když je pult otevřený).
    void WorkersFrame() {
        if(workersBox==null) return;
        ReadWorkers();
        var groups=workers.Values.GroupBy(w => w.Coordinator).OrderBy(g => g.Min(w => w.Started)).ToList();
        string signature=string.Join(";",groups.SelectMany(g => new[]{ g.Key+"="+CoordinatorLabel(g.Key) }.Concat(g.Select(w => w.Name+"="+WorkerLabel(w)))))+
            "|"+string.Join(",",workerStopAsked);
        bool open=File.Exists(workersOpenPath);
        // Worker, který něco potřebuje, sekci otevře sám (jinak by se jeho prosba schovala ve sbaleném řádku).
        bool needs=workers.Values.Any(w => { string l=WorkerLabel(w);return l.StartsWith("chce") || l.StartsWith("čeká na tebe") || l.StartsWith("točí") || l.StartsWith("stojí"); });
        signature+="|"+open+needs;
        if(signature==workersSignature) return;
        workersSignature=signature;
        workersBox.Children.Clear();
        if(groups.Count==0) return;
        bool expanded=open || needs;
        var section=new StackPanel();
        var title=new TextBlock { TextWrapping=TextWrapping.Wrap,Cursor=Cursors.Hand,FontSize=11.5,Foreground=PultDim,
            ToolTip=T("Pomocníci (workeři) jsou session Clauda bez okna, které pustil koordinátor – session, které jsi v pultu dal\n"+
                "„Nový úkol … jako koordinátor“. Každý dělá kus práce ve vlastní kopii repa (worktree) a výsledek čte koordinátor.\n"+
                "Ty s nimi nic dělat nemusíš: když potřebují povolení nebo odpověď, objeví se níž jako běžná položka.\n"+
                "Terminál = podívat se, co pomocník dělá, a případně mu psát. Zastavit = ukončí ho (jeho rozpracovaná kopie zůstane).") };
        title.Inlines.Add(new System.Windows.Documents.Run((expanded?"▾":"▸")+T(" POMOCNÍCI NA POZADÍ")) { FontWeight=FontWeights.SemiBold });
        if(!expanded) title.Inlines.Add(new System.Windows.Documents.Run("  ·  "+string.Join("  ·  ",groups.Select(g => GroupSummary(g)))));
        title.Inlines.Add(new System.Windows.Documents.Run("   (?)") { Foreground=PultRim });
        title.MouseLeftButtonUp+=delegate {
            try { if(File.Exists(workersOpenPath)) File.Delete(workersOpenPath);else File.WriteAllText(workersOpenPath,"1"); }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
            workersSignature="";WorkersFrame();
        };
        section.Children.Add(title);
        if(expanded) foreach(var group in groups) {
            SessionInfo c;
            string name=sessions.TryGetValue(group.Key,out c)?SessionName(c):T("(session skončila)");
            var head=new TextBlock { TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0) };
            head.Inlines.Add(new System.Windows.Documents.Run(T("pro koordinátora „{0}“",name)) { FontSize=12,Foreground=Tone("pult-kontext") });
            head.Inlines.Add(new System.Windows.Documents.Run("  "+CoordinatorLabel(group.Key)+" · "+HelpersProgress(group.Key)) { Foreground=PultDim,FontSize=11.5 });
            section.Children.Add(head);
            foreach(var w in group.OrderBy(i => i.Started)) section.Children.Add(BuildWorkerLine(w));
        }
        // Tečkovaný rámeček bez pozadí: jasně „vedlejší informace“, ne položka, která na tebe čeká.
        var frame=new Border { Child=section,BorderBrush=PultDim,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(4),
            Padding=new Thickness(8,3,8,4),Margin=new Thickness(0,0,0,6),Opacity=.9 };
        var dash=new System.Windows.Shapes.Rectangle { Stroke=PultDim,StrokeThickness=1,StrokeDashArray=new DoubleCollection{3,3},RadiusX=4,RadiusY=4,IsHitTestVisible=false };
        frame.BorderThickness=new Thickness(0);
        var grid=new Grid();grid.Children.Add(dash);grid.Children.Add(frame);
        workersBox.Children.Add(grid);
    }
    // „Web e-maily: 1 pracuje, 2 hotovo“ – souhrn do sbaleného řádku.
    string GroupSummary(IGrouping<string,WorkerInfo> group) {
        SessionInfo c;
        string name=sessions.TryGetValue(group.Key,out c)?SessionName(c):T("skončená session");
        var counts=group.Select(w => WorkerLabel(w).Split(' ')[0]).GroupBy(l => l).Select(g => g.Count()+" "+T(g.Key));
        return name+": "+HelpersProgress(group.Key)+" ("+string.Join(", ",counts)+")";
    }

    // Průběh pomocníků za štítek karty koordinátora („ · doběhlo 2/4“); "" když nemá workery (třeba jen subagenty v okně).
    string AgentsProgress(SessionInfo s) {
        ReadWorkersSoon();
        string progress=HelpersProgress(s.Key);
        return progress.Length>0?" · "+progress:"";
    }

    string CoordinatorLabel(string key) {
        SessionInfo s;
        if(!sessions.TryGetValue(key,out s)) return T("skončila");
        return s.State=="working"?T("pracuje"):s.State=="waiting"?T("čeká v terminálu"):s.State=="background"?(s.BriefKind=="agents"?T("pracuje · čeká na agenty"):T("čeká na pomocníka")):T("čeká na tebe");
    }
    // Stav workera jedním slovem + barva: povolení > čeká na tebe > zaseknutý > pracuje > hotovo > skončil.
    string WorkerLabel(WorkerInfo w) {
        SessionInfo s;
        if(!sessions.TryGetValue(w.Key,out s))
            return (DateTime.Now-w.Started).TotalMinutes<2?"startuje":"skončil";
        if(openAsks.Any(a => a.Key.StartsWith("perm"+s.Key+"-"))) return "chce povolení (karta níž)";
        if(openAsks.Any(a => a.Key.StartsWith("ask"+s.Key+"-"))) return "ptá se (karta níž)";
        if(s.State=="waiting") return "čeká na tebe";
        var health=Health(s);
        if(health!=null && health.Kind=="loop") return "točí se v kruhu";
        // Stojí: hlídač zaseknutí (Health.cs, práh zaseknuti/prikaz v hlidac.txt) vidí, že Claude Code ji vede jako běžící,
        // a přitom N minut neudělala krok. Počet minut je tu, ať je vidět, jak dlouho (quest:206).
        int quiet=s.State=="working"?(int)(DateTime.UtcNow-WorkerLastStep(s)).TotalMinutes:0;
        if(health!=null) return "stojí "+quiet+" min";
        if(s.State=="working") return "pracuje"+(s.Activity.Length>0?" · "+s.Activity:"")+(quiet>=2?" · krok před "+quiet+" min":"");
        if(s.State=="background") return s.BriefKind=="agents"?"pracuje · čeká na agenty":"čeká na pomocníka";
        return "hotovo"+(s.BriefTime>DateTime.MinValue?" · "+s.BriefTime.ToLocalTime().ToString("HH:mm"):"");
    }

    UIElement BuildWorkerLine(WorkerInfo w) {
        SessionInfo s;sessions.TryGetValue(w.Key,out s);
        string label=WorkerLabel(w);
        var brush=label.StartsWith("chce")||label.StartsWith("čeká na tebe")?Tone("stav-otazka"):label.StartsWith("točí")||label.StartsWith("stojí")?Tone("riziko-nebezpeci"):
            label.StartsWith("hotovo")?Tone("stav-hotovo"):s!=null && s.State=="working"?Tone("stav-pracuje"):PultDim;
        var line=new DockPanel { Margin=new Thickness(10,3,0,0) };
        var buttons=new StackPanel { Orientation=Orientation.Horizontal };
        DockPanel.SetDock(buttons,Dock.Right);line.Children.Add(buttons);
        Func<string,string,Action,Button> button=(caption,tip,act) => {
            var b=new Button { Content=caption,ToolTip=tip,Padding=new Thickness(6,0,6,0),Margin=new Thickness(4,0,0,0),Cursor=Cursors.Hand,FontSize=11.5,
                Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko") };
            b.Click+=delegate { act(); };
            buttons.Children.Add(b);return b;
        };
        if(s!=null) {
            button(T("Změny"),T("Zobrazit změny tohoto pomocníka a stav odevzdaného výsledku."),delegate {
                SessionInfo current;
                if(sessions.TryGetValue(w.Key,out current)) ShowChanges(current);
            });
            button(T("Terminál"),T("Nová záložka terminálu s tímhle workerem (claude attach) – vidíš, co dělá, a můžeš mu psát."),delegate { AttachWorker(w,s); });
            button(workerStopAsked.Contains(w.Key)?T("Opravdu?"):T("Zastavit"),T("Zastaví workera (claude stop). Jeho worktree s prací zůstane."),delegate {
                if(workerStopAsked.Add(w.Key)) { workersSignature="";WorkersFrame();return; }
                workerStopAsked.Remove(w.Key);StopWorker(w,s);
            });
        }
        var text=new TextBlock { TextWrapping=TextWrapping.Wrap };
        text.Inlines.Add(new System.Windows.Documents.Run(w.Name) { FontWeight=FontWeights.SemiBold,Foreground=Tone("pult-kontext"),FontSize=12 });
        if(w.Model.Length>0) text.Inlines.Add(new System.Windows.Documents.Run(" · "+char.ToUpper(w.Model[0])+w.Model.Substring(1)) { Foreground=PultDim,FontSize=11 });
        text.Inlines.Add(new System.Windows.Documents.Run("  "+string.Join(" · ",label.Split(new[]{" · "},StringSplitOptions.None).Select(part => T(part)))) { Foreground=brush,FontSize=12 });
        // Výsledek: začátek závěru z brief-<klíč>.txt (connect.py) – celý si přečte koordinátor (connect.py workers).
        if(s!=null && s.State=="idle" && (s.BriefQuestion.Length>0 || s.BriefContext.Length>0)) {
            string result=(s.BriefQuestion.Length>0?s.BriefQuestion:s.BriefContext).Replace("\n"," ");
            text.Inlines.Add(new System.Windows.Documents.LineBreak());
            text.Inlines.Add(new System.Windows.Documents.Run(result.Length>160?result.Substring(0,160)+"…":result) { Foreground=PultDim,FontSize=11.5 });
        }
        line.Children.Add(text);
        return line;
    }

    void AttachWorker(WorkerInfo w,SessionInfo s) {
        string account=s.Account.Length>0 && !s.Account.EndsWith("/.claude") && SafeArg(s.Account,"^/[A-Za-z0-9._/-]+$")?"CLAUDE_CONFIG_DIR="+s.Account+" ":"";
        if(!SafeArg(s.Distro,"^[A-Za-z0-9._-]+$") || !SafeArg(w.Cwd,"^/[^\"';&|`$]*$") || !SafeArg(w.Id,"^[0-9a-f]{6,40}$")) { PultSay(T("Tohohle workera neumím otevřít."));return; }
        try {
            Process.Start(new ProcessStartInfo("wt.exe","-w 0 nt --title \"Worker · "+w.Name+"\" wsl.exe -d "+s.Distro+" --cd \""+w.Cwd+
                "\" -- bash -lc \""+account+"python3 ~/.gothelper/connect.py attach "+w.Id+"\"") { UseShellExecute=true });
            PultSay(T("Otevírám workera {0} v nové záložce.",w.Name));
        } catch(System.ComponentModel.Win32Exception ex) { PultSay(T("Nepodařilo se otevřít terminál: {0}",ex.Message)); }
    }

    void StopWorker(WorkerInfo w,SessionInfo s) {
        if(!SafeArg(s.Distro,"^[A-Za-z0-9._-]+$") || !SafeArg(w.Id,"^[0-9a-f]{6,40}$")) return;
        string account=s.Account.Length>0 && !s.Account.EndsWith("/.claude") && SafeArg(s.Account,"^/[A-Za-z0-9._/-]+$")?"CLAUDE_CONFIG_DIR="+s.Account+" ":"";
        try {
            Process.Start(new ProcessStartInfo("wsl.exe","-d "+s.Distro+" -- bash -lc \""+account+"python3 ~/.gothelper/connect.py stop "+w.Id+"\"") {
                UseShellExecute=false,CreateNoWindow=true });
            PultSay(T("Zastavuji workera {0} (worktree s prací zůstává).",w.Name));
        } catch(System.ComponentModel.Win32Exception ex) { PultSay(T("Nepodařilo se zastavit: {0}",ex.Message)); }
    }
}
