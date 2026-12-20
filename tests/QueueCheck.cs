using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Kontrola fronty sloučené se svitky (windows/VelinQueue.cs) bez spuštění Abyssy: postaví levý sloupec velínu skutečným kódem
// (rám, karty z BuildPultRow, svitky ze Scroll) nad vymyšlenými session, ověří chování a uloží PNG k prohlédnutí.
// Překládá se se všemi zdroji windows/*.cs a přepínačem /main:QueueCheckEntry; program musí ležet ve složce s obrázky.
//   QueueCheck.exe <výstup.png>
partial class Abyssa {
    public static int QueueCheckMain(string output) {
        // Konstruktor by spustil celou Abyssu (ikona, klávesy, hlídače). Vezme se prázdný objekt a doplní se jen prázdné seznamy.
        var a=(Abyssa)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Abyssa));
        foreach(var f in typeof(Abyssa).GetFields(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public))
            if(f.FieldType.IsGenericType && f.FieldType.GetConstructor(Type.EmptyTypes)!=null && f.GetValue(a)==null) f.SetValue(a,Activator.CreateInstance(f.FieldType));
        typeof(Abyssa).GetField("clock",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(a,System.Diagnostics.Stopwatch.StartNew());
        string empty=Path.Combine(Path.GetTempPath(),"abyssa-queuecheck");Directory.CreateDirectory(empty);   // ať se nečtou skutečné session
        typeof(Abyssa).GetField("bridgeDir",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(a,empty);
        return a.QueueCheckRun(output);
    }
    int QueueCheckRun(string output) {
        var bad=new List<string>();
        Action<bool,string> must=(ok,what) => { if(!ok) bad.Add(what); };
        string folder=AppDomain.CurrentDomain.BaseDirectory;
        reelStack=new StackPanel();reelRight=true;
        scrollBitmap=TrimPose(LoadArt(Path.Combine(folder,"session-scroll.png")));
        var now=DateTime.UtcNow;
        must(ProjectKey("/home/x/wt-gothelp-pult")=="gothelp" && ProjectKey("/home/x/a/wt-neco")=="a" && ProjectKey("/tmp/x")=="","projekt se podle složky poznal špatně");
        projectsRead=1e9;   // nečíst projekty.txt; názvy a barvy jako v uživatelově nastavení
        projects["a"]=new Project { Key="a",Name="Web",Mark="A",Wax=new SolidColorBrush(ParseTone("#B5622B").Value) };
        projects["gothelp"]=new Project { Key="gothelp",Name="Gothelper",Mark="G",Wax=new SolidColorBrush(ParseTone("#2F7D5B").Value) };
        Func<string,string,string,string,string,SessionInfo> add=(key,title,state,kind,text) => {
            var s=new SessionInfo { Key=key,Title=title,State=state,Activity="think",Folder="gothelp",Prompt="",Cwd=title.StartsWith("a ·")?"/home/x/a":"/home/x/gothelp",Distro="",Handoff="",HandoffNote="",Place="",Context=31,
                BriefKind=kind,BriefQuestion=kind=="question"?text:"",BriefContext=kind=="done"?text:"",BriefTime=now,Changed=now };
            sessions[key]=s;return s;
        };
        add("s1","a · prod chyby","idle","question","Zapsat 23 otisků jako „na později“, nebo je chceš nejdřív projít?");
        add("s2","a · booxy","working","","");
        add("s3","gothelp · pult","working","","");add("s5","a · bilance hodin","working","","");
        add("s4","a · baselinker","idle","done","Opraveno a pushnuto, čeká na nasazení. Test prošel.");
        openAsks=new List<AskInfo> { new AskInfo { Key="perms2-1",Folder="a",Question="Pushnout větev?\n⚠ změní vzdálený repozitář\ngit push origin fix/prod-chyby-1512",Options=new[]{"Povolit","Zamítnout"},Created=now } };

        pultList=new StackPanel { Margin=new Thickness(10,6,10,6) };
        var body=new StackPanel();body.Children.Add(pultList);
        velinGrid=new Grid();var whole=new DockPanel();whole.Children.Add(velinGrid);   // „velín je zapnutý“
        var frame=BuildQueueFrame();velinQueue.Children.Add(reelStack);
        velinLive=true;velinCompactCards=true;velinCardsRead=velinQueueRead=Now+1e6;velinQueueWanted=true;   // nečíst velin.txt
        bool windowMode=TermMode()=="okno";
        if(!windowMode) { Console.WriteLine("PŘESKOČENO: pult-terminal-rezim.txt není „okno“");return 2; }
        QueuePlace();
        must(pultList.Parent==velinQueue,"karty se nepřenesly do rámu");
        var items=PultItems();
        must(items.Count==3,"čekat mají 3, je "+items.Count);
        var order=new List<UIElement>();
        foreach(var i in QueueOrder(items)) { var row=BuildPultRow(i);pultRows[i.Key]=row;QueueHeading(order,i);order.Add(row.View); }
        foreach(var view in order) pultList.Children.Add(view);
        must(order.Count==5,"dvě skupiny s nadpisem a tři karty, prvků je "+order.Count);
        ProjectRowFrame(new HashSet<string>(new[]{"s1","s2"}));
        must(projectRow.Children.Count==2,"dva projekty v řádku, je "+projectRow.Children.Count);
        QueueCount(items);
        RebuildReel(true,false);QueueRest();
        must(queueRestHead.Visibility==Visibility.Visible,"chybí nadpis nad svitky pracujících");
        var tags=reelStack.Children.OfType<FrameworkElement>().Select(e => e.Tag as string).Where(t => t!=null && t.StartsWith(ScrollTag)).ToList();
        must(tags.Count==2 && tags.Contains(ScrollTag+"s3") && tags.Contains(ScrollTag+"s5"),"mezi svitky mají zůstat s3 a s5, je: "+string.Join(",",tags));
        // „✎ připsat“: pole schované, text ho otevře.
        var perm=pultRows["s2"];
        var box=(FrameworkElement)perm.Input.Parent;
        must(box.Visibility==Visibility.Collapsed,"pole u povolení má být schované");
        perm.Input.Text="počkej";must(box.Visibility==Visibility.Visible,"rozepsaný text má pole otevřít");
        perm.Input.Text="";box.Visibility=Visibility.Collapsed;
        must(pultRows["s1"].Buttons.Visibility==Visibility.Collapsed,"tlačítka karty mají být bez myši sbalená");
        pultRows["s1"].Buttons.Visibility=Visibility.Visible;QueueGlow(pultRows["s1"].View,true);   // jako pod myší a na stole
        // Svitek, jehož okno neznáme, jde jen uklidit; se známým oknem jde ukončit.
        Func<SessionInfo,string> labels=s => string.Join(",",((Panel)HandoffButtons(s)).Children.OfType<Button>().Select(b => b.Content as string));
        sessions["s4"].Cwd="/tmp";
        must(labels(sessions["s4"]).StartsWith("Uklidit"),"bez okna má svitek nabídnout Uklidit: "+labels(sessions["s4"]));
        sessionHosts["s4"]=GetDesktopWindow();
        must(labels(sessions["s4"]).StartsWith("Ukončit"),"s oknem má svitek nabídnout Ukončit: "+labels(sessions["s4"]));

        projectFilter="a";must(!ProjectShown(sessions["s3"]) && ProjectShown(sessions["s1"]),"filtr projektu");projectFilter=null;
        var stage=new Border { Child=frame,Width=340,Padding=new Thickness(10),Background=Tone("pult-papir") };
        stage.Measure(new Size(340,2000));stage.Arrange(new Rect(stage.DesiredSize));stage.UpdateLayout();
        var bmp=new RenderTargetBitmap(680,(int)stage.ActualHeight*2,192,192,PixelFormats.Pbgra32);bmp.Render(stage);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(output)) enc.Save(f);

        velinQueueWanted=false;QueuePlace();   // „fronta = pod“: karty zpátky do pultu
        must(pultList.Parent==body && body.Children.Count==1,"karty se nevrátily do pultu");
        foreach(string b in bad) Console.WriteLine("CHYBA: "+b);
        if(bad.Count==0) Console.WriteLine("QUEUE-OK "+output);
        return bad.Count==0?0:1;
    }
}
partial class Abyssa { [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetDesktopWindow(); }
static class QueueCheckEntry { [STAThread] static int Main(string[] a) { return Abyssa.QueueCheckMain(a[0]); } }
