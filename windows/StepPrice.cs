using System;
using System.Globalization;

// Cena dalšího kroku session (quest:306): kolik by podle ceníku stál vstup příštího volání modelu.
// Počítá ji konektor ze stavového řádku Claude Code (connect.py step_price) a píše do cena-<klíč>.txt: cena s teplou cache,
// cena po vychladnutí, kdy cache vychladne (unix). Cache = dočasná paměť rozhovoru u Anthropicu; po vychladnutí se celý
// rozhovor ukládá znovu a krok zdraží až 40×. Proto se text mění i u session, která jen stojí. Výchozí je vypnuto, zapíná se v ceny.txt.
partial class Abyssa {
    // Krátký text pro svitek, pult a web; prázdný = cenu neznáme (neznámý model, po kompaktaci, vypnuto).
    static string StepPriceText(SessionInfo s,DateTime utcNow) {
        if(s.StepExpires<=0) return "";
        DateTime cold=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(s.StepExpires);
        return utcNow>=cold?T("další krok {0} (cache vychladla)",Dollars(s.StepCold)):
            T("další krok {0}, po {1} {2}",Dollars(s.StepWarm),cold.ToLocalTime().ToString("HH:mm"),Dollars(s.StepCold));
    }
    static string StepPriceText(SessionInfo s) { return StepPriceText(s,DateTime.UtcNow); }
    static string StepPriceTip() {
        return T("Ceníková cena vstupu pro jedno volání modelu, bez odpovědi. Druhé číslo platí, až rozhovor vypadne z cache a uloží se znovu. Na předplatném se neplatí, ale stejně rychle ubírá z limitu. Nastavení: ceny.txt.");
    }
    static string Dollars(double amount) {
        string number=(amount<0.005?0.01:amount).ToString("0.00",CultureInfo.InvariantCulture);
        return (amount<0.005?"<":"~")+(Language=="cs"?number.Replace('.',',')+" $":"$"+number);
    }
    static void ReadStepPrice(SessionInfo s,string[] lines) {
        double warm,cold;long expires;
        s.StepExpires=0;
        if(lines.Length<3 || !double.TryParse(lines[0].Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out warm) ||
            !double.TryParse(lines[1].Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out cold) || !long.TryParse(lines[2].Trim(),out expires)) return;
        s.StepWarm=warm;s.StepCold=cold;s.StepExpires=expires;
    }
}
