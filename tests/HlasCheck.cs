using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

// Kontrola hlasu v pultu (windows/Hlas.cs) bez spuštění Abyssy. Nic nepřehrává ani nenahrává. Pouští ji tests/hlas_check.py.
partial class Abyssa {
    internal static int HlasCheckMain() {
        var a=(Abyssa)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Abyssa));
        foreach(var f in typeof(Abyssa).GetFields(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public))
            if(f.FieldType.IsGenericType && f.FieldType.GetConstructor(Type.EmptyTypes)!=null && f.GetValue(a)==null) f.SetValue(a,Activator.CreateInstance(f.FieldType));
        words=new Dictionary<string,string>();wordPrefixes=new List<KeyValuePair<string,string>>();
        a.voiceOn=true;   // nesahat na skutečné nastavení
        return a.HlasCheckRun();
    }
    int HlasCheckRun() {
        var bad=new List<string>();
        Action<bool,string> must=(ok,what) => { if(!ok) bad.Add(what); };

        // 1. Vypínač: výchozí i nečitelné nastavení = vypnuto.
        must(VoiceMode(null)=="vypnuto" && VoiceMode("")=="vypnuto" && VoiceMode("rezim=cokoli")=="vypnuto" && VoiceMode("rezim=na-stisk\r\n")=="na-stisk","vypínač");
        voiceOn=false;must(VoiceButton("x","").Visibility==Visibility.Collapsed,"vypnutý hlas ukazuje tlačítko");voiceOn=true;

        // 2. Co se čte: žádné příkazy, cesty, adresy ani klíče.
        string key="sk"+"-test-"+"a1b2c3d4e5f6a7b8c9d0";
        string said=SpokenClean("**Mám** sloučit [PR 12](https://x.cz/12)? Viz https://x.cz/a, `rm -rf /tmp/x`, `main`, /srv/data/a.txt, C:\\Temp\\b, windows/Hlas.cs, a@b.cz "+key+" 🎤\n```\nkód\n```");
        must(said.StartsWith("Mám sloučit PR 12? Viz odkaz") && said.Contains("příkaz, main, cesta, cesta, soubor, adresa"),"vyčištění: "+said);
        foreach(string no in new[]{"http","rm","tmp","srv","Temp","Hlas","@","a1b2","kód","*","`"}) must(!said.Contains(no),"přečetlo by se „"+no+"“: "+said);
        must(SpokenClean("ano/ne, 1/2")=="ano/ne, 1/2","běžné lomítko: "+SpokenClean("ano/ne, 1/2"));
        string cut=SpokenShort(string.Concat(Enumerable.Repeat("Tohle je věta. ",40)));
        must(cut.Length<=VoiceMax+30 && cut.EndsWith("věta. Zbytek je na obrazovce."),"zkrácení: "+cut);
        var perm=new PultItem { Key="p",Stable="",Ask=new AskInfo { Key="permx-1",Folder="web",Question="Spustit příkaz\nPříkaz: git push",Options=new[]{"Povolit","Zamítnout"} } };
        must(SpokenText(perm)=="web chce povolení. Podívej se na obrazovku.","povolení: "+SpokenText(perm));
        var ask=new PultItem { Key="q",Stable="",Ask=new AskInfo { Key="askx-1",Folder="web",Question="Kterou variantu?",Options=new[]{"A","B"} } };
        must(SpokenText(ask)=="web se ptá: Kterou variantu? Volby: A, B.","otázka: "+SpokenText(ask));

        // 3. Pojistka: diktovaný Enter neodešle a nezmáčkne tlačítko, klik ano.
        int sent=0;
        var box=new TextBox();var dock=new DockPanel();AddVoice(dock,box,delegate { sent++; });
        var other=new TextBox();AddVoice(new DockPanel(),other,delegate { sent++; });
        var plain=new TextBox();AddVoice(new DockPanel(),plain,null);
        VoiceMark mark;voiceBoxes.TryGetValue(box,out mark);
        box.Text="psané";
        must(!VoiceBlocks(Key.Enter,0,box) && !VoiceBlocks(Key.Enter,0,new Button()) && mark.Send.Visibility==Visibility.Collapsed,"psaní bez diktování se nemá měnit");
        box.Text="";VoiceStart();
        must(VoiceBlocks(Key.Enter,0,box) && VoiceBlocks(Key.Enter,0,other),"Enter během diktování odeslal");
        must(VoiceBlocks(Key.Enter,0,new Button()) && VoiceBlocks(Key.Space,0,new Button()),"diktovaná klávesa zmáčkla tlačítko");
        must(!VoiceBlocks(Key.Space,0,box) && !VoiceBlocks(Key.Enter,ModifierKeys.Shift,box) && !VoiceBlocks(Key.Enter,0,plain) && !VoiceBlocks(Key.A,0,box),"mezera, nový řádek a psaní mají projít");
        box.Text="ano";
        voiceUntil=DateTime.UtcNow.AddSeconds(-1);   // diktování dávno skončilo, text v poli zůstal
        must(VoiceBlocks(Key.Enter,0,box) && !VoiceBlocks(Key.Enter,0,other) && !VoiceBlocks(Key.Enter,0,new Button()),"nadiktovaný text má zůstat hlídaný, ostatní ne");
        must(mark.Send.Visibility==Visibility.Visible && !mark.Send.Focusable,"tlačítko Odeslat");
        mark.Send.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        must(sent==1,"klik na Odeslat neodeslal");
        box.Text="";box.Text="psané";
        must(!VoiceBlocks(Key.Enter,0,box) && mark.Send.Visibility==Visibility.Collapsed,"po odeslání má Enter zase platit");

        // 4. Hlas z Windows: jen vyrobí zvuk do paměti. Kde český hlas není, ohlásí se to v pultu (null).
        must(VoiceWav("x","xx")==null,"neexistující jazyk");
        var wav=VoiceWav("Dobrý den, tohle je zkouška.","cs");
        if(wav==null) Console.WriteLine("český hlas není nainstalovaný, zvuk nezkoušen");
        else must(wav[0]=='R' && WavSeconds(wav)>.5 && WavSeconds(wav)<10,"zvuk: "+WavSeconds(wav)+" s");

        foreach(string b in bad) Console.WriteLine("CHYBA: "+b);
        return bad.Count==0?0:1;
    }
}
static class HlasCheckEntry { [STAThread] static int Main() { Console.OutputEncoding=System.Text.Encoding.UTF8;return Abyssa.HlasCheckMain(); } }
