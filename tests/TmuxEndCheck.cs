using System;
using System.Diagnostics;

// Pomocník pro tests/tmux_end_check.py: pustí přesně ten příkaz, kterým pult ukončuje session ve vestavěném terminálu
// (TmuxEnd.cs TmuxEndArgs, včetně uvozovek pro wsl.exe), nad zkušebním tmuxem. Návratový kód = kód skriptu.
static class TmuxEndCheckEntry {
    static int Main(string[] a) {
        using(var p=Process.Start(new ProcessStartInfo("wsl.exe",Abyssa.TmuxEndArgs(a[0],a[1],a[2],a[3]!="working",a[3]=="sama",a[3]=="podruhe")) { UseShellExecute=false })) { p.WaitForExit();return p.ExitCode; }
    }
}
