using System;
using System.IO;
using System.Linq;
using Forms=System.Windows.Forms;

// Režim soustředění = kletba (rozhodnutí 4. 12. 2026). Kletba (Haunt.cs) obroste okno, které není pracovní, a po 45 s ho
// zavře / minimalizuje. Dřív běžela sama od sebe, jakmile existovalo jakékoli pracovní okno – a terminály Clauda se mezi
// pracovní okna přidávají samy, takže prakticky vždy. Teď je to volitelný režim: VÝCHOZÍ VYPNUTO, zapíná si ho člověk sám
// (nabídka Okna → Režim soustředění, nebo okno „Pracovní okna a nastavení“). Bez režimu Abyssa pracovní okna dál zná
// (sedí na nich, rámečky, svitky), jen nikoho neproklíná.
// Nastavení v %LOCALAPPDATA%\Gothelper\soustredeni.txt, řádky klíč=hodnota (chybí-li soubor, platí výchozí):
//   rezim=vypnuto | zapnuto
//   limit=120            sekund mimo pracovní okna, než se objeví první chapadlo (10, 60, 120, 300, 900)
//   konec=minimalizovat | zavrit | vynutit   co kletba udělá s oknem po úplném obrostění (výchozí minimalizovat = nic se neztratí)
partial class Abyssa {
    readonly string focusPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","soustredeni.txt");
    static readonly string[] EndingNames={"zavrit","minimalizovat","vynutit"};   // pořadí = enum Ending (Haunt.cs)
    bool focusMode;
    // Kletba hlídá jen v režimu soustředění a jen když je co hlídat.
    bool Guarding { get { return focusMode && work.Count>0; } }

    void LoadFocus() {
        focusMode=false;limit=120;ending=Ending.Minimize;
        try {
            if(!File.Exists(focusPath)) return;
            foreach(string raw in File.ReadAllLines(focusPath)) {
                int eq=raw.IndexOf('=');
                if(eq<0) continue;
                string key=raw.Substring(0,eq).Trim().ToLowerInvariant(),value=raw.Substring(eq+1).Trim().ToLowerInvariant();
                int seconds,index;
                if(key=="rezim") focusMode=value=="zapnuto";
                else if(key=="limit" && int.TryParse(value,out seconds) && seconds>=5) limit=seconds;
                else if(key=="konec" && (index=Array.IndexOf(EndingNames,value))>=0) ending=(Ending)index;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void SaveFocus() {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(focusPath));
            File.WriteAllLines(focusPath,new[]{
                "rezim="+(focusMode?"zapnuto":"vypnuto"),"limit="+limit,"konec="+EndingNames[(int)ending]
            });
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void SetFocusMode(bool on) {
        focusMode=on;
        // Vypnutí uprostřed kletby: inkoust hned pryč, odpočet od nuly.
        away=0;cursed=false;episodeWindow=IntPtr.Zero;targetTime=0;sent=false;
        if(film!=null && film.IsVisible) film.Hide();
        SaveFocus();
        if(on && work.Count==0) Pick();
        Say(on?"Režim soustředění: hlídám pracovní okna.":"Režim soustředění vypnut, kletba spí.");
    }
    void AddFocusMenu(Forms.ContextMenuStrip menu) {
        var item=new Forms.ToolStripMenuItem("Režim soustředění (kletba)") { Checked=focusMode,CheckOnClick=true,
            ToolTipText="Mimo pracovní okna tě kletba po chvíli vyžene. Výchozí vypnuto; délku a konec nastavíš v Pracovní okna a nastavení." };
        item.Click+=delegate { SetFocusMode(item.Checked); };
        menu.Opening+=delegate { item.Checked=focusMode; };
        menu.Items.Add(item);
    }
}
