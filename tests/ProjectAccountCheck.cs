using System;

// Kontrola účtu podle projektu (windows/Accounts.cs WithProjectAccount) bez Abyssy: zápis pravidla do projekty.txt nesmí
// ztratit názvy, písmena, barvy ani poznámky. Přeložit se zdrojáky z windows\Spustit.cmd a /main:ProjectAccountCheck.
partial class Abyssa {
    public static void ProjectAccountRun() {
        string text="# poznámka\r\na = Web | A | #B5622B\r\n";
        Action<string,string,string> same=(got,want,what) => { if(got!=want) throw new Exception("ProjectAccountCheck: "+what+"\n"+got); };
        string ruled=WithProjectAccount(text,"a",".claude-firma");
        same(ruled,"# poznámka\r\na = Web | A | #B5622B | .claude-firma\r\n","pravidlo u známého projektu");
        same(WithProjectAccount(ruled,"a",""),text,"zrušení pravidla");
        string added=WithProjectAccount(text,"web",".claude");
        same(added,text+"web = web |  |  | .claude\r\n","nový projekt");
        same(WithProjectAccount(added,"web",""),text+"web = web\r\n","zrušení u nového projektu");
        same(WithProjectAccount(text,"jiny",""),text,"nic nezapisovat, když pravidlo není");
        same(WithProjectAccount("","a",".claude").TrimStart(),"a = a |  |  | .claude\r\n","prázdný soubor");
        // Jména na odznacích účtů (AccountBadge.cs).
        same(BadgeName("/home/x/.claude-firma","a@b.cz"),"firma","jméno podle složky");
        same(BadgeName("/home/x/.claude","prvni@example.cz"),"prvni","výchozí účet podle e-mailu");
        same(BadgeName("/home/x/.claude",""),"claude","účet bez e-mailu");
        same(BadgeShort("info")+BadgeShort("janicka"),"infojani.","zkrácení na svitku");
        Console.WriteLine("PROJECT-ACCOUNT-OK");
    }
}
static class ProjectAccountCheck { static int Main() { try { Abyssa.ProjectAccountRun();return 0; } catch(Exception ex) { Console.WriteLine(ex.Message);return 1; } } }
