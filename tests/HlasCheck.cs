using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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

        // 5. Nastavení hlasu: překlep = výchozí, uložení jedné volby nesmaže ostatní.
        must(VoiceName(null)=="F5" && VoiceName("hlas=f2")=="F2" && VoiceName("hlas=X9")=="F5" && VoiceName("rezim=na-stisk\nhlas = Windows\r")=="windows","výběr hlasu");
        must(VoiceSteps(null)==4 && VoiceSteps("kvalita=lepsi")==8 && VoiceSteps("kvalita=cokoli")==4,"kvalita");
        string kept=VoiceWith(VoiceWith("rezim=na-stisk\r\nhlas=F1\r\n","hlas","F3"),"rezim","vypnuto");
        must(VoiceName(kept)=="F3" && VoiceMode(kept)=="vypnuto" && kept.Split('\n').Length==3,"uložení: "+kept);

        // 6. Výslovnost: celá slova, delší výraz první, poznámky a prázdné řádky nic nedělají.
        string words="# request = X\npull request = pul rikvest\r\npull = pul\nC# = sí šárp\nprázdné =\n";
        must(VoiceFix("Pull Request a pull, pullover v C#.",words)=="pul rikvest a pul, pullover v sí šárp.","výslovnost: "+VoiceFix("Pull Request a pull, pullover v C#.",words));
        must(VoiceFix("beze změny",null)=="beze změny","výslovnost bez seznamu");

        // 7. Části: úvod sám, nic se neztratí, datum se nedělí, dlouhá věta se rozdělí.
        string asked="Webouk se ptá: Nasadit 30. 12. večer? Volby: ano, ne.";
        var parts=VoiceParts(asked);
        must(parts[0]=="Webouk se ptá:" && parts.Count==2 && string.Join(" ",parts.ToArray())==asked,"části: "+string.Join(" | ",parts.ToArray()));
        string longer="Web se ptá: "+string.Join(", ",Enumerable.Repeat("tohle je další kousek věty",12).ToArray())+".";
        parts=VoiceParts(longer);
        must(parts.All(p => p.Length<=VoicePart+30) && string.Join(" ",parts.ToArray())==longer,"dlouhá věta: "+string.Join(" | ",parts.ToArray()));

        string dir=Path.Combine(Path.GetTempPath(),"abyssa-hlas-test-"+System.Diagnostics.Process.GetCurrentProcess().Id);
        try { VoicePackCheck(dir,must); } finally { Mluvci.Ukonci();if(Directory.Exists(dir)) Directory.Delete(dir,true); }

        foreach(string b in bad) Console.WriteLine("CHYBA: "+b);
        return bad.Count==0?0:1;
    }
    // 8. Stažení a hlasový proces. Místo internetu malé náhražky z disku, skutečný model tu není.
    static void VoicePackCheck(string dir,Action<bool,string> must) {
        string source=Path.Combine(dir,"zdroj"),target=Path.Combine(dir,"hlas"),licence=Path.Combine(dir,"licence.txt");
        Directory.CreateDirectory(Path.Combine(source,"balik"));File.WriteAllText(licence,"licence");
        Action<string,string[]> zip=(name,files) => {
            using(var f=File.Create(Path.Combine(source,name))) using(var z=new ZipArchive(f,ZipArchiveMode.Create))
                foreach(string file in files) using(var w=new StreamWriter(z.CreateEntry(file).Open())) w.Write(file);
        };
        zip("knihovna.zip",new[]{ "lib/net45/sherpa-onnx.dll","lib/net8.0/sherpa-onnx.dll" });
        zip("jadro.zip",new[]{ "runtimes/win-x64/native/sherpa-onnx-c-api.dll","runtimes/win-x64/native/onnxruntime.dll" });
        File.WriteAllText(Path.Combine(source,"balik","tts.json"),"{}");
        using(var tar=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"tar.exe"),"-cjf model.tar.bz2 balik") { WorkingDirectory=source,UseShellExecute=false })) tar.WaitForExit();
        Func<HlasBalik.Polozka[]> items=() => new[]{ "knihovna.zip","jadro.zip","model.tar.bz2" }.Select(n => {
            string file=Path.Combine(source,n);
            using(var sha=System.Security.Cryptography.SHA256.Create()) return new HlasBalik.Polozka { Soubor=n,Adresa=new Uri(file).AbsoluteUri,Otisk=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file))).Replace("-","").ToLowerInvariant() };
        }).ToArray();
        Action<int> quiet=mb => {};Func<bool> go=() => false;

        var wrong=items();wrong[2].Otisk=wrong[0].Otisk;
        string said=HlasBalik.Stahni(wrong,target,licence,quiet,go);
        must(said!=null && said.Contains("otisk") && !HlasBalik.Hotovy(target) && !Directory.Exists(target+"-nova"),"podvržený soubor: "+said);
        must(HlasBalik.Stahni(items(),target,Path.Combine(dir,"neni.txt"),quiet,go)!=null && !Directory.Exists(target),"stažení bez licence");
        must(HlasBalik.Stahni(items(),target,licence,quiet,() => true)!=null && !HlasBalik.Hotovy(target),"zrušené stažení");
        said=HlasBalik.Stahni(items(),target,licence,quiet,go);
        must(said==null && HlasBalik.Hotovy(target) && File.Exists(Path.Combine(target,"model","tts.json")) && File.Exists(Path.Combine(target,"LICENCE-supertonic-3.txt"))
            && File.ReadAllText(Path.Combine(target,"sherpa-onnx.dll"))=="lib/net45/sherpa-onnx.dll" && !File.Exists(Path.Combine(target,"model.tar.bz2")),"stažení: "+said);

        // Neúplný model: proces odpoví chybou a žije dál, Abyssa dostane null (přečte to hlas z Windows).
        must(Mluvci.Rekni(target,"x","cs","F5",4,20000)==null && Mluvci.Bezi && Mluvci.Potiz.Contains("duration_predictor"),"neúplný model má vrátit nic a nespadnout");
        // Spadlý proces se příště spustí znovu.
        foreach(var p in System.Diagnostics.Process.GetProcessesByName("AbyssaHlas")) if(p.MainModule.FileName.StartsWith(target,StringComparison.OrdinalIgnoreCase)) { p.Kill();p.WaitForExit(); }
        must(!Mluvci.Bezi && Mluvci.Rekni(target,"x","cs","F5",4,20000)==null && Mluvci.Bezi,"po pádu se má spustit znovu");
        Mluvci.KlidMs=100;
        var wait=System.Diagnostics.Stopwatch.StartNew();while(Mluvci.Bezi && wait.ElapsedMilliseconds<8000) System.Threading.Thread.Sleep(100);
        must(!Mluvci.Bezi,"po tichu má proces skončit");
        must(HlasBalik.Smaz(target)==null && !Directory.Exists(target),"smazání");
        must(Mluvci.Rekni(target,"x","cs","F5",4,2000)==null,"bez staženého hlasu");
        var wav=Mluvci.Wav(new float[]{ 0,1,-1,2 },44100);
        must(wav.Length==52 && BitConverter.ToInt16(wav,46)==32767 && BitConverter.ToInt16(wav,50)==32767 && Math.Abs(WavSeconds(wav)-4/44100.0)<1e-9,"zvuk WAV");
    }
    // Ruční zkouška se skutečným modelem: HlasCheck.exe model <složka staženého balíku>. Uloží zkouska.wav vedle.
    // Když v ní balík není, nejdřív ho opravdu stáhne (138 MB).
    internal static int HlasCheckModel(string dir) {
        if(!HlasBalik.Hotovy(dir)) {
            string root=Path.GetDirectoryName(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location));
            var t=System.Diagnostics.Stopwatch.StartNew();int top=0;
            string trouble=HlasBalik.Stahni(HlasBalik.Zdroje,dir,Path.Combine(root,"windows","licence","supertonic-3-OpenRAIL-M.txt"),mb => top=Math.Max(top,mb),() => false);
            Console.WriteLine("stažení: {0}, {1} MB, {2:0} s",trouble??"v pořádku",top,t.Elapsed.TotalSeconds);
            if(trouble!=null) return 1;
        }
        for(int i=0;i<4;i++) {
            var w=System.Diagnostics.Stopwatch.StartNew();
            var wav=Mluvci.Rekni(dir,i%2==0?"Webouk se ptá:":"Mám otevřít pull request? Volby: ano, nebo ne.","cs","F5",4,20000);
            Console.WriteLine(wav==null?"NIC "+Mluvci.Potiz:string.Format("{0:0.00} s, řeč {1:0.0} s",w.Elapsed.TotalSeconds,WavSeconds(wav)));
            if(wav==null) return 1;
            File.WriteAllBytes(Path.Combine(dir,"zkouska"+i+".wav"),wav);
        }
        Mluvci.Ukonci();return 0;
    }
}
static class HlasCheckEntry { [STAThread] static int Main(string[] args) {
    if(args.Length==1 && args[0]=="--hlas") return Mluvci.Spust();   // test je i hlasovým procesem, jako Abyssa.exe
    Console.OutputEncoding=System.Text.Encoding.UTF8;
    return args.Length==2 && args[0]=="model"?Abyssa.HlasCheckModel(args[1]):Abyssa.HlasCheckMain();
} }
