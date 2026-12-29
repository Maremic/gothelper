using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Tým po LAN (rozhodnutí 3. 12. 2026): Abyssy kolegů ve firemní síti si navzájem ukazují, jak kdo pracuje s Claudem.
// Má to být přehled a hra, ne hodnocení („za kredity hodnotit nechci, to je stupidní“). Proto žebříček nemá
// jedno pořadí, ale několik kategorií, a u každé ukazuje i průměr týmu.
//
// Zásady (rozhodl rozhodnutí 3. 12. 2026):
// - Žádná „hlavní“ Abyssa: všechny jsou si rovné. Přehled vidí každý, kdo sám sdílí (i uživatele), a kartu se žebříčkem
//   nebo ťuknutí může poslat kdokoli. Kdo nesdílí, nic neposílá a nic nevidí.
// - Sdílení si zapíná každý sám (výchozí je vypnuto), na žebříčku je pod přezdívkou.
// - Jen po místní síti (UDP broadcast, port TeamPort), nikdy na internet ani na web. Posílají se jen čísla:
//   přezdívka, počet session, kolik jich pracuje/čeká, pomocníci, % limitů a souhrn za 7 dní. Žádný kód, zadání,
//   názvy složek ani snímky. Co přesně odchází, ukáže položka „Co Abyssa posílá“.
// - Každá zpráva je podepsaná týmovým klíčem (HMAC-SHA256): cizí počítač v síti bez klíče nic nepodvrhne ani nepřečte
//   jako platné. Klíč je v %LOCALAPPDATA%\Gothelper\tym-klic.txt, první člověk ho vytvoří a pošle ostatním.
//
// Proč vlastní UDP a ne hotová služba: v síti není žádný server a web uživatel pro tohle nechce; broadcast najde
// kolegy bez nastavování adres. Windows se při prvním zapnutí zeptá na povolení ve firewallu (stačí „Soukromá síť“).
//
// Statistiky sbírá každá Abyssa sama u sebe, jednou za minutu (tym-statistiky.txt, 30 dní):
// minuty, kdy aspoň jeden Claude pracoval, součet souběžně běžících Claudů (session + pomocníci), nejvíc naráz,
// dokončené úkoly (hotové odpovědi) a nejdelší blok, kdy Claude pracoval bez přestávky delší než 5 minut.
partial class Abyssa {
    const int TeamPort=47613, TeamSendSeconds=30, TeamOnlineSeconds=120, TeamDaysKept=30;
    static readonly string teamFolder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper");
    static readonly string teamSharePath=Path.Combine(teamFolder,"tym-sdilet.txt"),teamNickPath=Path.Combine(teamFolder,"tym-prezdivka.txt"),
        teamKeyPath=Path.Combine(teamFolder,"tym-klic.txt"),teamIdPath=Path.Combine(teamFolder,"tym-id.txt"),teamStatsPath=Path.Combine(teamFolder,"tym-statistiky.txt");

    sealed class TeamDay { public string Date; public int Active,MaxPar,Done,Focus,Human,HumanFocus; public long ParSum; }
    sealed class TeamPeer { public string Id,Nick; public DateTime Seen; public Dictionary<string,string> F=new Dictionary<string,string>(); }

    readonly List<TeamDay> teamDays=new List<TeamDay>();
    readonly Dictionary<string,TeamPeer> teamPeers=new Dictionary<string,TeamPeer>();
    readonly HashSet<string> teamSeen=new HashSet<string>();
    readonly Queue<string> teamSeenOrder=new Queue<string>();
    bool teamLoaded, teamSharing;
    string teamNick="", teamKey, teamId, teamLastPacket="";
    volatile UdpClient teamUdp;
    double nextTeamSample, nextTeamSend;
    int focusRun, focusGap, humanRun, humanGap;
    List<IPAddress> teamTargets;
    double teamTargetsUntil;

    // ---- nastavení ----
    void LoadTeam() {
        if(teamLoaded) return;
        teamLoaded=true;
        teamSharing=ReadSetting(teamSharePath)=="1";
        teamNick=ReadSetting(teamNickPath)??"";
        teamKey=ReadSetting(teamKeyPath);
        if(teamKey!=null && teamKey.Length<16) teamKey=null;
        teamId=ReadSetting(teamIdPath);
        if(string.IsNullOrEmpty(teamId)) { teamId=Guid.NewGuid().ToString("N").Substring(0,12);WriteSetting(teamIdPath,teamId); }
        LoadTeamDays();
        if(teamSharing) StartTeam();
    }
    static string ReadSetting(string path) {
        try { return File.Exists(path)?File.ReadAllText(path).Trim():null; } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return null;
    }
    static void WriteSetting(string path,string value) {
        try { Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,value); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    // Krátký otisk klíče: kolegové si porovnají 6 znaků, jestli mají stejný klíč (celý klíč se nikde neukazuje).
    string KeyPrint() { return teamKey==null?"žádný":Sign("otisk").Substring(0,6); }

    void SetTeamSharing(bool on) {
        if(on) {
            if(teamKey==null) {
                var answer=Forms.MessageBox.Show("Abyssy v týmu se poznají podle společného týmového klíče.\n\n"+
                    "Ano = vytvořit nový klíč (jsi první v týmu; zkopíruje se do schránky a pošleš ho kolegům)\n"+
                    "Ne = vložit klíč od kolegy ze schránky","Abyssa · týmový klíč",Forms.MessageBoxButtons.YesNoCancel,Forms.MessageBoxIcon.Question);
                if(answer==Forms.DialogResult.Yes) NewTeamKey();
                else if(answer==Forms.DialogResult.No) PasteTeamKey();
                if(teamKey==null) return;
            }
            if(teamNick.Length==0) {
                AskLine("Abyssa · přezdívka v týmu","Pod jakou přezdívkou tě uvidí kolegové na žebříčku?\nPosílají se jen čísla (session, pomocníci, % limitů, souhrn za 7 dní), nic z kódu ani zadání.","",
                    delegate(string nick) { teamNick=CleanNick(nick);WriteSetting(teamNickPath,teamNick);if(teamNick.Length>0) SetTeamSharing(true); });
                return;
            }
        }
        teamSharing=on;
        WriteSetting(teamSharePath,on?"1":"0");
        if(on) { StartTeam();if(witch.IsVisible) Say("Sdílím s týmem jako "+teamNick+"."); }
        else { LeaveTeam();if(witch.IsVisible) Say("Sdílení s týmem vypnuto."); }
    }
    static string CleanNick(string nick) {
        nick=new string((nick??"").Where(c => !char.IsControl(c) && c!='=').ToArray()).Trim();
        return nick.Length>24?nick.Substring(0,24):nick;
    }
    void NewTeamKey() {
        var bytes=new byte[24];
        using(var rng=RandomNumberGenerator.Create()) rng.GetBytes(bytes);
        teamKey=Convert.ToBase64String(bytes).Replace('+','-').Replace('/','_');
        WriteSetting(teamKeyPath,teamKey);
        CopyTeamKey();
        RestartTeam();
    }
    void PasteTeamKey() {
        string text=Forms.Clipboard.ContainsText()?Forms.Clipboard.GetText().Trim():"";
        if(text.Length<16 || text.Length>200 || text.Any(char.IsWhiteSpace)) { Forms.MessageBox.Show("Ve schránce není týmový klíč (zkopíruj ho od kolegy a zkus znovu).","Abyssa");return; }
        teamKey=text;
        WriteSetting(teamKeyPath,teamKey);
        RestartTeam();
        if(witch.IsVisible) Say("Klíč vložen, otisk "+KeyPrint()+".");
    }
    void CopyTeamKey() {
        if(teamKey==null) return;
        try { Forms.Clipboard.SetText(teamKey); } catch(System.Runtime.InteropServices.ExternalException) {}
        if(witch.IsVisible) Say("Klíč je ve schránce (otisk "+KeyPrint()+"). Pošli ho kolegům.");
    }
    void RestartTeam() { if(teamUdp!=null) { StopTeam();StartTeam(); } }

    // ---- statistiky (každá Abyssa jen u sebe) ----
    void LoadTeamDays() {
        teamDays.Clear();
        try {
            if(!File.Exists(teamStatsPath)) return;
            foreach(string line in File.ReadAllLines(teamStatsPath)) {
                string[] p=line.Split('\t');
                int a,m,d,f;long s;
                if(p.Length<6 || !int.TryParse(p[1],out a) || !long.TryParse(p[2],out s) || !int.TryParse(p[3],out m) || !int.TryParse(p[4],out d) || !int.TryParse(p[5],out f)) continue;
                // Sloupce 7–8 (práce člověka) přibyly později; starší řádky je nemají.
                int hu=0,hf=0;
                if(p.Length>=8) { int.TryParse(p[6],out hu);int.TryParse(p[7],out hf); }
                teamDays.Add(new TeamDay { Date=p[0],Active=a,ParSum=s,MaxPar=m,Done=d,Focus=f,Human=hu,HumanFocus=hf });
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void SaveTeamDays() {
        string cutoff=DateTime.Today.AddDays(-TeamDaysKept).ToString("yyyy-MM-dd");
        teamDays.RemoveAll(d => string.CompareOrdinal(d.Date,cutoff)<0);
        WriteSetting(teamStatsPath,string.Join("\n",teamDays.Select(d => d.Date+"\t"+d.Active+"\t"+d.ParSum+"\t"+d.MaxPar+"\t"+d.Done+"\t"+d.Focus+"\t"+d.Human+"\t"+d.HumanFocus)));
    }
    TeamDay Today() {
        string date=DateTime.Today.ToString("yyyy-MM-dd");
        var day=teamDays.FirstOrDefault(d => d.Date==date);
        if(day==null) { day=new TeamDay { Date=date };teamDays.Add(day); }
        return day;
    }
    // Volá se z PollBridge (každou sekundu); vzorek se bere jednou za minutu.
    void TeamFrame() {
        LoadTeam();
        if(Now>=nextTeamSample) {
            nextTeamSample=Now+60;
            int working=sessions.Values.Count(s => s.State=="working" || s.State=="background");
            int running=working+sessions.Values.Sum(s => s.Children);
            var day=Today();
            if(working>0) {
                day.Active++;day.ParSum+=running;day.MaxPar=Math.Max(day.MaxPar,running);
                // Krátká pauza (do 5 min) blok nepřeruší a počítá se do něj, když se pak pokračuje.
                focusRun+=1+focusGap;focusGap=0;day.Focus=Math.Max(day.Focus,focusRun);
            } else if(focusRun>0 && ++focusGap>5) focusRun=focusGap=0;
            // Práce člověka (uživatel 3. 12.: „jestli se do práce nepočítá práce Clauda, ta by mohla být vedle, jako statistika“):
            // minuta, kdy jsi sahal na myš nebo klávesnici (bez pauzy delší než BreakMinutes, stejně jako únava v Rhythm.cs).
            // Claudova práce zůstává zvlášť (Active, Focus) a na cedulce se ukazuje vedle.
            if(IdleSeconds()<BreakMinutes*60) {
                day.Human++;humanRun+=1+humanGap;humanGap=0;day.HumanFocus=Math.Max(day.HumanFocus,humanRun);
            } else if(humanRun>0 && ++humanGap>BreakMinutes) humanRun=humanGap=0;
            SaveTeamDays();
        }
        if(teamUdp!=null && Now>=nextTeamSend) { nextTeamSend=Now+TeamSendSeconds;TeamSend(OwnStats()); }
    }
    // Dokončená odpověď Clauda (soubor done-* v mostě) = jeden hotový úkol.
    void TeamDone() { LoadTeam();Today().Done++;SaveTeamDays(); }

    Dictionary<string,string> OwnStats() {
        var c=CultureInfo.InvariantCulture;
        string from7=DateTime.Today.AddDays(-6).ToString("yyyy-MM-dd"),from14=DateTime.Today.AddDays(-13).ToString("yyyy-MM-dd");
        var week=teamDays.Where(d => string.CompareOrdinal(d.Date,from7)>=0).ToList();
        var before=teamDays.Where(d => string.CompareOrdinal(d.Date,from14)>=0 && string.CompareOrdinal(d.Date,from7)<0).ToList();
        int active=week.Sum(d => d.Active);
        ReadLimits();
        return new Dictionary<string,string> {
            {"t","stat"},
            {"sess",sessions.Count.ToString()},
            {"work",sessions.Values.Count(s => s.State=="working" || s.State=="background").ToString()},
            {"wait",sessions.Values.Count(s => s.State=="waiting").ToString()},
            {"agents",sessions.Values.Sum(s => s.Children).ToString()},
            {"five",fiveUsed<0?"":Math.Round(fiveUsed).ToString(c)},
            {"week",weekUsed<0?"":Math.Round(weekUsed).ToString(c)},
            // Kredity za den: % týdenního limitu děleno dny, které z týdenního okna uběhly (aspoň jeden den,
            // jinak by první ráno po obnovení vycházely nesmyslně velké průměry).
            {"weekDay",weekUsed<0 || weekReset==DateTime.MinValue?"":(weekUsed/Math.Max(1,7-(weekReset-DateTime.Now).TotalDays)).ToString("0.0",c)},
            {"active7",active.ToString()},
            {"par7",active==0?"0":(week.Sum(d => d.ParSum)/(double)active).ToString("0.0",c)},
            {"max7",(week.Count==0?0:week.Max(d => d.MaxPar)).ToString()},
            {"done7",week.Sum(d => d.Done).ToString()},
            {"donePrev",before.Sum(d => d.Done).ToString()},
            {"focus7",(week.Count==0?0:week.Max(d => d.Focus)).ToString()},
            {"human7",week.Sum(d => d.Human).ToString()},
            {"hfocus7",(week.Count==0?0:week.Max(d => d.HumanFocus)).ToString()}
        };
    }

    // ---- síť ----
    void StartTeam() {
        if(teamUdp!=null || !teamSharing || teamKey==null) return;
        UdpClient udp;
        try {
            udp=new UdpClient();
            // Sdílený port: na jednom počítači může poslouchat víc Abyss (zkouška, víc uživatelů Windows).
            udp.Client.SetSocketOption(SocketOptionLevel.Socket,SocketOptionName.ReuseAddress,true);
            udp.EnableBroadcast=true;
            udp.Client.Bind(new IPEndPoint(IPAddress.Any,TeamPort));
        } catch(SocketException) { if(witch.IsVisible) Say("Tým: síťový port "+TeamPort+" nejde otevřít.");return; }
        teamUdp=udp;
        nextTeamSend=0;
        var ui=Application.Current.Dispatcher;
        var listen=new Thread(delegate() {
            while(true) {
                try {
                    var from=new IPEndPoint(IPAddress.Any,0);
                    byte[] data=udp.Receive(ref from);
                    if(data.Length>4096) continue;
                    string text=Encoding.UTF8.GetString(data);
                    ui.BeginInvoke(new Action(delegate { TeamReceive(text); }));
                } catch(SocketException) { if(teamUdp!=udp) return; }
                catch(ObjectDisposedException) { return; }
            }
        }) { IsBackground=true,Name="Abyssa tým" };
        listen.Start();
    }
    // Při ukončení Abyssy kolegům dá vědět, ať ji hned vyřadí z „Teď“ (jinak by tam visela ještě 2 minuty).
    void LeaveTeam() { if(teamUdp!=null) TeamSend(new Dictionary<string,string> { {"t","bye"} });StopTeam(); }
    void StopTeam() {
        var udp=teamUdp;
        teamUdp=null;
        if(udp!=null) udp.Close();
        teamPeers.Clear();
        HideTeamCard();
    }
    string Sign(string text) {
        using(var h=new HMACSHA256(Encoding.UTF8.GetBytes(teamKey??"")))
            return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();
    }
    static long UnixNow() { return DateTimeOffset.UtcNow.ToUnixTimeSeconds(); }
    static string OneLine(string value) { return (value??"").Replace("\r"," ").Replace("\n"," "); }

    void TeamSend(Dictionary<string,string> fields) {
        var udp=teamUdp;
        if(udp==null) return;
        fields["v"]="1";fields["id"]=teamId;fields["nick"]=teamNick;fields["ts"]=UnixNow().ToString();
        fields["m"]=Guid.NewGuid().ToString("N").Substring(0,12);
        string body=string.Join("\n",fields.Select(f => f.Key+"="+OneLine(f.Value)));
        string packet=body+"\nsig="+Sign(body);
        if(fields["t"]=="stat") teamLastPacket=body;
        byte[] bytes=Encoding.UTF8.GetBytes(packet);
        foreach(var target in TeamTargets())
            try { udp.Send(bytes,bytes.Length,new IPEndPoint(target,TeamPort)); } catch(SocketException) {} catch(ObjectDisposedException) { return; }
    }
    // Kam posílat: obecný broadcast a broadcast každé zapnuté sítě (obecný 255.255.255.255 jde ve Windows jen přes
    // jednu síťovou kartu, takže s Wi-Fi + kabelem nebo VPN by část kolegů zprávu nedostala). Seznam se obnovuje po minutě.
    IEnumerable<IPAddress> TeamTargets() {
        if(teamTargets!=null && Now<teamTargetsUntil) return teamTargets;
        var list=new List<IPAddress> { IPAddress.Broadcast };
        try {
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()) {
                if(nic.OperationalStatus!=OperationalStatus.Up || nic.NetworkInterfaceType==NetworkInterfaceType.Loopback) continue;
                foreach(var u in nic.GetIPProperties().UnicastAddresses) {
                    if(u.Address.AddressFamily!=AddressFamily.InterNetwork || u.IPv4Mask==null) continue;
                    byte[] ip=u.Address.GetAddressBytes(),mask=u.IPv4Mask.GetAddressBytes();
                    if(mask.All(m => m==0)) continue;
                    for(int i=0;i<4;i++) ip[i]=(byte)(ip[i]|~mask[i]);
                    var b=new IPAddress(ip);
                    if(!list.Contains(b)) list.Add(b);
                }
            }
        } catch(NetworkInformationException) {}
        teamTargets=list;teamTargetsUntil=Now+60;
        return list;
    }

    void TeamReceive(string text) {
        if(teamUdp==null) return;
        int cut=text.LastIndexOf("\nsig=",StringComparison.Ordinal);
        if(cut<0) return;
        string body=text.Substring(0,cut),sig=text.Substring(cut+5).Trim();
        if(!SameText(Sign(body),sig)) return; // jiný klíč nebo podvržená zpráva
        var f=new Dictionary<string,string>();
        foreach(string line in body.Split('\n')) { int eq=line.IndexOf('=');if(eq>0) f[line.Substring(0,eq)]=line.Substring(eq+1); }
        string type,id,nick,stamp,mark;long ts;
        if(!f.TryGetValue("t",out type) || !f.TryGetValue("id",out id) || !f.TryGetValue("nick",out nick) || !f.TryGetValue("m",out mark)
            || !f.TryGetValue("ts",out stamp) || !long.TryParse(stamp,out ts)) return;
        // Stará nebo zopakovaná zpráva (někdo ji v síti zachytil a pošle znovu): pryč. Hodiny v síti se liší jen o chvilku.
        if(Math.Abs(UnixNow()-ts)>300 || id==teamId || !teamSeen.Add(mark)) return;
        teamSeenOrder.Enqueue(mark);
        while(teamSeenOrder.Count>1000) teamSeen.Remove(teamSeenOrder.Dequeue());
        nick=CleanNick(nick);
        string to;
        bool forMe=!f.TryGetValue("to",out to) || to=="*" || to==teamId;
        string message;f.TryGetValue("text",out message);
        message=(message??"").Trim();
        if(message.Length>200) message=message.Substring(0,200);
        switch(type) {
            case "stat":
                TeamPeer peer;
                if(!teamPeers.TryGetValue(id,out peer)) { peer=new TeamPeer { Id=id };teamPeers[id]=peer; }
                peer.Nick=nick.Length>0?nick:"?";peer.Seen=DateTime.UtcNow;peer.F=f;
                if(teamCard!=null && teamCard.IsVisible) RefreshTeamCard();
                break;
            case "bye": teamPeers.Remove(id);break;
            case "card": if(forMe) ShowTeamCard(nick,message);break;
            case "tap":
                if(!forMe) break;
                string said=nick+(message.Length>0?": "+message:" ti ťuká.");
                if(witch.IsVisible) { Say(said);bubbleUntil=Now+8; }
                else tray.ShowBalloonTip(6000,"Abyssa · tým",said,Forms.ToolTipIcon.Info);
                break;
        }
    }
    static bool SameText(string a,string b) {
        if(a.Length!=b.Length) return false;
        int diff=0;
        for(int i=0;i<a.Length;i++) diff|=a[i]^b[i];
        return diff==0;
    }
    IEnumerable<TeamPeer> OnlinePeers() { return teamPeers.Values.Where(p => (DateTime.UtcNow-p.Seen).TotalSeconds<TeamOnlineSeconds).OrderBy(p => p.Nick); }

    // ---- nabídka ----
    void CreateTeamMenu(Forms.ContextMenuStrip menu) {
        LoadTeam();
        var team=new Forms.ToolStripMenuItem("Tým v síti (přehled, žebříček)");
        var overview=new Forms.ToolStripMenuItem("Přehled týmu a žebříček");
        overview.Click+=delegate { ShowTeamCard(null,""); };
        var share=new Forms.ToolStripMenuItem("Sdílet s týmem (jen čísla, jen po místní síti)") { CheckOnClick=false };
        share.Click+=delegate { SetTeamSharing(!teamSharing); };
        var sendAll=new Forms.ToolStripMenuItem("Poslat žebříček všem");
        sendAll.Click+=delegate { SendTeamCard("*","všem"); };
        var sendOne=new Forms.ToolStripMenuItem("Poslat žebříček…");
        var tap=new Forms.ToolStripMenuItem("Ťuknout / krátký vzkaz…");
        var nick=new Forms.ToolStripMenuItem("Přezdívka…");
        nick.Click+=delegate {
            AskLine("Abyssa · přezdívka v týmu","Pod jakou přezdívkou tě uvidí kolegové?",teamNick,delegate(string value) {
                value=CleanNick(value);if(value.Length==0) return;
                teamNick=value;WriteSetting(teamNickPath,value);nextTeamSend=0;
            });
        };
        var key=new Forms.ToolStripMenuItem("Týmový klíč");
        key.DropDownItems.Add("Zkopírovat můj klíč (poslat kolegovi)",null,delegate { CopyTeamKey(); });
        key.DropDownItems.Add("Vložit klíč od kolegy ze schránky",null,delegate { PasteTeamKey(); });
        key.DropDownItems.Add("Vytvořit nový klíč (nový tým)",null,delegate {
            if(teamKey==null || Forms.MessageBox.Show("Nový klíč odpojí tě od kolegů se starým klíčem. Pokračovat?","Abyssa",Forms.MessageBoxButtons.YesNo)==Forms.DialogResult.Yes) NewTeamKey();
        });
        var what=new Forms.ToolStripMenuItem("Co Abyssa posílá…");
        what.Click+=delegate {
            var stats=OwnStats();stats["v"]="1";stats["id"]=teamId;stats["nick"]=teamNick;
            Forms.MessageBox.Show((teamSharing?"Každých "+TeamSendSeconds+" s jde do místní sítě (podepsané klíčem s otiskem "+KeyPrint()+"):\n\n":"Sdílení je vypnuté, nic neodchází. Po zapnutí by šlo:\n\n")+
                string.Join("\n",stats.Select(s => s.Key+" = "+s.Value))+
                "\n\nsess/work/wait = session celkem/pracuje/čeká, agents = pomocníci, five/week = % limitu (kreditů) 5 h/týden, weekDay = průměr % týdenního limitu na den,\n"+
                "active7 = minut s Claudem v práci (7 dní), par7 = průměr souběžně běžících, max7 = nejvíc naráz,\n"+
                "done7/donePrev = hotové úkoly tento/minulý týden, focus7 = nejdelší blok Clauda v minutách,\nhuman7 = minut tvé práce u počítače (7 dní), hfocus7 = tvůj nejdelší blok bez pauzy nad 5 min.","Abyssa · co posílám týmu");
        };
        team.DropDownItems.AddRange(new Forms.ToolStripItem[] { overview,share,new Forms.ToolStripSeparator(),sendAll,sendOne,tap,new Forms.ToolStripSeparator(),nick,key,what });
        menu.Opening+=delegate {
            share.Checked=teamSharing;
            share.Text=teamSharing?"Sdílet s týmem · zapnuto jako "+teamNick:"Sdílet s týmem (jen čísla, jen po místní síti)";
            bool on=teamUdp!=null;
            overview.Enabled=sendAll.Enabled=sendOne.Enabled=tap.Enabled=on;
            overview.ToolTipText=on?null:"Nejdřív zapni sdílení – přehled vidí jen ten, kdo sám sdílí.";
            sendOne.DropDownItems.Clear();tap.DropDownItems.Clear();
            tap.DropDownItems.Add("Všem…",null,delegate { TapPrompt("*","všem"); });
            foreach(var p in OnlinePeers()) {
                string id=p.Id,name=p.Nick;
                sendOne.DropDownItems.Add(name,null,delegate { SendTeamCard(id,name); });
                tap.DropDownItems.Add(name+"…",null,delegate { TapPrompt(id,name); });
            }
            if(sendOne.DropDownItems.Count==0) sendOne.DropDownItems.Add(new Forms.ToolStripMenuItem("nikdo jiný teď nesdílí") { Enabled=false });
        };
        menu.Items.Add(team);
    }
    void SendTeamCard(string to,string name) {
        AskLine("Abyssa · žebříček pro "+name,"Vzkaz ke kartě (nepovinný, Enter pošle):","",delegate(string text) {
            TeamSend(new Dictionary<string,string> { {"t","card"},{"to",to},{"text",text.Trim()} });
            if(witch.IsVisible) Say("Žebříček poslán "+(to=="*"?"všem":name)+".");
        },true);
    }
    void TapPrompt(string to,string name) {
        AskLine("Abyssa · ťuknout "+name,"Krátký vzkaz (prázdný = jen ťuknutí)."+(HandoffSetting("ukoly do","")=="" ? "" : " Úkoly patří do "+HandoffSetting("ukoly do","")+"."),"",delegate(string text) {
            TeamSend(new Dictionary<string,string> { {"t","tap"},{"to",to},{"text",text.Trim()} });
            if(witch.IsVisible) Say("Ťuknuto.");
        },true);
    }

    // Malé okénko na jeden řádek textu (Enter = hotovo, Esc = zrušit). Stejné chování jako „nový quest“ a odpověď Claudovi
    // (Quests.cs, Asks.cs); ty mají vlastní kopii kvůli nápovědě navíc – kandidát na sjednocení.
    void AskLine(string title,string prompt,string initial,Action<string> done,bool allowEmpty=false,Action closed=null) {
        title=T(title);prompt=T(prompt);
        IntPtr back=GetForegroundWindow();
        var input=new TextBox { FontSize=15,Margin=new Thickness(0,5,0,6),Padding=new Thickness(3,2,3,2),Text=initial??"" };
        var panel=new StackPanel { Margin=new Thickness(12,8,12,10) };
        panel.Children.Add(new TextBlock { Text=prompt,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.SemiBold });
        panel.Children.Add(input);
        panel.Children.Add(new TextBlock { FontSize=11,Foreground=Brushes.DimGray,Text=T("Enter = hotovo, Esc = zrušit.") });
        var dialog=new Window { Title=title,Width=440,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,
            WindowStyle=WindowStyle.ToolWindow,Topmost=true,ShowInTaskbar=false,Content=panel,WindowStartupLocation=WindowStartupLocation.Manual,
            Background=Tone("papir") };
        var source=PresentationSource.FromVisual(witch);
        var scale=source!=null?source.CompositionTarget.TransformFromDevice:Matrix.Identity;
        var area=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        dialog.Left=(area.Left+area.Width*.5)*scale.M11-220;dialog.Top=(area.Top+area.Height*.35)*scale.M22;
        input.KeyDown+=delegate(object sender,KeyEventArgs e) {
            if(e.Key==Key.Enter && (allowEmpty || input.Text.Trim().Length>0)) { e.Handled=true;string value=input.Text;dialog.Close();done(value); }
            else if(e.Key==Key.Escape) { e.Handled=true;dialog.Close(); }
        };
        dialog.ContentRendered+=delegate { input.Focus();input.SelectAll(); };
        dialog.Closed+=delegate { if(back!=IntPtr.Zero && IsWindow(back)) SetForegroundWindow(back);if(closed!=null) closed(); };
        dialog.Show();dialog.Activate();
    }

    // ---- karta: přehled a žebříček ----
    // Stejná scéna jako karta s otázkou a připomínka (obrázek 600 × 400, cedulka vpravo na 318,199, 252 × 118;
    // Uživatel 3. 12. 2026: „dal bych to do té cedulky, bude to vypadat líp než obrázek vedle“).
    // Na cedulce je vždy jedna kategorie žebříčku (◀ ▶ přepíná, samo se točí po 8 s, když na kartě není myš),
    // v bublině nad ní kdo teď co dělá. Karta nekrade klávesnici; ✕ nebo klik na Abyssu ji zavře.
    Window teamCard;
    Image teamPortrait;
    StackPanel teamSign, teamNow;
    Border teamBubble;
    System.Windows.Threading.DispatcherTimer teamTurn;
    int teamBoard;
    string teamFrom="", teamMessage="";

    // Side = číslo vedle (menším písmem), např. Claudova práce vedle tvé.
    sealed class TeamBoard { public string Title,Hint,SideLabel;public Func<TeamRow,double> Value,Side;public Func<double,string> Format; }
    static List<TeamBoard> TeamBoards() {
        var c=CultureInfo.InvariantCulture;
        Func<double,string> minutes=m => m>=60?Math.Floor(m/60)+" h "+(m%60).ToString("00"):m.ToString("0")+" min";
        Func<double,string> percent=v => v.ToString("0")+" %";
        return new List<TeamBoard> {
            new TeamBoard { Title="Souběžní Claudové",Hint="průměr, když pracuješ: session + pomocníci",Value=r => r.Num("par7"),Format=v => v.ToString("0.0",c) },
            new TeamBoard { Title="Kredity za den",Hint="průměr % týdenního limitu na den",Value=r => r.Num("weekDay"),Format=v => v.ToString("0.0",c)+" %" },
            new TeamBoard { Title="Týdenní limit",Hint="kolik % týdenních kreditů je pryč",Value=r => r.Num("week"),Format=percent },
            new TeamBoard { Title="Okno 5 h",Hint="% kreditů v aktuálním 5h okně",Value=r => r.Num("five"),Format=percent },
            new TeamBoard { Title="Hotové úkoly",Hint="dokončené odpovědi Clauda (7 dní)",Value=r => r.Num("done7"),Format=v => v.ToString("0") },
            new TeamBoard { Title="Trend úkolů",Hint="oproti předchozímu týdnu",Value=r => r.Num("done7")-r.Num("donePrev"),Format=v => (v>0?"+":"")+v.ToString("0") },
            new TeamBoard { Title="Nejvíc naráz",Hint="nejvíc Claudů v jedné minutě (7 dní)",Value=r => r.Num("max7"),Format=v => v.ToString("0") },
            new TeamBoard { Title="Čas v práci",Hint="ty u počítače · vedle Claude v práci (7 dní)",Value=r => r.Num("human7"),Side=r => r.Num("active7"),SideLabel="Claude ",Format=minutes },
            new TeamBoard { Title="Nejdelší blok",Hint="bez pauzy nad 5 min · vedle Claude",Value=r => r.Num("hfocus7"),Side=r => r.Num("focus7"),SideLabel="Claude ",Format=minutes }
        };
    }

    sealed class TeamRow { public string Nick;public bool Me,Online;public Func<string,double> Num;public Func<string,string> Str; }
    List<TeamRow> TeamRows() {
        var c=CultureInfo.InvariantCulture;
        var rows=new List<TeamRow>();
        Func<Dictionary<string,string>,Func<string,double>> num=f => k => { string v;double d;return f.TryGetValue(k,out v) && double.TryParse(v,NumberStyles.Float,c,out d)?d:double.NaN; };
        Func<Dictionary<string,string>,Func<string,string>> str=f => k => { string v;return f.TryGetValue(k,out v)?v:""; };
        var own=OwnStats();
        rows.Add(new TeamRow { Nick=teamNick+" (ty)",Me=true,Online=true,Num=num(own),Str=str(own) });
        // Kolegové viditelní za posledních 24 h (žebříček je za týden, takže kdo odešel domů, v něm zůstane).
        foreach(var p in teamPeers.Values.Where(p => (DateTime.UtcNow-p.Seen).TotalHours<24))
            rows.Add(new TeamRow { Nick=p.Nick,Online=(DateTime.UtcNow-p.Seen).TotalSeconds<TeamOnlineSeconds,Num=num(p.F),Str=str(p.F) });
        return rows;
    }
    void ShowTeamCard(string from,string message) {
        if(teamUdp==null && from==null) { Say("Přehled vidí jen ten, kdo sám sdílí.");return; }
        teamFrom=from??"";teamMessage=message??"";
        if(teamCard==null) {
            const double w=600,h=400;
            var stage=new Canvas { Width=w,Height=h };
            teamPortrait=new Image { Width=w,Height=h,Cursor=Cursors.Hand,ToolTip="Zavřít" };
            teamPortrait.MouseLeftButtonUp+=delegate { HideTeamCard(); };
            stage.Children.Add(teamPortrait);
            teamNow=new StackPanel { Width=262 };
            teamBubble=new Border { Child=new Viewbox { Child=teamNow,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,MaxHeight=170 },
                CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(2),Padding=new Thickness(10,7,10,8),Width=286 };
            Canvas.SetLeft(teamBubble,300);Canvas.SetBottom(teamBubble,h-190);
            stage.Children.Add(teamBubble);
            teamSign=new StackPanel { Width=240 };
            var sign=new Viewbox { Width=244,Height=114,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=teamSign };
            Canvas.SetLeft(sign,322);Canvas.SetTop(sign,201);
            stage.Children.Add(sign);
            TechCard(stage,teamPortrait);
            teamCard=Layer(new Viewbox { Child=stage,Stretch=Stretch.Uniform });
            teamTurn=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromSeconds(8) };
            teamTurn.Tick+=delegate { if(!teamCard.IsMouseOver) { teamBoard++;RefreshTeamCard(); } };
        }
        var portrait=PaletteArt(RandomArt("pripominka","finished"));
        teamPortrait.Source=portrait;
        if(portrait!=null) ArtScaling(teamPortrait,portrait);
        teamBoard=0;
        RefreshTeamCard();
        if(!teamCard.IsVisible) {
            teamCard.Show();
            // Dole uprostřed obrazovky s myší, stejně velká jako karta s otázkou.
            var scale=HwndSource.FromHwnd(new WindowInteropHelper(teamCard).EnsureHandle()).CompositionTarget.TransformFromDevice;
            var area=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
            double width=Math.Min(640,Math.Min(area.Width*scale.M11*.85,area.Height*scale.M22*.68));
            teamCard.Width=width;teamCard.Height=width*2/3;
            Place(teamCard,(area.Left+area.Width*.5)*scale.M11-width*.5,area.Bottom*scale.M22-teamCard.Height);
        }
        teamTurn.Start();
        if(from!=null && witch.IsVisible) Say(from+" ti posílá žebříček.");
    }
    void HideTeamCard() { if(teamCard!=null) teamCard.Hide();if(teamTurn!=null) teamTurn.Stop(); }

    void RefreshTeamCard() {
        var rim=Tone("karta-okraj");
        teamBubble.Background=Tone("karta-bublina");
        teamBubble.BorderBrush=rim;
        var ivory=Brushes.Ivory;
        var dim=Tone("karta-tlumene");
        var gold=Tone("karta-zlata");
        Func<string,double,FontWeight,Brush,TextBlock> text=(t,size,weight,brush) => new TextBlock { Text=t,FontSize=size,FontWeight=weight,Foreground=brush,
            TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis };
        var rows=TeamRows();

        // Bublina: kdo teď co dělá (kredity = % limitu 5 h a týden).
        teamNow.Children.Clear();
        teamNow.Children.Add(text("Tým teď"+(teamFrom.Length>0?" · poslal(a) "+teamFrom:""),15,FontWeights.Bold,ivory));
        if(teamMessage.Length>0) teamNow.Children.Add(text("„"+teamMessage+"“",13,FontWeights.Normal,gold));
        foreach(var r in rows.Where(r => r.Online).OrderBy(r => r.Me?0:1).ThenBy(r => r.Nick)) {
            var row=r;
            Func<string,int> count=k => double.IsNaN(row.Num(k))?0:(int)row.Num(k);
            int work=count("work"),wait=count("wait"),agents=count("agents"),sess=count("sess");
            var parts=new List<string>();
            parts.Add(sess<=0?"bez Clauda":work+" prac."+(wait>0?" · "+wait+" čeká":"")+(agents>0?" · "+agents+" pom.":""));
            if(r.Str("five").Length>0 || r.Str("week").Length>0)
                parts.Add("kredity "+(r.Str("five").Length>0?"5 h "+r.Str("five")+" %":"")+(r.Str("week").Length>0?" · týden "+r.Str("week")+" %":""));
            teamNow.Children.Add(text(r.Nick+": "+string.Join(" · ",parts),12,r.Me?FontWeights.SemiBold:FontWeights.Normal,ivory));
        }
        if(rows.Count==1) teamNow.Children.Add(text("Zatím nikdo další nesdílí (všichni potřebují klíč s otiskem "+KeyPrint()+").",11,FontWeights.Normal,dim));

        // Cedulka: jedna kategorie žebříčku; prázdné kategorie (nikdo nemá číslo) se přeskakují.
        var boards=TeamBoards().Where(b => rows.Any(r => !double.IsNaN(b.Value(r)))).ToList();
        teamSign.Children.Clear();
        Func<string,string,Action,Button> button=(label,tip,act) => {
            var b=new Button { Content=label,ToolTip=tip,FontSize=12,Padding=new Thickness(5,0,5,0),Margin=new Thickness(1),Cursor=Cursors.Hand,Focusable=false,
                Foreground=ivory,Background=Tone("karta-tlacitko-slabe"),BorderBrush=rim };
            b.Click+=delegate { act(); };
            return b;
        };
        if(boards.Count==0) { teamSign.Children.Add(text("Zatím žádná čísla",14,FontWeights.Bold,ivory));teamSign.Children.Add(button("✕","Zavřít",HideTeamCard));return; }
        teamBoard=((teamBoard%boards.Count)+boards.Count)%boards.Count;
        var board=boards[teamBoard];
        var head=new DockPanel { LastChildFill=true };
        var prev=button("◀","Předchozí kategorie",delegate { teamBoard--;RefreshTeamCard();teamTurn.Stop();teamTurn.Start(); });
        var close=button("✕","Zavřít",HideTeamCard);
        var next=button("▶","Další kategorie",delegate { teamBoard++;RefreshTeamCard();teamTurn.Stop();teamTurn.Start(); });
        DockPanel.SetDock(prev,Dock.Left);DockPanel.SetDock(close,Dock.Right);DockPanel.SetDock(next,Dock.Right);
        head.Children.Add(prev);head.Children.Add(close);head.Children.Add(next);
        head.Children.Add(new TextBlock { Text=board.Title,FontSize=13.5,FontWeight=FontWeights.Bold,Foreground=gold,TextAlignment=TextAlignment.Center,
            TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center });
        teamSign.Children.Add(head);
        teamSign.Children.Add(new TextBlock { Text=board.Hint+" · "+(teamBoard+1)+"/"+boards.Count,FontSize=10,Foreground=dim,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis });
        // Chybějící číslo (starší verze Abyssy u kolegy, bez limitů) = NaN: takový člověk v té kategorii prostě není.
        var ranked=rows.Select(r => new { r,v=board.Value(r) }).Where(x => !double.IsNaN(x.v)).OrderByDescending(x => x.v).ToList();
        for(int i=0;i<ranked.Count;i++) {
            if(i>=3 && !ranked[i].r.Me) continue;
            var line=new DockPanel();
            var value=new TextBlock { Text=board.Format(ranked[i].v),FontSize=12.5,Foreground=i==0?gold:ivory,FontWeight=ranked[i].r.Me?FontWeights.Bold:FontWeights.Normal };
            DockPanel.SetDock(value,Dock.Right);line.Children.Add(value);
            double side=board.Side==null?double.NaN:board.Side(ranked[i].r);
            if(!double.IsNaN(side)) {
                var extra=new TextBlock { Text=board.SideLabel+board.Format(side)+"  ",FontSize=10.5,Foreground=dim,VerticalAlignment=VerticalAlignment.Center };
                DockPanel.SetDock(extra,Dock.Right);line.Children.Add(extra);
            }
            line.Children.Add(new TextBlock { Text=(i+1)+". "+ranked[i].r.Nick,FontSize=12.5,Foreground=i==0?gold:ivory,
                FontWeight=ranked[i].r.Me?FontWeights.Bold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis });
            teamSign.Children.Add(line);
        }
        if(ranked.Count>1) teamSign.Children.Add(new TextBlock { Text=T("průměr týmu ")+board.Format(ranked.Average(x => x.v)),FontSize=10.5,Foreground=dim,TextAlignment=TextAlignment.Center });
    }
}
