using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

// Přehlednější pult (uživatel 7. 12. 2026: „moc se mi líbí, jak to vypadá, ale je to nepřehledné, je toho na pultu moc“;
// „v pultu není tlačítko navázat ani předat, jen zapsat a pustit?“).
// Vzor: inbox / notifikační centrum – jeden výrazný řádek (kdo, stav, na co se ptá, pole na odpověď) a detail na klik.
// Tady: akce u řádku session. Hotová session (28. 12. 2026): Navázat je hlavní, méně časté jsou pod „⋯“, Ukončit stojí stranou. Navázat a Předat jsou stejné akce jako na svitku (Continue.cs / Sessions.cs
// RequestHandoff), nic nového. „Zapsat a pustit“ se jmenuje „Na později“, ať se neplete s předáním.
partial class Abyssa {
    // Existuje = podrobnosti u řádků (složka, zadání, shrnutí, kontext %) vždy rozbalené.
    // Bubliny s nápovědou (uživatel 7. 12. 2026: „k věcem by byl fajn tooltip … aby člověk věděl, co to znamená“): WPF je
    // ukazuje po 0,4 s a po 5 s schová – delší česká nápověda se nedala dočíst. Pro celou Abyssu: dřív (0,3 s) a na minutu.
    static readonly bool longTips=LongTips();
    static bool LongTips() {
        try {
            ToolTipService.ShowDurationProperty.OverrideMetadata(typeof(FrameworkElement),new FrameworkPropertyMetadata(60000));
            ToolTipService.InitialShowDelayProperty.OverrideMetadata(typeof(FrameworkElement),new FrameworkPropertyMetadata(300));
            return true;
        } catch(ArgumentException) { return false; }   // už nastavené jinde – nevadí, platí výchozí
    }
    static readonly string pultDetailsPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-podrobnosti");

    // Vypnuté tlačítko: Windows mu jinak vnutí světle šedé pozadí i písmo, na tmavém pultu nečitelné. Tady si nechá barvy pultu,
    // jen zprůhlední (Opacity v off níž).
    static ControlTemplate PlainButton() {
        var text=new FrameworkElementFactory(typeof(ContentPresenter));
        text.SetValue(FrameworkElement.MarginProperty,new TemplateBindingExtension(Control.PaddingProperty));
        var face=new FrameworkElementFactory(typeof(Border));face.AppendChild(text);
        face.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        face.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Control.BorderBrushProperty));
        face.SetValue(Border.BorderThicknessProperty,new TemplateBindingExtension(Control.BorderThicknessProperty));
        return new ControlTemplate(typeof(Button)) { VisualTree=face };
    }

    // Akce u řádku session (uživatel 7. 12. 2026: „další a ukončit je fajn, ale nemusíme mít všechno pod Další, místa pod pultem
    // je dost“): Navázat, Předat, Na později a Ukončit jako tlačítka; Ať zapíše kontext jen když něco chybí; pod „⋯“ jen
    // zřídka potřebný Nový úkol (/clear). Tlačítko, které teď nejde (session pracuje, předávka běží), je vidět zašedlé s důvodem.
    // Hotová session (Order 3) měla sedm stejných tlačítek vedle sebe (uživatel 28. 12. 2026): hlavní je Navázat, vidět zůstane Ukázat,
    // Odložit, Změny a testy (quest:332: hotovou práci jde zkontrolovat jedním klepnutím) a co zrovna běží nebo chybí (výsledek kontroly, nezapsaný kontext), ostatní je v nabídce „⋯“ a Ukončit stojí stranou.
    // U ostatních karet (otázka, povolení, práce) je hlavní odpověď, tam se nic nemění.
    void PultRowActions(Func<string,string,bool,Action,Button> button,SessionInfo s,PultItem item,PultRow row,bool hasWindow,bool canSend) {
        string key=s.Key,itemKey=item.Key,stable=item.Stable;
        bool done=item.Order==3 && s.State=="idle" && !s.BriefRepeat;
        var make=button;var rare=new System.Collections.Generic.List<Button>();
        // Méně časté: tlačítko vznikne stejně jako jinde (stejná akce i důvod, proč nejde), jen se místo na kartu dá do nabídky.
        Func<string,string,bool,Action,Button> seldom=(text,tip,strong,act) => {
            var b=make(text,tip,strong,act);
            if(done) { ((Panel)b.Parent).Children.Remove(b);rare.Add(b); }
            return b;
        };
        bool busy=s.Handoff=="writing" || handoffWaiting.Contains(key) || handoffRequested.Contains(key) || InTransit(key);
        bool free=!s.Handed && CanContinue(s) && !busy;
        Func<Button,string,Button> off=(b,why) => { b.IsEnabled=false;b.ToolTip=why;ToolTipService.SetShowOnDisabled(b,true);b.Opacity=.5;b.Template=PlainButton();return b; };
        var cont=button(T("Navázat"),ContinueInSameWindow?T("V jejím okně napíše /clear a vloží kontext (stará konverzace zůstane v /resume)."):
            T("Otevře novou session ve stejné složce; naváže podle paměti a předávky."),done,delegate {
                SessionInfo info;
                if(sessions.TryGetValue(key,out info) && !TryContinueHere(info)) StartContinuation(info);
                PultSay(T("Navazuji na „{0}“.",SessionName(s)));
            });
        if(!free || s.State!="idle") off(cont,busy?T("Právě běží předávka."):s.State!="idle"?T("Jde, až session doběhne."):T("Session nemá uloženou složku nebo už je předaná."));
        if(done) { var place=(Panel)cont.Parent;place.Children.Remove(cont);place.Children.Insert(0,cont); }
        if(s.State=="idle" && free && TakeOverTarget(s)!=null)
            seldom(T("Převzít"),TakeOverTip(s),false,delegate {
                SessionInfo info;
                if(sessions.TryGetValue(key,out info)) TakeOver(info);
                PultSay(T("Přebírám „{0}“ na jiném účtu.",SessionName(s)));
            });
        var hand=seldom(T("Předat"),s.State=="idle"?T("Session sama napíše předávku (neběží-li, napíše ji kopie na pozadí), pak se otevře nová session."):
            T("Až dokončí tohle kolo, napíše předávku a otevře se nová session."),false,delegate {
                RequestHandoff(key);PultSay(T("Předávka: „{0}“ ji napíše, pak se otevře nová session.",SessionName(s)));
            });
        if(!free || s.State=="waiting") off(hand,busy?T("Předávka už běží."):s.State=="waiting"?T("Session čeká na volbu v terminálu."):T("Session nemá uloženou složku nebo už je předaná."));
        if(s.Unsaved.Count>0) {
            var save=button(T("Ať zapíše kontext"),T("Vepíše do session prosbu zapsat kontext ({0}; nezapsáno po: {1})",ContextPlaces(),string.Join("; ",s.Unsaved)),false,
                delegate { SendToSession(key,ContextRequest(),row); });
            if(!canSend) off(save,T("Session teď nepřijme text (čeká na volbu nebo nemá okno)."));
        }
        // Změny a testy (PultChanges.cs): co session změnila v repu proti stavu, kdy na něj poprvé sáhla, a jak dopadl její poslední
        // běh testů. Jen čtení, jde i během práce.
        button(T("Změny a testy"),T("Co session změnila v repu a jak dopadly její poslední testy. Jen pro čtení."),false,
            delegate { SessionInfo info;if(sessions.TryGetValue(key,out info)) ShowChanges(info); });
        // Prověřit (PultSkeptik.cs, pokus 23. 12. 2026): nová session jen pro čtení zkusí hotovou práci vyvrátit. Jen na klepnutí.
        var skeptic=(SkepticKnown(key)?button:seldom)(SkepticLabel(key),T("Nezávislá kontrola: nový Claude bez historie porovná zadání se změnami a hledá skutečné chyby. Jen čte; trvá minuty a stojí tokeny z limitu účtu."),false,
            delegate { SessionInfo info;if(sessions.TryGetValue(key,out info)) ShowSkeptic(info); });
        SkepticWait(skeptic,key);
        if(s.State!="idle" && !SkepticKnown(key)) off(skeptic,T("Jde, až session doběhne."));
        string note=LaterNote(s);
        seldom(T("Na později"),T("Zapíše připomínku do questů a řádek schová. Session se nic neposílá."),false,
            delegate { AddQuest(note);PutAway(itemKey,stable);pultRows.Remove(itemKey);PultSay(T("Zapsáno do questů."));PultFrame(); });
        // Ukončit: druhé klepnutí do 4 s potvrdí (jako dřív), ať se neukončí omylem. Je tu vždycky (rozhodnutí 8. 12. 2026: „ať je
        // vždy možné ji ručně ukončit“): doběhlá session dostane /exit, pracující nebo čekající na volbu se nejdřív přeruší
        // (Esc) a ukončí Ctrl+C (EndSession). Bez známého okna je zašedlé s důvodem, ne schované.
        {
            bool idle=s.State=="idle";
            Button end=null;DateTime armed=DateTime.MinValue;
            end=button(T("Ukončit"),idle?T("Ukončí session (/exit). Okno otevřené {0} se zavře samo, ručně spuštěný terminál zůstane. Druhé klepnutí potvrdí.",Jmeno(7)):
                T(s.State=="waiting"?"Session ještě čeká na volbu v terminálu: přeruší ji (Esc) a ukončí (Ctrl+C). Rozdělaná práce se nedokončí. Druhé klepnutí potvrdí.":
                    "Session ještě pracuje: přeruší ji (Esc) a ukončí (Ctrl+C). Rozdělaná práce se nedokončí. Druhé klepnutí potvrdí."),false,delegate {
                if(DateTime.Now-armed>TimeSpan.FromSeconds(4)) {
                    armed=DateTime.Now;end.Content=idle?T("Opravdu ukončit?"):T("Přerušit a ukončit?");
                    After(4000,delegate { end.Content=T("Ukončit"); });
                    return;
                }
                EndSession(key,row);
            });
            if(done) { end.Tag="stranou";end.Margin=new Thickness(18,0,6,4);end.Background=System.Windows.Media.Brushes.Transparent; }   // stranou a bez výplně, ať se nesplete s Navázat
            if(!CanEnd(s)) off(end,"Nevím, ve kterém okně session běží – ukonči ji tam (/exit nebo křížkem).");
        }
        if(rare.Count>0 || hasWindow && s.State=="idle") {
            var more=button("⋯",done?T("Další možnosti: {0}",string.Join(", ",rare.Select(b => (string)b.Content))):T("Nový úkol v tomhle okně (/clear)"),false,null);
            if(done) more.Tag="stranou";   // vzniklo před Ukončit (Pult.cs button) a zůstane tam
            more.Click+=delegate {
                var menu=new ContextMenu();
                foreach(var b in rare) {
                    var from=b;var line=new MenuItem { Header=from.Content,ToolTip=from.ToolTip,IsEnabled=from.IsEnabled };
                    ToolTipService.SetShowOnDisabled(line,true);
                    line.Click+=delegate { from.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); };
                    menu.Items.Add(line);
                }
                if(!hasWindow) { menu.PlacementTarget=more;menu.Placement=PlacementMode.Bottom;menu.IsOpen=true;return; }
                if(rare.Count>0) menu.Items.Add(new Separator());
                var mi=new MenuItem { Header=T("Nový úkol v tomhle okně (/clear)"),ToolTip=T("Přepne do okna a napíše /clear – čistá konverzace (stará zůstane v /resume).") };
                mi.Click+=delegate { ClearSessions(new[]{key}); };
                menu.Items.Add(mi);
                menu.PlacementTarget=more;menu.Placement=PlacementMode.Bottom;menu.IsOpen=true;
            };
        }
    }

    // Texty sdílené s webovým pultem (WebPultAkce.cs): prosba „zapiš kontext“ a připomínka „Na později“.
    string ContextRequest() { return T("Zapiš prosím krátce kontext k tomu, co jsi udělal ({0}) – ať na to další session naváže.",ContextPlaces()); }
    string LaterNote(SessionInfo s) { return SessionName(s)+": "+(s.BriefQuestion.Length>0?s.BriefQuestion:T("dokončit / zkontrolovat")); }

    // Horní část pultu (nápověda, Haiku, Po jednom) schovaná pod ⚙ na liště – volá DressPult.
    void PultCompactTop(DockPanel dock,Panel bar) {
        var tucked=dock.Children.OfType<FrameworkElement>()
            .Where(e => e is CheckBox || Equals(e.Tag,"pult-napoveda")).ToList();   // nápověda (Pult.cs) a volby hlasu (Hlas.cs) podle Tagu, text se překládá
        foreach(var e in tucked) e.Visibility=Visibility.Collapsed;
        if(tucked.Count==0) return;
        var gear=new Button { Content="⚙",ToolTip=T("Nastavení pultu (Haiku, Po jednom) a nápověda"),Width=34,Height=28,Cursor=System.Windows.Input.Cursors.Hand,
            Foreground=Tone("pult-titulek"),Background=System.Windows.Media.Brushes.Transparent,BorderThickness=new Thickness(0),FontSize=14,Focusable=false };
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(gear,true);
        gear.Click+=delegate {
            bool show=tucked[0].Visibility!=Visibility.Visible;
            foreach(var e in tucked) e.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        };
        bar.Children.Insert(0,gear);
    }
}
