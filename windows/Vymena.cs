using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// Výměna programu za novou verzi a návrat zpátky (quest:291). Tahle část nemá okna ani nic neví o session; kdy se smí
// vyměňovat a odkud se nová verze vezme, řeší Aktualizace.cs.
// Proč zvláštní proces: běžící program Windows nedovolí přepsat. Abyssa proto před výměnou udělá svou kopii Vymena.exe
// a ta ji ukončí, vymění soubory a spustí novou (stejně to dělá Velopack se svým Update.exe).
// Složka %LOCALAPPDATA%\Gothelper\aktualizace:
//   nova\        připravená nová verze, stejné uspořádání jako složka aplikace (windows\, connector\, skins\…)
//   zaloha\      původní podoba přepsaných souborů, zůstává do příští aktualizace (tlačítko Vrátit předchozí)
//   plan.txt     co se má udělat (zapisuje Abyssa), denik.txt = kam jsme došli (podle něj se vrací i po výpadku proudu)
//   vysledek.txt jak to dopadlo, přečte a smaže ho Abyssa po startu
// Soubory, které nová verze nemá, se NEMAŽOU. Díky tomu placená kopie nepřijde o svou grafiku: ve veřejném vydání není,
// takže na ni výměna nesáhne (hlídá tests/vymena_check.py).
static class Vymena {
    sealed class Selhani : Exception { internal Selhani(string text):base(text) {} }

    internal static Dictionary<string,string> Cti(string path) {
        var data=new Dictionary<string,string>();
        if(File.Exists(path)) foreach(string raw in File.ReadAllLines(path,Encoding.UTF8)) {
            int at=raw.IndexOf('=');
            if(at>0 && raw[0]!='#') data[raw.Substring(0,at).Trim()]=raw.Substring(at+1).Trim();
        }
        return data;
    }
    internal static string Hodnota(Dictionary<string,string> data,string key,string other) {
        string value;return data.TryGetValue(key,out value) && value.Length>0?value:other;
    }

    readonly static UTF8Encoding utf=new UTF8Encoding(false);
    static string root,app,verze;
    static Dictionary<string,string> plan;
    static string Exe { get { return Path.Combine(app,"windows",Hodnota(plan,"program","Abyssa.exe")); } }
    static int Cislo(string key,int other) { int n;return int.TryParse(Hodnota(plan,key,""),out n)?n:other; }

    internal static void Zapis(string folder,string text) {
        try { File.AppendAllText(Path.Combine(folder,"aktualizace.log"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"\t"+text.Replace("\r","").Replace("\n"," | ")+"\r\n",utf); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    // Drží zámek jiná výměna? Abyssa podle toho po startu pozná výměnu přerušenou třeba výpadkem proudu.
    internal static bool Bezi(string folder) {
        try { using(File.Open(Path.Combine(folder,"zamek"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)) return false; }
        catch(IOException) { return true; } catch(UnauthorizedAccessException) { return true; }
    }
    internal static bool Prerusena(string folder) {
        string faze=Hodnota(Cti(Path.Combine(folder,"denik.txt")),"faze","");
        return (faze=="kopie" || faze=="zkouska" || faze=="konektor" || faze=="navrat") && !Bezi(folder);
    }

    // Vrací 0 = hotovo, 1 = vrátila se předchozí verze, 2 = ani návrat se nepovedl celý (dokončí ho příští start).
    internal static int Spust(string planPath) {
        root=Path.GetDirectoryName(Path.GetFullPath(planPath));plan=Cti(planPath);
        app=Hodnota(plan,"aplikace","");verze=Hodnota(plan,"verze","?");
        FileStream zamek;
        try { zamek=File.Open(Path.Combine(root,"zamek"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None); }
        catch(IOException) { return 3; }
        using(zamek) {
            if(Hodnota(plan,"akce","")=="vratit") return Zpet("na přání",true);
            try { Dopredu(); }
            catch(Exception ex) { return Zpet(ex is Selhani?ex.Message:ex.GetType().Name+": "+ex.Message,false); }
            Vysledek("hotovo","");
            try { Directory.Delete(Path.Combine(root,"nova"),true); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            return 0;
        }
    }

    static void Dopredu() {
        string nova=Path.Combine(root,"nova"),zaloha=Path.Combine(root,"zaloha");
        if(!File.Exists(Path.Combine(nova,"windows",Path.GetFileName(Exe)))) throw new Selhani("připravená verze není úplná");
        Zapis(root,"výměna začíná: "+verze);
        // Nová výměna začíná s čistým denikem, jinak by se při chybě vracelo podle té minulé.
        Denik("zaloha",new string[0]);
        if(Directory.Exists(zaloha)) Directory.Delete(zaloha,true);
        var rows=new List<string>();
        foreach(string path in Directory.GetFiles(nova,"*",SearchOption.AllDirectories)) {
            string rel=path.Substring(nova.Length+1),cil=Path.Combine(app,rel);
            if(File.Exists(cil)) {
                if(Stejne(path,cil)) continue;
                string kam=Path.Combine(zaloha,rel);
                Directory.CreateDirectory(Path.GetDirectoryName(kam));File.Copy(cil,kam);
                rows.Add("Z\t"+rel);
            } else rows.Add("N\t"+rel);
        }
        // Program až nakonec: kdyby počítač vypadl uprostřed, spustí se ještě ten starý a výměnu vrátí.
        string exeRel=Path.Combine("windows",Path.GetFileName(Exe));
        rows=rows.OrderBy(r => r.Substring(2)==exeRel?1:0).ToList();
        Denik("kopie",rows);
        Ukonci();
        foreach(string row in rows) Kopiruj(Path.Combine(nova,row.Substring(2)),Path.Combine(app,row.Substring(2)));
        Denik("zkouska",rows);
        // Zkouška: nová Abyssa po pár vteřinách běhu opíše značku z ceka.txt do bezi.txt (Aktualizace.cs UpdateAlive).
        string znacka=Guid.NewGuid().ToString("N"),ceka=Path.Combine(root,"ceka.txt"),bezi=Path.Combine(root,"bezi.txt");
        File.Delete(bezi);File.WriteAllText(ceka,znacka,utf);
        try {
            var process=Pust();
            var konec=DateTime.UtcNow.AddSeconds(Cislo("zkouska_s",60));
            while(true) {
                Thread.Sleep(250);
                try { if(File.Exists(bezi) && File.ReadAllText(bezi).Trim()==znacka) break; } catch(IOException) {}
                if(process.HasExited) throw new Selhani("nová verze hned skončila (kód "+process.ExitCode+")");
                if(DateTime.UtcNow>konec) throw new Selhani("nová verze se do "+Cislo("zkouska_s",60)+" s neohlásila");
            }
        } finally { File.Delete(ceka);File.Delete(bezi); }
        // Aplikace a konektor musí být ze stejné verze: když se nepovede konektor, vrací se obojí.
        Denik("konektor",rows);
        Konektor("konektor-aktualizovat",nova);
        Denik("hotovo",rows);
    }

    static int Zpet(string proc,bool naPrani) {
        string denik=Path.Combine(root,"denik.txt");
        var rows=File.Exists(denik)?File.ReadAllLines(denik,Encoding.UTF8).Where(r => r.StartsWith("Z\t") || r.StartsWith("N\t")).ToList():new List<string>();
        Zapis(root,"vracím předchozí verzi: "+proc);
        bool cele=true;
        if(rows.Count>0) {
            string faze=Hodnota(Cti(denik),"faze","");
            // Řádek K = vrátit i konektor. Zůstane v deníku, i kdyby počítač vypadl uprostřed návratu.
            bool konektor=faze=="konektor" || faze=="hotovo" || File.ReadAllLines(denik,Encoding.UTF8).Contains("K\t");
            Denik("navrat",konektor?rows.Concat(new[]{"K\t"}):rows);
            Ukonci();
            foreach(string row in rows) {
                string rel=row.Substring(2),cil=Path.Combine(app,rel);
                string puvodni=Path.Combine(root,"zaloha",rel);
                // Soubor, na který se nedostalo (třeba ho drží jiný program), je pořád původní: není co vracet.
                try { if(row[0]=='N') { if(File.Exists(cil)) File.Delete(cil); } else if(!File.Exists(cil) || !Stejne(puvodni,cil)) Kopiruj(puvodni,cil); }
                catch(Exception ex) { cele=false;Zapis(root,"nešlo vrátit "+rel+": "+ex.Message); }
            }
            // Nepovedená změna konektoru se vrací sama. Tady návrat hotové aktualizace, výměny přerušené u konektoru, nebo když se
            // povedl jen jeden ze dvou (Linux a Windows). S číslem verze: konektor podle něj pozná, že záloha patří k téhle výměně.
            if(konektor) try { Konektor("konektor-vratit "+verze,null); }
                catch(Exception ex) { if(naPrani || konektorZmenen) cele=false;Zapis(root,"konektor: "+ex.Message); }
            if(cele) Denik("vraceno",new string[0]);
        }
        // Stejnou verzi už sama nenabízet; ručně (Zkontrolovat teď) to jde znovu.
        try { File.AppendAllText(Path.Combine(root,"vynechane.txt"),verze+"\r\n",utf); } catch(IOException) {}
        Vysledek(cele?"vraceno":"nedokonceno",proc);
        try { if(!Bezici().Any()) Pust(); } catch(Exception ex) { Zapis(root,"nešlo spustit: "+ex.Message);return 2; }
        return cele?1:2;
    }

    static void Denik(string faze,IEnumerable<string> rows) {
        string path=Path.Combine(root,"denik.txt"),temp=path+".tmp";
        File.WriteAllText(temp,"faze="+faze+"\r\nverze="+verze+"\r\n"+string.Concat(rows.Select(r => r+"\r\n")),utf);
        if(File.Exists(path)) File.Replace(temp,path,null);else File.Move(temp,path);
    }
    static void Vysledek(string jak,string proc) {
        Zapis(root,jak+": "+verze+(proc.Length>0?" ("+proc+")":""));
        File.WriteAllText(Path.Combine(root,"vysledek.txt"),"jak="+jak+"\r\nverze="+verze+"\r\nproc="+proc.Replace("\r","").Replace("\n"," ")+"\r\n",utf);
    }
    static bool Stejne(string a,string b) {
        return new FileInfo(a).Length==new FileInfo(b).Length && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
    }
    // Nejdřív vedle a pak přejmenovat, ať nikdy nezůstane půlka souboru. Opakovat: antivir a dobíhající program chvíli drží zámek.
    static void Kopiruj(string z,string kam) {
        Directory.CreateDirectory(Path.GetDirectoryName(kam));
        string temp=kam+".nova";
        for(int pokus=0;;pokus++)
            try {
                File.Copy(z,temp,true);
                if(File.Exists(kam)) File.Replace(temp,kam,null,true);else File.Move(temp,kam);
                return;
            } catch(Exception ex) {
                if(!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                if(pokus>=Cislo("pokusy",20)) {
                    try { File.Delete(temp); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                    throw new Selhani("nejde přepsat "+Path.GetFileName(kam)+" ("+ex.Message.Trim()+")");
                }
                Thread.Sleep(250);
            }
    }
    static List<Process> Bezici() {
        return Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Exe)).Where(p => {
            try { return string.Equals(p.MainModule.FileName,Exe,StringComparison.OrdinalIgnoreCase); }
            catch(System.ComponentModel.Win32Exception) { return false; } catch(InvalidOperationException) { return false; }
        }).ToList();
    }
    // Čisté ukončení stejným signálem jako při startu nové verze (Scene.cs TakeOver): Abyssa vrátí připnutá okna na místo.
    static void Ukonci() {
        var all=Bezici();
        if(all.Count==0) return;
        EventWaitHandle quit=null;
        if(EventWaitHandle.TryOpenExisting(Hodnota(plan,"signal","Gothelper.Abyssa.Quit"),out quit)) quit.Set();
        foreach(var p in all) try { if(!p.WaitForExit(10000)) { p.Kill();p.WaitForExit(5000); } }
            catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
        if(quit!=null) { quit.Reset();quit.Dispose(); }
    }
    static Process Pust() {
        return Process.Start(new ProcessStartInfo(Exe) { UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(Exe) });
    }

    // Konektor žije ve WSL (~/.gothelper) a/nebo ve Windows (%USERPROFILE%\.gothelper), podle toho, kde běží Claude Code.
    // nova = složka s novou verzí (spustí se její connect.py), null = pustit ten nainstalovaný.
    static bool konektorZmenen;   // aspoň jeden konektor už je (nebo může být) z nové verze
    static void Konektor(string prikaz,string nova) {
        if(!Regex.IsMatch(verze,"^[A-Za-z0-9._-]+$")) throw new Selhani("neplatné číslo verze");
        Exception chyba=null;
        string distro=Hodnota(plan,"wsl",""),doma=Hodnota(plan,"konektor_windows","");
        if(distro.Length>0) try {
            if(!Regex.IsMatch(distro,"^[A-Za-z0-9._-]+$")) throw new Selhani("neplatné jméno Linuxu");
            string skript=nova==null?"":Beh("wsl.exe","-d "+distro+" --exec wslpath -a \""+Path.Combine(nova,"connector","connect.py").Replace('\\','/')+"\"").Trim();
            Beh("wsl.exe",nova==null?"-d "+distro+" --exec sh -c \"python3 ~/.gothelper/connect.py "+prikaz+"\""
                :"-d "+distro+" --exec python3 \""+skript+"\" "+prikaz);
            konektorZmenen=true;
        } catch(Exception ex) { if(nova!=null) throw;chyba=ex; }   // návrat zkusit i u druhého, dopředu skončit hned
        if(doma.Length>0) try {
            string skript=nova==null?doma:Path.Combine(nova,"connector","connect.py");
            string arg="-X utf8 \""+skript+"\" "+prikaz;
            try { Beh("py.exe","-3 "+arg); } catch(System.ComponentModel.Win32Exception) { Beh("python.exe",arg); }
            konektorZmenen=true;
        } catch(Exception ex) { if(nova!=null) throw;chyba=ex; }
        if(chyba!=null) throw new Selhani(chyba.Message);
    }
    static string Beh(string file,string args) {
        var info=new ProcessStartInfo(file,args) { UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8 };
        using(var p=Process.Start(info)) {
            var ven=p.StandardOutput.ReadToEndAsync();var chyba=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(120000)) { try { p.Kill(); } catch(InvalidOperationException) {} konektorZmenen=true;throw new Selhani("konektor neodpověděl do 2 minut"); }
            if(p.ExitCode!=0) throw new Selhani("konektor: "+(chyba.Result.Trim().Length>0?chyba.Result.Trim():"kód "+p.ExitCode));
            return ven.Result;
        }
    }
}

// Vydání z GitHubu: výběr nejnovějšího, ověření podpisu a rozbalení. Bez sítě, ať to jde celé vyzkoušet (tests/vymena_check.py).
static class Vydani {
    internal sealed class Nalez { internal string Verze,Zip,Podpis,Otisk; }
    internal const string Zdroj="https://github.com/Maremic/gothelper/releases/download/";

    // „v0.5.0-alpha“ < „v0.5.0“ < „v0.5.1-alpha“. Čemu nerozumí, to není verze (null).
    static int[] Cisla(string v) {
        var m=Regex.Match(v??"",@"^v?(\d{1,6})\.(\d{1,6})\.(\d{1,6})(-[0-9A-Za-z.-]+)?$");
        return m.Success?new[]{int.Parse(m.Groups[1].Value),int.Parse(m.Groups[2].Value),int.Parse(m.Groups[3].Value),m.Groups[4].Success?0:1}:null;
    }
    internal static int Porovnej(string a,string b) {
        int[] x=Cisla(a),y=Cisla(b);
        if(x==null || y==null) return 0;
        for(int i=0;i<4;i++) if(x[i]!=y[i]) return x[i].CompareTo(y[i]);
        if(x[3]==1) return 0;
        // Obě předběžné: po částech, číselné části číselně (alpha.10 je novější než alpha.9).
        string[] p=a.Substring(a.IndexOf('-')+1).Split('.'),q=b.Substring(b.IndexOf('-')+1).Split('.');
        for(int i=0;i<Math.Max(p.Length,q.Length);i++) {
            if(i>=p.Length) return -1;if(i>=q.Length) return 1;
            long m,n;bool pm=long.TryParse(p[i],out m),qn=long.TryParse(q[i],out n);
            int c=pm && qn?m.CompareTo(n):pm!=qn?(pm?-1:1):string.CompareOrdinal(p[i],q[i]);
            if(c!=0) return Math.Sign(c);
        }
        return 0;
    }
    // Nejnovější vydání nad nainstalovanou verzí, nebo null. Vydání bez podpisu se vůbec nebere v úvahu.
    internal static Nalez Vyber(string json,string mam,bool predbezna) {
        if(Cisla(mam)==null) return null;
        var list=new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength=16*1024*1024 }.DeserializeObject(json) as IEnumerable;
        Nalez best=null;
        if(list!=null) foreach(object o in list) {
            var r=o as Dictionary<string,object>;
            if(r==null) continue;
            string tag=Text(r,"tag_name");
            if(Cisla(tag)==null || Porovnej(tag,best==null?mam:best.Verze)<=0) continue;
            if(true.Equals(Dej(r,"draft")) || !predbezna && (true.Equals(Dej(r,"prerelease")) || tag.Contains("-"))) continue;
            var n=new Nalez { Verze=tag };string jmeno="Gothelper-"+tag+".zip";
            var assets=Dej(r,"assets") as IEnumerable;
            if(assets!=null) foreach(object a in assets) {
                var d=a as Dictionary<string,object>;
                if(d==null) continue;
                string name=Text(d,"name"),url=Text(d,"browser_download_url");
                if(url!=Zdroj+tag+"/"+name) continue;   // soubor odjinud než z tohohle vydání nebrat
                if(name==jmeno) n.Zip=url;else if(name==jmeno+".sig") n.Podpis=url;else if(name==jmeno+".sha256") n.Otisk=url;
            }
            if(n.Zip!=null && n.Podpis!=null && n.Otisk!=null) best=n;
        }
        return best;
    }
    static object Dej(Dictionary<string,object> d,string key) { object v;return d.TryGetValue(key,out v)?v:null; }
    static string Text(Dictionary<string,object> d,string key) { return Dej(d,key) as string??""; }

    // sha256 pozná poškozené stažení, podpis (RSA, SHA-256) i podvržené vydání: soukromý klíč na GitHubu není.
    internal static string Over(string zip,string otisk,byte[] podpis,string[] klice) {
        byte[] hash;
        using(var file=File.OpenRead(zip)) using(var sha=SHA256.Create()) hash=sha.ComputeHash(file);
        string hex=BitConverter.ToString(hash).Replace("-","").ToLowerInvariant();
        if((otisk??"").Split(' ')[0].Trim().ToLowerInvariant()!=hex) return "stažený soubor nesouhlasí s otiskem sha256";
        foreach(string klic in klice)
            using(var rsa=new RSACryptoServiceProvider()) {
                rsa.PersistKeyInCsp=false;rsa.FromXmlString(klic);
                if(rsa.VerifyHash(hash,CryptoConfig.MapNameToOID("SHA256"),podpis)) return null;
            }
        return "podpis vydání nesouhlasí";
    }

    // Rozbalí Abyssa/… do složky nova. varianta = co má uživatel nainstalované (public / official), ať se placená kopie
    // pořád hlásí jako oficiální. Vrací null, nebo proč to nejde.
    internal static string Rozbal(string zip,string nova,string verze,string varianta) {
        if(Directory.Exists(nova)) Directory.Delete(nova,true);
        string zaklad=Path.GetFullPath(nova)+Path.DirectorySeparatorChar;long celkem=0;
        using(var z=new ZipArchive(File.OpenRead(zip),ZipArchiveMode.Read)) {
            foreach(var e in z.Entries) {
                if(e.FullName.EndsWith("/")) continue;
                if(!e.FullName.StartsWith("Abyssa/") || e.FullName.Contains("\\") || e.FullName.Contains(":")) return "nečekaný soubor v ZIPu";
                string cil=Path.GetFullPath(Path.Combine(nova,e.FullName.Substring(7).Replace('/',Path.DirectorySeparatorChar)));
                if(!cil.StartsWith(zaklad,StringComparison.OrdinalIgnoreCase)) return "nečekaná cesta v ZIPu";
                celkem+=e.Length;
                if(celkem>1024L*1024*1024) return "ZIP je podezřele velký";
                Directory.CreateDirectory(Path.GetDirectoryName(cil));
                using(var from=e.Open()) using(var to=File.Create(cil)) from.CopyTo(to);
            }
        }
        string build=Path.Combine(nova,"BUILD.txt");
        string[] b=File.Exists(build)?File.ReadAllLines(build):new string[0];
        // Podepsaná stará verze vydávaná za novou: jméno verze musí sedět i uvnitř podepsaného ZIPu.
        if(b.Length<3 || b[0].Trim()!=verze || !Regex.IsMatch(b[1].Trim(),"^[0-9a-f]{40}$")) return "ZIP obsahuje jinou verzi, než jakou slibuje vydání";
        if(!File.Exists(Path.Combine(nova,"windows","Abyssa.exe")) || !File.Exists(Path.Combine(nova,"connector","connect.py"))) return "ZIP není úplný";
        string sha=b[1].Trim();
        File.WriteAllText(build,verze+"\n"+sha+"\n"+varianta+"\n");
        File.WriteAllText(Path.Combine(nova,"windows","verze.txt"),verze+" "+sha.Substring(0,10)+" "+varianta+"\n");
        File.WriteAllText(Path.Combine(nova,"verze.json"),"{\"commit\": \""+sha+"\", \"branch\": \""+verze+"\", \"date\": \""+DateTime.Now.ToString("yyyy-MM-dd HH:mm")+"\"}\n");
        return null;
    }

    // Ikona Abyssy je placená grafika, veřejný program má místo ní lucernu. Placená kopie má svůj abyssa.ico, tak se do
    // připraveného programu vloží odtud (běžné rozhraní Windows pro zdroje v .exe, totéž dělá překladač s /win32icon).
    [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern IntPtr BeginUpdateResource(string file,bool delete);
    [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern bool UpdateResource(IntPtr h,IntPtr type,IntPtr name,ushort lang,byte[] data,int size);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool EndUpdateResource(IntPtr h,bool discard);
    internal static void Ikona(string exe,string ico) {
        byte[] f=File.ReadAllBytes(ico);
        int count=BitConverter.ToUInt16(f,4);
        var group=new MemoryStream();group.Write(f,0,6);
        IntPtr h=BeginUpdateResource(exe,false);
        if(h==IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        bool ok=true;
        for(int i=0;i<count;i++) {
            int at=6+16*i,size=BitConverter.ToInt32(f,at+8),offset=BitConverter.ToInt32(f,at+12);
            var data=new byte[size];Array.Copy(f,offset,data,0,size);
            ok&=UpdateResource(h,(IntPtr)3,(IntPtr)(i+1),0,data,size);             // 3 = obrázek ikony
            group.Write(f,at,12);group.Write(BitConverter.GetBytes((ushort)(i+1)),0,2);
        }
        byte[] g=group.ToArray();
        ok&=UpdateResource(h,(IntPtr)14,(IntPtr)32512,0,g,g.Length);               // 14 = seznam velikostí, 32512 = ikona programu
        int error=Marshal.GetLastWin32Error();
        if(!EndUpdateResource(h,!ok) || !ok) throw new System.ComponentModel.Win32Exception(ok?Marshal.GetLastWin32Error():error);
    }
}
