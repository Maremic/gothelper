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
//  🔊 na kartě přečte nahlas, na co se session ptá – hlasem, který už je ve Windows (běží v počítači, nic se neposílá).
//  🎤 u pole spustí diktování Windows (totéž co klávesy Win+H). Abyssa sama nenahrává ani zvuk nedostane, jen text v poli;
//     řeč na text převádí Microsoft na svých serverech.
//  Pojistka: diktování zná povel „stisknout enter“ a Enter v pultu odesílá. Souhlas by tak šel dát jen hlasem, bez pohledu na
//     obrazovku. Po diktování proto Enter neodesílá a Enter ani mezerník „nezmáčknou“ tlačítko; odešle se klikem na „Odeslat“.
//     Proč ne poznávat skutečnou klávesnici: není ověřené, jak Windows ten Enter posílají, a přes vzdálenou plochu by to mohlo selhat.
// Výchozí stav je vypnuto. Zapíná se v ⚙ volbách pultu, soubor hlas.txt: rezim=vypnuto | na-stisk.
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
    CheckBox BuildVoiceBox() {
        var box=new CheckBox { Content=T("Hlas: 🔊 přečte otázku, 🎤 diktování do pole"),Foreground=PultDim,FontSize=11.5,Margin=new Thickness(12,0,12,4),IsChecked=VoiceOn,
            ToolTip=T("Čte hlas z Windows přímo v počítači. Diktování je z Windows (jako Win+H) a zvuk při něm jde do Microsoftu. Nic nečte ani neposlouchá samo, jen po stisku. Po diktování odešleš klikem na Odeslat.") };
        box.Click+=delegate { SetVoice(box.IsChecked==true); };
        return box;
    }
    void SetVoice(bool on) {
        voiceOn=on;
        WriteSetting(voicePath,"rezim="+(on?"na-stisk":"vypnuto")+"\n");
        voiceButtons.RemoveAll(w => !w.IsAlive);
        foreach(var b in voiceButtons.Select(w => w.Target as Button).Where(b => b!=null)) b.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        if(!on) VoiceStop();   // pojistka po diktování platí dál, dokud nadiktovaný text neodejde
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
        if(voicePlayer!=null) {   // psaní čtení utne; Esc jen utne, pult nesloží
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
    int voiceTurn;   // každé nové čtení i zastavení zvýší číslo, starší příprava hlasu se pak zahodí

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

    void VoiceSay(string text,Button button) {
        VoiceStop();
        int turn=voiceTurn;string language=Language;
        voiceSpeaking=button;button.Content="⏹";
        // Příprava hlasu mimo okno, ať pult ani na okamžik nestojí.
        System.Threading.Tasks.Task.Factory.StartNew(() => {
            byte[] wav=null;string trouble=null;
            try { wav=VoiceWav(text,language);if(wav==null) trouble=T("Ve Windows chybí hlas pro tento jazyk. Přidá se v Nastavení Windows → Čas a jazyk → Řeč."); }
            catch(Exception ex) { trouble=T("Přečíst to nešlo: {0}",ex.Message); }   // WinRT hlásí chyby různými typy výjimek
            button.Dispatcher.BeginInvoke(new Action(delegate {
                if(turn!=voiceTurn) return;   // mezitím zastaveno nebo se čte něco jiného
                if(trouble!=null) { VoiceStop();PultSay(trouble);return; }
                voicePlayer=new System.Media.SoundPlayer(new MemoryStream(wav));
                try { voicePlayer.Play(); }
                catch(InvalidOperationException ex) { VoiceStop();PultSay(T("Přečíst to nešlo: {0}",ex.Message));return; }
                After((int)(WavSeconds(wav)*1000)+200,delegate { if(turn==voiceTurn) VoiceStop(); });
            }));
        });
    }
    void VoiceStop() {
        voiceTurn++;
        if(voicePlayer!=null) { voicePlayer.Stop();voicePlayer.Dispose();voicePlayer=null; }
        if(voiceSpeaking!=null) { voiceSpeaking.Content="🔊";voiceSpeaking=null; }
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
