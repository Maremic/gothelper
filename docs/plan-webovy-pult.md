# Webový pult Abyssy pro mobil a domov (plán, 19. 12. 2026, quest:200)

Rozhodnutí 19. 12. 2026: ovládat Abyssu z mobilu (v práci) a z domu, **bez celé vzdálené plochy**.
Rozhodnuto: varianta C – pult jako webová stránka, kterou servíruje pracovní PC; přístup jen přes Tailscale.
Zamítnuto: kopie Abyssy doma s pracovními přístupy (produkce cizí firmy na dalším stroji).
Do hotového webového pultu slouží jako náhrada vzdálená plocha nebo Remote Control Claude Code.

## 1. Kde poběží server: v Abysse (C#), ne v konektoru

Data pultu dnes:

| Co | Kde leží | Kdo to umí číst a měnit |
|---|---|---|
| Session, stav, co Claude dělá | `bridge\session-<key>.txt`, `child-…` (zapisuje connect.py hooky) | Sessions.cs |
| Shrnutí poslední odpovědi | `bridge\brief-<key>.txt` | Sessions.cs → Pult.cs |
| Karty otázek **i povolení nástrojů** | `bridge\ask-<id>.txt` → odpověď `answer-<id>.txt` (stejný formát) | Asks.cs, Pult.cs |
| Psaní do session bez okna | `connect.py send <key>` (schránka zpráv Claude Code), `bang`, přerušit | PultQuiet.cs |
| Questy | `%LOCALAPPDATA%\Gothelper\questy.md` | Quests.cs (a connect.py) |
| Výstup terminálu | tmux panel (vestavěný terminál) | PultTerminal.cs |

**Doporučení: malý HTTP server uvnitř Abyssy** (nový `WebPult.cs`, `System.Net.HttpListener` z .NET Frameworku – žádná nová
závislost, Spustit.cmd jen přidá soubor). Důvody:
- Abyssa je jediný proces, který běží pořád a drží stav pultu (odložené řádky, kdo na co čeká, kterou kartu už viděl).
  connect.py běží jen jako konektor uvnitř jednotlivých session – trvalý server by v něm byl nový démon navíc.
- Logika „co ukázat“ (řazení, opakovaná prosba, hotovo, čeká v terminálu) je v C#. Server v Pythonu by ji musel napsat
  podruhé nad stejnými soubory = duplikát, který se rozejde.
- Akce už existují: odpověď na kartu (Asks.cs), zpráva do session (PultQuiet → `connect.py send`), quest (Quests.cs).
  Web je jen další „obrazovka“ nad nimi.

Co se kvůli tomu upraví (ne duplikuje): z Pult.cs se vytáhne čistá funkce **„stav pultu“** (seznam řádků bez kreslení),
kterou použije WinForms pult i web. Akce se volají stejnými metodami jako tlačítka v pultu.

## 2. Co bude v mobilu

Ano:
- seznam session: projekt, stav (pracuje / ptá se / hotovo / navazuje), čas, poslední řádek `Stav:`,
- shrnutí poslední odpovědi (brief),
- karty `ask` – volby i „Napsat jinak…“,
- karty povolení nástrojů – viz bezpečnost (Povolit jednou / Zamítnout; „Povolit vždy“ ne),
- napsat do session (schránka zpráv, totéž jako tichá odpověď z pultu), Přerušit,
- questy: číst, přidat, odškrtnout,
- (fáze 3) náhled konce terminálu jen ke čtení.

Ne: okna, plocha, snímky obrazovky, přepínání oken, `!příkaz` (bash), velín, Komunikace (Slack/Gmail), Ukončit session.
Případně později, každé zvlášť se souhlasem.

## 3. Zabezpečení

Session mají přístup k produkci, takže webový pult je stejně citlivý jako klávesnice v práci.
- **Nic navenek:** server poslouchá jen na `127.0.0.1` (bez otevřeného portu, bez `netsh urlacl`). Ven ho pustí jen
  **Tailscale Serve** do uživatelovy tailnet – žádný Funnel, žádné přesměrování na routeru. Mobil v práci i doma jde
  stejnou cestou (Tailscale na mobilu), takže firemní LAN se nepoužívá vůbec.
- **Kdo smí:** Tailscale Serve ke každému požadavku přidá ověřenou identitu (`Tailscale-User-Login`). Server pustí jen
  povolené loginy (seznam v nastavení) a požadavky, které přišly přes Serve. Pravidlo v Tailscale ACL: k PC v práci
  smí jen uživatelova zařízení. To nahrazuje vlastní tokeny a párování; jako druhá vrstva volitelný PIN v nastavení.
- **Souhlasy dál přes karty:** zpráva z webu jde do schránky session, kterou Claude Code nebere jako souhlas – push,
  sloučení, produkce se dál schvalují kartou. Karty povolení: z mobilu jen „Povolit jednou“ s druhým klepnutím
  (ukáže přesně příkaz), „Povolit vždy“ jen u PC. Vše nastavitelné.
- **Nastavení** (`webovy-pult.txt` vedle mostu, ⚙ v pultu): `vypnuto / číst / ovládat` (výchozí vypnuto), povolené
  loginy, povolené akce, PIN. **Záznam** každé akce (kdo, kdy, která session, druh – bez textu) do `webovy-pult-log.tsv`.
- Ochrana stránky: POST jen s hlavičkou z vlastní stránky (CSRF), Content-Security-Policy, žádný externí skript.

## 4. Standardy (moderní řešení napoprvé)

| Část | Standard | Co nahrazuje / co odpadá |
|---|---|---|
| Doprava a HTTPS | Tailscale (WireGuard) + **Tailscale Serve** – platný certifikát pro `pc.<tailnet>.ts.net` | VPN, otevřený port, vlastní certifikáty |
| Přihlášení | identita z Tailscale Serve + ACL | vlastní tokeny, párovací kódy, hesla |
| Živé změny | **Server-Sent Events** (`EventSource`, samo se znovu připojí) | dotazování každých pár sekund; WebSocket zbytečný – akce jdou běžným POST |
| Mobil | **PWA** (manifest + service worker): ikona na ploše, celá obrazovka, bez obchodu | nativní aplikace |
| Notifikace (fáze 4) | Web Push (iOS 16.4+ jen u PWA na ploše) – obsah bez textu („session čeká“) | – |
| Server | `HttpListener` (.NET Framework, už v systému) | ASP.NET / Kestrel (Abyssa se kompiluje csc bez NuGetu) |

Pozn.: Web Push potřebuje šifrování (ECDH P-256 + AES-GCM), které .NET Framework 4 neumí bez knihovny. Proto až fáze 4
a s rozhodnutím: knihovna (BouncyCastle), nebo hotová služba (ntfy self-hosted v tailnet).
Ověřit při kroku 1: přesné jméno hlaviček identity a chování Serve na Windows (`tailscale serve --bg 127.0.0.1:<port>`).

## 5. Provoz pracovního PC (uživatel, jednorázově)

- Napájení: uspání a hibernace „nikdy“ (`powercfg`), disk nevypínat; BIOS „AC power recovery = On“ (start po výpadku).
- Windows Update: aktivní hodiny, restarty ručně (Abyssa po restartu běží až po přihlášení).
- Po restartu: přihlásit se přes vzdálenou plochu z domu (RDP jde také přes Tailscale) – auto-login nedoporučuji
  (heslo v registru, PC v kanceláři odemčené po startu). Abyssa po přihlášení spustit sama: dnes to v repu není → zástupce ve složce Po spuštění (součást kroku 0).
- Tailscale na PC (Windows, ne WSL) a na mobilu; ACL jen uživatelova zařízení; klíč PC bez expirace.
- Zamčená obrazovka nevadí: odpovědi jdou schránkou zpráv, ne psaním do okna. Psaní do terminálu (záložní cesta) ze zamčeného PC nepůjde – web to řekne.

## 6. Kroky, pořadí, odhad

| # | Krok | Odhad | Nasadit samostatně |
|---|---|---|---|
| 0 | Provoz PC + Tailscale na PC a mobilu (uživatel, kroky výše) | 1 h | ano |
| 1 | `WebPult.cs`: HttpListener na 127.0.0.1, nastavení + log, kontrola identity; vytažení „stavu pultu“ z Pult.cs; stránka **jen ke čtení** (session, stav, brief, karty, questy), SSE | 1 den | **ano – první užitek** |
| 2 | Akce: odpověď na kartu, povolení jednou (2 klepnutí), zpráva do session, Přerušit, quest přidat/odškrtnout | 1 den | ano |
| 3 | PWA (ikona, celá obrazovka, offline obrazovka „PC nedostupné“), náhled terminálu ke čtení | 0,5 dne | ano |
| 4 | Notifikace Web Push (po rozhodnutí knihovna vs. ntfy) | 1–2 dny | volitelné |
| 5 | Návod `docs/webovy-pult.md`, test (`tests/WebPultCheck.cs`: identita, režimy, CSRF), Doctor hlídá Serve | 0,5 dne | s krokem 2 |

Celkem bez notifikací zhruba **3 dny** práce Clauda + 1 h uživatelových provozních kroků.
Doporučené pořadí: 0 → 1 (vyzkoušet z mobilu v práci i doma) → 2 + 5 → 3 → rozhodnout o 4.

## 7. Chyby z produkce na webu (schváleno a hotovo 20. 12. 2026, větev webovy-pult-prod, quest:200)

Desktopová Abyssa má svitek chyb z produ (ProdWatch.cs, ProdErrors.cs) a Claude je vidí přes `prod_errors`.
Na webu zatím chybí – z mobilu není vidět, že na produ něco padá.

**Zdroj dat – žádná druhá logika:** kniha otisků `prodBook` v paměti Abyssy (ukládá se do `otisky.tsv`). Výběr řádků
dnes dělá `ProdRequest("seznam")` pro konektor; vytáhne se z něj metoda `ProdErrorRows(dni)` a použijí ji
konektor i `WebPultState()`. Označení jde přes `MarkProdError` (stejné jako tlačítka na svitku: zápis do `hlaseni.log`,
kdo = „web (login)“) a navíc řádek do `webovy-pult-log.tsv`.

**Čtení (režim pultu `cist` i `ovladat`):** nová sekce „Produkce“ nahoře, když je na svitku aspoň jedna chyba, jinak sbalená.
- řádek hlídače (běží / bez spojení / klíč zamčený – `ProdStatusLine`),
- chyby ze svitku + označené za 7 dní: popisek (třída v souboru:řádek), místo v kódu, počet celkem, výskyty za
  posledních 10 min, první a poslední výskyt, hlášení (nová / prudce přibývá / vrátila se po opravě), stav a odkaz,
- nová chyba se ukáže sama (server-sent events posílají stav po každé změně); notifikace až s krokem 4.
- Trend: počet za okno a druh hlášení. Graf po dnech kniha neukládá, proto ho zatím nedělám.

**Citlivá data:** na web jde jen to, co je na svitku. Otisk (normalizovaná zpráva) ani celý záznam `<otisk>.txt` se
neposílají – záznam může obsahovat údaje zákazníků. Popisek je bez e-mailů, adres, hodnot v uvozovkách a čísel (`Normalize`).

**Akce (režim `ovladat`):** Na později (jedno klepnutí, vratné), Hlídat znovu, Ignorovat (druhé klepnutí),
Řeší se + nepovinný odkaz (#položka). Opraveno potřebuje revizi opravy (7–40 hex znaků) a druhé klepnutí.
Rozebrat (otevřít záznam, poslat session) z mobilu ne – je to práce u PC.

**Nastavení** v `webovy-pult.txt`: `chyby=vypnuto | cist | oznacovat`, výchozí `cist`. Nesouvisí s řádkem `claude`
v `chyby-prod.txt`: ten říká, co smí Claude, tenhle, co smí web.

**Test** (`tests/WebPultCheck.cs`): výběr řádků neobsahuje otisk ani text záznamu; `chyby=vypnuto` → nic; označení
v režimu `cist` odmítnuto; Ignorovat/Opraveno bez potvrzení odmítnuto; Opraveno bez platné revize odmítnuto.

Odhad 0,5 dne. Nasadit samostatně (nad krokem 2).

## 8. Další přání z mobilu (uživatel 20. 12. 2026) – pořadí podle přínosu, čeká na schválení

Upřesněno kartami 20. 12.: „po jednom“ má fungovat co nejpodobněji pultu na PC; „prompt asistent“ = obojí
(karty návrhů session i pomoc s psaním zadání); koordinátor = workeři v řádcích pod koordinátorem jako na PC.

| # | Co | Proč tímhle pořadím | Odhad |
|---|---|---|---|
| 0 | **Vada: terminál skáče** – karty a session se kreslí podle klíče (`seznam()`), tělo terminálu se přenáší i s pozicí. Hotovo ve větvi `webovy-pult-terminal` (3c167fd), ověřeno v Playwrightu 390×844 | vada, bez ní je terminál na mobilu nepoužitelný | hotovo |
| 1 | **Po jednom jako na PC** (Pult.cs `PultHold`, `PultQueueLine`): nahoře jen jedna čekající věc; zobrazená drží, dokud na ni nezareaguješ (odpověď, Odložit) nebo nezmizí; nové jen do řádku „čeká ještě N: ❗jméno…“ (povolení/otázky ❗, nové tučně), klepnutím přeskočíš a po vyřízení se vrátíš i s rozepsaným textem. Přepínač Po jednom / Vše na mobilu (výchozí Po jednom, uložený v prohlížeči). „Všechny session“ zůstanou sbalené pod tím | největší úleva: dnes dlouhý seznam a scrollování; jen app.js, staví na klíčovaném vykreslení z kroku 0 | 0,5 dne |
| 2 | **Koordinátor a workeři** (PultWorkers.cs): řádky workerů pod koordinátorem, stav, „doběhlo 2/4“, čas poslední změny a „stojí přes N min“ – zároveň splní quest:206 i pro PC | bez toho nejde z mobilu poznat, jestli worker nevisí; data už Abyssa má | 0,5–1 den |
| 3 | **Návrhy session** (`propose_session`): na mobilu už jsou v sekci úkolů (`routes`, `origin`), jen ověřit naživo a doladit (štítek „navrhuje session X“, umístění v režimu Po jednom) | skoro hotové | 1–2 h |
| 4 | **Pomoc s psaním zadání**: u Nového úkolu a u zprávy session tlačítko „Vylepšit“ – Haiku přepíše text na jasné zadání, ukáže návrh, odešle se až po potvrzení. Neexistuje ani na PC → jádro v C# pro oba pulty | nová funkce, nejméně naléhavá; chce rozhodnout model a co smí dostat (citlivá data cizí firmy) | 1 den |
