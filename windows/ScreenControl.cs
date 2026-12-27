using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

// OVLÁDÁNÍ PODLE OBRAZOVKY (quest 196, 19. 12. 2026). Proč: Claude ovládá okna přes UI Automation (DesktopBridge.cs) –
// program sám popíše svá tlačítka a pole a Claude je „zmáčkne“ bokem, bez myši. Některé aplikace ale svůj obsah nepopíšou:
// desktopový WhatsApp je webová stránka (WebView2) uvnitř okna WinUI a UI Automation z něj vidí jen rámeček s tlačítky
// Minimalizovat/Zavřít. Chat ani hledání tam nejsou, takže zprávu nešlo napsat.
// Standardní řešení (tak to dělá i „computer use“ od Anthropicu a nástroje na automatizaci testů): Claude dostane OBRÁZEK
// okna, sám na něm najde, kam kliknout, a Abyssa pak klikne a píše opravdovou myší a klávesnicí (Windows SendInput) na
// souřadnice v tom obrázku. Funguje to v každé aplikaci, ale bere to myš a klávesnici – proto pojistky (uživatel je schválil
// kartou 19. 12. 2026):
//  • Vlastní vypínač „Ovládání podle obrazovky“ v menu Ovládání plochy (řádek „obrazovka = ano“ v ovladani.txt), výchozí
//    vypnuto, platí jen spolu s Plným ovládáním. Nouzová zkratka (Win+Alt+X) ho vypne a zastaví i rozběhnutou akci.
//  • Snímek jen cílového okna (ne celé obrazovky), bez karty; soubory auto-*.png se po hodině samy mažou.
//  • Před každou akcí červený štítek „Chvilku nesahej“ a čekání, až uživatel přestane hýbat myší a psát (UserQuiet).
//    Sáhne-li uživatel na myš nebo klávesu UPROSTŘED akce, akce se hned přeruší (nízkoúrovňový háček pozná skutečný vstup
//    od vstupu, který poslala Abyssa – Windows ho značí příznakem „injected“).
//  • Klik jen tam, kde je opravdu cílové okno (nic cizího ho nezakrývá) a jen když se okno od snímku nepohnulo. Sedí-li na tom
//    místě sama Abyssa, na okamžik kliku uhne (UncoverPoint).
//  • Drží-li okno otevřený dialog („Uložit jako“), nic se do okna nepošle: „zamcene“ a údaje dialogu (BlockingDialog).
//  • Záznam do ovladani-zaznam.tsv: akce a souřadnice, u psaní jen počet znaků (text bývá soukromý).
//  • Před platbou, odesláním zprávy/e-mailu někomu jinému než uživateli a mazáním se Claude ptá kartou (pravidlo v popisu
//    nástroje mcp__gothelper__screen v konektoru – Abyssa sama nepozná, co tlačítko znamená).
// Most: konektor zapíše obrazovka-<klíč>.txt (klient, složka session, "b"+base64 JSON žádosti), Abyssa odpoví .json.
partial class Abyssa {
    sealed class ScreenLease {
        public IntPtr Window;
        public uint Pid;
        public string Program,Owner,Token;
        public Bounds Frame;
        public double Scale;
        public int OriginX,OriginY;   // levý horní roh obrázku v opravdových pixelech okna (u zvětšeného výřezu ≠ 0)
        public DateTime Taken;
        public Dictionary<int,System.Drawing.Point> Marks=new Dictionary<int,System.Drawing.Point>();   // značka → bod v obrázku
    }
    volatile ScreenLease screenLease;
    bool screenControl;          // řádek „obrazovka = ano“ v ovladani.txt
    volatile int screenEpoch;    // roste při nouzové zastávce a změně režimu – rozběhnutá akce se tím zastaví
    bool screenBusy;
    IntPtr screenReturnTo;       // okno, kde uživatel pracoval před akcí; po chvíli klidu se mu vrátí dopředu
    DateTime screenLastAction=DateTime.MinValue,nextAutoShotCleanup=DateTime.MinValue;

    static bool ParseScreenFlag(string[] lines) {
        bool on=false;
        foreach(string line in lines) {
            string[] parts=line.Split(new[]{'='},2);
            if(parts.Length==2 && !line.TrimStart().StartsWith("#") && parts[0].Trim().ToLowerInvariant()=="obrazovka")
                on=parts[1].Trim().ToLowerInvariant()=="ano";
        }
        return on;
    }

    // Čte soubor pokaždé znovu (ruční úprava v Poznámkovém bloku i nouzová zastávka platí hned).
    bool ScreenAllowed() {
        if(!bridgeEnabled) return false;
        try {
            var lines=File.ReadAllLines(DesktopModePath);
            return ParseDesktopMode(lines)==DesktopMode.Full && ParseScreenFlag(lines);
        } catch(IOException) { return false; } catch(UnauthorizedAccessException) { return false; }
    }

    void SetScreenControl(bool on) {
        screenControl=on;screenEpoch++;
        if(!on) screenLease=null;
        SetDesktopMode(desktopMode);
        AuditDesktop("uzivatel","obrazovka",on?"zapnuto":"vypnuto");
        Say(on?T("Claude smí ovládat okna i myší a klávesnicí podle snímku. Když sáhneš na myš, zastaví se; {0} ho vypne.",StopHotkey):
            T("Ovládání podle obrazovky je vypnuté."));
    }

    static string ScreenVerb(string op) {
        switch(op) {
            case "snimek": return "fotí okno";
            case "klik": case "dvojklik": case "pravy_klik": return "kliká myší";
            case "psat": return "píše";
            case "klavesy": return "mačká klávesy";
            case "posun": return "posouvá";
            default: return op;
        }
    }

    // Called from PollDesktopBridge (once a second).
    void PollScreen() {
        if(DateTime.UtcNow>=nextAutoShotCleanup) { nextAutoShotCleanup=DateTime.UtcNow.AddMinutes(1);CleanAutoShots(); }
        ReturnFocusWhenIdle();
        foreach(string file in Directory.GetFiles(bridgeDir,"obrazovka-*.txt")) {
            string[] lines;
            try {
                if((DateTime.UtcNow-File.GetLastWriteTimeUtc(file)).TotalSeconds>30) { File.Delete(file);continue; }
                lines=new FileInfo(file).Length<=8192?File.ReadAllLines(file):new string[0];
                File.Delete(file);
            } catch(IOException) { continue; } catch(UnauthorizedAccessException) { continue; }
            string key=Path.GetFileNameWithoutExtension(file);
            string folder=lines.Length>1?lines[1].Trim():"";
            Dictionary<string,object> req=null;
            try {
                if(lines.Length==3 && lines[2].StartsWith("b"))
                    req=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(Convert.FromBase64String(lines[2].Substring(1))));
            } catch(Exception) { req=null; }
            if(req==null) { ScreenAnswer(key,folder,"?","vadna-zadost",null);continue; }
            if(!ScreenAllowed()) { ScreenAnswer(key,folder,Str(req,"akce"),"vypnuto",null);continue; }
            if(screenBusy || actionBusy) { ScreenAnswer(key,folder,Str(req,"akce"),"obsazeno",null);continue; }
            RunScreen(key,folder,lines[0].Trim(),req);
        }
    }

    static string Str(Dictionary<string,object> d,string k) { object v;return d.TryGetValue(k,out v) && v is string?(string)v:""; }
    static int Num(Dictionary<string,object> d,string k,int fallback) { object v;return d.TryGetValue(k,out v) && v is int?(int)v:fallback; }

    // log=false: akci už zapsal RunScreen (i se souřadnicemi).
    void ScreenAnswer(string key,string folder,string op,string result,Dictionary<string,object> data,bool log=true) {
        if(data==null) data=new Dictionary<string,object>();
        data["vysledek"]=result;
        WriteDesktopAnswer(key+".json",data);
        if(log) AuditDesktop(folder,"obrazovka",op+" "+result);
    }

    async void RunScreen(string key,string folder,string client,Dictionary<string,object> req) {
        screenBusy=true;
        string op=Str(req,"akce");
        var data=new Dictionary<string,object>();
        string result="nepovedlo",detail="";
        int epoch=screenEpoch;
        try {
            result=await System.Threading.Tasks.Task.Run(delegate {
                PerMonitorThread();
                return ScreenStep(op,client,req,data,epoch,out detail);
            });
        } catch(Exception ex) { RecordError("ovládání podle obrazovky",ex);result="nepovedlo"; }
        finally {
            screenBusy=false;
            if(op!="snimek") screenLastAction=DateTime.UtcNow;
            AuditDesktop(folder,"obrazovka",op+(detail.Length>0?" "+detail:"")+" "+result);
            ScreenAnswer(key,folder,op,result,data,false);
        }
    }

    // Souřadnice: vlákno počítá v opravdových pixelech každého monitoru (jinak by se na monitoru s jiným měřítkem než 100 %
    // klik posunul). SetThreadDpiAwarenessContext je ve Windows 10 1607+; na starších se nic nestane.
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    static void PerMonitorThread() { try { SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch(EntryPointNotFoundException) {} }

    string ScreenStep(string op,string client,Dictionary<string,object> req,Dictionary<string,object> data,int epoch,out string detail) {
        detail="";
        if(op=="snimek" && req.ContainsKey("oblast")) {
            // Zvětšení: výřez posledního snímku (souřadnice v tom obrázku) znovu vyfotí v plném rozlišení okna.
            var last=screenLease;
            if(last==null || last.Owner!=client || last.Token!=Str(req,"snimek") || (DateTime.UtcNow-last.Taken).TotalMinutes>10) return "stary-snimek";
            if(!InspectionTarget(last.Window,last.Pid,last.Program)) return "neexistuje";
            if(IsIconic(last.Window)) return "minimalizovane";
            if(!SameFrame(last)) return "posunuto";
            var area=req["oblast"] as Dictionary<string,object>;
            if(area==null) return "vadna-zadost";
            int ax=Num(area,"x",-1),ay=Num(area,"y",-1),aw=Num(area,"sirka",0),ah=Num(area,"vyska",0);
            if(ax<0 || ay<0 || aw<8 || ah<8) return "vadna-zadost";
            var real=new System.Drawing.Rectangle(last.OriginX+(int)(ax/last.Scale),last.OriginY+(int)(ay/last.Scale),
                (int)Math.Ceiling(aw/last.Scale),(int)Math.Ceiling(ah/last.Scale));
            real.Intersect(new System.Drawing.Rectangle(0,0,last.Frame.Right-last.Frame.Left,last.Frame.Bottom-last.Frame.Top));
            if(real.Width<4 || real.Height<4) return "mimo-okno";
            detail="oblast "+ax+","+ay+" "+aw+"×"+ah;
            ControlCue(last.Window,System.Windows.Rect.Empty,last.Program,ScreenVerb(op),false,3);
            return TakeLeaseShot(last.Window,last.Pid,last.Program,client,data,real,req)?"ok":"nepovedlo";
        }
        if(op=="snimek") {
            long handle;uint pid;
            string id=Str(req,"id"),program=Str(req,"program");
            if(!id.StartsWith("0x") || !long.TryParse(id.Substring(2),System.Globalization.NumberStyles.HexNumber,null,out handle) ||
               handle<=0 || !uint.TryParse(Num(req,"pid",0).ToString(),out pid) || pid==0) return "neexistuje";
            var h=new IntPtr(handle);
            if(!InspectionTarget(h,pid,program)) return "neexistuje";
            if(IsIconic(h)) return "minimalizovane";
            ControlCue(h,System.Windows.Rect.Empty,program,ScreenVerb(op),false,3);
            AddLock(data,h);
            return TakeLeaseShot(h,pid,program,client,data,null,req)?"ok":"nepovedlo";
        }
        var lease=screenLease;
        if(lease==null || lease.Owner!=client || lease.Token!=Str(req,"snimek") || (DateTime.UtcNow-lease.Taken).TotalMinutes>10) return "stary-snimek";
        if(!InspectionTarget(lease.Window,lease.Pid,lease.Program)) return "neexistuje";
        if(!SameFrame(lease)) return "posunuto";
        int x=Num(req,"x",-1),y=Num(req,"y",-1);
        bool pointed=op=="klik" || op=="dvojklik" || op=="pravy_klik" || op=="posun";
        if(pointed && req.ContainsKey("znacka")) {
            // Značka z posledního snímku s textem (cist/znacky) = střed řádku textu, který Claude vybral podle čísla.
            System.Drawing.Point mark;
            if(!lease.Marks.TryGetValue(Num(req,"znacka",-1),out mark)) return "neznama-znacka";
            x=mark.X;y=mark.Y;
        }
        int sx=0,sy=0;
        if(pointed) {
            if(x<0 || y<0) return "vadna-zadost";
            sx=lease.Frame.Left+lease.OriginX+(int)Math.Round(x/lease.Scale);sy=lease.Frame.Top+lease.OriginY+(int)Math.Round(y/lease.Scale);
            if(sx>=lease.Frame.Right || sy>=lease.Frame.Bottom) return "mimo-okno";
            detail=x+","+y;
        }
        string text=Str(req,"text"),keys=Str(req,"klavesy");
        List<ushort[]> combo=null;
        if(op=="psat") {
            if(text.Length==0 || text.Length>1000 || text.Any(char.IsControl)) return "vadna-zadost";
            detail=text.Length+" znaků";
        } else if(op=="klavesy") {
            combo=ParseKeyCombo(keys);
            if(combo==null) return "vadna-zadost";
            detail=keys;
        } else if(op=="posun") {
            string dir=Str(req,"smer");
            if(dir!="up" && dir!="down") return "vadna-zadost";
            detail+=" "+dir+"×"+Math.Max(1,Math.Min(10,Num(req,"kroky",3)));
        } else if(!pointed) return "vadna-zadost";

        if(!IsWindowEnabled(lease.Window)) { AddLock(data,lease.Window);return "zamcene"; }
        // Bere myš a klávesnici: červený štítek, počkat na klid, okno dopředu.
        ControlCue(lease.Window,System.Windows.Rect.Empty,lease.Program,ScreenVerb(op),true,6);
        if(!UserQuiet()) return "zaneprazdnen";
        Func<bool> alive=delegate {
            return epoch==screenEpoch && !userTouched && screenLease==lease && GetForegroundWindow()==lease.Window &&
                IsWindowEnabled(lease.Window) && ScreenAllowed();
        };
        // Proč se akce zastavila. „zamcene“: dialog se otevřel až během ní (část už mohla projít).
        Func<string> stopped=delegate {
            if(userTouched) return "preruseno";
            if(IsWindowEnabled(lease.Window)) return "vypnuto";
            AddLock(data,lease.Window);data["behem"]=true;return "zamcene";
        };
        IntPtr before=GetForegroundWindow();
        if(before!=lease.Window) {
            if(!ActivateWindow(lease.Window)) return "nepovedlo";
            if(screenReturnTo==IntPtr.Zero && before!=IntPtr.Zero && Owner(before)!=ownPid && IsWindowEnabled(before)) screenReturnTo=before;
            System.Threading.Thread.Sleep(120);
        }
        if(!SameFrame(lease)) return "posunuto";
        var aside=new List<OwnCover>();   // vlastní okna, která na dobu akce uhnula
        userTouched=false;
        witch.Dispatcher.Invoke(new Action(InstallInputGuard));
        CursorPoint cursor;GetCursorPos(out cursor);
        try {
            if(!alive()) return stopped();
            if(pointed && !UncoverPoint(sx,sy,lease.Window,ownPid,aside)) return "zakryto";
            switch(op) {
                case "klik": case "dvojklik": case "pravy_klik": {
                    SetCursorPos(sx,sy);System.Threading.Thread.Sleep(40);
                    if(!UncoverPoint(sx,sy,lease.Window,ownPid,aside)) return "zakryto";   // Abyssa chodí: mohla sem mezitím dojít
                    uint down=op=="pravy_klik"?0x0008u:0x0002u,up=op=="pravy_klik"?0x0010u:0x0004u;
                    for(int i=0;i<(op=="dvojklik"?2:1);i++) {
                        if(!alive()) return stopped();
                        Send(MouseEvent(down,0),MouseEvent(up,0));
                        System.Threading.Thread.Sleep(60);
                    }
                    break;
                }
                case "posun": {
                    SetCursorPos(sx,sy);System.Threading.Thread.Sleep(40);
                    int steps=Math.Max(1,Math.Min(10,Num(req,"kroky",3)));
                    for(int i=0;i<steps;i++) {
                        if(!alive()) return stopped();
                        // Po prvním kroku už „nic se nestalo“ neplatí: skončit dřív, nový snímek ukáže, kam se došlo.
                        if(!UncoverPoint(sx,sy,lease.Window,ownPid,aside)) { if(i==0) return "zakryto"; break; }
                        Send(MouseEvent(0x0800,Str(req,"smer")=="up"?120:-120));
                        System.Threading.Thread.Sleep(50);
                    }
                    break;
                }
                case "psat":
                    // Po znacích a s kontrolou mezi nimi: sáhne-li uživatel na klávesnici, zbytek se nepošle.
                    foreach(char ch in text) {
                        if(!alive()) return stopped();
                        Send(KeyEvent(0,ch,4),KeyEvent(0,ch,4|2));
                        System.Threading.Thread.Sleep(6);
                    }
                    break;
                case "klavesy": {
                    var downs=new List<Input>();var ups=new List<Input>();
                    foreach(var k in combo) { downs.Add(KeyEvent(k[0],0,k[1]));ups.Insert(0,KeyEvent(k[0],0,k[1]|2u)); }
                    if(!alive()) return stopped();
                    Send(downs.Concat(ups).ToArray());
                    break;
                }
            }
        } finally {
            CoverBack(aside);
            witch.Dispatcher.Invoke(new Action(RemoveInputGuard));
            // Kurzor zpátky tam, kde ho uživatel nechal (jen po kliku; při přerušení ho drží on sám).
            if(pointed && !userTouched) SetCursorPos(cursor.X,cursor.Y);
        }
        if(userTouched) return "preruseno";
        if(!(req.ContainsKey("po") && false.Equals(req["po"]))) {
            System.Threading.Thread.Sleep(500);   // aplikace musí stihnout překreslit
            if(!IsIconic(lease.Window)) TakeLeaseShot(lease.Window,lease.Pid,lease.Program,client,data,null,req);
        } else data["snimek"]=lease.Token;
        AddLock(data,lease.Window);   // otevřel klik dialog? Říct to hned, na snímku okna vidět není
        return "ok";
    }

    bool SameFrame(ScreenLease lease) {
        Bounds now;
        if(!WindowFrame(lease.Window,out now)) return false;
        return now.Left==lease.Frame.Left && now.Top==lease.Frame.Top && now.Right==lease.Frame.Right && now.Bottom==lease.Frame.Bottom;
    }
    static bool WindowFrame(IntPtr h,out Bounds frame) {
        if(DwmGetWindowAttribute(h,9,out frame,Marshal.SizeOf(typeof(Bounds)))==0) return frame.Right>frame.Left && frame.Bottom>frame.Top;
        return GetWindowRect(h,out frame) && frame.Right>frame.Left && frame.Bottom>frame.Top;
    }

    // Leží bod opravdu na cílovém okně? (Ne na jiném okně přes něj – Abyssin štítek se dá proklikat, ten se nepočítá.)
    static bool PointOnWindow(int x,int y,IntPtr window) {
        IntPtr hit=WindowFromPoint(new CursorPoint { X=x,Y=y });
        return hit!=IntPtr.Zero && GetAncestor(hit,2)==window;   // GA_ROOT
    }

    // Abyssa si nesmí zaclánět sama (quest:252, 27. 12. 2026): seděla nad ovládaným oknem a klik skončil „zakryto“ kvůli ní.
    // Uhne jen to její okno, které na místě kliku opravdu leží, a jen na dobu akce (desetiny sekundy). Cizí okno zůstává
    // překážkou – do něj se neklikne. Dva druhy vlastních oken:
    //  • postava, karty, bubliny (průsvitná okna, WS_EX_LAYERED) → nechají se proklikat (WS_EX_TRANSPARENT), na obrazovce
    //    se nic nezmění;
    //  • pult a jiná běžná okna držená navrchu → prokliknout nejdou, schovají se na okamžik pod ovládané okno.
    // CoverBack (vždy ve finally) vrátí obojí zpátky.
    struct OwnCover { public IntPtr Window,Above;public bool Lowered; }   // Above = co leželo těsně nad ním
    static bool UncoverPoint(int x,int y,IntPtr window,uint own,List<OwnCover> aside) {
        for(int i=0;i<12;i++) {
            if(PointOnWindow(x,y,window)) return true;
            IntPtr top=GetAncestor(WindowFromPoint(new CursorPoint { X=x,Y=y }),2);
            if(top==IntPtr.Zero || Owner(top)!=own || aside.Any(a => a.Window==top)) return false;
            int style=ReadStyle(top,-20);
            bool layered=(style&0x80000)!=0;
            IntPtr above=GetWindow(top,3);   // GW_HWNDPREV
            if(layered) WriteStyle(top,-20,style|0x20);
            // 0x13 = beze změny velikosti a místa, bez braní klávesnice; vložení za okno, které navrchu není, zruší i „navrchu“.
            else if((style&0x8)==0 || !SetWindowPos(top,window,0,0,0,0,0x13)) return false;
            aside.Add(new OwnCover { Window=top,Above=above,Lowered=!layered });
        }
        return false;
    }
    static void CoverBack(List<OwnCover> aside) {
        for(int i=aside.Count-1;i>=0;i--) {
            if(!IsWindow(aside[i].Window)) continue;
            if(aside[i].Lowered) {
                // Zpátky navrchu a hned pod okno, pod kterým předtím bylo – jinak by pult zakryl postavu.
                SetWindowPos(aside[i].Window,new IntPtr(-1),0,0,0,0,0x13);
                IntPtr above=aside[i].Above;
                if(above!=IntPtr.Zero && IsWindow(above) && (ReadStyle(above,-20)&0x8)!=0) SetWindowPos(aside[i].Window,above,0,0,0,0,0x13);
            }
            else WriteStyle(aside[i].Window,-20,ReadStyle(aside[i].Window,-20)&~0x20);
        }
        aside.Clear();
    }

    // Snímek okna pro Clauda, zmenšený na nejvýš 1280×1000 (víc pixelů = víc tokenů a model stejně pracuje se zmenšeninou).
    // Souřadnice, které Claude pošle, jsou v tomhle zmenšeném obrázku; Scale a Origin je převedou zpátky.
    // region = výřez v pixelech okna (zvětšení, „oblast“): malý výřez se zvětší až 2× – drobné písmo je pak čitelné.
    // req.cist / req.znacky: přečíst text (ScreenOcr.cs) a vrátit řádky s čísly; znacky je navíc nakreslí do obrázku.
    bool TakeLeaseShot(IntPtr h,uint pid,string program,string client,Dictionary<string,object> data,
                       System.Drawing.Rectangle? region,Dictionary<string,object> req) {
        Bounds frame;
        if(!WindowFrame(h,out frame)) return false;
        bool read=Flag(req,"cist") || Flag(req,"znacky"),draw=Flag(req,"znacky");
        string name="auto-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".png";
        using(var full=CaptureWindow(h,frame)) {
            if(full==null) return false;
            var cut=region??new System.Drawing.Rectangle(0,0,full.Width,full.Height);
            cut.Intersect(new System.Drawing.Rectangle(0,0,full.Width,full.Height));
            if(cut.Width<1 || cut.Height<1) return false;
            using(var part=full.Clone(cut,full.PixelFormat)) {
                double scale=Math.Min(region==null?1.0:2.0,Math.Min(1280.0/cut.Width,1000.0/cut.Height));
                int sw=Math.Max(1,(int)Math.Round(cut.Width*scale)),sh=Math.Max(1,(int)Math.Round(cut.Height*scale));
                List<OcrLine> lines=null;
                if(read) { try { lines=ReadText(part); } catch(Exception ex) { RecordError("čtení textu ze snímku",ex);lines=null; } }
                var lease=new ScreenLease {Window=h,Pid=pid,Program=program,Owner=client,Frame=frame,Scale=scale,
                    OriginX=cut.X,OriginY=cut.Y,Token=Guid.NewGuid().ToString("N"),Taken=DateTime.UtcNow};
                Directory.CreateDirectory(shotDir);
                using(var small=new System.Drawing.Bitmap(sw,sh))
                using(var g=System.Drawing.Graphics.FromImage(small)) {
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(part,0,0,sw,sh);
                    if(lines!=null) {
                        var found=new List<object>();
                        int n=0;
                        foreach(var line in lines.Take(250)) {
                            n++;
                            var box=new System.Drawing.Rectangle((int)(line.Box.X*scale),(int)(line.Box.Y*scale),
                                Math.Max(1,(int)(line.Box.Width*scale)),Math.Max(1,(int)(line.Box.Height*scale)));
                            var mid=new System.Drawing.Point(box.X+box.Width/2,box.Y+box.Height/2);
                            lease.Marks[n]=mid;
                            found.Add(new Dictionary<string,object> { {"n",n},{"t",line.Text.Length>200?line.Text.Substring(0,200):line.Text},
                                {"x",mid.X},{"y",mid.Y} });
                            if(draw) DrawMark(g,box,n);
                        }
                        data["text"]=found;
                    } else if(read) data["text"]="nedostupne";
                    small.Save(Path.Combine(shotDir,name),System.Drawing.Imaging.ImageFormat.Png);
                }
                screenLease=lease;
                data["snimek"]=lease.Token;data["soubor"]=name;data["sirka"]=sw;data["vyska"]=sh;
                data["meritko"]=Math.Round(scale,4);
                if(region!=null) data["oblast"]=true;
                return true;
            }
        }
    }

    // Značka: tenký rámeček kolem řádku a číslo v rohu (žlutá s černou = čitelné na světlém i tmavém pozadí).
    // Tak to dělají agenti nad obrazovkou („set-of-marks“): model řekne číslo místo souřadnic a míň se splete.
    static void DrawMark(System.Drawing.Graphics g,System.Drawing.Rectangle box,int n) {
        using(var pen=new System.Drawing.Pen(System.Drawing.Color.FromArgb(200,255,140,0),1))
            g.DrawRectangle(pen,box);
        using(var font=new System.Drawing.Font("Segoe UI",11f,System.Drawing.FontStyle.Bold,System.Drawing.GraphicsUnit.Pixel)) {
            string label=n.ToString();
            var size=g.MeasureString(label,font);
            float lx=Math.Max(0,box.X-size.Width-1),ly=Math.Max(0,box.Y-1);
            g.FillRectangle(System.Drawing.Brushes.Yellow,lx,ly,size.Width,size.Height);
            g.DrawString(label,font,System.Drawing.Brushes.Black,lx,ly);
        }
    }

    // PrintWindow s „celým obsahem“ nakreslí i okna s DirectComposition (WinUI, WebView2, Chrome) bez toho, co leží přes ně.
    // Některá okna ale vrátí prázdný (jednobarevný) obrázek – pak, je-li okno vpředu a nic ho nezakrývá, kopie z obrazovky.
    // Prázdnotu nejdřív odhadne rychlá mřížka bodů (Uniform). Okno s pár řádky textu na bílé se do ní ale nemusí trefit, a dokud
    // rozhodovala sama, Abyssa ho na pozadí odmítla vyfotit (quest:251, 27. 12. 2026). Proto má poslední slovo HasContent:
    // projde celý vnitřek okna, a najde-li v něm cokoli nakresleného, obrázek z PrintWindow platí.
    static System.Drawing.Bitmap CaptureWindow(IntPtr h,Bounds frame) {
        System.Drawing.Bitmap sparse=null;
        Bounds rect;
        if(!GetWindowRect(h,out rect)) return null;
        int w=rect.Right-rect.Left,hgt=rect.Bottom-rect.Top;
        var crop=new System.Drawing.Rectangle(frame.Left-rect.Left,frame.Top-rect.Top,frame.Right-frame.Left,frame.Bottom-frame.Top);
        crop.Intersect(new System.Drawing.Rectangle(0,0,w,hgt));
        if(w>0 && hgt>0 && crop.Width>0 && crop.Height>0) {
            using(var whole=new System.Drawing.Bitmap(w,hgt)) {
                bool ok;
                using(var g=System.Drawing.Graphics.FromImage(whole)) { IntPtr dc=g.GetHdc();ok=PrintWindow(h,dc,2);g.ReleaseHdc(dc); }
                if(ok) {
                    var part=whole.Clone(crop,whole.PixelFormat);
                    if(!Uniform(part)) return part;
                    if(HasContent(part,InsideOf(h,frame))) sparse=part; else part.Dispose();
                }
            }
        }
        int fw=frame.Right-frame.Left,fh=frame.Bottom-frame.Top;
        if(GetForegroundWindow()!=h || !PointOnWindow(frame.Left+fw/2,frame.Top+fh/2,h)) return sparse;
        if(sparse!=null) sparse.Dispose();
        var shot=new System.Drawing.Bitmap(fw,fh);
        using(var g=System.Drawing.Graphics.FromImage(shot)) g.CopyFromScreen(frame.Left,frame.Top,0,0,new System.Drawing.Size(fw,fh));
        return shot;
    }
    static bool Uniform(System.Drawing.Bitmap b) {
        var first=b.GetPixel(b.Width/2,b.Height/2);
        for(int i=1;i<10;i++) for(int j=1;j<10;j++)
            if(b.GetPixel(b.Width*i/10,b.Height*j/10)!=first) return false;
        return true;
    }

    // Vnitřek okna (bez titulku a rámečku) v souřadnicích snímku: titulek je nakreslený i u okna, jehož obsah chybí.
    static System.Drawing.Rectangle InsideOf(IntPtr h,Bounds frame) {
        Bounds client;
        var corner=new CursorPoint();
        if(!GetClientRect(h,out client) || !ClientToScreen(h,ref corner)) return System.Drawing.Rectangle.Empty;
        return new System.Drawing.Rectangle(corner.X-frame.Left,corner.Y-frame.Top,client.Right-client.Left,client.Bottom-client.Top);
    }
    // Je v oblasti aspoň jeden bod jiné barvy než její levý horní roh? Průhlednost se nepočítá (PrintWindow ji nechává náhodnou).
    static bool HasContent(System.Drawing.Bitmap b,System.Drawing.Rectangle area) {
        area.Intersect(new System.Drawing.Rectangle(0,0,b.Width,b.Height));
        if(area.Width<1 || area.Height<1) return false;
        var bits=b.LockBits(area,System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try {
            var row=new int[area.Width];
            int first=0;
            for(int y=0;y<area.Height;y++) {
                Marshal.Copy(new IntPtr(bits.Scan0.ToInt64()+(long)y*bits.Stride),row,0,row.Length);
                if(y==0) first=row[0]&0xFFFFFF;
                foreach(int color in row) if((color&0xFFFFFF)!=first) return true;
            }
            return false;
        } finally { b.UnlockBits(bits); }
    }

    void CleanAutoShots() {
        try {
            if(!Directory.Exists(shotDir)) return;
            foreach(var old in Directory.GetFiles(shotDir,"auto-*.png").Where(f => DateTime.Now-File.GetLastWriteTime(f)>TimeSpan.FromHours(1)))
                try { File.Delete(old); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    // Po sérii akcí (5 s bez další) vrátit uživateli dopředu okno, ve kterém pracoval – jen když od té doby na nic nesáhl
    // a cílové okno je pořád vpředu (jinak už si fokus řídí sám).
    void ReturnFocusWhenIdle() {
        if(screenReturnTo==IntPtr.Zero || screenBusy || (DateTime.UtcNow-screenLastAction).TotalSeconds<5) return;
        IntPtr back=screenReturnTo;screenReturnTo=IntPtr.Zero;
        var lease=screenLease;
        if(lease==null || GetForegroundWindow()!=lease.Window || !IsWindow(back) || !IsWindowEnabled(back)) return;
        if(UserIdleMs()<(DateTime.UtcNow-screenLastAction).TotalMilliseconds-300) return;
        ActivateWindow(back);
    }

    // Klávesová zkratka „ctrl+f“, „enter“, „shift+tab“… → [vk, příznak extended]. null = neznámá klávesa.
    static List<ushort[]> ParseKeyCombo(string combo) {
        if(string.IsNullOrEmpty(combo) || combo.Length>40) return null;
        var parts=combo.ToLowerInvariant().Split('+');
        var keys=new List<ushort[]>();
        for(int i=0;i<parts.Length;i++) {
            string p=parts[i].Trim();
            ushort vk=0;uint ext=0;
            switch(p) {
                case "ctrl": case "control": vk=0x11;break;
                case "alt": vk=0x12;break;
                case "shift": vk=0x10;break;
                case "win": vk=0x5B;ext=1;break;
                case "enter": case "return": vk=0x0D;break;
                case "tab": vk=0x09;break;
                case "esc": case "escape": vk=0x1B;break;
                case "backspace": vk=0x08;break;
                case "delete": case "del": vk=0x2E;ext=1;break;
                case "space": vk=0x20;break;
                case "up": vk=0x26;ext=1;break;
                case "down": vk=0x28;ext=1;break;
                case "left": vk=0x25;ext=1;break;
                case "right": vk=0x27;ext=1;break;
                case "home": vk=0x24;ext=1;break;
                case "end": vk=0x23;ext=1;break;
                case "pageup": vk=0x21;ext=1;break;
                case "pagedown": vk=0x22;ext=1;break;
                default:
                    if(p.Length==1 && ((p[0]>='a' && p[0]<='z') || (p[0]>='0' && p[0]<='9'))) vk=(ushort)char.ToUpperInvariant(p[0]);
                    else if(p.Length>=2 && p.Length<=3 && p[0]=='f') { int n;if(int.TryParse(p.Substring(1),out n) && n>=1 && n<=12) vk=(ushort)(0x6F+n); }
                    break;
            }
            if(vk==0) return null;
            bool modifier=vk==0x11 || vk==0x12 || vk==0x10 || vk==0x5B;
            if(modifier!=(i<parts.Length-1)) return null;   // modifikátory jen před klávesou, klávesa jen poslední
            keys.Add(new ushort[]{vk,(ushort)ext});
        }
        return keys;
    }

    // ---- Myš ----
    struct CursorPoint { public int X,Y; }
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out CursorPoint p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(CursorPoint p);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Bounds r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref CursorPoint p);
    static Input MouseEvent(uint flags,int data) {
        var i=new Input { Type=0 };i.U.Mouse=new MouseInputSize { Flags=flags,Data=unchecked((uint)data) };return i;
    }

    // ---- Pojistka „sáhl jsem na myš“: nízkoúrovňové háčky jen po dobu akce ----
    // Windows u vstupu, který poslal program (SendInput), nastaví příznak injected (bit 0 u klávesnice, bit 0 u myši).
    // Cokoli bez něj je uživatelova ruka → userTouched, akce skončí po nejbližším kroku.
    delegate IntPtr HookProc(int code,IntPtr wParam,IntPtr lParam);
    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int id,HookProc proc,IntPtr module,uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr wParam,IntPtr lParam);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
    volatile bool userTouched;
    IntPtr keyHook,mouseHook;
    HookProc keyHookProc,mouseHookProc;   // drží delegáty naživu, jinak by je sebral GC a Windows by volal do prázdna

    void InstallInputGuard() {
        RemoveInputGuard();
        keyHookProc=delegate(int code,IntPtr w,IntPtr l) {
            if(code>=0 && (Marshal.ReadInt32(l,8)&0x10)==0) userTouched=true;   // KBDLLHOOKSTRUCT.flags, LLKHF_INJECTED
            return CallNextHookEx(keyHook,code,w,l);
        };
        mouseHookProc=delegate(int code,IntPtr w,IntPtr l) {
            if(code>=0 && (Marshal.ReadInt32(l,12)&0x01)==0) userTouched=true;  // MSLLHOOKSTRUCT.flags, LLMHF_INJECTED
            return CallNextHookEx(mouseHook,code,w,l);
        };
        IntPtr module=GetModuleHandle(null);
        keyHook=SetWindowsHookEx(13,keyHookProc,module,0);      // WH_KEYBOARD_LL
        mouseHook=SetWindowsHookEx(14,mouseHookProc,module,0);  // WH_MOUSE_LL
    }
    void RemoveInputGuard() {
        if(keyHook!=IntPtr.Zero) { UnhookWindowsHookEx(keyHook);keyHook=IntPtr.Zero; }
        if(mouseHook!=IntPtr.Zero) { UnhookWindowsHookEx(mouseHook);mouseHook=IntPtr.Zero; }
    }
}
