using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

// Abyssa průvodce (uživatel 3. 12. 2026: „víc interagovat s Abyssou, co mi postupně prezentuje, co je třeba, co povolit,
// co zamítnout, udržuje přehled o kontextu a kdy co přepnout, aby hlídala kredity“).
// Rady se řadí do fronty a Abyssa je ukazuje po jedné v malé kartě vedle sebe (nebo vedle klobouku, když je schovaná):
// text, tlačítka s akcí (Přepnout, Předat…), „Později“ (za 20 min znovu) a „✕“ (dnes už ne). Karta nekrade klávesnici.
// Každá rada má klíč, takže se stejná věc neopakuje; když pomine (session skončila, kontext klesl), zmizí sama.
//
// Zdroje rad (každý je jedna metoda Guide…, volá je GuideFrame jednou za pár sekund):
// - kontext session (statusline → context-<key>.txt): od ContextWarn % (kontext_prah) nabídne Předat, od ContextHigh důrazněji;
//   s predat_samo = provadet předávají session samy a rada se ukáže až od ContextHigh,
// - kredity (limits.txt jako lucerna): 5h okno skoro pryč → lehčí úkoly / méně pomocníků do obnovy;
//   týdenní tempo: když při dnešní spotřebě limit dojde před obnovou, řekne kdy.
// Další zdroje (povolení z karty, srážky session v jednom repu, tipy k nástrojům) se přidávají sem.
partial class Abyssa {
    // Práh kontextu = kontext_prah v navazovani.txt (stejný čte konektor; rozhodnutí 9. 12. 2026: předávat mnohem dřív než na 70 %,
    // dlouhá session pálí kredity – každé kolo posílá celý kontext znovu). ContextHigh = o kontext_ptat_navic bodů výš (výchozí 20). Soubor se čte nejvýš 1× za 30 s.
    // Výchozí 20 % (rozhodnutí 9. 12. 2026, s řetězem kontextu: předávka je krátká a detail zůstává ve složce řetězu, tak se vyplatí navazovat často).
    int contextWarn=20,contextAskExtra=20; bool handoffAlone; DateTime contextWarnRead=DateTime.MinValue;
    int ContextWarn { get { ReadContextSettings();return contextWarn; } }
    // Předává se bez ptaní? (konektor auto_handoff: predat_samo i nova_session = provadet). Pak se rada ukáže až od ContextHigh.
    bool HandoffAlone { get { ReadContextSettings();return handoffAlone; } }
    void ReadContextSettings() {
        if(DateTime.Now-contextWarnRead>TimeSpan.FromSeconds(30)) {
            contextWarnRead=DateTime.Now;
            try {
                // Chybějící řádek = stejná výchozí hodnota jako v konektoru (CONTINUE_DEFAULT, continue_settings).
                string alone="provadet",open="navrhnout";
                foreach(var line in File.ReadAllLines(Path.Combine(Path.GetDirectoryName(bridgeDir),"navazovani.txt"))) {
                    var m=System.Text.RegularExpressions.Regex.Match(line.Split('#')[0],@"^\s*(\w+)\s*=\s*(\w+)");
                    if(!m.Success) continue;
                    string name=m.Groups[1].Value.ToLowerInvariant(),word=m.Groups[2].Value.ToLowerInvariant().Replace('á','a').Replace('ě','e').Replace('é','e');
                    int v;bool number=int.TryParse(word,out v);
                    if(name=="kontext_prah" && number) contextWarn=Math.Max(5,Math.Min(95,v));
                    else if(name=="kontext_ptat_navic" && number) contextAskExtra=Math.Max(0,Math.Min(95,v));
                    else if(name=="predat_samo") alone=word;
                    else if(name=="nova_session") open=word;
                }
                handoffAlone=alone=="provadet" && open=="provadet";
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
    }
    int ContextHigh { get { return Math.Min(95,ContextWarn+contextAskExtra); } }
    const double FiveWarn=80, SnoozeMinutes=20;

    sealed class GuideHint {
        public string Key,Text;
        public int Priority;               // vyšší = dřív
        public List<KeyValuePair<string,Action>> Actions=new List<KeyValuePair<string,Action>>();
        public bool Seen;
    }
    readonly Dictionary<string,GuideHint> guideHints=new Dictionary<string,GuideHint>();
    readonly Dictionary<string,DateTime> guideSnoozed=new Dictionary<string,DateTime>();
    readonly HashSet<string> guideDismissed=new HashSet<string>(); // „✕“ = dnes už ne (smaže se o půlnoci)
    DateTime guideDay=DateTime.Today;
    double nextGuide;
    Window guideCard;
    StackPanel guidePanel;
    string guideShown="";

    void GuideFrame() {
        if(Now<nextGuide) return;
        nextGuide=Now+3;
        if(guideDay!=DateTime.Today) { guideDay=DateTime.Today;guideDismissed.Clear(); }
        var live=new HashSet<string>();
        GuideContext(live);
        GuideContinue(live);
        GuideCredits(live);
        GuideLogins(live);
        GuideCollisions(live);
        GuideHealth(live);
        GuideProdWatch(live);
        GuideDoctor(live);
        GuideSetup(live);
        GuideHelp(live);
        GuideTips(live);
        // Rady, jejichž důvod pominul, zmizí.
        foreach(var gone in guideHints.Keys.Where(k => !live.Contains(k)).ToList()) guideHints.Remove(gone);
        ShowGuide();
    }
    // Přidá nebo obnoví radu; vrací false, když ji uživatel odložil nebo zavřel.
    GuideHint Hint(HashSet<string> live,string key,int priority,string text) {
        live.Add(key);
        DateTime until;
        if(guideDismissed.Contains(key) || (guideSnoozed.TryGetValue(key,out until) && DateTime.Now<until)) return null;
        GuideHint hint;
        if(!guideHints.TryGetValue(key,out hint)) { hint=new GuideHint { Key=key };guideHints[key]=hint; }
        hint.Priority=priority;hint.Text=text;hint.Actions.Clear();
        return hint;
    }

    // ---- Claude chce navázat v nové session (mcp__gothelper__continue, navazovani.txt: nova_session = navrhnout) ----
    void GuideContinue(HashSet<string> live) {
        foreach(string key in continueOffered.ToList()) {
            SessionInfo s;
            string path=Path.Combine(bridgeDir,"continue-"+key+".txt");
            if(!sessions.TryGetValue(key,out s) || !File.Exists(path)) { continueOffered.Remove(key);continue; }
            string[] wish=ReadMarker("continue-"+key+".txt");
            var hint=Hint(live,"cont-"+key,85,ScrollLabel(s)+" chce navázat v nové session"+(wish.Length>1 && wish[1].Trim().Length>0?": "+wish[1].Trim():"")+
                ". Předávku napsal sám.");
            if(hint==null) continue;
            hint.Actions.Add(new KeyValuePair<string,Action>("Navázat",delegate {
                try { File.Delete(path); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                continueOffered.Remove(key);
                SessionInfo info; if(sessions.TryGetValue(key,out info) && !TryContinueHere(info)) StartContinuation(info); }));
            hint.Actions.Add(new KeyValuePair<string,Action>("Ne",delegate {
                try { File.Delete(path); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                continueOffered.Remove(key); }));
        }
    }

    // ---- kontext session ----
    void GuideContext(HashSet<string> live) {
        foreach(var s in sessions.Values) {
            if(s.Context<ContextWarn || s.Handed || s.Handoff=="writing" || handoffRequested.Contains(s.Key)) continue;
            bool high=s.Context>=ContextHigh;
            // Předává-li Abyssa sama (28. 12. 2026: „ptát se jen u těch, co to hodně překročí“), rada patří jen přerostlým session.
            // Hotová nemá co předat; napíše-li jí uživatel znovu, dostane připomínku od konektoru (context_note).
            if(HandoffAlone && (!high || (s.State=="idle" && s.BriefKind=="done"))) continue;
            // Klíč podle prahu: po „✕“ u 70 % se rada ozve znovu, až session přejde 85 %.
            var hint=Hint(live,"ctx-"+s.Key+(high?"-high":""),high?80:60,
                ScrollLabel(s)+": kontext "+s.Context+" %."+(high?" Brzy ho zkrátí kompaktace a zapomene detaily – teď je čas předat."
                    :" Až dokončí, je dobré předat: nová session začne s předávkou a čistou hlavou."));
            if(hint==null) continue;
            string key=s.Key;
            hint.Actions.Add(new KeyValuePair<string,Action>("Předat",delegate { RequestHandoff(key); }));
            if(sessionHosts.ContainsKey(key)) hint.Actions.Add(new KeyValuePair<string,Action>("Ukázat",delegate { FocusSession(key); }));
        }
    }

    // ---- srážky: dvě session zapisují do jednoho pracovního adresáře ----
    // Konektor to řekne i Claudovi (connect.py collision_warning), tady to vidíš ty a můžeš se přepnout.
    // Place = adresáře, do kterých session poslední 4 h zapisovala ("toplevel|větev|unix čas" oddělené ";"), ne složka, kde
    // začala: dřív to hlásilo srážku u všech session spuštěných v src, i když každá dělala ve svém worktree.
    // Skupiny session, které poslední dobou zapisují do stejného pracovního adresáře (repo nebo worktree).
    sealed class Collision { public string Top,Branch;public List<SessionInfo> Sessions; }
    List<Collision> Collisions() {
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        // Session, která odtud odešla jinam (vlastní worktree), už nekoliduje: platí její poslední místo, starší jen 30 min
        // (stejně jako connect.py collision_warning; uživatel 4. 12. 2026: „pořád si myslí, že běží session ve stejných větvích“).
        var written=sessions.Values.SelectMany(s => {
            var entries=(s.Place??"").Split(';').Select(e => e.Split('|'))
                .Where(p => p.Length==3 && p[2].Length>0 && p[2].All(char.IsDigit) && now-long.Parse(p[2])<4*3600).ToList();
            long latest=entries.Count>0?entries.Max(p => long.Parse(p[2])):0;
            return entries.Where(p => long.Parse(p[2])==latest || now-long.Parse(p[2])<30*60)
                .Select(p => new { Session=s,Top=p[0],Branch=p[1] });
        });
        var list=new List<Collision>();
        foreach(var group in written.GroupBy(w => w.Top)) {
            var members=group.OrderBy(w => w.Session.PromptStamp).ToList();
            if(members.Select(w => w.Session.Key).Distinct().Count()<2) continue;
            list.Add(new Collision { Top=group.Key,Branch=members[0].Branch,Sessions=members.Select(w => w.Session).Distinct().ToList() });
        }
        return list;
    }
    // Svitek „zamotaný“ s jinou session (uživatel 4. 12. 2026: „když budou zamotané nebo budou mít grafickou výstrahu, že pracují
    // na stejném, bude to dostatečný indikátor“). null = session s nikým nekoliduje.
    string CollisionText(SessionInfo s) {
        foreach(var c in Collisions()) {
            if(!c.Sessions.Contains(s)) continue;
            return "🔗 Zamotaná s "+string.Join(", ",c.Sessions.Where(o => o!=s).Select(o => "„"+ScrollLabel(o)+"“"))+
                   " – zapisují do stejného adresáře "+System.IO.Path.GetFileName(c.Top)+(c.Branch.Length>0?" (větev "+c.Branch+")":"")+
                   ". Novější by si měla založit vlastní worktree.";
        }
        return null;
    }
    // Překryv souborů (quest:332): jiná session mění v jiné worktree tytéž soubory, při slučování se potkají. Počítá konektor
    // (connect.py write_overlaps, prekryv-<klíč>.txt), pult jen ukáže 🔀. Druhá session už v pultu není = stará značka, neukáže se.
    // Totéž pro Mac: pult_stav.py overlap_texts; společné příklady tests/pult-stav.
    List<string> OverlapTexts(SessionInfo s) {
        var list=new List<string>();
        foreach(var row in s.Overlaps) {
            SessionInfo other;int count;
            if(!sessions.TryGetValue(row[0],out other)) continue;
            int.TryParse(row[2],out count);
            list.Add(T("„{0}“ (větev {1}): {2}",SessionName(other),row[1],string.Join(", ",row.Skip(3).Take(3)))+(count>3?" "+T("a další {0}",count-3):""));
        }
        return list;
    }
    void GuideCollisions(HashSet<string> live) {
        foreach(var c in Collisions()) {
            var list=c.Sessions;
            var hint=Hint(live,"collide-"+c.Top+"-"+string.Join("+",list.Select(x => x.Key)),90,
                string.Join(" a ",list.Select(x => "„"+ScrollLabel(x)+"“"))+" zapisují do stejného adresáře ("+System.IO.Path.GetFileName(c.Top)+
                (c.Branch.Length>0?", větev "+c.Branch:"")+"). Mohou si přepsat práci – novější by si měla založit vlastní worktree. Claude o tom ví.");
            if(hint==null) continue;
            foreach(var x in list.Where(x => sessionHosts.ContainsKey(x.Key)).Take(2)) {
                string key=x.Key;string label=ScrollLabel(x);
                hint.Actions.Add(new KeyValuePair<string,Action>("Ukázat "+(label.Length>14?label.Substring(0,14)+"…":label),delegate { FocusSession(key); }));
            }
        }
    }

    // ---- kredity ----
    void GuideCredits(HashSet<string> live) {
        ReadLimits();
        Func<DateTime,string> when=t => t.Date==DateTime.Today?t.ToString("H:mm"):t.ToString("ddd H:mm");
        if(fiveUsed>=FiveWarn && fiveReset>DateTime.Now) {
            int running=sessions.Values.Count(s => s.State=="working" || s.State=="background")+sessions.Values.Sum(s => s.Children);
            // Klíč s časem obnovy: v dalším 5h okně se rada může ozvat znovu.
            var fiveHint=Hint(live,"five-"+fiveReset.Ticks,50,"Okno 5 h: "+Math.Round(fiveUsed)+" % kreditů pryč, obnoví se v "+when(fiveReset)+"."+
                (running>1?" Teď běží "+running+" Claudů – do obnovy bych nechala jen to nejdůležitější.":" Do obnovy spíš drobnosti, velké úkoly až potom."));
            OfferOtherAccount(fiveHint,a => a.Five>=0 && a.Five<60);
        }
        // Strážce tempa (U1, connect.py saving_check → tempo.txt): rada s tempem všech účtů a tlačítkem pro úsporný režim.
        // Nastavení (práh, vypnuto / navrhnout / provadet, co režim mění) je v uspora.txt, záznam změn v uspora.log.
        ReadTempo();
        if(tempoMode=="navrh") {
            var hint=Hint(live,"tempo-navrh-"+weekReset.Ticks,65,"Kredity ubývají rychleji, než běží týden: tempo "+TempoText(tempoAll)+" (práh "+TempoText(tempoThreshold)+
                ")"+AccountTempo(CurrentAccountFolder()).Replace(" · tempo",", tento účet")+". Úsporný režim vypne Haiku shrnutí, zkrátí samostatné pokračování a workery pustí na Sonnetu.");
            if(hint!=null) {
                hint.Actions.Add(new KeyValuePair<string,Action>("Zapnout úsporný režim",delegate { SavingMode("zapnout"); }));
                hint.Actions.Add(new KeyValuePair<string,Action>("Nastavení",delegate { OpenBridgeSetting("uspora.txt"); }));
            }
            return;
        }
        if(tempoMode=="zapnuto") {
            var hint=Hint(live,"tempo-zapnuto",20,"Úsporný režim je zapnutý (tempo "+TempoText(tempoAll)+"). Co změnil a kdy, je v uspora.log; vypnutí vrátí původní nastavení.");
            if(hint!=null) hint.Actions.Add(new KeyValuePair<string,Action>("Vypnout úsporný režim",delegate { SavingMode("vypnout"); }));
            return;
        }
        if(tempoAll>=0) return;   // tempo.txt je čerstvé a v normě: stará rada níž by jen opakovala totéž
        // Starší konektor bez tempo.txt: odhad tempa jen pro aktuální účet.
        if(weekUsed>=50 && weekReset>DateTime.Now) {
            // Tempo: kolik % týdne už uběhlo vs. kolik % kreditů je pryč. Když spotřeba předbíhá čas, spočítá, kdy dojdou.
            double elapsed=Math.Max(.5,7-(weekReset-DateTime.Now).TotalDays);
            double perDay=weekUsed/elapsed;
            DateTime empty=DateTime.Now.AddDays((100-weekUsed)/Math.Max(perDay,.1));
            if(empty<weekReset.AddHours(-6))
                OfferOtherAccount(Hint(live,"week-"+weekReset.Ticks+"-"+(weekUsed>=85?"high":"pace"),weekUsed>=85?70:40,
                    "Týden: "+Math.Round(weekUsed)+" % kreditů, obnova "+when(weekReset)+". Při dnešním tempu ("+perDay.ToString("0")+" %/den) dojdou kolem "+when(empty)+
                    " – míň souběžných session nebo menší model na rutinu."),a => a.Week>=0 && a.Week<weekUsed-20);
        }
    }

    // Úsporný režim ručně (connect.py uspora zapnout|vypnout): konektor změní nastavení, zapíše uspora.log a přepočítá tempo.txt.
    void SavingMode(string what) {
        RunConnector("uspora "+what,delegate(List<string> lines,string error) {
            nextTempoRead=0;
            Say(error!=null?"Úsporný režim se nepodařilo přepnout: "+error:what=="zapnout"?"Úsporný režim zapnutý – změny jsou v uspora.log.":"Úsporný režim vypnutý, nastavení je zpátky.");
        });
    }

    // ---- přihlášení účtů ----
    // Claude drží přihlášení ~30 dní od /login (pak znovu dvoufázové ověření). Rada se ozve LoginWarnDays předem,
    // ať to nepřijde uprostřed práce, a taky když je účet odhlášený nebo omylem přihlášený na jiný e-mail (9. 12. 2026).
    // „Přihlásit znovu“ otevře okno s přihlášením přesně toho účtu (Accounts.cs). Seznam účtů se čte jednou za minutu.
    const double LoginWarnDays=3;
    List<ClaudeAccount> loginAccounts=new List<ClaudeAccount>();
    double nextLoginCheck;
    void GuideLogins(HashSet<string> live) {
        if(Now>=nextLoginCheck) { nextLoginCheck=Now+60;loginAccounts=ReadAccounts(); }
        foreach(var account in loginAccounts) {
            var a=account;
            if(a.Email.Length==0 || !AccountNeedsLogin(a)) continue;
            string mail=a.Email.Split('@')[0]+"@";
            bool soon=a.LoggedIn;
            // Klíč se stavem a datem: po novém přihlášení rada zmizí a za měsíc se ozve znovu.
            var hint=Hint(live,"login-"+a.Folder+"-"+a.Current+"-"+a.LoginUntil.Ticks,soon?45:60,
                soon?"Účet "+mail+" bude přihlášený jen do "+a.LoginUntil.ToString("ddd d. M. H:mm")+". Až se ti to hodí, přihlas ho znovu – pak měsíc klid."
                    :"Účet "+mail+AccountLogin(a)+". Nová okna na něm nepůjdou, dokud ho znovu nepřihlásíš.");
            if(hint!=null) hint.Actions.Add(new KeyValuePair<string,Action>("Přihlásit znovu",delegate { OpenAccountLogin(a); }));
        }
    }

    // Druhý účet s volnými kredity: rada nabídne „Přepnout na …“ (nová okna Clauda pak jedou na něm, Accounts.cs).
    // Účet, na kterém právě pracuješ (jeho čísla svítí v lucerně), se nenabízí.
    void OfferOtherAccount(GuideHint hint,Func<ClaudeAccount,bool> roomy) {
        if(hint==null || hint.Actions.Any(x => x.Key.StartsWith("Přepnout"))) return;
        string current=CurrentAccountFolder();
        var other=ReadAccounts().FirstOrDefault(a => a.Folder!=current && a.LoggedIn && roomy(a));
        if(other==null) return;
        string mail=other.Email.Split('@')[0]+"@";
        hint.Actions.Insert(0,new KeyValuePair<string,Action>("Přepnout na "+mail,delegate { ChooseAccount(other); }));
    }

    // ---- karta ----
    void ShowGuide() {
        var next=guideHints.Values.OrderByDescending(h => h.Priority).ThenBy(h => h.Key).FirstOrDefault();
        bool hidden=editing || sessionLocked || cursed;
        if(next==null || hidden) { if(guideCard!=null && guideCard.IsVisible) guideCard.Hide();guideShown="";return; }
        string signature=next.Key+"|"+next.Text+"|"+guideHints.Count+"|"+violetVisit;
        if(signature!=guideShown) { guideShown=signature;BuildGuide(next); }
        if(!guideCard.IsVisible) guideCard.Show();
        PlaceGuide();
        if(!next.Seen) { next.Seen=true;if(witch.IsVisible) jump=Now; }
    }
    void BuildGuide(GuideHint hint) {
        if(guideCard==null) {
            guidePanel=new StackPanel { Width=300 };
            var box=new Border { Child=guidePanel,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(2),Padding=new Thickness(10,7,10,8) };
            guideCard=Layer(box);
            guideCard.SizeToContent=SizeToContent.WidthAndHeight;
        }
        var box2=(Border)guideCard.Content;
        var rim=new SolidColorBrush(violetVisit?Color.FromRgb(150,110,170):Color.FromRgb(120,160,130));
        box2.Background=new SolidColorBrush(violetVisit?Color.FromRgb(34,20,40):Color.FromRgb(14,30,24)); // neprůhledné: svitky pod kartou nesmí prosvítat do textu
        box2.BorderBrush=rim;
        guidePanel.Children.Clear();
        // Hlavička: kdo radí vlevo, zavření ✕ vždy vpravo nahoře (v řadě tlačítek dole se při delších popiscích zalomilo samo na nový řádek).
        var head=new DockPanel();
        guidePanel.Children.Add(head);
        var title=new TextBlock { VerticalAlignment=VerticalAlignment.Center,Text=Jmeno(1)+" radí"+(guideHints.Count>1?" · 1/"+guideHints.Count:""),FontSize=11,
            Foreground=new SolidColorBrush(Color.FromRgb(170,190,175)) };
        // Text rady; každý řádek zvlášť, body „• “ mají odsazené pokračování, ať se dlouhý bod čte jako jeden celek.
        foreach(string line in hint.Text.Split('\n')) {
            bool bullet=line.StartsWith("• ");
            var body=new TextBlock { Text=bullet?line.Substring(2):line,FontSize=13.5,Foreground=Brushes.Ivory,TextWrapping=TextWrapping.Wrap };
            if(!bullet) { body.Margin=new Thickness(0,2,0,2);guidePanel.Children.Add(body);continue; }
            var item=new DockPanel { Margin=new Thickness(0,0,0,2) };
            var dot=new TextBlock { Text="•",FontSize=13.5,Foreground=Brushes.Ivory,Width=12 };
            DockPanel.SetDock(dot,Dock.Left);
            item.Children.Add(dot);item.Children.Add(body);
            guidePanel.Children.Add(item);
        }
        var row=new WrapPanel { Margin=new Thickness(0,4,0,0) };
        Func<string,string,double,Action,Button> button=(label,tip,size,act) => {
            var b=new Button { Content=label,ToolTip=tip,FontSize=size,Padding=new Thickness(8,1,8,1),Margin=new Thickness(0,0,5,0),Cursor=Cursors.Hand,Focusable=false,
                Foreground=Brushes.Ivory,Background=new SolidColorBrush(Color.FromArgb((byte)(size>12?150:60),40,70,55)),BorderBrush=rim };
            b.Click+=delegate { act(); };
            return b;
        };
        string key=hint.Key;
        foreach(var a in hint.Actions) { var act=a.Value;row.Children.Add(button(a.Key,null,13,delegate { act();Dismiss(key,false); })); }
        row.Children.Add(button("Později","Za "+SnoozeMinutes+" min znovu",11.5,delegate { Dismiss(key,true); }));
        var close=button("✕","Dnes už ne",11.5,delegate { Dismiss(key,false); });
        close.Margin=new Thickness(0);
        DockPanel.SetDock(close,Dock.Right);
        head.Children.Add(close);head.Children.Add(title);
        guidePanel.Children.Add(row);
    }
    void Dismiss(string key,bool snooze) {
        if(snooze) guideSnoozed[key]=DateTime.Now.AddMinutes(SnoozeMinutes);else guideDismissed.Add(key);
        guideHints.Remove(key);guideShown="";
        nextGuide=0;
    }
    // Nad Abyssou (nebo nad kloboukem), na straně odvrácené od svitků, ať je nezakrývá.
    void PlaceGuide() {
        double left,top,width,start;
        if(ScrollAnchor(out left,out top,out width,out start)==null) { guideCard.Hide();return; }
        guideCard.UpdateLayout();
        double w=guideCard.ActualWidth,h=guideCard.ActualHeight;
        var area=SystemParameters.WorkArea;
        double x=reelRight?left-w*.15:left+width-w*.85;
        x=Math.Max(area.Left,Math.Min(area.Right-w,x));
        double y=Math.Max(area.Top,top-h-6);
        if(Math.Abs(guideCard.Left-x)>1 || Math.Abs(guideCard.Top-y)>1) Place(guideCard,x,y);
    }
}
