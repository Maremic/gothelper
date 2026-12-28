using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

// Spodek pultu (rozhodnutí 7. 12. 2026):
//  • „Tlačítka s rozhodnutím můžou být dole stále viditelná, jezdí s uživatelem.“ Dlouhá otázka nebo víc řádků odsunulo
//    Povolit / Zamítnout / Odložit pod okraj a muselo se rolovat. Teď tlačítka položky, se kterou právě pracuješ
//    (kurzor v jejím poli, jinak ta zobrazená v „Po jednom“, jinak první), visí v pevné liště dole v pultu – vždy vidět,
//    i když seznam odroluješ. Nad nimi je napsáno, ke které session patří. Tlačítka se nekopírují: lišta si je
//    „půjčí“ z řádku a při přepnutí na jiný řádek je vrátí (nic se nezdvojí, klik dělá totéž co dřív).
//    V režimu „Po jednom“ (jedna session najednou) si lišta půjčí i pole pro odpověď (uživatel 7. 12.: „stejně jako
//    čudlíky může být vidět pořád i input“) – psát jde vždy, i když je nad ním dlouhá otázka nebo výstup terminálu.
//    V režimu „Vše“ zůstává pole v řádku (bylo by nejasné, komu píšeš).
//    Kdo chce tlačítka zpátky v řádcích: soubor %LOCALAPPDATA%\Gothelper\pult-tlacitka-v-radku (stačí prázdný).
//  • „Hlášky s feedbackem nejsou v popředí a občas se pletou, mohlo by vyskočit přímo v pultu.“ Hláška dřív přepsala
//    jeden šedý řádek dole (nebo bublinu u postavy / řádek v doku, který je za pultem). Teď je nad lištou výrazný pruh:
//    nejnovější hláška nahoře a světle, dvě předchozí pod ní tlumeně (nepřepíšou se navzájem), každá s časem;
//    po 25 s zmizí. Do pruhu jde vše, co pult hlásí (PultSay), i hlášky Abyssy (Say), když je pult otevřený.
//  • Průběh ostatních session (uživatel 9. 12. 2026: „aby se tam průběžně zapisovalo i to, co dělají ostatní běžící session“).
//    Do stejného pruhu jde i to, co se změnilo v kterékoli session: dostala nové zadání („začala: …“), doběhla
//    („hotovo – shrnutí“), ptá se, navazuje, nebo čeká na volbu v terminálu. Bere se to ze stejných souborů jako řádky
//    pultu a svitky (session-<klíč>.txt a brief-<klíč>.txt od konektoru), nic nového se nesbírá. Každá session má v pruhu
//    nejvýš jeden řádek – její poslední zprávu –, takže pět řádků = poslední dění v pěti session. Klik na řádek = Ukázat.
//    Nehlásí se drobnosti (který soubor zrovna čte) ani session, které už běžely, když se Abyssa spustila.
//    Nastavení bez programátora: %LOCALAPPDATA%\Gothelper\pult-hlasky.txt (vytvoří se samo s výchozími hodnotami):
//    radku = kolik řádků pruh drží, sekund = jak dlouho visí hláška pultu, session-sekund = jak dlouho visí zpráva
//    session, session = zapnuto | vypnuto.
partial class Abyssa {
    static readonly string pultButtonsInRowPath=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-tlacitka-v-radku");
    static readonly string pultFeedSettingsPath=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-hlasky.txt");
    const string PultFeedDefault="# Pruh hlášek v pultu (nad tlačítky dole). Smazání souboru = výchozí hodnoty.\r\n"+
        "# Kolik řádků pruh drží najednou\r\nradku = 5\r\n"+
        "# Kolik sekund visí hláška pultu (Předáno, Odesílám…)\r\nsekund = 25\r\n"+
        "# Kolik sekund visí zpráva o tom, co udělala jiná session (začala, hotovo, ptá se…)\r\nsession-sekund = 180\r\n"+
        "# Zprávy o ostatních session: zapnuto | vypnuto\r\nsession = zapnuto\r\n";
    StackPanel pultFeed;
    Border pultDeck;
    TextBlock pultDeckWho;
    Border pultDeckSlot,pultDeckInputSlot;
    PultRow pultDeckRow;
    UIElement pultDeckInput;   // půjčené pole (row.Anchor = pole s tlačítkem fotky), jen v režimu „Po jednom“
    int pultDeckInputAt;
    bool pultDeckOneByOne;
    // Session = klíč session, od které zpráva je (null = hláška samotného pultu nebo Abyssy).
    sealed class PultFeedLine { public string Text,Session,Name; public DateTime At; }
    readonly List<PultFeedLine> pultFeedLines=new List<PultFeedLine>();

    // Spodek pultu: pruh hlášek a lišta s tlačítky. Přidává se v ShowPult jako Dock.Bottom (nad starý řádek stavu).
    UIElement BuildPultDeck() {
        pultFeed=new StackPanel { Margin=new Thickness(10,0,10,4) };
        pultDeckWho=new TextBlock { Foreground=PultDim,FontSize=11.5,Margin=new Thickness(2,0,0,3),TextTrimming=TextTrimming.CharacterEllipsis };
        pultDeckSlot=new Border();
        pultDeckInputSlot=new Border { Margin=new Thickness(0,0,0,2) };
        var inner=new StackPanel();inner.Children.Add(pultDeckWho);inner.Children.Add(pultDeckInputSlot);inner.Children.Add(pultDeckSlot);
        pultDeck=new Border { Child=inner,Background=PultCard,BorderBrush=PultRim,BorderThickness=new Thickness(0,1,0,0),
            Padding=new Thickness(12,6,12,2),Visibility=Visibility.Collapsed };
        var whole=new StackPanel();whole.Children.Add(pultFeed);whole.Children.Add(pultDeck);
        return whole;
    }

    string PultFeedSetting(string name,string fallback) {
        if(!System.IO.File.Exists(pultFeedSettingsPath)) WriteSetting(pultFeedSettingsPath,PultFeedDefault);
        return SettingIn(pultFeedSettingsPath,name,fallback);
    }
    double PultFeedNumber(string name,double fallback,double min,double max) {
        double v;
        return double.TryParse(PultFeedSetting(name,""),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v) && v>=min && v<=max?v:fallback;
    }

    // Hláška do pultu. Vrací true, když je pult vidět (hláška se ukázala).
    bool PultFeed(string text) { return PultFeed(text,null,null); }
    bool PultFeed(string text,string session,string name) {
        if(pultFeed==null || string.IsNullOrWhiteSpace(text)) return false;
        string one=text.Replace("\r","").Replace("\n"," ").Trim();
        // Stejná hláška hned znovu (třeba opakované „Odesílám…“) jen obnoví čas, nezdvojí se.
        if(pultFeedLines.Count>0 && pultFeedLines[0].Text==one && pultFeedLines[0].Session==session) pultFeedLines[0].At=DateTime.Now;
        else {
            // Od jedné session jen poslední zpráva („hotovo“ nahradí „začala“), ať pruh ukazuje víc session najednou.
            if(session!=null) pultFeedLines.RemoveAll(l => l.Session==session);
            pultFeedLines.Insert(0,new PultFeedLine { Text=one,Session=session,Name=name,At=DateTime.Now });
        }
        int keep=(int)PultFeedNumber("radku",5,1,20);
        while(pultFeedLines.Count>keep) pultFeedLines.RemoveAt(keep);
        DrawPultFeed();
        return PultOpen;
    }
    void DrawPultFeed() {
        if(pultFeed==null) return;
        double pultSeconds=PultFeedNumber("sekund",25,3,3600),sessionSeconds=PultFeedNumber("session-sekund",180,3,86400);
        pultFeedLines.RemoveAll(l => (DateTime.Now-l.At).TotalSeconds>(l.Session==null?pultSeconds:sessionSeconds));
        string shown=string.Join("\n",pultFeedLines.Select(l => l.At.Ticks+l.Text));
        if((pultFeed.Tag as string)==shown) return;
        pultFeed.Tag=shown;
        pultFeed.Children.Clear();
        for(int i=0;i<pultFeedLines.Count;i++) {
            var l=pultFeedLines[i];bool newest=i==0;
            var line=new TextBlock { TextWrapping=TextWrapping.Wrap,FontSize=newest?13.5:12,
                Foreground=newest?Brushes.Ivory:PultDim,FontWeight=newest?FontWeights.SemiBold:FontWeights.Normal };
            line.Inlines.Add(new System.Windows.Documents.Run(l.At.ToString("HH:mm:ss")+"  ") { Foreground=PultDim,FontWeight=FontWeights.Normal });
            // Zpráva jiné session: název session zvýrazněný, klik = Ukázat (přepne do jejího okna).
            if(l.Session!=null) line.Inlines.Add(new System.Windows.Documents.Run(l.Name+" · ") { Foreground=Tone("pult-titulek"),FontWeight=FontWeights.SemiBold });
            line.Inlines.Add(new System.Windows.Documents.Run(l.Text));
            var box=new Border { Child=line,BorderBrush=newest?PultRim:Brushes.Transparent,BorderThickness=new Thickness(3,0,0,0),
                Background=newest?PultCard:Brushes.Transparent,Padding=new Thickness(8,newest?5:1,6,newest?5:1),Margin=new Thickness(0,newest?4:0,0,0) };
            if(l.Session!=null) {
                string key=l.Session;
                box.Cursor=Cursors.Hand;box.ToolTip=T("Ukázat – přepnout do okna session");
                box.MouseLeftButtonUp+=delegate { FocusSession(key); };
            }
            pultFeed.Children.Add(box);
        }
    }

    // Co se v session změnilo od minulého čtení (volá NoteSession pro každou session při každém čtení mostu).
    sealed class SessionMark { public long Prompt; public DateTime Brief; public string State; }
    readonly Dictionary<string,SessionMark> sessionMarks=new Dictionary<string,SessionMark>();
    static readonly DateTime abyssaStarted=DateTime.UtcNow;
    void PultSessionNews(SessionInfo s) {
        var now=new SessionMark { Prompt=s.PromptStamp,Brief=s.BriefTime,State=s.State };
        SessionMark was;bool known=sessionMarks.TryGetValue(s.Key,out was);
        sessionMarks[s.Key]=now;
        if(s.Handed || PultFeedSetting("session","zapnuto")=="vypnuto") return;
        DateTime promptAt=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(s.PromptStamp);
        if(!known) {
            // Session, kterou Abyssa vidí poprvé: hlásit jen tu, která právě dostala první zadání (ne ty, co běžely
            // už při spuštění Abyssy – jinak by je start všechny najednou vysypal do pruhu).
            if((DateTime.UtcNow-abyssaStarted).TotalSeconds<30 || s.PromptStamp<=0 || (DateTime.UtcNow-promptAt).TotalSeconds>120) return;
            was=new SessionMark { Prompt=0,Brief=s.BriefTime,State=s.State };
        }
        string news=null;
        // Nová odpověď (brief-<klíč>.txt). Pořád stejná prosba („repeat“) se nehlásí znovu, pult ji drží v řádku.
        if(s.State=="idle" && now.Brief!=was.Brief && now.Brief>DateTime.MinValue && s.BriefKind.Length>0 && !s.BriefRepeat) {
            string kind=s.FailKind=="rate_limit"?T("došel limit"):s.FailKind.Length>0?T("spadla"):s.BriefKind=="question"?T("ptá se"):s.BriefKind=="continue"?T("pokračuje sám"):s.BriefKind=="continue-new"?T("navazuje v nové session"):T("hotovo");
            news=kind+(s.BriefQuestion.Length>0?" – "+Short(s.BriefQuestion,140):"");
        }
        else if(now.Prompt!=was.Prompt && s.PromptStamp>0 && s.State!="idle")
            news=T("začala")+(s.Prompt.Length>0?": "+Short(s.Prompt,100):"");
        else if(s.State=="waiting" && was.State!="waiting") news=T("čeká na volbu v terminálu");
        if(news!=null) PultFeed(news,s.Key,s.Title.Length>0?s.Title:s.Folder);
    }
    static string Short(string text,int max) {
        string one=text.Replace("\r","").Replace("\n"," ").Trim();
        return one.Length>max?one.Substring(0,max)+"…":one;
    }

    // Které tlačítko patří do lišty: řádek s kurzorem, jinak zobrazený v „Po jednom“, jinak první v seznamu.
    void PultDeckFrame() {
        DrawPultFeed();
        if(pultDeck==null) return;
        PultRow want=null;
        if(!System.IO.File.Exists(pultButtonsInRowPath) && !QueueInScrolls) {   // karty mezi svitky mají tlačítka u sebe
            var onScreen=pultList.Children.Cast<UIElement>().Select(v => pultRows.Values.FirstOrDefault(r => r.View==v)).Where(r => r!=null && r.Buttons!=null).ToList();
            want=onScreen.FirstOrDefault(r => r.Input!=null && r.Input.IsKeyboardFocusWithin);
            PultRow shown;
            if(want==null && pultShownKey!=null && pultRows.TryGetValue(pultShownKey,out shown) && onScreen.Contains(shown)) want=shown;
            if(want==null) want=onScreen.FirstOrDefault();
        }
        bool oneByOne=!System.IO.File.Exists(pultAllPath) && !QueueInScrolls;
        if(want==pultDeckRow && oneByOne==pultDeckOneByOne) return;
        pultDeckOneByOne=oneByOne;
        // Pole s kurzorem se přesunem odpojí od fokusu – po přesunu se kurzor vrátí.
        TextBox typing=null;
        // Vrátit pole a tlačítka předchozímu řádku (pokud ještě existuje – přestavěný řádek má vlastní nová).
        if(pultDeckRow!=null) {
            bool alive=pultRows.ContainsValue(pultDeckRow);
            if(pultDeckInput!=null) {
                if(pultDeckRow.Input!=null && pultDeckRow.Input.IsKeyboardFocusWithin) typing=pultDeckRow.Input;
                pultDeckInputSlot.Child=null;
                if(alive) pultDeckRow.Body.Children.Insert(Math.Min(pultDeckInputAt,pultDeckRow.Body.Children.Count),pultDeckInput);
                pultDeckInput=null;
            }
            pultDeckSlot.Child=null;
            if(alive && pultDeckRow.Buttons.Parent==null) pultDeckRow.Body.Children.Add(pultDeckRow.Buttons);
        }
        pultDeckRow=want;
        if(want==null) { pultDeck.Visibility=Visibility.Collapsed;return; }
        if(oneByOne && want.Input!=null && want.Anchor!=null && want.Anchor!=want.Buttons && want.Body.Children.Contains(want.Anchor)) {
            if(want.Input.IsKeyboardFocusWithin) typing=want.Input;
            pultDeckInputAt=want.Body.Children.IndexOf(want.Anchor);
            want.Body.Children.Remove(want.Anchor);
            pultDeckInputSlot.Child=pultDeckInput=want.Anchor;
        }
        want.Body.Children.Remove(want.Buttons);
        pultDeckSlot.Child=want.Buttons;
        if(typing!=null) { var box=typing;box.Dispatcher.BeginInvoke(new Action(delegate { if(box.IsVisible) { box.Focus();box.CaretIndex=box.Text.Length; } }),System.Windows.Threading.DispatcherPriority.Input); }
        pultDeckWho.Text="▸ "+(want.Name??"")+" · "+(pultDeckInput!=null?T("odpověď a tlačítka"):T("tlačítka vybrané položky"));
        pultDeck.Visibility=Visibility.Visible;
    }
    // Kurzor do pole jiného řádku → lišta se přepne hned (ne až za sekundu v PultFrame). Jen pole, ne tlačítko: přesunout
    // tlačítko uprostřed kliknutí by klik zahodilo (tlačítka ostatních řádků fungují i na svém místě).
    void PultDeckFollow(PultRow row) {
        if(row.Input!=null) row.Input.GotKeyboardFocus+=delegate { if(pultDeckRow!=row) PultDeckFrame(); };
    }
}
