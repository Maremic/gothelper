using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Obnova session po restartu (rozhodnutí 16. 12. 2026: restart počítače ve 12:02 shodil 26 session Claude Code a obnovoval je ručně
// skriptem – napoprvé v oknech Windows Terminalu a na výchozím účtu místo účtu zvoleného v Abysse).
// Jak to funguje:
//  • Svitky session-<klíč>.txt v mostu jsou průběžný seznam živých session (složka, id, účet, panel tmuxu). Po restartu je
//    konektor ve WSL (connect.py forget_dead_sessions → restore_capture) zapíše do obnova.json, než je smaže, a rozdělí je:
//    rozdělané / čekají na tebe / řetěz (předávka čeká na novou session) / hotové / workeři koordinátora.
//  • Konektor se o restartu dozví při prvním startu Clauda. Abyssa ale startuje dřív (při přihlášení), a tak svitky starší
//    než start Windows nebere jako živé a sama spustí `connect.py obnova-sken` (stejné zachycení bez čekání na Clauda).
//  • Karta „Obnovit N session?“ (tlačítko v pultu a pod svitky, napoprvé se otevře sama): hotové jsou předvolené jako
//    neobnovit, workery se neobnovují po jednom – obnoví se koordinátor a konektor mu je vyjmenuje v první zprávě.
//  • Obnova jde stejnou cestou jako Nový Claude (Terminals.cs OpenClaude): účet z nabídky (AccountPrefix), vestavěný
//    terminál v tmuxu nebo okno podle velin.txt, složka projektu session. V terminálu běží `connect.py obnovit <klíč>`,
//    který se nahradí `claude --resume <id>` (u řetězu novou session s předávkou).
// Automatika podle zásad: %LOCALAPPDATA%\Gothelper\obnova.txt – rezim vypnuto / nabidnout (výchozí) / obnovit (rozdělané,
// čekající a řetězy otevře sama), záznam obnova.log vedle (píše konektor i Abyssa).
partial class Abyssa {
    sealed class RestoreItem { public string Key,Id,Distro,Cwd,Title,Group,Detail,Coordinator; public DateTime Changed; public bool Tmux; public int Failed; }
    List<RestoreItem> restoreItems=new List<RestoreItem>();
    DateTime restoreFileStamp=DateTime.MinValue;
    double nextRestoreCheck;
    string restoreOffered="";   // podpis seznamu, který už byl nabídnut (karta se sama otevře jen jednou)
    bool restoreScanRunning,restoreBusy;
    double nextRestoreScan;   // po neúspěšném skenu (WSL neodpovědělo) zkusit znovu nejdřív za minutu
    Button pultRestoreButton;
    string RestorePath { get { return Path.Combine(Path.GetDirectoryName(bridgeDir),"obnova.json"); } }

    [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
    // Kdy naposledy nastartovaly Windows (UTC). Svitek starší než tohle patří session, která spadla s počítačem.
    static readonly DateTime windowsBootUtc=DateTime.UtcNow-TimeSpan.FromMilliseconds(GetTickCount64());
    static bool BeforeBoot(DateTime stampUtc) { return stampUtc<windowsBootUtc.AddSeconds(-5); }

    // Volá PollBridge u svitku staršího než start Windows: session neběží, ale konektor ji ještě nezachytil.
    void RestoreStale(string file) {
        if(restoreScanRunning || Now<nextRestoreScan) return;
        string distro="";
        try { var lines=File.ReadAllLines(file);distro=lines.Length>7?lines[7].Trim():""; } catch(IOException) {} catch(UnauthorizedAccessException) {}
        if(!SafeArg(distro,"^[A-Za-z0-9._-]+$")) return;
        restoreScanRunning=true;
        Task.Factory.StartNew(() => RunRestoreScan(distro)).ContinueWith(task => witch.Dispatcher.BeginInvoke((Action)delegate {
            restoreScanRunning=false;nextRestoreScan=Now+(task.Result?10:60);nextRestoreCheck=0;
        }));
    }
    static bool RunRestoreScan(string distro) {
        try {
            var info=new ProcessStartInfo("wsl.exe","-d "+distro+" -- bash -lc \"python3 ~/.gothelper/connect.py obnova-sken\"") {
                UseShellExecute=false,CreateNoWindow=true };
            using(var p=Process.Start(info)) {
                if(!p.WaitForExit(60000)) { try { p.Kill(); } catch(InvalidOperationException) {} return false; }
                return p.ExitCode==0;
            }
        } catch(System.ComponentModel.Win32Exception) { return false; } catch(InvalidOperationException) { return false; }
    }

    string RestoreSetting(string name,string fallback) {
        try {
            foreach(string raw in File.ReadAllLines(Path.Combine(Path.GetDirectoryName(bridgeDir),"obnova.txt"))) {
                string line=raw.Trim();int eq=line.IndexOf('=');
                if(line.StartsWith("#") || eq<1 || line.Substring(0,eq).Trim()!=name) continue;
                string v=line.Substring(eq+1).Trim().Split(' ')[0].ToLowerInvariant();
                if(v.Length>0) return v;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return fallback;
    }

    // Každou sekundu z PollBridge, soubor se čte jen při změně (nejvýš jednou za 3 s).
    void RestoreFrame() {
        if(Now<nextRestoreCheck) return;
        nextRestoreCheck=Now+3;
        DateTime stamp;
        try { stamp=File.Exists(RestorePath)?File.GetLastWriteTimeUtc(RestorePath):DateTime.MinValue; } catch(IOException) { return; }
        if(stamp!=restoreFileStamp) { restoreFileStamp=stamp;restoreItems=stamp==DateTime.MinValue?new List<RestoreItem>():ReadRestore(); }
        var offers=RestoreOffers();
        RestoreButtonRefresh(offers);
        if(offers.Length==0 || restoreBusy) return;
        string signature=string.Join(",",offers.Select(i => i.Key.Substring(0,8)));
        if(signature==restoreOffered) return;
        restoreOffered=signature;
        string mode=RestoreSetting("rezim","nabidnout");
        if(mode=="vypnuto") return;
        // Session, která už jednou nenaběhla (connect.py watch_restore), se sama znovu nespouští – rozhodneš v kartě.
        if(mode=="obnovit" && offers.All(i => i.Failed==0)) {
            var picked=offers.Where(i => i.Group!="hotovo").ToArray();
            if(picked.Length>0) { RestoreLogDecision("samo",offers,picked);RestoreSessions(picked,"samo");RestoreResolve();return; }
        }
        if(offers.Any(i => i.Failed>0)) SayLong("Některá session po obnově hned skončila. Vrátila jsem ji do karty i s důvodem.");
        else SayLong(offers.Length==1?"Po restartu zůstala jedna session – mám ji obnovit? Karta je v pultu.":
            "Po restartu zůstalo "+offers.Length+" session – vyber v kartě, které mám obnovit.");
        ShowRestoreCard();
    }

    List<RestoreItem> ReadRestore() {
        var list=new List<RestoreItem>();
        try {
            var data=new JavaScriptSerializer { MaxJsonLength=16*1024*1024 }.Deserialize<Dictionary<string,object>>(File.ReadAllText(RestorePath,Encoding.UTF8));
            object raw;
            if(data==null || !data.TryGetValue("sessions",out raw) || !(raw is System.Collections.ArrayList)) return list;
            foreach(var o in (System.Collections.ArrayList)raw) {
                var e=o as Dictionary<string,object>;
                if(e==null) continue;
                Func<string,string> f=name => { object v;return e.TryGetValue(name,out v) && v!=null?Convert.ToString(v,System.Globalization.CultureInfo.InvariantCulture):""; };
                double changed;
                double.TryParse(f("changed"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out changed);
                var item=new RestoreItem { Key=f("key"),Id=f("id"),Distro=f("distro"),Cwd=f("cwd"),Title=f("title"),Group=f("group"),Detail=f("detail"),
                    Coordinator=f("coordinator"),Tmux=f("tmux")=="True",Changed=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(changed).ToLocalTime() };
                int.TryParse(f("failed"),out item.Failed);
                if(SafeArg(item.Key,"^[0-9a-f]{32}$")) list.Add(item);
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {} catch(InvalidOperationException) {}
        return list;
    }

    // Session, která už zase běží (obnovená ručně nebo z karty), se nenabízí.
    bool RestoreRunning(RestoreItem i) { return sessions.Values.Any(s => s.SessionId==i.Id); }
    RestoreItem[] RestoreOffers() {
        return restoreItems.Where(i => i.Group!="worker" && !RestoreRunning(i) && SafeArg(i.Distro,"^[A-Za-z0-9._-]+$") && SafeArg(i.Cwd,"^/[^\"';&|`$]*$")).ToArray();
    }

    // Tlačítko v hlavě pultu (vedle ✉ Komunikace) – vidět jen, když je co obnovit.
    UIElement BuildPultRestoreButton() {
        pultRestoreButton=new Button { HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(12,0,12,6),Padding=new Thickness(10,2,10,2),
            Cursor=Cursors.Hand,Foreground=Brushes.Ivory,BorderBrush=PultRim,Background=Tone("pult-tlacitko"),Visibility=Visibility.Collapsed,
            ToolTip="Session, které běžely, když se počítač vypnul. Vybereš, které znovu otevřít (claude --resume ve složce projektu)." };
        pultRestoreButton.Click+=delegate { ShowRestoreCard(); };
        RestoreButtonRefresh(RestoreOffers());
        return pultRestoreButton;
    }
    void RestoreButtonRefresh(RestoreItem[] offers) {
        if(pultRestoreButton==null) return;
        bool show=offers.Length>0 && RestoreSetting("rezim","nabidnout")!="vypnuto";
        pultRestoreButton.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        if(show) pultRestoreButton.Content="⟲ Obnovit "+offers.Length+" session po restartu…";
    }
    // Svitek pod ostatními (Sessions.cs RebuildReel), když pult není otevřený.
    UIElement RestoreReelButton() {
        var offers=RestoreOffers();
        if(offers.Length==0 || RestoreSetting("rezim","nabidnout")=="vypnuto") return null;
        var b=new Button { Content="Obnovit po restartu ("+offers.Length+")…",ToolTip="Session, které běžely, když se počítač vypnul – vybereš, které znovu otevřít.",
            FontSize=12,Padding=new Thickness(8,2,8,2),Margin=new Thickness(4,2,4,4),Cursor=Cursors.Hand,Focusable=false,
            HorizontalAlignment=reelRight?HorizontalAlignment.Left:HorizontalAlignment.Right };
        b.Click+=delegate { ShowRestoreCard(); };
        return b;
    }
    void AddRestoreMenu(Forms.ContextMenuStrip menu) {
        var item=new Forms.ToolStripMenuItem("Obnova session po restartu");
        item.DropDownItems.Add("Ukázat, co můžu obnovit…",null,delegate { nextRestoreCheck=0;restoreFileStamp=DateTime.MinValue;RestoreFrame();ShowRestoreCard(); });
        item.DropDownItems.Add("Nastavení (vypnuto / nabídnout / obnovit samo)…",null,delegate { OpenBridgeSetting("obnova.txt"); });
        item.DropDownItems.Add("Záznam obnov…",null,delegate { OpenRestoreLog(); });
        menu.Items.Add(item);
    }
    void OpenRestoreLog() {
        string path=Path.Combine(Path.GetDirectoryName(bridgeDir),"obnova.log");
        if(!File.Exists(path)) { Say("Zatím jsem nic neobnovovala.");return; }
        try { Process.Start("notepad.exe","\""+path+"\""); } catch(System.ComponentModel.Win32Exception) {}
    }

    static readonly string[] RestoreGroupOrder={"rozdelane","ceka","retez","hotovo"};
    static readonly Dictionary<string,string> RestoreGroupName=new Dictionary<string,string> {
        {"rozdelane","Rozdělané – spadly uprostřed práce"},{"ceka","Čekaly na tebe"},
        {"retez","Navazovaly – nová session z předávky (stará se neotevře)"},{"hotovo","Hotové – předvoleno neobnovovat"} };

    Window restoreCard;
    void ShowRestoreCard() {
        if(restoreCard!=null) { restoreCard.Activate();return; }
        var offers=RestoreOffers();
        var dialog=new Window { Title="Abyssa · obnova session po restartu",Width=640,SizeToContent=SizeToContent.Height,MaxHeight=760,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,ResizeMode=ResizeMode.CanResize,Topmost=true,ShowInTaskbar=true };
        restoreCard=dialog;dialog.Closed+=delegate { restoreCard=null; };
        dialog.ContentRendered+=delegate { dialog.Activate(); };
        var panel=new StackPanel { Margin=new Thickness(14) };
        panel.Children.Add(new TextBlock { Text=offers.Length==0?"Není co obnovit.":"Obnovit "+offers.Length+" session?",FontSize=15,FontWeight=FontWeights.SemiBold });
        var picks=new List<KeyValuePair<CheckBox,RestoreItem>>();
        foreach(string group in RestoreGroupOrder) {
            var inGroup=offers.Where(i => i.Group==group).OrderByDescending(i => i.Changed).ToArray();
            if(inGroup.Length==0) continue;
            var all=new CheckBox { Content=new TextBlock { Text=RestoreGroupName[group]+" ("+inGroup.Length+")",FontWeight=FontWeights.SemiBold },
                IsChecked=group!="hotovo",Margin=new Thickness(0,12,0,0) };
            panel.Children.Add(all);
            var boxes=new List<CheckBox>();
            foreach(var i in inGroup) {
                int helpers=restoreItems.Count(w => w.Group=="worker" && w.Coordinator==i.Key);
                var text=new TextBlock { TextWrapping=TextWrapping.Wrap };
                text.Inlines.Add(new System.Windows.Documents.Run(i.Title.Length>0?i.Title:"(bez názvu)") { FontWeight=FontWeights.SemiBold });
                text.Inlines.Add(new System.Windows.Documents.Run("  ·  "+i.Cwd+"  ·  "+i.Changed.ToString("d. M. H:mm")) { Foreground=Brushes.DimGray });
                if(i.Detail.Length>0 || helpers>0) {
                    text.Inlines.Add(new System.Windows.Documents.LineBreak());
                    text.Inlines.Add(new System.Windows.Documents.Run((helpers>0?"koordinátor, "+helpers+"× worker na pozadí – po obnově je pustí znovu. ":"")+i.Detail) { Foreground=Brushes.DimGray });
                }
                var box=new CheckBox { Content=text,IsChecked=group!="hotovo",Margin=new Thickness(22,6,0,0) };
                boxes.Add(box);picks.Add(new KeyValuePair<CheckBox,RestoreItem>(box,i));
                panel.Children.Add(box);
            }
            all.Click+=delegate { foreach(var b in boxes) b.IsChecked=all.IsChecked==true; };
        }
        var orphans=restoreItems.Where(w => w.Group=="worker" && !offers.Any(c => c.Key==w.Coordinator) && !RestoreRunning(w)).ToArray();
        if(orphans.Length>0)
            panel.Children.Add(new TextBlock { TextWrapping=TextWrapping.Wrap,Foreground=Brushes.DimGray,Margin=new Thickness(0,10,0,0),
                Text=T("Workery bez koordinátora neobnovuji (")+orphans.Length+"): "+string.Join(", ",orphans.Select(w => w.Detail.Length>0?w.Detail:w.Title))+
                     ". Jejich práce zůstala ve worktree." });
        panel.Children.Add(new TextBlock { TextWrapping=TextWrapping.Wrap,Opacity=.75,FontSize=12,Margin=new Thickness(0,12,0,0),
            Text=T("Otevřu je jako Nový Claude: na účtu zvoleném v nabídce, ve vestavěném terminálu nebo v okně (podle velínu), ve složce projektu ")+
                 "session (claude --resume). Rozdělaným napíšu, ať zkontrolují, kde skončily; koordinátorům vyjmenuji jejich workery." });
        var buttons=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0) };
        Func<string,Button> button=t => { var b=new Button { Content=t,Padding=new Thickness(12,4,12,4),Margin=new Thickness(8,0,0,0) };buttons.Children.Add(b);return b; };
        var go=button("Obnovit vybrané");
        var none=button("Nic neobnovovat");
        button("Nastavení…").Click+=delegate { OpenBridgeSetting("obnova.txt"); };
        button("Záznam…").Click+=delegate { OpenRestoreLog(); };
        var later=button("Později");later.IsCancel=true;
        later.ToolTip="Karta zůstane v pultu (⟲ Obnovit…), rozhodneš později.";
        go.Click+=delegate {
            var chosen=picks.Where(p => p.Key.IsChecked==true).Select(p => p.Value).ToArray();
            dialog.Close();
            RestoreLogDecision("ručně",offers,chosen);
            if(chosen.Length>0) RestoreSessions(chosen,"ručně");
            RestoreResolve();
        };
        none.Click+=delegate { dialog.Close();RestoreLogDecision("ručně",offers,new RestoreItem[0]);RestoreResolve(); };
        panel.Children.Add(buttons);
        dialog.Content=new ScrollViewer { Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        dialog.Show();
    }

    // Vyřízeno: obnova.json → obnova-vyrizeno.json (ten čte i `connect.py obnovit`, ať právě spouštěné session své id najdou).
    void RestoreResolve() {
        try {
            string done=Path.Combine(Path.GetDirectoryName(bridgeDir),"obnova-vyrizeno.json");
            if(File.Exists(done)) File.Delete(done);
            if(File.Exists(RestorePath)) File.Move(RestorePath,done);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        // restoreOffered: vrátí-li se tatáž session (nenaběhla), karta se má otevřít znovu.
        restoreItems=new List<RestoreItem>();restoreFileStamp=DateTime.MinValue;nextRestoreCheck=0;restoreOffered="";
        RestoreButtonRefresh(new RestoreItem[0]);reelSignature="";
    }

    // Po jedné session s odstupem: každá spouští wsl a tmux (nebo okno), naráz by se zahltily.
    void RestoreSessions(RestoreItem[] picked,string who) {
        restoreBusy=true;
        int index=0;Action next=null;
        next=delegate {
            if(index>=picked.Length) {
                restoreBusy=false;
                SayLong((who=="samo"?"Sama jsem obnovila ":"Obnovila jsem ")+picked.Length+"× session po restartu. Která nenaběhne, vrátí se do karty. Záznam v Nastavení a nástroje → Session → Obnova session po restartu.");
                return;
            }
            var i=picked[index++];
            if(RestoreRunning(i)) RestoreLog(who,"už běží",i);
            else { OpenClaude(i.Distro,i.Cwd,i.Title,null,restore:i.Key);RestoreLog(who,"obnovuji",i); }
            After(1500,next);
        };
        next();
    }

    void RestoreLogDecision(string who,RestoreItem[] offered,RestoreItem[] chosen) {
        foreach(var i in offered.Where(o => !chosen.Contains(o))) RestoreLog(who,"neobnovit",i);
    }
    void RestoreLog(string who,string result,RestoreItem i) {
        try {
            File.AppendAllText(Path.Combine(Path.GetDirectoryName(bridgeDir),"obnova.log"),string.Join("\t",new[] { DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                "Abyssa "+who,result,i.Key.Substring(0,8),i.Group,i.Title,i.Cwd,"cd "+i.Cwd+" && claude --resume "+i.Id }
                .Select(v => (v??"").Replace('\t',' ').Replace('\n',' ').Replace('\r',' ')))+"\n",new UTF8Encoding(false));
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
}
