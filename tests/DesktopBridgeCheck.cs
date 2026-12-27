using System;
using System.Linq;

// Kontrola Ovládání plochy (windows/DesktopBridge.cs) bez Abyssy: výchozí režim a čtení ovladani.txt (jen „rezim = cteni“
// nebo „plne“ zapíná, komentář ani překlep ne), seznam oken na této ploše, krok 2: ověření identity okna (id + pid + program
// – cizí pid, jiný program nebo neplatné číslo okna neprojde) a přenesení dopředu (zkouší se na okně, které už vpředu je,
// takže se na ploše nic nepřehází). Titulky se nevypisují (jména zákazníků), jen program a poloha.
// Překlad (z windows\, stejné odkazy jako Spustit.cmd): csc /target:exe /main:DesktopBridgeCheckEntry /out:DesktopBridgeCheck.exe *.cs ..\tests\DesktopBridgeCheck.cs
// DesktopBridgeCheck.exe → DESKTOP-OK
partial class Abyssa {
    public static int DesktopBridgeCheckMain() {
        if(ParseDesktopMode(new string[0])!=DesktopMode.Off) throw new Exception("DesktopBridgeCheck: bez souboru musí být vypnuto");
        if(ParseDesktopMode(new[]{"# rezim = cteni","rezim = vypnuto"})!=DesktopMode.Off) throw new Exception("DesktopBridgeCheck: komentář nesmí zapnout");
        if(ParseDesktopMode(new[]{"rezim = ctení"})!=DesktopMode.Off) throw new Exception("DesktopBridgeCheck: neznámá hodnota = vypnuto");
        if(ParseDesktopMode(new[]{"rezim = vypnuto"," Rezim = CTENI "})!=DesktopMode.Read) throw new Exception("DesktopBridgeCheck: rezim = cteni má zapnout");
        if(ParseDesktopMode(new[]{"rezim = plne"})!=DesktopMode.Full) throw new Exception("DesktopBridgeCheck: rezim = plne má zapnout ovládání");
        if(ParseDesktopMode(new[]{"rezim = plne","stop = Win+Alt+X"})!=DesktopMode.Full) throw new Exception("DesktopBridgeCheck: řádek stop nesmí měnit režim");
        uint stopMods,stopKey;ParseHotkey("Win+Alt+X",out stopMods,out stopKey);
        if(stopKey!=(uint)'X' || (stopMods&0xF)!=9) throw new Exception("DesktopBridgeCheck: nouzová zkratka Win+Alt+X");
        if(ParseDesktopMode(new[]{"rezim = plne","rezim = cteni"})!=DesktopMode.Read) throw new Exception("DesktopBridgeCheck: platí poslední řádek");
        if(ModeName(ParseDesktopMode(new[]{"rezim = plné"}))!="vypnuto" || ModeName(DesktopMode.Full)!="plne") throw new Exception("DesktopBridgeCheck: název režimu");
        // Ovládání podle obrazovky (ScreenControl.cs): vypínač jen „obrazovka = ano“, zkratky jen známé klávesy, modifikátory před klávesou.
        if(ParseScreenFlag(new string[0]) || ParseScreenFlag(new[]{"# obrazovka = ano"}) || ParseScreenFlag(new[]{"obrazovka = ano","obrazovka = ne"}))
            throw new Exception("DesktopBridgeCheck: obrazovka je výchozí vypnutá, komentář ji nezapne, platí poslední řádek");
        if(!ParseScreenFlag(new[]{"rezim = plne"," Obrazovka = ANO "})) throw new Exception("DesktopBridgeCheck: obrazovka = ano zapíná");
        var combo=ParseKeyCombo("ctrl+shift+f");
        if(combo==null || combo.Count!=3 || combo[0][0]!=0x11 || combo[1][0]!=0x10 || combo[2][0]!=(ushort)'F') throw new Exception("DesktopBridgeCheck: ctrl+shift+f");
        if(ParseKeyCombo("enter")[0][0]!=0x0D || ParseKeyCombo("down")[0][1]!=1 || ParseKeyCombo("f12")[0][0]!=0x7B) throw new Exception("DesktopBridgeCheck: enter/down/f12");
        foreach(string bad in new[]{"","ctrl","f+ctrl","ctrl+ahoj","f13","ctrl++a","a+b"})
            if(ParseKeyCombo(bad)!=null) throw new Exception("DesktopBridgeCheck: neplatná zkratka prošla: "+bad);
        var list=ListWindows(0);
        foreach(var w in list)
            Console.WriteLine(w["id"]+"  "+w["program"]+"  monitor "+w["monitor"]+"  "+w["sirka"]+"×"+w["vyska"]+(true.Equals(w["vpredu"])?"  VPŘEDU":"")+(true.Equals(w["minimalizovane"])?"  min":""));
        if(list.Any(w => ((string)w["titulek"]).Length==0 && !w.ContainsKey("dialog_okna"))) throw new Exception("DesktopBridgeCheck: okno bez titulku nepatří do seznamu");
        if(list.Count(w => true.Equals(w["vpredu"]))>1) throw new Exception("DesktopBridgeCheck: vpředu může být jen jedno okno");
        Console.WriteLine(list.Count+" oken");
        string title;
        foreach(var w in list.Take(5)) {
            var h=new IntPtr(Convert.ToInt64(((string)w["id"]).Substring(2),16));
            uint pid=(uint)w["pid"];string program=(string)w["program"];
            if(program.Length==0) continue;
            if(!SameWindow(h,pid,program,0,out title)) throw new Exception("DesktopBridgeCheck: okno ze seznamu musí projít ověřením ("+program+")");
            if(SameWindow(h,pid+1,program,0,out title)) throw new Exception("DesktopBridgeCheck: cizí pid nesmí projít");
            if(SameWindow(h,pid,program+"x",0,out title)) throw new Exception("DesktopBridgeCheck: jiný program nesmí projít");
            if(SameWindow(h,pid,program,pid,out title)) throw new Exception("DesktopBridgeCheck: vlastní okno Abyssy nesmí projít");
        }
        if(SameWindow(new IntPtr(0x7FFFFFF0),1,"x",0,out title) || SameWindow(IntPtr.Zero,0,"",1,out title))
            throw new Exception("DesktopBridgeCheck: neplatné okno nesmí projít");
        IntPtr front=GetForegroundWindow();
        if(front!=IntPtr.Zero) {
            if(!ActivateWindow(front)) throw new Exception("DesktopBridgeCheck: okno, které už je vpředu, musí zůstat vpředu");
            Console.WriteLine("aktivace okna vpředu: OK");
        }
        Console.WriteLine("DESKTOP-OK");
        return 0;
    }
}
static class DesktopBridgeCheckEntry { [STAThread] static int Main() { return Abyssa.DesktopBridgeCheckMain(); } }
