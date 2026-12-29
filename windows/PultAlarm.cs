using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

// Pruh „co teď hoří“ a svítící rám pracující session (návrh schválený 27. 12. 2026).
// Proč: při více session se pult četl odshora dolů, než bylo jasné, co spěchá, a session, která zrovna pracuje, v něm vidět nebyla.
//  • Pruh nahoře ukáže jen JEDNU, nejhorší věc: spadla → zasekla se → čeká na povolení → ptá se → došel limit účtu. Ostatní jsou
//    pod „+N další“, „Ukázat“ skočí na kartu. V „Po jednom“ ostatní vypisuje řádek fronty (PultQueueLine), pruh je neopakuje.
//  • Ve velínu leží karta čekající session vlevo (VelinQueue.cs). Pruh proto ukáže jen ty, na jejichž kartu teď nevidíš (odrolovaná,
//    schovaná filtrem projektu); když je vidíš všechny, pruh není (dřív tam byla každá věc dvakrát, 28. 12. 2026).
//  • Když nic nehoří, zbude jeden tichý řádek: kolik session pracuje a kolik čeká (pořád stejná prosba, uspaná, doběhlí pomocníci).
//  • Session, která pracuje, má vlastní kartu se svítícím rámem, hned za povoleními (v „Po jednom“ pod tou, kterou řešíš). Nebliká; po skončení pomalu zhasne. Ve velínu
//    má každá pracující svitek, tam svítí ten. Vypnuté animace ve Windows nebo tichá technická verze = jen linka bez záře.
//  • Barva rámu: „stav-pracuje“ (Tones.cs, skin.txt, barvy.txt).
partial class Abyssa {
    // ---- co je nejhorší ----
    const int AlarmFailed=0,AlarmStuck=1,AlarmPermission=2,AlarmQuestion=3,AlarmLimit=4,AlarmNone=9;
    sealed class Alarm { public PultItem Item; public int Rank; public string Title,Detail; }

    int AlarmRank(PultItem i) {
        var s=i.Session;
        if(i.Ask!=null) return IsPermItem(i)?AlarmPermission:AlarmQuestion;
        if(s==null || s.Asleep || i.Stable.StartsWith("helpers|")) return AlarmNone;
        if(Health(s)!=null) return AlarmStuck;
        if(s.State=="waiting") return AlarmPermission;
        if(s.State!="idle") return AlarmNone;
        if(s.FailKind.Length>0) return s.FailKind=="rate_limit"?AlarmLimit:AlarmFailed;
        return s.BriefKind=="question" && !s.BriefRepeat?AlarmQuestion:AlarmNone;
    }
    // Nejhorší první, mezi stejně vážnými ta, která čeká nejdéle.
    List<Alarm> Alarms(List<PultItem> items) {
        return items.Select(i => new Alarm { Item=i,Rank=AlarmRank(i) }).Where(a => a.Rank!=AlarmNone)
            .OrderBy(a => a.Rank).ThenBy(a => a.Item.Since).Select(AlarmWords).ToList();
    }
    Alarm AlarmWords(Alarm a) {
        var s=a.Item.Session;var ask=a.Item.Ask;
        string name=s!=null?SessionName(s):ask.Folder.Length>0?ask.Folder:T("otázka");
        string wait=Lasted(a.Item.Since),about="";
        if(a.Rank==AlarmFailed) { a.Title=T("Spadla: {0}",name);about=s.BriefQuestion; }
        else if(a.Rank==AlarmStuck) { a.Title=Health(s).Kind=="loop"?T("Točí se v kruhu: {0}",name):T("Zasekla se: {0}",name);about=Health(s).Text; }
        else if(a.Rank==AlarmLimit) { a.Title=T("Došel limit účtu: {0}",name);about=s.BriefQuestion; }
        else {
            a.Title=wait.Length>0?T("{0} čeká {1}",name,wait):T("{0} čeká na tebe",name);
            string first=ask!=null?ask.Question.Split('\n')[0]:s.BriefQuestion;
            about=a.Rank==AlarmQuestion?T("ptá se: {0}",first):ask!=null?T("chce povolení: {0}",first):T("volba v terminálu");
        }
        a.Detail=Short(about,160)+" · "+T("od {0}",a.Item.Since.ToLocalTime().ToString("HH:mm"));
        return a;
    }
    // Jak dlouho: „12 min“, „3 h“, „2 d“; pod minutu nic.
    internal static string Lasted(DateTime utc) {
        double minutes=(DateTime.UtcNow-utc).TotalMinutes;
        return minutes<1?"":minutes<60?T("{0} min",(int)minutes):minutes<48*60?T("{0} h",(int)(minutes/60)):T("{0} d",(int)(minutes/1440));
    }
    static string CalmText(int working,int waiting) {
        string text=T("Nic nehoří");
        if(working>0) text+=" · "+(working>1 && working<5?T("pracují {0} session",working):T("pracuje {0} session",working));
        if(waiting>0) text+=" · "+T("čeká {0}",waiting);
        return text;
    }

    // ---- pruh ----
    StackPanel pultAlarm;
    TextBlock pultHead;        // nadpis „Kdo na tebe čeká“; ve velínu ho má rám se svitky vlevo, tady by zbyl podruhé
    bool pultAlarmOpen;        // rozbalené „+N další“
    string pultAlarmSignature;
    UIElement BuildPultAlarm() { return pultAlarm=new StackPanel { Margin=new Thickness(12,4,12,6) }; }

    // Z PultFrame každou sekundu; přestaví se, jen když se změní text. shown = karty, které jsou v pultu právě vidět.
    void PultAlarmFrame(List<PultItem> items,List<PultItem> shown,bool oneByOne) {
        if(pultAlarm==null) return;
        var alarms=Alarms(items);
        int all=alarms.Count;
        if(QueueInScrolls) alarms.RemoveAll(a => CardInSight(a.Item.Key));
        var head=QueueInScrolls?Visibility.Collapsed:Visibility.Visible;
        if(pultHead!=null && pultHead.Visibility!=head) pultHead.Visibility=head;
        bool seen=all>0 && alarms.Count==0;   // čekají, ale karty všech máš na očích
        if(pultAlarm.Visibility!=(seen?Visibility.Collapsed:Visibility.Visible)) pultAlarm.Visibility=seen?Visibility.Collapsed:Visibility.Visible;
        if(seen) { pultAlarmSignature=null;pultAlarmOpen=false;pultAlarm.Children.Clear();return; }
        int working=sessions.Values.Count(s => s.State=="working" || s.State=="background");
        string calm=CalmText(working,items.Count(i => i.Order!=3 || i.Session!=null && i.Session.BriefRepeat));
        var others=oneByOne?new List<Alarm>():alarms.Skip(1).ToList();
        bool jump=alarms.Count>0 && !(shown.Count==1 && shown[0].Key==alarms[0].Item.Key);   // jediná karta na očích: není kam skákat
        string signature=alarms.Count==0?calm:string.Join("\n",alarms.Take(1).Concat(others).Select(a => a.Rank+a.Item.Key+a.Title+a.Detail))+pultAlarmOpen+jump;
        if(signature==pultAlarmSignature) return;
        pultAlarmSignature=signature;
        pultAlarm.Children.Clear();
        if(alarms.Count==0) {
            pultAlarmOpen=false;
            var line=new TextBlock { FontSize=12.5,Foreground=PultDim,TextTrimming=TextTrimming.CharacterEllipsis };
            line.Inlines.Add(new System.Windows.Documents.Run("✓ ") { Foreground=Tone("stav-hotovo"),FontWeight=FontWeights.Bold });
            line.Inlines.Add(new System.Windows.Documents.Run(calm));
            pultAlarm.Children.Add(new Border { Child=line,Padding=new Thickness(4,1,4,4),BorderThickness=new Thickness(0,0,0,1),BorderBrush=Faded(PultRim,0x80) });
            return;
        }
        var worst=alarms[0];
        var tone=ItemTone(worst.Item);
        var row=new DockPanel();
        var mark=new Border { Width=24,Height=24,CornerRadius=new CornerRadius(12),Background=tone,Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center,
            Child=new TextBlock { Text=worst.Rank==AlarmQuestion?"?":"!",FontSize=15,FontWeight=FontWeights.Bold,Foreground=Tone("pult-hlubina"),
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center } };
        row.Children.Add(mark);
        if(jump) {
            string key=worst.Item.Key;
            var show=new Button { Content=T("Ukázat"),ToolTip=T("Skočí na její kartu; rozepsané odpovědi zůstanou."),Padding=new Thickness(10,3,10,3),Margin=new Thickness(8,0,0,0),
                Cursor=Cursors.Hand,VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.Ivory,Background=Tone("pult-tlacitko-silne"),BorderBrush=PultRim };
            show.Click+=delegate { PultReveal(key); };
            DockPanel.SetDock(show,Dock.Right);row.Children.Add(show);
        }
        if(others.Count>0) {
            var more=new TextBlock { Text=(others.Count<5?T("+{0} další",others.Count):T("+{0} dalších",others.Count))+(pultAlarmOpen?" ▴":" ▾"),FontSize=12.5,Foreground=PultDim,Background=Brushes.Transparent,
                Cursor=Cursors.Hand,Padding=new Thickness(6,4,0,4),VerticalAlignment=VerticalAlignment.Center,ToolTip=T("Rozbalí ostatní, kdo na tebe čekají, od nejvážnějšího.") };
            more.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e) { e.Handled=true;pultAlarmOpen=!pultAlarmOpen;PultFrame(); };
            DockPanel.SetDock(more,Dock.Right);row.Children.Add(more);
        } else pultAlarmOpen=false;
        var words=new StackPanel { VerticalAlignment=VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text=worst.Title,FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Brushes.Ivory,TextTrimming=TextTrimming.CharacterEllipsis });
        words.Children.Add(new TextBlock { Text=worst.Detail,FontSize=12,Foreground=PultDim,TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=worst.Detail });
        row.Children.Add(words);
        var box=new StackPanel();box.Children.Add(row);
        if(pultAlarmOpen) foreach(var a in others) box.Children.Add(AlarmLine(a));
        pultAlarm.Children.Add(new Border { Child=box,Padding=new Thickness(9,7,9,7),CornerRadius=new CornerRadius(5),BorderBrush=tone,BorderThickness=new Thickness(1.5),Background=Faded(tone,0x2C) });
    }
    // Je karta mezi svitky vidět, aspoň její vršek (kdo a na co se ptá)? Nejistota = není: raději pruh navíc než ztracená prosba.
    bool CardInSight(string key) {
        PultRow row;
        if(!pultRows.TryGetValue(key,out row) || !row.View.IsVisible) return false;
        if(!row.View.IsArrangeValid || row.View.ActualHeight<=0) return true;   // právě přibyla a ještě se rozkládá; za vteřinu se ptá znovu
        DependencyObject up=row.View;
        while(up!=null && !(up is ScrollViewer)) up=VisualTreeHelper.GetParent(up);
        var view=up as ScrollViewer;
        if(view==null) return false;
        double top=row.View.TransformToAncestor(view).Transform(new Point(0,0)).Y;
        return TopInSight(top,row.View.ActualHeight,view.ActualHeight);
    }
    // Okraje sloupce se vytrácejí do ztracena (QuietScroller), proto se spodních 5 % nepočítá.
    internal static bool TopInSight(double top,double height,double room) { return top>=-4 && top+Math.Min(height,48)<=room*.95; }

    UIElement AlarmLine(Alarm a) {
        var text=new TextBlock { FontSize=12.5,Foreground=PultDim,Background=Brushes.Transparent,TextTrimming=TextTrimming.CharacterEllipsis,Cursor=Cursors.Hand,Margin=new Thickness(34,5,0,0),ToolTip=a.Detail };
        text.Inlines.Add(new System.Windows.Documents.Run("● ") { Foreground=ItemTone(a.Item) });
        text.Inlines.Add(new System.Windows.Documents.Run(a.Title) { Foreground=Brushes.Ivory });
        text.Inlines.Add(new System.Windows.Documents.Run("  "+a.Detail));
        string key=a.Item.Key;
        text.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e) { e.Handled=true;PultReveal(key); };
        return text;
    }
    static SolidColorBrush Faded(SolidColorBrush b,byte alpha) { var f=new SolidColorBrush(Color.FromArgb(alpha,b.Color.R,b.Color.G,b.Color.B));f.Freeze();return f; }

    // „Ukázat“ v pruhu: karta do zorného pole. V „Po jednom“ se na ni pult přepne stejně jako klikem ve frontě, ve velínu jde session i na stůl.
    void PultReveal(string key) {
        if(!pultRows.ContainsKey(key)) { projectFilter=null;PultJumpTo(key); }
        PultRow row;
        if(!pultRows.TryGetValue(key,out row)) return;
        row.View.BringIntoView();
        if(QueueInScrolls && DeskTake(key)) return;   // klávesnici dostal terminál na stole
        if(row.Input!=null && row.Input.IsVisible) row.Input.Focus();
    }

    // ---- karty pracujících ----
    sealed class WorkCard { public string Signature; public Border View; public TextBlock Chip,Doing; }
    StackPanel pultWork;
    readonly Dictionary<string,WorkCard> workCards=new Dictionary<string,WorkCard>();
    readonly Dictionary<string,double> workSeen=new Dictionary<string,double>();   // kdy pult naposledy viděl session pracovat (kvůli zhasnutí)

    // Z PultFrame. waiting = klíče, které už kartu mají (nahoře). Ve velínu nic: pracující má svitek.
    void PultWorkFrame(HashSet<string> waiting,bool oneByOne) {
        if(pultWork==null) return;
        var show=VelinDocked?new List<SessionInfo>():WithTransits(sessions.Values.ToList()).Where(s => transits.ContainsKey(s.Key) && !waiting.Contains(s.Key) || (s.State=="working" || s.State=="background") && !waiting.Contains(s.Key) && !QuietWorker(s,null))
            .OrderBy(s => s.PromptStamp).ThenBy(s => s.Key).ToList();
        foreach(string key in workCards.Keys.Where(k => !show.Any(s => s.Key==k)).ToList()) workCards.Remove(key);
        foreach(var s in show) {
            bool window=CanShowTerminal(s),glows=s.State=="working";
            string signature=SessionName(s)+"|"+glows+"|"+window+"|"+oneByOne+"|"+violetVisit+"|"+s.Account+"|"+TransitMark(s.Key);
            WorkCard card;
            if(!workCards.TryGetValue(s.Key,out card) || card.Signature!=signature) workCards[s.Key]=card=BuildWorkCard(s,signature,window,oneByOne);
            if(transits.ContainsKey(s.Key)) { card.Chip.Text=T(transits[s.Key].Ending?(InTransit(s.Key)?"ukončuje se":"ukončit se nepovedlo"):InTransit(s.Key)?"převádí se":"převod se nepovedl");card.Doing.Text="";continue; }
            // Text se mění co pár vteřin; karta se kvůli němu nepřestavuje, ať tlačítko nezmizí pod myší.
            string lasted=s.PromptStamp>0?Lasted(new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(s.PromptStamp)):"";
            card.Chip.Text=(glows?T("pracuje"):SessionStateText(s))+(lasted.Length>0?" · "+lasted:"");
            string doing=glows?SessionStateText(s):"";
            card.Doing.Text=doing+(doing.Length>0 && s.Prompt.Length>0?" · ":"")+(s.Prompt.Length>0?"„"+Short(s.Prompt,140)+"“":"");
        }
        var views=show.Select(s => (UIElement)workCards[s.Key].View).ToList();
        if(pultWork.Children.Cast<UIElement>().SequenceEqual(views)) return;
        pultWork.Children.Clear();
        foreach(var view in views) pultWork.Children.Add(view);
    }
    // Kam mezi karty patří pracující: za povolení, před otázky a hotové. Karta, do které píšeš, drží místo nahoře.
    int WorkPlace(List<PultItem> items,bool oneByOne) {
        if(oneByOne) return items.Count;
        PultRow row;
        bool typing=items.Count>0 && pultRows.TryGetValue(items[0].Key,out row) && row.Input!=null && (row.Input.IsKeyboardFocusWithin || row.Input.Text.Length>0);
        return Math.Max(items.FindLastIndex(i => i.Order==0)+1,typing?1:0);
    }
    bool CanShowTerminal(SessionInfo s) { IntPtr own;return sessionHosts.TryGetValue(s.Key,out own) && IsWindow(own); }

    WorkCard BuildWorkCard(SessionInfo s,string signature,bool window,bool brief) {
        var tone=Tone("stav-pracuje");
        var card=new WorkCard { Signature=signature };
        var head=new WrapPanel();
        var project=ProjectOf(s);
        if(project!=null) head.Children.Add(ProjectSeal(project,20));
        var badge=AccountBadge(s,true);
        if(badge!=null) head.Children.Add(badge);
        var part=ChainTag(s,12);
        if(part!=null) head.Children.Add(part);
        string name=ChainTitle(s);
        head.Children.Add(new TextBlock { Text=name.Length>0?name:"session",FontWeight=FontWeights.Bold,FontSize=15,Foreground=Brushes.Ivory,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0) });
        card.Chip=new TextBlock { FontWeight=FontWeights.SemiBold,FontSize=12,Foreground=tone };
        head.Children.Add(new Border { Child=card.Chip,CornerRadius=new CornerRadius(9),Padding=new Thickness(8,1,8,2),VerticalAlignment=VerticalAlignment.Center,
            Background=Faded(tone,0x30),BorderBrush=tone,BorderThickness=new Thickness(1) });
        card.Doing=new TextBlock { FontSize=13,Foreground=Tone("pult-kontext"),TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,5,0,1) };
        var body=new StackPanel();body.Children.Add(head);
        var transit=TransitView(s.Key,Tone("pult-kontext"));
        if(transit!=null) body.Children.Add(transit);   // přesýpací hodiny převodu (Transit.cs)
        body.Children.Add(card.Doing);
        if(!brief) {   // „Po jednom“ má být klid: jen kdo a co dělá
            var buttons=new WrapPanel { Margin=new Thickness(0,6,0,0) };
            string key=s.Key;
            Action<string,string,Action> add=(text,tip,act) => {
                var b=new Button { Content=text,ToolTip=tip,Padding=new Thickness(7,2,7,2),Margin=new Thickness(0,0,6,2),Cursor=Cursors.Hand,Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko") };
                b.Click+=delegate { act(); };buttons.Children.Add(b);
            };
            if(window) add(T("Terminál"),T("Přepnout do okna session"),delegate { FocusSession(key); });
            add(T("Změny"),T("Co session změnila v repu (diff proti stavu, kdy na něj poprvé sáhla) – jen pro čtení, bez PhpStormu."),delegate { SessionInfo now;if(sessions.TryGetValue(key,out now)) ShowChanges(now); });
            body.Children.Add(buttons);
        }
        card.View=new Border { Child=body,Background=PultCard,CornerRadius=new CornerRadius(5),Padding=new Thickness(11,7,10,6),Margin=new Thickness(0,0,0,12),BorderBrush=tone,BorderThickness=new Thickness(3,0,0,0) };
        if(s.State=="working") WorkFrameOn(card.View);   // „čeká na agenty“ rám nemá: sama teď nic nedělá
        return card;
    }

    // ---- svítící rám ----
    // Vypnuté animace ve Windows (Nastavení → Usnadnění → Vizuální efekty → Efekty animace, bývá i přes vzdálenou plochu). Platí i pro postavu,
    // chapadla a kostěné ruce: jsou vidět, ale stojí, přeskok je hned na místě a z okrajů se nic nesune. Změna platí hned.
    static bool CalmMotion { get { return calmForced ?? !SystemParameters.ClientAreaAnimation; } }
    internal static bool? calmForced=null;   // nastavují jen testy; null = podle Windows
    // Hodiny ozdobného pohybu (dech, houpání, vlnění): v klidu stojí na nule, takže každá vlna drží jednu pózu.
    double MotionNow { get { return CalmMotion?0:Now; } }
    void WorkFrameOn(Border card) {
        card.BorderBrush=Tone("stav-pracuje");card.BorderThickness=new Thickness(2);
        card.Effect=WorkGlow();
    }
    Effect WorkGlow() {
        return CalmMotion?null:TechScrollGlow(new DropShadowEffect { BlurRadius=16,ShadowDepth=0,Opacity=.75,Color=Tone("stav-pracuje").Color });
    }
    readonly HashSet<Border> glowFading=new HashSet<Border>();   // QueueGlow jim zatím záři nebere ani nemění
    // Session právě doběhla: její nová karta ještě chvíli svítí a pomalu zhasne.
    void WorkGlowOut(Border card) {
        var glow=WorkGlow() as DropShadowEffect;
        if(glow==null) return;
        card.Effect=glow;glowFading.Add(card);
        var fade=new DoubleAnimation(glow.Opacity,0,TimeSpan.FromSeconds(2.5));
        fade.Completed+=delegate { glowFading.Remove(card);if(card.Effect==glow) card.Effect=null; };
        glow.BeginAnimation(DropShadowEffect.OpacityProperty,fade);
    }
    // Z PultFrame po poskládání karet: kdo pracoval před chvílí (ne když byl pult mezitím zavřený) a teď má kartu, ten zhasíná.
    void WorkEndFrame(List<PultItem> shown) {
        foreach(var i in shown) {
            double seen;PultRow row;
            if(i.Session==null || i.Session.State=="working" || !workSeen.TryGetValue(i.Key,out seen)) continue;
            if(Now-seen<3 && pultRows.TryGetValue(i.Key,out row)) WorkGlowOut(row.View);
        }
        workSeen.Clear();
        foreach(var s in sessions.Values) if(s.State=="working") workSeen[s.Key]=Now;
    }
}
