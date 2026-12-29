using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// Řetěz session: když session předá práci nové, jsou z nich díly jednoho řetězu (connect.py „Řetěz session“, retez-<klíč>.txt).
// Uživatel 26. 12. 2026: „najednou jsou dvě session, jedna stará a jedna nová … na svitcích není poznat, co je jaké pokračování“.
// Proto tady na jednom místě:
//  • všechny díly mají na svitku i kartě stejný název (řetězu) a štítek „díl N“ – Claude si jinak každý díl pojmenuje po svém,
//  • díly téhož řetězu leží u sebe, nejnovější nahoře; stará je ztlumená s „předáno → díl N“, dokud nezmizí,
//  • předaná session ve vestavěném terminálu se zavře pár vteřin po tom, co se nová ozve (zavirani.txt „navazane_klid_s“).
//    Nečeká na nečinnost počítače: klávesy jdou rovnou do jejího terminálu a okna se nepřepínají (TmuxEnd.cs).
partial class Abyssa {
    // Název bez čísla dílu na konci: „Agenti v Abysse, díl 2“ i „Agenti v Abysse, 3. díl“ → „Agenti v Abysse“.
    internal static string WithoutPart(string title) {
        string plain=Regex.Replace(title??"",@"[\s,·–-]*\(?\b(\d+\.\s*díl|díl\s*\d+)\)?\s*$","",RegexOptions.IgnoreCase).Trim();
        return plain.Length>0?plain:(title??"").Trim();
    }
    // Jak se session jmenuje pro uživatele: živý název podle toho, na čem teď pracuje (connect.py „Živý název session“), jinak
    // název z terminálu. Title je vždy ten z terminálu – hledá se podle něj záložka (WrongTab), proto se tu nezaměňují.
    static string PlainName(SessionInfo s) { return s.LiveName.Length>0?s.LiveName:s.Title.Length>0?s.Title:s.Folder; }
    // Název session bez dílu: u řetězu společný pro všechny díly, jinak ten, který jí dal Claude.
    static string ChainTitle(SessionInfo s) {
        if(s.ChainPart<=0) return PlainName(s);
        string name=s.ChainName.Length>0?s.ChainName:WithoutPart(s.Title);
        return name.Length>0?name:s.Folder;
    }
    // Štítek dílu. Samotný první díl bez pokračování štítek nemá, nic by neříkal.
    string ChainBadge(SessionInfo s) {
        var heir=Heir(s,sessions.Values);
        if(s.Handed && heir!=null) return T("předáno → díl {0}",heir.ChainPart);
        return s.ChainPart>1 || (s.ChainPart==1 && heir!=null)?T("díl {0}",s.ChainPart):"";
    }
    string SessionName(SessionInfo s) { string badge=ChainBadge(s);return ChainTitle(s)+(badge.Length>0?" · "+badge:""); }

    // Kdo po session pokračuje (z právě otevřených): její přímý nástupce, a když i ten už předal dál, tak jeho nástupce…
    // Kdo po kom navázal, říká ChainParent (začátek klíče předchůdce); starší záznam ho nemá, tam platí „nejbližší vyšší díl“.
    static SessionInfo Heir(SessionInfo s,IEnumerable<SessionInfo> all) {
        if(s.Chain.Length==0 || s.ChainPart<=0) return null;
        var chain=all.Where(o => o.Chain==s.Chain && o.Key!=s.Key && o.ChainPart>0).ToList();
        SessionInfo found=null,at=s;
        for(int guard=0;guard<50;guard++) {
            var next=chain.Where(o => o!=found && (o.ChainParent.Length>0?at.Key.StartsWith(o.ChainParent):o.ChainPart>at.ChainPart))
                .OrderBy(o => o.ChainParent.Length>0?0:1).ThenBy(o => o.ChainPart).FirstOrDefault();
            if(next==null) break;
            found=at=next;chain.Remove(next);
            if(!next.Handed) break;
        }
        // Přímý nástupce už skončil, ale řetěz žije dál: nejnovější vyšší díl.
        return found??(s.Handed?chain.Where(o => o.ChainPart>s.ChainPart).OrderByDescending(o => o.ChainPart).FirstOrDefault():null);
    }
    // Pořadí svitků: podle stavu jako dřív, jen se díly jednoho řetězu drží u sebe (na místě nejnaléhavějšího), nejnovější první.
    // Předaná session, jejíž nástupce je otevřený, zůstává vidět (ztlumená); bez nástupce na ploše by svitek jen překážel.
    static List<SessionInfo> OrderScrolls(IEnumerable<SessionInfo> all) {
        var every=all.ToList();
        return every.Where(s => !s.Handed || s.State!="idle" || Heir(s,every)!=null)
            .GroupBy(s => s.Chain.Length>0?"retez "+s.Chain:"session "+s.Key)
            .OrderBy(g => g.Min(s => s.Handed?9:StateOrder(s.State))).ThenBy(g => g.Min(s => s.Folder)).ThenBy(g => g.Key)
            .SelectMany(g => g.OrderBy(s => s.Handed?1:0).ThenByDescending(s => s.ChainPart).ThenBy(s => s.Key)).ToList();
    }
    double ScrollOpacity(SessionInfo s,bool front) { return front || TransitMark(s.Key).Length>0?1:s.Handed && s.State=="idle"?.5:s.State=="idle"?.78:1; }
    UIElement ChainTag(SessionInfo s,double size) {
        string badge=ChainBadge(s);
        if(badge.Length==0) return null;
        return new Border { Background=s.Handed?Brushes.Gray:Brushes.SteelBlue,CornerRadius=new CornerRadius(TechMode?1:7),Padding=new Thickness(6,0,6,1),
            Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center,
            ToolTip=T("Díl řetězu: session, která navazuje na předchozí. Stejný název = stejná práce, nejvyšší číslo pokračuje."),
            Child=new TextBlock { Text=badge,FontSize=size,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White } };
    }

    // ---- Zavřít předanou hned po ozvání nástupce ----
    readonly Dictionary<string,DateTime> closeAsked=new Dictionary<string,DateTime>(),closeHeld=new Dictionary<string,DateTime>();
    bool closeHanding;
    // Má se konektor zeptat na verdikt? Jen jednou po každé změně session a nejvýš jednou za minutu (je to start pythonu ve WSL).
    internal static bool HandedNeedsAsk(DateTime asked,DateTime changed,DateTime now) { return asked<changed && (now-asked).TotalSeconds>=60; }

    // Každou vteřinu z EndSessions (Sessions.cs). Tady se jen pozná, KDY se ptát a zavřít; JESTLI zavřít smí, rozhoduje dál
    // konektor (nástupce doložený v dily.tsv, zapsaný stav, žádní běžící pomocníci).
    void CloseHandedNow() {
        if(closeHanding || closeRunning || continuing || sessionLocked) return;
        DateTime now=DateTime.UtcNow;
        foreach(string gone in closeAsked.Keys.Concat(closeHeld.Keys).Where(k => !sessions.ContainsKey(k)).Distinct().ToList()) { closeAsked.Remove(gone);closeHeld.Remove(gone); }
        foreach(var s in sessions.Values.Where(i => i.Handed && i.State=="idle" && EndableInTmux(i)).ToList()) {
            if((now-s.Changed).TotalSeconds<CloseNumber("navazane_klid_s",10)) continue;
            DateTime held,asked;
            if(closeHeld.TryGetValue(s.Key,out held) && (now-held).TotalSeconds<60) continue;
            var heir=Heir(s,sessions.Values);
            if(heir==null || CloseSetting("rezim","navrhnout")=="vypnuto" || CloseSetting("navazane","provadet")!="provadet") continue;
            if(CloseGivenUp(s)) continue;   // opakovaně to nejde, už je to ohlášené (SessionClose.cs)
            closeAsked.TryGetValue(s.Key,out asked);
            if(asked<=s.Changed) {
                if(!HandedNeedsAsk(asked,s.Changed,now)) continue;
                closeAsked[s.Key]=now;CloseCheck(false,true);return;
            }
            var item=closeItems.FirstOrDefault(c => c.Key==s.Key);
            if(item==null || item.Verdict!="zavrit" || !item.HandedOnly || !CloseAlone(item)) continue;
            if(!LeaveDesk(s,heir)) { closeHeld[s.Key]=now.AddSeconds(-55);continue; }   // píšeš v ní: zkusit zas za 5 s
            closeHanding=true;
            var old=s;
            After(1500,delegate {   // stůl se mezitím přepne; kdyby ne, skript pozná připojený terminál a nezavře
                SessionInfo live;
                if(!sessions.TryGetValue(old.Key,out live) || live.State!="idle" || !live.Handed) { closeHanding=false;return; }
                EndInTmux(live,ended => {
                    closeHanding=false;
                    if(ended) CloseLog("samo","zavřeno",item);
                    else {
                        CloseFailed(live,item,"samo",endCode);
                        closeHeld[old.Key]=DateTime.UtcNow;
                    }
                },true);
            });
            return;
        }
    }
    // Leží-li stará session na stole, dát na její místo nástupce. false = teď ne, zrovna v ní píšeš.
    bool LeaveDesk(SessionInfo s,SessionInfo heir) {
        if(deskTerm==null || deskTerm.Closed || deskTerm.Target!=s.TmuxPane) return true;
        if(deskShowsTerm && DeskBusy(DeskCalm)) return false;
        if(deskShowsTerm && deskKey==s.Key && DeskTake(heir.Key,deskTerm.HasKeyboard)) return true;
        // Pult je zavřený a terminál jen drží poslední připojení: přepnout ho potichu.
        if(EndableInTmux(heir) && heir.Distro==s.Distro) deskTerm.SwitchTo(heir.TmuxPane);
        return true;
    }
}
