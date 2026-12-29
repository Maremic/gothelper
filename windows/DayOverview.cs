using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Přehled dne (rozhodnutí 7. 12. 2026, návrh 3): co která session dnes udělala – commity, pushe, nové a sloučené PR, zápisy
// kontextu. Píše to konektor (connect.py note_milestone) do %LOCALAPPDATA%\Gothelper\prehled\<datum>.tsv, řádek po kroku:
// čas, session, druh, podrobnost. Tady se to jen čte a seskupí podle session; ◀ ▶ přepíná dny, Kopírovat dá text do schránky
// (třeba do ZACNI-TU nebo úkolníčku). Nic se nikam neposílá.
// Pod tím sekce Telemetrie (K3, 14. 12. 2026): hotový text z connect.py analytika (<datum>-otel.txt) – cena session, čekání
// na povolení, chyby nástrojů, režie hooků. Okno nic nepočítá, jen ho připojí; „Načíst z historie“ ho přepočítá.
// Nahoře ranní přehled (26. 12. 2026): hotový text z connect.py rano (<datum>-rano.txt) – co čeká, co stojí, termíny, nesloučené
// větve. Dělá ho časovač ve WSL, i když Abyssa neběží; výchozí je vypnuto (prehled-ranni.txt). Nerozhodnuté týdenní novinky
// (novinky.tsv) mají u dneška tlačítka: Zkusit = quest, Ne = důvod, který si příští výběr novinek přečte. Pod nimi pár questů
// bez termínu (questy-dnes.tsv) s Hotovo / Za týden / Zahodit, aby nezapadly, když člověk questy sám neotevírá. Stejná tlačítka
// mají questy s prošlým termínem (terminy-dnes.tsv), jinak by se v přehledu opakovaly každé ráno.
// Tamtéž chodí i týdenní výběr z komunit (connector/komunita.py): název začíná jménem projektu a u přínosu je licence.
// Opakované opravy (opravy.tsv): co člověk vytýkal ve víc session. Opravit zdroj / Zapsat pravidlo jen založí quest, Ne ho nenabídne.
partial class Abyssa {
    static readonly string dayDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","prehled");
    Window dayWindow;
    static readonly string handoffPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","predavka.txt");

    // Osobní postup z predavka.txt (stejný soubor čte konektor, connect.py handoff_file): „kde = paměť, předávka“ = kam se
    // zapisuje kontext, „úkoly do = úkolníčku“ = kam patří úkoly. Bez řádku platí obecné výchozí hodnoty kostry.
    static string HandoffSetting(string key,string fallback) {
        string found=fallback;
        try {
            if(!File.Exists(handoffPath)) return fallback;
            foreach(string raw in File.ReadAllLines(handoffPath,Encoding.UTF8)) {
                string line=raw.Split('#')[0];
                int eq=line.IndexOf('=');
                if(eq<0) continue;
                string name=line.Substring(0,eq).Trim().ToLowerInvariant(),value=line.Substring(eq+1).Trim();
                if((name==key || (key=="ukoly do" && name=="úkoly do")) && value.Length>0) found=value;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return found;
    }
    static string ContextPlaces() { return HandoffSetting("kde","paměť, předávka"); }

    void CreateDayMenu(Forms.ContextMenuStrip menu) {
        menu.Items.Add("Přehled dne – co session udělaly…",null,delegate { ShowDay(DateTime.Today); });
        // Ranní přehled se ozve proužkem (nebere klávesnici, klik ho otevře). Čeká, až je člověk u počítače, a zůstane, dokud ho
        // neotevře nebo nezavře; teprve pak se den zapíše jako vyřízený, takže ho nespolkne ani restart Abyssy.
        morningTimer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromSeconds(20) };
        morningTimer.Tick+=delegate { MorningCheck(); };
        morningTimer.Start();
    }

    System.Windows.Threading.DispatcherTimer morningTimer;
    static readonly string morningSeenPath=Path.Combine(dayDir,"rano-ukazano.txt");
    static string MorningPath(DateTime day) { return Path.Combine(dayDir,day.ToString("yyyy-MM-dd")+"-rano.txt"); }

    Window morningBar;
    string morningBarDay="";

    void MorningCheck() {
        string today=DateTime.Today.ToString("yyyy-MM-dd"),first;
        if(morningBar!=null && morningBarDay!=today) { morningBar.Close();morningBar=null; }   // včerejší už neplatí
        if(morningBar!=null || IdleSeconds()>30) return;
        try {
            if(!File.Exists(MorningPath(DateTime.Today))) return;
            if(File.Exists(morningSeenPath) && File.ReadAllText(morningSeenPath).Trim()==today) return;
            first=File.ReadLines(MorningPath(DateTime.Today),Encoding.UTF8).FirstOrDefault()??"";
        } catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        // „Sestaveno 07:30 · čeká na tebe 2 · …“ → bez času.
        int dot=first.IndexOf(" · ");
        morningBarDay=today;
        morningBar=MorningBar(dot<0?"":first.Substring(dot+3),delegate { MorningSeen();ShowDay(DateTime.Today); },MorningSeen);
        ShowNotice(morningBar);
    }

    // Proužky nahoře uprostřed (ranní přehled, aktualizace – Aktualizace.cs): neberou klávesnici a řadí se pod sebe.
    void ShowNotice(Window bar) {
        var handle=new System.Windows.Interop.WindowInteropHelper(bar).EnsureHandle();
        WriteStyle(handle,-20,ReadStyle(handle,-20)|0x08000000|0x80);   // GWL_EXSTYLE: WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
        PlaceNotices();   // už před ukázáním, ať neproblikne jinde
        bar.Show();PlaceNotices();
    }
    void PlaceNotices() {
        // Pod místem, kde se ukazují krátké zprávy (SentToast), ať se nepřekrývají.
        var area=SystemParameters.WorkArea;double top=area.Top+120;
        foreach(var bar in new[]{morningBar,updateBar}) {
            if(bar==null) continue;
            bar.Left=area.Left+(area.Width-bar.Width)/2;bar.Top=top;top+=bar.ActualHeight+8;
        }
    }

    void MorningSeen() {
        if(morningBar!=null) { morningBar.Close();morningBar=null;PlaceNotices(); }
        try { File.WriteAllText(morningSeenPath,morningBarDay); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    Window MorningBar(string counts,Action open,Action close) {
        return NoticeBar(T("Ranní přehled je připravený"),counts,T("Klepnutím otevřeš, × zavře do zítřka."),open,close,null);
    }
    // open = co udělá klik na proužek (null = nic), actions = tlačítka dole. Prázdný text se vynechá.
    Window NoticeBar(string title,string detail,string foot,Action open,Action close,List<KeyValuePair<string,Action>> actions) {
        var words=new StackPanel();
        words.Children.Add(new TextBlock { Text=title,FontSize=17,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.Bold,Foreground=Tone("stav-hotovo") });
        if(detail.Length>0) words.Children.Add(new TextBlock { Text=detail,FontSize=13,Foreground=Brushes.Ivory,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0) });
        if(foot.Length>0) words.Children.Add(new TextBlock { Text=foot,FontSize=12,Foreground=PultDim,Margin=new Thickness(0,3,0,0) });
        if(actions!=null && actions.Count>0) {
            var buttons=new WrapPanel { Margin=new Thickness(0,8,0,0) };
            foreach(var action in actions) {
                var run=action.Value;var b=HubButton(action.Key,buttons.Children.Count==0);
                b.Background=Tone(buttons.Children.Count==0?"pult-tlacitko-silne":"pult-tlacitko");b.Margin=new Thickness(0,0,8,0);
                b.Click+=delegate { run(); };buttons.Children.Add(b);
            }
            words.Children.Add(buttons);
        }
        var x=new TextBlock { Text="×",FontSize=20,Foreground=PultDim,Padding=new Thickness(10,0,2,6),VerticalAlignment=VerticalAlignment.Top,ToolTip=T("Zavřít") };
        x.MouseLeftButtonUp+=(o,e) => { e.Handled=true;close(); };
        var row=new DockPanel();DockPanel.SetDock(x,Dock.Right);row.Children.Add(x);row.Children.Add(words);
        var frame=new Border { Child=row,Background=PultPaper,BorderBrush=Tone("stav-hotovo"),BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(8),Padding=new Thickness(14,10,8,10) };
        var bar=new Window { Title="Abyssa",WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
            Topmost=true,ShowActivated=false,Width=460,SizeToContent=SizeToContent.Height,Content=frame };
        if(open!=null) { bar.Cursor=System.Windows.Input.Cursors.Hand;frame.MouseLeftButtonUp+=delegate { open(); }; }
        return bar;
    }

    // Řádek novinky.tsv: id, název, přínos, první krok, odkaz (rano.py publish). Id jde do příkazu, proto jen bezpečné znaky.
    static List<string[]> ParseNews(string text) {
        return (text??"").Replace("\r","").Split('\n').Select(l => l.Split('\t')).Where(f => f.Length==5 && SafeArg(f[0],"^[0-9a-f]{4,20}$")).ToList();
    }

    // Řádek questy-dnes.tsv: číslo, den vzniku, krátký text, celý text (rano.py publish). V terminy-dnes.tsv je druhý den termínu.
    static List<string[]> ParseDayQuests(string text) {
        return (text??"").Replace("\r","").Split('\n').Select(l => l.Split('\t')).Where(f => f.Length==4 && SafeArg(f[0],"^[0-9]{1,6}$")).ToList();
    }

    static string DayFile(string name) {
        try { string path=Path.Combine(dayDir,name);return File.Exists(path)?File.ReadAllText(path,Encoding.UTF8):""; }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        return "";
    }

    UIElement DayQuestCard(string[] rec,bool late=false) {
        var card=new StackPanel();
        DateTime day;
        string head="quest:"+rec[0]+(DateTime.TryParse(rec[1],out day)?" · "+(late?T("termín {0}",day.ToString("d. M.")):T("z {0}",day.ToString("d. M."))):"");
        card.Children.Add(new TextBlock { Text=head,FontSize=11.5,Foreground=Brushes.DimGray });
        card.Children.Add(new TextBlock { Text=rec[2],ToolTip=new TextBlock { Text=rec[3],TextWrapping=TextWrapping.Wrap,MaxWidth=600 },FontSize=13,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4) });
        var row=new WrapPanel();card.Children.Add(row);
        var failed=new TextBlock { FontSize=12,TextWrapping=TextWrapping.Wrap,Visibility=Visibility.Collapsed };card.Children.Add(failed);
        Action<string,string,string,string> make=(label,tip,choice,after) => {
            var b=new Button { Content=label,ToolTip=tip,Padding=new Thickness(10,2,10,2),Margin=new Thickness(0,0,6,0) };
            b.Click+=delegate {
                row.IsEnabled=false;
                RunConnector("rano-quest "+rec[0]+" "+choice,delegate(List<string> lines,string error) {
                    row.IsEnabled=error!=null;
                    if(error!=null) { failed.Text=T("Nezapsalo se: {0}",error);failed.Visibility=Visibility.Visible;return; }
                    failed.Visibility=Visibility.Collapsed;
                    row.Children.Clear();row.Children.Add(new TextBlock { Text=after,Foreground=Brushes.DimGray });
                });
            };
            row.Children.Add(b);
        };
        make(T("Hotovo"),T("Odškrtne quest."),"hotovo",T("✓ odškrtnuto"));
        make(T("Za týden"),T("Quest zůstane, přehled ho týden nenabídne."),"tyden",T("odloženo o týden"));
        make(T("Zahodit"),T("Odškrtne quest s poznámkou „zahozeno“. Nic se nemaže, v questech ho jde vrátit."),"zahodit",T("✕ zahozeno"));
        return new Border { Child=card,BorderBrush=Brushes.Silver,BorderThickness=new Thickness(1),Padding=new Thickness(8,5,8,5),Margin=new Thickness(0,0,0,6) };
    }

    // Seznam nesloučených větví je nejdelší část a málokdy spěchá: oddělí ho řádek, který píše rano.py (BRANCHES).
    const string DayBranches="── Nesloučené větve a PR ──";
    static string[] SplitBranches(string text) {
        int at=(text??"").IndexOf(DayBranches);
        if(at<0) return new[] { text,null };
        int end=text.IndexOf("\n── ",at+DayBranches.Length);   // další část okna (Co session udělaly, Telemetrie)
        string part=(end<0?text.Substring(at):text.Substring(at,end-at)).Substring(DayBranches.Length).Trim();
        return new[] { (text.Substring(0,at).TrimEnd()+(end<0?"":"\n\n"+text.Substring(end+1))).Trim(),part };
    }

    // Řádek opravy.tsv: id, kolikrát a kdy naposled, název, co se děje, náprava, citace oddělené „ ¦ “ (rano.py publish).
    static List<string[]> ParseFixes(string text) {
        return (text??"").Replace("\r","").Split('\n').Select(l => l.Split('\t')).Where(f => f.Length==6 && SafeArg(f[0],"^[0-9a-f]{4,20}$")).ToList();
    }

    UIElement FixCard(string[] rec) {
        var card=new StackPanel();
        Action<string,FontWeight,double,Brush> say=(line,weight,size,ink) => card.Children.Add(new TextBlock { Text=line,FontWeight=weight,FontSize=size,Foreground=ink,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4) });
        say(rec[1],FontWeights.Normal,11.5,Brushes.DimGray);
        say(rec[2],FontWeights.SemiBold,13,Brushes.Black);say(rec[3],FontWeights.Normal,13,Brushes.Black);
        say(rec[5].Replace(" ¦ ","\n"),FontWeights.Normal,12,Brushes.DimGray);
        say(T("Návrh: {0}",rec[4]),FontWeights.Normal,13,Brushes.Black);
        var row=new WrapPanel();card.Children.Add(row);
        Action<string,string,string,string> make=(label,tip,choice,after) => {
            var b=new Button { Content=label,ToolTip=tip,Padding=new Thickness(10,2,10,2),Margin=new Thickness(0,0,6,0) };
            b.Click+=delegate {
                row.IsEnabled=false;
                RunConnector("rano-volba "+rec[0]+" "+choice,delegate(List<string> lines,string error) {
                    row.IsEnabled=error!=null;
                    if(error!=null) { say(T("Nezapsalo se: {0}",error),FontWeights.Normal,12,Brushes.Black);return; }
                    row.Children.Clear();row.Children.Add(new TextBlock { Text=after,Foreground=Brushes.DimGray });
                });
            };
            row.Children.Add(b);
        };
        make(T("Opravit zdroj"),T("Zapíše quest: najít a opravit místo, odkud se chyba bere. Samo se nic nezmění."),"zdroj",T("✓ zapsáno do questů"));
        make(T("Zapsat pravidlo"),T("Zapíše quest: doplnit pravidlo pro session. Hodí se, když není co opravit u zdroje."),"pravidlo",T("✓ zapsáno do questů"));
        make(T("Ne"),T("Znovu to nabídne, jen když se to stane po dnešku."),"ne",T("✕ nechávám být"));
        return new Border { Child=card,BorderBrush=Brushes.Silver,BorderThickness=new Thickness(1),Padding=new Thickness(8),Margin=new Thickness(0,0,0,6) };
    }

    UIElement NewsCard(string[] rec) {
        var card=new StackPanel();
        Action<string,FontWeight> say=(line,weight) => card.Children.Add(new TextBlock { Text=line,FontWeight=weight,FontSize=13,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4) });
        say(rec[1],FontWeights.SemiBold);say(rec[2],FontWeights.Normal);say(T("První krok: {0}",rec[3]),FontWeights.Normal);
        var row=new WrapPanel();card.Children.Add(row);
        Func<string,string,Action,Button> make=(label,tip,act) => {
            var b=new Button { Content=label,ToolTip=tip,Padding=new Thickness(10,2,10,2),Margin=new Thickness(0,0,6,0) };
            b.Click+=delegate { act(); };row.Children.Add(b);return b;
        };
        Action<string,string> decide=(choice,reason) => {
            row.IsEnabled=false;
            RunConnector("rano-volba "+rec[0]+" "+choice+(reason.Length>0?" "+B64(reason):""),delegate(List<string> lines,string error) {
                row.IsEnabled=error!=null;
                if(error!=null) { say(T("Nezapsalo se: {0}",error),FontWeights.Normal);return; }
                row.Children.Clear();row.Children.Add(new TextBlock { Text=choice=="zkusit"?T("✓ zapsáno do questů"):T("✕ příště nenabídnu"),Foreground=Brushes.DimGray });
            });
        };
        make(T("Zkusit"),T("Zapíše quest s prvním krokem a odkazem. Nic nenainstaluje."),delegate { decide("zkusit",""); });
        make(T("Ne…"),T("Zeptá se proč. Důvod si přečte příští výběr novinek."),delegate {
            AskLine("Abyssa · proč ne","Proč to nechceš? Stačí pár slov, můžeš nechat prázdné.","",delegate(string reason) { decide("ne",reason.Trim()); },true);
        });
        // Odkaz je ze zdroje na webu: otevřít jen http(s), nikdy soubor nebo program.
        if(rec[4].StartsWith("https://") || rec[4].StartsWith("http://"))
            make(T("Zdroj"),rec[4],delegate { try { Process.Start(new Uri(rec[4]).AbsoluteUri); } catch(System.ComponentModel.Win32Exception) {} catch(UriFormatException) {} });
        return new Border { Child=card,BorderBrush=Brushes.Silver,BorderThickness=new Thickness(1),Padding=new Thickness(8),Margin=new Thickness(0,0,0,6) };
    }

    // Text přehledu pro jeden den (stejný pro okno i Kopírovat); null = ten den nic.
    string DayText(DateTime day) {
        string steps=DayStepsText(day),otel=null;
        try {
            // Ranní text patří nahoru: je v něm, co čeká na člověka. Kroky session pod ním jsou podrobnosti.
            if(File.Exists(MorningPath(day))) steps="── Ráno ──\n"+File.ReadAllText(MorningPath(day),Encoding.UTF8).TrimEnd()+(steps!=null?"\n\n── Co session udělaly ──\n"+steps:"");
            string path=Path.Combine(dayDir,day.ToString("yyyy-MM-dd")+"-otel.txt");
            if(File.Exists(path)) otel=File.ReadAllText(path,Encoding.UTF8).TrimEnd();
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        if(string.IsNullOrEmpty(otel)) return steps;
        return (steps!=null?steps+"\n\n":"")+"── Telemetrie (cena, čekání, chyby) ──\n"+otel;
    }

    string DayStepsText(DateTime day) {
        string path=Path.Combine(dayDir,day.ToString("yyyy-MM-dd")+".tsv");
        string[] lines;
        try { if(!File.Exists(path)) return null;lines=File.ReadAllLines(path,Encoding.UTF8); }
        catch(IOException) { return null; } catch(UnauthorizedAccessException) { return null; }
        var rows=lines.Select(l => l.Split('\t')).Where(p => p.Length>=4).ToList();
        if(rows.Count==0) return null;
        var text=new StringBuilder();
        foreach(var session in rows.GroupBy(p => p[1].Length>0?p[1]:"session")) {
            var kinds=session.Where(p => p[2]!="kontext").GroupBy(p => p[2]).Select(g => g.Count()+"× "+g.Key);
            int saved=session.Count(p => p[2]=="kontext");
            text.AppendLine(session.Key+" — "+string.Join(", ",kinds)+(saved>0?", kontext zapsán "+saved+"×":", kontext nezapsán"));
            foreach(var p in session.Where(p => p[2]!="kontext")) text.AppendLine("   "+p[0]+"  "+p[2]+": "+p[3]);
            text.AppendLine();
        }
        return text.ToString().TrimEnd();
    }

    void ShowDay(DateTime day) {
        if(dayWindow!=null) dayWindow.Close();
        var dialog=new Window { Title="Abyssa · Přehled dne",Width=760,Height=720,MinWidth=420,MinHeight=300,WindowStartupLocation=WindowStartupLocation.CenterScreen };
        dayWindow=dialog;
        dialog.Closed+=delegate { if(dayWindow==dialog) dayWindow=null; };
        var panel=new DockPanel { Margin=new Thickness(14) };
        dialog.Content=panel;
        var top=new WrapPanel { Margin=new Thickness(0,0,0,8) };
        DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
        string text=DayText(day);
        Func<string,Action,Button> button=(label,act) => {
            var b=new Button { Content=label,Padding=new Thickness(9,2,9,2),Margin=new Thickness(0,0,6,0) };
            b.Click+=delegate { act(); };top.Children.Add(b);return b;
        };
        button("◀",delegate { ShowDay(day.AddDays(-1)); });
        top.Children.Add(new TextBlock { Text=day.ToString("dddd d. M. yyyy"),FontSize=16,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,0,10,0) });
        var next=button("▶",delegate { ShowDay(day.AddDays(1)); });next.IsEnabled=day<DateTime.Today;
        var copy=button("Kopírovat",null);
        copy.Click+=delegate {
            try { Clipboard.SetText(day.ToString("d. M. yyyy")+"\n"+text);copy.Content="Zkopírováno"; } catch(System.Runtime.InteropServices.ExternalException) { copy.Content="Nešlo"; }
        };
        copy.IsEnabled=text!=null;
        // Z historie: konektor poskládá den z přepisů session (i z doby před novým konektorem), pak se okno načte znovu.
        Button load=null;
        load=button("Načíst z historie",delegate {
            WaitButton(load,"Načítám…");
            RunConnector("day-backfill "+day.ToString("yyyy-MM-dd"),delegate(List<string> lines,string error) {
                if(dayWindow!=dialog) return;
                if(error!=null) { WaitButtonDone(load,"Nešlo");load.IsEnabled=false;load.ToolTip=error;return; }
                // Telemetrie navíc; chybí-li sběrač (u kolegy bez OTel), přehled se ukáže i bez ní.
                RunConnector("analytika "+day.ToString("yyyy-MM-dd"),delegate(List<string> more,string otelError) {
                    if(dayWindow==dialog) ShowDay(day);
                });
            });
        });
        load.ToolTip="Projde uložené přepisy session a ten den z nich poskládá znovu (commity, pushe, PR, zápisy kontextu) a přepočítá telemetrii";
        button("Složka…",delegate { try { Directory.CreateDirectory(dayDir);Process.Start("explorer.exe","\""+dayDir+"\""); } catch(System.ComponentModel.Win32Exception) {} catch(IOException) {} });
        // Skupiny na WhatsAppu se čtou jen na klik: bere to myš a zprávy se tím označí jako přečtené (connector/komunita.py).
        string chats=string.Join(", ",DayFile("whatsapp.txt").Replace("\r","").Split('\n').Where(l => l.Length>0));
        if(day==DateTime.Today && chats.Length>0) {
            Button read=null;
            read=button(T("Přečíst WhatsApp"),delegate {
                WaitButton(read,T("Čtu, chvilku nesahej…"));
                RunConnector("rano-whatsapp",delegate(List<string> lines,string error) {
                    if(dayWindow!=dialog) return;
                    WaitButtonDone(read,error==null?T("✓ přečteno"):T("Nešlo přečíst"));
                    read.ToolTip=error??string.Join("\n",lines);
                    if(error!=null) MessageBox.Show(dialog,error,"Abyssa");
                });
            });
            read.ToolTip=T("Přečte skupiny: {0}. Na chvíli převezme myš a zprávy označí jako přečtené. Nic nepíše.",chats);
        }
        if(day==DateTime.Today) {
            var cards=new StackPanel();
            foreach(var rec in ParseNews(DayFile("novinky.tsv")).Take(8)) cards.Children.Add(NewsCard(rec));
            var fixes=ParseFixes(DayFile("opravy.tsv")).Take(4).ToList();
            if(fixes.Count>0) cards.Children.Add(new TextBlock { Text=T("Tohle opravuješ pořád dokola"),FontWeight=FontWeights.SemiBold,FontSize=13,Margin=new Thickness(0,2,0,4) });
            foreach(var rec in fixes) cards.Children.Add(FixCard(rec));
            foreach(bool late in new[] { true,false }) {
                var todo=ParseDayQuests(DayFile(late?"terminy-dnes.tsv":"questy-dnes.tsv"));
                if(todo.Count>0) cards.Children.Add(new TextBlock { Text=late?T("Prošlé termíny"):T("Questy k vyřízení"),FontWeight=FontWeights.SemiBold,FontSize=13,Margin=new Thickness(0,2,0,4) });
                foreach(var rec in todo) cards.Children.Add(DayQuestCard(rec,late));
            }
            var scroll=new ScrollViewer { Content=cards,MaxHeight=330,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            DockPanel.SetDock(scroll,Dock.Top);panel.Children.Add(scroll);
        }
        Func<string,TextBox> page=content => new TextBox { Text=content,
            IsReadOnly=true,TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas"),FontSize=12.5,BorderThickness=new Thickness(0),
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=new SolidColorBrush(Color.FromRgb(0xF7,0xF5,0xFA)),Padding=new Thickness(8) };
        var parts=SplitBranches(text);
        if(!string.IsNullOrEmpty(parts[1])) {
            var list=page(parts[1]);list.MaxHeight=260;
            var fold=new Expander { Header=T("Nesloučené větve a PR"),Content=list,IsExpanded=false,Margin=new Thickness(0,8,0,0) };
            DockPanel.SetDock(fold,Dock.Bottom);panel.Children.Add(fold);
        }
        panel.Children.Add(page(parts[0]??"Pro tenhle den zatím nic. „Načíst z historie“ ho poskládá z uložených přepisů session."));
        dialog.Show();
    }
}
