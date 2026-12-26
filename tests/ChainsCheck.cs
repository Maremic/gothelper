using System;
using System.Collections.Generic;
using System.Linq;

// Pro tests/retez_svitky_check.py: kdo po kom pokračuje, pořadí a názvy svitků řetězu, kdy se ptát na zavření (windows/Chains.cs).
partial class Abyssa {
    static SessionInfo Part(string key,string chain,int part,string parent="",bool handed=false,string state="idle",string title="",string name="") {
        return new SessionInfo { Key=key,Chain=chain,ChainPart=part,ChainParent=parent,ChainName=name,Handed=handed,State=state,Title=title,Folder="a" };
    }
    internal static int ChainsCheck() {
        if(WithoutPart("Agenti v Abysse, díl 2")!="Agenti v Abysse" || WithoutPart("Agenti v abysse, 3. díl")!="Agenti v abysse" ||
           WithoutPart("Devblog (díl 12)")!="Devblog" || WithoutPart("Rozdíl 5")!="Rozdíl 5" || WithoutPart("Díl 4")!="Díl 4") return 1;
        var one=Part("aaaa1111","x",1,"",true);var two=Part("bbbb2222","x",2,"aaaa1111",true);var three=Part("cccc3333","x",3,"bbbb2222",false,"working");
        var branch=Part("dddd4444","x",4,"aaaa1111");var other=Part("eeee5555","",0,"",false,"waiting");
        if(Heir(one,new[]{one,two,three})!=three || Heir(two,new[]{one,two,three})!=three || Heir(three,new[]{one,two,three})!=null) return 2;
        if(Heir(one,new[]{one,three})!=three) return 3;                  // prostřední díl už skončil
        if(Heir(two,new[]{one,two,three,branch})!=three) return 4;       // druhá větev řetězu není nástupce
        if(Heir(branch,new[]{one,two,three,branch})!=null) return 5;
        if(Heir(Part("a","x",1,"",true),new[]{Part("b","x",2),Part("c","y",2)}).Key!="b") return 6;   // starší záznam bez předchůdce
        if(Heir(other,new[]{one,other})!=null) return 7;
        // Čekající napřed, díly řetězu u sebe, předaná poslední; předaná bez otevřeného nástupce se neukáže.
        var lone=Part("ffff6666","z",1,"",true);
        string order=string.Join(",",OrderScrolls(new[]{one,lone,three,Part("gggg7777","",0,"",false,"working"),two,other}).Select(s => s.Key.Substring(0,1)));
        if(order!="e,g,c,b,a" && order!="e,c,b,a,g") { Console.WriteLine(order);return 8; }
        if(ChainTitle(Part("a","x",2,"","".Length>0,"idle","Jiný název, díl 2","Agenti"))!="Agenti" || ChainTitle(Part("a","x",2,"",false,"idle","Agenti, díl 2"))!="Agenti") return 9;
        var t=new DateTime(2026,12,26,4,0,0);
        if(!HandedNeedsAsk(DateTime.MinValue,t,t.AddSeconds(10)) || HandedNeedsAsk(t.AddSeconds(1),t,t.AddHours(1)) || HandedNeedsAsk(t.AddSeconds(-30),t,t.AddSeconds(10))) return 10;
        return 0;
    }
}
static class ChainsCheckEntry { [STAThread] static int Main() { return Abyssa.ChainsCheck(); } }
