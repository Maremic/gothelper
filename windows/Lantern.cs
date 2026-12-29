using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

// Lantern of the remaining Claude limits (gauge-1..3.png): she holds a small oil lamp at her feet.
// The numbers are real: connect.py statusline gets them from Claude Code (rate_limits of the plan) and writes
// bridge\limits.txt = 5h used %, 5h reset (unix time), week used %, week reset. The tighter of the two windows decides:
// under 50 % used = full lamp, under 80 % = half, otherwise the flame flickers. No numbers for 6 hours = no lantern.
// A click on the lantern says the numbers and when the windows reset.
partial class Abyssa {
    const double LanternHalf=50, LanternLow=80, LanternStaleHours=6;
    readonly BitmapSource[] gaugeArt=new BitmapSource[3],gaugeViolet=new BitmapSource[3];
    Image lantern;
    double nextLanternRead, fiveUsed=-1, weekUsed=-1;
    DateTime fiveReset, weekReset;
    int lanternLevel=-1;

    void LoadLantern(Grid body,string folder) {
        for(int i=0;i<3;i++) {
            string path=ArtPath(folder,"gauge-"+(i+1)+".png");
            if(File.Exists(path)) try { gaugeArt[i]=LoadArt(path); } catch(Exception) {}
        }
        if(gaugeArt[0]==null) return;
        lantern=new Image { Width=Width*.24,Height=Width*.24,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom,
            Margin=new Thickness(Width*.02,0,0,Height*.01),Visibility=Visibility.Collapsed };
        ArtScaling(lantern,gaugeArt[0]);
        body.Children.Add(lantern);
    }
    void ReadLimits() {
        if(Now<nextLanternRead) return;
        nextLanternRead=Now+5;
        fiveUsed=weekUsed=-1;
        try {
            // Kredity účtu, na kterém právě pracuješ (Accounts.cs CurrentAccountFolder); limits.txt = poslední zápis kteréhokoli účtu.
            string folder=CurrentAccountFolder(),path=folder.Length>0?AccountLimitsPath(folder):"";
            if(path.Length==0 || !File.Exists(path)) path=Path.Combine(bridgeDir,"limits.txt");
            if(!File.Exists(path) || DateTime.UtcNow-File.GetLastWriteTimeUtc(path)>TimeSpan.FromHours(LanternStaleHours)) return;
            string[] lines=File.ReadAllLines(path);
            if(lines.Length<4) return;
            var c=System.Globalization.CultureInfo.InvariantCulture;
            fiveUsed=double.Parse(lines[0],c);fiveReset=FromUnix(long.Parse(lines[1],c));
            weekUsed=double.Parse(lines[2],c);weekReset=FromUnix(long.Parse(lines[3],c));
            // A window that already reset is empty again even before Claude Code sends new numbers.
            if(fiveReset>DateTime.MinValue && DateTime.Now>=fiveReset) fiveUsed=0;
            if(weekReset>DateTime.MinValue && DateTime.Now>=weekReset) weekUsed=0;
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(FormatException) {} catch(OverflowException) {}
    }
    // Strážce tempa (U1, connect.py saving_check): bridge\tempo.txt = tempo všech účtů, stav (normal / navrh / zapnuto), práh,
    // pak řádek na účet: složka<TAB>tempo<TAB>týden %<TAB>kdy dojde (unix, 0 = vyjde). Tempo 1,0 = kredity vyjdou přesně na týden.
    double tempoAll=-1,tempoThreshold=1.2,nextTempoRead;
    string tempoMode="";
    readonly Dictionary<string,KeyValuePair<double,DateTime>> tempoAccounts=new Dictionary<string,KeyValuePair<double,DateTime>>();
    void ReadTempo() {
        if(Now<nextTempoRead) return;
        nextTempoRead=Now+30;
        tempoAll=-1;tempoMode="";tempoAccounts.Clear();
        try {
            string path=Path.Combine(bridgeDir,"tempo.txt");
            // Konektor ho přepisuje nejvýš po 5 minutách, jen když Claude běží; staré číslo (6 h) už nic neříká.
            if(!File.Exists(path) || DateTime.UtcNow-File.GetLastWriteTimeUtc(path)>TimeSpan.FromHours(LanternStaleHours)) return;
            string[] lines=File.ReadAllLines(path);
            if(lines.Length<3) return;
            var c=System.Globalization.CultureInfo.InvariantCulture;
            double v;long t;
            if(double.TryParse(lines[0],System.Globalization.NumberStyles.Float,c,out v)) tempoAll=v;
            tempoMode=lines[1].Trim();
            if(double.TryParse(lines[2],System.Globalization.NumberStyles.Float,c,out v)) tempoThreshold=v;
            foreach(string line in lines.Skip(3)) {
                var p=line.Split('\t');
                if(p.Length<4 || !double.TryParse(p[1],System.Globalization.NumberStyles.Float,c,out v)) continue;
                tempoAccounts[p[0]]=new KeyValuePair<double,DateTime>(v,long.TryParse(p[3],out t)?FromUnix(t):DateTime.MinValue);
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    static string TempoText(double tempo) { return tempo.ToString("0.0",System.Globalization.CultureInfo.GetCultureInfo("cs-CZ"))+"×"; }
    static string WhenText(DateTime t) { return t.Date==DateTime.Today?t.ToString("H:mm"):t.ToString("ddd H:mm"); }
    // Tempo účtu (podle složky) jako text „ · tempo 1,8× (dojde čt 5:28)“, nebo prázdné.
    string AccountTempo(string folder) {
        ReadTempo();
        KeyValuePair<double,DateTime> found;
        if(folder==null || !tempoAccounts.TryGetValue(folder,out found)) return "";
        return " · tempo "+TempoText(found.Key)+(found.Value>DateTime.MinValue?" (dojde "+WhenText(found.Value)+")":"");
    }
    static DateTime FromUnix(long seconds) { return seconds<=0?DateTime.MinValue:new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(seconds).ToLocalTime(); }
    void LanternFrame(bool show) {
        if(lantern==null) return;
        ReadLimits();
        double worst=Math.Max(fiveUsed,weekUsed);
        if(!show || worst<0) { if(lantern.Visibility==Visibility.Visible) lantern.Visibility=Visibility.Collapsed;return; }
        int level=worst<LanternHalf?0:worst<LanternLow?1:2;
        if(gaugeArt[level]==null) level=0;
        BitmapSource art=gaugeArt[level];
        if(violetVisit) art=gaugeViolet[level]??(gaugeViolet[level]=Violet(art));
        if(lantern.Source!=art) lantern.Source=art;
        lanternLevel=level;
        lantern.Visibility=Visibility.Visible;
        // The nearly empty lamp flickers (cheap opacity change, no extra frames needed).
        lantern.Opacity=level==2?.72+.18*Math.Sin(MotionNow*7.3)+.10*Math.Sin(MotionNow*13.1):1;
    }
    bool TouchLantern(double x,double y) {
        if(lantern==null || lantern.Visibility!=Visibility.Visible || x>.28 || y<.74) return false;
        Func<DateTime,string> when=t => t==DateTime.MinValue?"":" (obnoví se "+(t.Date==DateTime.Today?t.ToString("H:mm"):t.ToString("ddd H:mm"))+")";
        Say("Okno 5 h: "+Math.Round(fiveUsed)+" %"+when(fiveReset)+" · týden: "+Math.Round(weekUsed)+" %"+when(weekReset)+
            AccountTempo(CurrentAccountFolder())+(tempoMode=="zapnuto"?" · úsporný režim zapnutý":""));
        bubbleUntil=Now+6;
        return true;
    }
}
