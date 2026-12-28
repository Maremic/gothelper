using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

// Prověřit (pult, pokus 23. 12. 2026): nezávislá kontrola hotové práce. Tlačítko u session pustí v konektoru
// (connector/skeptik.py) novou session Claude jen pro čtení, která dostane zadání, závěr a diff a hledá skutečné chyby.
//  • Nic se nespouští samo a nic se samo neopravuje ani neodesílá.
//  • „K opravě“ = člověk nález uznal: vloží ho do rozepsané odpovědi té session, odešle se až z pultu.
//    „Planý poplach“ = nález neplatí. Obojí se zapisuje, podle toho se pozná, jestli se skeptik vyplatí
//    (connect.py skeptik-prehled).
//  • Zavřené okno kontrolu nepřeruší. Po doběhnutí se ukáže okénko nad pultem (klik otevře výsledek) a výsledek zůstane na
//    tlačítku u session („Výsledek kontroly (2)“). První ostrá zkouška 23. 12.: samotnou hlášku dole v pultu uživatel přehlédl.
//    Okno se samo neotevírá, ať nevezme klávesnici rozdělané práci. Restart Abyssy výsledek z tlačítka smaže (zůstane v záznamu).
partial class Abyssa {
    sealed class SkepticFinding { public int Number,Line;public string Weight="",File="",Title="",Quote="",Scenario="",Impact="",Verdict=""; }
    sealed class SkepticRun {
        public string Id="",Error="",Summary="";
        public int Seconds,Tokens,Dropped;
        public bool Cut,Running;
        public DateTime Started;   // odkdy kontrola běží (hodiny na tlačítku a v okně)
        public readonly List<SkepticFinding> Findings=new List<SkepticFinding>();
    }

    readonly Dictionary<string,SkepticRun> skepticRuns=new Dictionary<string,SkepticRun>();
    Window skepticWindow;
    StackPanel skepticBody;
    string skepticKey;

    bool SkepticKnown(string key) { return skepticRuns.ContainsKey(key); }

    // Text tlačítka u session = stav kontroly. Je i v podpisu řádku (Pult.cs PultItems), takže se řádek po změně překreslí.
    string SkepticLabel(string key) {
        SkepticRun run;
        if(skepticRuns==null || !skepticRuns.TryGetValue(key,out run)) return T("Prověřit");
        return run.Running?T("Prověřuji…"):run.Error.Length>0?T("Kontrola selhala"):T("Výsledek kontroly ({0})",run.Findings.Count);
    }

    // Běžící kontrola má na tlačítku místo nápisu hodiny s časem; kliknout jde dál (otevře okno kontroly).
    void SkepticWait(Button b,string key) {
        SkepticRun run;
        if(skepticRuns.TryGetValue(key,out run) && run.Running) b.Content=WaitSmall(T("Prověřuji…"),run.Started,b.Foreground,b.FontSize);
    }

    void ShowSkeptic(SessionInfo s) {
        skepticKey=s.Key;
        if(skepticWindow==null) {
            skepticWindow=new Window { Width=760,Height=620,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=PultPaper,ShowInTaskbar=true };
            skepticWindow.Closing+=(sender,e) => { e.Cancel=true;skepticWindow.Hide(); };
            skepticWindow.KeyDown+=(sender,e) => { if(e.Key==Key.Escape) skepticWindow.Hide(); };
            skepticBody=new StackPanel { Margin=new Thickness(14) };
            skepticWindow.Content=new ScrollViewer { Content=skepticBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        }
        skepticWindow.Title=T("Prověřit")+" · "+SessionName(s);
        if(!skepticRuns.ContainsKey(s.Key)) StartSkeptic(s);
        FillSkeptic();
        skepticWindow.Owner=pult!=null && pult.IsVisible?pult:null;
        skepticWindow.Show();skepticWindow.Activate();
        PultFrame();   // tlačítko hned ukáže „Prověřuji…“
    }

    void StartSkeptic(SessionInfo s) {
        string key=s.Key,distro=s.Distro,name=SessionName(s);
        skepticRuns[key]=new SkepticRun { Running=true,Started=DateTime.UtcNow };
        Task.Factory.StartNew(() => RunSkeptic(distro,"skeptik "+key),TaskCreationOptions.LongRunning).ContinueWith(task => skepticWindow.Dispatcher.BeginInvoke((Action)delegate {
            var run=skepticRuns[key]=ParseSkeptic(task.Result);
            string done=run.Error.Length>0?T("Kontrola „{0}“ se nepovedla.",name):T("Kontrola „{0}“ doběhla, nálezů: {1}.",name,run.Findings.Count);
            PultSay(done);
            if(skepticKey==key) FillSkeptic();
            if(!(skepticKey==key && skepticWindow.IsVisible)) SentToast(run.Error.Length>0?"fail":"ok",done,T("Klepni sem a ukážu výsledek."),delegate {
                SessionInfo now;ShowSkeptic(sessions.TryGetValue(key,out now)?now:s);
            });
            PultFrame();
        }));
    }

    // Čas hlídá konektor (skeptik.txt, minut), proto se tu čeká bez limitu.
    static string RunSkeptic(string distro,string arguments) {
        try {
            var info=new ProcessStartInfo("wsl.exe","-d "+distro+" -- bash -lc \"python3 ~/.gothelper/connect.py "+arguments+"\"") {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false) };
            using(var p=Process.Start(info)) {
                string text=p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                return p.ExitCode==0?text:null;
            }
        } catch(System.ComponentModel.Win32Exception) { return null; } catch(InvalidOperationException) { return null; }
    }

    static string SkepticCell(string text) {
        var plain=new StringBuilder();
        for(int i=0;i<text.Length;i++) {
            if(text[i]!='\\' || i+1==text.Length) { plain.Append(text[i]);continue; }
            i++;plain.Append(text[i]=='n'?'\n':text[i]);
        }
        return plain.ToString();
    }

    // Výstup connect.py skeptik: @beh, @nalez, nebo @chyba (skeptik.py lines_of).
    static SkepticRun ParseSkeptic(string text) {
        var run=new SkepticRun();
        foreach(string raw in (text??"").Replace("\r","").Split('\n')) {
            var f=raw.Split('\t').Select(SkepticCell).ToArray();
            if(f[0]=="@chyba" && f.Length>=2) run.Error=f[1];
            else if(f[0]=="@beh" && f.Length>=7) {
                run.Id=f[1];int.TryParse(f[2],out run.Seconds);int.TryParse(f[3],out run.Tokens);int.TryParse(f[4],out run.Dropped);
                run.Cut=f[5]=="1";run.Summary=f[6];
            } else if(f[0]=="@nalez" && f.Length>=9) {
                var found=new SkepticFinding { Weight=f[2],File=f[3],Title=f[5],Quote=f[6],Scenario=f[7],Impact=f[8] };
                int.TryParse(f[1],out found.Number);int.TryParse(f[4],out found.Line);
                run.Findings.Add(found);
            }
        }
        if(run.Id.Length==0 && run.Error.Length==0) run.Error=T("Konektor neodpověděl. Ověř WSL a verzi konektoru.");
        return run;
    }

    static string SkepticMessage(SkepticFinding f) {
        return "Nezávislá kontrola našla: "+f.Title+"\r\n"+f.File+":"+f.Line+"\r\n> "+f.Quote+"\r\n"+f.Scenario.Replace("\n","\r\n")+
            "\r\nNejdřív to ověř. Platí-li to, oprav příčinu; pokud ne, napiš proč.";
    }

    void FillSkeptic() {
        skepticBody.Children.Clear();
        Action<string,Brush,double> say=(text,color,size) => skepticBody.Children.Add(new TextBlock { Text=text,Foreground=color,FontSize=size,
            TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8) });
        Func<string,string,Button> make=(text,tip) => new Button { Content=text,ToolTip=tip,Padding=new Thickness(10,3,10,3),Margin=new Thickness(0,0,6,0),
            HorizontalAlignment=HorizontalAlignment.Left,Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko"),Cursor=Cursors.Hand };
        string key=skepticKey;
        SkepticRun run;
        if(key==null || !skepticRuns.TryGetValue(key,out run)) return;
        if(run.Running) {
            skepticBody.Children.Add(WaitBadge(() => T("Prověřuji…").TrimEnd('…'),run.Started,Brushes.Ivory,false,16));
            say(T("Trvá to pár minut. Okno můžeš zavřít: až kontrola doběhne, ozve se okénko a výsledek zůstane na tlačítku u session."),Brushes.Ivory,14);return;
        }
        if(run.Error.Length>0) say(run.Error,Tone("zmeny-varovani"),14);
        else {
            say(run.Findings.Count==0?T("Nic závažného jsem nenašel. Testy to nenahrazuje."):T("Nálezů: {0}. Může se mýlit, rozhodni u každého.",run.Findings.Count),Brushes.Ivory,15);
            say(run.Summary,Tone("pult-kontext"),13);
            if(run.Cut) say(T("⚠ Změna byla moc velká, celý rozdíl se do kontroly nevešel."),Tone("zmeny-varovani"),12.5);
        }
        foreach(var item in run.Findings) {
            var f=item;
            var card=new StackPanel { Margin=new Thickness(10) };
            Action<string,Brush,string> add=(text,color,font) => {
                var block=new TextBlock { Text=text,Foreground=color,FontSize=13,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,5) };
                if(font!=null) block.FontFamily=new FontFamily(font);
                card.Children.Add(block);
            };
            add(f.Number+". "+f.Title+" ("+f.Weight+")",Brushes.Ivory,null);
            add(f.File+":"+f.Line+"\n"+f.Quote,Tone("zmeny-usek"),"Cascadia Mono, Consolas");
            add(f.Scenario,Tone("pult-kontext"),null);
            add(f.Impact,Tone("pult-kontext"),null);
            var row=new StackPanel { Orientation=Orientation.Horizontal };
            var fix=make(T("K opravě"),T("Nález platí: vloží ho do rozepsané odpovědi této session. Neodešle ho."));
            fix.Click+=delegate { MarkSkeptic(key,run,f,"skutecna");DraftSkeptic(key,f); };
            var no=make(T("Planý poplach"),T("Nález neplatí. Jen se zapíše do vyhodnocení pokusu."));
            no.Click+=delegate { MarkSkeptic(key,run,f,"plana"); };
            row.Children.Add(fix);row.Children.Add(no);
            if(f.Verdict.Length>0) row.Children.Add(new TextBlock { Text=f.Verdict=="skutecna"?T("✓ skutečná chyba"):T("✕ planý poplach"),
                Foreground=Tone("pult-tlumene"),VerticalAlignment=VerticalAlignment.Center });
            card.Children.Add(row);
            skepticBody.Children.Add(new Border { Child=card,Background=PultCard,BorderBrush=PultRim,BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,10) });
        }
        if(run.Error.Length==0) say(T("{0} s · {1} tokenů · vyřazeno bez důkazu: {2}",run.Seconds,run.Tokens,run.Dropped),Tone("pult-tlumene"),12);
        var again=make(T("Prověřit znovu"),T("Nová kontrola současného stavu, zase stojí tokeny."));
        again.Click+=delegate {
            SessionInfo s;
            if(!sessions.TryGetValue(key,out s)) { PultSay(T("Session už skončila."));return; }
            if(s.State!="idle") { PultSay(T("Jde, až session doběhne."));return; }
            StartSkeptic(s);FillSkeptic();PultFrame();
        };
        skepticBody.Children.Add(again);
    }

    void MarkSkeptic(string key,SkepticRun run,SkepticFinding f,string verdict) {
        SessionInfo s;
        if(!sessions.TryGetValue(key,out s)) { PultSay(T("Session už skončila."));return; }
        string distro=s.Distro,arguments="skeptik-verdikt "+run.Id+" "+f.Number+" "+verdict;
        Task.Factory.StartNew(() => RunSkeptic(distro,arguments)).ContinueWith(task => skepticWindow.Dispatcher.BeginInvoke((Action)delegate {
            if(task.Result==null) { PultSay(T("Verdikt se nepodařilo zapsat."));return; }
            f.Verdict=verdict;
            if(skepticKey==key) FillSkeptic();
        }));
    }

    // Do rozepsané odpovědi session; když pole není (čeká na volbu, řádek schovaný), aspoň do schránky.
    void DraftSkeptic(string key,SkepticFinding f) {
        string text=SkepticMessage(f);
        PultRow row;
        if(pult!=null && pultRows.TryGetValue(key,out row) && row.SessionReply && row.Input!=null && row.Input.IsVisible && row.Input.IsEnabled &&
           !row.Input.IsReadOnly && !row.Input.Text.TrimStart().StartsWith("!") && !row.Input.Text.TrimStart().StartsWith("/")) {
            row.Input.AppendText((row.Input.Text.Length>0?"\r\n\r\n":"")+text);
            row.Input.CaretIndex=row.Input.Text.Length;row.Input.ScrollToEnd();
            PultSay(T("Nález je v rozepsané odpovědi, odešli ho z pultu."));
            return;
        }
        try { Clipboard.SetText(text);PultSay(T("Pole odpovědi teď není dostupné, nález je ve schránce.")); }
        catch(System.Runtime.InteropServices.ExternalException) { PultSay(T("Schránka je obsazená. Zkus to znovu.")); }
    }
}
