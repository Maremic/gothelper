using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

// Kontrola pruhu „co teď hoří“ a karet pracujících (windows/PultAlarm.cs) bez spuštění Abyssy, nad vymyšlenými session.
// Překládá a pouští ji tests/pult_pruh_check.py.
partial class Abyssa {
    internal static int PultAlarmCheckMain() {
        // Konstruktor by spustil celou Abyssu (ikona, klávesy, hlídače). Vezme se prázdný objekt a doplní se jen prázdné seznamy.
        var a=(Abyssa)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Abyssa));
        foreach(var f in typeof(Abyssa).GetFields(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public))
            if(f.FieldType.IsGenericType && f.FieldType.GetConstructor(Type.EmptyTypes)!=null && f.GetValue(a)==null) f.SetValue(a,Activator.CreateInstance(f.FieldType));
        typeof(Abyssa).GetField("clock",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(a,System.Diagnostics.Stopwatch.StartNew());
        string empty=Path.Combine(Path.GetTempPath(),"abyssa-pultalarmcheck");Directory.CreateDirectory(empty);
        typeof(Abyssa).GetField("bridgeDir",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(a,empty);
        words=new Dictionary<string,string>();wordPrefixes=new List<KeyValuePair<string,string>>();   // česky bez ohledu na nastavení počítače
        return a.PultAlarmCheckRun(empty);
    }
    static string AllText(DependencyObject at) {
        var text=at as TextBlock;
        if(text!=null) return new System.Windows.Documents.TextRange(text.ContentStart,text.ContentEnd).Text+"\n";
        var button=at as Button;
        if(button!=null) return "["+button.Content+"]\n";
        return string.Concat(LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>().Select(AllText));
    }
    int PultAlarmCheckRun(string folder) {
        var bad=new List<string>();
        Action<bool,string> must=(ok,what) => { if(!ok) bad.Add(what); };
        projectsRead=1e9;
        var now=DateTime.UtcNow;
        Func<string,string,string,int,SessionInfo> add=(key,state,kind,minutes) => {
            var s=new SessionInfo { Key=key,Title=key,State=state,Activity="think",Folder="x",Prompt="",Cwd="",Distro="",Handoff="",HandoffNote="",Place="",
                BriefKind=kind,BriefQuestion=kind=="question"?"Otázka?":"",BriefTime=now.AddMinutes(-minutes),Changed=now.AddMinutes(-minutes) };
            sessions[key]=s;return s;
        };
        add("limit","idle","question",90).FailKind="rate_limit";
        add("ptá","idle","question",40);
        add("volba","waiting","",5);
        add("povolení","working","",12);
        add("pád","idle","question",1).FailKind="server_error";
        add("smyčka","working","",2);healthIssues["smyčka"]=new HealthIssue { Kind="loop",Short="",Text="Točí se." };
        add("hotová","idle","done",3);
        var repeat=add("pořád","idle","question",3);repeat.BriefRepeat=true;repeat.BriefAsked=now.AddHours(-5);
        add("uspaná","idle","question",600).Asleep=true;
        add("pracuje","working","",0).PromptStamp=(long)(now.AddMinutes(-4)-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;
        add("agenti","background","agents",0);
        openAsks=new List<AskInfo> { new AskInfo { Key="permpovolení-1",Folder="x",Question="Spustit příkaz\nPříkaz: x",Options=new[]{"Povolit","Zamítnout"},Created=now.AddMinutes(-12.5) } };

        // 1. Pořadí: spadla, zasekla se, povolení (déle čekající první), otázka, limit. Zbytek nehoří.
        var items=PultItems();
        string order=string.Join(",",Alarms(items).Select(x => x.Item.Key));
        must(order=="pád,smyčka,povolení,volba,ptá,limit","pořadí: "+order);
        var perm=Alarms(items).First(x => x.Item.Key=="povolení");
        must(perm.Title=="povolení čeká 12 min" && perm.Detail.StartsWith("chce povolení: Spustit příkaz · od "),"text povolení: "+perm.Title+" / "+perm.Detail);
        must(PultItemLabel(items.First(i => i.Key=="limit")).StartsWith("došel limit") && PultItemLabel(items.First(i => i.Key=="pád")).StartsWith("spadla"),"štítek karty nerozlišil pád a limit");

        // Jedna barva = jeden stav: svitek (StateTone) a karta (ItemTone) se shodnou, zelená je jen hotová, otázka a volba jsou totéž.
        Func<string,string> tone=k => { var i=items.First(x => x.Key==k);string own=ItemToneKey(i);must(i.Ask!=null || Health(i.Session)!=null || own==StateToneKey(i.Session),"barva karty a svitku se liší: "+k);return own; };
        must(tone("hotová")=="stav-hotovo" && tone("ptá")=="stav-otazka" && tone("volba")=="stav-ceka" && tone("povolení")=="stav-ceka","barvy hotovo / čeká");
        must(tone("pád")=="riziko-nebezpeci" && tone("limit")=="riziko-nebezpeci" && tone("smyčka")=="riziko-nebezpeci" && tone("pořád")=="pult-tlumene","barvy potíží a připomínky");
        must(StateToneKey(sessions["pracuje"])=="stav-pracuje" && StateToneKey(sessions["agenti"])=="pult-tlumene","barva práce");
        must(Tone("stav-otazka").Color==Tone("stav-ceka").Color,"otázka a volba mají mít stejnou barvu");
        must(new[]{"stav-ceka","stav-pracuje","stav-hotovo","riziko-nebezpeci"}.Select(k => Tone(k).Color).Distinct().Count()==4,"dva stavy mají stejnou barvu");
        must(SessionStateText(sessions["ptá"])=="ptá se" && SessionStateText(sessions["pád"])=="spadla" && SessionStateText(sessions["hotová"])=="hotovo","slova na svitku");
        must(TopInSight(0,90,600) && TopInSight(500,300,600) && !TopInSight(-30,90,600) && !TopInSight(560,90,600),"kdy je karta ve sloupci vidět");

        // 2. Pruh: jen nejhorší, ostatní až po rozbalení; v „Po jednom“ se ostatní neopakují.
        BuildPultAlarm();
        PultAlarmFrame(items,items,false);
        string text=AllText(pultAlarm);
        must(text.Contains("Spadla: pád") && text.Contains("+5 dalších") && text.Contains("[Ukázat]") && !text.Contains("limitu"),"pruh: "+text);
        pultAlarmOpen=true;PultAlarmFrame(items,items,false);
        must(AllText(pultAlarm).Contains("Došel limit účtu: limit"),"rozbalený pruh: "+AllText(pultAlarm));
        PultAlarmFrame(items,items.Where(i => i.Key=="pád").ToList(),true);
        text=AllText(pultAlarm);
        must(!text.Contains("další") && !text.Contains("[Ukázat]"),"po jednom, nejhorší už je vidět: "+text);

        // 3. Klid: tichý řádek s počty, rozbalení se zavře.
        foreach(string k in new[]{"limit","ptá","volba","povolení","pád","smyčka"}) sessions.Remove(k);
        openAsks.Clear();healthIssues.Clear();
        items=PultItems();
        PultAlarmFrame(items,items,false);
        must(AllText(pultAlarm).Trim()=="✓ Nic nehoří · pracují 2 session · čeká 2","klid: "+AllText(pultAlarm));
        must(CalmText(1,0)=="Nic nehoří · pracuje 1 session" && CalmText(0,0)=="Nic nehoří","počty v klidu");

        // 4. Karty pracujících: rám jen ta, která opravdu pracuje; text se mění bez přestavění karty.
        pultWork=new StackPanel();
        var waiting=new HashSet<string>(items.Select(i => i.Key));
        PultWorkFrame(waiting,false);
        must(string.Join(",",workCards.Keys.OrderBy(k => k))=="agenti,pracuje","karty pracujících: "+string.Join(",",workCards.Keys));
        var card=workCards["pracuje"];
        must(card.Chip.Text=="pracuje · 4 min","štítek: "+card.Chip.Text);
        must(card.View.BorderThickness.Left==2 && card.View.BorderThickness.Right==2 && workCards["agenti"].View.BorderThickness.Right==0,"rám má mít jen pracující");
        must((card.View.Effect!=null)==(SystemParameters.ClientAreaAnimation && !TechQuiet) && workCards["agenti"].View.Effect==null,"záře podle nastavení animací");
        sessions["pracuje"].Activity="read";PultWorkFrame(waiting,false);
        must(workCards["pracuje"]==card && pultWork.Children.Contains(card.View),"karta se přestavěla kvůli textu");

        // Místo mezi kartami: za povolením, bez povolení nahoře, v „Po jednom“ dole.
        Func<int[],List<PultItem>> orders=o => o.Select((n,i) => new PultItem { Key="k"+i,Order=n }).ToList();
        must(WorkPlace(orders(new[]{0,2,3}),false)==1 && WorkPlace(orders(new[]{2,3}),false)==0 && WorkPlace(orders(new[]{2}),true)==1,"místo karet pracujících");

        // 5. Doběhla: karta pracující zmizí, nová hotová karta jednou zhasíná; po zavřeném pultu ne.
        WorkEndFrame(new List<PultItem>());
        var done=sessions["pracuje"];done.State="idle";done.BriefKind="done";
        items=PultItems();var item=items.First(i => i.Key=="pracuje");
        pultRows["pracuje"]=new PultRow { View=new Border() };
        PultWorkFrame(new HashSet<string>(items.Select(i => i.Key)),false);WorkEndFrame(items);
        must(!workCards.ContainsKey("pracuje"),"karta pracující zůstala po doběhnutí");
        must(glowFading.Count==(SystemParameters.ClientAreaAnimation && !TechQuiet?1:0),"doběhlá má pomalu zhasnout");
        glowFading.Clear();WorkEndFrame(items);
        must(glowFading.Count==0,"zhasínat má jen jednou");
        workSeen["pracuje"]=Now-60;WorkEndFrame(items);
        must(glowFading.Count==0,"session doběhlá při zavřeném pultu nemá zhasínat");

        // 6. Druh chyby z konektoru (brief-<klíč>.txt).
        File.WriteAllText(Path.Combine(folder,"brief-f1.txt"),"question|fail:rate_limit\nNarazila na limit.\n");
        string file=Path.Combine(folder,"session-f1.txt");
        var read=NoteSession(file,new[]{"idle","","x",""},now,new HashSet<string>());
        must(read.BriefKind=="question" && read.FailKind=="rate_limit" && !read.BriefAi,"brief s chybou: "+read.BriefKind+"/"+read.FailKind);
        File.WriteAllText(Path.Combine(folder,"brief-f1.txt"),"question|ai\nTak co?\n");
        read=NoteSession(file,new[]{"idle","","x",""},now,new HashSet<string>());
        must(read.BriefKind=="question" && read.FailKind=="" && read.BriefAi,"brief od Haiku: "+read.BriefKind+"/"+read.FailKind);
        Directory.Delete(folder,true);

        foreach(string b in bad) Console.WriteLine("CHYBA: "+b);
        return bad.Count==0?0:1;
    }
}
static class PultAlarmCheckEntry { [STAThread] static int Main() { Console.OutputEncoding=System.Text.Encoding.UTF8;return Abyssa.PultAlarmCheckMain(); } }
