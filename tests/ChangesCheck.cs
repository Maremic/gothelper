using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// Kontrola čtení výstupu connect.py changes (windows/PultChanges.cs, ParseChanges) bez oken.
// Vstup = skutečný výstup konektoru (tests/base_check.py ho uloží s argumentem --dump <soubor>).
partial class Abyssa {
    public static int ChangesCheckMain(string input) {
        var notes=new List<string>();
        var repos=ParseChanges(File.ReadAllText(input),notes);
        Func<bool,string,bool> check=(ok,what) => { if(!ok) throw new Exception("ChangesCheck: "+what);return true; };
        check(repos.Count==1,"jedno repo");
        var files=repos[0].Files.ToDictionary(f => f.Path);
        check(files.Count==4,"čtyři soubory: "+string.Join(", ",files.Keys));
        check(files["c.txt"].Kind=="R" && files["c.txt"].Old=="b.txt","přejmenování");
        check(files["a.txt"].Earlier && files["a.txt"].Added==2 && files["a.txt"].Removed==1,"značka a počty u a.txt");
        check(files["a.txt"].Diff.Any(l => l=="+session") && files["a.txt"].Diff.All(l => !l.StartsWith("@file")),"diff a.txt");
        check(files["d.txt"].Kind=="?" && !files["d.txt"].Earlier,"nový soubor mimo git");
        check(files.ContainsKey("novy soubor.txt"),"soubor s mezerou");
        check(notes.Any(n => n.Contains("neexistuje")),"poznámka o smazané složce");
        var sample=new ChangedFile { Repo="/repo",Path="new.cs",Old="old.cs" };
        sample.Diff.AddRange(new[] { "--- a/old.cs","+++ b/new.cs","@@ -4,3 +8,3 @@"," context","-old","+new"," tail",
            "@@ -18 +25 @@ method","-old2","+new2","\\ No newline at end of file" });
        check(ReviewLine(sample,1)==null && ReviewLine(sample,2)==null && ReviewLine(sample,10)==null,"mimo text");
        check(ReviewLine(sample,4).Contains("old.cs · původní řádek 5"),"smazaný řádek");
        check(ReviewLine(sample,5).Contains("new.cs · řádek 9"),"přidaný řádek");
        check(ReviewLine(sample,6).Contains("řádek 10"),"kontext");
        check(ReviewLine(sample,9).Contains("řádek 25") && ReviewLine(sample,9).Contains("> +new2"),"další úsek");
        // Poslední běh testů (řádek @tests) → věta v okně Změny a na webovém pultu.
        words=new Dictionary<string,string>();wordPrefixes=new List<KeyValuePair<string,string>>();   // česky bez ohledu na nastavení počítače
        string state;
        check(TestsText(File.ReadAllText(input),out state)=="✓ Poslední testy prošly · prošlo 8 · přeskočeno 1 · ⚠ po nich ještě upraveno: d.txt" && state=="stale","testy z konektoru");
        check(TestsText("@tests\tok\t8\t0\t0\t\n",out state)=="✓ Poslední testy prošly · prošlo 8" && state=="ok","testy prošly");
        check(TestsText("@tests\tfail\t7\t2\t\t\n",out state)=="✕ Poslední testy spadly · prošlo 7 · spadlo 2" && state=="fail","testy spadly");
        check(TestsText("@tests\tnone\t\t\t\t\n",out state)!=null && state=="none","testy neběžely");
        check(TestsText("|@tests\tok\t8\t0\t0\t\n@none\tx\n",out state)==null && TestsText(null,out state)==null,"řádek diffu ani starší konektor nejsou výsledek testů");
        ParseChanges("@result\tOvěřeno\n",notes);
        check(notes.Contains("Ověřeno"),"výsledek K2");
        var copy=new ChangedFile { Repo="/other",Path="new.cs",Old="old.cs" };
        check(ReviewPath(copy)!=ReviewPath(sample),"stejná cesta ve dvou repech");
        check(PreviewChanged(null,sample),"nový soubor");
        copy.Diff.AddRange(sample.Diff);
        check(!PreviewChanged(copy,sample),"stejný náhled");
        copy.Diff[5]="+jiný";
        check(PreviewChanged(copy,sample),"změna obsahu při stejném počtu řádků");
        Console.WriteLine("CHANGES-OK");
        return 0;
    }
}
static class ChangesCheckEntry { [STAThread] static int Main(string[] a) { return Abyssa.ChangesCheckMain(a[0]); } }
