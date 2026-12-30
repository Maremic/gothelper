using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Windows.Media.SpeechSynthesis;
using Windows.Storage.Streams;

// HLAS V PULTU (quest:304, 30. 12. 2026; návrh a důvody docs/plan-hlas.md, návod docs/hlas.md).
//  🔊 na kartě přečte nahlas, na co se session ptá – hlasem z Windows, nebo staženým ženským (HlasMluvci.cs). Obojí běží v počítači, nic se neposílá.
//  🎤 u pole spustí diktování Windows (totéž co klávesy Win+H). Abyssa sama nenahrává ani zvuk nedostane, jen text v poli;
//     řeč na text převádí Microsoft na svých serverech.
//  Pojistka: diktování zná povel „stisknout enter“ a Enter v pultu odesílá. Souhlas by tak šel dát jen hlasem, bez pohledu na
//     obrazovku. Po diktování proto Enter neodesílá a Enter ani mezerník „nezmáčknou“ tlačítko; odešle se klikem na „Odeslat“.
//     Proč ne poznávat skutečnou klávesnici: není ověřené, jak Windows ten Enter posílají, a přes vzdálenou plochu by to mohlo selhat.
// Výchozí stav je vypnuto. Zapíná se v ⚙ volbách pultu, soubor hlas.txt: rezim=vypnuto | na-stisk, hlas=, kvalita=.
partial class Abyssa {
    static readonly string voicePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","hlas.txt");
    bool? voiceOn;   // načte se jednou; mění ho zaškrtávátko v pultu
    bool VoiceOn { get { if(voiceOn==null) voiceOn=VoiceMode(ReadSetting(voicePath))=="na-stisk";return voiceOn.Value; } }
    // Co neznáme (překlep, prázdný soubor), znamená vypnuto.
    internal static string VoiceMode(string file) {
        foreach(string line in (file??"").Split('\n')) if(line.Trim().Replace(" ","")=="rezim=na-stisk") return "na-stisk";
        return "vypnuto";
    }
    readonly List<WeakReference> voiceButtons=new List<WeakReference>();   // 🔊 a 🎤 na kartách: vypínač je ukáže a schová hned
    CheckBox voiceBox;
    CheckBox BuildVoiceBox() {
        var box=voiceBox=new CheckBox { Content=T("Hlas: 🔊 přečte otázku, 🎤 diktování do pole"),Foreground=PultDim,FontSize=11.5,Margin=new Thickness(12,0,12,4),IsChecked=VoiceOn,
            ToolTip=T("Čte přímo v počítači, hlasem z Windows nebo staženým. Diktování je z Windows (jako Win+H) a zvuk při něm jde do Microsoftu. Nic nečte ani neposlouchá samo, jen po stisku. Po diktování odešleš klikem na Odeslat.") };
        box.Click+=delegate { SetVoice(box.IsChecked==true); };
        return box;
    }
    void SetVoice(bool on) {
        voiceOn=on;
        VoiceSave("rezim",on?"na-stisk":"vypnuto");
        if(voiceBox!=null) voiceBox.IsChecked=on;   // zapnout jde i z úvodního dotazníku
        voiceButtons.RemoveAll(w => !w.IsAlive);
        foreach(var b in voiceButtons.Select(w => w.Target as Button).Where(b => b!=null)) b.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        if(!on) { VoiceStop();System.Threading.Tasks.Task.Factory.StartNew(() => Mluvci.Ukonci()); }   // pojistka po diktování platí dál, dokud nadiktovaný text neodejde
        VoiceChoiceFill();
        PultSay(on?T("Hlas zapnutý: 🔊 na kartě, 🎤 u pole."):T("Hlas vypnutý."));
    }
    // Focusable=false: tlačítko nevezme kurzor z pole a nejde zmáčknout klávesou, tedy ani diktovaným povelem.
    Button VoiceButton(string text,string tip) {
        var b=new Button { Content=text,ToolTip=tip,Cursor=Cursors.Hand,Focusable=false,Foreground=Brushes.Ivory,BorderBrush=PultRim,
            Background=Tone("pult-tlacitko"),Visibility=VoiceOn?Visibility.Visible:Visibility.Collapsed };
        voiceButtons.Add(new WeakReference(b));
        return b;
    }

    // ---- 🎤 diktování a pojistka ----
    const double VoiceGuardMinutes=2;   // jak dlouho po 🎤 může diktování ještě poslouchat; text z té doby je hlídaný, dokud neodejde
    DateTime voiceUntil;
    sealed class VoiceMark { public bool Spoken; public Button Send; }
    readonly ConditionalWeakTable<TextBox,VoiceMark> voiceBoxes=new ConditionalWeakTable<TextBox,VoiceMark>();
    bool VoiceListening { get { return DateTime.UtcNow<voiceUntil; } }

    // Přidá 🎤 vedle pole; send = co jinak udělá Enter (null = v tom poli Enter neodesílá, není co hlídat).
    void AddVoice(DockPanel dock,TextBox box,Action send) {
        var mic=VoiceButton("🎤",T("Diktovat do pole (diktování Windows, Win+H). Text si zkontroluj a odešli klikem na Odeslat."));
        mic.Padding=new Thickness(6,0,6,0);mic.FontSize=14;mic.Margin=new Thickness(4,box.Margin.Top,0,box.Margin.Bottom);
        DockPanel.SetDock(mic,Dock.Right);dock.Children.Add(mic);
        mic.Click+=delegate {
            VoiceStop();   // ať mikrofon neslyší čtení
            VoiceStart();
            box.Focus();box.CaretIndex=box.Text.Length;
            // Až po zpracování kliku, ať je kurzor opravdu v poli: diktování píše tam, kde je kurzor.
            After(80,delegate { if(box.IsKeyboardFocused) PressDictation();else PultSay(T("Kurzor se nedostal do pole, diktování jsem nespustila.")); });
        };
        if(send==null) return;
        var mark=new VoiceMark { Send=new Button { Content=T("Odeslat"),Focusable=false,Cursor=Cursors.Hand,Visibility=Visibility.Collapsed,
            ToolTip=T("Po diktování se odesílá jen klikem, ne Enterem ani hlasem"),Padding=new Thickness(10,0,10,0),
            Margin=new Thickness(4,box.Margin.Top,0,box.Margin.Bottom),Foreground=Brushes.Ivory,BorderBrush=PultRim,
            FontWeight=FontWeights.SemiBold,Background=Tone("pult-tlacitko-silne") } };
        DockPanel.SetDock(mark.Send,Dock.Right);dock.Children.Add(mark.Send);
        mark.Send.Click+=delegate { send(); };
        voiceBoxes.Add(box,mark);
        box.TextChanged+=delegate { VoiceText(box); };
    }
    void VoiceStart() { voiceUntil=DateTime.UtcNow.AddMinutes(VoiceGuardMinutes); }
    // Text přibylý během diktování je „mluvený“, i když jsi do něj pak psal rukou. Prázdné pole začíná znovu.
    void VoiceText(TextBox box) {
        VoiceMark mark;
        if(!voiceBoxes.TryGetValue(box,out mark)) return;
        mark.Spoken=box.Text.Trim().Length>0 && (mark.Spoken || VoiceListening);
        mark.Send.Visibility=mark.Spoken?Visibility.Visible:Visibility.Collapsed;
    }
    // Má pult tuhle klávesu zahodit? Shift+Enter (nový řádek) a psaní projdou vždy.
    bool VoiceBlocks(Key key,ModifierKeys mods,object focused) {
        if(key!=Key.Enter && key!=Key.Space) return false;
        var box=focused as TextBox;
        if(box==null) return VoiceListening && focused is ButtonBase;
        VoiceMark mark;
        return key==Key.Enter && (mods&ModifierKeys.Shift)==0 && voiceBoxes.TryGetValue(box,out mark) && (mark.Spoken || VoiceListening);
    }
    // Volá okno pultu dřív, než klávesu dostane pole nebo tlačítko (Pult.cs ShowPult).
    void VoiceKey(KeyEventArgs e) {
        if(voiceSpeaking!=null) {   // psaní čtení utne (i jeho přípravu); Esc jen utne, pult nesloží
            VoiceStop();
            if(e.Key==Key.Escape) { e.Handled=true;return; }
        }
        if(!VoiceBlocks(e.Key,Keyboard.Modifiers,e.OriginalSource)) return;
        e.Handled=true;PultSay(T("Po diktování odešli klikem na Odeslat – hlas sám nic neodsouhlasí."));
    }
    static void PressDictation() { Send(KeyEvent(0x5B,0,0),KeyEvent(0x48,0,0),KeyEvent(0x48,0,2),KeyEvent(0x5B,0,2)); }   // Win+H

    // ---- 🔊 čtení ----
    const int VoiceMax=200;   // nejdelší přečtený text; zbytek je na obrazovce
    System.Media.SoundPlayer voicePlayer;
    Button voiceSpeaking;
    volatile int voiceTurn;   // každé nové čtení i zastavení zvýší číslo, starší příprava hlasu se pak zahodí

    Button SpeakButton(PultItem item) {
        var b=VoiceButton("🔊",T("Přečíst nahlas, na co se ptá (další stisk zastaví)"));
        b.Padding=new Thickness(4,0,4,1);b.FontSize=12;b.Margin=new Thickness(8,0,0,0);b.VerticalAlignment=VerticalAlignment.Center;
        b.Click+=delegate {
            if(voiceSpeaking==b) { VoiceStop();return; }
            VoiceSay(SpokenText(item),b);
        };
        return b;
    }
    // Co se řekne: kdo a na co se ptá. U povolení nikdy příkaz ani cesty – ty je potřeba vidět.
    string SpokenText(PultItem item) {
        var s=item.Session;var ask=item.Ask;
        string name=SpokenClean(s!=null?ChainTitle(s):ask.Folder);
        if(name.Length==0) name="session";
        if(IsPermItem(item)) return T("{0} chce povolení. Podívej se na obrazovku.",name);
        if(ask!=null) {
            if(ask.Options.Length==0) return T("{0} chce vidět obrazovku.",name);
            return T("{0} se ptá: {1} Volby: {2}.",name,SpokenShort(ask.Question),string.Join(", ",ask.Options.Select(SpokenClean).ToArray()));
        }
        if(item.Stable.StartsWith("helpers|")) return T("{0}: všichni pomocníci doběhli.",name);
        if(Health(s)!=null) return T("{0} stojí nebo se točí v kruhu.",name);
        if(s.State=="waiting") return T("{0} čeká na volbu v terminálu.",name);
        if(s.FailKind.Length>0) return T("{0} skončila chybou. Podívej se na obrazovku.",name);
        if(s.BriefKind=="question" && s.BriefQuestion.Length>0) return T("{0} se ptá: {1}",name,SpokenShort(s.BriefQuestion));
        string last=SpokenShort(s.BriefQuestion.Length>0?s.BriefQuestion:(s.BriefContext??"").Split('\n')[0]);
        return T("{0}: hotovo. {1}",name,last);
    }
    // Text pro ucho: bez kódu, adres, cest, dlouhých kódů (i tajných klíčů), značek a obrázků.
    internal static string SpokenClean(string text) {
        string t=" "+(text??"")+" ";
        t=Regex.Replace(t,@"```.*?(```|$)"," ",RegexOptions.Singleline);
        t=Regex.Replace(t,@"\[([^\]]+)\]\([^)]*\)","$1");
        t=Regex.Replace(t,@"\b(https?://|www\.)\S+",T("odkaz"));
        t=Regex.Replace(t,@"\S+@\S+\.\S+",T("adresa"));
        t=Regex.Replace(t,@"`([^`]*)`",m => Regex.IsMatch(m.Groups[1].Value,@"^[\w.\-]{1,30}$")?m.Groups[1].Value:T("příkaz"));
        t=Regex.Replace(t,@"(?<![\w/\\])(~|[A-Za-z]:|\.{1,2})?[/\\][\w.\-]+([/\\][\w.\-]*)+",T("cesta"));
        t=Regex.Replace(t,@"(?<![\w/\\])[\w.\-]+([/\\][\w.\-]+)*[/\\][\w\-]+\.\w{1,5}\b",T("soubor"));
        t=Regex.Replace(t,@"(?=[\w\-]*\d)[\w\-]{20,}"," ");
        var clean=new StringBuilder();
        foreach(char c in t) {
            var kind=char.GetUnicodeCategory(c);
            bool drop="*_#>|`~".IndexOf(c)>=0 || char.IsSurrogate(c) || char.IsControl(c) || kind==System.Globalization.UnicodeCategory.OtherSymbol || kind==System.Globalization.UnicodeCategory.Format;
            clean.Append(drop?' ':c);
        }
        return Regex.Replace(clean.ToString(),@"\s+"," ").Trim();
    }
    // Zkrátí na konec věty nebo slova a řekne, že je toho víc.
    internal static string SpokenShort(string text) {
        string t=SpokenClean(text);
        if(t.Length<=VoiceMax) return t;
        string part=t.Substring(0,VoiceMax);
        int end=Math.Max(part.LastIndexOf(". "),Math.Max(part.LastIndexOf("? "),part.LastIndexOf("! ")));
        if(end>=VoiceMax/3) part=part.Substring(0,end+1);
        else { int space=part.LastIndexOf(' ');part=(space>0?part.Substring(0,space):part)+"."; }
        return part+" "+T("Zbytek je na obrazovce.");
    }

    // Čte po částech: „X se ptá:“ zazní hned a zbytek se zatím připravuje. Příprava běží mimo okno, ať pult ani na okamžik nestojí.
    void VoiceSay(string text,Button button) {
        VoiceStop();
        int turn=voiceTurn;string language=Language,voice=VoiceChosen,file=ReadSetting(voicePath);
        int steps=VoiceSteps(file);
        text=VoiceFix(text,ReadSetting(voiceWordsPath));
        voiceSpeaking=button;button.Content="⏹";
        voiceQueue.Clear();voiceReady=false;
        System.Threading.Tasks.Task.Factory.StartNew(() => {
            string trouble=null;
            try {
                var parts=voice==VoiceWindows?new List<string> { text }:VoiceParts(text);
                for(int i=0;i<parts.Count && turn==voiceTurn;i++) {
                    byte[] wav=null;
                    if(voice!=VoiceWindows) {
                        wav=Mluvci.Rekni(HlasBalik.Slozka,parts[i],language,voice,steps,i==0?VoiceFirstMs:VoiceNextMs);
                        if(turn!=voiceTurn) return;
                        if(wav==null) {   // zbytek přečte hlas z Windows najednou
                            voice=VoiceWindows;parts=new List<string> { string.Join(" ",parts.Skip(i).ToArray()) };i=0;
                            button.Dispatcher.BeginInvoke(new Action(delegate { if(turn==voiceTurn) PultSay(T("Stažený hlas neodpověděl, čte hlas z Windows.")+(Mluvci.Potiz.Length>0?" ("+Mluvci.Potiz+")":"")); }));
                        }
                    }
                    if(wav==null) wav=VoiceWav(parts[i],language);
                    if(wav==null) { trouble=T("Ve Windows chybí hlas pro tento jazyk. Přidá se v Nastavení Windows → Čas a jazyk → Řeč.");break; }
                    button.Dispatcher.BeginInvoke(new Action(delegate { if(turn==voiceTurn) { voiceQueue.Enqueue(wav);VoiceNext(turn); } }));
                }
            } catch(Exception ex) { trouble=T("Přečíst to nešlo: {0}",ex.Message); }   // WinRT hlásí chyby různými typy výjimek
            button.Dispatcher.BeginInvoke(new Action(delegate {
                if(turn!=voiceTurn) return;   // mezitím zastaveno nebo se čte něco jiného
                if(trouble!=null) PultSay(trouble);
                voiceReady=true;VoiceNext(turn);
            }));
        });
    }
    readonly Queue<byte[]> voiceQueue=new Queue<byte[]>();   // připravené části, které ještě nezazněly
    bool voiceReady;   // víc částí už nepřijde
    // Přehraje další část, když zrovna žádná nezní; po poslední skončí.
    void VoiceNext(int turn) {
        if(voicePlayer!=null) return;
        if(voiceQueue.Count==0) { if(voiceReady) VoiceStop();return; }
        byte[] wav=voiceQueue.Dequeue();
        voicePlayer=new System.Media.SoundPlayer(new MemoryStream(wav));
        try { voicePlayer.Play(); }
        catch(InvalidOperationException ex) { VoiceStop();PultSay(T("Přečíst to nešlo: {0}",ex.Message));return; }
        After((int)(WavSeconds(wav)*1000)+100,delegate {
            if(turn!=voiceTurn) return;
            voicePlayer.Dispose();voicePlayer=null;VoiceNext(turn);
        });
    }
    void VoiceStop() {
        voiceTurn++;voiceQueue.Clear();
        if(voicePlayer!=null) { voicePlayer.Stop();voicePlayer.Dispose();voicePlayer=null; }
        if(voiceSpeaking!=null) { voiceSpeaking.Content=voiceSpeaking.Tag as string??"🔊";voiceSpeaking=null; }
    }
    // Části po větách. Úvod „X se ptá:“ zůstává sám, ať se ozve co nejdřív; další věty se spojují do ~100 znaků, delší věta se dělí
    // u čárky. Tečka uvnitř data („30. 12.“) větu nekončí: další věta začíná velkým písmenem.
    internal static List<string> VoiceParts(string text) {
        var parts=new List<string>();
        foreach(string sentence in Regex.Split(text.Trim(),@"(?<=:)\s+|(?<=[.?!])\s+(?=\p{Lu})"))
            foreach(string piece in sentence.Length<=VoicePart?new[]{ sentence }:Regex.Split(sentence,@"(?<=[,;])\s+")) {
                if(piece.Length==0) continue;
                int last=parts.Count-1;
                if(last>0 && parts[last].Length+piece.Length<VoicePart) parts[last]+=" "+piece;else parts.Add(piece);
            }
        return parts;
    }
    const int VoicePart=100,VoiceFirstMs=6000,VoiceNextMs=15000;

    // ---- výběr hlasu (hlas.txt: hlas=F5 | … | windows, kvalita=rychla | lepsi) ----
    const string VoiceWindows="windows";
    static readonly string voiceWordsPath=Path.Combine(Path.GetDirectoryName(voicePath),"vyslovnost.txt");
    internal static string VoiceSetting(string file,string key) {
        foreach(string line in (file??"").Split('\n')) {
            int at=line.IndexOf('=');
            if(at>0 && line.Substring(0,at).Trim()==key) return line.Substring(at+1).Trim();
        }
        return "";
    }
    // Neznámá hodnota (překlep) = výchozí.
    internal static string VoiceName(string file) {
        string v=VoiceSetting(file,"hlas");
        return v.ToLowerInvariant()==VoiceWindows?VoiceWindows:Mluvci.Hlasy.Contains(v.ToUpperInvariant())?v.ToUpperInvariant():"F5";
    }
    internal static int VoiceSteps(string file) { return VoiceSetting(file,"kvalita")=="lepsi"?8:4; }
    // Čím se teď bude číst: stažený hlas, jen když tu opravdu je.
    string VoiceChosen { get { return HlasBalik.JdePouzit && HlasBalik.Hotovy(HlasBalik.Slozka)?VoiceName(ReadSetting(voicePath)):VoiceWindows; } }
    internal static string VoiceWith(string file,string key,string value) {
        var lines=(file??"").Split('\n').Select(l => l.Trim()).Where(l => l.Length>0 && l.Split('=')[0].Trim()!=key).ToList();
        lines.Add(key+"="+value);
        return string.Join("\n",lines.ToArray())+"\n";
    }
    void VoiceSave(string key,string value) { WriteSetting(voicePath,VoiceWith(ReadSetting(voicePath),key,value)); }

    // Výslovnost: „pull request = pul rikvest“ na řádek. Jen celá slova, na velikosti nezáleží, delší výraz má přednost.
    internal static string VoiceFix(string text,string words) {
        var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(string raw in (words??"").Split('\n')) {
            int at=raw.IndexOf('=');
            if(at>0 && !raw.TrimStart().StartsWith("#") && raw.Substring(0,at).Trim().Length>0 && raw.Substring(at+1).Trim().Length>0) map[raw.Substring(0,at).Trim()]=raw.Substring(at+1).Trim();
        }
        if(map.Count==0) return text;
        string any=string.Join("|",map.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape).ToArray());
        return Regex.Replace(text,@"(?<!\w)(?:"+any+@")(?!\w)",m => map[m.Value],RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
    void VoiceWordsOpen() {
        if(!File.Exists(voiceWordsPath)) WriteSetting(voiceWordsPath,"# "+T("Jak má hlas číst některá slova. Na řádek jedno: co je napsané = jak se to řekne. Platí hned po uložení.")+"\r\n# pull request = pul rikvest\r\n");
        VoiceOpen(voiceWordsPath);
    }
    void VoiceOpen(string path) {
        try { System.Diagnostics.Process.Start("notepad.exe","\""+path+"\"").Dispose(); }
        catch(System.ComponentModel.Win32Exception ex) { PultSay(ex.Message); }
    }

    // Řádek pod zaškrtávátkem Hlas v ⚙: nabídka stažení, průběh, nebo výběr hlasu. Bez kliku se nic nestahuje.
    StackPanel voiceChoice;string voiceLoading;volatile bool voiceCancel;
    StackPanel BuildVoiceChoice() {
        voiceChoice=new StackPanel { Tag="pult-napoveda",Margin=new Thickness(30,0,12,6) };
        VoiceChoiceFill();
        return voiceChoice;
    }
    static string VoiceLicence { get { return Path.Combine(AppRoot,"windows","licence","supertonic-3-OpenRAIL-M.txt"); } }
    void VoiceChoiceFill() {
        if(voiceChoice==null) return;
        voiceChoice.Children.Clear();
        if(!VoiceOn) return;
        var row=new WrapPanel();voiceChoice.Children.Add(row);
        Func<string,string,Action,Button> add=(text,tip,act) => {
            var b=new Button { Content=text,Tag=text,ToolTip=tip,FontSize=11.5,Padding=new Thickness(7,2,7,2),Margin=new Thickness(0,0,6,4),Cursor=Cursors.Hand,
                Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko") };
            b.Click+=delegate { act(); };row.Children.Add(b);return b;
        };
        Action<string> say=text => voiceChoice.Children.Add(new TextBlock { Text=text,Foreground=PultDim,FontSize=11.5,TextWrapping=TextWrapping.Wrap });
        Action licence=delegate { add(T("Licence"),T("Úplný text licence stahovaného hlasu a k čemu se používat nesmí (příloha A)"),delegate { VoiceOpen(VoiceLicence); }); };
        Action words=delegate { add(T("Výslovnost"),T("Otevře seznam, jak číst některá slova, třeba anglická"),VoiceWordsOpen); };
        if(voiceLoading!=null) {
            add(T("Zrušit"),T("Zastaví stahování, nic po něm nezůstane"),delegate { voiceCancel=true; });
            say(voiceLoading);return;
        }
        if(!HlasBalik.JdePouzit) { words();say(T("Ženský hlas na tomhle počítači nejde, čte hlas z Windows."));return; }
        if(!HlasBalik.Hotovy(HlasBalik.Slozka)) {
            add(T("Stáhnout ženský hlas ({0} MB)",HlasBalik.MegabajtuCelkem),T("Stáhne model Supertonic 3 z GitHubu a knihovnu sherpa-onnx z NuGetu. Čte pak přímo v počítači, text nikam neposílá."),VoiceDownload);
            licence();words();
            say(T("Teď čte hlas z Windows. Stažený hlas je strojový; stažením přijímáš omezení z přílohy A jeho licence."));
            return;
        }
        string file=ReadSetting(voicePath);
        var voices=Mluvci.Hlasy.Select(h => Tuple.Create(h,(h[0]=='F'?T("žena {0}",h[1]):T("muž {0}",h[1])))).ToList();
        voices.Add(Tuple.Create(VoiceWindows,T("hlas z Windows")));
        row.Children.Add(VoiceCombo(voices,VoiceName(file),"hlas",T("Kdo čte")));
        row.Children.Add(VoiceCombo(new List<Tuple<string,string>> { Tuple.Create("rychla",T("rychlejší")),Tuple.Create("lepsi",T("lepší, pomalejší")) },VoiceSteps(file)==8?"lepsi":"rychla","kvalita",T("Kvalita staženého hlasu")));
        Button sample=null;
        sample=add(T("Ukázka"),T("Přečte zkušební větu"),delegate {
            if(voiceSpeaking==sample) VoiceStop();else VoiceSay(T("Abyssa se ptá: Mám otevřít pull request? Volby: ano, nebo ne."),sample);
        });
        words();licence();
        Button drop=null;var armed=DateTime.MinValue;
        drop=add(T("Smazat hlas"),T("Smaže stažený hlas z disku, číst bude hlas z Windows. Druhé klepnutí potvrdí."),delegate {
            if(DateTime.Now-armed>TimeSpan.FromSeconds(4)) { armed=DateTime.Now;drop.Content=T("Opravdu smazat?");After(4000,delegate { drop.Content=T("Smazat hlas"); });return; }
            VoiceStop();voiceLoading=T("Mažu…");VoiceChoiceFill();
            VoiceWork(() => HlasBalik.Smaz(HlasBalik.Slozka),T("Stažený hlas je smazaný."),T("Hlas se nepodařilo smazat: {0}"));
        });
    }
    ComboBox VoiceCombo(List<Tuple<string,string>> choices,string picked,string key,string tip) {
        var box=new ComboBox { ToolTip=tip,FontSize=11.5,Margin=new Thickness(0,0,6,4),VerticalAlignment=VerticalAlignment.Center };
        foreach(var c in choices) box.Items.Add(new ComboBoxItem { Tag=c.Item1,Content=c.Item2 });
        box.SelectedIndex=choices.FindIndex(c => c.Item1==picked);
        box.SelectionChanged+=delegate { VoiceSave(key,(string)((ComboBoxItem)box.SelectedItem).Tag); };
        return box;
    }
    void VoiceDownload() {
        voiceCancel=false;voiceLoading=T("Stahuji hlas…");VoiceChoiceFill();
        var dispatcher=voiceChoice.Dispatcher;string licence=VoiceLicence;int shown=-1;
        VoiceWork(() => HlasBalik.Stahni(HlasBalik.Zdroje,HlasBalik.Slozka,licence,mb => {
            if(System.Threading.Interlocked.Exchange(ref shown,mb)==mb) return;
            dispatcher.BeginInvoke(new Action(delegate {
                if(voiceLoading==null) return;
                voiceLoading=mb>=HlasBalik.MegabajtuCelkem?T("Rozbaluji hlas…"):T("Stahuji hlas: {0} z {1} MB",mb,HlasBalik.MegabajtuCelkem);
                var last=voiceChoice.Children.OfType<TextBlock>().LastOrDefault();if(last!=null) last.Text=voiceLoading;
            }));
        },() => voiceCancel),T("Ženský hlas je připravený, zkus Ukázku."),T("Hlas se nestáhl: {0}"));
    }
    // Dlouhá práce mimo okno; work vrátí null, nebo proč to nešlo.
    void VoiceWork(Func<string> work,string done,string failed) {
        var dispatcher=voiceChoice.Dispatcher;
        System.Threading.Tasks.Task.Factory.StartNew(() => {
            string trouble;
            try { trouble=work(); } catch(Exception ex) { trouble=ex.Message; }   // jinak by řádek zůstal navždy na „Stahuji“
            dispatcher.BeginInvoke(new Action(delegate { voiceLoading=null;VoiceChoiceFill();PultSay(trouble==null?done:string.Format(failed,trouble)); }));
        });
    }
    // Zvuk ve formátu WAV od hlasu z Windows; null = pro ten jazyk žádný hlas není.
    internal static byte[] VoiceWav(string text,string language) {
        var voice=SpeechSynthesizer.AllVoices.FirstOrDefault(v => v.Language.StartsWith(language,StringComparison.OrdinalIgnoreCase));
        if(voice==null) return null;
        using(var synth=new SpeechSynthesizer()) {
            synth.Voice=voice;
            using(var stream=WaitWinRt(synth.SynthesizeTextToStreamAsync(text)))
            using(var reader=new DataReader(stream.GetInputStreamAt(0))) {
                var load=reader.LoadAsync((uint)stream.Size);
                while(load.Status==Windows.Foundation.AsyncStatus.Started) System.Threading.Thread.Sleep(5);
                var bytes=new byte[load.GetResults()];
                reader.ReadBytes(bytes);
                return bytes;
            }
        }
    }
    // Délka z hlavičky WAV: na pozici 28 je počet bajtů za sekundu.
    internal static double WavSeconds(byte[] wav) {
        int rate=wav.Length>44?BitConverter.ToInt32(wav,28):0;
        return rate>0?(wav.Length-44)/(double)rate:0;
    }
}
