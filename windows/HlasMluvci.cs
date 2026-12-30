using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// ŽENSKÝ HLAS (quest:304, 30. 12. 2026; důvody a měření docs/plan-hlas.md bod 7). Model Supertonic 3 převádí text na zvuk přímo
// v počítači, text nikam neposílá. Pouští ho hotová knihovna sherpa-onnx; obojí se stáhne až na klik (HlasBalik níž).
// Mluví v SAMOSTATNÉM PROCESU (AbyssaHlas.exe = kopie tohohle programu puštěná s --hlas): knihovna při chybě shodí celý proces
// a v C# to nejde zachytit. Takhle spadne jen hlas, Abyssa běží dál a otázku přečte hlas z Windows. Jiné jméno než Abyssa.exe
// je nutné: nově spuštěná Abyssa ukončuje všechny procesy svého jména (Scene.cs TakeOver).
// Domluva procesů: Abyssa píše řádek „číslo hlas kroky jazyk text“, hlas odpoví „zvuk číslo WAV“ nebo „chyba číslo důvod“ (text a WAV v base64).
// Zavřený vstup (konec Abyssy, 5 minut ticha) = hlas skončí a uvolní paměť, asi 350 MB.
static class Mluvci {
    internal static readonly string[] Hlasy={ "F1","F2","F3","F4","F5","M1","M2","M3","M4","M5" };   // pořadí = číslo hlasu v modelu
    const string Program="AbyssaHlas.exe";
    internal static int KlidMs=5*60*1000;

    // ---- strana Abyssy (volat mimo okno, čeká na odpověď) ----
    static readonly object zamek=new object();
    static Process proces;
    static BlockingCollection<string> odpovedi;
    static DateTime spusteno,naposled;
    static int cislo;
    internal static volatile string Potiz="";   // proč se poslední věta nepovedla, pokud to hlas stihl říct
    static Timer klid;
    internal static bool Bezi { get { lock(zamek) return proces!=null && !proces.HasExited; } }

    // Zvuk (WAV), nebo null: hlas se nespustil, spadl nebo to do limitu nestihl. Volající pak použije hlas z Windows.
    internal static byte[] Rekni(string slozka,string text,string jazyk,string hlas,int kroky,int limitMs) {
        lock(zamek) {
            Potiz="";
            try {
                if(proces==null || proces.HasExited) { Ukonci();Spustit(slozka); }
                string id=(++cislo).ToString();
                proces.StandardInput.WriteLine(string.Join(" ",new[]{ id,hlas,kroky.ToString(),jazyk,Convert.ToBase64String(Encoding.UTF8.GetBytes(text)) }));
                proces.StandardInput.Flush();
                var limit=Stopwatch.StartNew();
                while(true) {
                    string line;int left=limitMs-(int)limit.ElapsedMilliseconds;
                    if(left<=0 || !odpovedi.TryTake(out line,left)) {
                        // Poprvé se model teprve načítá z disku: nechat doběhnout, příště bude hotový. Později je to zaseknutí.
                        if(DateTime.UtcNow-spusteno>TimeSpan.FromMinutes(1)) Ukonci();
                        return null;
                    }
                    if(line==null) { Ukonci();return null; }   // proces skončil
                    var part=line.Split(' ');
                    if(part.Length!=3 || part[1]!=id) continue;   // výpis knihovny nebo odpověď na dřívější, už zahozenou větu
                    if(part[0]=="zvuk") return Convert.FromBase64String(part[2]);
                    Potiz=Encoding.UTF8.GetString(Convert.FromBase64String(part[2]));return null;
                }
            }
            catch(IOException ex) { Potiz=ex.Message;Ukonci();return null; }
            catch(UnauthorizedAccessException ex) { Potiz=ex.Message;return null; }
            catch(System.ComponentModel.Win32Exception ex) { Potiz=ex.Message;return null; }   // spuštění zakázané (antivir, zásady)
            catch(InvalidOperationException) { Ukonci();return null; }
            finally { naposled=DateTime.UtcNow; }
        }
    }
    static void Spustit(string slozka) {
        string exe=Path.Combine(slozka,Program),me=Assembly.GetExecutingAssembly().Location;
        var mine=new FileInfo(me);var copy=new FileInfo(exe);
        if(!copy.Exists || copy.Length!=mine.Length || copy.LastWriteTimeUtc!=mine.LastWriteTimeUtc) File.Copy(me,exe,true);
        var p=new Process { StartInfo=new ProcessStartInfo(exe,"--hlas") { UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=slozka,
            RedirectStandardInput=true,RedirectStandardOutput=true } };
        var lines=new BlockingCollection<string>();
        p.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e) { lines.Add(e.Data); };   // null = výstup se zavřel
        p.Start();p.BeginOutputReadLine();
        proces=p;odpovedi=lines;spusteno=DateTime.UtcNow;
        if(klid==null) klid=new Timer(delegate { Ticho(); },null,1000,1000);
    }
    static void Ticho() {
        if(!Monitor.TryEnter(zamek)) return;   // zrovna mluví
        try { if(proces!=null && DateTime.UtcNow-naposled>TimeSpan.FromMilliseconds(KlidMs)) Ukonci(); }
        finally { Monitor.Exit(zamek); }
    }
    // Zavře vstup a chvíli počká; kdo neskončí sám, toho ukončí.
    internal static void Ukonci() {
        lock(zamek) {
            var p=proces;proces=null;
            if(klid!=null) { klid.Dispose();klid=null; }
            if(p==null) return;
            try { p.StandardInput.Close(); } catch(IOException) {}
            try { if(!p.WaitForExit(3000)) { p.Kill();p.WaitForExit(2000); } }
            catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
            p.Dispose();
        }
    }

    // ---- strana hlasu (vlastní proces, pracovní složka = složka staženého balíku) ----
    [DllImport("kernel32.dll")] static extern uint SetErrorMode(uint mode);
    internal static int Spust() {
        SetErrorMode(3);   // pád hlasu nemá ukázat okno Windows „program přestal pracovat“
        var input=new StreamReader(Console.OpenStandardInput(),Encoding.ASCII);
        var output=new StreamWriter(Console.OpenStandardOutput(),Encoding.ASCII) { AutoFlush=true };
        // Nejdřív načíst model, teprve pak číst zadání: první otázka tak čeká co nejkratší dobu.
        object tts=null;string trouble=null;
        try { tts=Nacti("model"); } catch(Exception ex) { trouble=Duvod(ex); }
        string line;
        while((line=input.ReadLine())!=null) {
            var part=line.Split(' ');
            if(part.Length!=5) continue;
            string answer;
            try {
                if(tts==null) throw new InvalidOperationException(trouble);
                answer="zvuk "+part[0]+" "+Convert.ToBase64String(Vyrob(tts,Encoding.UTF8.GetString(Convert.FromBase64String(part[4])),Array.IndexOf(Hlasy,part[1]),int.Parse(part[2]),part[3]));
            } catch(Exception ex) { answer="chyba "+part[0]+" "+Convert.ToBase64String(Encoding.UTF8.GetBytes(Duvod(ex))); }
            output.WriteLine(answer);
        }
        return 0;
    }
    static string Duvod(Exception ex) { return (ex.InnerException??ex).Message; }

    // Knihovna se při sestavení Abyssy nepoužívá (v repu není), volá se proto podle jmen až tady.
    static readonly string[] Soubory={ "DurationPredictor=duration_predictor.int8.onnx","TextEncoder=text_encoder.int8.onnx","VectorEstimator=vector_estimator.int8.onnx",
        "Vocoder=vocoder.int8.onnx","TtsJson=tts.json","UnicodeIndexer=unicode_indexer.bin","VoiceStyle=voice.bin" };
    static object Nacti(string model) {
        // S chybějícím souborem by knihovna vrátila prázdný ukazatel a první věta by shodila proces.
        foreach(string s in Soubory) if(!File.Exists(Path.Combine(model,s.Split('=')[1]))) throw new FileNotFoundException("chybí "+s.Split('=')[1]);
        var lib=Assembly.LoadFrom("sherpa-onnx.dll");
        object config=Activator.CreateInstance(lib.GetType("SherpaOnnx.OfflineTtsConfig",true));
        foreach(string s in Soubory) Nastav(config,"Model.Supertonic."+s.Split('=')[0],Path.Combine(model,s.Split('=')[1]));
        Nastav(config,"Model.NumThreads",2);   // víc vláken na vytíženém počítači nepomohlo (změřeno)
        Nastav(config,"Model.Provider","cpu");
        return Activator.CreateInstance(lib.GetType("SherpaOnnx.OfflineTts",true),config);
    }
    // Nastaví i položku uvnitř vnořené struktury: „Model.Supertonic.Vocoder“. Struktura se čte jako kopie, musí se vrátit zpět.
    static void Nastav(object target,string path,object value) {
        int dot=path.IndexOf('.');
        var field=target.GetType().GetField(dot<0?path:path.Substring(0,dot));
        if(field==null) throw new MissingFieldException(target.GetType().Name,path);
        if(dot>=0) { object inner=field.GetValue(target);Nastav(inner,path.Substring(dot+1),value);value=inner; }
        field.SetValue(target,value);
    }
    static byte[] Vyrob(object tts,string text,int hlas,int kroky,string jazyk) {
        if(hlas<0) throw new ArgumentException("neznámý hlas");
        var type=tts.GetType();
        object how=Activator.CreateInstance(type.Assembly.GetType("SherpaOnnx.OfflineTtsGenerationConfig",true));
        Uloz(how,"Sid",hlas);Uloz(how,"NumSteps",kroky);Uloz(how,"Speed",1.05f);
        ((IDictionary)Vezmi(how,"Extra"))["lang"]=jazyk;
        object sound=type.GetMethod("GenerateWithConfig").Invoke(tts,new[]{ text,how,null });
        // Dispose vrací paměť knihovně; její třída nemá rozhraní IDisposable, proto ne using.
        try { return Wav((float[])Vezmi(sound,"Samples"),(int)Vezmi(sound,"SampleRate")); }
        finally { sound.GetType().GetMethod("Dispose").Invoke(sound,null); }
    }
    static object Vezmi(object o,string name) {
        var f=o.GetType().GetField(name);return f!=null?f.GetValue(o):o.GetType().GetProperty(name).GetValue(o,null);
    }
    static void Uloz(object o,string name,object value) {
        var f=o.GetType().GetField(name);if(f!=null) f.SetValue(o,value);else o.GetType().GetProperty(name).SetValue(o,value,null);
    }
    // Zvuk 16 bitů, jeden kanál, s hlavičkou WAV.
    internal static byte[] Wav(float[] samples,int rate) {
        var memory=new MemoryStream();var w=new BinaryWriter(memory);
        w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+samples.Length*2);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data"));w.Write(samples.Length*2);
        foreach(float s in samples) w.Write((short)(Math.Max(-1f,Math.Min(1f,s))*32767));
        return memory.ToArray();
    }
}

// Stažení ženského hlasu: jen na klik, pevné verze, každý soubor s otiskem SHA-256. Do cílové složky se dostane až celý a ověřený.
static class HlasBalik {
    internal sealed class Polozka { internal string Adresa,Otisk,Soubor; }
    internal const string Verze="sherpa-onnx 2.0.4 + supertonic-3 int8 2026-05-11";
    internal const int MegabajtuCelkem=138;
    internal static readonly string Slozka=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","hlas");
    static readonly string[] Knihovny={ "lib/net45/sherpa-onnx.dll","runtimes/win-x64/native/sherpa-onnx-c-api.dll","runtimes/win-x64/native/onnxruntime.dll" };
    internal static readonly Polozka[] Zdroje={
        new Polozka { Soubor="knihovna.zip",Otisk="899d99b2d6dac47490771872c9317238077fd2a931b2df705d82620ee820687d",
            Adresa="https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx/2.0.4/org.k2fsa.sherpa.onnx.2.0.4.nupkg" },
        new Polozka { Soubor="jadro.zip",Otisk="0be6ec94ff038281433a58a7f88d28f44efd33f6b2e7d72d2200e02df3f7d40d",
            Adresa="https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx.runtime.win-x64/2.0.4/org.k2fsa.sherpa.onnx.runtime.win-x64.2.0.4.nupkg" },
        new Polozka { Soubor="model.tar.bz2",Otisk="82fa96f91c4ef8abaae3a14a3f4153facf88bed821d1f7331cec2700f432c427",
            Adresa="https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/sherpa-onnx-supertonic-3-tts-int8-2026-05-11.tar.bz2" } };

    // Knihovna je sestavená pro běžné 64bitové Windows; jinde zůstane hlas z Windows.
    internal static bool JdePouzit { get { return Environment.Is64BitProcess && Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")=="AMD64"; } }
    internal static bool Hotovy(string slozka) {
        try { return File.ReadAllText(Path.Combine(slozka,"balik.txt")).Trim()==Verze; }
        catch(IOException) { return false; } catch(UnauthorizedAccessException) { return false; }
    }
    // Volat mimo okno. Vrátí null, nebo proč to nešlo. zruseno se čte průběžně.
    internal static string Stahni(Polozka[] zdroje,string slozka,string licence,Action<int> megabajty,Func<bool> zruseno) {
        string nova=slozka+"-nova";
        try {
            if(!File.Exists(licence)) return "chybí text licence hlasu ("+Path.GetFileName(licence)+")";   // bez licence se hlas šířit nesmí
            if(Directory.Exists(nova)) Directory.Delete(nova,true);
            Directory.CreateDirectory(nova);
            long before=0;
            foreach(var z in zdroje) {
                if(zruseno()) return "zrušeno";
                string file=Path.Combine(nova,z.Soubor),problem=Soubor(z,file,before,megabajty,zruseno);
                if(problem!=null) return problem;
                before+=new FileInfo(file).Length;
            }
            foreach(string zip in new[]{ "knihovna.zip","jadro.zip" }) Vyber(Path.Combine(nova,zip),nova);
            foreach(string k in Knihovny) if(!File.Exists(Path.Combine(nova,Path.GetFileName(k)))) return "ve staženém balíku chybí "+Path.GetFileName(k);
            string unpack=Rozbal(nova,zruseno);
            if(unpack!=null) return unpack;
            foreach(var z in zdroje) File.Delete(Path.Combine(nova,z.Soubor));
            File.Copy(licence,Path.Combine(nova,"LICENCE-supertonic-3.txt"),true);
            File.WriteAllText(Path.Combine(nova,"balik.txt"),Verze);   // poslední: teprve tím balík platí
            Mluvci.Ukonci();
            if(Directory.Exists(slozka)) Directory.Delete(slozka,true);
            Directory.Move(nova,slozka);
            return null;
        }
        catch(IOException ex) { return ex.Message; }
        catch(UnauthorizedAccessException ex) { return ex.Message; }
        catch(InvalidDataException ex) { return ex.Message; }
        catch(System.ComponentModel.Win32Exception ex) { return "tar.exe z Windows nejde spustit: "+ex.Message; }
        finally { try { if(Directory.Exists(nova)) Directory.Delete(nova,true); } catch(IOException) {} catch(UnauthorizedAccessException) {} }
    }
    static string Soubor(Polozka z,string file,long before,Action<int> megabajty,Func<bool> zruseno) {
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        using(var web=new WebClient()) {
            web.Headers[HttpRequestHeader.UserAgent]="Gothelper";
            long moved=DateTime.UtcNow.Ticks;
            web.DownloadProgressChanged+=delegate(object sender,DownloadProgressChangedEventArgs e) {
                Interlocked.Exchange(ref moved,DateTime.UtcNow.Ticks);megabajty((int)((before+e.BytesReceived)/1000000));
            };
            var task=web.DownloadFileTaskAsync(new Uri(z.Adresa),file);
            string stop=null;
            try {
                while(!task.Wait(300)) {
                    if(stop!=null) continue;   // zrušeno, čeká se na pustění souboru
                    if(zruseno()) stop="zrušeno";
                    else if(DateTime.UtcNow.Ticks-Interlocked.Read(ref moved)>TimeSpan.TicksPerMinute) stop="minutu nic nepřišlo";
                    if(stop!=null) web.CancelAsync();
                }
            } catch(AggregateException ex) { return stop??(ex.GetBaseException().Message); }
        }
        using(var data=File.OpenRead(file)) using(var sha=SHA256.Create())
            if(BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant()!=z.Otisk) return "stažený soubor "+z.Soubor+" nesouhlasí s otiskem";
        return null;
    }
    static void Vyber(string zip,string kam) {
        using(var file=File.OpenRead(zip)) using(var archive=new ZipArchive(file,ZipArchiveMode.Read))
            foreach(var entry in archive.Entries.Where(e => Knihovny.Contains(e.FullName)))
                using(var from=entry.Open()) using(var to=File.Create(Path.Combine(kam,Path.GetFileName(entry.FullName)))) from.CopyTo(to);
    }
    // tar.exe je ve Windows 10 a 11. Cesty jen relativní: se jménem uživatele s diakritikou si nemusí poradit.
    static string Rozbal(string nova,Func<bool> zruseno) {
        Directory.CreateDirectory(Path.Combine(nova,"model"));
        using(var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"tar.exe"),"-xf model.tar.bz2 -C model --strip-components 1")
            { UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=nova })) {
            var limit=Stopwatch.StartNew();
            while(!p.WaitForExit(300)) if(zruseno() || limit.Elapsed>TimeSpan.FromMinutes(5)) { p.Kill();p.WaitForExit(2000);return zruseno()?"zrušeno":"rozbalení trvá příliš dlouho"; }
            return p.ExitCode==0?null:"model nešel rozbalit (tar "+p.ExitCode+")";
        }
    }
    internal static string Smaz(string slozka) {
        Mluvci.Ukonci();
        try { if(Directory.Exists(slozka)) Directory.Delete(slozka,true);return null; }
        catch(IOException ex) { return ex.Message; } catch(UnauthorizedAccessException ex) { return ex.Message; }
    }
}
