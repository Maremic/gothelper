using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// Zkušební „kolega“ pro Tým v síti (windows/Team.cs): na jednom počítači předstírá další Abyssu,
// takže jde vyzkoušet přehled, žebříček a ťuknutí bez druhého PC. Bere týmový klíč z %LOCALAPPDATA%\Gothelper\tym-klic.txt.
//   TeamPeer.exe peer [přezdívka] [minut]  – posílá vymyšlená čísla každých 10 s a vypisuje platné zprávy, které přijdou
//   TeamPeer.exe tap "text"                – pošle ťuknutí všem
//   TeamPeer.exe card "text"               – pošle všem kartu se žebříčkem
// Sestavení: csc /out:TeamPeer.exe TeamPeer.cs (stejný csc jako windows\Spustit.cmd).
static class TeamPeer {
    const int Port=47613;
    static string key, id="peer"+Guid.NewGuid().ToString("N").Substring(0,8), nick="Zkušební kolega";

    static string Sign(string text) {
        using(var h=new HMACSHA256(Encoding.UTF8.GetBytes(key)))
            return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();
    }
    static void Send(UdpClient udp,Dictionary<string,string> f) {
        f["v"]="1";f["id"]=id;f["nick"]=nick;f["ts"]=DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();f["m"]=Guid.NewGuid().ToString("N").Substring(0,12);
        string body=string.Join("\n",f.Select(x => x.Key+"="+x.Value));
        byte[] bytes=Encoding.UTF8.GetBytes(body+"\nsig="+Sign(body));
        udp.Send(bytes,bytes.Length,new IPEndPoint(IPAddress.Broadcast,Port));
        udp.Send(bytes,bytes.Length,new IPEndPoint(IPAddress.Loopback,Port));
    }
    static int Main(string[] args) {
        // TEAMPEER_KEY = jiný soubor s klíčem (zkouška bez sahání na skutečný klíč).
        string path=Environment.GetEnvironmentVariable("TEAMPEER_KEY")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","tym-klic.txt");
        if(!File.Exists(path)) { Console.WriteLine("Chybí týmový klíč "+path+" – nejdřív zapni sdílení v Abysse.");return 1; }
        key=File.ReadAllText(path).Trim();
        string mode=args.Length>0?args[0]:"peer";
        var udp=new UdpClient();
        udp.Client.SetSocketOption(SocketOptionLevel.Socket,SocketOptionName.ReuseAddress,true);
        udp.EnableBroadcast=true;
        udp.Client.Bind(new IPEndPoint(IPAddress.Any,Port));
        if(mode=="tap" || mode=="card") {
            Send(udp,new Dictionary<string,string> { {"t",mode},{"to","*"},{"text",args.Length>1?args[1]:""} });
            Console.WriteLine("Posláno: "+mode);return 0;
        }
        if(args.Length>1) nick=args[1];
        int minutes=args.Length>2?int.Parse(args[2]):5;
        new Thread(delegate() {
            while(true) {
                var from=new IPEndPoint(IPAddress.Any,0);
                string text=Encoding.UTF8.GetString(udp.Receive(ref from));
                int cut=text.LastIndexOf("\nsig=");
                if(cut<0) continue;
                bool ok=Sign(text.Substring(0,cut))==text.Substring(cut+5).Trim();
                if(text.Contains("id="+id+"\n")) continue;
                Console.WriteLine((ok?"PLATNÁ":"ŠPATNÝ PODPIS")+" od "+from+":\n  "+text.Substring(0,cut).Replace("\n"," | "));
            }
        }) { IsBackground=true }.Start();
        var rnd=new Random();
        var end=DateTime.Now.AddMinutes(minutes);
        while(DateTime.Now<end) {
            Send(udp,new Dictionary<string,string> {
                {"t","stat"},{"sess","3"},{"work",rnd.Next(0,4).ToString()},{"wait","1"},{"agents",rnd.Next(0,5).ToString()},
                {"five",rnd.Next(10,90).ToString()},{"week","47"},{"weekDay",(4+rnd.Next(0,60)/10.0).ToString(System.Globalization.CultureInfo.InvariantCulture)},{"active7","754"},{"par7","2.4"},{"max7","6"},
                {"done7","61"},{"donePrev","48"},{"focus7","95"},{"human7","1630"},{"hfocus7","112"} });
            Thread.Sleep(10000);
        }
        Send(udp,new Dictionary<string,string> { {"t","bye"} });
        return 0;
    }
}
