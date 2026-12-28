using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Okno „Komunikace“ (9. 12. 2026): nové zprávy ze Slacku (kanály i přímé zprávy) a z Gmailu na jednom místě – ať se nemusí
// obcházet každá aplikace zvlášť. Stahuje je konektor (connector/messages.py) přímo přes API těch služeb, bez AI a bez tokenů
// Clauda; Abyssa ho pouští každých pár minut a čte výsledek messages.json z mostu.
// Ke každé zprávě:
//   • Otevřít – rovnou v aplikaci (Slack) nebo v prohlížeči (Gmail) na tom kanálu / vláknu, bez hledání,
//   • Navrhnout – Claude (bez nástrojů, nic neodešle) napíše návrh odpovědi do pole; jde upravit,
//   • Odeslat – dvě klepnutí: první ukáže, KAM a CO přesně odejde, druhé („Ano, odeslat“) teprve pošle. Bez potvrzení nic.
//   • Skrýt – zpráva zmizí, dokud v tom kanálu nepřijde další.
// Nový mail (quest:182, Gmail a schránky IMAP): tlačítko „Nový mail…“ nahoře – schránka, Komu, Kopie, Předmět, text; „Odeslat…“ ukáže
// celý mail a pošle se až po „Ano, odeslat“. Stejnou cestou (MessagesSendNew) odchází i mail, který navrhla session
// nástrojem mcp__gothelper__mail_new a uživatel ho na kartě potvrdil (Asks.cs). Session sama nic neodešle.
// Nastavení v komunikace.txt vedle mostu (režim vypnuto / číst / odesílat, zdroje, interval, filtry); výchozí = vypnuto.
// Tokeny k Slacku a Gmailu nikdy neprochází Abyssou ani chatem: zadávají se jednou v terminálu (connect.py messages login …).
// Záznam akcí (bez textu zpráv a jmen) v komunikace-log.tsv. Postup nastavení: docs/komunikace.md.
// Další kanál (Teams…) = nový zdroj v messages.py; okno ho ukáže samo, protože všechny zdroje dávají stejný tvar zprávy.
partial class Abyssa {
    string MessagesSettingsPath { get { return Path.Combine(Path.GetDirectoryName(bridgeDir),"komunikace.txt"); } }
    string MessagesLogPath { get { return Path.Combine(Path.GetDirectoryName(bridgeDir),"komunikace-log.tsv"); } }
    string MessagesHiddenPath { get { return Path.Combine(Path.GetDirectoryName(bridgeDir),"komunikace-skryto.txt"); } }
    string messagesMode="off";
    int messagesInterval=3;
    DateTime messagesSettingsStamp=DateTime.MinValue,messagesDataStamp=DateTime.MinValue,messagesNextFetch=DateTime.MinValue;
    bool messagesFetching;
    List<Dictionary<string,object>> messagesItems=new List<Dictionary<string,object>>();
    List<Dictionary<string,object>> messagesSources=new List<Dictionary<string,object>>();
    HashSet<string> messagesHidden;
    Window messagesWindow;
    StackPanel messagesList;
    TextBlock messagesHead;
    Border messagesWait;          // hodiny pod nadpisem okna, když se zprávy stahují déle než vteřinu
    DateTime messagesFetchSince;
    Button pultMessagesButton;
    // Rozepsané odpovědi podle id zprávy: přestavění seznamu po novém stažení je nesmaže.
    readonly Dictionary<string,string> messagesDrafts=new Dictionary<string,string>();

    void CreateMessagesMenu(Forms.ContextMenuStrip menu) {
        menu.Items.Add("Komunikace – nové zprávy (Slack, Gmail)…",null,delegate { ShowMessages(); });
    }

    // Režim a interval z komunikace.txt (jen když se soubor změnil, ať se počítá i ruční úprava v Notepadu).
    void LoadMessagesSettings() {
        try {
            if(!File.Exists(MessagesSettingsPath)) { messagesMode="off";return; }
            DateTime stamp=File.GetLastWriteTimeUtc(MessagesSettingsPath);
            if(stamp==messagesSettingsStamp) return;
            messagesSettingsStamp=stamp;
            var parsed=ParseMessagesSettings(File.ReadAllLines(MessagesSettingsPath,Encoding.UTF8));
            messagesMode=parsed.Key;messagesInterval=parsed.Value;messagesNextFetch=DateTime.MinValue;
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    // Stejná pravidla jako messages.py settings(): neznámý režim = vypnuto; interval 1–240 minut.
    static KeyValuePair<string,int> ParseMessagesSettings(string[] lines) {
        string mode="off";int interval=3;
        foreach(string raw in lines) {
            string line=raw.Split('#')[0].Trim();
            string[] parts=line.Split(new[]{'='},2);
            if(parts.Length!=2) continue;
            string name=parts[0].Trim().ToLowerInvariant(),value=parts[1].Trim().ToLowerInvariant();
            if(name=="mode") mode=value=="read" || value=="send"?value:"off";
            int n;
            if(name=="interval" && int.TryParse(value,out n)) interval=Math.Max(1,Math.Min(240,n));
        }
        return new KeyValuePair<string,int>(mode,interval);
    }

    // Každou sekundu z PollBridge: stáhnout, když je čas, a načíst nový messages.json.
    void MessagesFrame() {
        LoadMessagesSettings();
        if(messagesMode!="off" && !messagesFetching && DateTime.UtcNow>=messagesNextFetch) MessagesFetch();
        string path=Path.Combine(bridgeDir,"messages.json");
        try {
            if(!File.Exists(path)) return;
            DateTime stamp=File.GetLastWriteTimeUtc(path);
            if(stamp==messagesDataStamp) return;
            messagesDataStamp=stamp;
            var data=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(path,Encoding.UTF8));
            messagesItems=MessagesList(data,"items");messagesSources=MessagesList(data,"sources");
        } catch(IOException) { return; } catch(UnauthorizedAccessException) { return; } catch(ArgumentException) { return; } catch(InvalidOperationException) { return; }
        MessagesRefresh();
    }
    static List<Dictionary<string,object>> MessagesList(Dictionary<string,object> data,string name) {
        object value;
        if(data==null || !data.TryGetValue(name,out value) || !(value is IEnumerable)) return new List<Dictionary<string,object>>();
        return ((IEnumerable)value).OfType<Dictionary<string,object>>().ToList();
    }
    static string MessagesField(Dictionary<string,object> item,string name) {
        object value;
        return item!=null && item.TryGetValue(name,out value) && value!=null?Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture):"";
    }

    void MessagesFetch() {
        messagesFetching=true;messagesNextFetch=DateTime.UtcNow.AddMinutes(messagesInterval);
        messagesFetchSince=DateTime.UtcNow;
        After(1000,MessagesWaitShow);   // stahuje se samo každých pár minut; krátké stažení by jen problikávalo
        RunConnector("messages fetch",delegate(List<string> lines,string error) {
            messagesFetching=false;MessagesWaitShow();
            if(error!=null && messagesHead!=null) messagesHead.Text=T("Stažení selhalo: ")+error;
        });
    }

    void MessagesWaitShow() {
        if(messagesWait==null) return;
        messagesWait.Child=messagesFetching?WaitSmall("Stahuji…",messagesFetchSince,PultDim,12):null;
    }

    HashSet<string> MessagesHidden() {
        if(messagesHidden!=null) return messagesHidden;
        messagesHidden=new HashSet<string>();
        try { if(File.Exists(MessagesHiddenPath)) foreach(string line in File.ReadAllLines(MessagesHiddenPath)) if(line.Trim().Length>0) messagesHidden.Add(line.Trim()); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        return messagesHidden;
    }
    void MessagesHide(string id) {
        MessagesHidden().Add(id);
        // Jen id, která jsou pořád v seznamu (staré se samy vytratí, soubor neroste).
        var keep=MessagesHidden().Where(h => messagesItems.Any(i => MessagesField(i,"id")==h)).ToList();
        try { File.WriteAllLines(MessagesHiddenPath,keep); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        MessagesRefresh();
    }
    List<Dictionary<string,object>> MessagesVisible() {
        var hidden=MessagesHidden();
        return messagesItems.Where(i => !hidden.Contains(MessagesField(i,"id"))).ToList();
    }

    // Tlačítko v pultu: kolik nových zpráv čeká (skryté, když je Komunikace vypnutá).
    UIElement BuildPultMessagesButton() {
        pultMessagesButton=new Button { HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(12,0,12,6),Padding=new Thickness(10,2,10,2),
            Cursor=Cursors.Hand,Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko"),Visibility=Visibility.Collapsed,
            ToolTip="Nové zprávy ze Slacku a Gmailu na jednom místě – otevřít, navrhnout odpověď, odeslat po potvrzení. Pravý klik: kam ji dát ve velínu." };
        pultMessagesButton.Click+=delegate { ShowMessages(); };
        pultMessagesButton.ContextMenu=VelinMessagesMenu();   // pravý klik: kde má ve velínu viset (Velin.cs, velin.txt „komunikace“)
        MessagesRefresh();
        return pultMessagesButton;
    }

    void MessagesRefresh() {
        int count=MessagesVisible().Count;
        if(pultMessagesButton!=null) {
            pultMessagesButton.Visibility=messagesMode=="off"?Visibility.Collapsed:Visibility.Visible;
            pultMessagesButton.Content="✉ Komunikace"+(count>0?" · "+count+" nových":" · nic nového");
        }
        if(messagesWindow==null || messagesList==null) return;
        // Pole, do kterého se právě píše, se nepřestavuje (ztratil by se kurzor); obnoví se po odeslání / Skrýt.
        // Jen textové pole, ne jakýkoli fokus v seznamu: klik na Skrýt / Ano, odeslat dá fokus tomu tlačítku, a dřív
        // tím seznam zůstal nepřestavěný – skrytá zpráva v okně dál visela (opraveno 15. 12. 2026).
        var typing=Keyboard.FocusedElement as TextBox;
        if(typing!=null && messagesList.IsAncestorOf(typing)) return;
        messagesList.Children.Clear();
        var errors=messagesSources.Where(s => !(s.ContainsKey("ok") && s["ok"] is bool && (bool)s["ok"])).ToList();
        messagesHead.Text=messagesMode=="off"?"Komunikace je vypnutá. Zapneš ji v Nastavení (mode = read nebo send).":
            (count==0?"Nic nového.":count+" nových")+(messagesMode=="read"?" · jen čtení (odesílání: mode = send)":"")+
            (messagesSources.Count>0?" · "+string.Join(", ",messagesSources.Select(s => MessagesField(s,"name"))):"");
        foreach(var s in errors)
            messagesList.Children.Add(new TextBlock { Text="⚠ "+MessagesField(s,"name")+": "+MessagesField(s,"error"),Foreground=Tone("stav-otazka"),
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6) });
        foreach(var item in MessagesVisible()) messagesList.Children.Add(MessagesCard(item));
    }

    UIElement MessagesCard(Dictionary<string,object> item) {
        string id=MessagesField(item,"id"),source=MessagesField(item,"source"),where=MessagesField(item,"conversation");
        double ts;double.TryParse(MessagesField(item,"time"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out ts);
        string when=ts>0?new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(ts).ToLocalTime().ToString("d. M. H:mm"):"";
        string count=MessagesField(item,"count");
        var card=new StackPanel();
        card.Children.Add(new TextBlock { Text=source+" · "+where+" · "+MessagesField(item,"from")+" · "+when+(count.Length>0 && count!="1"?" · "+count+" zpráv":""),
            Foreground=PultDim,FontSize=11.5,TextTrimming=TextTrimming.CharacterEllipsis });
        if(MessagesField(item,"subject").Length>0) card.Children.Add(new TextBlock { Text=MessagesField(item,"subject"),Foreground=Brushes.Ivory,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap });
        card.Children.Add(new TextBlock { Text=MessagesField(item,"text"),Foreground=Brushes.Ivory,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,4) });
        var buttons=new WrapPanel();
        Func<string,string,Button> button=(label,tip) => {
            var b=new Button { Content=label,ToolTip=tip,Padding=new Thickness(8,1,8,1),Margin=new Thickness(0,0,6,0),Cursor=Cursors.Hand,
                Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko") };
            buttons.Children.Add(b);return b;
        };
        string app=MessagesField(item,"link_app"),web=MessagesField(item,"link");
        button("Otevřít","Rovnou na kanál / vlákno ("+(app.Length>0?"v aplikaci":"v prohlížeči")+")").Click+=delegate { MessagesOpen(app.Length>0?app:web,web); };
        var reply=new TextBox { TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,MinHeight=38,MaxHeight=160,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Background=Tone("papir"),FontSize=13,Margin=new Thickness(0,4,0,4),Visibility=Visibility.Collapsed,
            ToolTip="Text odpovědi. Napiš sám nebo nech navrhnout; do pole můžeš napsat i jen, co chceš říct, a dát Navrhnout." };
        string saved;
        if(messagesDrafts.TryGetValue(id,out saved)) { reply.Text=saved;reply.Visibility=Visibility.Visible; }
        reply.TextChanged+=delegate { messagesDrafts[id]=reply.Text; };
        if(messagesMode=="send") {
            var suggest=button("Navrhnout","Claude napíše návrh odpovědi z vlákna (nic neodešle). Co je v poli, vezme jako pokyn, co chceš říct.");
            suggest.Click+=delegate { reply.Visibility=Visibility.Visible;MessagesDraft(item,reply,suggest); };
            var send=button("Odeslat…","Ukáže, kam a co odejde; odešle se až po druhém potvrzení.");
            send.Click+=delegate {
                if(reply.Visibility!=Visibility.Visible) { reply.Visibility=Visibility.Visible;reply.Focus();return; }
                MessagesConfirm(item,reply,card);
            };
        }
        button("Skrýt","Schovat, dokud v tom kanálu nepřijde další zpráva").Click+=delegate { messagesDrafts.Remove(id);MessagesHide(id); };
        card.Children.Add(buttons);card.Children.Add(reply);
        return new Border { Child=card,BorderBrush=PultRim,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),
            Padding=new Thickness(9,6,9,7),Margin=new Thickness(0,0,0,8),Background=Tone("pult-hlubina") };
    }

    // Jen odkazy, které zdroje dávají (slack://, https://); nic jiného se nespouští.
    void MessagesOpen(string link,string fallback) {
        foreach(string url in new[]{link,fallback}) {
            if(!(url.StartsWith("https://") || url.StartsWith("slack://"))) continue;
            try { Process.Start(url);return; } catch(System.ComponentModel.Win32Exception) {}
        }
        Say("Odkaz na zprávu nejde otevřít.");
    }

    // Rozepsané návrhy a odesílání podle id zprávy – ví o nich okno Komunikace i webový pult (WebPult.cs), ať jde stav
    // („Píšu…“, „Odesílám…“) vidět na obou místech a jedna zpráva se nepošle dvakrát.
    readonly HashSet<string> messagesDrafting=new HashSet<string>(),messagesSending=new HashSet<string>();
    Dictionary<string,object> MessagesItem(string id) { return messagesItems.FirstOrDefault(i => MessagesField(i,"id")==id); }

    // Návrh odpovědi (Claude bez nástrojů, nic neodešle): „connect.py messages draft <id>“. hint = co je v poli (pokyn, co říct).
    // Hotový návrh se uloží do messagesDrafts (okno i web ho pak ukážou); done(text,null) nebo done(null,chyba).
    // Sdílí okno Komunikace (MessagesDraft) i webový pult (akce zpravy-navrh, WebPultAkce.cs).
    void MessagesRequestDraft(Dictionary<string,object> item,string hint,Action<string,string> done) {
        string id=MessagesField(item,"id"),ident=Guid.NewGuid().ToString("N").Substring(0,12);
        if(messagesDrafting.Contains(id)) { done(null,"Návrh se už píše.");return; }
        var ser=new JavaScriptSerializer();
        try { File.WriteAllText(Path.Combine(bridgeDir,"draft-"+ident+".json"),ser.Serialize(new Dictionary<string,object>{{"item",id},{"hint",(hint??"").Trim()}}),new UTF8Encoding(false)); }
        catch(IOException err) { done(null,err.Message);return; } catch(UnauthorizedAccessException err) { done(null,err.Message);return; }
        messagesDrafting.Add(id);
        RunConnector("messages draft "+ident,delegate(List<string> lines,string error) {
            messagesDrafting.Remove(id);
            var result=MessagesResult("draft-"+ident+".out.json");
            if(error==null && MessagesField(result,"status")=="ok") { messagesDrafts[id]=MessagesField(result,"text");done(messagesDrafts[id],null); }
            else done(null,error??(result==null?"konektor neodpověděl":MessagesField(result,"text")));
        });
    }

    // Odeslání odpovědi PO potvrzení (druhé klepnutí v okně i na webu): žádost send-msg-<id>.json s confirmed=true a
    // „connect.py messages send <id>“; kontrolu režimu a adresáta dělá konektor. Po úspěchu se zpráva skryje.
    // done(null) = odesláno, jinak text chyby. Bez opakování.
    void MessagesSendReply(Dictionary<string,object> item,string text,Action<string> done) {
        string id=MessagesField(item,"id"),ident=Guid.NewGuid().ToString("N").Substring(0,12);
        text=(text??"").Trim();
        if(text.Length==0) { done("Prázdnou odpověď neposílám.");return; }
        if(messagesSending.Contains(id)) { done("Odpověď se už odesílá.");return; }
        var ser=new JavaScriptSerializer();
        try { File.WriteAllText(Path.Combine(bridgeDir,"send-msg-"+ident+".json"),ser.Serialize(new Dictionary<string,object>{{"item",id},{"text",text},{"confirmed",true}}),new UTF8Encoding(false)); }
        catch(IOException err) { done(err.Message);return; } catch(UnauthorizedAccessException err) { done(err.Message);return; }
        messagesSending.Add(id);
        RunConnector("messages send "+ident,delegate(List<string> lines,string error) {
            messagesSending.Remove(id);
            var result=MessagesResult("send-msg-"+ident+".out.json");
            if(error==null && MessagesField(result,"status")=="ok") { messagesDrafts.Remove(id);MessagesHide(id);done(null); }
            else done(error??(result==null?"konektor neodpověděl":MessagesField(result,"text")));
        });
    }

    void MessagesDraft(Dictionary<string,object> item,TextBox reply,Button suggest) {
        WaitButton(suggest,"Píšu…");
        MessagesRequestDraft(item,reply.Text,delegate(string text,string error) {
            WaitButtonDone(suggest,"Navrhnout");
            if(error==null) reply.Text=text;
            else Say("Návrh nevyšel: "+error);
        });
    }

    // Potvrzení přímo na kartě: kam (zdroj + kanál + komu) a přesný text. Teprve „Ano, odeslat“ pošle (MessagesSendReply).
    void MessagesConfirm(Dictionary<string,object> item,TextBox reply,StackPanel card) {
        string text=reply.Text.Trim();
        if(text.Length==0) { Say("Prázdnou odpověď neposílám.");return; }
        var box=new StackPanel { Margin=new Thickness(0,4,0,0) };
        box.Children.Add(new TextBlock { Text=MessagesTarget(item)+" tento text?",Foreground=Tone("stav-otazka"),FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap });
        box.Children.Add(new TextBlock { Text=text,Foreground=Brushes.Ivory,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8,2,0,4) });
        var row=new WrapPanel();
        var yes=new Button { Content="Ano, odeslat",Padding=new Thickness(10,2,10,2),Margin=new Thickness(0,0,6,0),Cursor=Cursors.Hand,Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko-silne") };
        var no=new Button { Content="Zpět",Padding=new Thickness(10,2,10,2),Cursor=Cursors.Hand,Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko") };
        row.Children.Add(yes);row.Children.Add(no);box.Children.Add(row);
        card.Children.Add(box);reply.IsReadOnly=true;
        no.Click+=delegate { card.Children.Remove(box);reply.IsReadOnly=false; };
        yes.Click+=delegate {
            WaitButton(yes,"Odesílám…");no.IsEnabled=false;
            MessagesSendReply(item,text,delegate(string error) {
                if(error==null) Say("Odesláno.");
                else { Say("Neodešlo se: "+error);card.Children.Remove(box);reply.IsReadOnly=false; }
            });
        };
    }
    // „Odeslat do Slack · #kanál („předmět“)“ – stejný popis kam pro potvrzení v okně i na webu.
    static string MessagesTarget(Dictionary<string,object> item) {
        return "Odeslat do "+MessagesField(item,"source")+" · "+MessagesField(item,"conversation")+
            (MessagesField(item,"subject").Length>0?" („"+MessagesField(item,"subject")+"“)":"");
    }

    // Odeslání nového mailu po potvrzení (okno Nový mail nebo karta s návrhem od session): žádost new-mail-<id>.json
    // s confirmed=true a „connect.py messages new-mail <id>“. Kontrolu (režim send, zapnutá schránka, adresy) dělá konektor.
    // done(null) = odesláno, jinak text chyby. Bez opakování.
    void MessagesSendNew(Dictionary<string,object> mail,Action<string> done) {
        string ident=Guid.NewGuid().ToString("N").Substring(0,12);
        var request=new Dictionary<string,object>();
        foreach(string name in new[]{"source","to","cc","subject","text"}) { object value;if(mail.TryGetValue(name,out value)) request[name]=value; }
        request["confirmed"]=true;
        try { File.WriteAllText(Path.Combine(bridgeDir,"new-mail-"+ident+".json"),new JavaScriptSerializer().Serialize(request),new UTF8Encoding(false)); }
        catch(IOException err) { done(err.Message);return; } catch(UnauthorizedAccessException err) { done(err.Message);return; }
        RunConnector("messages new-mail "+ident,delegate(List<string> lines,string error) {
            var result=MessagesResult("new-mail-"+ident+".out.json");
            if(error==null && MessagesField(result,"status")=="ok") done(null);
            else done(error??(result==null?"konektor neodpověděl":MessagesField(result,"text")));
        });
    }

    // Schránky, ze kterých jde psát: zapnuté poštovní zdroje z posledního stažení (gmail:<účet>, imap:<účet>), které se přihlásily.
    List<string> MessagesMailboxes() {
        return messagesSources.Where(s => (MessagesField(s,"name").Split(':')[0]=="gmail" || MessagesField(s,"name").Split(':')[0]=="imap") && s.ContainsKey("ok") && s["ok"] is bool && (bool)s["ok"])
            .Select(s => MessagesField(s,"name")).ToList();
    }

    Window newMailWindow;
    void ShowNewMail() {
        if(newMailWindow!=null) { newMailWindow.Activate();return; }
        if(messagesMode!="send") { Say("Nový mail jde poslat jen v režimu odesílání (komunikace.txt: mode = send).");return; }
        var boxes=MessagesMailboxes();
        if(boxes.Count==0) { Say("Žádná přihlášená schránka v Komunikaci (sources = gmail:<účet> nebo imap:<účet>).");return; }
        var panel=new StackPanel { Margin=new Thickness(12,10,12,10) };
        Func<string,UIElement,UIElement> row=(label,field) => {
            var line=new DockPanel { Margin=new Thickness(0,0,0,5) };
            var name=new TextBlock { Text=label,Width=70,Foreground=PultDim,VerticalAlignment=VerticalAlignment.Center };
            DockPanel.SetDock(name,Dock.Left);line.Children.Add(name);line.Children.Add(field);
            panel.Children.Add(line);return line;
        };
        var mailbox=new ComboBox { ItemsSource=boxes,SelectedIndex=0,ToolTip="Ze které schránky mail odejde" };
        var to=new TextBox { ToolTip="Adresy oddělené čárkou, např. Jana Nová <jana@firma.cz>, petr@firma.cz" };
        var cc=new TextBox { ToolTip="Kopie (nepovinné), adresy oddělené čárkou" };
        var subject=new TextBox();
        var body=new TextBox { TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,MinHeight=160,MaxHeight=360,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Background=Tone("papir"),FontSize=13 };
        row("Schránka",mailbox);row("Komu",to);row("Kopie",cc);row("Předmět",subject);
        panel.Children.Add(body);
        var confirm=new StackPanel { Margin=new Thickness(0,6,0,0) };
        var buttons=new WrapPanel { Margin=new Thickness(0,8,0,0) };
        var send=new Button { Content="Odeslat…",ToolTip="Ukáže celý mail; odešle se až po druhém potvrzení.",Padding=new Thickness(10,2,10,2),Margin=new Thickness(0,0,6,0),
            Cursor=Cursors.Hand,Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko") };
        buttons.Children.Add(send);panel.Children.Add(buttons);panel.Children.Add(confirm);
        var fields=new Control[]{mailbox,to,cc,subject,body};
        send.Click+=delegate {
            if(to.Text.Trim().Length==0 || subject.Text.Trim().Length==0 || body.Text.Trim().Length==0) { Say("Vyplň Komu, Předmět a text.");return; }
            var mail=new Dictionary<string,object>{{"source",(string)mailbox.SelectedItem},{"to",to.Text.Trim()},{"cc",cc.Text.Trim()},
                {"subject",subject.Text.Trim()},{"text",body.Text.Trim()}};
            foreach(var f in fields) f.IsEnabled=false;
            send.IsEnabled=false;confirm.Children.Clear();
            confirm.Children.Add(new TextBlock { Text=T("Odeslat tento mail?\nSchránka: ")+mail["source"]+"\nKomu: "+mail["to"]+((string)mail["cc"]!=""?"\nKopie: "+mail["cc"]:"")+
                "\nPředmět: "+mail["subject"],Foreground=Tone("stav-otazka"),FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap });
            confirm.Children.Add(new TextBlock { Text=(string)mail["text"],Foreground=Brushes.Ivory,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8,2,0,4) });
            var choice=new WrapPanel();
            var yes=new Button { Content="Ano, odeslat",Padding=new Thickness(10,2,10,2),Margin=new Thickness(0,0,6,0),Cursor=Cursors.Hand,Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko-silne") };
            var back=new Button { Content="Zpět",Padding=new Thickness(10,2,10,2),Cursor=Cursors.Hand,Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko") };
            choice.Children.Add(yes);choice.Children.Add(back);confirm.Children.Add(choice);
            Action unlock=delegate { confirm.Children.Clear();send.IsEnabled=true;foreach(var f in fields) f.IsEnabled=true; };
            back.Click+=delegate { unlock(); };
            yes.Click+=delegate {
                WaitButton(yes,"Odesílám…");back.IsEnabled=false;
                MessagesSendNew(mail,delegate(string error) {
                    if(error==null) { Say("Mail odeslán.");if(newMailWindow!=null) newMailWindow.Close(); }
                    else { Say("Neodešlo se: "+error);unlock(); }
                });
            };
        };
        newMailWindow=new Window { Title="Abyssa · nový mail",Width=520,SizeToContent=SizeToContent.Height,MinWidth=360,Background=PultPaper,
            Content=new ScrollViewer { Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto },WindowStartupLocation=WindowStartupLocation.CenterScreen };
        newMailWindow.Closed+=delegate { newMailWindow=null; };
        newMailWindow.Show();to.Focus();
    }

    Dictionary<string,object> MessagesResult(string name) {
        string path=Path.Combine(bridgeDir,name);
        try {
            if(!File.Exists(path)) return null;
            string text=File.ReadAllText(path,Encoding.UTF8);File.Delete(path);
            return new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(text);
        } catch(IOException) { return null; } catch(UnauthorizedAccessException) { return null; } catch(ArgumentException) { return null; } catch(InvalidOperationException) { return null; }
    }

    void ShowMessages() {
        // Okno už je otevřené: samotné Activate() nevrátí okno složené na lištu a ve velínu (pult přes celý monitor)
        // ho nemusí dostat nad pult – klik na ✉ Komunikace pak vypadal, že nereaguje (rozhodnutí 15. 12. 2026).
        if(messagesWindow!=null) {
            if(messagesWindow.WindowState==WindowState.Minimized) messagesWindow.WindowState=WindowState.Normal;
            if(!messagesWindow.IsVisible) messagesWindow.Show();
            messagesWindow.Topmost=true;messagesWindow.Topmost=false;   // jednou dopředu, „vždy navrchu“ nezůstane
            messagesWindow.Activate();
            return;
        }
        var dock=new DockPanel();
        messagesHead=new TextBlock { Foreground=PultDim,FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(12,0,12,6) };
        var top=new WrapPanel { Margin=new Thickness(12,10,12,4) };
        top.Children.Add(new TextBlock { Text=T("Komunikace"),FontSize=18,FontWeight=FontWeights.Bold,Foreground=Brushes.Ivory,Margin=new Thickness(0,0,12,0) });
        Func<string,string,Action,Button> tool=(label,tip,act) => {
            var b=new Button { Content=label,ToolTip=tip,Padding=new Thickness(8,1,8,1),Margin=new Thickness(0,0,6,0),Cursor=Cursors.Hand,
                Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko"),VerticalAlignment=VerticalAlignment.Center };
            b.Click+=delegate { act(); };top.Children.Add(b);return b;
        };
        tool("Stáhnout teď","Stáhnout nové zprávy hned",delegate { if(messagesMode!="off" && !messagesFetching) MessagesFetch(); });
        tool("Nový mail…","Napsat nový mail (jen v režimu send); odejde až po potvrzení",delegate { ShowNewMail(); });
        tool("Nastavení","komunikace.txt: režim (off / read / send), zdroje, interval, filtry",delegate { MessagesEdit(MessagesSettingsPath); });
        tool("Záznam","Co Abyssa stáhla a odeslala (bez textu zpráv a jmen)",delegate { MessagesEdit(MessagesLogPath); });
        DockPanel.SetDock(top,Dock.Top);dock.Children.Add(top);
        DockPanel.SetDock(messagesHead,Dock.Top);dock.Children.Add(messagesHead);
        messagesWait=new Border { Margin=new Thickness(12,0,12,4) };MessagesWaitShow();
        DockPanel.SetDock(messagesWait,Dock.Top);dock.Children.Add(messagesWait);
        messagesList=new StackPanel { Margin=new Thickness(12,0,12,10) };
        dock.Children.Add(new ScrollViewer { Content=messagesList,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        messagesWindow=new Window { Title="Abyssa · komunikace",Width=520,Height=680,MinWidth=340,MinHeight=260,Background=PultPaper,Content=dock,
            WindowStartupLocation=WindowStartupLocation.CenterScreen };
        messagesWindow.Closed+=delegate { messagesWindow=null;messagesList=null;messagesHead=null;messagesWait=null; };
        messagesWindow.KeyDown+=delegate(object sender,KeyEventArgs e) { if(e.Key==Key.Escape) messagesWindow.Close(); };
        messagesWindow.Show();
        // Soubor s nastavením (výchozí: vypnuto) založí konektor při prvním „messages fetch“; okno ho rovnou ukáže.
        if(!File.Exists(MessagesSettingsPath)) RunConnector("messages fetch",delegate(List<string> lines,string error) { MessagesRefresh(); });
        MessagesRefresh();
    }

    void MessagesEdit(string path) {
        try {
            if(!File.Exists(path)) File.WriteAllText(path,"");
            Process.Start("notepad.exe","\""+path+"\"");
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(System.ComponentModel.Win32Exception) {}
    }
}
