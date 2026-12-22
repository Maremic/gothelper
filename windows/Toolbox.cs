using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Toolbox Clauda: a window that explains Claude Code features the user does not use yet (plan mode, agents, /loop, skills…),
// each with "when it helps" and a prompt to copy. Content lives in %LOCALAPPDATA%\Gothelper\toolbox.md, so the user can rewrite
// or add entries in Notepad without a new version; the built-in text below is only the first-run default.
// Claude can leave a tip ("this would have been a job for /loop", "next time write the prompt like this") through the MCP tool
// mcp__gothelper__tip; tips land in toolbox-rady.md and show at the top of the window, with their source. Abyssa never pops them up
// during work (the user 2. 12.: Abyssa is a helper, not a notification channel): only after the session that left them finishes,
// one quiet „Abyssa radí“ card for all its tips (GuideTips below, roadmap A1 8. 12.; rady.txt po_dokonceni = ne switches it off).
partial class Abyssa {
    static readonly string ToolboxHome=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper");
    static readonly string toolboxPath=Path.Combine(ToolboxHome,"toolbox.md"),toolboxTipsPath=Path.Combine(ToolboxHome,"toolbox-rady.md");
    Window toolboxWindow;

    class ToolboxEntry { public string Title,Group,Text="",When="",Try="",Action=""; }
    class ToolboxTip { public int Line; public string Raw="",Stamp,Text,Source="",Session=""; }

    const string ToolboxDefault=
@"# Toolbox Clauda (Abyssa). Každý nástroj začíná řádkem „## Název · skupina“. Řádky „kdy:“, „zkus:“ a „akce:“ jsou volitelné,
# ostatní řádky jsou popis. Po uložení stačí okno toolboxu zavřít a znovu otevřít. Řádky s # na začátku jsou poznámky.

## Úklid plochy · Abyssa
Abyssa přesune staré soubory z Plochy a Stažených do složek podle typu a měsíce. Nic nemaže, celý úklid jde vrátit.
kdy: na ploše je zase hromada, nebo hledáš soubor, který jsi stáhl před týdnem.
akce: uklid-plochy

## Plan mode · jak zadávat
Claude si nejdřív všechno přečte a navrhne postup, ale nic nemění, dokud plán neschválíš. Zapíná se klávesami Shift+Tab
(přepíná režimy dole pod promptem), nebo stačí napsat „nejdřív plán, nic neměň“.
kdy: větší změna přes víc souborů, nebo když chceš postup vidět předem a ne až hotový diff.
zkus: Nejdřív mi napiš plán (soubory, kroky, rizika), nic neměň, dokud neřeknu „jo“.

## Jak napsat zadání · jak zadávat
Dobré zadání má čtyři věci: co chceš (cíl), proč (k čemu to firmě je), kde (soubor, stránka, číslo úkolu) a jak poznáš,
že je hotovo (test, co má být vidět). Soubor přidáš napsáním @ a cesty, Claude ho pak rovnou přečte.
kdy: Claude se ptá zbytečně moc, nebo udělá něco jiného, než jsi chtěl.
zkus: Cíl: … Proč: … Kde: @cesta/k/souboru, úkol #… Hotovo je, když: … Nic nenasazuj.

## Agenti (subagenti) · víc práce najednou
Claude pošle samostatného pomocníka na ohraničený úkol (prohledat kód, prověřit hypotézu) a dostane zpátky jen závěr.
Hlavní konverzace tak zůstane krátká a víc věcí běží souběžně. Stojí to tokeny navíc, takže jen na větší hledání.
kdy: „projdi celý projekt a najdi všechna místa, kde…“, nebo dvě nezávislé věci zároveň.
zkus: Pošli agenta, ať najde všechna místa, kde se počítá cena dopravy, a vrátí jen seznam souborů s jednou větou ke každému.

## Workflow · víc práce najednou
Řízená akce s mnoha agenty (třeba revize z pěti pohledů a pak ověření každého nálezu). Claude ji sám nespustí,
musíš o ni říct slovy „use a workflow“ nebo napsat „ultracode“. Je drahá, hodí se na velké revize a migrace.
kdy: velký přepis nebo důkladná kontrola, kde se vyplatí víc nezávislých pohledů.
zkus: Use a workflow: zkontroluj větev ze tří pohledů (chyby, data, výkon) a každý nález ověř.

## /loop · opakování
Spustí zadání znovu a znovu v intervalu, dokud ho nezastavíš. Bez intervalu si Claude tempo volí sám.
kdy: hlídání něčeho, co se mění samo (fronta, nasazení, dlouhý import).
zkus: /loop 15m zkontroluj, jestli doběhl import, a ozvi se jen, když něco spadne

## /schedule · opakování
Naplánuje agenta v cloudu na čas nebo opakovaně (cron). Běží u Anthropicu, ne na tvém počítači, takže nevidí lokální soubory ani WSL.
kdy: pravidelná věc nad GitHubem nebo webem, která nemá čekat, až budeš u počítače.
zkus: /schedule každé pondělí v 8:00 projdi otevřené PR v repu a napiš shrnutí

## Skills · opakované postupy
Skill je zabalený postup (návod + skripty), který Claude načte, když se hodí, nebo ho spustíš jako /název.
Vlastní skill si můžeš nechat udělat z postupu, který Claudovi vysvětluješ pořád dokola.
kdy: třetí vysvětlování stejného postupu (nasazení, zadání pro kolegu, kontrola po vydání).
zkus: Udělej z postupu „zadání pro kolegu“ skill, ať ho příště nemusím vysvětlovat.

## Hooky · automatiky
Hook je příkaz, který Claude Code spustí sám při události (start session, po úpravě souboru, po doběhnutí). Abyssa přes hooky
ví, co Claude dělá. Nastavuje se větou „pokaždé když…“ (skill update-config).
kdy: chceš, aby se něco dělo vždycky, ne jen když si Claude vzpomene (formátování, kontrola, upozornění).
zkus: Pokaždé když upravíš PHP soubor, spusť na něm pint.

## Worktree · víc session najednou
Oddělená pracovní kopie repa ve vlastní složce: dvě session pak nesahají na stejné soubory. Claude ji založí, když napíšeš
„pracuj ve worktree“.
kdy: dvě souběžné session nad jedním repem, nebo pokus, který možná zahodíš.
zkus: Pracuj v novém worktree, ať se to nepere s druhou session.

## /code-review a /simplify · kontrola kódu
/code-review projde rozdělanou změnu nebo PR a hledá chyby (úroveň low až xhigh). /simplify hledá zbytečně složitý nebo
zdvojený kód a rovnou ho upraví.
kdy: před pushem větší změny, nebo když ti diff připadá nabobtnalý.
zkus: /code-review high

## /ship a /steward · GitHub
/ship změnu commitne, pushne, otevře PR a hlídá ho. /steward jen hlídá už otevřený PR (CI, konflikty, komentáře).
Claude PR nikdy nesloučí sám. Spustit je můžeš jen ty napsáním příkazu.
kdy: změna je hotová a chceš ji dotáhnout přes CI bez dalšího hlídání.
zkus: /ship

## ! příkaz · terminál
Napíšeš-li na začátek zprávy !, spustí se zbytek jako příkaz přímo v session a výstup vidí i Claude.
Hodí se na přihlášení a interaktivní věci, které Claude spustit nemůže.
kdy: Claude tě požádá, ať něco spustíš sám (přihlášení, heslo).
zkus: ! gh auth login

## Esc Esc · vrátit se
Dvakrát Esc otevře seznam dřívějších zpráv: vrátíš se k jedné z nich a zadání napíšeš znovu a líp.
Jedno Esc zastaví Clauda uprostřed práce.
kdy: Claude se vydal špatným směrem a vysvětlování by stálo víc než začít znovu od dobrého místa.

## /clear, /compact, /context · kontext
/clear začne s čistou hlavou (stejná složka, nová konverzace), /compact zhustí dosavadní konverzaci, /context ukáže,
co zabírá místo. Nový nesouvisející úkol = /clear nebo nová session, šetří tokeny.
kdy: po dokončeném úkolu, nebo když Claude začne zapomínat, co bylo na začátku.
zkus: /context

## /resume · navázat
Vrátí se do dřívější session se vším kontextem. „claude --continue“ v terminálu naváže na poslední session ve složce.
U Abyssy to dělá „Navázat“ na svitku.
kdy: zavřel jsi okno a chceš pokračovat tam, kde jste skončili.
zkus: /resume

## /fewer-permission-prompts · oprávnění
Projde, na co se tě Claude ptá pořád dokola (čtecí příkazy), a navrhne je povolit natrvalo.
kdy: odklikáváš stejné povolení po desáté.
zkus: /fewer-permission-prompts

## /fast · rychlost
Rychlejší výpis odpovědí, vypíná se stejným příkazem.
kdy: drobné úpravy a otázky, kde čekáš hlavně na výpis.
zkus: /fast
";

    // Diacritics and case do not matter when searching (same rule as filters on the web: „plan“ finds „Plán“).
    static string Fold(string text) {
        var plain=new StringBuilder();
        foreach(char c in (text??"").Normalize(NormalizationForm.FormD))
            if(CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark) plain.Append(char.ToLowerInvariant(c));
        return plain.ToString();
    }

    List<ToolboxEntry> LoadToolbox() {
        string text=ToolboxDefault;
        try {
            Directory.CreateDirectory(ToolboxHome);
            if(File.Exists(toolboxPath)) text=File.ReadAllText(toolboxPath,Encoding.UTF8);
            else File.WriteAllText(toolboxPath,ToolboxDefault,new UTF8Encoding(true));
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        var entries=new List<ToolboxEntry>();
        ToolboxEntry current=null;
        foreach(var raw in text.Replace("\r","").Split('\n')) {
            string line=raw.Trim();
            if(line.StartsWith("## ")) {
                var parts=line.Substring(3).Split(new[]{'·'},2);
                current=new ToolboxEntry { Title=parts[0].Trim(),Group=parts.Length>1?parts[1].Trim():"" };
                entries.Add(current);
                continue;
            }
            if(current==null || line.Length==0 || line.StartsWith("#")) continue;
            string lower=line.ToLowerInvariant();
            if(lower.StartsWith("kdy:")) current.When=line.Substring(4).Trim();
            else if(lower.StartsWith("zkus:")) current.Try=line.Substring(5).Trim();
            else if(lower.StartsWith("akce:")) current.Action=line.Substring(5).Trim().ToLowerInvariant();
            else current.Text+=(current.Text.Length>0?" ":"")+line;
        }
        return entries;
    }

    // toolbox-rady.md: "- [ ] 2026-12-03 10:40 · text" written by the connector; "[x]" = read (kept, so nothing disappears).
    static readonly Regex TipLine=new Regex(@"^[-*]\s*\[([ xX])\]\s*(?:(\d{4}-\d{2}-\d{2} \d{1,2}:\d{2})\s*·\s*)?(.*)$");
    static readonly Regex TipSession=new Regex(@"\s*<!--\s*s:([0-9a-f]+)\s*-->");
    List<ToolboxTip> UnreadTips() {
        var tips=new List<ToolboxTip>();
        try {
            if(!File.Exists(toolboxTipsPath)) return tips;
            var lines=File.ReadAllLines(toolboxTipsPath,Encoding.UTF8);
            for(int i=0;i<lines.Length;i++) {
                var m=TipLine.Match(lines[i].Trim());
                if(!m.Success || m.Groups[1].Value!=" " || m.Groups[3].Value.Trim().Length==0) continue;
                // Konec řádku od konektoru: „ — zdroj: …“ (odkud rada je) a <!-- s:<klíč session> --> (kdo ji nechal).
                var tip=new ToolboxTip { Line=i,Raw=lines[i].Trim(),Stamp=m.Groups[2].Value,Text=m.Groups[3].Value };
                var who=TipSession.Match(tip.Text);
                if(who.Success) { tip.Session=who.Groups[1].Value;tip.Text=TipSession.Replace(tip.Text,""); }
                int at=tip.Text.IndexOf(" — zdroj: ",StringComparison.Ordinal);
                if(at>=0) { tip.Source=tip.Text.Substring(at+10).Trim();tip.Text=tip.Text.Substring(0,at); }
                tip.Text=tip.Text.Trim();
                if(tip.Text.Length>0) tips.Add(tip);
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return tips;
    }
    // Odškrtne přečtené rady. Dřív podle čísla řádku a nahrazením každého „[ ]“: po úpravě souboru v Notepadu (nebo když
    // konektor mezitím připsal radu) se odškrtla cizí rada a „[ ]“ uvnitř textu rady se přepsalo taky (quest 71/151,
    // 14. 12. 2026). Teď se rada hledá podle celého svého řádku (nejbližší k původnímu místu) a mění se jen značka na začátku.
    static readonly Regex TipMark=new Regex(@"^(\s*[-*]\s*)\[ \]");
    static string[] MarkTipLines(string[] lines,IEnumerable<ToolboxTip> tips) {
        foreach(var tip in tips) {
            int best=-1;
            for(int i=0;i<lines.Length;i++)
                if(lines[i].Trim()==tip.Raw && TipMark.IsMatch(lines[i]) && (best<0 || Math.Abs(i-tip.Line)<Math.Abs(best-tip.Line))) best=i;
            if(best>=0) lines[best]=TipMark.Replace(lines[best],"$1[x]",1);
        }
        return lines;
    }
    void MarkTipsRead(IEnumerable<ToolboxTip> tips) {
        try {
            var lines=File.ReadAllLines(toolboxTipsPath,Encoding.UTF8);
            File.WriteAllLines(toolboxTipsPath,MarkTipLines(lines,tips.ToList()),new UTF8Encoding(true));
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    void CreateToolboxMenu(Forms.ContextMenuStrip menu) {
        var item=new Forms.ToolStripMenuItem("Toolbox Clauda…");
        item.Click+=delegate { ShowToolbox(); };
        menu.Items.Add(item);
        menu.Opening+=delegate {
            int unread=UnreadTips().Count;
            item.Text=unread>0?"Toolbox Clauda… ("+unread+(unread==1?" nová rada":unread<5?" nové rady":" nových rad")+")":"Toolbox Clauda…";
        };
    }

    const string AcademyInstruction =
        "Připrav mi krátkou praktickou lekci v češtině podle tohoto projektu. Nic v projektu neměň. "+
        "U balíčku Composer, npm nebo Claude Code ověř verzi přes mcp__gothelper__academy (inspect). "+
        "Jinak zjisti verzi z projektu a popiš, odkud ji znáš. Při nejistotě se zeptej. "+
        "Otevři oficiální dokumentaci nebo poznámky k vydání pro tuto verzi. Do hledání patří jen veřejný název technologie, verze a obecný pojem. "+
        "Pokud zdroj neověříš, řekni to a nic neukládej. Popiš problém, malý příklad, riziko a test. "+
        "Uveď verzi, odkaz a datum kontroly. Na konci mi polož jednu otázku a počkej. "+
        "Pouze pokud je dostupná SQLite a podporovaná verze, ulož přes mcp__gothelper__academy (save) obecnou lekci bez kódu projektu, cest a interních údajů. "+
        "Pro stejné téma zachovej ID. Hodnocení (feedback) zapiš jen po mé výslovné volbě.";

    static string AcademyFlag { get { return Path.Combine(ToolboxHome,"academy-auto"); } }

    void ShowAcademy(Window owner,string sessionKey=null) {
        var dialog=new Window { Title="Abyssa · Academy",Owner=owner,Width=650,Height=560,
            MinHeight=330,MinWidth=380,WindowStartupLocation=WindowStartupLocation.CenterOwner };
        var panel=new StackPanel { Margin=new Thickness(18) };
        dialog.Content=new ScrollViewer { Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        panel.Children.Add(new TextBlock { Text="Co chceš pochopit?",FontSize=20,FontWeight=FontWeights.Bold });
        var topic=new TextBox { Margin=new Thickness(0,10,0,8),Padding=new Thickness(6),MaxLength=180 };
        panel.Children.Add(topic);
        panel.Children.Add(new TextBlock { Text="Napiš téma nebo pole nech prázdné a Claude vybere jednu věc z poslední změny. Pro konkrétní řádek použij Academy v okně Změny.",
            TextWrapping=TextWrapping.Wrap });
        var level=new ComboBox { Margin=new Thickness(0,8,0,0),ItemsSource=new[] {
            "Přizpůsob vysvětlení mým odpovědím.", "Začínám. Vysvětli pojmy a ukaž malý příklad.",
            "Ukaž mi praktické řešení a test.", "Zajímají mě kompromisy, výkon a architektura." },SelectedIndex=0 };
        panel.Children.Add(level);
        var automatic=new CheckBox { Content="Nabídnout lekci po třech selháních stejného nástroje (SQLite)",
            ToolTip="Na tomto počítači pro všechny projekty. Nejvýše jednou za 24 hodin na profil a projekt. Nic se neodešle.",
            Margin=new Thickness(0,10,0,0),IsChecked=File.Exists(AcademyFlag) };
        panel.Children.Add(automatic);
        var actions=new WrapPanel { Margin=new Thickness(0,12,0,8) };
        panel.Children.Add(actions);
        var preview=new TextBox { IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Height=122,Padding=new Thickness(6),
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        panel.Children.Add(preview);
        var note=new TextBlock { TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,0) };
        panel.Children.Add(note);
        automatic.Click+=delegate {
            try {
                if(automatic.IsChecked==true) File.WriteAllText(AcademyFlag,"on"); else File.Delete(AcademyFlag);
                note.Text=automatic.IsChecked==true?"Nabídky zapnuté pro tento počítač.":"Nabídky vypnuté.";
            } catch(Exception error) {
                if(!(error is IOException || error is UnauthorizedAccessException)) throw;
                automatic.IsChecked=File.Exists(AcademyFlag);note.Text="Nastavení se nepodařilo uložit.";
            }
        };
        Func<string> style=()=> " "+Convert.ToString(level.SelectedItem);
        Action<bool> prepare=refresh => {
            var subject=topic.Text.Trim();
            preview.Text=refresh?
                "Přes mcp__gothelper__academy (list) zkontroluj lekce tohoto projektu. Vyber jednu zastaralou lekci nebo téma k opakování. "+
                "Při změně verze vysvětli rozdíl. Aktuální lekci k opakování jen procvič. Pokud nic nečeká, skonči. Pro aktualizaci platí: "+AcademyInstruction:
                AcademyInstruction+"\r\n"+(subject.Length==0?"Vyber téma z poslední změny.":"Téma: "+subject);
            preview.Text+=style();
            note.Text="Zkontroluj návrh a vlož ho do správné session. Až odeslání Claudovi může čerpat kredity a při zapnuté SQLite uložit lekci.";
        };
        var lesson=new Button { Content="Nová lekce",Padding=new Thickness(8,4,8,4) };
        var refreshButton=new Button { Content="Aktualizovat a procvičit",Margin=new Thickness(6,0,6,0),Padding=new Thickness(8,4,8,4) };
        var updates=new Button { Content="Co se změnilo?",Padding=new Thickness(8,4,8,4) };
        var copy=new Button { Content="Kopírovat zadání",Padding=new Thickness(8,4,8,4) };
        var suggest=new Button { Content="Z dnešní práce",Padding=new Thickness(8,4,8,4) };
        var book=new Button { Content="Grimoár",Padding=new Thickness(8,4,8,4) };
        actions.Children.Add(lesson);actions.Children.Add(refreshButton);actions.Children.Add(updates);
        actions.Children.Add(suggest);actions.Children.Add(book);
        var footer=new WrapPanel { Margin=new Thickness(0,10,0,0) };
        panel.Children.Add(footer);footer.Children.Add(copy);
        suggest.Click+=delegate {
            prepare(false);
            preview.Text="Použij mcp__gothelper__academy (suggest) pro dnešní projekt. Souhrn ber jen jako podnět. "+
                "Zkontroluj kontext této session. Selhání nástroje nemusí být chyba člověka. "+
                "Pokud chybí konkrétní příklad, zeptej se. Jinak vyber jedno téma. "+AcademyInstruction+style();
        };
        book.Click+=delegate {
            prepare(false);
            preview.Text="Použij mcp__gothelper__academy (progress a list). Ukaž stručnou mapu témat tohoto projektu. "+
                "Odděl moje vlastní hodnocení, lekce čekající na ověření a termíny opakování. "+
                "Neodvozuj znalosti z počtu použití nástroje. Nic neupravuj.";
        };
        if(sessionKey!=null) {
            var draft=new Button { Content="Do odpovědi této session",Margin=new Thickness(6,0,0,0),Padding=new Thickness(8,4,8,4) };
            footer.Children.Add(draft);
            draft.Click+=delegate {
                PultRow row;SessionInfo current;
                if(pult==null || !sessions.TryGetValue(sessionKey,out current) || current.Handed || current.State!="idle" ||
                   openAsks.Any(a=>AskOfSession(a,sessionKey)) || !pultRows.TryGetValue(sessionKey,out row) ||
                   !row.SessionReply || row.Input==null || !row.Input.IsVisible || !row.Input.IsEnabled ||
                   row.Input.IsReadOnly || row.Input.Text.Length>0) {
                    note.Text="Otevři prázdnou odpověď původní session nebo zkopíruj zadání.";return;
                }
                row.Input.AppendText(preview.Text);dialog.Close();pult.Activate();row.Input.Focus();
            };
            suggest.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        topic.TextChanged+=delegate { prepare(false); };
        lesson.Click+=delegate { prepare(false); };
        refreshButton.Click+=delegate { prepare(true); };
        updates.Click+=delegate {
            prepare(false);
            preview.Text="I když je uložená lekce čerstvá, zkontroluj nyní oficiální changelog k vybranému tématu. "+
                "Odděl novinky dostupné v projektu od těch, které vyžadují upgrade. Neprováděj upgrade. "+
                "Pokud se nic relevantního nezměnilo, stačí stručný závěr s odkazem a datem. "+preview.Text;
        };
        copy.Click+=delegate {
            try { Clipboard.SetText(preview.Text);note.Text="Zkopírováno. Vlož zadání do session projektu."; }
            catch(System.Runtime.InteropServices.ExternalException) { note.Text="Schránka je obsazená. Zkus to znovu."; }
        };
        level.SelectionChanged+=(sender,choice) => {
            if(choice.RemovedItems.Count==0) return;
            string oldStyle=" "+Convert.ToString(choice.RemovedItems[0]);
            if(preview.Text.EndsWith(oldStyle,StringComparison.Ordinal))
                preview.Text=preview.Text.Substring(0,preview.Text.Length-oldStyle.Length)+style();
        };
        if(sessionKey==null) prepare(false);
        dialog.Show();topic.Focus();
    }

    void ShowToolbox() {
        if(toolboxWindow!=null) { toolboxWindow.Close();toolboxWindow=null; }
        var entries=LoadToolbox();
        var tips=UnreadTips();
        var dialog=new Window { Title="Abyssa · Toolbox Clauda",Width=720,Height=640,MinWidth=420,MinHeight=320,
            WindowStartupLocation=WindowStartupLocation.CenterScreen };
        toolboxWindow=dialog;
        dialog.Closed+=delegate { if(toolboxWindow==dialog) toolboxWindow=null; };
        var panel=new DockPanel { Margin=new Thickness(14) };
        dialog.Content=panel;
        var search=new TextBox { Margin=new Thickness(0,0,0,8),Padding=new Thickness(4),ToolTip="Hledat (na diakritice nezáleží)" };
        var hint=new TextBlock { Text=T("Hledat nástroj…"),Foreground=Brushes.Gray,Margin=new Thickness(8,4,0,0),IsHitTestVisible=false };
        var top=new Grid();top.Children.Add(search);top.Children.Add(hint);
        DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
        var buttons=new WrapPanel { Margin=new Thickness(0,10,0,0) };
        DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
        Func<string,Button> button=text => { var b=new Button { Content=text,Padding=new Thickness(10,4,10,4),Margin=new Thickness(0,0,8,0) };buttons.Children.Add(b);return b; };
        var academy=button("Academy…");
        academy.Click+=delegate { ShowAcademy(dialog); };
        var edit=button("Upravit toolbox…");
        var close=button("Zavřít");close.IsCancel=true;
        edit.Click+=delegate { try { Process.Start("notepad.exe","\""+toolboxPath+"\""); } catch(System.ComponentModel.Win32Exception) {} };
        close.Click+=delegate { dialog.Close(); };

        var list=new StackPanel();
        panel.Children.Add(new ScrollViewer { Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });

        // Tips from Claude first: what would have helped with the work just done.
        Border tipCard=null;
        if(tips.Count>0) {
            var tipPanel=new StackPanel();
            tipPanel.Children.Add(new TextBlock { Text="Rady od Clauda",FontWeight=FontWeights.Bold,FontSize=15,Margin=new Thickness(0,0,0,4) });
            foreach(var tip in tips) {
                var line=new TextBlock { TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,2),
                    Text=(tip.Stamp.Length>0?tip.Stamp.Substring(5)+" · ":"")+tip.Text };
                if(tip.Source.Length>0) line.Inlines.Add(TipSourceInline(tip.Source));
                tipPanel.Children.Add(line);
            }
            var read=new Button { Content="Přečteno",Padding=new Thickness(10,2,10,2),Margin=new Thickness(0,6,0,0),HorizontalAlignment=HorizontalAlignment.Left };
            tipPanel.Children.Add(read);
            tipCard=new Border { Child=tipPanel,Background=new SolidColorBrush(Color.FromRgb(0xF1,0xEA,0xFA)),BorderBrush=new SolidColorBrush(Color.FromRgb(0x8A,0x5C,0xC2)),
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(4),Padding=new Thickness(10),Margin=new Thickness(0,0,0,10) };
            var card=tipCard;
            read.Click+=delegate { MarkTipsRead(tips);list.Children.Remove(card); };
            list.Children.Add(tipCard);
        }

        var cards=new List<KeyValuePair<string,Border>>();
        foreach(var entry in entries) {
            var e=entry;
            var body=new StackPanel();
            var head=new TextBlock { TextWrapping=TextWrapping.Wrap };
            head.Inlines.Add(new System.Windows.Documents.Run(e.Title) { FontWeight=FontWeights.Bold,FontSize=15 });
            if(e.Group.Length>0) head.Inlines.Add(new System.Windows.Documents.Run("   "+e.Group) { Foreground=Brushes.Gray });
            body.Children.Add(head);
            if(e.Text.Length>0) body.Children.Add(new TextBlock { Text=e.Text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0) });
            if(e.When.Length>0) body.Children.Add(new TextBlock { Text="Kdy: "+e.When,TextWrapping=TextWrapping.Wrap,FontStyle=FontStyles.Italic,Margin=new Thickness(0,3,0,0) });
            if(e.Try.Length>0) {
                var row=new DockPanel { Margin=new Thickness(0,5,0,0) };
                var copy=new Button { Content="Kopírovat",Padding=new Thickness(8,1,8,1),Margin=new Thickness(6,0,0,0),VerticalAlignment=VerticalAlignment.Top };
                DockPanel.SetDock(copy,Dock.Right);row.Children.Add(copy);
                row.Children.Add(new TextBox { Text=e.Try,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas"),
                    Background=new SolidColorBrush(Color.FromRgb(0xF4,0xF4,0xF4)),BorderThickness=new Thickness(0),Padding=new Thickness(4) });
                copy.Click+=delegate {
                    try { Clipboard.SetText(e.Try);copy.Content="Zkopírováno"; } catch(System.Runtime.InteropServices.ExternalException) { copy.Content="Nešlo"; }
                };
                body.Children.Add(row);
            }
            if(e.Action=="uklid-plochy") {
                var run=new Button { Content="Spustit",Padding=new Thickness(10,2,10,2),Margin=new Thickness(0,6,0,0),HorizontalAlignment=HorizontalAlignment.Left };
                run.Click+=delegate { ShowTidy(); };
                body.Children.Add(run);
            }
            var card=new Border { Child=body,BorderBrush=Brushes.Gainsboro,BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(2,8,2,10) };
            cards.Add(new KeyValuePair<string,Border>(Fold(e.Title+" "+e.Group+" "+e.Text+" "+e.When+" "+e.Try),card));
            list.Children.Add(card);
        }
        if(entries.Count==0)
            list.Children.Add(new TextBlock { TextWrapping=TextWrapping.Wrap,Text=T("Toolbox je prázdný. „Upravit toolbox…“ otevře soubor; nástroj začíná řádkem „## Název · skupina“.") });
        search.TextChanged+=delegate {
            hint.Visibility=search.Text.Length>0?Visibility.Collapsed:Visibility.Visible;
            var words=Fold(search.Text).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            foreach(var pair in cards)
                pair.Value.Visibility=words.All(w => pair.Key.Contains(w))?Visibility.Visible:Visibility.Collapsed;
        };
        dialog.Show();dialog.Activate();search.Focus();
    }

    // Zdroj rady: odkaz se otevře v prohlížeči, jiný text (např. „/help v Claude Code 2.x“) se jen ukáže.
    System.Windows.Documents.Inline TipSourceInline(string source) {
        var span=new System.Windows.Documents.Span();
        span.Inlines.Add(new System.Windows.Documents.Run(" · zdroj: ") { Foreground=Brushes.Gray });
        Uri uri;
        if(Uri.TryCreate(source,UriKind.Absolute,out uri) && (uri.Scheme=="https" || uri.Scheme=="http")) {
            var link=new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(uri.Host+uri.AbsolutePath)) { NavigateUri=uri };
            link.RequestNavigate+=(o,e) => { try { Process.Start(e.Uri.AbsoluteUri); } catch(System.ComponentModel.Win32Exception) {} };
            span.Inlines.Add(link);
        } else span.Inlines.Add(new System.Windows.Documents.Run(source) { Foreground=Brushes.Gray });
        return span;
    }

    // ---- Academy A1: rady dávkovat po dokončení práce (roadmapa 8. 12. 2026) ----
    // Claude nechá radu přes mcp__gothelper__tip uprostřed práce, ale ukázat ji tehdy by uživatele vytrhlo. Abyssa proto drží rady
    // session, která ještě pracuje, a teprve když doběhne (nebo skončí), dá všechny její rady do jedné malé karty
    // „Abyssa radí“ (Otevřít Toolbox / Přečteno / Později / ✕). Rady bez session (starší konektor) zůstávají jen v Toolboxu.
    // Vypínač: %LOCALAPPDATA%\Gothelper\rady.txt, řádek „po_dokonceni = ne“ → jen Toolbox jako dřív (výchozí = ano).
    void GuideAcademy(HashSet<string> live) {
        foreach(var session in sessions.Values) {
            if(session.State!="idle" || session.Handed || !Regex.IsMatch(session.Key,"^[a-f0-9]{32}$")) continue;
            string key=session.Key;
            string path=Path.Combine(bridgeDir,"academy-"+key+".txt");
            try {
                if(!File.Exists(path)) continue;
                var stamp=File.GetLastWriteTimeUtc(path);
                if(DateTime.UtcNow-stamp>TimeSpan.FromHours(2)) { File.Delete(path);continue; }
                var card=Hint(live,"academy-"+key+"-"+stamp.Ticks,19,ScrollLabel(session)+
                    " · Jeden nástroj několikrát selhal. Chceš probrat, co se stalo?");
                if(card==null) continue;
                Action remove=delegate {
                    try { File.Delete(path); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                };
                card.Actions.Add(new KeyValuePair<string,Action>("Academy",delegate {
                    remove();ShowAcademy(pult!=null && pult.IsVisible?pult:null,key);
                }));
                card.Actions.Add(new KeyValuePair<string,Action>("Přeskočit",remove));
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
    }

    double tipsSettingRead=-1;bool tipsAfterWork=true;
    void GuideTips(HashSet<string> live) {
        if(Now-tipsSettingRead>30 || tipsSettingRead<0) {
            tipsSettingRead=Now;tipsAfterWork=true;
            try {
                string path=Path.Combine(ToolboxHome,"rady.txt");
                if(File.Exists(path))
                    foreach(string raw in File.ReadAllLines(path,Encoding.UTF8)) {
                        var kv=raw.Split(new[] {'='},2);
                        if(kv.Length==2 && kv[0].Trim()=="po_dokonceni") tipsAfterWork=kv[1].Trim()!="ne";
                    }
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
        if(!tipsAfterWork) return;
        if(File.Exists(AcademyFlag)) GuideAcademy(live);
        var ready=UnreadTips().Where(t => {
            if(t.Session.Length==0) return false;
            SessionInfo s;
            return !sessions.TryGetValue(t.Session,out s) || (s.State!="working" && s.State!="background");
        }).ToList();
        if(ready.Count==0) return;
        var last=ready[ready.Count-1];
        string text=ready.Count==1
            ?"Rada od Clauda po dokončené práci: "+(last.Text.Length>140?last.Text.Substring(0,137)+"…":last.Text)
            :"Claude nechal po dokončené práci "+ready.Count+(ready.Count<5?" rady":" rad")+" do Toolboxu.";
        var hint=Hint(live,"tips-"+last.Stamp+"-"+ready.Count,20,text);
        if(hint==null) return;
        var shown=ready.ToList();
        hint.Actions.Add(new KeyValuePair<string,Action>("Otevřít Toolbox",delegate { ShowToolbox(); }));
        hint.Actions.Add(new KeyValuePair<string,Action>("Přečteno",delegate { MarkTipsRead(shown); }));
    }
}
