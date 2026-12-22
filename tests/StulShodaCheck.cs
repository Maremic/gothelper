using System;
using System.Diagnostics;

// Pomocník pro tests/stul_shoda_check.py: pustí přesně ten příkaz, kterým stůl velínu přepíná svůj terminál na session
// ze svitku (EmbeddedTerminal.cs SwitchScript, včetně uvozovek pro wsl.exe). Argumenty: distribuce, server, volba, panel.
static class StulShodaCheckEntry {
    static int Main(string[] a) {
        // „kam“: nová session jde do tmuxu podle nastavení; na otevřeném pultu nezáleží (zavřený pult pouštěl okna na plochu).
        if(a[0]=="kam")
            return Abyssa.SessionGoesToTmux(true,"tmux","vestaveny",true) && !Abyssa.SessionGoesToTmux(false,"tmux","vestaveny",true)
                && !Abyssa.SessionGoesToTmux(true,"okno","vestaveny",true) && !Abyssa.SessionGoesToTmux(true,"tmux","okno",true)
                && !Abyssa.SessionGoesToTmux(true,"tmux","vestaveny",false)?0:1;
        string script=Abyssa.DeskSwitchScript(a[1],a[2],a[3]);
        using(var p=Process.Start(new ProcessStartInfo("wsl.exe","-d "+a[0]+" -e sh -c \""+script.Replace("\"","\\\"")+"\"") { UseShellExecute=false })) { p.WaitForExit();return p.ExitCode; }
    }
}
