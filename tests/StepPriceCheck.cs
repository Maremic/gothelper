using System;

// Pro tests/cena_kroku_app_check.py: co ukáže svitek a pult podle souboru cena-<klíč>.txt z konektoru (windows/StepPrice.cs).
partial class Abyssa {
    internal static int StepPriceCheck() {
        var s=new SessionInfo();
        var expires=new DateTime(2026,12,30,12,0,0,DateTimeKind.Utc);
        string unix=((long)(expires-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds).ToString();
        if(StepPriceText(s,expires)!="") return 1;                                         // nic nevíme
        ReadStepPrice(s,new[]{"0.030000","1.200000",unix});
        string warm=StepPriceText(s,expires.AddMinutes(-5));
        Console.WriteLine(warm);
        if(warm!="další krok ~0,03 $, po "+expires.ToLocalTime().ToString("HH:mm")+" ~1,20 $") return 2;
        if(StepPriceText(s,expires)!="další krok ~1,20 $ (cache vychladla)") return 3;     // stojící session zdraží sama
        ReadStepPrice(s,new[]{"0.001","0.02",unix});
        if(!StepPriceText(s,expires.AddMinutes(-5)).StartsWith("další krok <0,01 $")) return 4;
        ReadStepPrice(s,new[]{"nesmysl"});
        if(StepPriceText(s,expires)!="") return 5;
        ReadStepPrice(s,new[]{"0.03","1.2",unix});ReadStepPrice(s,new string[0]);
        return StepPriceText(s,expires)==""?0:6;                                            // soubor zmizel: stará cena nezůstane
    }
}
static class StepPriceCheckEntry { [STAThread] static int Main() { return Abyssa.StepPriceCheck(); } }
