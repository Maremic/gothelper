using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Forms=System.Windows.Forms;

// Rozložení oken (rozhodnutí 3. 12. 2026): "remember how my windows lie on the screens", several named layouts.
// Save = which windows are open, where (monitor, position, size, maximised), which are pinned, and for Claude terminals
// which sessions run in them. Restore = moves windows that are already open back to their places (and re-pins them).
// Terminals that are already open are used first (any terminal, sessions change); places left over stay empty while
// any terminal runs – new terminals open only when none of that program runs (the user 7. 12.).
// What is missing can be started too (switch in the menu, file rozlozeni-spoustet.txt, default on – The user 3. 12.):
// a program starts fresh (a browser without its old tabs), a Claude terminal opens a NEW session in the same folder
// (not the old conversation). The new windows are moved into place as they appear (up to 30 s).
// Why our own and not PowerToys Workspaces (Microsoft's standard tool for app layouts): Workspaces does not know which
// Claude session lives in which terminal window, and Abyssa does – terminals are the main thing the user arranges.
// One layout = one plain text file in %LOCALAPPDATA%\Gothelper\rozlozeni\<name>.txt (rename / delete there).
partial class Abyssa {
    readonly string layoutDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","rozlozeni");
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int DwmCloaked(IntPtr h,int attribute,out int cloaked,int size);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder name,ref int size);

    sealed class LayoutEntry {
        internal string Exe,Title,Sessions;   // Sessions: Claude session keys in that terminal, separated by ","
        internal string Distro,Cwd;           // folder of the Claude session (to start a new one there)
        internal Placement Place;
        internal bool Pinned;
    }

    void CreateLayoutMenu(Forms.ContextMenuStrip menu) {
        var item=new Forms.ToolStripMenuItem("Rozložení oken");
        item.DropDownItems.Add("…");menu.Items.Add(item);
        menu.Opening+=delegate { FillLayoutMenu(item); };
        // Velín (Velin.cs): pult přes hlavní monitor, terminály na ostatních.
        var velin=new Forms.ToolStripMenuItem("Velín") { ToolTipText="Pult přes celý hlavní monitor, terminály na druhém (vypnutí vrátí pult na místo)" };
        velin.Click+=delegate { SetVelin(!VelinOn); };
        menu.Items.Add(velin);
        menu.Opening+=delegate { velin.Checked=VelinOn; };
        CreateTerminalModeMenu(menu);
    }
    void FillLayoutMenu(Forms.ToolStripMenuItem menu) {
        while(menu.DropDownItems.Count>0) menu.DropDownItems[0].Dispose();
        menu.DropDownItems.Add("Uložit současné rozložení…",null,delegate { SaveLayoutDialog(); });
        string[] files=Directory.Exists(layoutDir)?Directory.GetFiles(layoutDir,"*.txt").OrderBy(f => f).ToArray():new string[0];
        if(files.Length>0) menu.DropDownItems.Add(new Forms.ToolStripSeparator());
        foreach(var file in files) {
            string f=file;
            menu.DropDownItems.Add("Rozmístit: "+Path.GetFileNameWithoutExtension(f).Replace("&","&&"),null,delegate { RestoreLayout(f); });
        }
        menu.DropDownItems.Add(new Forms.ToolStripSeparator());
        var launch=new Forms.ToolStripMenuItem("Spouštět chybějící programy (terminály jen, když žádný neběží)") { Checked=LayoutLaunch,CheckOnClick=true };
        launch.CheckedChanged+=delegate { LayoutLaunch=launch.Checked; };
        menu.DropDownItems.Add(launch);
        menu.DropDownItems.Add("Složka s rozloženími (přejmenovat, smazat)…",null,delegate {
            Directory.CreateDirectory(layoutDir);
            System.Diagnostics.Process.Start("explorer.exe","\""+layoutDir+"\"");
        });
    }

    // Windows that belong in a layout: real top-level windows you see (not Abyssa's, not the taskbar, not hidden store apps).
    bool LayoutWindow(IntPtr h) {
        if(!IsWindowVisible(h) || (!IsPin(h) && !Eligible(h))) return false;
        int cloaked;
        if(DwmCloaked(h,14,out cloaked,4)==0 && cloaked!=0) return false;
        var title=new StringBuilder(512);GetWindowText(h,title,title.Capacity);
        return title.Length>0 && title.ToString()!="Program Manager";
    }
    static string ExeOf(IntPtr h) {
        var process=OpenProcess(0x1000,false,Owner(h));   // PROCESS_QUERY_LIMITED_INFORMATION works for admin windows too
        if(process==IntPtr.Zero) return "";
        try { var name=new StringBuilder(1024);int size=name.Capacity;return QueryFullProcessImageName(process,0,name,ref size)?name.ToString():""; }
        finally { CloseHandle(process); }
    }
    // Front to back, as Windows lists them.
    List<KeyValuePair<IntPtr,LayoutEntry>> CurrentLayout() {
        var list=new List<KeyValuePair<IntPtr,LayoutEntry>>();
        EnumWindows(delegate(IntPtr h,IntPtr unused) {
            if(!LayoutWindow(h)) return true;
            var place=new Placement { length=Marshal.SizeOf(typeof(Placement)) };
            if(!GetWindowPlacement(h,ref place)) return true;
            var title=new StringBuilder(512);GetWindowText(h,title,title.Capacity);
            var here=sessionHosts.Where(p => p.Value==h && sessions.ContainsKey(p.Key)).Select(p => sessions[p.Key]).ToList();
            var folder=here.FirstOrDefault(i => !string.IsNullOrEmpty(i.Distro) && !string.IsNullOrEmpty(i.Cwd));
            list.Add(new KeyValuePair<IntPtr,LayoutEntry>(h,new LayoutEntry { Exe=ExeOf(h),Title=title.ToString(),Sessions=string.Join(",",here.Select(i => i.Key)),
                Distro=folder!=null?folder.Distro:"",Cwd=folder!=null?folder.Cwd:"",Place=place,Pinned=IsPin(h) }));
            return true;
        },IntPtr.Zero);
        return list;
    }

    void SaveLayoutDialog() {
        var dialog=new Window { Title="Abyssa · Uložit rozložení oken",Width=420,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterScreen,Topmost=true };
        var panel=new StackPanel { Margin=new Thickness(14) };
        panel.Children.Add(new TextBlock { Text=T("Název rozložení (např. Práce, Večer, Jeden monitor):"),TextWrapping=TextWrapping.Wrap });
        var name=new TextBox { Text=DateTime.Now.ToString("d. M. H.mm"),Margin=new Thickness(0,6,0,10),Padding=new Thickness(3,2,3,2) };
        panel.Children.Add(name);
        var save=new Button { Content="Uložit",IsDefault=true,Padding=new Thickness(10,4,10,4),HorizontalAlignment=HorizontalAlignment.Right };
        panel.Children.Add(save);dialog.Content=panel;
        dialog.ContentRendered+=delegate { dialog.Activate();name.Focus();name.SelectAll(); };
        save.Click+=delegate { if(name.Text.Trim().Length>0) dialog.DialogResult=true; };
        if(dialog.ShowDialog()!=true) return;
        string clean=new string(name.Text.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c)?'-':c).ToArray());
        string file=Path.Combine(layoutDir,clean+".txt");
        if(File.Exists(file) && MessageBox.Show("Rozložení „"+clean+"“ už existuje. Přepsat?","Abyssa",MessageBoxButton.YesNo)!=MessageBoxResult.Yes) return;
        var windows=CurrentLayout();
        var text=new StringBuilder("# Rozložení oken (Abyssa), uloženo "+DateTime.Now.ToString("d. M. yyyy H:mm")+". Řádek = okno, od předního k zadnímu.\n"+
            "# program | název okna | session Clauda | zobrazení (1 normální, 2 minimalizované, 3 maximalizované) | vlevo nahoře vpravo dole | připnuté | složka Clauda\n");
        foreach(var w in windows) {
            var e=w.Value;var b=e.Place.normal;
            text.Append(string.Join("\t",new[]{e.Exe,e.Title.Replace("\t"," "),e.Sessions,e.Place.show.ToString(),b.Left+" "+b.Top+" "+b.Right+" "+b.Bottom,e.Pinned?"1":"0",e.Distro.Length>0?e.Distro+"|"+e.Cwd:""})+"\n");
        }
        try { Directory.CreateDirectory(layoutDir);File.WriteAllText(file,text.ToString(),Encoding.UTF8); }
        catch(IOException ex) { Say("Rozložení se nepodařilo uložit: "+ex.Message);return; }
        Say("Rozložení „"+clean+"“ uloženo: "+windows.Count+" oken.");bubbleUntil=Now+5;
    }

    static List<LayoutEntry> ReadLayout(string file) {
        var list=new List<LayoutEntry>();
        foreach(var line in File.ReadAllLines(file,Encoding.UTF8)) {
            if(line.StartsWith("#") || line.Trim().Length==0) continue;
            var p=line.Split('\t');
            if(p.Length<6) continue;
            var r=p[4].Split(' ').Select(s => { int v;int.TryParse(s,out v);return v; }).ToArray();
            int show;int.TryParse(p[3],out show);
            if(r.Length<4 || r[2]<=r[0] || r[3]<=r[1]) continue;
            var place=new Placement { length=Marshal.SizeOf(typeof(Placement)),show=show==0?1:show,normal=new Bounds { Left=r[0],Top=r[1],Right=r[2],Bottom=r[3] } };
            var folder=p.Length>6 && p[6].Contains("|")?p[6].Split(new[]{'|'},2):new[]{"",""};
            list.Add(new LayoutEntry { Exe=p[0],Title=p[1],Sessions=p[2],Place=place,Pinned=p[5]=="1",Distro=folder[0],Cwd=folder[1] });
        }
        return list;
    }

    // Match saved windows to open ones: Claude terminal by its session, then same program + same title, then same program.
    void RestoreLayout(string file) {
        List<LayoutEntry> saved;
        try { saved=ReadLayout(file); } catch(IOException ex) { Say("Rozložení nejde přečíst: "+ex.Message);return; }
        var open=CurrentLayout();
        var used=new HashSet<IntPtr>();
        var matched=new List<KeyValuePair<IntPtr,LayoutEntry>>();
        Func<Func<KeyValuePair<IntPtr,LayoutEntry>,LayoutEntry,bool>,LayoutEntry,IntPtr> find=(test,e) => {
            foreach(var o in open) if(!used.Contains(o.Key) && test(o,e)) return o.Key;
            return IntPtr.Zero;
        };
        var waiting=new List<LayoutEntry>(saved);
        var rules=new Func<KeyValuePair<IntPtr,LayoutEntry>,LayoutEntry,bool>[] {
            (o,e) => e.Sessions.Length>0 && e.Sessions.Split(',').Any(k => { IntPtr h;return sessionHosts.TryGetValue(k,out h) && h==o.Key; }),
            (o,e) => string.Equals(o.Value.Exe,e.Exe,StringComparison.OrdinalIgnoreCase) && o.Value.Title==e.Title,
            (o,e) => string.Equals(o.Value.Exe,e.Exe,StringComparison.OrdinalIgnoreCase) && o.Value.Sessions.Length==0 && e.Sessions.Length==0,
            // Terminals (the user 7. 12.): use the terminals that are already open before starting any new one – sessions
            // change, so a saved terminal takes any open terminal: first one with Claude in the same folder, then any.
            // A new terminal is started only when the layout has more terminals than are open.
            // Same program only, so a PhpStorm window with Claude inside is never taken for a Windows Terminal.
            (o,e) => SameTerminal(o.Value,e) && e.Cwd.Length>0 && o.Value.Distro==e.Distro && o.Value.Cwd==e.Cwd,
            (o,e) => SameTerminal(o.Value,e),
        };
        // Stronger rules first for all entries, so a loose match cannot steal a window that has an exact one.
        foreach(var rule in rules)
            foreach(var e in waiting.ToList()) {
                var h=find(rule,e);
                if(h==IntPtr.Zero) continue;
                used.Add(h);waiting.Remove(e);matched.Add(new KeyValuePair<IntPtr,LayoutEntry>(h,e));
            }
        int moved=0,failed=0;
        foreach(var m in matched) if(ApplyLayoutPlace(m.Key,m.Value)) moved++;else failed++;
        // Same order front to back as when saved (back ones first, each new one goes on top), without taking the keyboard.
        foreach(var m in Enumerable.Reverse(matched.OrderBy(m => saved.IndexOf(m.Value)).ToList()))
            if(!m.Value.Pinned) SetWindowPos(m.Key,IntPtr.Zero,0,0,0,0,0x13);
        string name=Path.GetFileNameWithoutExtension(file);
        // Spare terminal places (the user 7. 12.): the layout is for arranging the work that is running, not for starting
        // more of it. While at least one terminal of that program is open, all open ones were used above and the places
        // left over stay empty – no new Claude session in an old folder, no empty terminal. New terminals are started
        // only when none of that program runs at all (e.g. right after restarting the computer).
        var spare=waiting.Where(e => IsTerminalEntry(e) && open.Any(o => SameTerminal(o.Value,e))).ToList();
        var started=LayoutLaunch?LaunchMissing(waiting.Except(spare).ToList(),open.Select(o => o.Key)):new List<LayoutEntry>();
        var notStarted=waiting.Except(started).Except(spare).ToList();
        string missing=notStarted.Count==0?"":(LayoutLaunch?" Nespuštěno: ":" Chybí (nejsou otevřená): ")+string.Join(", ",notStarted.Select(Describe).Distinct().Take(6))+".";
        string free=spare.Count==0?"":" "+spare.Count+(spare.Count==1?" místo":spare.Count<5?" místa":" míst")+" pro terminál nechávám volné (použi"+Rod("la","l")+" jsem běžící, nové nespouštím).";
        Say("„"+name+"“: rozmístěno "+moved+" oken"+(failed>0?", "+failed+" nešlo přesunout (okno správce?)":"")+
            (started.Count>0?", spouštím "+started.Count+" (dorovnám je, až naběhnou)":"")+"."+missing+free);bubbleUntil=Now+9;
    }
    static bool SameTerminal(LayoutEntry open,LayoutEntry saved) {
        return IsTerminalEntry(open) && IsTerminalEntry(saved) && string.Equals(Path.GetFileName(open.Exe),Path.GetFileName(saved.Exe),StringComparison.OrdinalIgnoreCase);
    }
    static bool IsTerminalEntry(LayoutEntry e) {
        return e.Sessions.Length>0 || e.Cwd.Length>0 || Path.GetFileName(e.Exe).Equals("WindowsTerminal.exe",StringComparison.OrdinalIgnoreCase);
    }
    static string Describe(LayoutEntry e) { return e.Sessions.Length>0 || e.Cwd.Length>0?"terminál "+Short(e.Title):Path.GetFileNameWithoutExtension(e.Exe); }
    // Put one window where the layout says (pinned windows are pinned again at their saved place).
    bool ApplyLayoutPlace(IntPtr h,LayoutEntry e) {
        if(IsPin(h)) Unpin(h);
        var place=e.Place;
        if(e.Pinned) { PinWindow(h,place.normal);return IsPin(h); }
        var current=new Placement { length=Marshal.SizeOf(typeof(Placement)) };
        GetWindowPlacement(h,ref current);
        place.min=current.min;place.max=current.max;
        return SetWindowPlacement(h,ref place);
    }

    readonly string layoutLaunchPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","rozlozeni-spoustet.txt");
    bool LayoutLaunch {
        get { try { return !File.Exists(layoutLaunchPath) || File.ReadAllText(layoutLaunchPath).Trim()!="ne"; } catch(IOException) { return true; } }
        set { try { File.WriteAllText(layoutLaunchPath,value?"ano":"ne"); } catch(IOException) {} catch(UnauthorizedAccessException) {} }
    }
    // Start what is missing; returns the entries that were started. Not started: windows of Windows itself (Explorer,
    // store apps hosted in ApplicationFrameHost) – starting their exe does not give back that window, so we only name them.
    List<LayoutEntry> LaunchMissing(List<LayoutEntry> missing,IEnumerable<IntPtr> before) {
        var started=new List<LayoutEntry>();
        foreach(var e in missing.Take(15)) {
            string exe=Path.GetFileName(e.Exe).ToLowerInvariant();
            // Layouts saved before the folder column existed: take the folder from the session, if Abyssa still knows it.
            if(e.Cwd.Length==0 && e.Sessions.Length>0) {
                var still=e.Sessions.Split(',').Where(k => sessions.ContainsKey(k)).Select(k => sessions[k]).FirstOrDefault(i => !string.IsNullOrEmpty(i.Cwd) && !string.IsNullOrEmpty(i.Distro));
                if(still!=null) { e.Distro=still.Distro;e.Cwd=still.Cwd; }
            }
            try {
                if(e.Cwd.Length>0) { OpenClaude(e.Distro,e.Cwd,Path.GetFileName(e.Cwd.TrimEnd('/')),null,null,false);started.Add(e); }
                // Windows Terminal lives in a protected store folder: its exe cannot be started directly, wt.exe can.
                else if(exe=="windowsterminal.exe") { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("wt.exe","-w new") { UseShellExecute=true });started.Add(e); }
                else if(e.Exe.Length>0 && File.Exists(e.Exe) && exe!="explorer.exe" && exe!="applicationframehost.exe") {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Exe) { UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(e.Exe) });
                    started.Add(e);
                }
            } catch(System.ComponentModel.Win32Exception) {} catch(IOException) {}
        }
        if(started.Count==0) return started;
        // Watch for the new windows: each one that belongs to a started program goes to its place; placed again 2 s later,
        // because some programs (browsers) move their window to their own remembered spot right after showing it.
        var known=new HashSet<IntPtr>(before);
        var pending=new List<LayoutEntry>(started);
        var placed=new List<KeyValuePair<IntPtr,LayoutEntry>>();
        double until=Now+30;
        var timer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(500) };
        timer.Tick+=delegate {
            foreach(var o in CurrentLayout()) {
                if(known.Contains(o.Key)) continue;
                known.Add(o.Key);
                string exe=Path.GetFileName(o.Value.Exe);
                var e=pending.FirstOrDefault(p => p.Cwd.Length>0 || Path.GetFileName(p.Exe).Equals("WindowsTerminal.exe",StringComparison.OrdinalIgnoreCase)?exe.Equals("WindowsTerminal.exe",StringComparison.OrdinalIgnoreCase)
                    :string.Equals(p.Exe,o.Value.Exe,StringComparison.OrdinalIgnoreCase));
                if(e==null) continue;
                pending.Remove(e);ApplyLayoutPlace(o.Key,e);placed.Add(new KeyValuePair<IntPtr,LayoutEntry>(o.Key,e));
                var h=o.Key;var entry=e;
                var later=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromSeconds(2) };
                later.Tick+=delegate { later.Stop();if(IsWindow(h) && !entry.Pinned) ApplyLayoutPlace(h,entry); };
                later.Start();
            }
            if(pending.Count==0 || Now>until) {
                timer.Stop();
                if(pending.Count>0) { Say("Rozložení: "+pending.Count+" spuštěných oken jsem nenašla: "+string.Join(", ",pending.Select(Describe).Distinct().Take(6))+".");bubbleUntil=Now+7; }
            }
        };
        timer.Start();
        return started;
    }
    static string Short(string text) { return text.Length>30?text.Substring(0,29)+"…":text; }
}
