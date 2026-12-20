using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

// Skutečný text z okna terminálu v pultu (uživatel 7. 12. 2026: „vidím terminál, ale nemůžu kopírovat, nemůžem v pultu
// ukázat místo přepisu přímo onen terminál?“ → zvolil „text z okna + živý obraz“).
// Jak: Windows Terminal zpřístupňuje obsah obrazovky přes UI Automation (standard Windows, stejnou cestou text čte
// předčítač obrazovky Narrator). Pult si ho přečte z okna session (TermControl = plocha terminálu ve vpředu otevřené
// záložce) a ukáže jako text, který jde označit a kopírovat (Ctrl+C, Ctrl+Shift+C, pravé tlačítko). Je to přesně to,
// co je v terminálu, jen bez barev. Okno se nikam nevkládá ani se nepřepíná, čte se jen text (zhruba 1 ms).
// Kdy co: přepínač v hlavičce Terminál (pamatuje si pult-terminal-rezim.txt):
//   Okno   = skutečné okno terminálu na stole velínu (VelinDesk.cs; výchozí ve velínu, jde v něm posouvat i psát),
//   Obraz  = živý obraz okna v řádku pultu (VelinLive.cs; jen obraz, posouvat nejde),
//   Text   = text z okna (tady; označit, kopírovat), Přepis = výtah z rozhovoru (PultTerminal.cs, jako dřív).
// „Kopírovat“ v hlavičce zkopíruje text okna rovnou, ať je vidět cokoli.
// Mimo velín, nebo když obraz nejde (okno složené na liště), je vidět text. Přepis rozhovoru (PultTerminal.cs) zůstává
// zálohou, když okno session neznám, vpředu je jiná záložka nebo okno text nedá (třeba starý konzolový hostitel).
// Rozdělené okno (víc panelů v jedné záložce): bere se první panel.
partial class Abyssa {
    static readonly string termModePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","pult-terminal-rezim.txt");
    const int TermWindowLines=400;   // kolik posledních řádků okna pult ukáže (víc už se v pultu nečte)
    string termSource;               // obraz | okno | prepis – co je teď vidět
    TextBlock termCopyLink,termDetachLink;
    readonly System.Collections.Generic.Dictionary<string,TextBlock> termModeLinks=new System.Collections.Generic.Dictionary<string,TextBlock>();
    static readonly string[] TermModes={ "okno","obraz","text","prepis" };
    readonly HashSet<IntPtr> termTextless=new HashSet<IntPtr>();   // okna, která text nedala → pro ně přepis

    // Zvolený režim (okno | obraz | text | prepis); výchozí okno. Okno a obraz jen ve velínu – jinde z nich je text.
    string termModeCached;double termModeRead;
    string TermMode() {
        if(termModeCached==null || Now>termModeRead) {
            termModeRead=Now+2;termModeCached="okno";
            try { if(File.Exists(termModePath)) { string m=File.ReadAllText(termModePath).Trim().ToLowerInvariant();if(TermModes.Contains(m)) termModeCached=m; } }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
        return termModeCached;
    }

    // Okno, ze kterého jde číst text session; Zero = číst nejde (pak přepis).
    IntPtr TermTextHost(SessionInfo s) {
        IntPtr host;
        if(!sessionHosts.TryGetValue(s.Key,out host) || !IsWindow(host) || termTextless.Contains(host) || WrongTab(s,host)!=null) return IntPtr.Zero;
        return host;
    }

    FrameworkElement BuildTermHeader() {
        var links=new StackPanel { Orientation=Orientation.Horizontal };
        var tips=new System.Collections.Generic.Dictionary<string,string> {
            { "okno","Skutečné okno terminálu na stole nahoře ve velínu: posouvat, označovat, psát." },
            { "obraz","Živý obraz okna tady v řádku (jen obraz, posouvat nejde)." },
            { "text","Text z okna terminálu: jde označit a kopírovat, bez barev." },
            { "prepis","Výtah z přepisu rozhovoru (jako dřív)." } };
        foreach(string mode in TermModes) {
            string m=mode;
            var link=TermLink(m=="prepis"?"Přepis":char.ToUpper(m[0])+m.Substring(1),tips[m]);
            link.Margin=new Thickness(8,0,0,3);
            link.MouseLeftButtonUp+=delegate {
                try { File.WriteAllText(termModePath,m); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                termModeCached=m;PultFrame();
            };
            termModeLinks[m]=link;links.Children.Add(link);
        }
        termCopyLink=TermLink("Kopírovat","Zkopírovat celý text terminálu do schránky.");
        termCopyLink.Margin=new Thickness(16,0,2,3);
        termCopyLink.MouseLeftButtonUp+=delegate { TermCopyAll(); };
        links.Children.Add(termCopyLink);
        // Odklopit (vestavěný terminál K4): session z tmuxu Abyssy otevře i v okně Windows Terminalu (Terminals.cs DetachToWindow).
        // Tady v hlavičce, protože session, která čeká nebo je hotová, má ve velínu kartu, ne svitek (rozhodnutí 15. 12. 2026:
        // „není tam takové tlačítko“) – svitek s tlačítkem pod sebou mají jen ostatní session.
        termDetachLink=TermLink("Odklopit","Otevře tuhle session i v samostatném okně Windows Terminalu (třeba na druhý monitor). Na stole zůstane, obě místa jsou živá.");
        termDetachLink.Margin=new Thickness(12,0,2,3);
        termDetachLink.MouseLeftButtonUp+=delegate { SessionInfo s;if(termKey!=null && sessions.TryGetValue(termKey,out s)) DetachToWindow(s); };
        links.Children.Add(termDetachLink);
        var head=new DockPanel { LastChildFill=true };
        DockPanel.SetDock(links,Dock.Right);
        head.Children.Add(links);head.Children.Add(termHead);
        return head;
    }

    TextBlock TermLink(string text,string tip) {
        var t=new TextBlock { Text=text,Foreground=Tone("pult-terminal-nastroj"),FontSize=12,Cursor=Cursors.Hand,Margin=new Thickness(10,0,2,3),
            TextDecorations=TextDecorations.Underline,ToolTip=tip };
        return t;
    }

    // Zvolený režim podtržený a jasnější; Okno a Obraz jen ve velínu (jinde nemají kam).
    void TermLinksFrame(bool folded,string shown) {
        bool canLive=VelinDocked && velinLive;
        string chosen=TermMode();
        foreach(var p in termModeLinks) {
            bool offered=!folded && (canLive || p.Key=="text" || p.Key=="prepis");
            p.Value.Visibility=offered?Visibility.Visible:Visibility.Collapsed;
            bool on=p.Key==shown || (p.Key==chosen && shown==null);
            p.Value.FontWeight=on?FontWeights.Bold:FontWeights.Normal;
            p.Value.TextDecorations=on?null:TextDecorations.Underline;
            p.Value.Foreground=on?Tone("pult-terminal-ty"):Tone("pult-terminal-nastroj");
        }
        termCopyLink.Visibility=folded?Visibility.Collapsed:Visibility.Visible;
        SessionInfo cur;
        termDetachLink.Visibility=!folded && termKey!=null && sessions.TryGetValue(termKey,out cur) && CanDetach(cur)?Visibility.Visible:Visibility.Collapsed;
    }

    // „Kopírovat“ v hlavičce: text z okna (i když je vidět obraz), jinak celý výtah z přepisu.
    void TermCopyAll() {
        SessionInfo s;
        IntPtr host=termKey!=null && sessions.TryGetValue(termKey,out s)?TermTextHost(s):IntPtr.Zero;
        if(host!=IntPtr.Zero) {
            ThreadPool.QueueUserWorkItem(delegate {
                string text=ReadWindowText(host);
                pult.Dispatcher.BeginInvoke(new Action(delegate {
                    if(text!=null) { TermClipboard(text);PultSay("Text terminálu je ve schránce."); }
                    else { TermClipboard(string.Join("\r\n\r\n",termShown.Select(TermPlain)));PultSay("Okno text nedalo – zkopíroval"+Rod("a","")+" jsem výtah z přepisu."); }
                }));
            });
            return;
        }
        TermClipboard(string.Join("\r\n\r\n",termShown.Select(TermPlain)));
        PultSay("Výtah terminálu je ve schránce.");
    }

    // Obnova textu z okna: jednou za sekundu, mimo okno pultu (UI Automation se ptá jiného programu).
    void TermWindowRefresh(SessionInfo s,IntPtr host) {
        if((DateTime.UtcNow-termChecked).TotalSeconds<1 || Interlocked.CompareExchange(ref termBusy,1,0)!=0) return;
        termChecked=DateTime.UtcNow;
        string key=s.Key;
        ThreadPool.QueueUserWorkItem(delegate {
            string text=ReadWindowText(host);
            pult.Dispatcher.BeginInvoke(new Action(delegate {
                termBusy=0;
                if(termKey!=key || termSource!="okno") return;
                if(text==null) { termTextless.Add(host);termChecked=DateTime.MinValue;return; }   // příště přepis
                ShowWindowText(text);
            }));
        });
    }

    void ShowWindowText(string text) {
        if(text==termShownStamp || TermSelecting()) return;
        termShownStamp=text;
        var line=new TermLine { Kind="screen",Text=text,Full=text };
        termShown=new List<TermLine> { line };
        bool atBottom=termScroll.VerticalOffset>=termScroll.ExtentHeight-termScroll.ViewportHeight-4;
        termLines.Blocks.Clear();
        // Bez zalamování by úzký pult ořízl pravý kraj; zalomení rámečky terminálu rozhodí, ale text zůstane celý.
        termLines.Blocks.Add(new Paragraph(new Run(text)) { Tag=line,Margin=new Thickness(0),FontFamily=new FontFamily("Cascadia Mono, Consolas"),
            FontSize=11.5,Foreground=Tone("pult-terminal-text") });
        if(atBottom) termScroll.Dispatcher.BeginInvoke(new Action(termScroll.ScrollToEnd),System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // Text plochy terminálu v okně; null = okno text nedává (není to Windows Terminal, okno zmizelo…).
    static string ReadWindowText(IntPtr host) {
        try {
            var root=AutomationElement.FromHandle(host);
            var areas=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ClassNameProperty,"TermControl"));
            foreach(AutomationElement area in areas) {
                object pattern;
                if(area.Current.IsOffscreen || !area.TryGetCurrentPattern(TextPattern.Pattern,out pattern)) continue;
                string text=((TextPattern)pattern).DocumentRange.GetText(-1) ?? "";
                // Konce řádků bez mezer, bez prázdného konce, jen posledních TermWindowLines řádků.
                var lines=text.Replace("\r\n","\n").Replace('\r','\n').Split('\n').Select(l => l.TrimEnd()).ToList();
                while(lines.Count>0 && lines[lines.Count-1].Length==0) lines.RemoveAt(lines.Count-1);
                return string.Join("\r\n",lines.Skip(Math.Max(0,lines.Count-TermWindowLines)));
            }
        }
        catch(ElementNotAvailableException) {} catch(InvalidOperationException) {} catch(ArgumentException) {}
        catch(System.Runtime.InteropServices.COMException) {}
        return null;
    }
}
