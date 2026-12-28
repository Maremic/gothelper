using System.Collections.Generic;
using System.Linq;
using Forms=System.Windows.Forms;

// Přehledná nabídka (uživatel 3. 12. 2026: „nástrojů má hodně, má to být přehledné a rychlé“).
// Položky vznikají na různých místech kódu (každý soubor si přidá svoje); tady se po sestavení jen přeskládají
// do skupin (MenuPlan): nahoře to, co se dělá denně, pod čarou skupiny podle toho, čeho se věc týká, a nastavení zvlášť.
// Přeskládáno 28. 12. 2026 („je jich moc, zvláštně oddělené, něco víckrát jako barva“): třináct položek leželo mimo skupiny.
// Nová položka: připsat ji do MenuPlan; že na žádnou nezapomeneme, hlídá tests/nabidka_check.py.
// Položky se hledají podle začátku textu; co se nenajde (přejmenovaná položka), zůstane v hlavní nabídce, nic se neztratí.
partial class Abyssa {
    // Skupina "" = přímo v hlavní nabídce, "-" = čára, {1}/{2}/{4} = jméno postavy v tom pádě (Names.cs).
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
        new[]{"Nastavení","První nastavení","Jak tě oslovuji","Jazyk / Language","-","Svitek s questy","Claude vidí otevřené questy"},
        new[]{"","-","Ukončit"}
    };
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
                // Poslední řádek plánu (Ukončit): před něj přijde všechno, co plán nezná (nová nebo přejmenovaná položka), ať se nic neztratí.
                if(top.Count>0) { top.AddRange(all);all.Clear(); }
                top.AddRange(into);continue;
            }
            while(into.Count>0 && into[into.Count-1] is Forms.ToolStripSeparator) into.RemoveAt(into.Count-1);
            if(into.Count==0) continue;
            var group=new Forms.ToolStripMenuItem(plan[0]);
            foreach(var item in into) group.DropDownItems.Add(item);
            top.Add(group);
        }
        foreach(var item in top.OfType<Forms.ToolStripMenuItem>().SelectMany(g => g.DropDownItems.Cast<Forms.ToolStripItem>()))
            if(item.Text!=null && item.Text.StartsWith("Vzhled · ")) item.Text="Průhlednost, mlha a zjevení…";
        menu.Items.Clear();
        foreach(var i in top) menu.Items.Add(i);
        // Překlad až po seskupení (skupiny se hledají podle českých textů) a znovu při každém otevření: některé položky
        // si text přepisují samy (Toolbox s počtem rad, questy). Viz Lang.cs.
        TranslateMenu(menu.Items);
        menu.Opening+=delegate { TranslateMenu(menu.Items); };
    }
}
