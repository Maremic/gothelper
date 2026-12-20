using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

// "Náhodné video z kanálu": one click, a random video from the user's favourite YouTube channel opens in a pinned Brave
// window and then keeps playing the channel's uploads. The channel's public RSS lists its 15 newest videos (no API key).
// The channel is a setting, nothing is hard-coded: put its id (UC…) into %LOCALAPPDATA%\Gothelper\youtube-kanal.txt.
// Without that file (or with an invalid id) the menu item stays hidden (Scene.cs, menu.Opening).
partial class Abyssa {
    string lastChannelVideo="";
    // Channel id from youtube-kanal.txt, or null when it is not set.
    string ChannelId() {
        try {
            string file=Path.Combine(Path.GetDirectoryName(memory),"youtube-kanal.txt");
            if(File.Exists(file)) { string id=File.ReadAllText(file).Trim();if(Regex.IsMatch(id,"^UC[\\w-]{22}$")) return id; }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return null;
    }
    async void RandomChannelVideo() {
        string channel=ChannelId(),feed;
        if(channel==null) { Say("Nejdřív vlož id kanálu (UC…) do youtube-kanal.txt.");return; }
        try {
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            using(var client=new WebClient { Encoding=System.Text.Encoding.UTF8 })
                feed=await client.DownloadStringTaskAsync("https://www.youtube.com/feeds/videos.xml?channel_id="+channel);
        } catch(WebException) { Say("YouTube teď neodpovídá.");return; }
        var ids=Regex.Matches(feed,"<yt:videoId>([\\w-]{11})</yt:videoId>").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
        if(ids.Count==0) { Say("Na kanálu jsem nenašla žádné video.");return; }
        if(ids.Count>1) ids.Remove(lastChannelVideo);
        string video=ids[new Random().Next(ids.Count)];lastChannelVideo=video;
        // list=UU… = the channel's uploads, so the next videos follow on their own.
        var url=new Uri("https://www.youtube.com/watch?v="+video+"&list=UU"+channel.Substring(2));
        string brave=BravePath();
        if(brave!=null) PinBrave(brave,url);else OpenMediaWindow(url.AbsoluteUri);
    }
}
