using System;

// Jméno postavy v hláškách (uživatel 8. 12. 2026: „dát každé postavě jméno, ať to není pořád ‚Abyssa je schovaná‘ – u mužských
// charakterů je to divné“; jména jsou odkazy na staré knihy: Grimoár, Žaltář, Rubrica, Hřbetník,
// Palimpsesta). Jméno a rod jsou ve skin.txt, aby hlášky seděly česky:
//   jmeno = Rubrica | Rubriky | Rubrice | Rubriku | Rubrico | Rubrice | Rubricou   pády 1.–7. oddělené |
//   jmeno-privl = Rubričin                                                        čí („Rubričin pult“)
//   rod = z                                                                       z = ženský, m = mužský („udělala/udělal jsem“)
// Bez „jmeno“ (Abyssa, technická verze, skin bez jména) platí Abyssa. Názvy oken a dialogů nesou název aplikace, ne postavy.
partial class Abyssa {
    static readonly string[] abyssaForms={"Abyssa","Abyssy","Abysse","Abyssu","Abysso","Abysse","Abyssou"};
    static string[] NameForms {
        get {
            var forms=SkinValue("jmeno","").Split('|');
            return forms.Length==7?Array.ConvertAll(forms,f => f.Trim()):abyssaForms;
        }
    }
    // Jméno postavy v daném pádu (1 = kdo, 2 = koho/čeho, 3 = komu, 4 = koho/co, 5 = oslovení, 6 = o kom, 7 = s kým).
    static string Jmeno(int pad) { return NameForms[Math.Max(1,Math.Min(7,pad))-1]; }
    // Jinde než v češtině jen jméno: překlad si přivlastnění dělá sám („{0}'s desk“).
    static string JmenoPrivl { get { return Language!="cs"?Jmeno(1):NameForms==abyssaForms?"Abyssin":SkinValue("jmeno-privl",Jmeno(1)); } }
    static bool CharacterMale { get { return NameForms!=abyssaForms && SkinValue("rod","z").StartsWith("m",StringComparison.OrdinalIgnoreCase); } }
    // Tvar podle rodu postavy: Rod("udělala","udělal").
    static string Rod(string zena,string muz) { return CharacterMale?muz:zena; }
}
