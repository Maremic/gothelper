using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using UIA=System.Windows.Automation;
using Forms=System.Windows.Forms;

// Kontrola dialogů (quest:255; windows/DesktopBridge.cs IsDialog, BlockingDialog, AddLock) bez Abyssy a bez myši.
// Napodobí prohlížeč: okno běží v jednom procesu, pravé „Uložit jako“ a „Otevřít“ v druhém a okno pod sebou zamkne. Ověří, že Abyssa
// dialog vypíše, řekne, které okno drží, vyfotí ho, napíše do něj název a potvrdí ho.
// Pracuje jen ve vlastní dočasné složce.
// Okna na pár sekund bliknou na obrazovce.
// Překlad (z windows\, stejné odkazy jako Spustit.cmd): csc /target:exe /main:DialogCheckEntry /out:DialogCheck.exe *.cs ..\tests\DialogCheck.cs
// DialogCheck.exe → DIALOG-OK
partial class Abyssa {
    [DllImport("user32.dll")] static extern bool EnableWindow(IntPtr h,bool on);
    sealed class ForeignOwner : Forms.IWin32Window { public IntPtr Handle { get; set; } }
    static void Need(bool ok,string what) { if(!ok) throw new Exception("DialogCheck: "+what); }
    static T Wait<T>(Func<T> get,string what) where T : class {
        for(var clock=Stopwatch.StartNew();clock.ElapsedMilliseconds<10000;Thread.Sleep(100)) { var v=get();if(v!=null) return v; }
        throw new Exception("DialogCheck: nedočkal jsem se: "+what);
    }

    // Vedlejší proces „okno“: hlavní okno, k němu paleta (vlastněné okno, které dialogem není) a tlačítko s hláškou.
    static void OwnerProcess() {
        var main=new Forms.Form { Text="Zkouška dialogu – okno",Width=500,Height=300,StartPosition=Forms.FormStartPosition.Manual,Left=80,Top=80 };
        var button=new Forms.Button { Text="Hláška",Left=20,Top=20,Width=120 };
        button.Click+=delegate { Forms.MessageBox.Show(main,"Text","Zkouška dialogu – hláška"); };
        main.Controls.Add(button);
        main.Shown+=delegate { new Forms.Form { Text="Zkouška dialogu – paleta",Width=200,Height=120,Owner=main,ShowInTaskbar=false }.Show(); };
        // Druhé běžné okno téhož programu, jako druhé okno prohlížeče: dialogem není, ani když je hlavní okno zamčené.
        main.Shown+=delegate { new Forms.Form { Text="Zkouška dialogu – druhé okno",Width=200,Height=120 }.Show(); };
        Forms.Application.Run(main);
    }
    // Vedlejší proces „dialog“: jako pomocný proces prohlížeče – zamkne cizí okno a ukáže nad ním systémové „Uložit jako“ /
    // „Otevřít“. Návratový kód 7 = dialog vrátil název, který do něj kontrola napsala (samotný dialog nic neukládá).
    static int DialogProcess(IntPtr owner,string folder,bool save) {
        EnableWindow(owner,false);
        try {
            Forms.FileDialog d=save?(Forms.FileDialog)new Forms.SaveFileDialog { OverwritePrompt=false }:new Forms.OpenFileDialog();
            d.Title=DialogTitle;d.InitialDirectory=folder;d.FileName="pokus.txt";
            return d.ShowDialog(new ForeignOwner { Handle=owner })==Forms.DialogResult.OK && System.IO.Path.GetFileName(d.FileName)=="jiny-nazev.txt"?7:1;
        } finally { EnableWindow(owner,true); }
    }
    const string DialogTitle="Zkouška dialogu – soubor";

    static Dictionary<string,object> Find(string title) { return ListWindows(ownPidForCheck).FirstOrDefault(w => (string)w["titulek"]==title); }
    static uint ownPidForCheck;
    static IntPtr HandleOf(Dictionary<string,object> w) { return new IntPtr(Convert.ToInt64(((string)w["id"]).Substring(2),16)); }

    public static int DialogCheckMain(string[] args) {
        if(args.Length==1 && args[0]=="okno") { OwnerProcess();return 0; }
        if(args.Length==4) return DialogProcess(new IntPtr(long.Parse(args[1])),args[2],args[3]=="ulozit");
        PerMonitorThread();
        ownPidForCheck=(uint)Process.GetCurrentProcess().Id;
        string exe=Process.GetCurrentProcess().MainModule.FileName,unused;
        string folder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"abyssa-dialog-"+Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(folder);
        System.IO.File.WriteAllText(System.IO.Path.Combine(folder,"jiny-nazev.txt"),"");
        Func<bool> yes=delegate { return true; };
        Process first=Process.Start(exe,"okno"),second=null;
        try {
            var window=Wait(() => Find("Zkouška dialogu – okno"),"okno");
            IntPtr main=HandleOf(window);
            Thread.Sleep(300);
            Need(!window.ContainsKey("zamceno_dialogem") && !window.ContainsKey("dialog_okna"),"volné okno nemá být zamčené ani dialog");
            Need(Find("Zkouška dialogu – paleta")==null,"paleta není dialog, do seznamu nepatří");
            var lease=new Dictionary<string,object>();AddLock(lease,main);
            Need(lease.Count==0,"u volného okna se o dialogu nemluví");

            // Okno je zamčené, ale dialog ještě není vidět (tak to dělá prohlížeč): druhé okno se za dialog vydávat nesmí a paleta
            // je jen odhad. AddLock má počkat a vrátit pravý dialog, který se ukáže o chvíli později.
            bool sure;
            EnableWindow(main,false);
            Wait(() => Find("Zkouška dialogu – druhé okno"),"druhé okno");
            IntPtr guess=BlockingDialog(main,out sure);
            Need(!sure && guess!=HandleOf(Find("Zkouška dialogu – druhé okno")),"bez dialogu není nic jisté a druhé okno dialog není");
            EnableWindow(main,true);
            second=Process.Start(exe,"dialog "+main.ToInt64()+" \""+folder+"\" ulozit");
            for(var clock=Stopwatch.StartNew();IsWindowEnabled(main) && clock.ElapsedMilliseconds<10000;) Thread.Sleep(1);
            BlockingDialog(main,out sure);
            Console.WriteLine("hned po zamčení je dialog "+(sure?"už":"ještě ne")+" vidět");
            lease.Clear();AddLock(lease,main);
            object early;
            Need(((Dictionary<string,object>)lease["dialog"]).TryGetValue("titulek",out early) && (string)early==DialogTitle,"AddLock má počkat na pravý dialog, vrátil: "+early);
            second.Kill();second.WaitForExit(3000);EnableWindow(main,true);
            Wait(() => Find(DialogTitle)==null?"":null,"zavření prvního dialogu");

            foreach(string mode in new[]{"ulozit","otevrit"}) {
            second=Process.Start(exe,"dialog "+main.ToInt64()+" \""+folder+"\" "+mode);
            var dialog=Wait(() => Find(DialogTitle),"dialog v seznamu oken");
            IntPtr h=HandleOf(dialog);uint pid=(uint)dialog["pid"];string program=(string)dialog["program"];
            Need(pid==(uint)second.Id && pid!=(uint)first.Id,"dialog má být z jiného procesu než okno");
            Need((string)dialog["dialog_okna"]==(string)window["id"],"dialog má ukazovat na své okno");
            Need((string)Find("Zkouška dialogu – okno")["zamceno_dialogem"]==(string)dialog["id"],"okno má říct, který dialog ho drží");
            Need(Find("Zkouška dialogu – paleta")==null || BlockingDialog(main)==h,"zamyká dialog, ne paleta");
            Need(SameWindow(h,pid,program,ownPidForCheck,out unused),"dialog musí projít ověřením totožnosti");
            lease.Clear();AddLock(lease,main);
            var info=(Dictionary<string,object>)lease["dialog"];
            Need((string)info["id"]==(string)dialog["id"] && (string)info["program"]==program,"údaje pro odmítnutou akci");

            Bounds frame;
            Need(WindowFrame(h,out frame),"rozměry dialogu");
            using(var shot=CaptureWindow(h,frame)) Need(shot!=null && !Uniform(shot),"dialog má jít vyfotit");

            List<UIA.AutomationElement> found=null;
            int name=-1;
            Wait(delegate {
                found=new List<UIA.AutomationElement>();
                var tree=InspectTree(h,pid,found,null,null);
                if(tree==null) return null;
                name=((List<Dictionary<string,object>>)tree["prvky"]).FindIndex(n => n.ContainsKey("pole"));
                return name>=0?tree:null;
            },"pole s názvem souboru ("+mode+")");
            Need(!found.Any(e => e.Current.ControlType==UIA.ControlType.Edit && e.Current.AutomationId.StartsWith("System.")),"řádky souborů se nesmí nabízet k přepsání");
            Need(ApplyControl(found[name],h,"type","jiny-nazev.txt",yes)=="ok","psaní názvu");
            // Potvrdit podle systémového čísla tlačítka (1 = IDOK), ať nezáleží na jazyku Windows.
            var confirm=found.First(e => e.Current.AutomationId=="1" && (e.Current.ControlType==UIA.ControlType.Button || e.Current.ControlType==UIA.ControlType.SplitButton));
            string pressed=ApplyControl(confirm,h,"click","",yes);
            Need(pressed=="ok","potvrzení dialogu ("+mode+"): "+pressed);
            Need(second.WaitForExit(5000) && second.ExitCode==7,"dialog má vrátit napsaný název ("+mode+")");
            Wait(() => Find(DialogTitle)==null?"":null,"zavření dialogu");
            Wait(() => IsWindowEnabled(main)?"":null,"odemčení okna");
            Need(!Find("Zkouška dialogu – okno").ContainsKey("zamceno_dialogem"),"po zavření je okno volné");
            }

            // Klik, který otevře hlášku ve stejném procesu, se musí vrátit hned – jinak by držel ovládání, dokud ji někdo nezavře.
            var root=UIA.AutomationElement.FromHandle(main);
            var open=root.FindFirst(UIA.TreeScope.Descendants,new UIA.PropertyCondition(UIA.AutomationElement.NameProperty,"Hláška"));
            Need(open!=null,"tlačítko s hláškou");
            var click=System.Threading.Tasks.Task.Run(() => ApplyControl(open,main,"click","",yes));
            if(click.Wait(1500)) Console.WriteLine("klik: "+click.Result);
            var box=Wait(() => Find("Zkouška dialogu – hláška"),"hláška v seznamu oken");
            Console.WriteLine("klik s hláškou se vrátil: "+(click.Wait(3000)?click.Result:"NE (čeká na zavření)"));
            Need(BlockingDialog(main)==HandleOf(box),"okno drží hláška");
        } finally {
            foreach(var p in new[]{second,first}) if(p!=null && !p.HasExited) { p.Kill();p.WaitForExit(3000); }
            System.IO.Directory.Delete(folder,true);
        }
        Console.WriteLine("DIALOG-OK");
        return 0;
    }
}
static class DialogCheckEntry { [STAThread] static int Main(string[] args) { return Abyssa.DialogCheckMain(args); } }
