using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// Stav připojení po krocích na stránce prvního nastavení (Profile.cs, SetupClaudePage; docs/plan-verejne-bety.md, GH-03).
// Každý krok má vlastní důkaz a co se neověřilo, zůstane vidět jako neověřené:
//  • Claude, Python: našlo je hledání (ClaudeDiscovery.cs), nebo dorazila zkušební zpráva (hook je Python spuštěný Claudem),
//  • projekt a hook: zkušební zpráva přišla z téhle složky,
//  • odpověď: Claude na zprávu odpověděl, takže je přihlášený,
//  • MCP (nástroje Abyssy v Claudovi): Claude na žádost zavolal nástroj status, connect.py to zapíše do mostu (mcp-overeni.txt).
// Výsledek patří prostředí a projektu (pripojeni.txt), takže přežije restart a po změně prostředí neplatí.
// Test: tests/pripojeni_check.py. Překlady: lang/en/setup.txt.
internal sealed class SetupFacts {
    internal bool Bridge;                       // zapnutý místní konektor
    internal ClaudeDiscovery.Probe Scan;        // co o vybraném prostředí ví hledání, null = nehledalo se
    internal string Cwd="",Distro="",Date="";   // projekt, ze kterého zpráva přišla; Date = ověřeno dřív, ne teď
    internal bool Foreign,Waiting,Reply,Failed,Mcp;
}
internal sealed class SetupStep { internal string Name,Text;internal int State; }   // State: 1 = ověřeno, 0 = neověřeno, -1 = problém

partial class Abyssa {
    internal static List<SetupStep> SetupStepList(SetupFacts f) {
        var steps=new List<SetupStep>();
        Action<string,int,string> add=(name,state,text) => steps.Add(new SetupStep { Name=T(name),State=state,Text=text });
        bool arrived=f.Bridge && f.Cwd.Length>0 && !f.Foreign;
        string proof=f.Date.Length>0?T("ověřeno {0}",f.Date):T("ověřeno zkušební zprávou"),none=T("neověřeno");
        var scan=f.Scan;
        if(arrived || scan!=null && scan.Usable) add("Claude Code",1,arrived?proof:T("nalezen"));
        else add("Claude Code",0,none+" · "+T("klikni na Najít Clauda v počítači"));
        if(arrived || scan!=null && scan.Python=="") add("Python",1,arrived?proof:T("nalezen"));
        else if(scan!=null) add("Python",-1,scan.Python=="neni"?T("chybí, konektor ho potřebuje (3.8 nebo novější)"):T("verze {0} je stará, konektor potřebuje 3.8 nebo novější",scan.Python));
        else add("Python",0,none);
        add("Místní konektor v Abysse",f.Bridge?1:-1,f.Bridge?T("zapnutý"):T("vypnutý, zapni ho výše"));
        if(f.Bridge && f.Foreign) add("Projekt a hook",-1,T("zpráva přišla z jiného prostředí ({0}), než je vybrané",f.Cwd));
        else add("Projekt a hook",arrived?1:0,arrived?f.Cwd+" · "+proof:none+" · "+T("připoj projekt a pošli zkušební zprávu; když nedorazí, zkontroluj v nové session /hooks"));
        if(arrived && f.Reply) add("Odpověď Clauda",1,proof);
        else if(arrived && f.Failed) add("Odpověď Clauda",-1,T("skončila chybou, podívej se do terminálu na přihlášení a limit"));
        else add("Odpověď Clauda",0,!arrived?none:f.Waiting?T("Claude čeká na povolení v terminálu, povol mu nástroj gothelper"):T("čekám, až Claude odpoví"));
        if(arrived && f.Mcp) add("Nástroje Abyssy (MCP)",1,proof);
        else if(arrived && f.Reply) add("Nástroje Abyssy (MCP)",-1,T("Claude odpověděl, ale nástroj nezavolal. Zkontroluj v něm /mcp: gothelper má být připojený"));
        else add("Nástroje Abyssy (MCP)",0,none);
        return steps;
    }

    // ---- zapamatované ověření: prostředí, projekt, datum, odpověď, MCP ----
    internal static string SetupRecord(string key,string cwd,string date,bool reply,bool mcp) {
        return string.Join("\t",key,cwd.Replace("\t"," "),date,reply?"1":"0",mcp?"1":"0");
    }
    // Doplní f z uloženého řádku, jen když patří témuž prostředí. Řádek nese skutečnou distribuci; „wsl:“ (automatický výběr) bere každou.
    internal static bool SetupRecall(string line,string key,SetupFacts f) {
        string[] p=(line??"").Split('\t');
        if(p.Length!=5 || p[0]!=key && !(key=="wsl:" && p[0].StartsWith(key)) || p[1].Length==0) return false;
        f.Distro=p[0].StartsWith("wsl:")?p[0].Substring(4):"";f.Cwd=p[1];f.Date=p[2];f.Reply=p[3]=="1";f.Mcp=p[4]=="1";
        return true;
    }
    // 0 = WSL, 1 = Docker, 2 = Windows; u prvních dvou i která distribuce nebo kontejner.
    string SetupKey(int choice) {
        return choice==0?"wsl:"+(ReadSetting(SetupFile("claude-wsl"))??""):choice==1?"docker:"+(ReadSetting(SetupFile("claude-docker"))??""):"windows";
    }
    // Zkušební zpráva z WSL nesmí potvrdit Docker nebo Windows a naopak. Z Dockeru ani z Windows distribuci nepoznáme (prázdná).
    internal static bool SetupForeign(string key,string distro) {
        if(key.StartsWith("wsl:")) return string.IsNullOrEmpty(distro) || key.Length>4 && key.Substring(4)!=distro;
        return !string.IsNullOrEmpty(distro);
    }
    // MCP server zapsal, která session (klíč) a složka si nástroj zavolala; na macOS klíč nezná, pak rozhodne složka.
    internal static bool SetupMcp(string[] marker,string key,string cwd) {
        string by=marker.Length>0?marker[0].Trim():"";
        return by.Length>0?by==key:marker.Length>1 && cwd.Length>0 && marker[1].Trim()==cwd;
    }

    // challenge = text zkušební zprávy, sent = kdy vznikl. Živá session má přednost, jinak platí uložené ověření.
    SetupFacts ReadSetupFacts(int choice,string challenge,DateTime sent,ClaudeDiscovery.Probe scan) {
        string key=SetupKey(choice),file=SetupFile("pripojeni");
        var f=new SetupFacts { Bridge=bridgeEnabled,Scan=scan };
        if(!bridgeEnabled) return f;
        var live=sessions.Values.FirstOrDefault(s => challenge.Length>0 && s.Prompt==challenge && s.Changed>=bridgeStarted);
        if(live==null) { SetupRecall(ReadSetting(file),key,f);return f; }
        f.Cwd=live.Cwd;f.Distro=live.Distro;f.Foreign=SetupForeign(key,live.Distro);
        if(f.Foreign) return f;
        f.Waiting=live.State=="waiting";f.Failed=live.FailKind.Length>0;f.Reply=live.State=="idle" && !f.Failed;
        string marker=Path.Combine(bridgeDir,"mcp-overeni.txt");
        f.Mcp=File.Exists(marker) && File.GetLastWriteTimeUtc(marker)>=sent && SetupMcp(ReadMarker("mcp-overeni.txt"),live.Key,live.Cwd);
        // Co se u téhle zprávy jednou potvrdilo, platí dál, i když session mezitím dělá něco jiného.
        string record=SetupRecord(choice==0?"wsl:"+live.Distro:key,f.Cwd,DateTime.Now.ToString("d. M. yyyy"),f.Reply,f.Mcp);
        if(ReadSetting(file)!=record) WriteSetting(file,record);
        return f;
    }

    // Seznam se překreslí, jen když se něco změnilo (stránka se ptá každou vteřinu).
    static void ShowSetupSteps(Panel list,List<SetupStep> steps) {
        string now=string.Join("\n",steps.Select(s => s.State+s.Name+s.Text));
        if((list.Tag as string)==now) return;
        list.Tag=now;list.Children.Clear();
        foreach(var s in steps) list.Children.Add(new TextBlock { Text=(s.State>0?"✔ ":s.State<0?"⚠ ":"○ ")+s.Name+": "+s.Text,TextWrapping=TextWrapping.Wrap,FontSize=14,
            Foreground=s.State>0?Brushes.PaleGreen:s.State<0?Brushes.Orange:Brushes.LightGray,Margin=new Thickness(0,2,0,2) });
    }

    // První úkol v ověřeném projektu: karta v pultu, nic se samo nespustí. Jen čte, ať si nový člověk nic nerozbije.
    void OfferFirstTask(string distro,string cwd) {
        ShowPult();
        RouteCardBack(TargetLabel(distro,cwd,KnownFolders()),T("První úkol"),FirstTask,"",T("zkus ho přes Nová session; jen čte a nic nemění."));
    }
    static string FirstTask { get { return T("Projdi tenhle projekt a v pěti větách napiš, co dělá a kde v něm začít. Nic neměň."); } }
}
