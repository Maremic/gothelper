using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Questy = quick notes instead of a Notepad window that keeps getting lost: what is going on, what not to forget.
// One plain text file %LOCALAPPDATA%\Gothelper\questy.md ("- [ ] 2026-12-02 21:40 · text"); with Abyssa closed it is
// simply a notes file for Notepad, and lines written there by hand count as quests too. Nothing is ever deleted:
// a finished quest is ticked ("- [x]") and can be unticked again.
// A quest can also remind you: "@10:00" (every day at 10, several allowed), "@2h" / "@30m" (every 2 hours / 30 minutes),
// "@st @12:00" (Wednesdays at 12; "@po-pá", "@všední", "@víkend"; a day without a time = 9:00), "@-15m" = also 15 minutes before.
// A reminder comes as Abyssa holding a sign (pripominka*.png, a random one each time; until drawn the "Hotovo" picture).
// A link in the text opens with a click (e.g. the team page to check). Ticking the quest switches its reminders off.
// Claude reads and adds quests through connect.py (MCP mcp__gothelper__quests / mcp__gothelper__quest_add) – the same file.
// Id questu (11. 12. 2026): "quest:12" hned za časem je trvalé pořadové číslo, neměnné a neopakované ani po smazání řádku
// (poslední vydané číslo drží questy-id.txt vedle). Session ho dává do názvu větve a commitů, aby Abyssa poznala, že dvě
// session dělají tentýž quest. Quest bez id (starý, psaný v Notepadu) ho dostane při načtení. Stejně čísluje connect.py.
partial class Abyssa {
    [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);

    sealed class Quest {
        public int Line,Id;   // Id = trvalé číslo questu ("quest:12"), 0 = zatím bez čísla
        public bool Done;
        public string Raw,Stamp,Text,Shown,Url,Key;
        public DateTime Created;
        public readonly List<TimeSpan> At=new List<TimeSpan>();
        public TimeSpan Every,Lead;
        public readonly List<DayOfWeek> Days=new List<DayOfWeek>();
        public bool Repeats { get { return At.Count>0 || Days.Count>0 || Every>TimeSpan.Zero; } }
        // Times of day it reminds at: the listed ones, or 9:00 when only days are given.
        public IEnumerable<TimeSpan> Times { get { return At.Count>0?(IEnumerable<TimeSpan>)At:Days.Count>0?new[]{new TimeSpan(9,0,0)}:new TimeSpan[0]; } }
        public bool OnDay(DateTime date) { return Days.Count==0 || Days.Contains(date.DayOfWeek); }
    }
    static readonly string questDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper");
    static readonly string questPath=Path.Combine(questDir,"questy.md"),questFiredPath=Path.Combine(questDir,"questy-pripominky.txt"),
        questOffPath=Path.Combine(questDir,"questy-off"),questClaudeOffPath=Path.Combine(questDir,"questy-claude-off"),
        questKeyPath=Path.Combine(questDir,"questy-zkratka.txt"),questIdPath=Path.Combine(questDir,"questy-id.txt");
    static readonly Regex QuestLine=new Regex(@"^[-*]\s*\[([ xX])\]\s*(?:(\d{4}-\d{2}-\d{2} \d{1,2}:\d{2})\s*·\s*)?(.*)$");
    static readonly Regex QuestId=new Regex(@"^quest:(\d{1,6})\s*·\s*");
    static readonly Regex QuestAt=new Regex(@"(?<!\S)@(\d{1,2})[:.](\d{2})\b");
    static readonly Regex QuestEvery=new Regex(@"(?<!\S)@(\d{1,3})\s*(h|hod|min|m)\b",RegexOptions.IgnoreCase);
    static readonly Regex QuestUrl=new Regex(@"https?://\S+");
    const string DayWord="po|út|ut|st|čt|ct|pá|pa|so|ne";
    static readonly Regex QuestDays=new Regex(@"(?<!\S)@(?:("+DayWord+")(?:-("+DayWord+@"))?|(všední|vsedni|víkend|vikend))(?!\S)",RegexOptions.IgnoreCase);
    static readonly Regex QuestLead=new Regex(@"(?<!\S)@-(\d{1,3})\s*(h|hod|min|m)\b",RegexOptions.IgnoreCase);
    static readonly string[] DayNames={"ne","po","út","st","čt","pá","so"};
    static int DayIndex(string word) {
        switch(word.ToLowerInvariant()) { case "po":return 1; case "út":case "ut":return 2; case "st":return 3; case "čt":case "ct":return 4;
            case "pá":case "pa":return 5; case "so":return 6; default:return 0; }
    }
    static TimeSpan Span(string number,string unit) {
        int n=int.Parse(number);
        return unit.StartsWith("h",StringComparison.OrdinalIgnoreCase)?TimeSpan.FromHours(n):TimeSpan.FromMinutes(n);
    }
    const int QuestHotkeyId=0x5137,QuestsShown=10;

    List<string> questLines=new List<string>();
    List<Quest> quests=new List<Quest>();
    DateTime questFileStamp=DateTime.MinValue,questNumberTried=DateTime.MinValue;
    // Last reminder per quest (keyed by its text, so ticking and unticking keeps it) – survives a restart of Abyssa.
    readonly Dictionary<string,DateTime> questFired=new Dictionary<string,DateTime>();
    // Reminders shown and not yet confirmed: the quest scroll stays highlighted until you click OK.
    readonly List<string> questDue=new List<string>();
    Window questReel,questInput;
    StackPanel questStack;
    string questSignature="",questHotkey="Win+Alt+Q";
    bool questsEnabled=true,questRight,questHotkeyOk;
    double nextQuestCheck,nextQuestPlace,questTopLimit,questBottomLimit;
    Window questAnchor;
    Forms.ToolStripMenuItem questMenuItem;

    void CreateQuests(Forms.ContextMenuStrip menu) {
        questStack=new StackPanel();
        questReel=Layer(questStack);
        questReel.Width=double.NaN;questReel.Height=double.NaN;questReel.SizeToContent=SizeToContent.WidthAndHeight;
        questsEnabled=!File.Exists(questOffPath);
        try { LoadFired();LoadQuests(true); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        RegisterQuestKey();
        questMenuItem=new Forms.ToolStripMenuItem(QuestMenuText(),null,delegate { NewQuest(); });
        menu.Items.Add(questMenuItem);
        menu.Items.Add("Questy v Notepadu",null,delegate { OpenQuestFile(); });
        var toggle=new Forms.ToolStripMenuItem("Svitek s questy u "+Jmeno(2)) { Checked=questsEnabled,CheckOnClick=true };
        toggle.CheckedChanged+=delegate { questsEnabled=toggle.Checked;Flag(questOffPath,!questsEnabled); };menu.Items.Add(toggle);
        var claude=new Forms.ToolStripMenuItem("Claude vidí otevřené questy na začátku session") { Checked=!File.Exists(questClaudeOffPath),CheckOnClick=true };
        claude.CheckedChanged+=delegate { Flag(questClaudeOffPath,!claude.Checked); };menu.Items.Add(claude);
    }
    string QuestMenuText() { return "Nový quest… ("+questHotkey+(questHotkeyOk?")":" – zkratka nejde, je obsazená)"); }
    static void Flag(string path,bool on) {
        try { Directory.CreateDirectory(questDir);if(on) File.WriteAllText(path,"1");else File.Delete(path); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    // ---- the file ----
    void LoadQuests(bool force) {
        DateTime stamp=File.Exists(questPath)?File.GetLastWriteTimeUtc(questPath):DateTime.MinValue;
        if(!force && stamp==questFileStamp) return;
        questFileStamp=stamp;
        questLines=stamp==DateTime.MinValue?new List<string>():File.ReadAllLines(questPath).ToList();
        var found=new List<Quest>();
        for(int i=0;i<questLines.Count;i++) {
            string raw=questLines[i].Trim();
            if(raw.Length==0 || raw.StartsWith("#")) continue;
            var q=new Quest { Line=i,Raw=raw,Stamp="" };
            var m=QuestLine.Match(raw);
            if(m.Success) { q.Done=m.Groups[1].Value!=" ";q.Stamp=m.Groups[2].Value;q.Text=m.Groups[3].Value.Trim(); }
            else q.Text=raw.TrimStart('-','*',' ').Trim();   // written by hand in Notepad
            // Id stranou: text (a tím i klíč připomínek) zůstává stejný jako před očíslováním.
            var numbered=QuestId.Match(q.Text);
            if(numbered.Success) { int id;if(int.TryParse(numbered.Groups[1].Value,out id)) q.Id=id;q.Text=q.Text.Substring(numbered.Length).Trim(); }
            if(q.Text.Length==0) continue;
            DateTime created;
            q.Created=DateTime.TryParseExact(q.Stamp,new[]{"yyyy-MM-dd H:mm","yyyy-MM-dd HH:mm"},CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out created)?created:DateTime.MinValue;
            foreach(Match a in QuestAt.Matches(q.Text)) {
                int hour=int.Parse(a.Groups[1].Value),minute=int.Parse(a.Groups[2].Value);
                if(hour<24 && minute<60) q.At.Add(new TimeSpan(hour,minute,0));
            }
            var every=QuestEvery.Match(q.Text);
            if(every.Success) {
                q.Every=Span(every.Groups[1].Value,every.Groups[2].Value);
                if(q.Every<TimeSpan.FromMinutes(5)) q.Every=TimeSpan.FromMinutes(5);
            }
            var lead=QuestLead.Match(q.Text);
            if(lead.Success) q.Lead=Span(lead.Groups[1].Value,lead.Groups[2].Value);
            foreach(Match d in QuestDays.Matches(q.Text)) {
                string group=d.Groups[3].Value.ToLowerInvariant();
                // "@všední" = Monday–Friday, "@víkend" = Saturday–Sunday, "@po-pá" = range (may wrap over Sunday).
                bool weekend=group.EndsWith("kend");
                int from=group.Length>0?(weekend?6:1):DayIndex(d.Groups[1].Value);
                int to=group.Length>0?(weekend?0:5):d.Groups[2].Success?DayIndex(d.Groups[2].Value):from;
                for(int day=from;;day=(day+1)%7) { if(!q.Days.Contains((DayOfWeek)day)) q.Days.Add((DayOfWeek)day);if(day==to) break; }
            }
            var url=QuestUrl.Match(q.Text);
            if(url.Success) q.Url=url.Value.TrimEnd('.',',',')',';');
            string shown=q.Text;
            foreach(var token in new[]{QuestUrl,QuestLead,QuestAt,QuestEvery,QuestDays}) shown=token.Replace(shown,"");
            q.Shown=Regex.Replace(shown,@"\s{2,}"," ").Trim();
            if(q.Shown.Length==0) q.Shown=q.Url??q.Text;
            q.Key=q.Text;
            found.Add(q);
        }
        // Quest bez čísla: očíslovat a uložit, pak načíst znovu. Jednou na verzi souboru – když uložení selže, nezkoušet dokola.
        if(found.Any(q => q.Id==0) && questNumberTried!=stamp) {
            questNumberTried=stamp;
            if(NumberQuests()) { LoadQuests(true);return; }
        }
        quests=found;
        questDue.RemoveAll(key => !quests.Any(q => q.Key==key && !q.Done));
        if(questCardKey!=null && !questDue.Contains(questCardKey)) ShowQuestCard();
    }
    bool SaveQuestLines() {
        try {
            Directory.CreateDirectory(questDir);
            string temp=questPath+"."+ownPid+".tmp";
            File.WriteAllLines(temp,questLines,new UTF8Encoding(false));
            if(File.Exists(questPath)) File.Replace(temp,questPath,null);else File.Move(temp,questPath);
            return true;
        } catch(IOException ex) { Say("Questy se nepodařilo uložit: "+ex.Message);return false; }
        catch(UnauthorizedAccessException ex) { Say("Questy se nepodařilo uložit: "+ex.Message);return false; }
    }
    // ---- id questů ----
    int ReadQuestCounter() {
        try { int n;return File.Exists(questIdPath) && int.TryParse(File.ReadAllText(questIdPath).Trim(),out n)?n:0; }
        catch(IOException) { return 0; } catch(UnauthorizedAccessException) { return 0; }
    }
    void WriteQuestCounter(int n) {
        try { File.WriteAllText(questIdPath,n+"\n",new UTF8Encoding(false)); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    // Text řádku questu (bez "- [ ] čas · "), jak ho čte LoadQuests; null u prázdných řádků a nadpisů.
    static string QuestLineText(string line,out Match m) {
        string raw=line.Trim();m=null;
        if(raw.Length==0 || raw.StartsWith("#")) return null;
        m=QuestLine.Match(raw);
        return m.Success?m.Groups[3].Value.Trim():raw.TrimStart('-','*',' ').Trim();
    }
    // Další volné číslo: nad posledním vydaným (questy-id.txt) i nad nejvyšším v souboru – smazaný quest číslo neuvolní.
    int NextQuestId() {
        int last=ReadQuestCounter();
        foreach(string line in questLines) {
            Match m;string text=QuestLineText(line,out m);
            var id=text==null?Match.Empty:QuestId.Match(text);int n;
            if(id.Success && int.TryParse(id.Groups[1].Value,out n) && n>last) last=n;
        }
        return last+1;
    }
    // Doplní "quest:<n> · " questům bez čísla (ručně psaný řádek dostane i zaškrtávátko); true = soubor změněn a uložen.
    bool NumberQuests() {
        int next=NextQuestId(),last=next-1;
        bool changed=false;
        for(int i=0;i<questLines.Count;i++) {
            Match m;string text=QuestLineText(questLines[i],out m);
            if(string.IsNullOrEmpty(text) || QuestId.IsMatch(text)) continue;
            last++;
            string raw=questLines[i].Trim();
            questLines[i]=m.Success?raw.Substring(0,m.Groups[3].Index)+"quest:"+last+" · "+text:"- [ ] quest:"+last+" · "+text;
            changed=true;
        }
        if(!changed || !SaveQuestLines()) return false;
        WriteQuestCounter(last);
        return true;
    }
    void AddQuest(string text) {
        text=Regex.Replace(text,@"\s+"," ").Trim();
        if(text.Length==0) return;
        try { LoadQuests(true); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        if(questLines.Count==0) { questLines.Add("# Questy – rychlé poznámky (Abyssa)");questLines.Add(""); }
        int id=NextQuestId();
        questLines.Add("- [ ] "+DateTime.Now.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture)+" · quest:"+id+" · "+text);
        if(SaveQuestLines()) { WriteQuestCounter(id);LoadQuests(true);questSignature=""; }
    }
    void ToggleQuest(Quest q) {
        try { LoadQuests(true); } catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        // The file may have been edited meanwhile: find the line by its text, not only by its number.
        int line=q.Line<questLines.Count && questLines[q.Line].Trim()==q.Raw?q.Line:questLines.FindIndex(l => l.Trim()==q.Raw);
        if(line<0) { Say("Quest se mezitím v souboru změnil.");return; }
        bool done=!q.Done;
        var m=QuestLine.Match(q.Raw);
        string raw=m.Success?q.Raw.Substring(0,m.Groups[1].Index)+(done?"x":" ")+q.Raw.Substring(m.Groups[1].Index+1):(done?"- [x] ":"- [ ] ")+(q.Id>0?"quest:"+q.Id+" · ":"")+q.Text;
        questLines[line]=raw;
        if(!SaveQuestLines()) return;
        q.Raw=raw;q.Done=done;
        if(done) { questDue.Remove(q.Key);questSnoozed.Remove(q.Key); }
        LoadQuests(true);ShowQuestCard();
    }
    void OpenQuestFile() {
        try {
            if(!File.Exists(questPath)) { questLines=new List<string>{"# Questy – rychlé poznámky (Abyssa)",""};SaveQuestLines(); }
            Process.Start("notepad.exe","\""+questPath+"\"");
        } catch(System.ComponentModel.Win32Exception ex) { Say("Notepad nejde otevřít: "+ex.Message); }
    }
    void OpenQuestUrl(Quest q) {
        Uri url;
        if(q.Url==null || !Uri.TryCreate(q.Url,UriKind.Absolute,out url) || (url.Scheme!="https" && url.Scheme!="http")) return;
        try { Process.Start(url.AbsoluteUri); } catch(System.ComponentModel.Win32Exception ex) { Say("Odkaz nejde otevřít: "+ex.Message); }
    }

    // ---- reminders ----
    void LoadFired() {
        if(!File.Exists(questFiredPath)) return;
        foreach(string line in File.ReadAllLines(questFiredPath)) {
            int tab=line.LastIndexOf('\t');DateTime when;
            if(tab>0 && DateTime.TryParse(line.Substring(tab+1),CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out when)) questFired[line.Substring(0,tab)]=when;
        }
    }
    void SaveFired() {
        // Only quests that still exist, so the file does not grow forever.
        var keep=questFired.Where(p => quests.Any(q => q.Key==p.Key || EarlyPrefix+q.Key==p.Key)).Select(p => p.Key.Replace('\t',' ')+"\t"+p.Value.ToString("s",CultureInfo.InvariantCulture));
        try { Directory.CreateDirectory(questDir);File.WriteAllLines(questFiredPath,keep,new UTF8Encoding(false)); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    const string EarlyPrefix="předem·";
    // "Za 10 min" on the card: the same reminder comes back then (kept only while Abyssa runs).
    readonly Dictionary<string,DateTime> questSnoozed=new Dictionary<string,DateTime>();
    // What the card says above the quest: "Připomínka" or "Za 15 min".
    readonly Dictionary<string,string> questDueTitle=new Dictionary<string,string>();
    void CheckReminders() {
        var now=DateTime.Now;bool changed=false;
        foreach(var q in quests.Where(q => !q.Done)) {
            DateTime last,lastEarly,snooze;
            bool known=questFired.TryGetValue(q.Key,out last),knownEarly=questFired.TryGetValue(EarlyPrefix+q.Key,out lastEarly);
            string title=null;
            // "@10:00" / "@st @12:00": the time has come on an allowed day; missed by up to 2 hours (Abyssa was off,
            // you were away) still counts once. "@-15m": a warning before it (today's or tomorrow's slot, e.g. 23:55 for 0:10).
            foreach(var date in new[]{now.Date,now.Date.AddDays(1)}) {
                if(!q.OnDay(date)) continue;
                foreach(var at in q.Times) {
                    var slot=date+at;
                    if(now>=slot && now-slot<TimeSpan.FromHours(2) && (!known || last<slot)) title="Připomínka";
                    var early=slot-q.Lead;
                    if(title==null && q.Lead>TimeSpan.Zero && now>=early && now<slot && (!knownEarly || lastEarly<early)) {
                        title="Za "+Duration(slot-now+TimeSpan.FromSeconds(30));
                        questFired[EarlyPrefix+q.Key]=now;changed=true;
                    }
                }
            }
            if(title=="Připomínka") { questFired[q.Key]=now;changed=true; }
            if(q.Every>TimeSpan.Zero) {
                if(!known) { last=q.Created>DateTime.MinValue && q.Created<now?q.Created:now;questFired[q.Key]=last;changed=true; }
                if(now-last>=q.Every && title==null) { title="Připomínka";questFired[q.Key]=now;changed=true; }
            }
            if(questSnoozed.TryGetValue(q.Key,out snooze) && now>=snooze) { questSnoozed.Remove(q.Key);if(title==null) title="Připomínka"; }
            if(title==null) continue;
            if(!questDue.Contains(q.Key)) questDue.Add(q.Key);
            questDueTitle[q.Key]=title;questSignature="";
            ShowQuestCard();
        }
        if(changed) SaveFired();
    }
    static string Duration(TimeSpan span) {
        int minutes=(int)span.TotalMinutes;
        return minutes<60?minutes+" min":minutes%60==0?minutes/60+" h":minutes/60+" h "+minutes%60+" min";
    }
    void ConfirmQuest(string key,bool snooze) {
        questDue.Remove(key);questDueTitle.Remove(key);questSignature="";
        if(snooze) questSnoozed[key]=DateTime.Now.AddMinutes(10);
        ShowQuestCard();
    }

    // ---- the card: Abyssa rises from the bottom of the screen holding a sign with the quest ----
    Window questCard;
    Image questPortrait;
    TextBlock questCardTitle,questCardText;
    StackPanel questCardButtons;
    System.Windows.Media.TranslateTransform questRise;
    string questCardKey;
    static readonly Random artDice=new Random();
    // All variants of a picture: name.png and name-anything.png, from the art folder and next to Abyssa.exe.
    static List<string> ArtVariants(string name) {
        var found=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        // Skin s vlastními variantami (finished-*.png, pripominka-*.png) použije jen svoje; jinak Abyssiny.
        foreach(string folder in skinDirs) {
            foreach(string file in Directory.GetFiles(folder,name+"*.png")) {
                string stem=Path.GetFileNameWithoutExtension(file);
                if(stem.Equals(name,StringComparison.OrdinalIgnoreCase) || stem.StartsWith(name+"-",StringComparison.OrdinalIgnoreCase)) found[stem]=file;
            }
        }
        if(found.Count>0) return found.Values.ToList();
        foreach(string folder in new[]{AppDomain.CurrentDomain.BaseDirectory,ArtDir}) {
            if(!Directory.Exists(folder)) continue;
            foreach(string file in Directory.GetFiles(folder,name+"*.png")) {
                string stem=Path.GetFileNameWithoutExtension(file);
                if(stem.Equals(name,StringComparison.OrdinalIgnoreCase) || stem.StartsWith(name+"-",StringComparison.OrdinalIgnoreCase)) found[stem]=file;
            }
        }
        return found.Values.ToList();
    }
    static System.Windows.Media.Imaging.BitmapSource RandomArt(string name,string fallback) {
        var all=ArtVariants(name);
        if(all.Count==0) all=ArtVariants(fallback);
        if(all.Count==0) return null;
        try { return LoadArt(all[artDice.Next(all.Count)]); }
        catch(IOException) { return null; } catch(NotSupportedException) { return null; }
    }
    void ShowQuestCard() {
        var q=questDue.Select(due => quests.FirstOrDefault(x => x.Key==due)).FirstOrDefault(x => x!=null);
        if(q==null) { if(questCard!=null) questCard.Hide();questCardKey=null;return; }
        if(questCard==null) {
            // Same stage as the "Hotovo" card (600 × 400, sign on the right at 318,199, 252 × 118), so pictures can be shared.
            const double w=600,h=400;
            var stage=new Canvas { Width=w,Height=h,ClipToBounds=true };
            questRise=new System.Windows.Media.TranslateTransform();
            var figure=new Canvas { Width=w,Height=h,RenderTransform=questRise };
            stage.Children.Add(figure);
            questPortrait=new Image { Width=w,Height=h };
            figure.Children.Add(questPortrait);
            questCardTitle=new TextBlock { FontSize=26,FontWeight=FontWeights.Bold,Foreground=Brushes.Ivory,TextAlignment=TextAlignment.Center };
            questCardText=new TextBlock { FontSize=19,Foreground=Brushes.Honeydew,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,Width=236 };
            questCardButtons=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,6,0,0) };
            var words=new StackPanel { Width=240 };
            words.Children.Add(questCardTitle);words.Children.Add(questCardText);words.Children.Add(questCardButtons);
            var sign=new Viewbox { Width=252,Height=118,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=words };
            Canvas.SetLeft(sign,318);Canvas.SetTop(sign,199);
            figure.Children.Add(sign);
            TechCard(figure,questPortrait);
            questCard=Layer(new Viewbox { Child=stage,Stretch=Stretch.Uniform });
        }
        bool fresh=!questCard.IsVisible || questCardKey!=q.Key;
        questCardKey=q.Key;
        string title;
        questCardTitle.Text=questDueTitle.TryGetValue(q.Key,out title)?title:"Připomínka";
        int more=questDue.Count-1;
        questCardText.Text=q.Shown+(more>0?"\n(+"+more+" další)":"");
        questCardButtons.Children.Clear();
        string key=q.Key;
        Func<string,string,Action,Button> make=(text,tip,act) => {
            var b=new Button { Content=text,ToolTip=tip,FontSize=15,Padding=new Thickness(9,2,9,2),Margin=new Thickness(3,0,3,0),Cursor=Cursors.Hand,Focusable=false };
            b.Click+=delegate { act(); };
            return b;
        };
        if(q.Url!=null) questCardButtons.Children.Add(make("Otevřít",q.Url,delegate { OpenQuestUrl(q);ConfirmQuest(key,false); }));
        questCardButtons.Children.Add(make("OK","Vyřízeno, příště zase podle času",delegate { ConfirmQuest(key,false); }));
        questCardButtons.Children.Add(make("Za 10 min","Připomenout znovu za 10 minut",delegate { ConfirmQuest(key,true); }));
        if(!fresh) return;
        // A new picture each time (several variants = pripominka-1.png, pripominka-svudna.png …).
        questPortrait.Source=PaletteArt(RandomArt("pripominka","finished"));
        if(questPortrait.Source!=null) ArtScaling(questPortrait,(System.Windows.Media.Imaging.BitmapSource)questPortrait.Source);
        if(questCard.IsVisible) return;
        var handle=new WindowInteropHelper(questCard).EnsureHandle();
        var scale=HwndSource.FromHwnd(handle).CompositionTarget.TransformFromDevice;
        var area=Forms.Screen.FromHandle(witch.IsVisible?new WindowInteropHelper(witch).Handle:GetForegroundWindow()).WorkingArea;
        double width=Math.Min(640,Math.Min(area.Width*scale.M11*.85,area.Height*scale.M22*.68));
        questCard.Width=width;questCard.Height=width*2/3;
        // Bottom right, so it does not cover the "Hotovo" card in the middle.
        Place(questCard,(area.Right*scale.M11)-width-12,area.Bottom*scale.M22-questCard.Height);
        if(!CalmMotion) questRise.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,new System.Windows.Media.Animation.DoubleAnimation(400,0,TimeSpan.FromSeconds(1.15)) {
            EasingFunction=new System.Windows.Media.Animation.CubicEase { EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut },
            FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop });
    }

    // ---- global shortcut ----
    void RegisterQuestKey() {
        try { if(File.Exists(questKeyPath)) { string text=File.ReadAllText(questKeyPath).Trim();if(text.Length>0) questHotkey=text; } }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        // Default Win+Alt+Q: Ctrl+Alt+letter is AltGr on the Czech keyboard (AltGr+Q = "\"), so it would steal typing.
        uint modifiers,key;ParseHotkey(questHotkey,out modifiers,out key);
        var handle=new WindowInteropHelper(witch).EnsureHandle();
        HwndSource.FromHwnd(handle).AddHook(QuestKeyHook);
        questHotkeyOk=key!=0 && (modifiers&0xF)!=0 && RegisterHotKey(handle,QuestHotkeyId,modifiers,key);
        if(questHotkeyOk) Application.Current.Exit+=delegate { UnregisterHotKey(handle,QuestHotkeyId); };
    }
    // "Win+Alt+Q" → modifiers for RegisterHotKey (0x4000 = no repeat while held) and the key code; also used by the pult (Pult.cs).
    static void ParseHotkey(string text,out uint modifiers,out uint key) {
        modifiers=0x4000;key=0;
        foreach(string part in text.Split('+').Select(p => p.Trim()).Where(p => p.Length>0)) {
            string word=part.ToLowerInvariant();
            if(word=="ctrl" || word=="control") modifiers|=2;
            else if(word=="alt") modifiers|=1;
            else if(word=="shift") modifiers|=4;
            else if(word=="win") modifiers|=8;
            else if(part.Length==1 && char.IsLetterOrDigit(part[0])) key=char.ToUpperInvariant(part[0]);
            else { Forms.Keys named;if(!part.All(char.IsDigit) && Enum.TryParse(part,true,out named)) key=(uint)named; }
        }
    }
    IntPtr QuestKeyHook(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled) {
        if(message==0x0312 && wParam.ToInt32()==QuestHotkeyId) { handled=true;NewQuest(); }
        return IntPtr.Zero;
    }

    // ---- the small input field ----
    void NewQuest() {
        if(questInput!=null) { questInput.Activate();return; }
        IntPtr back=GetForegroundWindow();
        var input=new TextBox { FontSize=15,Margin=new Thickness(0,5,0,6),Padding=new Thickness(3,2,3,2) };
        var panel=new StackPanel { Margin=new Thickness(12,8,12,10) };
        panel.Children.Add(new TextBlock { Text=T("Co se děje / co nezapomenout"),FontWeight=FontWeights.SemiBold });
        panel.Children.Add(input);
        panel.Children.Add(new TextBlock { FontSize=11,Foreground=Brushes.DimGray,TextWrapping=TextWrapping.Wrap,
            Text=T("Enter uloží, Esc zavře. @10:00 = každý den v 10 · @st @12:00 = každou středu ve 12 (@po-pá, @víkend) · @-15m = i 15 min předem · @2h = každé 2 hodiny · odkaz = klik ho otevře.") });
        var dialog=new Window { Title="Abyssa · nový quest",Width=430,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,
            WindowStyle=WindowStyle.ToolWindow,Topmost=true,ShowInTaskbar=false,Content=panel,WindowStartupLocation=WindowStartupLocation.Manual,
            Background=new SolidColorBrush(Color.FromRgb(240,234,212)) };
        // Middle of the screen with the mouse (where you are working), in WPF units.
        var source=PresentationSource.FromVisual(witch);
        var scale=source!=null?source.CompositionTarget.TransformFromDevice:Matrix.Identity;
        var area=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        dialog.Left=(area.Left+area.Width*.5)*scale.M11-215;dialog.Top=(area.Top+area.Height*.35)*scale.M22;
        bool saved=false;
        input.KeyDown+=delegate(object sender,KeyEventArgs e) {
            if(e.Key==Key.Enter) { e.Handled=true;saved=true;AddQuest(input.Text);dialog.Close(); }
            else if(e.Key==Key.Escape) { e.Handled=true;dialog.Close(); }
        };
        dialog.ContentRendered+=delegate { input.Focus(); };
        dialog.Closed+=delegate {
            questInput=null;
            // Hand the keyboard back to the window you were typing in.
            if(back!=IntPtr.Zero && IsWindow(back)) SetForegroundWindow(back);
            if(saved && witch.IsVisible) Say("Zapsáno.");
        };
        questInput=dialog;
        dialog.Show();dialog.Activate();
    }

    // ---- the quest scroll beside Abyssa ----
    // Above the session scrolls, on the same side; unrolled it grows upwards, away from them.
    void UpdateQuests() {
        if(questReel==null) return;
        if(Now>=nextQuestCheck) {
            nextQuestCheck=Now+15;
            try {
                LoadQuests(false);
                // Not while you are away or the computer is locked: the reminder waits until you are back.
                if(!sessionLocked && IdleSeconds()<180) CheckReminders();
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
        // Velín se sloupci (Velin.cs): svitek questů leží v levém sloupci pultu pod svitky session.
        if(VelinDocked) {
            if(questReel.IsVisible) questReel.Hide();
            if(Now>=nextQuestPlace) {
                nextQuestPlace=Now+.5;
                string docked="velin|"+questFileStamp.Ticks+"|"+string.Join("|",questDue)+"|"+DateTime.Now.ToString("yyyyMMdd");
                if(docked!=questSignature && !questStack.IsMouseOver) { questSignature=docked;questRight=true;questStack.Children.Clear();questStack.Children.Add(QuestScroll()); }
            }
            return;
        }
        // Beside Abyssa, or beside her hat in the corner while she is tucked away (Tuck.cs).
        double anchorLeft,anchorTop,anchorWidth,anchorStart;
        var anchor=ScrollAnchor(out anchorLeft,out anchorTop,out anchorWidth,out anchorStart);
        bool show=questsEnabled && anchor!=null && !cursed && !dragging && !pressed;
        if(!show) { if(questReel.IsVisible) questReel.Hide();nextQuestPlace=0;return; }
        if(anchor!=questAnchor) { questAnchor=anchor;nextQuestPlace=0; }
        bool order=false;
        if(Now>=nextQuestPlace) {
            nextQuestPlace=Now+.5;order=true;
            var scale=HwndSource.FromHwnd(new WindowInteropHelper(anchor).EnsureHandle()).CompositionTarget.TransformFromDevice;
            var area=Forms.Screen.FromPoint(new System.Drawing.Point((int)(anchorLeft/scale.M11),(int)(anchorTop/scale.M22))).WorkingArea;
            questTopLimit=area.Top*scale.M22;questBottomLimit=area.Bottom*scale.M22;
            bool right=anchorLeft-area.Left*scale.M11<240;
            string signature=right+"|"+questFileStamp.Ticks+"|"+string.Join("|",questDue)+"|"+DateTime.Now.ToString("yyyyMMdd");
            if(signature!=questSignature && !(questReel.IsVisible && questReel.IsMouseOver)) {
                questSignature=signature;questRight=right;
                questStack.Children.Clear();questStack.Children.Add(QuestScroll());
            }
        }
        if(!questReel.IsVisible) { questReel.Show();order=true; }
        if(order) SetWindowPos(new WindowInteropHelper(questReel).Handle,new WindowInteropHelper(anchor).Handle,0,0,0,0,0x13);
        double x=questRight?anchorLeft+anchorWidth+6:anchorLeft-questReel.ActualWidth-6;
        double bottom=ScrollsShown && reelRight==questRight?reel.Top-4:Math.Min(anchorStart,questBottomLimit);
        double y=Math.Max(questTopLimit,bottom-questReel.ActualHeight);
        if(Math.Abs(questReel.Left-x)>.5) questReel.Left=x;
        if(Math.Abs(questReel.Top-y)>.5) questReel.Top=y;
    }
    UIElement QuestScroll() {
        var open=quests.Where(q => !q.Done).Reverse().ToList();
        var done=quests.Where(q => q.Done).Reverse().Take(3).ToList();
        var due=open.Where(q => questDue.Contains(q.Key)).ToList();
        var ink=Tone("svitek-inkoust");
        var head=new StackPanel { Orientation=Orientation.Horizontal };
        head.Children.Add(new TextBlock { Text=T("Questy"),FontSize=13,FontWeight=FontWeights.SemiBold,Foreground=ink,VerticalAlignment=VerticalAlignment.Center });
        head.Children.Add(new TextBlock { Text=open.Count>0?"  · "+open.Count:"",FontSize=12,Foreground=Tone("svitek-tlumene"),VerticalAlignment=VerticalAlignment.Center });
        if(due.Count>0) head.Children.Add(new TextBlock { Text=T("  · připomínka"),FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=Brushes.DarkOrange,VerticalAlignment=VerticalAlignment.Center });
        var add=new Button { Content="+",ToolTip="Nový quest ("+questHotkey+")",FontSize=12,Padding=new Thickness(6,0,6,0),Margin=new Thickness(8,0,0,0),Cursor=Cursors.Hand,Focusable=false };
        add.Click+=delegate { NewQuest(); };
        head.Children.Add(add);
        var body=new StackPanel();
        body.Children.Add(head);
        // A reminder stays visible without hovering until you confirm it.
        foreach(var q in due) body.Children.Add(QuestRow(q,true));
        var detail=new StackPanel { Margin=new Thickness(0,3,0,0),Visibility=Visibility.Collapsed };
        foreach(var q in open.Where(q => !due.Contains(q)).Take(QuestsShown)) detail.Children.Add(QuestRow(q,false));
        if(open.Count==0) detail.Children.Add(new TextBlock { Text=T("Nic otevřeného. „+“ nebo ")+questHotkey+" zapíše nový.",FontSize=12,Foreground=Tone("svitek-tlumene"),Margin=new Thickness(0,2,0,2) });
        foreach(var q in done) detail.Children.Add(QuestRow(q,false));
        var more=new TextBlock { FontSize=11.5,Foreground=Tone("svitek-tlumene"),Cursor=Cursors.Hand,Margin=new Thickness(0,3,0,0),TextDecorations=TextDecorations.Underline,
            Text=(open.Count>QuestsShown+due.Count?"+"+(open.Count-QuestsShown-due.Count)+" dalších · ":"")+"vše v Notepadu" };
        more.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e) { e.Handled=true;OpenQuestFile(); };
        detail.Children.Add(more);
        body.Children.Add(detail);
        if(TechMode) TextElement.SetFontFamily(body,techFont);
        var paper=new Border { Child=body,Padding=new Thickness(8,3,10,4),CornerRadius=TechMode?new CornerRadius(1):new CornerRadius(3,9,9,3),
            Background=scrollArt??(Brush)Tone("svitek-papir"),
            BorderBrush=due.Count>0?Brushes.DarkOrange:Tone("svitek-okraj"),
            BorderThickness=new Thickness(questRight?2.5:1,1,questRight?1:2.5,1),Opacity=due.Count>0?1:.85,
            HorizontalAlignment=questRight?HorizontalAlignment.Left:HorizontalAlignment.Right };
        if(scrollBitmap!=null) {
            paper.Child=null;paper.Child=OnParchment(body);Unframe(paper);
            // Reminder waiting: orange glow around the drawn scroll instead of an orange border.
            if(due.Count>0) paper.Effect=new System.Windows.Media.Effects.DropShadowEffect { BlurRadius=12,ShadowDepth=0,Color=Colors.DarkOrange };
        }
        // Stejně jako svitky session (Sessions.cs; rozhodnutí 4. 12.: questy se rozvíraly hned a skákaly pod myší):
        // najetí svitek jen rozsvítí, rozvine se po 0,8 s nebo hned po kliknutí a sroluje 0,3 s po odjetí (čas dojet na tlačítka).
        var unroll=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(800) };
        var rollUp=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(300) };
        System.Windows.Media.Effects.Effect ownGlow=null;
        var hoverGlow=TechScrollGlow(new System.Windows.Media.Effects.DropShadowEffect { BlurRadius=12,ShadowDepth=0,Opacity=.9,Color=ColorOf(Tone("svitek-zare")) });
        Brush ownBorder=null;
        unroll.Tick+=delegate { unroll.Stop();detail.Visibility=Visibility.Visible; };
        rollUp.Tick+=delegate { rollUp.Stop();detail.Visibility=Visibility.Collapsed; };
        paper.Cursor=Cursors.Hand;
        paper.MouseEnter+=delegate {
            rollUp.Stop();paper.Opacity=1;
            if(hoverGlow==null) { if(ownBorder==null) { ownBorder=paper.BorderBrush;paper.BorderBrush=Tone("svitek-zare"); } }
            else if(paper.Effect!=hoverGlow) { ownGlow=paper.Effect;paper.Effect=hoverGlow; }
            if(detail.Visibility!=Visibility.Visible) unroll.Start();
        };
        paper.MouseLeave+=delegate {
            if(ownBorder!=null) { paper.BorderBrush=ownBorder;ownBorder=null; }
            unroll.Stop();paper.Effect=ownGlow;paper.Opacity=questDue.Count>0?1:.85;
            if(detail.Visibility==Visibility.Visible) rollUp.Start();
        };
        paper.MouseLeftButtonUp+=delegate { unroll.Stop();detail.Visibility=Visibility.Visible; };
        return paper;
    }
    UIElement QuestRow(Quest q,bool due) {
        var row=new DockPanel { Margin=new Thickness(0,1,0,1),Opacity=q.Done?.55:1,MaxWidth=300 };
        var box=new TextBlock { Text=q.Done?"☑":"☐",FontSize=15,Cursor=Cursors.Hand,Margin=new Thickness(0,-2,5,0),
            ToolTip=q.Done?"Vrátit mezi otevřené":"Hotovo (zůstane v souboru, připomínky se vypnou)" };
        box.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e) {
            e.Handled=true;ToggleQuest(q);
            // Updated in place: the scroll is rebuilt only after the mouse leaves it.
            box.Text=q.Done?"☑":"☐";row.Opacity=q.Done?.55:1;
        };
        DockPanel.SetDock(box,Dock.Left);row.Children.Add(box);
        var words=new TextBlock { TextWrapping=TextWrapping.Wrap,FontSize=12.5,Foreground=Tone("svitek-inkoust") };
        words.Inlines.Add(new Run(q.Shown));
        var notes=new List<string>();
        if(q.Id>0) notes.Add("quest:"+q.Id);   // id pro session (větev quest-12-…, commit „(quest:12)“)
        if(q.Created>DateTime.MinValue) notes.Add(q.Created.Date==DateTime.Today?q.Created.ToString("HH:mm"):q.Created.ToString("d. M."));
        if(q.At.Count>0 || q.Days.Count>0) notes.Add("⟳ "+(q.Days.Count>0?string.Join(" ",q.Days.OrderBy(d => ((int)d+6)%7).Select(d => DayNames[(int)d]))+" ":"")+
            string.Join(", ",q.Times.Select(t => t.ToString(@"h\:mm")))+(q.Lead>TimeSpan.Zero?" (i "+Duration(q.Lead)+" předem)":""));
        if(q.Every>TimeSpan.Zero) notes.Add("⟳ každých "+(q.Every.TotalMinutes%60==0?q.Every.TotalHours+" h":q.Every.TotalMinutes+" min"));
        if(notes.Count>0) words.Inlines.Add(new Run("  "+string.Join(" · ",notes)) { FontSize=11,Foreground=Tone("svitek-tlumene") });
        if(q.Url!=null) {
            var link=new Hyperlink(new Run(" ↗")) { ToolTip=q.Url,Foreground=Tone("svitek-odkaz") };
            link.Click+=delegate { OpenQuestUrl(q); };
            words.Inlines.Add(link);
        }
        if(!due) { row.Children.Add(words);return row; }
        var stack=new StackPanel();stack.Children.Add(words);
        var buttons=new StackPanel { Orientation=Orientation.Horizontal,Margin=new Thickness(0,3,0,2) };
        Action confirm=delegate { ConfirmQuest(q.Key,false);buttons.Visibility=Visibility.Collapsed; };
        if(q.Url!=null) {
            var go=new Button { Content="Otevřít",FontSize=12,Padding=new Thickness(7,1,7,1),Margin=new Thickness(0,0,5,0),Cursor=Cursors.Hand,Focusable=false };
            go.Click+=delegate { OpenQuestUrl(q);confirm(); };buttons.Children.Add(go);
        }
        var ok=new Button { Content="OK",ToolTip="Připomínka vyřízená, příště zase podle času",FontSize=12,Padding=new Thickness(7,1,7,1),Cursor=Cursors.Hand,Focusable=false };
        ok.Click+=delegate { confirm(); };buttons.Children.Add(ok);
        stack.Children.Add(buttons);
        row.Children.Add(stack);
        return row;
    }
}
