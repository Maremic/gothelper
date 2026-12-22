using System.Collections.Generic;
using System.Linq;
using Forms=System.Windows.Forms;

// Přehledná nabídka (uživatel 3. 12. 2026: „nástrojů má hodně, má to být přehledné a rychlé“).
// Položky vznikají na různých místech kódu (každý soubor si přidá svoje); tady se po sestavení jen přeskládají
// do skupin: nahoře to, co se dělá denně, nastavení vzhledu a méně časté věci v podnabídkách.
// Položky se hledají podle začátku textu; co se nenajde (přejmenovaná položka), zůstane v hlavní nabídce, nic se neztratí.
partial class Abyssa {
    void ArrangeMenu(Forms.ContextMenuStrip menu) {
        var all=menu.Items.Cast<Forms.ToolStripItem>().ToList();
        var used=new HashSet<Forms.ToolStripItem>();
        System.Func<string,Forms.ToolStripItem> take=delegate(string start) {
            var found=all.FirstOrDefault(i => !used.Contains(i) && i.Text!=null && i.Text.StartsWith(start));
            if(found!=null) used.Add(found);
            return found;
        };
        System.Func<string,string[],Forms.ToolStripMenuItem> group=delegate(string title,string[] starts) {
            var g=new Forms.ToolStripMenuItem(title);
            foreach(var s in starts) {
                if(s=="-") { g.DropDownItems.Add(new Forms.ToolStripSeparator());continue; }
                var item=take(s);
                if(item!=null) g.DropDownItems.Add(item);
            }
            return g;
        };
        // Pořadí hlavní nabídky. null = oddělovač.
        var top=new List<Forms.ToolStripItem>();
        System.Action<Forms.ToolStripItem> add=delegate(Forms.ToolStripItem i) { if(i!=null) top.Add(i); };
        add(take("Schovat "+Jmeno(4)));
        add(take("Pult"));
        add(take("Nový Claude"));
        add(take("Toolbox Clauda"));
        add(take("Ukaž Claudovi"));
        add(take("Tým v síti"));
        used.Add(questMenuItem);add(questMenuItem);
        top.Add(null);
        add(group("Claude a svitky",new[]{"Jak tě oslovuji","Povolení Clauda a hlídač","Přehled dne","-","Svitky session","Navázat na svitku","Pokyny pro Předat a navázat"}));
        add(group("Questy – nastavení",new[]{"Questy v Notepadu","Svitek s questy","Claude vidí otevřené questy"}));
        add(group("Okna",new[]{"Připnout okna","Vrátit připnuté okno","Rozložení oken","Velín","Terminály session","-","Režim soustředění","Pracovní okna a nastavení"}));
        add(group("Video",new[]{"YouTube nad prací","Náhodné video","Titulky vedle "+Jmeno(2)}));
        add(take("Nástroje"));
        add(group("Vzhled",new[]{"Jazyk / Language","-","Postava (skin)","Barva postavy","S postavou měnit i tapetu","Pozadí pultu","Efekt technické verze","Barva technické verze","Vzhled · barva","-","Připnutá okna: kouř nebo neon","Rámeček kolem terminálů","Velikost rámečku","Chapadla kolem monitoru",
            "-","Easter eggy","Složka na nové obrázky","Přehrát zjevení"}));
        add(take("Kabinet kuriozit"));
        top.Add(null);
        // Cokoli, co skupiny nepoznaly (nová nebo přejmenovaná položka), zůstane vidět před Ukončit.
        var quit=take("Ukončit");
        foreach(var rest in all.Where(i => !used.Contains(i) && !(i is Forms.ToolStripSeparator))) top.Add(rest);
        add(quit);
        var vzhled=top.OfType<Forms.ToolStripMenuItem>().FirstOrDefault(i => i.Text=="Vzhled");
        if(vzhled!=null) foreach(Forms.ToolStripItem i in vzhled.DropDownItems) if(i.Text!=null && i.Text.StartsWith("Vzhled · ")) i.Text="Barva, krytí mlhy a zjevení…";
        menu.Items.Clear();
        foreach(var i in top) menu.Items.Add(i==null?(Forms.ToolStripItem)new Forms.ToolStripSeparator():i);
        // Překlad až po seskupení (skupiny se hledají podle českých textů) a znovu při každém otevření: některé položky
        // si text přepisují samy (Toolbox s počtem rad, questy). Viz Lang.cs.
        TranslateMenu(menu.Items);
        menu.Opening+=delegate { TranslateMenu(menu.Items); };
    }
}
