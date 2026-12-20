using System;
using System.IO;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// Jak Abyssa a Claude oslovují člověka u počítače.
// Dřív bylo v textech pro Clauda natvrdo křestní jméno autora – u kolegy by Claude psal „<autor> z pultu Abyssy“ a ptal se autora
// (příprava na sdílení s kolegy, 7. 12. 2026). Jméno je v %LOCALAPPDATA%\Gothelper\jmeno.txt (jeden řádek, první pád),
// čte ho i konektor (connector/connect.py, user_name()). Bez souboru se Abyssa při prvním spuštění zeptá; dokud
// nikdo nic nezadá, píše se „uživatel“. Změna: menu → „Jak tě oslovuji…“.
partial class Abyssa {
    // Plná cesta, ne přes teamFolder (pořadí inicializace statických polí mezi soubory, viz Lang.cs).
    static readonly string userNamePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","jmeno.txt");
    static string userName;

    // Jméno v prvním pádě („Jana“), nebo „uživatel“, když není nastavené.
    internal static string UserName {
        get {
            if(userName==null) userName=ReadSetting(userNamePath)??"";
            return userName.Length>0?userName:"uživatel";
        }
    }

    void AddProfileMenu(Forms.ContextMenuStrip menu) {
        menu.Items.Add("Jak tě oslovuji…",null,delegate { AskUserName(); });
        // První spuštění: zeptat se, až bude Abyssa na ploše (dialog se staví vedle ní).
        if(!File.Exists(userNamePath))
            System.Windows.Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(AskUserName));
    }

    void AskUserName() {
        string now=ReadSetting(userNamePath);
        if(string.IsNullOrEmpty(now)) now=ReadSetting(teamNickPath)??"";
        AskLine("Abyssa · oslovení","Jak ti mám říkat?\nTohle jméno uvidí Claude ve zprávách z pultu a na kartách s otázkami.",now,
            delegate(string value) { userName=value.Trim();WriteSetting(userNamePath,userName); });
    }
}
