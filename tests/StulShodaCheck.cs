using System;
using System.Diagnostics;

// Pomocník pro tests/stul_shoda_check.py: pustí přesně ten příkaz, kterým stůl velínu přepíná svůj terminál na session
// ze svitku (EmbeddedTerminal.cs SwitchScript, včetně uvozovek pro wsl.exe). Argumenty: distribuce, server, volba, panel.
static class StulShodaCheckEntry {
    static int Main(string[] a) {
        string script=Abyssa.DeskSwitchScript(a[1],a[2],a[3]);
        using(var p=Process.Start(new ProcessStartInfo("wsl.exe","-d "+a[0]+" -e sh -c \""+script.Replace("\"","\\\"")+"\"") { UseShellExecute=false })) { p.WaitForExit();return p.ExitCode; }
    }
}
