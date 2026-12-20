using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

// Hlídač chyb z produ, krok 1 (8. 12. 2026): zdroj „ssh“ – Abyssa čte laravel.log přímo ze serveru.
//
// Co to dělá: skrytě spustí ssh na server (výchozí přes WSL: `wsl.exe -e ssh`), pošle mu krátký skript ServerScript
// a každý řádek logu pošle stejnou cestou jako čtení lokálního souboru (ProdTail) – parser, kniha otisků, svitek.
// Při výpadku spojení to zkouší znovu s rostoucí pauzou (5 s → 5 min).
//
// Navazování po výpadku (rozhodnutí 8. 12. 2026, rozbor „tichých oken“): dřív každé nové připojení četlo log až od konce
// (tail -n 0), takže chyby z doby výpadku (restart Abyssy, spadlá síť, zamčený klíč přes noc) nikdo neviděl. Teď si hlídač
// pamatuje, kam v logu dočetl (značka souboru + bajt, ukládá ProdWatch do chyby-prod\pozice.txt spolu s knihou otisků),
// a po připojení dočte, co mezitím přibylo – i zbytek starého souboru, když se log mezitím otočil. Dohánění má strop
// (nastavení `dohanet`, MB); co je nad ním, se přeskočí a zapíše. Chyby z výpadku se hlásí normálně, s časem z logu.
// Každé připojení, odpojení, zamčení a dohánění jde do chyby-prod\spojeni.log, aby šlo zpětně změřit, kdy hlídač neběžel.
//
// Proč žádný vlastní „SSH agent v Abysse“ (původní plán s heslem v DPAPI): stejnou práci dělá standardní ssh-agent z OpenSSH.
// U uživatele běží ve WSL na pevném socketu (~/.bashrc, ~/.ssh/agent.sock, AddKeysToAgent 10h), heslo ke klíči se zadá jednou
// a ssh pak podepisuje bez hesla. Abyssa klíč ani heslo nikdy nevidí – jen pustí ssh s BatchMode=yes, které se na heslo
// nikdy nezeptá a když klíč v agentovi není, prostě skončí chybou. Pak svitek ukáže „Odemknout klíč“ (terminál se `ssh-add`).
// Kdo agenta ve WSL nemá, může v ⚙ nastavit `ssh_prikaz = ssh.exe` (OpenSSH ve Windows a jeho služba ssh-agent).
// Aby hlídač na 10h klíči nezávisel vůbec: samostatný klíč, který na serveru smí jen spustit ServerScript nad jedním logem
// (vynucený příkaz v authorized_keys, viz hlavička skriptu; Abyssa ho při startu uloží do chyby-prod\abyssa-log.sh).
interface IProdSource {
    ConcurrentQueue<ProdTail.Item> Queue { get; }
    string Status { get; }
    bool Locked { get; }
    // Od kdy hlídač nečte (nepřipojeno, zamčený klíč); DateTime.MinValue = čte.
    DateTime DownSince { get; }
    void Stop();
}

// Kde hlídač v logu na serveru skončil (pro navázání po výpadku).
sealed class ProdLogPosition {
    public string Mark="";     // značka souboru: inode + otisk začátku prvního řádku (rotace může inode použít znovu)
    public long Offset;        // bajt, od kterého číst
    public string Deploy="";   // poslední deploy viděný v proudu (parser ho jinak zná jen z řádků, které přečte)
}

sealed class ProdSshTail : IProdSource {
    const long LearnBytes=20L*1024*1024;
    readonly ConcurrentQueue<ProdTail.Item> queue=new ConcurrentQueue<ProdTail.Item>();
    public ConcurrentQueue<ProdTail.Item> Queue { get { return queue; } }
    volatile string status="Připojuji se…";
    public string Status { get { return status; } }
    volatile bool locked;
    public bool Locked { get { return locked; } }
    long downSinceTicks=DateTime.Now.Ticks;
    public DateTime DownSince { get { long t=Interlocked.Read(ref downSinceTicks);return t==0?DateTime.MinValue:new DateTime(t); } }
    readonly string program,programArgs,target,path,connLog;
    readonly long catchUpBytes;
    bool learn;
    string mark="";long offset;   // poslední známé místo (při každém připojení se pošle serveru)
    volatile bool stop,rotated;
    volatile Process current;
    readonly ProdLogParser parser=new ProdLogParser();

    // Skript, který běží na serveru (přes stdin do `sh -s`, nic se tam neukládá). Jen čte. Totéž je soubor pro vynucený příkaz klíče.
    public const string ServerScript=@"
#!/bin/sh
# Abyssa – čtení laravel.log pro hlídač chyb (Gothelper, windows/ProdSsh.cs). Jen čte, nic nemění.
# Použití: sh -s abyssa <log> <značka|-> <pozice> <strop> <uceni>   (skript přijde na stdin)
#   značka, pozice = kde hlídač minule skončil (- = neví) → dočte, co přibylo mezi tím (i ze starého souboru po rotaci)
#   strop = nejvíc bajtů, které se dohánějí (zbytek se přeskočí a ohlásí); uceni = kolik bajtů z konce číst, když pozici nezná
# Na serveru jako vynucený příkaz klíče, který smí jen číst log (authorized_keys):
#   command=""sh ~/.abyssa/abyssa-log.sh --jen /cesta/laravel.log"",restrict ssh-ed25519 AAAA… abyssa-hlidac
#   Pak se z příkazu od klienta vezmou jen čísla a cesta musí být přesně ta povolená; nic jiného klíč nespustí.
if [ ""$1"" = ""--jen"" ]; then
  allowed=$2
  set -f; set -- $SSH_ORIGINAL_COMMAND; set +f
  if [ ""$1 $2 $3"" != ""sh -s abyssa"" ] || [ $# -ne 8 ] || [ ""$4"" != ""$allowed"" ]; then
    echo ""abyssa-log: tento klíč smí jen číst $allowed"" >&2; exit 2
  fi
  shift 3
elif [ ""$1"" = abyssa ]; then
  shift
fi
L=$1 I=$2 O=$3 C=$4 N=$5
for v in ""$O"" ""$C"" ""$N""; do case $v in ''|*[!0-9]*) echo ""abyssa-log: špatné číslo"" >&2; exit 2;; esac; done
case $I in -) ;; ''|*[!0-9a-f-]*) echo ""abyssa-log: špatná značka souboru"" >&2; exit 2;; esac
set -- $(stat -c '%i %s' ""$L"" 2>/dev/null)
[ $# -eq 2 ] || { echo ""abyssa-log: log $L nejde přečíst"" >&2; exit 3; }
# Značka souboru = inode + otisk začátku prvního řádku: po rotaci může nový soubor dostat stejný inode jako starý.
INO=$1-$(head -n 1 ""$L"" | head -c 64 | md5sum | cut -c1-12) SIZE=$2
if [ ""$I"" = ""-"" ]; then
  # Pozici nezná: konec logu (při prvním spuštění posledních N bajtů na tiché učení).
  START=$((SIZE>N ? SIZE-N : 0)); FLAG=uceni; [ ""$N"" -eq 0 ] && FLAG=konec
else
  if [ ""$INO"" = ""$I"" ] && [ ""$SIZE"" -ge ""$O"" ]; then
    START=$O; FLAG=navazuji
  else
    # Log se mezitím otočil: dočíst zbytek starého souboru (laravel.log.1 nebo .1.gz), pak nový od začátku.
    OLD=; [ -f ""$L.1"" ] && OLD=""cat"" F=""$L.1""; [ -z ""$OLD"" ] && [ -f ""$L.1.gz"" ] && OLD=""gzip -dc"" F=""$L.1.gz""
    if [ -n ""$OLD"" ]; then
      OSIZE=$($OLD ""$F"" | wc -c)
      if [ ""$OSIZE"" -ge ""$O"" ]; then
        OS=$O OF=cely
        [ $((OSIZE-O)) -gt ""$C"" ] && { echo ""#ABYSSA-PRESKOCENO $((OSIZE-O-C))""; OS=$((OSIZE-C)); OF=pulka; }
        echo ""#ABYSSA-STARY $((OSIZE-OS)) $OF""
        $OLD ""$F"" | tail -c +$((OS+1))
        echo; echo ""#ABYSSA-STARY-KONEC""
      else
        echo ""#ABYSSA-STARY-NENI""
      fi
    else
      echo ""#ABYSSA-STARY-NENI""
    fi
    START=0; FLAG=rotace
  fi
  if [ $((SIZE-START)) -gt ""$C"" ]; then echo ""#ABYSSA-PRESKOCENO $((SIZE-START-C))""; START=$((SIZE-C)); FLAG=preskoceno; fi
fi
echo ""#ABYSSA $INO $START $SIZE $FLAG""
# stderr tailu zůstává: „truncated / replaced“ = rotace během čtení, hlídač se pak připojí znovu a naváže přes inode.
exec tail -c +$((START+1)) -F ""$L""
";

    ProdSshTail(string command,string target,string path,bool learn,ProdLogPosition from,long catchUpBytes,string connLog) {
        command=command.Trim();
        int space=command.IndexOf(' ');
        program=space<0?command:command.Substring(0,space);
        programArgs=space<0?"":command.Substring(space+1).Trim();
        this.target=target;this.path=path;this.learn=learn;this.connLog=connLog;
        this.catchUpBytes=Math.Max(1024*1024,catchUpBytes);
        if(from!=null && from.Mark.Length>0) { mark=from.Mark;offset=from.Offset;parser.LastDeployRevision=from.Deploy; }
    }

    // zdroj = "ssh <cíl> <cesta k logu>", např. „ssh muj-server.cz /var/www/app/storage/logs/laravel.log“.
    public static bool TryParse(string source,out string target,out string path) {
        target=path="";
        var parts=source.Split(new[] { ' ','\t' },StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length!=3 || parts[0]!="ssh") return false;
        target=parts[1];path=parts[2];
        // Cesta jde serveru jako slovo příkazu: apostrof, uvozovka ani znaky shellu v ní být nesmí (a v cestě k logu nebývají).
        foreach(char c in path) if(!(char.IsLetterOrDigit(c) || c=='/' || c=='.' || c=='_' || c=='-' || c=='~')) return false;
        return target.IndexOf('"')<0;
    }

    // from = kde hlídač minule skončil (null = neví → konec logu, při prázdné knize navíc tiché učení z posledních 20 MB).
    public static ProdSshTail Start(string command,string target,string path,bool learn,ProdLogPosition from,long catchUpBytes,string connLog) {
        var t=new ProdSshTail(command,target,path,learn,from,catchUpBytes,connLog);
        new Thread(t.Run) { IsBackground=true,Name="Abyssa chyby z produ (ssh)",Priority=ThreadPriority.BelowNormal }.Start();
        return t;
    }

    // Uloží skript pro vynucený příkaz na serveru vedle dat hlídače (instalace samostatného klíče ho zkopíruje na server).
    public static void ExportScript(string dir) {
        try {
            Directory.CreateDirectory(dir);
            string file=Path.Combine(dir,"abyssa-log.sh"),text=ServerScript.TrimStart().Replace("\r\n","\n");
            if(!File.Exists(file) || File.ReadAllText(file,Encoding.UTF8)!=text) File.WriteAllText(file,text,new UTF8Encoding(false));
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    public void Stop() {
        stop=true;
        var p=current;
        try { if(p!=null && !p.HasExited) p.Kill(); } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
    }

    // Záznam spojení: chyby-prod\spojeni.log, řádek „čas ⇥ událost ⇥ podrobnosti“ (automatika vždy s logem).
    void Note(string what,string detail) {
        if(string.IsNullOrEmpty(connLog)) return;
        try { File.AppendAllText(connLog,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"\t"+what+"\t"+detail+"\r\n",new UTF8Encoding(false)); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    static string Minutes(TimeSpan t) { return t.TotalMinutes<1?(int)t.TotalSeconds+" s":t.TotalHours<2?(int)t.TotalMinutes+" min":t.TotalHours.ToString("0.0")+" h"; }
    static string Megabytes(long b) { return b<1024?b+" B":b<1024*1024?(b/1024)+" kB":(b/1048576.0).ToString("0.0")+" MB"; }

    void Run() {
        int pause=5;
        string lastNoted="";
        Note("start",target+" "+path+(mark.Length>0?" · navazuji od bajtu "+offset:" · místo v logu neznám, čtu od konce"));
        while(!stop) {
            DateTime started=DateTime.Now;
            bool wasUp;
            string error=RunOnce(out wasUp);
            if(stop) break;
            if(wasUp) Interlocked.Exchange(ref downSinceTicks,DateTime.Now.Ticks);
            if(rotated) { rotated=false;lastNoted="";Note("rotace","log se během čtení otočil – připojuji se znovu a navazuji");Thread.Sleep(1000);continue; }
            // Spojení vydrželo aspoň pár minut = šlo o běžný výpadek, začni zase od krátké pauzy.
            if((DateTime.Now-started).TotalMinutes>=3) pause=5;
            locked=error.Contains("Permission denied") || error.Contains("agent") || error.Contains("passphrase");
            // Do záznamu jen změna (zamčený klíč se zkouší každých 15 s, nezapisovat každý pokus).
            string reason=locked?"klíč zamčený":"spojení spadlo"+(error.Length>0?": "+error:"");
            // Po spojení, které běželo, už odpojení zapsal RunOnce (s délkou spojení).
            if(reason!=lastNoted && !wasUp) Note(locked?"zamceno":"nepripojeno",reason);
            lastNoted=reason;
            status=(locked?"Klíč k serveru je zamčený (ssh-agent ho nemá) – Odemknout klíč.":"Spojení se serverem spadlo"+(error.Length>0?": "+error:"")+".")+
                " Zkusím znovu za "+(locked?"15 s":pause<60?pause+" s":pause/60+" min")+". Nečtu od "+DownSince.ToString("d. M. HH:mm")+
                " – po připojení dočtu, co mezitím přibylo.";
            for(int i=0;i<(locked?15:pause)*10 && !stop;i++) Thread.Sleep(100);
            // Zamčený klíč: zkoušet často (jen lokální dotaz na agenta + krátké spojení), ať se hlídač po odemknutí chytí hned.
            pause=locked?15:Math.Min(300,pause*2);
        }
        Note("konec","hlídač zastaven");
    }

    struct Line { public string Text;public int Bytes; }

    // Jedno spojení: skript na serveru vypíše hlavičku „#ABYSSA značka začátek velikost příznak“ (před ní případně zbytek
    // starého souboru po rotaci) a pak sleduje log (tail -F). Vrací poslední řádek chybového výstupu ssh (důvod pádu);
    // wasUp = spojení se dostalo až ke čtení logu.
    string RunOnce(out bool wasUp) {
        wasUp=false;
        long tailBytes=learn?LearnBytes:0;
        string remote="sh -s abyssa "+path+" "+(mark.Length>0?mark:"-")+" "+offset+" "+catchUpBytes+" "+tailBytes;
        string args=(programArgs.Length>0?programArgs+" ":"")+
            "-o BatchMode=yes -o ConnectTimeout=15 -o ServerAliveInterval=30 -o ServerAliveCountMax=3 "+target+" \""+remote+"\"";
        var info=new ProcessStartInfo(program,args) {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true,
            StandardErrorEncoding=Encoding.UTF8
        };
        string lastError="";
        Process p;
        try { p=Process.Start(info); }
        catch(System.ComponentModel.Win32Exception ex) { return program+" nejde spustit ("+ex.Message+")"; }
        current=p;
        p.ErrorDataReceived+=(s,e) => {
            if(string.IsNullOrWhiteSpace(e.Data)) return;
            string err=e.Data.Trim();
            // tail -F hlásí rotaci na stderr („truncated“, „replaced“, „inaccessible“, „appeared“). Počítání bajtů by
            // od té chvíle nesedělo – ukončit a navázat znovu přes značku souboru (skript dočte starý soubor).
            if(err.StartsWith("tail:")) { rotated=true;try { if(!p.HasExited) p.Kill(); } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {} return; }
            lastError=err;
        };
        p.BeginErrorReadLine();
        // Skript jako UTF-8 bez BOM a s LF (sh by \r bral jako součást příkazu); stdin pak zavřít, ať sh skript dočte.
        try {
            var bytes=new UTF8Encoding(false).GetBytes(ServerScript.TrimStart().Replace("\r\n","\n"));
            p.StandardInput.BaseStream.Write(bytes,0,bytes.Length);
            p.StandardInput.Close();
        } catch(IOException) {}

        // Čtení řádků ve vlastním vlákně: hlavní smyčka tak může po 3 s ticha uzavřít poslední chybu. Čte se po bajtech,
        // aby místo v logu sedělo na bajt i u neplatného UTF-8 (StreamReader by bajty nepočítal).
        var lines=new BlockingCollection<Line>(100000);
        var reader=new Thread(() => {
            try {
                var stream=p.StandardOutput.BaseStream;
                var buf=new byte[65536];var part=new MemoryStream();int n;
                while((n=stream.Read(buf,0,buf.Length))>0) {
                    int start=0;
                    for(int i=0;i<n;i++) {
                        if(buf[i]!=(byte)'\n') continue;
                        part.Write(buf,start,i-start);start=i+1;
                        lines.Add(new Line { Text=Encoding.UTF8.GetString(part.GetBuffer(),0,(int)part.Length),Bytes=(int)part.Length+1 });
                        part.SetLength(0);
                    }
                    part.Write(buf,start,n-start);
                }
            } catch(IOException) {} catch(ObjectDisposedException) {} catch(InvalidOperationException) {}
            lines.CompleteAdding();
        }) { IsBackground=true,Name="Abyssa ssh čtení" };
        reader.Start();

        // Stav proudu: header = čeká se na hlavičku; old = čte se zbytek starého souboru (bez místa, do něj se nenavazuje).
        bool header=true,old=false,skipFirst=false;
        long seen=0,learnUntil=0,catchUntil=0,pendingStart=0,lastPosSent=-1,skipped=0,oldBytes=0;
        int linesSincePos=0;
        string flag="";
        DateTime connected=DateTime.MinValue,downFrom=DownSince;
        status="Připojuji se k "+target+"…";
        Action sendPos=delegate {
            long safe=parser.Pending?pendingStart:seen;
            if(safe==lastPosSent) return;
            lastPosSent=safe;linesSincePos=0;offset=safe;
            queue.Enqueue(new ProdTail.Item { Mark=mark,Pos=safe,Deploy=parser.LastDeployRevision });
        };
        while(!stop) {
            Line line;
            if(!lines.TryTake(out line,3000)) {
                if(lines.IsCompleted) break;
                if(header) continue;
                var rec=parser.Flush();
                if(rec!=null) queue.Enqueue(new ProdTail.Item { Record=rec,Learning=false,Mark=old?null:mark,Pos=seen,Deploy=parser.LastDeployRevision });
                if(!old) sendPos();
                continue;
            }
            string text=line.Text;
            if(header || old) {
                if(text.StartsWith("#ABYSSA-PRESKOCENO ")) { long b;if(long.TryParse(text.Substring(19).Trim(),out b)) skipped+=b;continue; }
                if(text.StartsWith("#ABYSSA-STARY-NENI")) { Note("rotace","starý soubor po rotaci nenalezen – část výpadku nejde dohledat");continue; }
                if(text.StartsWith("#ABYSSA-STARY-KONEC")) {
                    old=false;
                    var rec=parser.Flush();
                    if(rec!=null) queue.Enqueue(new ProdTail.Item { Record=rec,Learning=false,Deploy=parser.LastDeployRevision });
                    continue;
                }
                if(header && text.StartsWith("#ABYSSA-STARY ")) {
                    var f=text.Split(' ');long b;
                    if(f.Length>=2 && long.TryParse(f[1],out b)) oldBytes=b;
                    old=true;skipFirst=f.Length>=3 && f[2]=="pulka";
                    status="Dočítám starý log po rotaci ("+Megabytes(oldBytes)+")…";
                    continue;
                }
                if(header && text.StartsWith("#ABYSSA ")) {
                    var f=text.Split(' ');long start,size;
                    if(f.Length>=5 && long.TryParse(f[2],out start) && long.TryParse(f[3],out size)) {
                        header=false;wasUp=true;connected=DateTime.Now;
                        mark=f[1];flag=f[4];seen=start;pendingStart=start;
                        learnUntil=flag=="uceni"?size:0;
                        catchUntil=flag=="uceni" || flag=="konec"?0:size;
                        skipFirst=start>0 && (flag=="uceni" || flag=="preskoceno");
                        learn=false;   // po výpadku už se neučí znovu, jen navazuje
                        locked=false;
                        Interlocked.Exchange(ref downSinceTicks,0);
                        long behind=catchUntil>start?catchUntil-start:0;
                        string gap=downFrom>DateTime.MinValue && (connected-downFrom).TotalSeconds>=60?" · nečetl jsem "+Minutes(connected-downFrom):"";
                        Note("pripojeno",flag+gap+(behind+oldBytes>0?" · dočítám "+Megabytes(behind+oldBytes):"")+(skipped>0?" · PŘESKOČENO "+Megabytes(skipped)+" (nad strop dohanet)":""));
                        status=learnUntil>start?"Učím se známé chyby z konce logu…":behind>0?"Dočítám, co přibylo během výpadku ("+Megabytes(behind)+")…":"";
                        if(skipped>0) status="Výpadek byl delší než strop dohánění – "+Megabytes(skipped)+" logu přeskočeno (zápis v spojeni.log). "+status;
                        sendPos();
                        continue;
                    }
                }
                if(!old) continue;   // před hlavičkou nic jiného nečekáme
            }
            if(old) {
                if(skipFirst) { skipFirst=false;continue; }
                var r0=parser.Feed(text);
                if(r0!=null) queue.Enqueue(new ProdTail.Item { Record=r0,Learning=false,Deploy=parser.LastDeployRevision });
                continue;
            }
            long lineStart=seen;
            seen+=line.Bytes;
            bool learning=lineStart<learnUntil;
            if(learning && seen>=learnUntil) status="";
            if(catchUntil>0 && seen>=catchUntil) { catchUntil=0;if(!learning && skipped==0) status=""; }
            if(skipFirst) { skipFirst=false;pendingStart=seen;continue; }
            int startedBefore=parser.Started;
            var r=parser.Feed(text);
            if(parser.Started!=startedBefore) pendingStart=lineStart;   // tímhle řádkem začala nová chyba
            if(r!=null) {
                long safe=parser.Pending?pendingStart:seen;
                queue.Enqueue(new ProdTail.Item { Record=r,Learning=learning,Mark=mark,Pos=safe,Deploy=parser.LastDeployRevision });
                lastPosSent=safe;offset=safe;linesSincePos=0;
            }
            else if(++linesSincePos>=500) sendPos();
        }
        try { if(!p.HasExited) p.Kill(); p.WaitForExit(2000); } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
        // Rozepsaná chyba se při odpojení zahodí: uložené místo v logu ukazuje před ni, po připojení se přečte celá znovu.
        parser.Flush();
        current=null;
        if(wasUp) Note("odpojeno","spojení trvalo "+Minutes(DateTime.Now-connected)+(lastError.Length>0?": "+lastError:""));
        return lastError.Length>200?lastError.Substring(0,200):lastError;
    }
}
