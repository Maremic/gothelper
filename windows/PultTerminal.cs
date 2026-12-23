using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

// Výstup terminálu přímo v pultu (uživatel 7. 12. 2026: „vidět terminál přímo nad tímto inputem, abych nemusel přes Ukázat
// běhat na okno, ale všechno viděl tady“).
// Jak: Claude Code zapisuje celý rozhovor do přepisu (transcript, soubor .jsonl v ~/.claude/projects/… v Linuxu; cestu
// pult zná z mostu – SessionInfo.Transcript, stejně jako hlídač zaseknutí v Health.cs). Pult čte jeho konec
// (\\wsl.localhost\<distribuce>\…) a ukáže posledních pár zpráv: tvoje zadání (›), odpovědi Clauda, nástroje (⚙) a jejich
// výsledek (⎿, chyba ✗). Obnovuje se samo, jakmile se přepis změní (kontrola po 1,5 s, čtení mimo okno pultu, takže se nic
// nezasekne). Okno Windows Terminalu se do pultu nevkládá (SetParent cizího okna je nespolehlivý – rozbíjí kreslení,
// klávesnici i DPI); přepis je to samé, co Claude vypsal, jen bez barev a animací.
// Kde: v řádku session v pultu, hned nad polem pro odpověď (u řádku, ve kterém píšeš; jinak u prvního).
// Nastavení bez programátora: %LOCALAPPDATA%\Gothelper\pult-terminal.txt = počet zpráv (výchozí 12, 0 = vypnuto);
// sbalit/rozbalit klikem na hlavičku „Terminál“ (pamatuje si pult-terminal-sbaleny).
// Kopírování (uživatel 7. 12. 2026: „v terminálu v pultu nejde kopírovat text“): výtah je jedno textové pole jen pro čtení
// (RichTextBox, standardní prvek Windows), takže jde označit myší, Ctrl+C (i Ctrl+Shift+C jako v terminálu), Ctrl+A.
// Pravé tlačítko nabídne i „Kopírovat celou zprávu“ a „Kopírovat vše“ – ty berou plný text, ne zkrácený (výtah ukazuje
// z výsledku nástroje jen první řádek a dlouhé zprávy utíná). Dokud máš v terminálu něco označené, výtah se
// nepřestavuje (jinak by výběr každých 1,5 s zmizel); nové zprávy doběhnou, jakmile klikneš jinam.
partial class Abyssa {
    static readonly string termCountPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-terminal.txt");
    static readonly string termFoldedPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-terminal-sbaleny");
    sealed class TermLine { public string Kind,Text,Full; }   // Text = co výtah ukáže, Full = celé (pro kopírování)
    Border termView;
    FlowDocument termLines;
    // Jméno zůstalo z dob ScrollVieweru (PR #66 na něj sahá); RichTextBox si posouvání dělá sám.
    RichTextBox termScroll;
    List<TermLine> termShown=new List<TermLine>();
    TextBlock termHead;
    string termKey,termShownStamp;
    long termLength=-1;
    DateTime termChecked;
    int termBusy;   // 1 = čtení běží na pozadí

    void PultTerminalFrame(List<PultItem> shown) {
        int count=TermCount();
        // JEDNA aktuální session pro všechno, co pult o terminálu ukazuje (uživatel 9. 12. 2026: „otevře okno terminálu a pod ním
        // ukáže přepis z jiné session … chci, aby se zobrazovala vždy jen jedna session najednou“). Dřív měl stůl ve velínu
        // vlastní ukazatel (deskKey) a výpis pod řádkem jiný (řádek s nejvyšším skóre, povolení vyhrávalo): stůl držel okno
        // session A, zatímco pod řádkem session B běžel přepis B – nebylo jasné, komu jde Ukončit a odpověď. Teď je
        // aktuální session jedna (deskKey) a okno na stole, živý obraz, text i přepis jsou vždy jen její, pod jejím řádkem.
        // Pořadí: řádek, ve kterém máš kurzor (píšeš, klikáš) → session vytažená klikem na svitek → dosavadní aktuální,
        // dokud je v pultu vidět (povolení jiné session ji násilím nepřebírá, 2ae5f91) → session, která chce povolení
        // (volba povolit / zamítnout hned pod terminálem) → první řádek se session.
        // Session bez řádku (začala pracovat, předala práci) se drží, dokud v ní pracuješ nebo dokud se neozve její nástupce.
        // Předaná session přijde o řádek hned, nástupce se ale ozve až za 6–12 s; stůl mezitím skákal na cizí session.
        PultItem pick=null;int rank=0;string focusKey=null;
        var rowsByKey=new Dictionary<string,PultItem>();
        bool ownDesk=TermMode()=="okno" && velinLive;   // bez stolu (malý pult) je pod řádkem jen výpis a platí pro všechny řádky
        deskWaiting.Clear();
        foreach(var i in shown) {
            PultRow r;
            if(i.Session==null || !pultRows.TryGetValue(i.Key,out r) || r.Body==null) continue;
            if(!rowsByKey.ContainsKey(i.Key)) rowsByKey[i.Key]=i;
            if(r.View.IsKeyboardFocusWithin) focusKey=i.Key;
            // Hotová session (skupina „✓ Hotovo“) nic nechce: stůl si sama nevezme ani nedrží, ukáže ji klik na její řádek.
            if(ownDesk && i.Order>=3) continue;
            deskWaiting.Add(i.Key);
            int score=IsPermItem(i)?2:1;
            if(score>rank) { rank=score;pick=i; }
        }
        deskHeld=false;
        // Session vytažená klikem i ta, která přišla sama, stůl po doběhnutí a chvíli klidu pustí; dál rozhodne běžné pořadí níž.
        SessionInfo came;
        if(ownDesk && deskByClick && deskKey!=null && sessions.TryGetValue(deskKey,out came) &&
           !DeskStays(deskWaiting.Contains(deskKey),came.PromptStamp>0,came.State=="idle",came.Children,DeskQuiet(came),DeskCalm)) deskByClick=false;
        if(focusKey!=null) { deskKey=focusKey;deskByClick=false; }
        else if(deskByClick && deskKey!=null && sessions.ContainsKey(deskKey)) {}
        else if(deskKey!=null && deskWaiting.Contains(deskKey)) deskByClick=false;
        else if(deskKey!=null && sessions.ContainsKey(deskKey) && (DeskBusy(DeskCalm) || DeskAwaitsSuccessor())) deskHeld=true;
        else { deskKey=pick!=null?pick.Key:null;deskByClick=false; }
        PultItem item=null;PultRow row=null;
        if(deskKey!=null && rowsByKey.TryGetValue(deskKey,out item)) row=pultRows[deskKey];
        pultCurrentKey=deskKey;   // ve velínu svítí i mezi svitky (Sessions.cs)
        // Aktuální session nemá v pultu řádek (vytažená svitkem, ale nic od tebe nechce): terminál se pod žádný cizí řádek
        // nedává – jen její okno na stole (DeskKeep), jinak nic.
        if(count==0 || row==null || item.Session.Transcript.Length==0 || item.Session.Distro.Length==0) { TermDetach();VelinLiveHide();DeskKeep();return; }
        if(termView==null) BuildTermView();
        // Karty mezi svitky (VelinQueue.cs) jsou úzké: hlavička „Terminál“ s přepínačem zůstane uprostřed pod stolem.
        if(QueueInScrolls && termSlotBox!=null) {
            if(termView.Parent!=termSlotBox) { TermDetach();termSlotBox.Children.Add(termView); }
        } else if(termView.Parent!=row.Body) {
            TermDetach();
            int at=row.Body.Children.IndexOf(row.Anchor);
            row.Body.Children.Insert(at<0?row.Body.Children.Count:at,termView);
        }
        var s=item.Session;
        if(termKey!=s.Key) { termKey=s.Key;termLength=-1;termShownStamp=null;termLines.Blocks.Clear();termShown.Clear();termChecked=DateTime.MinValue; }
        bool folded=File.Exists(termFoldedPath);
        // Co se ukáže (TerminalText.cs): ve velínu skutečné okno na stole (VelinDesk.cs) nebo živý obraz (VelinLive.cs), jinak –
        // nebo po přepnutí na „Text“ – skutečný text z okna terminálu (jde označit a kopírovat); přepis rozhovoru až jako
        // poslední záloha. Vždy jen session s (aktuální); když okno nejde (neznám ho, jiná záložka…), spadne se na text, pak přepis.
        string mode=TermMode(),liveNote=null;
        IntPtr textHost=TermTextHost(s);
        bool desk=mode=="okno" && velinLive && (DeskEmbedded(s) || DeskFrame(textHost));
        if(!desk) DeskRelease();
        bool live=!desk && !folded && (mode=="okno" || mode=="obraz") && VelinLiveFrame(s,out liveNote);
        if(!live) VelinLiveHide();
        IntPtr host=desk || folded || live || mode=="prepis"?IntPtr.Zero:textHost;
        string source=desk?"stul":live?"obraz":host!=IntPtr.Zero?"okno":"prepis";
        if(source!=termSource) { termSource=source;termShownStamp=null;termLength=-1;termChecked=DateTime.MinValue; }
        termHead.Text=(folded?"▸":"▾")+T("  Terminál · {0}",s.Title.Length>0?s.Title:s.Folder)+(folded?T("  (klik = rozbalit)"):desk?(deskShowsTerm?T("  · terminál nahoře na stole"):T("  · okno nahoře na stole")):live?T("  · živě"):
            source=="okno"?T("  · text z okna"):liveNote!=null && mode!="prepis"?T("  · přepis ({0})",liveNote):T("  · přepis"));
        TermLinksFrame(folded,folded?null:desk?"okno":live?"obraz":source=="okno"?"text":"prepis");
        termScroll.Visibility=folded || live || desk?Visibility.Collapsed:Visibility.Visible;
        if(live || desk) return;
        if(source=="okno") { termScroll.MaxHeight=Math.Max(200,pult.ActualHeight*.45);TermWindowRefresh(s,host);return; }
        termScroll.MaxHeight=Math.Max(140,pult.ActualHeight*.3);
        if(folded || (DateTime.UtcNow-termChecked).TotalSeconds<1.5 || Interlocked.CompareExchange(ref termBusy,1,0)!=0) return;
        termChecked=DateTime.UtcNow;
        string key=s.Key,path=@"\\wsl.localhost\"+s.Distro+s.Transcript.Replace('/','\\');
        long known=termLength;
        ThreadPool.QueueUserWorkItem(delegate {
            long length=-1;List<TermLine> lines=null;string failed=null;
            try { length=new FileInfo(path).Length;if(length!=known) lines=ReadTranscriptTail(path,count); }
            catch(IOException ex) { failed=ex.Message; } catch(UnauthorizedAccessException ex) { failed=ex.Message; }
            catch(ArgumentException ex) { failed=ex.Message; } catch(NotSupportedException ex) { failed=ex.Message; }
            // Dřív zůstal při chybě prázdný rámeček bez vysvětlení (7. 12. 2026: přepis za symlinkem ~/.claude-firma).
            if(failed!=null && known<0) lines=new List<TermLine> { new TermLine { Kind="info",Text=T("Přepis session nejde přečíst ({0}). Konektor po install --global zapisuje cestu bez symlinků.",failed) } };
            pult.Dispatcher.BeginInvoke(new Action(delegate {
                termBusy=0;
                if(termKey!=key || lines==null) return;
                // Když zrovna něco označuješ, délka se nezapíše – přepis se přečte znovu, až výběr skončí.
                if(ShowTermLines(lines)) termLength=length;
            }));
        });
    }

    int TermCount() {
        try { if(File.Exists(termCountPath)) { int n;if(int.TryParse(File.ReadAllText(termCountPath).Trim(),out n)) return Math.Max(0,Math.Min(n,300)); } }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        return 12;   // výchozí jen pár posledních zpráv (uživatel 7. 12.: „je toho na pultu moc“); víc v pult-terminal.txt
    }

    void TermDetach() {
        var parent=termView!=null?termView.Parent as Panel:null;
        if(parent!=null) parent.Children.Remove(termView);
    }

    void BuildTermView() {
        termHead=new TextBlock { Foreground=Tone("pult-titulek"),FontSize=12,Cursor=Cursors.Hand,Margin=new Thickness(2,0,0,3),
            FontFamily=new FontFamily("Palatino Linotype, Constantia, Georgia"),ToolTip=T("Co session vypsala (z přepisu rozhovoru). Klik = sbalit / rozbalit.") };
        termHead.TextTrimming=TextTrimming.CharacterEllipsis;
        termHead.MouseLeftButtonUp+=delegate {
            try { if(File.Exists(termFoldedPath)) File.Delete(termFoldedPath);else File.WriteAllText(termFoldedPath,"1"); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            termChecked=DateTime.MinValue;termLength=-1;PultFrame();
        };
        termLines=new FlowDocument { PagePadding=new Thickness(0),FontFamily=new FontFamily("Segoe UI"),FontSize=13 };
        termScroll=new RichTextBox { Document=termLines,IsReadOnly=true,IsReadOnlyCaretVisible=false,Background=Brushes.Transparent,
            BorderThickness=new Thickness(0),Padding=new Thickness(6,6,6,6),Foreground=Tone("pult-terminal-text"),
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            ToolTip=T("Označ myší a Ctrl+C. Pravé tlačítko: celá zpráva / vše.") };
        // Ctrl+Shift+C kopíruje jako ve Windows Terminalu (ruka je na to zvyklá); Ctrl+C a Ctrl+A umí pole samo.
        termScroll.InputBindings.Add(new KeyBinding(ApplicationCommands.Copy,Key.C,ModifierKeys.Control|ModifierKeys.Shift));
        termScroll.ContextMenu=BuildTermMenu();
        // Kolečko myši nad terminálem posouvá terminál, ne celý pult (dokud je kam).
        termScroll.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs e) {
            bool up=e.Delta>0;
            double max=termScroll.ExtentHeight-termScroll.ViewportHeight;
            if((up && termScroll.VerticalOffset>0) || (!up && termScroll.VerticalOffset<max)) {
                termScroll.ScrollToVerticalOffset(termScroll.VerticalOffset-e.Delta/3.0);e.Handled=true;
            }
        };
        // Po kliknutí jinam výběr skončí → doběhnou zprávy, které mezitím přibyly.
        // (Výběr se tu nemaže: když se otevře nabídka pravého tlačítka, fokus odejde do ní a „Kopírovat“ výběr potřebuje.)
        termScroll.LostKeyboardFocus+=delegate { termLength=-1;termChecked=DateTime.MinValue; };
        var box=new Border { Child=termScroll,Background=Tone("pult-terminal"),BorderBrush=PultRim,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(3) };
        var panel=new StackPanel();
        panel.Children.Add(BuildTermHeader());panel.Children.Add(box);
        termView=new Border { Child=panel,Margin=new Thickness(0,8,0,0) };
    }

    // Vrací false, když výtah nechal být kvůli rozdělanému výběru (přepis se pak přečte znovu).
    bool ShowTermLines(List<TermLine> lines) {
        string stamp=string.Join("\u0001",lines.Select(l => l.Kind+l.Text));
        if(stamp==termShownStamp) return true;
        if(TermSelecting()) return false;
        termShownStamp=stamp;
        termShown=lines;
        // Drží se dole, pokud jsi neodrolloval nahoru číst starší.
        bool atBottom=termScroll.VerticalOffset>=termScroll.ExtentHeight-termScroll.ViewportHeight-4;
        termLines.Blocks.Clear();
        if(lines.Count==0) termLines.Blocks.Add(new Paragraph(new Run(T("(v přepisu zatím nic není)"))) { Foreground=Tone("pult-terminal-vysledek"),FontSize=12,Margin=new Thickness(0) });
        var mono=new FontFamily("Cascadia Mono, Consolas");
        foreach(var l in lines) {
            var p=new Paragraph { Margin=new Thickness(0,1,0,1),Tag=l };
            switch(l.Kind) {
                case "you": p.Inlines.Add(new Run("› "+l.Text));p.Foreground=Tone("pult-terminal-ty");p.FontWeight=FontWeights.SemiBold;p.Margin=new Thickness(0,8,0,3);break;
                case "tool": p.Inlines.Add(new Run("⚙ "+l.Text));p.Foreground=Tone("pult-terminal-nastroj");p.FontFamily=mono;p.FontSize=11.5;break;
                case "result": case "error":
                    p.Inlines.Add(new Run("   ⎿ "+(l.Kind=="error"?"✗ ":"")+l.Text));p.FontFamily=mono;p.FontSize=11;
                    p.Foreground=l.Kind=="error"?Tone("riziko-nebezpeci"):Tone("pult-terminal-vysledek");break;
                default: p.Inlines.Add(new Run(l.Text));p.Foreground=Tone("pult-terminal-text");p.Margin=new Thickness(0,4,0,4);break;
            }
            termLines.Blocks.Add(p);
        }
        if(atBottom || termLines.Blocks.Count==0) termScroll.Dispatcher.BeginInvoke(new Action(termScroll.ScrollToEnd),System.Windows.Threading.DispatcherPriority.Loaded);
        return true;
    }

    // Označuješ / máš označeno / je otevřená nabídka kopírování → výtah nepřestavovat.
    bool TermSelecting() {
        return termScroll.IsMouseCaptured || (termScroll.ContextMenu!=null && termScroll.ContextMenu.IsOpen)
            || (termScroll.IsKeyboardFocusWithin && !termScroll.Selection.IsEmpty);
    }

    ContextMenu BuildTermMenu() {
        var menu=new ContextMenu();
        var copy=new MenuItem { Header=T("Kopírovat"),Command=ApplicationCommands.Copy,InputGestureText="Ctrl+C" };
        var message=new MenuItem { Header=T("Kopírovat celou zprávu") };
        var all=new MenuItem { Header=T("Kopírovat vše") };
        TermLine under=null;
        menu.Opened+=delegate {
            copy.CommandTarget=termScroll;
            // Zpráva pod myší (odstavec nese svůj TermLine); celá = bez zkrácení, které výtah dělá.
            var pos=termScroll.GetPositionFromPoint(Mouse.GetPosition(termScroll),true);
            var p=pos!=null?pos.Paragraph:null;
            under=p!=null?p.Tag as TermLine:null;
            message.IsEnabled=under!=null;
            all.IsEnabled=termShown.Count>0;
        };
        message.Click+=delegate { if(under!=null) TermClipboard(under.Full); };
        all.Click+=delegate { TermClipboard(string.Join("\r\n\r\n",termShown.Select(TermPlain))); };
        menu.Items.Add(copy);menu.Items.Add(message);menu.Items.Add(all);
        return menu;
    }

    static string TermPlain(TermLine l) {
        switch(l.Kind) {
            case "you": return "› "+l.Full;
            case "tool": return "⚙ "+l.Full;
            case "result": return "⎿ "+l.Full;
            case "error": return "⎿ ✗ "+l.Full;
            default: return l.Full;
        }
    }

    // Schránku může zrovna držet jiný program (COMException) – zkusí to ještě dvakrát, pak to vzdá potichu.
    static void TermClipboard(string text) {
        text=(text??"").Replace("\r\n","\n").Replace("\n","\r\n");
        for(int i=0;i<3;i++) {
            try { Clipboard.SetText(text);return; }
            catch(System.Runtime.InteropServices.COMException) { Thread.Sleep(60); }
        }
    }

    // ---- čtení přepisu (běží mimo okno pultu) ----
    // Přepis má jeden JSON na řádek; čte se jen konec (přepisy mají megabajty). Bere zprávy hlavní session (ne pomocných
    // agentů – isSidechain), přeskočí meta řádky, přemýšlení a systémové vložky (text začínající „<“).
    static List<TermLine> ReadTranscriptTail(string path,int count) {
        const int window=768*1024;
        string text;
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
            long from=Math.Max(0,f.Length-window);
            f.Seek(from,SeekOrigin.Begin);
            var bytes=new byte[f.Length-from];
            int read=0,n;
            while(read<bytes.Length && (n=f.Read(bytes,read,bytes.Length-read))>0) read+=n;
            text=Encoding.UTF8.GetString(bytes,0,read);
            if(from>0) { int nl=text.IndexOf('\n');text=nl<0?"":text.Substring(nl+1); }
        }
        var json=new JavaScriptSerializer { MaxJsonLength=int.MaxValue };
        var result=new List<TermLine>();
        foreach(string raw in text.Split('\n')) {
            string line=raw.Trim();
            if(line.Length==0 || (line.IndexOf("\"type\":\"assistant\"",StringComparison.Ordinal)<0 && line.IndexOf("\"type\":\"user\"",StringComparison.Ordinal)<0)) continue;
            Dictionary<string,object> row;
            try { row=json.DeserializeObject(line) as Dictionary<string,object>; } catch(ArgumentException) { continue; } catch(InvalidOperationException) { continue; }
            if(row==null || Flag(row,"isSidechain") || Flag(row,"isMeta")) continue;
            var message=Get(row,"message") as Dictionary<string,object>;
            if(message==null) continue;
            string role=Get(message,"role") as string ?? Get(row,"type") as string;
            var content=Get(message,"content");
            if(content is string) { AddTerm(result,role=="user"?"you":"claude",(string)content);continue; }
            var parts=content as IEnumerable;
            if(parts==null) continue;
            foreach(var part in parts.OfType<Dictionary<string,object>>()) {
                string type=Get(part,"type") as string;
                if(type=="text") AddTerm(result,role=="user"?"you":"claude",Get(part,"text") as string);
                else if(type=="tool_use") {
                    var input=Get(part,"input") as Dictionary<string,object>;
                    AddTerm(result,"tool",ToolSummary(Get(part,"name") as string,input,false),ToolSummary(Get(part,"name") as string,input,true));
                }
                else if(type=="tool_result") AddTerm(result,Flag(part,"is_error")?"error":"result",ResultText(Get(part,"content")));
            }
        }
        return result.Skip(Math.Max(0,result.Count-count)).ToList();
    }

    static object Get(Dictionary<string,object> d,string key) { object v;return d!=null && d.TryGetValue(key,out v)?v:null; }
    static bool Flag(Dictionary<string,object> d,string key) { return Get(d,key) is bool && (bool)Get(d,key); }

    static void AddTerm(List<TermLine> list,string kind,string text,string full=null) {
        text=(text??"").Trim();
        if(text.Length==0) return;
        // Celý text pro kopírování (strop jen proti obřím výpisům, ať schránka nedostane megabajty).
        full=(full??text).Trim().Replace("\r","");
        if(full.Length>100000) full=full.Substring(0,100000)+" …";
        if((kind=="you" || kind=="claude") && (text.StartsWith("<") || text.StartsWith("Caveat:"))) return;
        if(kind=="result" || kind=="error") {
            // Výsledek nástroje: první neprázdný řádek (celé výpisy patří do terminálu).
            text=text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length>0) ?? "";
            if(text.Length>200) text=text.Substring(0,200)+"…";
        } else {
            text=text.Replace("**","").Replace("\r","");
            if(text.Length>2400) text=text.Substring(0,2400)+" …";
        }
        if(text.Length>0) list.Add(new TermLine { Kind=kind,Text=text,Full=full });
    }

    // whole = celý příkaz / popis (pro kopírování), jinak první řádek do 160 znaků (výtah).
    static string ToolSummary(string name,Dictionary<string,object> input,bool whole) {
        name=name??T("nástroj");
        if(name.StartsWith("mcp__")) { var p=name.Split(new[] { "__" },StringSplitOptions.None);name=p[p.Length-1]; }
        string what="";
        foreach(string key in new[] { "description","command","file_path","path","pattern","query","url","skill","subject","prompt" }) {
            var v=Get(input,key) as string;
            if(!string.IsNullOrWhiteSpace(v)) { what=v.Trim();break; }
        }
        if(!whole) {
            what=what.Split('\n')[0];
            if(what.Length>160) what=what.Substring(0,160)+"…";
        }
        return what.Length>0?name+" · "+what:name;
    }

    static string ResultText(object content) {
        if(content is string) return (string)content;
        var parts=content as IEnumerable;
        if(parts==null) return "";
        var sb=new StringBuilder();
        foreach(var part in parts.OfType<Dictionary<string,object>>()) {
            var t=Get(part,"text") as string;
            if(t!=null) sb.AppendLine(t);
            else if(Get(part,"type") as string=="image") sb.AppendLine(T("[obrázek]"));
        }
        return sb.ToString();
    }
}
