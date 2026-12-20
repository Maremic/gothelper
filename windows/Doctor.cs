using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

// Karta zdraví Abyssy (doctor, S1 – Rozhodnutí 8. 12. 2026).
// Co: konektor (connect.py doctor) v Linuxu zkontroluje, jestli Abyssa sedí s Claude Code a s hlavní větví – verze aplikace
// a konektoru, hooky u obou účtů, MCP, most, platnost přihlášení a formát přepisu konverzací. Výsledek zapíše do
// bridge\doctor.txt (1. řádek čas, pak „ok|warn|info<TAB>text“). Tady se z toho stane rada v pultu, jen když něco nesedí.
// Proč: Abyssa stojí i na neoficiálních částech Claude Code; když se po aktualizaci změní, nic nespadne, jen funkce tiše
// oslepnou. Karta to řekne dřív, než si toho všimne uživatel. Sama nic neopravuje – ukáže, co a proč, oprava je na Claudovi.
partial class Abyssa {
    string doctorStamp="";
    List<string> doctorWarnings=new List<string>();
    DateTime doctorRead=DateTime.MinValue;
    bool doctorRunning;

    void GuideDoctor(HashSet<string> live) {
        string path=Path.Combine(bridgeDir,"doctor.txt");
        Func<DateTime> lastWrite=delegate { try { return File.Exists(path)?File.GetLastWriteTime(path):DateTime.MinValue; } catch(IOException) { return DateTime.MinValue; } };
        try {
            var changed=File.Exists(path)?File.GetLastWriteTime(path):DateTime.MinValue;
            if(changed!=doctorRead) {
                doctorRead=changed;
                var lines=changed==DateTime.MinValue?new string[0]:File.ReadAllLines(path,Encoding.UTF8);
                doctorStamp=lines.Length>0?lines[0].Trim():"";
                doctorWarnings=lines.Skip(1).Where(l => l.StartsWith("warn\t")).Select(l => l.Substring(5)).ToList();
            }
        } catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        DoctorWhenIdle(lastWrite());
        if(doctorWarnings.Count==0) return;
        // Klíč nese čas kontroly: zavřená karta se vrátí až po nové kontrole, která zase něco najde.
        var hint=Hint(live,"doctor-"+doctorStamp,70,"Kontrola Abyssy našla "+doctorWarnings.Count+"× nesoulad:\n"+
            string.Join("\n",doctorWarnings.Take(3).Select(w => "• "+DoctorShort(w)))+(doctorWarnings.Count>3?"\n• a další "+(doctorWarnings.Count-3)+" v Podrobnostech":""));
        if(hint==null) return;
        hint.Actions.Add(new KeyValuePair<string,Action>("Podrobnosti",delegate {
            try { Process.Start("notepad.exe","\""+path+"\""); } catch(System.ComponentModel.Win32Exception) {}
        }));
        hint.Actions.Add(new KeyValuePair<string,Action>(doctorRunning?"Kontroluji…":"Zkontrolovat znovu",delegate {
            if(doctorRunning) return;
            doctorRunning=true;
            RunConnector("doctor",delegate(List<string> lines,string error) { doctorRunning=false; });
        }));
    }

    // Krátké znění pro kartu: z „aplikace: 100574e (větev, datum) – nainstalováno z…“ zůstane „aplikace – nainstalováno z…“.
    // Otisk commitu, větev a čas kontroly jsou celé v doctor.txt pod tlačítkem Podrobnosti.
    static string DoctorShort(string warning) {
        return System.Text.RegularExpressions.Regex.Replace(warning,@"^([^:]+): [0-9a-f]{7} \([^)]*\)","$1");
    }

    // ---- Samočinná kontrola při nečinnosti (rozhodnutí 9. 12. 2026) ----
    // Co: když uživatel delší dobu nesáhne na myš ani klávesnici a poslední kontrola je dost stará, Abyssa pustí doctora sama
    // na pozadí. Výsledek jde do stejného doctor.txt; karta v pultu vyskočí jen tehdy, když kontrola něco najde.
    // Proč: kontrola při startu session běží jen jednou na verzi Claude Code. Rozbitý hook, prošlé přihlášení nebo Abyssa
    // pozadu za main se tak dřív ukázaly až náhodou. Během nečinnosti nikoho nezdrží (zavolá `claude --help` a podobně).
    // Nastavení: %LOCALAPPDATA%\Gothelper\kontrola.txt, řádky „necinnost_min = 20“ (jak dlouho nečinný), „nejdriv_po_h = 6“
    // (kolik hodin od poslední kontroly nejdřív) a „samo = ne“ = vypnuto. Výchozí hodnoty = ty v ukázce.
    double doctorIdleSettingRead=-1;bool doctorIdleOn=true;int doctorIdleMinutes=20;double doctorIdleHours=6;
    void DoctorWhenIdle(DateTime lastCheck) {
        if(Now-doctorIdleSettingRead>60 || doctorIdleSettingRead<0) {
            doctorIdleSettingRead=Now;doctorIdleOn=true;doctorIdleMinutes=20;doctorIdleHours=6;
            try {
                string path=Path.Combine(ToolboxHome,"kontrola.txt");
                if(File.Exists(path))
                    foreach(string raw in File.ReadAllLines(path,Encoding.UTF8)) {
                        var kv=raw.Split(new[] {'='},2);
                        if(kv.Length!=2) continue;
                        string key=kv[0].Trim(),value=kv[1].Trim();
                        int minutes;double hours;
                        if(key=="samo") doctorIdleOn=value!="ne";
                        else if(key=="necinnost_min" && int.TryParse(value,out minutes) && minutes>0) doctorIdleMinutes=minutes;
                        else if(key=="nejdriv_po_h" && double.TryParse(value.Replace(',','.'),System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture,out hours) && hours>0) doctorIdleHours=hours;
                    }
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
        if(!doctorIdleOn || doctorRunning) return;
        if(IdleSeconds()<doctorIdleMinutes*60) return;
        if(lastCheck!=DateTime.MinValue && (DateTime.Now-lastCheck).TotalHours<doctorIdleHours) return;
        // Neúspěšný pokus (WSL nespuštěné, konektor chybí) doctor.txt nezapíše – další pokus až za hodinu, ne každé 3 s.
        if(Now<doctorIdleRetry) return;
        doctorIdleRetry=Now+3600;
        doctorRunning=true;
        RunConnector("doctor",delegate(List<string> lines,string error) { doctorRunning=false; });
    }
    double doctorIdleRetry;
}
