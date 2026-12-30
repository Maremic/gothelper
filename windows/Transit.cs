using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

// Převod session (Převzít, Navázat, Předat) je vidět (uživatel 28. 12. 2026: „zmizela a najednou se objevila, chybí nám nějaký
// loading feedback“). Od kliknutí, než se nová session ozve, uplyne i půl minuty; stará se mezitím schovala jako předaná a na
// pultu nebylo nic. Teď na jejím místě zůstane svitek s přesýpacími hodinami: co se děje, na který účet a jak dlouho už to trvá.
// Čas běží, protože u čekání nad 10 s samotné točení nestačí (nngroup.com/articles/progress-indicators); procenta neukazujeme,
// konec předem neznáme. Když se nová session neozve, svitek to řekne, místo aby se točil donekonečna.
// Stejně je vidět ukončování (fáze „konci“, 28. 12. 2026: „měl bych vidět aspoň hodinky, jestli to čeká na ukončení, když je
// Abyssa schovaná“): na svitku, na kartě v pultu a na klobouku, dokud session opravdu nezmizí.
// WaitBadge (hodiny + text + čas) je samostatný prvek pro všechna místa, kde se čeká (quest:275): okénko odesílání (PultSent.cs),
// Prověřit, Rozhodit, Komunikace a Přehled dne. Na tlačítko patří WaitButton / WaitButtonDone.
partial class Abyssa {
    sealed class Transit {
        public SessionInfo Old;            // jak session vypadala při kliknutí (svitek ji drží, i když už skončila)
        public string Stage="otevira";     // pise = píše se předávka, otevira = startuje nová session, konci = ukončuje se, chyba = neozvala se
        public string Account="",Problem="",Pane="";   // Account = jméno cílového účtu, když se mění; Pane = panel tmuxu nové session
        public bool Ending;                // jde o ukončení, ne o převod (platí i ve fázi chyba)
        public bool Tasks;                 // nešla ukončit kvůli práci na pozadí: další „Ukončit“ ji ukončí i s ní (TmuxEnd.cs)
        public string Note="";             // proč se čeká (WSL neodpovídá)
        public bool Loose;                 // nová session v okně: panel neznáme, pozná se podle složky
        public DateTime Started,StageAt;
        public HashSet<string> Before;     // session, které už běžely (nástupce mezi nimi není)
    }
    readonly Dictionary<string,Transit> transits=new Dictionary<string,Transit>();
    readonly Dictionary<string,DateTime> arrivals=new Dictionary<string,DateTime>();   // čerstvě ozvaná session chvíli svítí
    const int ArrivalSeconds=8;

    bool InTransit(string key) { Transit t;return transits.TryGetValue(key,out t) && t.Stage!="chyba"; }
    bool Arrived(string key) { DateTime at;return arrivals.TryGetValue(key,out at) && (DateTime.UtcNow-at).TotalSeconds<ArrivalSeconds; }
    // Do podpisu svitku a karty: bez času, jinak by se svitek každou vteřinu přestavěl a hodiny začaly znovu.
    string TransitMark(string key) { Transit t;return transits.TryGetValue(key,out t)?t.Stage+t.Account+t.Problem:Arrived(key)?"nova":""; }

    string ChosenFolder() { var a=ChosenAccount(ReadAccounts());return a!=null?a.Folder:null; }
    // Začátek převodu. Navázání po předávce pokračuje v témže převodu, čas běží od kliknutí.
    void TransitStart(SessionInfo s,string stage,string accountFolder=null) {
        Transit t;DateTime now=DateTime.UtcNow;
        if(!transits.TryGetValue(s.Key,out t) || t.Stage=="chyba") transits[s.Key]=t=new Transit { Started=now };
        t.Old=s;t.Stage=stage;t.StageAt=now;t.Problem="";t.Note="";t.Pane="";t.Loose=false;t.Ending=stage=="konci";
        t.Before=new HashSet<string>(sessions.Keys);
        var account=string.IsNullOrEmpty(accountFolder)?null:ReadAccounts().FirstOrDefault(a => a.Folder==accountFolder);
        t.Account=account!=null && account.Folder!=s.Account?AccountName(account):"";
        reelSignature="";nextReelCheck=0;   // ukázat hned, i pod myší
        reelForce=true;
    }
    // Čeká se na WSL: řekne to na svitku a odpočet do chyby začne znovu. Prázdný text = WSL se ozvalo.
    void TransitNote(string key,string note) { Transit t;if(key!=null && transits.TryGetValue(key,out t) && t.Stage!="chyba") { t.Note=note;t.StageAt=DateTime.UtcNow; } }
    bool EndStopsTasks(string key) { Transit t;return transits.TryGetValue(key,out t) && t.Stage=="chyba" && t.Tasks; }
    void TransitFail(string key,string problem,bool tasks=false) {
        Transit t;
        if(key==null || !transits.TryGetValue(key,out t)) return;
        t.Stage="chyba";t.StageAt=DateTime.UtcNow;t.Problem=problem;t.Tasks=tasks;
        if(!t.Ending) ContinueLog("prevod-chyba",key,problem);   // nepovedené ukončení zapisuje CloseLog (zavirani.log)
    }
    // Řádek do navazovani.log, stejný tvar jako connect.py continue_log: čas, druh, session, podrobnosti. Do 30. 12. 2026 sem Abyssa
    // nepsala a předání, které padlo na WSL, po sobě nenechalo žádnou stopu (quest:273).
    void ContinueLog(string kind,string key,string detail) {
        try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(bridgeDir),"navazovani.log"),ContinueLogLine(DateTime.Now,kind,key,detail),new System.Text.UTF8Encoding(false)); }
        catch(System.IO.IOException) {} catch(UnauthorizedAccessException) {}
    }
    internal static string ContinueLogLine(DateTime at,string kind,string key,string detail) {
        return at.ToString("yyyy-MM-dd HH:mm:ss")+"\t"+kind+"\t"+key.Substring(0,Math.Min(8,key.Length))+"\t"+OneLine(detail).Replace('\t',' ')+"\n";
    }
    void TransitPane(string key,string pane) { Transit t;if(key!=null && transits.TryGetValue(key,out t)) { t.Pane=pane;TransitNote(key,""); } }
    void TransitLoose(string key) { Transit t;if(key!=null && transits.TryGetValue(key,out t)) t.Loose=true; }

    // Každou vteřinu z EndSessions: ozvala se nová session, nebo už je to moc dlouho?
    void TransitTick() {
        WarmEndShells();
        LaunchTick();   // nové session z pultu a z menu: naběhly? (Launch.cs)
        DateTime now=DateTime.UtcNow;
        foreach(string gone in arrivals.Where(a => (now-a.Value).TotalSeconds>ArrivalSeconds).Select(a => a.Key).ToList()) arrivals.Remove(gone);
        foreach(string key in transits.Keys.ToList()) {
            var t=transits[key];
            // Ukončovaná session zmizela ze seznamu = hotovo; nástupce nemá.
            if(t.Ending && !sessions.ContainsKey(key)) { transits.Remove(key);reelSignature="";reelForce=true;continue; }
            var next=t.Ending || t.Stage=="pise"?null:Successor(t.Old,sessions.Values,t.Before,t.Pane,t.Loose);
            // Nepovedený převod zůstane na svitku, dokud s ním něco neuděláš (nový pokus, další práce v session, Uklidit, Ukončit).
            // Dřív po 10 minutách zmizel, a kdo byl pryč od počítače, se o něm nedozvěděl (quest:273).
            SessionInfo live;
            bool keep=!t.Ending && sessions.TryGetValue(key,out live) && live.State=="idle";
            string step=TransitStep(t.Stage,next!=null,(now-t.StageAt).TotalSeconds,keep);
            if(step=="hotovo") { transits.Remove(key);arrivals[next.Key]=now; }
            else if(step=="chyba" && t.Ending) TransitFail(key,T("Session se do minuty neukončila. Podívej se do jejího terminálu."));
            else if(step=="chyba" && t.Stage=="pise") {
                TransitFail(key,T("Předávka se do 15 minut nenapsala. Zkus Předat znovu."));
                // Konektor se o předávce vůbec nedozvěděl: nečekat na ni, ať jde Předat zkusit znovu.
                if(sessions.TryGetValue(key,out live) && live.Handoff.Length==0) handoffRequested.Remove(key);
            }
            else if(step=="chyba") TransitFail(key,T("Nová session se neozvala. Podívej se do svitků a terminálů, jestli neběží; když ne, zkus to znovu."));
            else if(step=="zapomenout") transits.Remove(key);
        }
        HatWaitFrame();
    }
    // Co s převodem. Samostatně kvůli testu (tests/prevod_check.py).
    internal static string TransitStep(string stage,bool arrived,double seconds,bool keep=false) {
        if(arrived) return "hotovo";
        if(stage=="chyba") return seconds>600 && !keep?"zapomenout":"";
        return seconds>(stage=="pise"?900:stage=="konci"?60:180)?"chyba":"";
    }
    // Od kdy říct, že to trvá déle než obvykle.
    internal static bool TransitSlow(string stage,double seconds) { return seconds>(stage=="pise"?180:stage=="konci"?15:45); }
    // Nová session: podle panelu, ve kterém ji Abyssa spustila, podle řetězu (po kom navázala), a u okna podle složky.
    static SessionInfo Successor(SessionInfo old,IEnumerable<SessionInfo> all,HashSet<string> before,string pane,bool loose) {
        var fresh=all.Where(o => o.Key!=old.Key && !before.Contains(o.Key)).ToList();
        return fresh.FirstOrDefault(o => pane.Length>0 && o.TmuxPane==pane && o.Distro==old.Distro) ??
            fresh.FirstOrDefault(o => o.ChainParent.Length>0 && old.Key.StartsWith(o.ChainParent)) ??
            (loose?fresh.FirstOrDefault(o => !string.IsNullOrEmpty(old.Cwd) && o.Cwd==old.Cwd):null);
    }
    // Předaná session se bez otevřeného nástupce mezi svitky neukazuje (Chains.cs); po dobu převodu tu ale být má.
    List<SessionInfo> WithTransits(List<SessionInfo> shown) {
        foreach(var t in transits.Values.OrderByDescending(x => x.Started)) if(!shown.Any(s => s.Key==t.Old.Key)) shown.Insert(0,t.Old);
        return shown;
    }

    string TransitText(Transit t) {
        if(t.Stage=="chyba") return t.Problem;
        if(t.Ending && t.Note.Length>0) return T("Ukončuje se")+" – "+t.Note;
        bool slow=TransitSlow(t.Stage,(DateTime.UtcNow-t.StageAt).TotalSeconds);
        string text=t.Ending?T("Ukončuje se"):t.Stage=="pise"?T("Píše se předávka"):t.Account.Length>0?T("Převádí se na účet {0}",t.Account):T("Otevírá se nová session");
        return text+(t.Note.Length>0?" – "+t.Note:slow?" – "+T("trvá to déle než obvykle"):"");
    }
    UIElement TransitView(string key,Brush ink) {
        Transit t;
        if(transits.TryGetValue(key,out t)) return WaitBadge(() => TransitText(t),t.Started,ink,t.Stage=="chyba");
        if(Arrived(key)) return new TextBlock { Text=T("✓ Převod hotový, pokračuje tady"),FontSize=12.5,FontWeight=FontWeights.SemiBold,Foreground=ink,Margin=new Thickness(15,3,0,0) };
        return null;
    }

    // Hodiny na klobouku schované Abyssy: svitky tam být nemusí a pult je zavřený, jinak by nebylo poznat, že se něco děje.
    Border hatWait;
    UIElement HatWait() {
        var ink=Tone("svitek-inkoust");
        hatWait=new Border { Child=Hourglass(ink),Background=Tone("svitek-papir"),BorderBrush=Tone("svitek-okraj"),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(6),Padding=new Thickness(4,3,4,3),Visibility=Visibility.Collapsed };
        Canvas.SetLeft(hatWait,2);Canvas.SetTop(hatWait,54);
        return hatWait;
    }
    // Z TransitTick každou vteřinu; bublina po najetí řekne, co přesně běží a jak dlouho.
    void HatWaitFrame() {
        if(hatWait==null) return;
        var running=transits.Values.Where(t => t.Stage!="chyba").ToList();
        hatWait.Visibility=running.Count>0?Visibility.Visible:Visibility.Collapsed;
        if(running.Count>0) hatWait.ToolTip=string.Join("\n",running.Select(t => SessionName(t.Old)+": "+TransitText(t)+" · "+WaitTime((DateTime.UtcNow-t.Started).TotalSeconds)));
    }

    // ---- čekání: přesýpací hodiny, text a běžící čas ----
    // Tlačítko, které spustilo něco delšího: místo nápisu hodiny a běžící čas. Schválně se nevypíná přes IsEnabled – vypnuté tlačítko
    // Windows přebarví do šedé a světlé písmo by na ní nebylo čitelné. Kliknout ani dojít na něj klávesou stejně nejde.
    static void WaitButton(Button b,string text) {
        b.IsHitTestVisible=false;b.Focusable=false;
        b.Content=WaitSmall(text,DateTime.UtcNow,b.Foreground,b.FontSize);
    }
    static void WaitButtonDone(Button b,object content) { b.IsHitTestVisible=true;b.Focusable=true;b.Content=content; }
    // Malé hodiny do řádku nebo tlačítka. Tři tečky na konci textu nahrazuje běžící čas.
    static FrameworkElement WaitSmall(string text,DateTime started,Brush ink,double size) {
        string label=text.TrimEnd('…');
        var badge=(FrameworkElement)WaitBadge(() => label,started,ink,false,size,.85);
        badge.Margin=new Thickness(0);
        return badge;
    }
    static UIElement WaitBadge(Func<string> text,DateTime started,Brush ink,bool failed,double size=12.5,double glass=1.35,double width=240) {
        var label=new TextBlock { FontSize=size,FontWeight=FontWeights.SemiBold,Foreground=ink,TextWrapping=TextWrapping.Wrap,MaxWidth=width,
            VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(7,0,0,0) };
        Action write=delegate { label.Text=text()+(failed?"":" · "+WaitTime((DateTime.UtcNow-started).TotalSeconds)); };
        write();
        var line=new StackPanel { Orientation=Orientation.Horizontal,Margin=new Thickness(2,4,0,2) };
        line.Children.Add(failed?new TextBlock { Text="⚠",FontSize=15,Foreground=ink }:Hourglass(ink,glass));
        line.Children.Add(label);
        if(!failed) {
            // Čas běží jen, dokud je prvek vidět; po přestavění svitku starý zmizí i s časovačem.
            var tick=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
            tick.Tick+=delegate { write(); };
            line.Loaded+=delegate { tick.Start(); };line.Unloaded+=delegate { tick.Stop(); };
        }
        return line;
    }
    internal static string WaitTime(double seconds) {
        int s=Math.Max(0,(int)seconds);
        return s<60?s+"\u00a0s":s/60+"\u00a0min\u00a0"+s%60+"\u00a0s";   // pevné mezery: čas se nezalomí
    }
    // Kreslené v barvě písma, takže sedí na pergamen, tmavý pult i technický vzhled. Písek přeteče a hodiny se otočí.
    // S vypnutými animacemi ve Windows (CalmMotion) stojí a pohyb ukazuje jen běžící čas.
    static UIElement Hourglass(Brush ink,double size=1.35) {
        var box=new Canvas { Width=14,Height=18,LayoutTransform=new ScaleTransform(size,size),RenderTransformOrigin=new Point(.5,.5),VerticalAlignment=VerticalAlignment.Center };
        Func<string,ScaleTransform,double,Path> sand=(data,scale,opacity) => new Path { Data=Geometry.Parse(data),Fill=ink,Opacity=opacity,RenderTransform=scale };
        var above=new ScaleTransform(1,1,7,9);var below=new ScaleTransform(1,0,7,16);   // horní písek mizí k hrdlu, dolní roste ode dna
        box.Children.Add(sand("M3,3 L11,3 L7,9 Z",above,.75));
        box.Children.Add(sand("M7,9 L11,16 L3,16 Z",below,.75));
        box.Children.Add(new Path { Data=Geometry.Parse("M1,1 L13,1 M1,17 L13,17 M2.5,1 L2.5,3 L7,9 L2.5,15 L2.5,17 M11.5,1 L11.5,3 L7,9 L11.5,15 L11.5,17"),Stroke=ink,StrokeThickness=1.4 });
        if(CalmMotion) { above.ScaleY=.5;below.ScaleY=.5;return box; }
        var turn=new RotateTransform();box.RenderTransform=turn;
        Func<double,double,double,double,DoubleAnimationUsingKeyFrames> run=(from,to,start,end) => {
            var a=new DoubleAnimationUsingKeyFrames { Duration=TimeSpan.FromSeconds(2.6),RepeatBehavior=RepeatBehavior.Forever };
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(start))));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(to,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(end))));
            return a;
        };
        // 2 s teče písek, 0,6 s se hodiny otáčejí; po otočení o 180° vypadají stejně jako na začátku.
        box.Loaded+=delegate {
            above.BeginAnimation(ScaleTransform.ScaleYProperty,run(1,0,0,2));
            below.BeginAnimation(ScaleTransform.ScaleYProperty,run(0,1,0,2));
            turn.BeginAnimation(RotateTransform.AngleProperty,run(0,180,2,2.6));
        };
        box.Unloaded+=delegate {
            above.BeginAnimation(ScaleTransform.ScaleYProperty,null);below.BeginAnimation(ScaleTransform.ScaleYProperty,null);turn.BeginAnimation(RotateTransform.AngleProperty,null);
        };
        return box;
    }
}
