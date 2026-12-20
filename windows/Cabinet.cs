using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Knitting and the cabinet of curiosities: small rewards for focus, nothing pops up uninvited for long.
//   knit-1..3.png – now and then (standing figure) she knits; the lace grows with the length of the current work block.
//   curios.png    – every full 45 minutes of a work block (no 5 min break) one curiosity lands on the shelf;
//                   the gold fish bone and the starry octopus are rare. Kept in %LOCALAPPDATA%\Gothelper\kabinet.txt.
//   shelf.png     – the shelf they stand on: shown for a few seconds next to her when a new one arrives,
//                   or any time from the menu "Kabinet kuriozit" (click on it closes it).
partial class Abyssa {
    const double KnitEveryMinutes=6, KnitShowSeconds=40, KnitMidMinutes=30, KnitLongMinutes=60, CurioMinutes=45, CabinetShowSeconds=7;
    const int ShelfSlots=6, ShelfRows=3;
    static readonly string[] CurioNames={"lebečka","mušle","klíček","oko ve sklenici","svíčka","pírko","lahvička s jedem","hvězdice",
        "zub","prstýnek","zlatá rybí kost","hvězdná chobotnička"};
    static readonly int[] RareCurios={10,11};

    readonly List<KeyValuePair<DateTime,int>> curios=new List<KeyValuePair<DateTime,int>>();
    BitmapSource[] curioArt;
    BitmapSource shelfArt;
    Window cabinet;
    Canvas cabinetStage;
    TextBlock cabinetCaption;
    int curiosInBlock;
    double cabinetUntil=-1;
    readonly Random curioDice=new Random();
    string CabinetFile { get { return Path.Combine(Path.GetDirectoryName(memory),"kabinet.txt"); } }

    void LoadCabinet(string folder) {
        foreach(int i in new[]{1,2,3}) {
            string path=ArtPath(folder,"knit-"+i+".png");
            if(File.Exists(path)) try { moodArt["knit-"+i]=TrimPose(LoadArt(path)); } catch(Exception) {}
        }
        try {
            string sheet=ArtPath(folder,"curios.png"),shelf=ArtPath(folder,"shelf.png");
            if(!File.Exists(sheet) || !File.Exists(shelf)) return;
            var all=LoadArt(sheet);int cw=all.PixelWidth/4,ch=all.PixelHeight/3;
            curioArt=new BitmapSource[12];
            for(int i=0;i<12;i++) curioArt[i]=new CroppedBitmap(all,new Int32Rect(i%4*cw,i/4*ch,cw,ch));
            shelfArt=LoadArt(shelf);
        } catch(Exception) { curioArt=null; }
        try {
            if(File.Exists(CabinetFile)) foreach(string line in File.ReadAllLines(CabinetFile)) {
                string[] parts=line.Split('\t');DateTime when;int index;
                if(parts.Length==2 && DateTime.TryParse(parts[0],CultureInfo.InvariantCulture,DateTimeStyles.None,out when) &&
                   int.TryParse(parts[1],out index) && index>=0 && index<12) curios.Add(new KeyValuePair<DateTime,int>(when,index));
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    // Knitting pose for the current block length (null = not knitting right now).
    string KnitMood(double blockMinutes) {
        if(blockMinutes<5 || (blockMinutes*60)%(KnitEveryMinutes*60)>=KnitShowSeconds) return null;
        string name="knit-"+(blockMinutes>=KnitLongMinutes?3:blockMinutes>=KnitMidMinutes?2:1);
        return moodArt.ContainsKey(name)?name:null;
    }
    // From TrackRhythm: a new curiosity for every full 45 minutes of the block.
    void TrackCurios(double blockMinutes,bool blockReset) {
        if(blockReset) { curiosInBlock=0;return; }
        if(curioArt==null || (int)(blockMinutes/CurioMinutes)<=curiosInBlock) return;
        curiosInBlock++;
        // Rare pieces: 1 in 12 chance; otherwise one of the ten common ones.
        int index=curioDice.Next(12)==0?RareCurios[curioDice.Next(RareCurios.Length)]:curioDice.Next(10);
        var found=new KeyValuePair<DateTime,int>(DateTime.Now,index);curios.Add(found);
        try { File.AppendAllText(CabinetFile,found.Key.ToString("s",CultureInfo.InvariantCulture)+"\t"+index+Environment.NewLine); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        bool rare=RareCurios.Contains(index);
        if(witch.IsVisible) { Say((rare?"Vzácný kousek! ":"")+CurioMinutes+" minut soustředění – do kabinetu přibyla "+CurioNames[index]+".");bubbleUntil=Now+6; }
        ShowCabinet(true);
    }
    void ShowCabinet(bool briefly) {
        if(TechMode) return;   // technická verze: kabinet je obrázkový, vypnutý (Tech.cs)
        if(curioArt==null) { Say("Kabinet potřebuje obrázky curios.png a shelf.png.");return; }
        if(cabinet==null) {
            cabinetStage=new Canvas();
            cabinetCaption=new TextBlock { Foreground=Brushes.Honeydew,FontSize=13,FontWeight=FontWeights.SemiBold,Margin=new Thickness(8,4,8,4) };
            var panel=new StackPanel();
            panel.Children.Add(new Border { Background=new SolidColorBrush(Color.FromArgb(200,24,40,34)),CornerRadius=new CornerRadius(6),
                HorizontalAlignment=HorizontalAlignment.Center,Child=cabinetCaption });
            panel.Children.Add(cabinetStage);
            cabinet=Layer(panel);cabinet.SizeToContent=SizeToContent.WidthAndHeight;
            cabinet.Cursor=Cursors.Hand;cabinet.ToolTip="Kliknutím zavřít";
            cabinet.MouseLeftButtonUp+=delegate { cabinet.Hide();cabinetUntil=-1; };
        }
        FillCabinet();
        cabinetUntil=briefly?Now+CabinetShowSeconds:double.PositiveInfinity;
        // Beside her if she is out, otherwise above the tray area of the main screen.
        var area=System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
        double x=witch.IsVisible?witch.Left-340:area.Right-360,y=witch.IsVisible?witch.Top+Height*.2:area.Bottom-260;
        if(witch.IsVisible && x<0) x=witch.Left+Width+10;
        cabinet.Show();Place(cabinet,Math.Max(0,x),Math.Max(0,y));
    }
    // Today's pieces on the top shelf (newest glows), older ones below; at most three shelves.
    void FillCabinet() {
        cabinetStage.Children.Clear();
        int today=curios.Count(c => c.Key.Date==DateTime.Today);
        cabinetCaption.Text="Kabinet kuriozit · dnes "+today+" · celkem "+curios.Count;
        var shown=curios.AsEnumerable().Reverse().Take(ShelfSlots*ShelfRows).ToList();
        int rows=Math.Max(1,(shown.Count+ShelfSlots-1)/ShelfSlots);
        double rowHeight=82;
        cabinetStage.Width=320;cabinetStage.Height=rows*rowHeight+10;
        for(int r=0;r<rows;r++) {
            var shelf=new Image { Source=shelfArt,Width=320,Height=48 };
            Canvas.SetLeft(shelf,0);Canvas.SetTop(shelf,r*rowHeight+44);cabinetStage.Children.Add(shelf);
            for(int s=0;s<ShelfSlots && r*ShelfSlots+s<shown.Count;s++) {
                var item=shown[r*ShelfSlots+s];
                var art=new Image { Source=curioArt[item.Value],Width=44,Height=44,
                    ToolTip=CurioNames[item.Value]+" · "+item.Key.ToString("d. M. HH:mm") };
                if(r==0 && s==0 && item.Key>DateTime.Now.AddMinutes(-1))
                    art.Effect=new System.Windows.Media.Effects.DropShadowEffect { Color=Colors.Gold,BlurRadius=14,ShadowDepth=0,Opacity=.9 };
                Canvas.SetLeft(art,22+s*47);Canvas.SetTop(art,r*rowHeight+4);cabinetStage.Children.Add(art);
            }
        }
    }
    void CabinetFrame() { if(cabinet!=null && cabinet.IsVisible && Now>=cabinetUntil) cabinet.Hide(); }
}
