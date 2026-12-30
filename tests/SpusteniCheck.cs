using System;
using System.Linq;

// Pro tests/spusteni_check.py: kam se otevře nová session a kdy se start považuje za potvrzený (windows/Launch.cs, WslSetup.cs).
partial class Abyssa {
    static string Target(string text,string[] known,string preferred="",string[] installed=null,bool wsl=true) {
        var t=PickTarget(text,known,preferred,installed ?? new string[0],wsl);
        return t.Problem.Length>0?t.Problem+(t.Choices.Count>0?" "+string.Join(",",t.Choices):""):t.Distro+"|"+t.Cwd;
    }
    internal static int SpusteniCheck() {
        var one=new[]{ "Ubuntu\t/home/user/web","Ubuntu\t/home/user/api" };
        var two=new[]{ "Ubuntu\t/home/user/web","Debian\t/home/user/web","Debian\t/srv/x" };
        // Neurčitá nebo nepoužitelná cesta se nenahradí jiným projektem.
        if(Target("",one)!="slozka" || Target(null,one)!="slozka" || Target("web",one)!="slozka" || Target(@"C:\web",one)!="slozka" || Target("C:/web",one)!="slozka") return 1;
        if(Target("/home/user/x\"; rm -rf /",one)!="slozka" || Target("/home/$(id)",one)!="slozka" || Target("/a\nb",one)!="slozka" || Target("/a'b",one)!="slozka") return 2;
        // Stejná cesta ve dvou distribucích: nehádat, nabídnout obě; s předponou je to jasné.
        if(Target("/home/user/web",two)!="distribuce Ubuntu:/home/user/web,Debian:/home/user/web") return 3;
        if(Target("Debian:/home/user/web",two)!="Debian|/home/user/web" || Target("/srv/x/",two)!="Debian|/srv/x" || Target("/home/user/api",one)!="Ubuntu|/home/user/api") return 4;
        // Nová složka: zvolená distribuce, jinak jediná možná, jinak se zeptat.
        if(Target("/nova",two,"Debian")!="Debian|/nova" || Target("/nova",one)!="Ubuntu|/nova" || !Target("/nova",two).StartsWith("distribuce ")) return 5;
        if(Target("/nova",new string[0],"",new[]{"Ubuntu"})!="Ubuntu|/nova" || Target("/nova",new string[0])!="wsl" || Target("/",one)!="Ubuntu|/") return 6;
        // Nastavený Docker nebo Windows: do WSL jen u složky, kde tam Claude už běžel, nebo s výslovnou distribucí.
        if(Target("/nova",one,"",null,false)!="prostredi" || Target("/home/user/web",one,"",null,false)!="Ubuntu|/home/user/web" || Target("Ubuntu:/nova",one,"",null,false)!="Ubuntu|/nova") return 7;
        if(TargetLabel("Debian","/home/user/web",two)!="Debian:/home/user/web" || TargetLabel("Debian","/srv/x",two)!="/srv/x" || TargetLabel("",null,two)!="") return 8;
        // Potvrzení: jen zmizení obou souborů, ne otevřený terminál.
        if(LaunchStep(false,false,1)!="hotovo" || LaunchStep(false,false,500)!="hotovo") return 9;
        if(LaunchStep(true,false,14)!="otevira" || LaunchStep(false,true,15)!="pomalu" || LaunchStep(true,false,60)!="terminal" || LaunchStep(false,true,60)!="claude") return 10;
        if(string.Join(",",UsableDistros(new[]{"docker-desktop","Ubuntu","docker-desktop-data",null,"","Debian"}))!="Ubuntu,Debian") return 11;
        if(ProjectKey("Debian:/home/user/web")!=ProjectKey("/home/user/web") || ProjectKey("/home/user/web")!="web") return 12;
        return 0;
    }
    internal static string CheckScriptFor(string cwd) { return CheckScript(cwd); }
}
static class SpusteniCheckEntry {
    [STAThread] static int Main(string[] args) {
        if(args.Length>0) { Console.Out.Write(Abyssa.CheckScriptFor(args[0]));return 0; }
        return Abyssa.SpusteniCheck();
    }
}
