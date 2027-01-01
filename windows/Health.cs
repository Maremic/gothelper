using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

// Hlídač zaseknutí a smyček (uživatel 7. 12. 2026: „jj klidně začni“ k návrhu podle claudectl).
// Při 4–6 session najednou je nejdražší ta, o které nevíš: tváří se „pracuje“, ale už dlouho nic nedělá (visí spojení,
// čeká na příkaz, který nikdy neskončí), nebo se točí v kruhu (stejný příkaz pořád dokola selhává a pálí kredity).
// Abyssa to ukáže na svitku (⏳ / 🔁), v pultu jako řádek s Ukázat / Přerušit (Esc) a v kartě „Abyssa radí“.
//  • zaseknutí: session je ve stavu „pracuje“ a ani její soubor u Abyssy (každý krok Clauda ho přepíše), ani přepis rozhovoru
//    (transcript v Linuxu) se nezměnil déle než limit. Když zrovna běží příkaz v terminálu, platí delší limit (testy trvají).
//  • smyčka: počítá konektor (connect.py note_failure, soubor loop-<klíč>.txt) – stejné selhání N× nebo hodně chyb za sebou (bez jediného úspěchu mezi nimi).
//    Claudovi to konektor řekne sám („neopakuj naslepo“), tady to vidíš ty.
// Nastavení %LOCALAPPDATA%\Gothelper\hlidac.txt (čte ho i konektor): řádky „klíč = číslo“, „vypnuto“ hlídač vypne.
// Nic se samo nepřerušuje – jen ukáže; Přerušit je tvoje tlačítko.
partial class Abyssa {
    static readonly string healthPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","hlidac.txt");
    const string HealthDefault=
"# Abyssa – hlídač zaseknutí a smyček (Pult a svitky). Změny platí do pár sekund.\r\n"+
"# Řádek „vypnuto“ (bez # na začátku) hlídač vypne.\r\n"+
"# zaseknuti = po kolika minutách bez jediného kroku Clauda se session ukáže jako „stojí“\r\n"+
"zaseknuti = 10\r\n"+
"# prikaz = totéž, když zrovna běží příkaz v terminálu (testy, build) – ty smějí trvat déle\r\n"+
"prikaz = 20\r\n"+
"# opakovani = kolikrát smí stejný příkaz selhat, než to Abyssa (a Claudovi konektor) ohlásí jako smyčku\r\n"+
"opakovani = 3\r\n"+
"# chyb = kolik jakýchkoli selhání za sebou (bez úspěšného kroku mezi nimi, nejvýš „okno“ minut stará) už je podezřelé\r\n"+
"chyb = 6\r\n"+
"okno = 20\r\n"+
"# agenti = po kolika minutách bez pohybu Abyssa pobídne session, která čeká na agenty nebo úlohy na pozadí (0 = nepobízet)\r\n"+
"agenti = 20\r\n"+
"# nejiste = 1: když příkaz, který něco mění (push, zápis, odeslání), skončí nejasně, Claude hned dostane „ověř stav“ (0 = ne)\r\n"+
"nejiste = 1\r\n"+
"# meni = regulární výraz: další příkazy, které něco mění (bez # na začátku platí), např.:\r\n"+
"# meni = muj-skript\\.sh\r\n";
    sealed class HealthIssue { public string Kind,Short,Text; }   // Kind: stall / loop
    readonly Dictionary<string,HealthIssue> healthIssues=new Dictionary<string,HealthIssue>();
    readonly Dictionary<string,DateTime> transcriptSeen=new Dictionary<string,DateTime>(),transcriptChecked=new Dictionary<string,DateTime>();
    int healthStall=10,healthCommand=20;
    bool healthOff;
    double nextHealth;
    DateTime healthSettingsTime;

    void ReadHealthSettings() {
        try {
            if(!File.Exists(healthPath)) File.WriteAllText(healthPath,HealthDefault,new UTF8Encoding(false));
            var stamp=File.GetLastWriteTimeUtc(healthPath);
            if(stamp==healthSettingsTime) return;
            healthSettingsTime=stamp;
            healthOff=false;healthStall=10;healthCommand=20;
            foreach(string raw in File.ReadAllLines(healthPath)) {
                string line=raw.Split('#')[0].Trim();
                if(line.Equals("vypnuto",StringComparison.OrdinalIgnoreCase)) healthOff=true;
                var p=line.Split('=');int n;
                if(p.Length!=2 || !int.TryParse(p[1].Trim(),out n) || n<1) continue;
                if(p[0].Trim()=="zaseknuti") healthStall=n;
                if(p[0].Trim()=="prikaz") healthCommand=n;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    // Volá ClaudeBridge (každý snímek); přepočet jednou za 5 s.
    void HealthFrame() {
        if(Now<nextHealth) return;
        nextHealth=Now+5;
        ReadHealthSettings();
        healthIssues.Clear();
        if(healthOff) return;
        foreach(var s in sessions.Values) {
            if(s.State!="working") continue;
            if(s.LoopCount>0) {
                string what=s.LoopLabel.Length>0?"„"+s.LoopLabel+"“":"stejný příkaz";
                healthIssues[s.Key]=new HealthIssue { Kind="loop",Short="🔁 točí se v kruhu",
                    Text=s.LoopKind=="stejne"
                        ?"Točí se v kruhu: "+what+" selhalo už "+s.LoopCount+"× stejně"+(s.LoopError.Length>0?" („"+s.LoopError+"“)":"")+". Claude dostal pokyn neopakovat to naslepo."
                        :"Hodně chyb za sebou ("+s.LoopCount+" selhání, naposledy "+what+(s.LoopError.Length>0?": „"+s.LoopError+"“":"")+"). Možná se zamotala."};
                continue;
            }
            DateTime last=s.Changed;
            DateTime written=TranscriptWritten(s);
            if(written>last) last=written;
            double minutes=(DateTime.UtcNow-last).TotalMinutes;
            bool command=s.Activity=="run" || s.Activity=="agent";
            if(minutes<(command?healthCommand:healthStall)) continue;
            // Jen skutečná session, kterou Claude Code sám vede jako běžící (busy). Jinak by se hlásil testovací soubor
            // v mostu (7. 12. 2026: session-fixture.txt bez okna) nebo session přerušená Escem – po Escu nepřijde Stop,
            // svitek dál ukazuje „pracuje“, ale Claude už čeká na tebe.
            if(ClaudeStatus(s)!="busy") continue;
            int m=(int)minutes;
            healthIssues[s.Key]=new HealthIssue { Kind="stall",Short="⏳ stojí "+m+" min",
                Text=command
                    ?"Příkaz "+(s.Activity=="agent"?"(pomocník) ":"")+"běží už "+m+" min a nic dalšího se neděje. Může to být dlouhý test – nebo visí. Mrkni do okna; Přerušit pošle Esc."
                    :"Tváří se, že pracuje, ale "+m+" min neudělala jediný krok. Možná visí spojení nebo čeká na něco, co "+Jmeno(1)+" nevidí. Mrkni do okna; Přerušit pošle Esc." };
        }
    }

    // Kdy se naposledy změnil přepis rozhovoru (\\wsl.localhost\…); kvůli síťové cestě nejvýš jednou za 20 s na session.
    DateTime TranscriptWritten(SessionInfo s) {
        DateTime seen,checkedAt;
        transcriptSeen.TryGetValue(s.Key,out seen);
        if(transcriptChecked.TryGetValue(s.Key,out checkedAt) && (DateTime.UtcNow-checkedAt).TotalSeconds<20) return seen;
        transcriptChecked[s.Key]=DateTime.UtcNow;
        if(s.Transcript.Length==0 || !s.Transcript.StartsWith("/") || s.Distro.Length==0) return seen;
        try {
            string path=@"\\wsl.localhost\"+s.Distro+s.Transcript.Replace('/','\\');
            if(File.Exists(path)) seen=File.GetLastWriteTimeUtc(path);
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {} catch(NotSupportedException) {}
        transcriptSeen[s.Key]=seen;
        return seen;
    }

    // Stav session podle Claude Code: <složka účtu>/sessions/<pid>.json má sessionId a status (busy / idle / waiting / shell).
    // Čte se jen u kandidáta na zaseknutí, nejvýš jednou za 30 s. "" = session mezi běžícími není (skončila, nebo není skutečná).
    readonly Dictionary<string,KeyValuePair<DateTime,string>> claudeStatus=new Dictionary<string,KeyValuePair<DateTime,string>>();
    string ClaudeStatus(SessionInfo s) {
        KeyValuePair<DateTime,string> known;
        if(claudeStatus.TryGetValue(s.Key,out known) && (DateTime.UtcNow-known.Key).TotalSeconds<30) return known.Value;
        string status="";
        if(s.SessionId.Length>0 && s.Distro.Length>0) {
            string account=s.Account.StartsWith("/")?s.Account:"";
            try {
                string dir=account.Length>0?@"\\wsl.localhost\"+s.Distro+account.Replace('/','\\')+@"\sessions":null;
                // Stejná session může mít víc souborů (zavřená a znovu otevřená přes --resume; soubor mrtvého procesu
                // zůstane se starým stavem): platí naposledy zapsaný.
                if(dir!=null && Directory.Exists(dir))
                    foreach(var file in new DirectoryInfo(dir).GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc)) {
                        string text=File.ReadAllText(file.FullName);
                        if(!text.Contains("\"sessionId\":\""+s.SessionId+"\"")) continue;
                        var m=System.Text.RegularExpressions.Regex.Match(text,"\"status\":\"([a-z]+)\"");
                        status=m.Success?m.Groups[1].Value:"busy";   // starší Claude Code bez stavu: radši hlídat
                        break;
                    }
            } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {}
        }
        claudeStatus[s.Key]=new KeyValuePair<DateTime,string>(DateTime.UtcNow,status);
        return status;
    }

    HealthIssue Health(SessionInfo s) { HealthIssue h;return s!=null && healthIssues.TryGetValue(s.Key,out h)?h:null; }

    // Karta „Abyssa radí“ (když nemáš otevřený pult – v pultu je to řádek).
    void GuideHealth(HashSet<string> live) {
        if(PultOpen) return;
        foreach(var pair in healthIssues) {
            SessionInfo s;
            if(!sessions.TryGetValue(pair.Key,out s)) continue;
            var hint=Hint(live,"health-"+pair.Key+"-"+pair.Value.Kind,85,ScrollLabel(s)+": "+pair.Value.Text);
            if(hint==null) continue;
            string key=s.Key;
            if(sessionHosts.ContainsKey(key)) hint.Actions.Add(new KeyValuePair<string,Action>("Ukázat",delegate { FocusSession(key); }));
            hint.Actions.Add(new KeyValuePair<string,Action>("Pult",delegate { ShowPult(); }));
        }
    }

    // Přerušit = Esc do okna session (jako když ho zmáčkneš sám): Claude přestane, session zůstane a čeká na tebe.
    // Stejná cesta jako Ukončit: okno dopředu, najít záložku, a jen když je opravdu vpředu ta správná, poslat klávesu.
    void InterruptSession(string key,bool viaWindow=false) {
        SessionInfo s;IntPtr host;
        if(!sessions.TryGetValue(key,out s) || s.State!="working") { PultSay("Session už nepracuje – není co přerušit.");return; }
        if(!viaWindow && TryInterruptQuiet(key)) return;   // bez okna (PultQuiet.cs)
        if(!sessionHosts.TryGetValue(key,out host) || !IsWindow(host)) { PultSay("Nevím, ve kterém okně session běží – nic jsem nepřerušila.");return; }
        FocusSession(key);
        int tries=0;Action wait=null;
        wait=delegate {
            if(GetForegroundWindow()==host && WrongTab(s,host)==null) {
                Send(KeyEvent(0x1B,0,0),KeyEvent(0x1B,0,2));
                PultSay("Přerušeno (Esc) v „"+ScrollLabel(s)+"“. Session čeká na tebe – napiš jí, co dál.");
                return;
            }
            if(++tries>30) { PultSay("Okno nebo záložku session jsem nenašla – nic jsem nepřerušila.");return; }
            After(400,wait);
        };
        After(300,wait);
    }

    void OpenHealthSettings() {
        ReadHealthSettings();
        try { Process.Start("notepad.exe","\""+healthPath+"\""); } catch(System.ComponentModel.Win32Exception ex) { Say("Notepad nejde otevřít: "+ex.Message); }
    }
}
