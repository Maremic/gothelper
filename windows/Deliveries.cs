using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

// Files from Claude: a document Claude wrote for you (meeting notes, a report) lands in Stažené and Abyssa keeps a little
// letter for it under the session scrolls: click = open, right click = show in its folder, × = put away.
// The connector (MCP tool mcp__gothelper__file) copies the file and drops file-<id>.txt into the bridge: line 1 Windows path, line 2 title.
// The letters survive a restart of Abyssa (soubory-od-clauda.txt), at most the last 6; a file deleted meanwhile drops out.
partial class Abyssa {
    class Delivery { public string Path,Title; public DateTime When; }
    readonly List<Delivery> deliveries=new List<Delivery>();
    readonly string deliveriesPath=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","soubory-od-clauda.txt");
    bool deliveriesLoaded;
    const int MaxDeliveries=6;

    void LoadDeliveries() {
        if(deliveriesLoaded) return;
        deliveriesLoaded=true;
        try {
            if(!File.Exists(deliveriesPath)) return;
            foreach(string line in File.ReadAllLines(deliveriesPath)) {
                string[] parts=line.Split('\t');
                long ticks;
                if(parts.Length==3 && long.TryParse(parts[2],out ticks) && File.Exists(parts[0]))
                    deliveries.Add(new Delivery { Path=parts[0],Title=parts[1],When=new DateTime(ticks) });
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void SaveDeliveries() {
        try { File.WriteAllLines(deliveriesPath,deliveries.Select(d => d.Path+"\t"+d.Title.Replace('\t',' ')+"\t"+d.When.Ticks)); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    // Called from PollBridge.
    void NoteDeliveries() {
        LoadDeliveries();
        foreach(string file in Directory.GetFiles(bridgeDir,"file-*.txt")) {
            string[] lines;
            try { lines=new FileInfo(file).Length<=4096?File.ReadAllLines(file):new string[0];File.Delete(file); }
            catch(IOException) { continue; } catch(UnauthorizedAccessException) { continue; }
            string path=lines.Length>0?lines[0].Trim():"";
            if(path.Length==0 || !System.IO.Path.IsPathRooted(path) || !File.Exists(path)) continue;
            string title=lines.Length>1 && lines[1].Trim().Length>0?lines[1].Trim():System.IO.Path.GetFileName(path);
            deliveries.RemoveAll(d => d.Path.Equals(path,StringComparison.OrdinalIgnoreCase));
            deliveries.Insert(0,new Delivery { Path=path,Title=title,When=DateTime.Now });
            if(deliveries.Count>MaxDeliveries) deliveries.RemoveRange(MaxDeliveries,deliveries.Count-MaxDeliveries);
            SaveDeliveries();reelSignature="";nextReelCheck=0;
            if(witch.IsVisible) { bubble.Content="Claude ti poslal soubor: "+title+" (je ve Stažených, klikni na dopis vedle mě)";bubble.IsOpen=true;bubbleUntil=Now+8; }
            else tray.ShowBalloonTip(6000,Jmeno(1),"Soubor od Clauda: "+title,System.Windows.Forms.ToolTipIcon.Info);
        }
        if(deliveries.RemoveAll(d => !File.Exists(d.Path))>0) { SaveDeliveries();reelSignature=""; }
    }
    string DeliverySignature() { return string.Join("|",deliveries.Select(d => d.Path)); }

    UIElement DeliveryLetter(Delivery d) {
        var row=new DockPanel();
        var close=new TextBlock { Text=" ×",FontSize=14,FontWeight=FontWeights.Bold,Foreground=new SolidColorBrush(Color.FromRgb(90,60,60)),
            ToolTip="Uklidit dopis (soubor zůstane ve Stažených)",Cursor=Cursors.Hand,VerticalAlignment=VerticalAlignment.Center };
        DockPanel.SetDock(close,Dock.Right);row.Children.Add(close);
        row.Children.Add(new TextBlock { Text="📄 "+d.Title,FontSize=13,Foreground=new SolidColorBrush(Color.FromRgb(30,50,42)),
            TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=230,VerticalAlignment=VerticalAlignment.Center });
        var paper=new Border { Child=row,Padding=new Thickness(8,3,8,4),Margin=new Thickness(0,0,0,4),CornerRadius=new CornerRadius(3),
            Background=new SolidColorBrush(Color.FromArgb(240,246,240,222)),BorderBrush=new SolidColorBrush(Color.FromRgb(120,90,60)),BorderThickness=new Thickness(1),
            Cursor=Cursors.Hand,HorizontalAlignment=reelRight?HorizontalAlignment.Left:HorizontalAlignment.Right,
            ToolTip=d.Path+"\nKlik = otevřít · pravý klik = ukázat ve složce" };
        string path=d.Path;
        close.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e) {
            e.Handled=true;deliveries.RemoveAll(x => x.Path==path);SaveDeliveries();reelSignature="";reelForce=true;nextReelCheck=0;
        };
        paper.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e) {
            if(e.Handled) return;
            e.Handled=true;
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute=true }); } catch(System.ComponentModel.Win32Exception) { Say("Soubor nejde otevřít."); }
        };
        paper.MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e) {
            e.Handled=true;
            try { Process.Start("explorer.exe","/select,\""+path+"\""); } catch(System.ComponentModel.Win32Exception) {}
        };
        return paper;
    }
}
