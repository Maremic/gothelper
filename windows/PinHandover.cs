using System;
using System.Collections.Generic;

// "Navázat" / "Předat" from a pinned Claude terminal: the new session's window takes over the pin – same place and size –
// and the old window is unpinned and goes back where it was before pinning (rozhodnutí 3. 12. 2026, variant "výměna").
// The new window is recognised as the first new Windows Terminal window that appears within 30 s of the click.
partial class Abyssa {
    IntPtr handoverFrom,handoverTo;
    HashSet<IntPtr> handoverBefore;
    double handoverUntil,handoverSettleUntil;
    Bounds handoverPlace;

    void PrepareHandover(SessionInfo s) {
        IntPtr old;
        handoverFrom=IntPtr.Zero;
        if(!sessionHosts.TryGetValue(s.Key,out old) || !IsPin(old)) return;
        handoverBefore=TopWindows();handoverFrom=old;handoverUntil=Now+30;
    }
    HashSet<IntPtr> TopWindows() {
        var found=new HashSet<IntPtr>();
        EnumWindows(delegate(IntPtr h,IntPtr data) { if(IsWindowVisible(h)) found.Add(h);return true; },IntPtr.Zero);
        return found;
    }
    static bool TerminalWindow(IntPtr h) {
        try { using(var p=System.Diagnostics.Process.GetProcessById((int)Owner(h))) return p.ProcessName.Equals("WindowsTerminal",StringComparison.OrdinalIgnoreCase); }
        catch(ArgumentException) { return false; } catch(InvalidOperationException) { return false; }
    }
    // Called from KeepPinsOnTop (every 0.5 s).
    void WatchHandover() {
        // Windows Terminal may still resize its fresh window right after opening: keep the inherited place for 3 s.
        if(handoverTo!=IntPtr.Zero) {
            Bounds now;
            if(Now>handoverSettleUntil || !IsPin(handoverTo)) handoverTo=IntPtr.Zero;
            else if(GetWindowRect(handoverTo,out now) && (now.Left!=handoverPlace.Left || now.Top!=handoverPlace.Top ||
                    now.Right!=handoverPlace.Right || now.Bottom!=handoverPlace.Bottom))
                SetWindowPos(handoverTo,new IntPtr(-1),handoverPlace.Left,handoverPlace.Top,
                    handoverPlace.Right-handoverPlace.Left,handoverPlace.Bottom-handoverPlace.Top,0x10);
        }
        if(handoverFrom==IntPtr.Zero) return;
        if(Now>handoverUntil || !IsPin(handoverFrom)) { handoverFrom=IntPtr.Zero;return; }
        foreach(var h in TopWindows()) {
            if(handoverBefore.Contains(h) || !Eligible(h) || !TerminalWindow(h)) continue;
            var old=handoverFrom;handoverFrom=IntPtr.Zero;
            Bounds place;
            if(!GetWindowRect(old,out place)) return;
            Unpin(old);
            PinWindow(h,place);
            if(IsPin(h)) { handoverTo=h;handoverPlace=place;handoverSettleUntil=Now+3; }
            return;
        }
    }
}
