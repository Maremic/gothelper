using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// Na kterém účtu Claude session běží (uživatel 17. 12. 2026: „jako máme oddělené projekty, vidět badge podle účtu“).
// Vedle kulaté pečeti projektu (Projects.cs) je hranatý štítek účtu se jménem: na svitku zkráceným, na kartě v pultu celým.
// E-mail a kredity jsou v bublině. S jediným účtem se neukazuje nic, není co rozlišovat.
// Jméno a barvu jde změnit v %LOCALAPPDATA%\Gothelper\ucty-odznaky.txt (menu Nový Claude → Odznaky účtů); bez řádku platí
// jméno složky (~/.claude-firma = firma), u výchozího ~/.claude začátek e-mailu, a barva podle pořadí účtu.
partial class Abyssa {
    static readonly string badgesPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","ucty-odznaky.txt");
    const string BadgesDefault="# Odznaky účtů na svitcích a kartách session. Složka účtu = jméno | barva\r\n"+
        "# Příklad: .claude-firma = firma | #2E7D8C\r\n# Co tu není, dostane jméno a barvu samo.\r\n";
    static readonly string[] badgeColors={ "#3A6EA5","#8A5A9E","#2E7D8C","#9A6A2E","#5E7F3A","#A34D5E" };
    List<ClaudeAccount> badgeAccounts=new List<ClaudeAccount>();
    double badgeRead=-10;
    DateTime badgeStamp;

    // Část e-mailu před zavináčem nebo přípona složky. Čistá funkce: kontroluje ji tests/ProjectAccountCheck.cs.
    static string BadgeName(string folder,string email) {
        string name=Path.GetFileName(folder.TrimEnd('/'));
        if(name.StartsWith(".claude-") && name.Length>8) return name.Substring(8);
        return email.IndexOf('@')>0?email.Substring(0,email.IndexOf('@')):"claude";
    }
    static string BadgeShort(string name) { return name.Length<=5?name:name.Substring(0,4)+"."; }

    // Údaje štítku účtu (jméno, barva, popisek) – pro štítek na ploše i pro webový pult (WebPult.cs).
    // null = účet neznáme (starší konektor) nebo je jen jeden.
    sealed class BadgeInfo { public string Name,Tip;public Color Color; }
    BadgeInfo AccountBadgeInfo(SessionInfo s) {
        if(s==null || s.Account.Length==0) return null;
        if(Now-badgeRead>5) {   // svitky se překreslují často, soubory stačí číst jednou za chvíli
            badgeRead=Now;badgeAccounts=ReadAccounts();
            var stamp=File.GetLastWriteTimeUtc(badgesPath);
            if(stamp!=badgeStamp) { badgeStamp=stamp;reelSignature=null; }
        }
        int at=badgeAccounts.FindIndex(a => a.Folder==s.Account);
        if(at<0 || badgeAccounts.Count<2) return null;
        var account=badgeAccounts[at];
        var parts=SettingTextIn(badgesPath,Path.GetFileName(account.Folder),"").Split('|').Select(p => p.Trim()).ToArray();
        return new BadgeInfo { Name=parts[0].Length>0?parts[0]:BadgeName(account.Folder,account.Email),
            Color=(parts.Length>1 && parts[1].Length>0?ParseTone(parts[1]):null) ?? ParseTone(badgeColors[at%badgeColors.Length]) ?? Colors.SteelBlue,
            Tip=T("Účet: {0}",AccountName(account)+AccountCredits(account)) };
    }
    FrameworkElement AccountBadge(SessionInfo s,bool full) {
        var b=AccountBadgeInfo(s);
        if(b==null) return null;
        return new Border { Background=new SolidColorBrush(b.Color),BorderBrush=new SolidColorBrush(Color.FromArgb(0x90,255,255,255)),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(3),Padding=new Thickness(4,0,4,1),Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center,
            ToolTip=b.Tip,
            Child=new TextBlock { Text=full?b.Name:BadgeShort(b.Name),FontSize=full?11.5:10.5,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White } };
    }
    void BadgesEdit() {
        try { if(!File.Exists(badgesPath)) File.WriteAllText(badgesPath,BadgesDefault,new System.Text.UTF8Encoding(true)); }
        catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        MessagesEdit(badgesPath);
    }
}
