using System;
using System.Collections.Generic;

// Kontrola pojistek hlídání (windows/TickSteps.cs) bez oken: stačí přeložit s TickSteps.cs.
//   csc /out:TickCheck.exe /main:TickCheckEntry windows\TickSteps.cs tests\TickCheck.cs && TickCheck.exe
// Hlídá to, kvůli čemu pojistky vznikly: spadlá ozdoba nesmí zastavit spojení s Claudem.
static class TickCheckEntry {
    static int Main() {
        var reported=new List<string>();
        var steps=new TickSteps(delegate(string name,Exception ex) { reported.Add(name); });
        int bridgeRuns=0,mistRuns=0;bool bridgeBroken=true,cleaned=false;

        // Snímek 1: mlha spadne, spojení s Claudem taky – mlha se vypne a uklidí, spojení se odloží.
        steps.Run("mlha",TickSteps.Kind.Optional,0,delegate { mistRuns++;throw new InvalidOperationException("mlha"); },delegate { cleaned=true; });
        steps.Run("spojení",TickSteps.Kind.Essential,0,delegate { bridgeRuns++;if(bridgeBroken) throw new InvalidOperationException("most"); },null);
        Check(cleaned,"spadlá ozdoba má uklidit svá okna");
        Check(steps.IsOff("mlha") && steps.OffList()=="mlha","spadlá ozdoba má zůstat vypnutá a být v přehledu");
        Check(steps.IsPaused("spojení",1),"spadlý důležitý krok má počkat");

        // Snímky během pauzy: mlha se už nespouští, spojení čeká; chyba se nezapisuje znovu.
        for(double t=.033;t<RetryAt();t+=.033) {
            steps.Run("mlha",TickSteps.Kind.Optional,t,delegate { mistRuns++; },null);
            steps.Run("spojení",TickSteps.Kind.Essential,t,delegate { bridgeRuns++; },null);
        }
        Check(mistRuns==1 && bridgeRuns==1,"během pauzy se spadlé kroky nemají spouštět");

        // Po 10 s znovu – pořád chyba: další pauza, ale žádný nový zápis (jeden výpadek = jeden záznam).
        steps.Run("spojení",TickSteps.Kind.Essential,RetryAt(),delegate { bridgeRuns++;throw new InvalidOperationException("most"); },null);
        Check(bridgeRuns==2 && reported.Count==2,"opakovaná chyba téhož výpadku se nemá zapisovat znovu");

        // Další pokus projde: spojení zase běží každý snímek.
        bridgeBroken=false;
        Check(steps.Run("spojení",TickSteps.Kind.Essential,2*RetryAt(),delegate { bridgeRuns++; },null),"spojení se má po pauze vrátit");
        Check(steps.Run("spojení",TickSteps.Kind.Essential,2*RetryAt()+.033,delegate { bridgeRuns++; },null) && bridgeRuns==4,"po návratu běží každý snímek");

        // Nový výpadek po návratu se zapíše znovu.
        steps.Run("spojení",TickSteps.Kind.Essential,30,delegate { throw new InvalidOperationException("most"); },null);
        Check(reported.Count==3,"nový výpadek se má zapsat");

        // Chyba v úklidu nesmí shodit hlídání.
        steps.Run("rámečky",TickSteps.Kind.Optional,31,delegate { throw new InvalidOperationException("rámeček"); },delegate { throw new InvalidOperationException("úklid"); });
        Check(steps.IsOff("rámečky"),"ozdoba se vypne i když úklid selže");

        // „Ukázat kletbu“ dá vypnutým krokům druhou šanci.
        steps.Reset();
        Check(steps.OffList()=="" && steps.Run("mlha",TickSteps.Kind.Optional,32,delegate { mistRuns++; },null),"Reset má ozdoby zapnout");

        Console.WriteLine("TICK-OK");
        return 0;
    }
    static double RetryAt() { return TickSteps.RetrySeconds; }
    static void Check(bool ok,string what) { if(!ok) throw new Exception("TickCheck: "+what); }
}
