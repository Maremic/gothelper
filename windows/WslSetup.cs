using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

// WSL (Linux ve Windows) je pro Abyssu potřeba: Claude Code v něm běží a nové session se otevírají tam. Nový člověk ho mít nemusí,
// proto to úvodní dotazník (poslední krok) a stránka připojení poznají a nabídnou instalaci. Instaluje sám Windows příkazem
// wsl --install (learn.microsoft.com/windows/wsl/install); Abyssa ho jen spustí po výslovném souhlasu, Windows si řeknou o práva správce.
// Překlady: lang/en/setup.txt. Test: tests/spusteni_check.py.
partial class Abyssa {
    // Distribuce zapsané v registru Windows. Hned a bez spuštění WSL (wsl.exe --list trvá a při výpadku mlčí).
    static List<string> WslDistros() {
        var names=new List<string>();
        try {
            using(var root=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss")) {
                if(root==null) return names;
                foreach(string id in root.GetSubKeyNames())
                    using(var one=root.OpenSubKey(id)) names.Add(one==null?"":one.GetValue("DistributionName") as string);
            }
        } catch(System.Security.SecurityException) {} catch(System.IO.IOException) {} catch(UnauthorizedAccessException) {}
        return UsableDistros(names);
    }
    // Docker Desktop si zakládá vlastní pomocnou distribuci, ve které Claude běžet nemůže.
    internal static List<string> UsableDistros(IEnumerable<string> names) {
        return names.Where(n => ClaudeDiscovery.ValidName(n) && !n.StartsWith("docker-desktop",StringComparison.OrdinalIgnoreCase)).ToList();
    }

    // Upozornění a tlačítko; když Linux v počítači je, nepřidá nic.
    void AddWslNotice(Panel page,Action<string> text,Action<Panel,string,Action> button) {
        if(WslDistros().Count>0) return;
        text("⚠ V počítači chybí WSL (Linux ve Windows). Abyssa ho potřebuje, aby mohla otevírat nové session Claude Code. Windows ho umí nainstalovat samy, je zdarma.");
        var row=new WrapPanel();page.Children.Add(row);
        button(row,"Nainstalovat WSL…",InstallWsl);
        button(row,"Návod od Microsoftu",delegate {
            try { Process.Start("https://learn.microsoft.com/windows/wsl/install"); } catch(System.ComponentModel.Win32Exception) {}
        });
        text("Po instalaci restartuj počítač, otevři Ubuntu z nabídky Start a zvol si jméno a heslo. V Ubuntu pak nainstaluj Claude Code a vrať se sem: Nastavení → První nastavení a připojení.");
    }
    void InstallWsl() {
        if(MessageBox.Show(T("Spustí se instalace WSL s Ubuntu od Microsoftu (wsl --install). Stáhne se z internetu, Windows se zeptají na práva správce a na konci je potřeba restart počítače. Pokračovat?"),
            "Abyssa · WSL",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        try {
            // -d Ubuntu: samotné --install u WSL bez distribuce vypíše jen nápovědu. /k nechá okno otevřené, ať je vidět výsledek.
            Process.Start(new ProcessStartInfo("cmd.exe","/k wsl.exe --install -d Ubuntu") { UseShellExecute=true,Verb="runas" });
        } catch(System.ComponentModel.Win32Exception ex) {
            MessageBox.Show(T("Instalace WSL se nespustila: {0}",ex.Message),"Abyssa · WSL",MessageBoxButton.OK,MessageBoxImage.Information);
        }
    }
}
