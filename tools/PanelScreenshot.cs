using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Snímek pultu do README na vymyšlených datech. Sestavuje a pouští ho tools/panel_screenshot.py (tam je i proč).
// Okno stojí mimo obrazovku, neběží žádné časovače ani most ke Claudovi: session, povolení a pomocníci jsou jen tady v kódu.
partial class Abyssa {
    static SessionInfo Sample(string key,string title,string folder,string state,int minutes) {
        DateTime at=DateTime.UtcNow.AddMinutes(-minutes);
        return new SessionInfo { Key=key,Title=title,Folder=folder,Cwd="/home/user/"+folder,Place="/home/user/"+folder+"|main",
            State=state,Activity="",Prompt="",Distro="Ubuntu",Handoff="",HandoffNote="",TmuxPane="%1",Context=30,Changed=at,BriefTime=at };
    }
    internal static void PanelScreenshot(string output,bool cs,string kind) {
        new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        LoadSkin(AppDomain.CurrentDomain.BaseDirectory);
        var app=new Abyssa(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"abyssa.png"));
        app.frames.Stop();
        Directory.CreateDirectory(app.bridgeDir);
        if(kind=="nastaveni") { app.HubCheck();app.OpenHub();Capture(app.hubWindow,output);Environment.Exit(0); }
        if(kind.StartsWith("napoveda")) { app.HelpCheck();int.TryParse(kind.Substring(8),out app.helpChapter);app.OpenHelp();Capture(app.helpWindow,output);Environment.Exit(0); }
        File.WriteAllText(pultAllPath,"1");       // všechny karty pod sebou, ne po jedné
        File.WriteAllText(workersOpenPath,"1");   // rozbalení pomocníci

        var pay=Sample("a1",cs?"Platba kartou":"Card payments","shop","waiting",3);
        var docs=Sample("a2",cs?"Návod k API":"API guide","docs","idle",6);
        docs.BriefKind="question";
        docs.BriefQuestion=cs?"Příklady v návodu mám napsat v Pythonu, nebo v TypeScriptu?":"Should the examples in the guide be in Python or TypeScript?";
        var search=Sample("a3",cs?"Rychlejší hledání":"Faster search","shop","idle",12);
        search.BriefKind="done";
        search.BriefQuestion=cs?"Hledání má nový index, všech 48 testů prošlo.":"Search has a new index; all 48 tests pass.";
        var lead=Sample("a4",cs?"Přechod na novou verzi":"Framework upgrade","shop","working",1);
        foreach(var s in new[]{pay,docs,search,lead}) app.sessions[s.Key]=s;
        app.openAsks=new List<AskInfo> { new AskInfo { Key="perma1-1",Folder="shop",Created=pay.Changed,
            Options=cs?new[]{"Povolit","Zamítnout"}:new[]{"Allow","Deny"},
            Question=cs?"Spustit příkaz\nPříkaz: npm run test:payments":"Run a command\nCommand: npm run test:payments" } };
        // Pomocníci přes stejný soubor, jaký píše connect.py – čte ho ReadWorkers.
        var lines=new List<string>();
        string[] names=cs?new[]{"Košík","Přihlášení","E-maily"}:new[]{"Cart","Sign-in","Emails"};
        for(int i=0;i<names.Length;i++) {
            string id="sample-worker-"+i,key=SessionKeyOf(id);
            var worker=Sample(key,names[i],"shop",i==0?"idle":"working",4-i);
            if(i==0) worker.BriefKind="done";
            app.sessions[key]=worker;
            lines.Add(string.Join("\t",names[i],"w"+i,id,"/home/user/shop",DateTimeOffset.UtcNow.AddMinutes(-9+i).ToUnixTimeSeconds().ToString()));
        }
        File.WriteAllLines(Path.Combine(app.bridgeDir,"workers-"+lead.Key+".txt"),lines);

        app.ShowPult();
        app.pult.Width=700;app.pult.Height=810;
        app.PultFrame();
        Capture(app.pult,output);
        Environment.Exit(0);
    }
    // Nech WPF okno rozložit a vykreslit, pak ho převeď na obrázek ve dvojnásobném rozlišení.
    static void Capture(Window window,string output) {
        window.Dispatcher.Invoke(new Action(delegate {}),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var view=(FrameworkElement)window.Content;
        var picture=new RenderTargetBitmap((int)(view.ActualWidth*2),(int)(view.ActualHeight*2),192,192,PixelFormats.Pbgra32);
        var back=new DrawingVisual();
        using(var d=back.RenderOpen()) d.DrawRectangle(window.Background,null,new Rect(0,0,view.ActualWidth,view.ActualHeight));
        picture.Render(back);picture.Render(view);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(picture));
        using(var file=File.Create(output)) png.Save(file);
    }
    // Nápověda (tests/napoveda_check.py): každá kapitola má obsah, anglicky v ní nezbyla čeština a karta ji nabídne jen jednou.
    void HelpCheck() {
        Action<bool,string> need=(ok,what) => { if(!ok) throw new InvalidOperationException(what); };
        var texts=new List<string>();
        Action<DependencyObject> collect=null;
        collect=o => {
            var t=o as System.Windows.Controls.TextBlock;if(t!=null) texts.Add(t.Text);
            foreach(var child in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) collect(child);
        };
        for(helpChapter=0;helpChapter<helpTitles.Length;helpChapter++) {
            OpenHelp();need(helpPage.Children.Count>5,"prázdná kapitola "+helpTitles[helpChapter]);collect(helpWindow);
        }
        helpChapter=0;helpWindow.Close();
        if(Language!="cs") foreach(string t in texts)
            need(!System.Text.RegularExpressions.Regex.IsMatch(t,"[ěščřžýáíéúůďťňĚŠČŘŽÝÁÍÉÚŮĎŤŇ]"),"nepřeložený text: "+t);
        sessions["zkouska"]=Sample("zkouska","","shop","idle",0);
        var live=new HashSet<string>();
        GuideHelp(live);need(!live.Contains("help"),"nabídka před prvním zadáním");
        sessions["zkouska"].PromptStamp=1;sessions["zkouska"].Changed=bridgeStarted.AddMinutes(1);
        GuideHelp(live);need(guideHints.ContainsKey("help"),"nabídka nápovědy nepřišla");
        guideHints["help"].Seen=true;live.Clear();GuideHelp(live);need(live.Contains("help"),"ukázaná nabídka zmizela sama");
        helpOffered=null;live.Clear();GuideHelp(live);need(!live.Contains("help"),"nabídka se po restartu vrátila");   // jako po restartu
        sessions.Clear();guideHints.Clear();
    }
    // Okno Nastavení a nástroje nad skutečnou nabídkou (tests/nastaveni_okno_check.py): výjimka = chyba.
    void HubCheck() {
        Action<bool,string> need=(ok,what) => { if(!ok) throw new InvalidOperationException(what); };
        var top=mainMenu.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().ToList();
        need(top.Count<=10,"hlavní nabídka má "+top.Count+" položek");
        need(!toolGroups.Any(g => g.Name=="Ostatní"),"položky mimo plán");
        OpenHub();
        foreach(var g in toolGroups) { hubGroup=g.Name;DrawHub();need(hubPage.Children.Count>1,"prázdná skupina "+g.Name); }
        Func<int> found=() => hubPage.Children.OfType<System.Windows.Controls.Button>().Count();
        hubSearch.Text="PULT PO STARTU";
        bool cs=Language=="cs";
        if(cs) {
            need(found()==1,"hledání položky: "+found());
            hubPage.Children.OfType<System.Windows.Controls.Button>().First().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            need(!PultAtStart,"klik nevypnul volbu");
            hubSearch.Text="tenky";need(found()>=2,"hledání v podnabídce bez diakritiky: "+found());
        }
        hubSearch.Text="qqqq";need(found()==0,"hledání nesmyslu");
        hubWindow.Close();
        hubGroup=null;
    }
}
static class PanelScreenshotEntry {
    [STAThread] static int Main(string[] a) {
        try { Abyssa.PanelScreenshot(a[0],a[1]=="cs",a.Length>2?a[2]:"panel"); } catch(Exception e) { Console.Error.WriteLine(e);return 1; }
        return 0;
    }
}
