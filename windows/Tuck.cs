using System;
using System.IO;
using System.Windows;

// Režim „schovaná“ (rozhodnutí 3. 12. 2026: u menších oken Abyssa občas překáží, ale interakci chce mít po ruce).
// Abyssa se chová, jako by neměla žádné okno: sedí jen klobouk s očima v rohu hlavní obrazovky (peek-hat.png)
// a svitky session a questy visí vedle něj na stálém místě, takže na ně jde kliknout jako dřív.
// Klik na klobouk ji zavolá k oknu a otevře pult; když na ni (ani na svitky) 45 s nesáhneš, sama se zase schová.
// Pravý klik na klobouk = obvyklá nabídka. Volba se pamatuje v %LOCALAPPDATA%\Gothelper\rezim.txt
// („volna“ / „schovana“); připraveno i na další režim „u okna“ z nápadů.
partial class Abyssa {
    const double SummonSeconds=45;
    readonly string tuckPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","rezim.txt");
    bool tuckMode, summoned;
    double lastNear;
    System.Windows.Forms.ContextMenuStrip mainMenu;

    void LoadTuck() {
        try { tuckMode=File.Exists(tuckPath) && File.ReadAllText(tuckPath).Trim()=="schovana"; } catch(IOException) {} catch(UnauthorizedAccessException) {}
        // Technická verze (Tech.cs) nemá postavu: je „schovaná“ pořád a v rohu sedí dok.
        if(TechMode) tuckMode=true;
    }
    void SetTuck(bool on) {
        tuckMode=on;summoned=false;
        try { File.WriteAllText(tuckPath,on?"schovana":"volna"); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        UpdateHatTip();
    }
    // Schovaná právě teď: režim zapnutý, nezavolaná a klobouk existuje (bez obrázku klobouku by po ní nezbylo nic na kliknutí).
    bool Tucked { get { return tuckMode && !summoned && peekHat!=null; } }

    // Volá se na začátku každého snímku. Vrací true, když je schovaná a se snímkem je hotovo.
    bool TuckFrame() {
        if(summoned) {
            bool near=pressed || dragging || witch.IsMouseOver || (reel!=null && reel.IsMouseOver) || (questReel!=null && questReel.IsMouseOver);
            if(near) lastNear=Now;
            else if(Now-lastNear>SummonSeconds) summoned=false;
        }
        if(!Tucked) { TechFocusHide();return false; }
        // Inkoust ani zjevení se schovanou Abyssou nedějí; kletba se ukáže decentně linkou kolem okna (TechFocus.cs).
        TechFocusFrame();
        cursed=false;
        Hide();
        PeekHatFrame(!editing && !sessionLocked);
        TechDockFrame();
        return true;
    }
    void HatClicked() {
        // Technická verze: klik na dok otevře/zavře pult (postava, kterou by šlo zavolat, není).
        if(TechMode) { if(PultOpen) pult.Hide();else ShowPult();return; }
        // Dřív se u neschované Abyssy otevřel výběr pracovních oken, který do zavření zablokoval pult i svitky, a ona se neukázala
        // (uživatel 28. 12. 2026: „často zamrzlej na okně s nastavením“). Teď klik vždy otevře pult a ona hned vyskočí.
        summoned=true;lastNear=Now;UpdateHatTip();
        ShowPult();
    }
    void HatMenu() {
        if(mainMenu==null) return;
        menuReturn=GetForegroundWindow();mainMenu.Show(System.Windows.Forms.Cursor.Position);
        SetForegroundWindow(mainMenu.Handle);
    }
    void UpdateHatTip() {
        if(peekHatImage!=null) peekHatImage.ToolTip=tuckMode?T(Rod("{0} je schovaná – klik = zavolat a otevřít pult, pravý klik = nabídka","{0} je schovaný – klik = zavolat a otevřít pult, pravý klik = nabídka"),Jmeno(1)):
            T("{0} čeká – klik = zavolat a otevřít pult, pravý klik = nabídka",Jmeno(1));
    }

    // Kam se věší svitky: vedle Abyssy, nebo vedle klobouku v rohu, když je schovaná.
    // start = výška, od které svitky visí dolů (u Abyssy od chapadel, u klobouku od jeho spodku = dole na obrazovce).
    Window ScrollAnchor(out double left,out double top,out double width,out double start) {
        if(witch.IsVisible) { left=witch.Left;top=witch.Top;width=Width;start=top+Height*.55;return witch; }
        if(tuckMode && peekHat!=null && peekHat.IsVisible) { left=peekHat.Left;top=peekHat.Top;width=peekHat.Width;start=top+peekHat.Height;return peekHat; }
        left=top=width=start=0;return null;
    }
}
