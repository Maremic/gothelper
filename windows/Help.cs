using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

// Okno „Nápověda“ (uživatel 28. 12. 2026: „tlačítko nápověda nad Ukončit: svitky, odznaky, jak se s tím pracuje, jak to funguje“).
// Vlevo pár kapitol, vpravo krátký text. Otevírá se z nabídky, z „?“ v liště pultu a jednou ji sama nabídne karta „radí“.
// Žádné vnucené kolečko po startu: nápověda na vyžádání se dá zavřít a kdykoli vrátit.
// Ukázky svitků, štítků a pečetí kreslí TÝŽ kód jako ve skutečnosti (Scroll, ProjectSeal, Tone), takže sedí s postavou i barvou.
// Mění-li se chování, které tu popisujeme, patří úprava textu do stejné změny. Překlady: lang/en/help.txt.
partial class Abyssa {
    Window helpWindow;
    StackPanel helpChapters,helpPage;
    ScrollViewer helpScroll;
    int helpChapter;
    static readonly string[] helpTitles={"Pult","Svitky","Štítky a značky","Jak se pracuje","Co se děje samo"};

    void OpenHelp() {
        if(helpWindow==null) {
            helpChapters=new StackPanel { Width=190,Margin=new Thickness(12,16,0,12) };
            helpPage=new StackPanel { Margin=new Thickness(18,14,20,20) };
            helpScroll=new ScrollViewer { Content=helpPage,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            var whole=new DockPanel();
            DockPanel.SetDock(helpChapters,Dock.Left);whole.Children.Add(helpChapters);whole.Children.Add(helpScroll);
            helpWindow=PaperWindow(T("Abyssa · Nápověda"),whole);
            helpWindow.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) { if(e.Key==Key.Escape) { e.Handled=true;helpWindow.Close(); } };
            helpWindow.Closed+=delegate { helpWindow=null; };
        }
        DrawHelp();
        ShowPaper(helpWindow);
    }

    void DrawHelp() {
        helpChapters.Children.Clear();helpPage.Children.Clear();
        for(int i=0;i<helpTitles.Length;i++) {
            int chapter=i;bool here=i==helpChapter;
            var pick=HubButton(T(helpTitles[i]),here);
            pick.FontSize=15;pick.Margin=new Thickness(0,0,0,3);
            if(here) pick.Background=Tone("pult-tlacitko-silne");
            pick.Click+=delegate { helpChapter=chapter;DrawHelp();helpScroll.ScrollToTop(); };
            helpChapters.Children.Add(pick);
        }
        helpPage.Children.Add(new TextBlock { Text=T(helpTitles[helpChapter]),FontSize=21,Foreground=Tone("pult-titulek"),Margin=new Thickness(0,0,0,6),
            FontFamily=new FontFamily("Palatino Linotype, Constantia, Georgia") });
        new Action[]{HelpPult,HelpScrolls,HelpMarks,HelpWork,HelpInside}[helpChapter]();
    }

    // ---- kapitoly ----
    void HelpPult() {
        HelpText(T("Pult je hlavní okno. Ukazuje, které session na tebe čekají a co potřebují, a hned v něm odpovíš."));
        HelpPoint(T("Otevřít a složit"),T("Klik na klobouk na spodním okraji obrazovky nebo {0}. Esc pult složí do lištičky.",pultHotkey));
        HelpPoint(T("Odpovědět"),T("Piš do pole pod otázkou. Enter text odešle do session, Shift+Enter udělá nový řádek."));
        HelpPoint(T("Povolit"),T("Žádost o povolení vyřídíš tlačítkem. Když místo toho něco napíšeš, akce se neprovede a Claude dostane tvůj text jako pokyn."));
        HelpPoint(T("Nechat na jindy"),T("„Odložit“ kartu schová, dokud se v session něco nezmění. „Na později“ z ní udělá quest, tedy připomínku."));
        HelpPoint(T("▣ Velín"),T("Pult přes celý hlavní monitor. Na dost širokém monitoru má vlevo svitky a uprostřed terminál session."));
        HelpPoint(T("⚙ Volby pultu"),T("Ukazovat věci po jedné, nebo všechny pod sebou. Shrnutí odpovědí od malého modelu Haiku."));
        HelpPoint(T("Hlas"),T("Zapneš ho v ⚙ volbách pultu. 🔊 přečte otázku, 🎤 spustí diktování Windows do pole. Po diktování odešleš klikem na Odeslat."));
        HelpButtons(T("Otevřít pult"),delegate { ShowPult(); },T("Nastavit okna a velín"),delegate { OpenHub(null,"Okna"); });
    }
    // Barvy a štítky tady berou stejné klíče jako svitky a pult (Tones.cs StateToneKey), takže se s nimi nemůžou rozejít.
    void HelpScrolls() {
        HelpText(T("Svitek je jedna otevřená session Claude Code. Visí u postavy nebo u klobouku, ve velínu leží v levém sloupci."));
        HelpScroll("working",T("Oprava košíku"),18,0,T("Claude pracuje, nic nepotřebuje."));
        HelpScroll("waiting",T("Platba kartou"),9,0,T("Session stojí a čeká na tebe."));
        HelpScroll("idle",T("Návod k API"),ContextWarn+3,2,T("Doběhla. Je to druhý díl delší práce a rozhovor už je dost plný."));
        HelpPoint(T("Klik"),T("Ukáže terminál té session."));
        HelpPoint(T("Myš chvíli v klidu"),T("Svitek se rozvine: co session dělá, tvoje poslední zadání a tlačítka."));
        HelpPoint(T("Kontext"),T("Jak plná je paměť rozhovoru. Od {0} % je dobré předat práci nové session: dlouhý rozhovor stojí víc a Claude v něm ztrácí detaily.",ContextWarn));
        HelpButtons(T("Nastavit svitky"),delegate { OpenHub(null,"Session"); });
    }
    void HelpMarks() {
        HelpText(T("Barva znamená všude totéž, na svitku, v pultu i u terminálu: žlutá čeká na tebe, zelená je hotová, oranžová má potíž, tlumená čeká na pomocníky. Pracující má vlastní barvu a svítící rám."));
        HelpText(T("Štítek na kartě v pultu říká, co session potřebuje:"));
        HelpRow(HelpChip(T("pracuje"),"stav-pracuje"),T("Claude pracuje, nic nepotřebuje."));
        HelpRow(HelpChip(T("ptá se"),"stav-otazka"),T("Na konci odpovědi má otázku. Odpověz do pole."));
        HelpRow(HelpChip(T("chce povolení"),"stav-ceka"),T("Stojí, dokud nepovolíš nebo nezamítneš. Oranžový štítek = rizikový příkaz."));
        HelpRow(HelpChip(T("čeká v terminálu"),"stav-ceka"),T("Volba, kterou jde udělat jen v okně session."));
        HelpRow(HelpChip(T("hotovo"),"stav-hotovo"),T("Doběhla a čeká na další úkol."));
        HelpRow(HelpChip(T("spadla"),"riziko-nebezpeci"),T("Skončila chybou, zasekla se nebo jí došel limit účtu."));
        HelpText(T("Značky, které stojí za pozornost:"));
        HelpRow(HelpMark(T("🔗 zamotaná")),T("Dvě session zapisují do stejné složky a mohly by si přepsat práci."));
        HelpRow(HelpMark(T("📝 nezapsáno")),T("Claude dokončil větší krok a ještě si nezapsal, co udělal. Pomůže tlačítko „Ať zapíše kontext“."));
        HelpRow(HelpMark(T("⏳ stojí")),T("Dlouho se nic nestalo. Podívej se do jejího okna."));
        HelpRow(HelpMark(T("🔁 točí se v kruhu")),T("Pořád dokola selhává stejný krok. Přeruš ji a poraď jí."));
        HelpText(T("Komu session patří:"));
        var wax=new SolidColorBrush(ParseTone(projectWaxes[0]) ?? Colors.Gray);
        HelpRow(ProjectSeal(new Project { Key="",Name=T("Obchod"),Mark=T("O"),Wax=wax },22),T("Kulatá pečeť je projekt: jeho písmeno a barva."));
        HelpRow(new Border { Background=new SolidColorBrush(ParseTone(badgeColors[0]) ?? Colors.SteelBlue),CornerRadius=new CornerRadius(3),Padding=new Thickness(5,0,5,1),
            Child=new TextBlock { Text=T("firma"),FontSize=11.5,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White } },
            T("Hranatý štítek je účet Claude. Ukazuje se, jen když máš účtů víc."));
        HelpRow((FrameworkElement)ChainTag(new SessionInfo { Key="napoveda-dil",Title="",Folder="",ChainPart=2,State="idle" },12),T("Kolikátá session v řadě pracuje na stejném úkolu."));
    }
    void HelpWork() {
        HelpText(T("Jeden úkol = jedna session. Obvyklý postup:"));
        HelpPoint(T("1. Začni"),T("V nabídce Nový Claude vyber složku projektu. Napiš, co chceš a jak se pozná, že je hotovo."));
        HelpPoint(T("2. Dělej něco jiného"),T("Session pracuje sama. Až bude něco potřebovat, objeví se v pultu."));
        HelpPoint(T("3. Odpověz"),T("Přímo v pultu, bez hledání okna. Text pro pracující session počká, až dokončí, co dělá."));
        HelpPoint(T("4. Pokračuj s čistou hlavou"),T("„Předat“: session napíše předávku a otevře se nová. „Navázat“: pokračuje se hned, podle paměti a poslední předávky. U hotové session je Navázat první, Předat a další možnosti jsou pod „⋯“."));
        HelpPoint(T("5. Ukonči"),T("Tlačítko Ukončit stojí na kartě stranou, druhé klepnutí potvrdí. Příkazem /resume se k rozhovoru vrátíš."));
        HelpPoint(T("Nápad mimo úkol"),T("Zapiš si ho jako quest ({0}). Questy najdeš v nabídce i na svitku.",questHotkey));
        HelpButtons(T("Připojit Claude Code"),delegate { OpenSetup(); });
    }
    void HelpInside() {
        HelpText(T("Session o sobě vědí díky konektoru, který zapneš v prvním nastavení. Domlouvají se přes soubory na tvém počítači."));
        HelpPoint(T("Společný kontext"),T("Když úkol přejde do nové session, vznikne řetěz se společnou složkou. Je v ní cíl, rozhodnutí a co zbývá, a další díl si ji přečte."));
        HelpPoint(T("Předávky"),T("Když se rozhovor zaplní, nabídne se předání nové session. V nastavení jde povolit, ať proběhne samo."));
        HelpPoint(T("Questy"),T("Claude na začátku session vidí tvoje otevřené questy, takže je umí připomenout a odškrtnout."));
        HelpPoint(T("Zabírání úkolů"),T("Session, která založí větev nebo commit s číslem úkolu, si úkol zabere. Další session se dozví, že na něm už někdo dělá."));
        HelpPoint(T("Hlídač srážek"),T("Když dvě session mění stejnou složku, Claude dostane upozornění a ty uvidíš značku 🔗."));
        HelpPoint(T("Hlídač zaseknutí"),T("Ukáže session, která stojí nebo se točí v kruhu. Sám nic nepřeruší."));
        HelpPoint(T("Povolení"),T("Co smí Claude dělat bez ptaní, vidíš a zrušíš v okně Povolení Clauda a hlídač."));
        HelpButtons(T("Nastavit navazování"),delegate { OpenHub(null,"Session"); },T("Povolení a pravidla"),delegate { OpenHub(null,"Claude"); });
    }

    // ---- stavební kousky ----
    void HelpText(string text) {
        helpPage.Children.Add(new TextBlock { Text=text,FontSize=14.5,Foreground=Brushes.Ivory,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,8) });
    }
    void HelpPoint(string name,string text) { PaperPoint(helpPage,name,text); }
    void PaperPoint(Panel into,string name,string text) {
        into.Children.Add(new TextBlock { Text=name,FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Tone("pult-titulek"),Margin=new Thickness(0,8,0,1) });
        into.Children.Add(new TextBlock { Text=text,FontSize=14,Foreground=Brushes.Ivory,TextWrapping=TextWrapping.Wrap });
    }
    // Ukázka vlevo, vysvětlení vpravo.
    void HelpRow(FrameworkElement sample,string text) {
        var row=new Grid { Margin=new Thickness(0,4,0,4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(150) });row.ColumnDefinitions.Add(new ColumnDefinition());
        sample.HorizontalAlignment=HorizontalAlignment.Left;sample.VerticalAlignment=VerticalAlignment.Top;
        var words=new TextBlock { Text=text,FontSize=14,Foreground=Brushes.Ivory,TextWrapping=TextWrapping.Wrap };
        Grid.SetColumn(words,1);row.Children.Add(sample);row.Children.Add(words);
        helpPage.Children.Add(row);
    }
    FrameworkElement HelpChip(string text,string tone) {
        var c=Tone(tone);
        return new Border { CornerRadius=new CornerRadius(9),Padding=new Thickness(8,1,8,2),BorderBrush=c,BorderThickness=new Thickness(1),
            Background=new SolidColorBrush(Color.FromArgb(0x30,c.Color.R,c.Color.G,c.Color.B)),
            Child=new TextBlock { Text=text,FontWeight=FontWeights.SemiBold,FontSize=12,Foreground=c } };
    }
    FrameworkElement HelpMark(string text) { return new TextBlock { Text=text,FontSize=13,FontWeight=FontWeights.SemiBold,Foreground=Tone("srazka") }; }
    // Vymyšlená session nakreslená jako skutečný svitek; nejde na ni kliknout.
    void HelpScroll(string state,string title,int context,int part,string text) {
        var scroll=(FrameworkElement)Scroll(new SessionInfo { Key="napoveda-"+state,Title=title,Folder="",Cwd="",Place="",State=state,Activity="",Prompt="",Distro="",
            Handoff="",HandoffNote="",Context=context,ChainPart=part,ChainName=title,Changed=DateTime.UtcNow });
        scroll.HorizontalAlignment=HorizontalAlignment.Left;scroll.IsHitTestVisible=false;scroll.Opacity=1;scroll.Tag=null;scroll.Margin=new Thickness(0,8,0,2);
        helpPage.Children.Add(scroll);
        helpPage.Children.Add(new TextBlock { Text=text,FontSize=14,Foreground=Brushes.Ivory,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4) });
    }
    void HelpButtons(string first,Action act,string second=null,Action other=null) {
        var row=new WrapPanel { Margin=new Thickness(0,16,0,0) };
        Action<string,Action> add=(label,go) => {
            var b=HubButton(label,true);b.HorizontalAlignment=HorizontalAlignment.Left;b.Background=Tone("pult-tlacitko-silne");b.Margin=new Thickness(0,0,8,6);
            b.Click+=delegate { go(); };row.Children.Add(b);
        };
        add(first,act);if(second!=null) add(second,other);
        helpPage.Children.Add(row);
    }

    // Jediná nenucená nabídka: jakmile se objeví první session, karta „radí“ nápovědu jednou zmíní. Ukázaná se zapíše
    // (napoveda-nabidnuta.txt) a po restartu už se nevrátí.
    bool? helpOffered;
    void GuideHelp(HashSet<string> live) {
        if(helpOffered==null) helpOffered=System.IO.File.Exists(SetupFile("napoveda-nabidnuta"));
        if(helpOffered==true || helpWindow!=null || !sessions.Values.Any(s => s.Changed>=bridgeStarted && s.PromptStamp>0)) return;
        var hint=Hint(live,"help",4,T("Nevíš, co znamenají svitky a štítky? V nápovědě je to na pár řádcích. Najdeš ji i pod „?“ v liště pultu."));
        if(hint==null) { helpOffered=true;return; }   // „Později“ i „✕“: víc nenabízet
        if(hint.Seen) WriteSetting(SetupFile("napoveda-nabidnuta"),"1");
        hint.Actions.Add(new KeyValuePair<string,Action>(T("Otevřít nápovědu"),delegate { helpOffered=true;OpenHelp(); }));
    }
}
