using System;

// Kontrola odškrtnutí přečtených rad v Toolboxu (windows/Toolbox.cs: MarkTipLines) bez oken.
// Dřív se rada značila podle čísla řádku a nahradilo se každé „[ ]“ (quest 71/151, 14. 12. 2026): po úpravě souboru
// se odškrtla cizí rada a „[ ]“ uvnitř textu se přepsalo taky.
// Překlad (z windows\, stejné odkazy jako Spustit.cmd): csc /target:exe /main:ToolboxCheckEntry /out:ToolboxCheck.exe *.cs ..\tests\ToolboxCheck.cs
// ToolboxCheck.exe → TOOLBOX-OK
partial class Abyssa {
    public static int ToolboxCheckMain() {
        Func<bool,string,bool> check=(ok,what) => { if(!ok) throw new Exception("ToolboxCheck: "+what);return true; };
        string a="- [ ] 2026-12-14 10:00 · rada A s checkboxem [ ] v textu",b="- [ ] 2026-12-14 10:05 · rada B";
        ToolboxTip tipA=new ToolboxTip { Line=1,Raw=a },tipB=new ToolboxTip { Line=2,Raw=b };
        // Mezitím se nad rady připsal řádek (Notepad / konektor): A je teď na řádku 2, na řádku 1 je cizí rada.
        var lines=MarkTipLines(new[]{"# Rady","- [ ] 2026-12-14 09:00 · cizí rada",a,b},new[]{tipA});
        check(lines[1].StartsWith("- [ ]"),"cizí rada na původním čísle řádku se nesmí odškrtnout");
        check(lines[2]=="- [x] 2026-12-14 10:00 · rada A s checkboxem [ ] v textu","rada A: jen značka na začátku → "+lines[2]);
        check(lines[3]==b,"rada B zůstává nepřečtená");
        // Smazaná rada: nic se nezmění. Dvě stejné rady: odškrtne se ta blíž původnímu místu.
        lines=MarkTipLines(new[]{"# Rady",a},new[]{tipB});
        check(lines[1]==a,"chybějící rada nesmí měnit jiné řádky");
        lines=MarkTipLines(new[]{b,"x","x","x",b},new[]{new ToolboxTip { Line=4,Raw=b }});
        check(lines[0]==b && lines[4].StartsWith("- [x]"),"ze stejných rad ta nejblíž původnímu místu");
        Console.WriteLine("TOOLBOX-OK");
        return 0;
    }
}
static class ToolboxCheckEntry { [STAThread] static int Main() { return Abyssa.ToolboxCheckMain(); } }
