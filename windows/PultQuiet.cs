using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// Odpověď z pultu bez okna v popředí (uživatel 7. 12. 2026: „to, že musím manuálně okno do popředí, abych mohl odeslat
// příkaz, je frustrující“). Místo psaní do terminálu (okno dopředu, správná záložka, WrongTab) pošle pult text do schránky
// zpráv session – standard Claude Code pro zprávy mezi session (socket, viz connect.py send). Okno zůstane, kde je;
// dojde i session, která čeká na povolení (zpráva počká, až se volba vyřídí).
// Hranice: Claude Code takovou zprávu nebere jako uživatelův souhlas (push, sloučení). Session se proto na souhlas zeptá
// kartou u Abyssy (mcp__gothelper__ask – Povolit / Zamítnout / Napsat jinak…), pokyn k tomu dostává konektor na startu session.
// „!příkaz“ (bash jako „!“ v terminálu) spustí konektor ve složce session a výstup pošle session (connect.py bang);
// pult ho ukáže v náhledu terminálu. Přerušit = zpráva s předností „now“: Claude přestane a vezme ji hned (jako Esc).
// Přes terminál jde dál: příkazy Claude Code „/…“ (schránka je nepouští) a starší Claude Code bez schránky (konektor
// vrátí chybu → pult zkusí terminál jako dřív).
// Vypnutí (jen terminál jako dřív): soubor %LOCALAPPDATA%\Gothelper\pult-bez-okna-off.
partial class Abyssa {
    bool QuietSendOn { get { return !File.Exists(Path.Combine(Path.GetDirectoryName(bridgeDir),"pult-bez-okna-off")); } }

    // true = pult zprávu převzal touto cestou (výsledek ohlásí sám), false = poslat postaru do terminálu.
    bool TrySendQuiet(string key,string text,PultRow row,string sentNote) {
        if(!QuietSendOn || text.StartsWith("/")) return false;
        if(text.StartsWith("!")) return RunBang(key,text.Substring(1).Trim(),row);
        SessionInfo s;
        if(!sessions.TryGetValue(key,out s)) return false;
        string name=PlainName(s);
        string id=Guid.NewGuid().ToString("N").Substring(0,12);
        try { File.WriteAllText(Path.Combine(bridgeDir,"send-"+id+".txt"),key+"\n"+text,new UTF8Encoding(false)); }
        catch(IOException) { return false; } catch(UnauthorizedAccessException) { return false; }
        long stampBefore=s.PromptStamp;
        string state=s.State;
        pultServed[key]=DateTime.Now;
        if(row.Input!=null) row.Input.Clear();
        SentToast("sending",T("Odesílám do „{0}“…",name),SentPreview(text));
        RunConnector("send "+id,delegate(List<string> lines,string error) {
            string answer=lines!=null && lines.Count>0?lines[0]:"error\t"+(error??T("konektor neodpověděl"));
            if(answer=="obnovit") {
                // Uspaná session (SessionClose.cs): konektor si odpověď uložil, `connect.py obnovit` ji předá jako první zprávu.
                // Otevírá se na účtu, na kterém běžela. Start Clauda s dlouhou konverzací trvá, proto čekat až minutu a půl.
                OpenClaude(s.Distro,s.Cwd,name,null,restore:key,account:s.Account);
                ConfirmDelivery(key,stampBefore,sentNote??T("Znovu otevřeno a doručeno do „{0}“",name),text,360);
                return;
            }
            if(answer!="ok" && row.Undelivered!=null) { SentToastEnd();row.Undelivered(answer.Replace("error\t",""));return; }
            if(answer!="ok" && s.Asleep) {   // terminál nemá, zkoušet ho nemá smysl
                if(row.Input!=null && row.Input.Text.Length==0) row.Input.Text=text;
                PultSay(T("Odpověď se nedoručila: {0}",answer.Replace("error\t","")));SentToast("fail",T("⚠ Odpověď se nedoručila"),answer.Replace("error\t",""));
                return;
            }
            if(answer!="ok") {
                // Schránka nejde (starší Claude Code, starý konektor): text vrátit do pole a zkusit to postaru přes terminál.
                if(row.Input!=null && row.Input.Text.Length==0) row.Input.Text=text;
                PultSay(T("Bez okna to nešlo ({0}) – zkouším přes terminál.",answer.Replace("error\t","")));
                SentToastEnd();
                SendToSession(key,text,row,sentNote,viaTerminal:true);
                return;
            }
            if(state=="idle") { ConfirmDelivery(key,stampBefore,sentNote,text);return; }
            string qn=(state=="working"?T("Zařazeno do „{0}“ – vezme to, až dokončí, na čem pracuje",name)
                                       :T("Zařazeno do „{0}“ – vezme to, až se vyřídí otázka v terminálu",name));
            PultSay(qn+".");SentToast("ok","⏳ "+qn,SentPreview(text));
        });
        return true;
    }

    // „!příkaz“ z pultu: spustí ho konektor (uživatel, ne Claude) ve složce session, výstup jde do session i sem.
    bool RunBang(string key,string command,PultRow row) {
        SessionInfo s;
        if(command.Length==0 || !sessions.TryGetValue(key,out s)) return false;
        string name=PlainName(s);
        string id=Guid.NewGuid().ToString("N").Substring(0,12);
        try { File.WriteAllText(Path.Combine(bridgeDir,"bang-"+id+".txt"),key+"\n"+command,new UTF8Encoding(false)); }
        catch(IOException) { return false; } catch(UnauthorizedAccessException) { return false; }
        if(row.Input!=null) row.Input.Clear();
        pultServed[key]=DateTime.Now;
        PultSay(T("Spouštím $ {0} (složka „{1}“)…",command,name));SentToast("sending",T("Spouštím příkaz…"),"$ "+command);
        RunConnector("bang "+id,delegate(List<string> lines,string error) {
            string head=lines!=null && lines.Count>0?lines[0]:"error\t"+(error??T("konektor neodpověděl"));
            if(!head.StartsWith("ok\t")) {
                if(row.Input!=null && row.Input.Text.Length==0) row.Input.Text="!"+command;
                PultSay(T("Příkaz nešel spustit: {0}",head.Replace("error\t","")));SentToast("fail",T("⚠ Příkaz nešel spustit"),head.Replace("error\t",""));
                return;
            }
            string code=head.Substring(3);
            string tail=string.Join("\n",lines.Skip(1));
            PultSay(T("$ {0} → kód {1} · výstup dostala i session „{2}“.",command,code,name));
            SentToast(code=="0"?"ok":"fail",(code=="0"?"✓ ":"⚠ ")+T("$ {0} · kód {1}",command,code),tail.Length>0?tail:T("(bez výstupu)"));
        });
        return true;
    }

    // Přerušit bez okna: zpráva s předností „now“ (Claude přestane uprostřed a vezme ji hned). Nejde-li to, false → Esc do okna.
    bool TryInterruptQuiet(string key) {
        SessionInfo s;
        if(!QuietSendOn || !sessions.TryGetValue(key,out s)) return false;
        string name=PlainName(s);
        string id=Guid.NewGuid().ToString("N").Substring(0,12);
        try { File.WriteAllText(Path.Combine(bridgeDir,"send-"+id+".txt"),key+" now\n"+T("Zastav, co právě děláš, a počkej na můj další pokyn. Odpověz jen krátce, kde jsi skončil."),new UTF8Encoding(false)); }
        catch(IOException) { return false; } catch(UnauthorizedAccessException) { return false; }
        PultSay(T("Přerušuji „{0}“…",name));
        RunConnector("send "+id,delegate(List<string> lines,string error) {
            if(lines!=null && lines.Count>0 && lines[0]=="ok") { PultSay(T("Přerušeno: „{0}“ zastavila a čeká na tebe – napiš jí, co dál.",name));return; }
            PultSay(T("Bez okna přerušit nešlo – posílám Esc do okna."));
            InterruptSession(key,true);
        });
        return true;
    }
}
