using System;
using System.IO;

// Kontrola jmen postav (windows/Names.cs) bez Abyssy: načte skin.txt každé postavy do skinInfo (jako při startu) a vypíše
// hlášky s jménem a rodem; bez skinu musí platit Abyssa. NamesCheck.exe <složka skins>
partial class Abyssa {
    public static int NamesCheckMain(string skins) {
        Action<string> load=id => {
            skinInfo.Clear();
            if(id==null) return;
            foreach(string line in File.ReadAllLines(Path.Combine(skins,id,"skin.txt"))) {
                string l=line.Trim();int eq=l.IndexOf('=');
                if(l.StartsWith("#") || eq<0) continue;
                skinInfo[l.Substring(0,eq).Trim()]=l.Substring(eq+1).Trim();
            }
        };
        load(null);
        if(Jmeno(1)!="Abyssa" || Jmeno(4)!="Abyssu" || JmenoPrivl!="Abyssin" || Rod("a","b")!="a") throw new Exception("NamesCheck: bez skinu má platit Abyssa");
        // Prémiové skiny (čaroděj, rytíř…) jsou jen ve složce GOTHELPER_PREMIUM_DIR\skins – bez ní se přeskočí.
        foreach(string id in new[]{"carodej","rytir","nekromant","kostlivec","carodejnice"}) {
            if(!File.Exists(Path.Combine(skins,id,"skin.txt"))) { Console.WriteLine("přeskočeno (není): "+id);continue; }
            load(id);
            if(NameForms==abyssaForms) throw new Exception("NamesCheck: "+id+" nemá 7 pádů jména");
            Console.WriteLine(Jmeno(1)+" je "+Rod("schovaná","schovaný")+" · Schovat "+Jmeno(4)+" do rohu · "+JmenoPrivl+" pult · "+
                Rod("Udělala","Udělal")+" jsem /clear · zkopíroval"+Rod("a","")+" jsem · otevřené "+Jmeno(7)+" · u "+Jmeno(2));
        }
        Console.WriteLine("NAMES-OK");
        return 0;
    }
}
static class NamesCheckEntry { [STAThread] static int Main(string[] a) { return Abyssa.NamesCheckMain(a[0]); } }
