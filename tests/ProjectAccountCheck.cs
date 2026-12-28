using System;
using System.Collections.Generic;
using System.IO;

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
        // Nabídka jiného účtu, když je ten zvolený na limitu.
        Func<string,double,double,ClaudeAccount> acc=(name,five,week) => new ClaudeAccount { Folder="/h/"+name,Email=name+"@x",Current=name+"@x",Five=five,Week=week };
        Func<ClaudeAccount,string> named=a => a==null?"nic":Path.GetFileName(a.Folder);
        var full=acc("plny",100,22);var low=acc("volny",4,58);var mid=acc("stredni",15,18);var unknown=acc("nevim",-1,-1);
        same(named(FreeAccount(new List<ClaudeAccount> { full,mid,unknown,low },full,90)),"volny","nejméně vyčerpaný účet");
        same(named(FreeAccount(new List<ClaudeAccount> { full,acc("tyden",3,95),unknown },full,90)),"nevim","účet bez čísel až nakonec, týdenní limit platí");
        same(named(FreeAccount(new List<ClaudeAccount> { full,acc("skoro",91,10) },full,90)),"nic","účet nad rezervou se nenabízí");
        // Session na limitu: Převzít se nabídne i bez ručního přepnutí účtu.
        Func<ClaudeAccount,string,string> rescue=(chosen,rule) => named(RescueAccount(new List<ClaudeAccount> { full,mid,low },chosen,"/h/plny",rule,90));
        same(rescue(full,""),"volny","zvolený je ten vyčerpaný → nejvolnější účet");
        same(rescue(mid,""),"stredni","ručně zvolený účet s rezervou má přednost");
        same(rescue(full,"stredni"),"stredni","pravidlo projektu určuje účet");
        same(rescue(mid,"plny"),"nic","projekt vázaný na vyčerpaný účet nepřechází jinam");
        low.Current="";
        same(named(FreeAccount(new List<ClaudeAccount> { full,low },full,90)),"nic","odhlášený účet se nenabízí");
        // Jména na odznacích účtů (AccountBadge.cs).
        same(BadgeName("/home/x/.claude-firma","a@b.cz"),"firma","jméno podle složky");
        same(BadgeName("/home/x/.claude","prvni@example.cz"),"prvni","výchozí účet podle e-mailu");
        same(BadgeName("/home/x/.claude",""),"claude","účet bez e-mailu");
        // Jméno z nastavení se ukáže tak, jak ho uživatel napsal (quest:190); přepínače se dál čtou malými písmeny.
        string file=Path.GetTempFileName();
        try {
            File.WriteAllText(file,".claude-firma = Firma | #2E7D8C\r\n");
            same(SettingTextIn(file,".claude-firma",""),"Firma | #2E7D8C","velká písmena ve jménu");
            same(SettingIn(file,".claude-firma",""),"firma | #2e7d8c","přepínač malými písmeny");
            same(SettingTextIn(file,"chybi","nic"),"nic","chybějící řádek");
        } finally { File.Delete(file); }
        same(BadgeShort("info")+BadgeShort("janicka"),"infojani.","zkrácení na svitku");
        Console.WriteLine("PROJECT-ACCOUNT-OK");
    }
}
static class ProjectAccountCheck { static int Main() { try { Abyssa.ProjectAccountRun();return 0; } catch(Exception ex) { Console.WriteLine(ex.Message);return 1; } } }
