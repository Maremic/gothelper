using System.Collections.Generic;
using System.Linq;
using Forms=System.Windows.Forms;

// Přehledná nabídka (uživatel 3. 12. 2026: „nástrojů má hodně, má to být přehledné a rychlé“).
// Položky vznikají na různých místech kódu (každý soubor si přidá svoje); tady se po sestavení jen přeskládají
// podle MenuPlan: v nabídce je jen to, co se dělá denně, skupiny pod tím se kreslí v okně Nastavení a nástroje (SettingsHub.cs).
// Přeskládáno 28. 12. 2026 („je jich moc, zvláštně oddělené, něco víckrát jako barva“): třináct položek leželo mimo skupiny.
// Nová položka: připsat ji do MenuPlan; že na žádnou nezapomeneme, hlídá tests/nabidka_check.py.
// Položky se hledají podle začátku textu; co se nenajde (přejmenovaná položka), spadne do skupiny Ostatní, nic se neztratí.
partial class Abyssa {
    // Skupina "" = přímo v hlavní nabídce, pojmenovaná = v okně Nastavení a nástroje, "-" = čára, {1}/{2}/{4} = jméno postavy v tom pádě (Names.cs).
    static readonly string[][] MenuPlan={
        new[]{"","Pult","Nový Claude","Quest","Přehled dne","Komunikace","Ukaž Claudovi","-"},
        new[]{"Session","Svitky session","Projekty na svitcích","-","Navázat na svitku","Navazování Clauda","Pokyny pro Předat a navázat","-",
            "Zavírání nepotřebných","Obnova session","Probuzení po obnově","-","Sessions napříč účty"},
        new[]{"Claude","Toolbox Clauda","Povolení Clauda a hlídač","Ovládání plochy","Pravidla pro Clauda"},
        new[]{"Okna","Velín","Terminály session","Rozložení oken","-","Připnout okna","Vrátit připnuté okno","Připnutá okna: kouř nebo neon","-",
            "Rámeček kolem terminálů","Velikost rámečku","-","Režim soustředění","Pracovní okna a nastavení"},
        new[]{"Vzhled","Schovat {4}","Postava (skin)","Barva postavy","Barva technické verze","Efekt technické verze","Vzhled · barva","-",
            "S postavou měnit i tapetu","Pozadí pultu","Chapadla kolem monitoru","-","Easter eggy","Přehrát zjevení","Složka na nové obrázky"},
        new[]{"Zábava","YouTube nad prací","Náhodné video","Titulky vedle {2}","-","Kabinet kuriozit"},
        new[]{"Nástroje","Uklidit plochu","Vrátit poslední úklid","Úklid plochy sám","-","Questy v Notepadu","Tým v síti","-","Vestavěný terminál (zkouška)"},
        new[]{"Nastavení","První nastavení","Jak tě oslovuji","Jazyk / Language","Otevřít pult po startu","-","Svitek s questy","Claude vidí otevřené questy"},
        new[]{"","Nastavení a nástroje","Nápověda","-","Ukončit"}
    };
    // Nabídka, kterou jde připravit bez otevření: okno Nastavení a nástroje potřebuje totéž doplnění (zaškrtnutí, seznamy účtů,
    // rozložení…), které položky dělají těsně před ukázáním nabídky.
    sealed class MainMenu : Forms.ContextMenuStrip {
        static readonly System.Reflection.MethodInfo show=typeof(Forms.ToolStripDropDownItem).GetMethod("OnDropDownShow",
            System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        internal void Prepare() { OnOpening(new System.ComponentModel.CancelEventArgs()); }
        internal static void PrepareSub(Forms.ToolStripMenuItem item) { show.Invoke(item,new object[]{System.EventArgs.Empty}); }
    }
    sealed class ToolGroup { public string Name;public List<Forms.ToolStripItem> Items; }
    readonly List<ToolGroup> toolGroups=new List<ToolGroup>();
    void ArrangeMenu(Forms.ContextMenuStrip menu) {
        var all=menu.Items.Cast<Forms.ToolStripItem>().ToList();
        // Společná podnabídka z DesktopTidy.cs se rozpustí: první nastavení patří k nastavení, úklid k nástrojům.
        foreach(var box in all.OfType<Forms.ToolStripMenuItem>().Where(i => i.Text=="Nástroje").ToList()) {
            all.Remove(box);all.AddRange(box.DropDownItems.Cast<Forms.ToolStripItem>().ToList());
        }
        all.RemoveAll(i => i is Forms.ToolStripSeparator);
        // V technické verzi postava není, její barva by tu byla podruhé a zašedlá.
        if(TechMode) all.RemoveAll(i => i.Text!=null && i.Text.StartsWith("Barva postavy"));
        var top=new List<Forms.ToolStripItem>();
        foreach(var plan in MenuPlan) {
            var into=new List<Forms.ToolStripItem>();
            foreach(string line in plan.Skip(1)) {
                // Čára jen mezi položkami: nikdy první ani dvě za sebou (některé položky v nabídce nemusí být).
                if(line=="-") { if(plan[0].Length==0 || into.Count>0 && !(into[into.Count-1] is Forms.ToolStripSeparator)) into.Add(new Forms.ToolStripSeparator());continue; }
                string start=line.Replace("{4}",Jmeno(4)).Replace("{2}",Jmeno(2));
                // Quest má v textu počet a mění se, proto se nehledá podle začátku.
                var item=line=="Quest"?questMenuItem:all.FirstOrDefault(i => i.Text!=null && i.Text.StartsWith(start));
                if(item!=null) { all.Remove(item);into.Add(item); }
            }
            if(plan[0].Length==0) {
                top.AddRange(into);continue;
            }
            while(into.Count>0 && into[into.Count-1] is Forms.ToolStripSeparator) into.RemoveAt(into.Count-1);
            if(into.Count==0) continue;
            toolGroups.Add(new ToolGroup { Name=plan[0],Items=into });
        }
        // Co plán nezná (nová nebo přejmenovaná položka), ať se neztratí.
        if(all.Count>0) toolGroups.Add(new ToolGroup { Name="Ostatní",Items=all });
        foreach(var item in toolGroups.SelectMany(g => g.Items))
            if(item.Text!=null && item.Text.StartsWith("Vzhled · ")) item.Text="Průhlednost, mlha a zjevení…";
        menu.Items.Clear();
        foreach(var i in top) menu.Items.Add(i);
        // Překlad až po seskupení (skupiny se hledají podle českých textů) a znovu při každém otevření: některé položky
        // si text přepisují samy (Toolbox s počtem rad, questy). Viz Lang.cs.
        TranslateMenu(menu.Items);
        menu.Opening+=delegate { TranslateMenu(menu.Items); };
    }
}
