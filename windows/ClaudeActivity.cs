using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Pose by what Claude Code is doing right now (connect.py hook PreToolUse -> one word in the session file).
// Each activity may have its own sprite claude-<activity>.png next to Abyssa.exe (list in ANIMACE.md).
// Until it is drawn, she keeps the laptop (working.png) and a short caption says what is happening.
// Easter eggs: skins/<name>/claude-<activity>.png (e.g. skins/sweet-daymares) – now and then, when the pose changes, one of them
// is shown instead of the usual one and stays for that activity. How often: Abyssa's menu "Easter eggy" (file easter-eggy.txt).
partial class Abyssa {
    static readonly string[] Activities={"think","read","write","run","push","web","agent","tool","waiting"};
    static readonly Dictionary<string,string> ActivityText=new Dictionary<string,string> {
        {"think","přemýšlí"},{"read","čte"},{"write","píše kód"},{"run","spouští příkaz"},{"push","pushuje"},
        {"web","hledá na webu"},{"agent","pouští pomocníka"},{"tool","používá nástroj"},{"waiting","čeká na tebe"}
    };
    readonly Dictionary<string,Image> activityArt=new Dictionary<string,Image>();
    readonly Dictionary<string,ImageSource> activityGreen=new Dictionary<string,ImageSource>(),activityViolet=new Dictionary<string,ImageSource>();
    Border activityCaption;
    TextBlock activityLine;
    string claudeActivity="",claudeFolder="";
    readonly Dictionary<string,List<BitmapSource>> activityEggs=new Dictionary<string,List<BitmapSource>>();
    static readonly string[] EggChanceNames={"vypnuto","občas","často","vždy"};
    static readonly double[] EggChances={0,1/6.0,.5,1};
    readonly string eggPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","easter-eggy.txt");
    int eggChance=-1;
    string eggActivity;
    BitmapSource eggNow;
    int EggChance {
        get {
            if(eggChance<0) {
                eggChance=1;
                try { if(File.Exists(eggPath)) { int i=Array.IndexOf(EggChanceNames,File.ReadAllText(eggPath).Trim());if(i>=0) eggChance=i; } }
                catch(IOException) {} catch(UnauthorizedAccessException) {}
            }
            return eggChance;
        }
    }
    void FillEggMenu(System.Windows.Forms.ToolStripMenuItem menu) {
        menu.DropDownItems.Clear();
        for(int i=0;i<EggChanceNames.Length;i++) {
            int chance=i;
            var item=new System.Windows.Forms.ToolStripMenuItem(EggChanceNames[i]) { Checked=EggChance==i };
            item.Click+=delegate {
                eggChance=chance;eggActivity=null;
                try { File.WriteAllText(eggPath,EggChanceNames[chance]); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            };
            menu.DropDownItems.Add(item);
        }
        menu.Enabled=activityEggs.Count>0;
    }
    // Skin folders: next to the program (skins/ beside windows/ in the download) and in the art folder (obrazky\skins).
    static IEnumerable<string> SkinFolders(string folder) {
        foreach(string root in new[]{Path.Combine(folder,"..","skins"),Path.Combine(folder,"skins"),Path.Combine(ArtDir,"skins")})
            if(Directory.Exists(root)) foreach(string skin in Directory.GetDirectories(root)) yield return skin;
    }
    void LoadActivity(string folder) {
        foreach(string skin in SkinFolders(folder)) foreach(string name in Activities) {
            string file=Path.Combine(skin,"claude-"+name+".png");
            if(!File.Exists(file)) continue;
            try {
                if(!activityEggs.ContainsKey(name)) activityEggs[name]=new List<BitmapSource>();
                activityEggs[name].Add(TrimPose(LoadArt(file)));
            } catch(NotSupportedException) {} catch(IOException) {}
        }
        foreach(string name in Activities) {
            string file=ArtPath(folder,"claude-"+name+".png");
            if(!File.Exists(file) && !activityEggs.ContainsKey(name)) continue;
            try {
                var source=File.Exists(file)?TrimPose(LoadArt(file)):null;
                if(source!=null) activityGreen[name]=source;
                var art=new Image { Source=source,Visibility=Visibility.Collapsed };ArtScaling(art,source??activityEggs[name][0]);
                activityArt[name]=art;workArt.Children.Insert(1,art);
            } catch(NotSupportedException) {} catch(IOException) {}
        }
        // Light text in a dark frame, at most two lines (design note: readable at 100 % and 150 %).
        activityLine=new TextBlock { Foreground=Brushes.Honeydew,FontSize=13,TextAlignment=TextAlignment.Center,
            TextWrapping=TextWrapping.Wrap,MaxHeight=36,TextTrimming=TextTrimming.CharacterEllipsis };
        activityCaption=new Border { Background=Tone("popisek-pozadi"),CornerRadius=new CornerRadius(6),
            Padding=new Thickness(6,2,6,2),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,
            Margin=new Thickness(0,0,0,4),MaxWidth=180,Child=activityLine,IsHitTestVisible=false,Visibility=Visibility.Collapsed };
        workArt.Children.Add(activityCaption);
    }
    void ShowActivity() {
        string doing=claudeActivity.Length>0?claudeActivity:"think";
        if(doing!=eggActivity) {
            // New pose: roll the dice for an easter egg; it then stays until the activity changes.
            eggActivity=doing;eggNow=null;
            List<BitmapSource> eggs;
            if(activityEggs.TryGetValue(doing,out eggs) && artDice.NextDouble()<EggChances[EggChance]) eggNow=eggs[artDice.Next(eggs.Count)];
        }
        Image own;
        bool drawn=activityArt.TryGetValue(doing,out own) && (eggNow!=null || activityGreen.ContainsKey(doing));
        if(!drawn) own=null;
        foreach(var pair in activityArt) ShowPart(pair.Value,pair.Value==own);
        if(drawn && eggNow!=null) { if(own.Source!=eggNow) { own.Source=eggNow;ArtScaling(own,eggNow); } }
        else if(drawn) {
            ImageSource purple;
            if(violetVisit && !activityViolet.TryGetValue(doing,out purple)) activityViolet[doing]=purple=Violet((BitmapSource)activityGreen[doing]);
            own.Source=violetVisit?activityViolet[doing]:activityGreen[doing];
        }
        ShowPart(laptop,!drawn);
        string text;
        if(!ActivityText.TryGetValue(doing,out text)) text=ActivityText["tool"];
        text=T(text);
        activityLine.Text=claudeFolder.Length>0?text+" · "+claudeFolder:text;
        ShowPart(activityCaption,!ScrollsShown);
    }
    void HideActivity() {
        if(activityCaption==null) return;
        foreach(var art in activityArt.Values) ShowPart(art,false);
        eggActivity=null;
        ShowPart(activityCaption,false);ShowPart(laptop,true);
    }
}
