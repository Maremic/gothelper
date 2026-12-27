using System;
using System.Drawing;
using Forms=System.Windows.Forms;

// Kontrola snímku okna s málo obsahem (windows/ScreenControl.cs CaptureWindow, quest:251) bez Abyssy. Otevře na okamžik tři
// vlastní okna na pozadí (nebere klávesnici ani myš): bílé s jedním drobným popiskem mimo mřížku bodů Uniform → snímek musí
// vzniknout; úplně prázdné bílé → bez snímku (titulek okna se za obsah nepočítá); běžně zaplněné → snímek jako dřív.
// Překlad (z windows\, stejné odkazy jako Spustit.cmd): csc /target:exe /main:ScreenSparseCheckEntry /out:ScreenSparseCheck.exe *.cs ..\tests\ScreenSparseCheck.cs
// ScreenSparseCheck.exe → RIDKE-OK
partial class Abyssa {
    sealed class QuietForm : Forms.Form { protected override bool ShowWithoutActivation { get { return true; } } }

    static string ShotOf(Action<Forms.Form> fill) {
        using(var form=new QuietForm()) {
            form.Text="Zkouška snímku";form.BackColor=Color.White;form.Size=new Size(700,560);
            form.StartPosition=Forms.FormStartPosition.CenterScreen;form.ShowInTaskbar=false;
            fill(form);
            form.Show();
            for(int i=0;i<5;i++) { Forms.Application.DoEvents();System.Threading.Thread.Sleep(30); }
            if(GetForegroundWindow()==form.Handle) throw new Exception("ScreenSparseCheck: okno se dostalo dopředu, zkouška by nic neověřila");
            Bounds frame;
            if(!WindowFrame(form.Handle,out frame)) throw new Exception("ScreenSparseCheck: rozměry okna");
            using(var shot=CaptureWindow(form.Handle,frame)) return shot==null?"nic":Uniform(shot)?"ridke":"plne";
        }
    }

    public static int ScreenSparseCheckMain() {
        string sparse=ShotOf(delegate(Forms.Form f) {
            f.Controls.Add(new Forms.Label { Text="Chybí: obálky",Left=90,Top=10,AutoSize=true });
        });
        if(sparse!="ridke") throw new Exception("ScreenSparseCheck: okno s jedním popiskem: "+sparse+" (čekám ridke)");
        string empty=ShotOf(delegate { });
        if(empty!="nic") throw new Exception("ScreenSparseCheck: prázdné okno: "+empty+" (čekám nic)");
        string full=ShotOf(delegate(Forms.Form f) {
            f.Controls.Add(new Forms.Panel { Dock=Forms.DockStyle.Left,Width=350,BackColor=Color.Navy });
        });
        if(full!="plne") throw new Exception("ScreenSparseCheck: zaplněné okno: "+full+" (čekám plne)");
        Console.WriteLine("RIDKE-OK");
        return 0;
    }
}
static class ScreenSparseCheckEntry {
    [STAThread] static int Main() { return Abyssa.ScreenSparseCheckMain(); }
}
