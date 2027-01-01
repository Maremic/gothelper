[English](en/web-panel.md) · **Čeština**

# Webový pult Abyssy (mobil, domov)

Pult Abyssy jako webová stránka: kdo na tebe čeká, všechny session, questy – a v režimu „ovladat“ i odpovídání.
Plán a důvody: `docs/plan-webovy-pult.md` (quest:200). Kód: `windows/WebPult.cs` (server, stav), `windows/WebPultAkce.cs`
(akce), stránka `windows/webovy-pult/`, test `tests/WebPultCheck.cs`.

## Jak to funguje
- Abyssa poslouchá jen na `127.0.0.1:47390` – zvenku na ni nikdo nedosáhne.
- Ven ji pustí **Tailscale Serve** jen do tvé soukromé sítě Tailscale: `tailscale serve --bg 127.0.0.1:47390`
  → `https://<počítač>.<tailnet>.ts.net/`. Vypnutí: `tailscale serve --https=443 off`.
- Tailscale ke každému požadavku přidá ověřený login (hlavička `Tailscale-User-Login`); pult pustí jen loginy ze seznamu.
  Žádné heslo ani token.

## Nastavení `%LOCALAPPDATA%\Gothelper\webovy-pult.txt`
Vytvoří se samo, změny platí hned bez restartu.
- `rezim=vypnuto` | `cist` (jen se dívat) | `ovladat` (i odpovídat)
- `port=47390`
- `loginy=jmeno@example.com` – kdo smí (odmítnutá stránka ukáže, jaký login přidat)
- `chyby=cist` (výchozí) | `vypnuto` | `oznacovat` – chyby z produkce na webu; `oznacovat` platí jen s `rezim=ovladat`

## Co jde z mobilu (rezim=ovladat)
- **Odpovědět na kartu** Clauda (volby, „Napsat jinak…“).
- **Povolení nástroje jen jednou**: první klepnutí na Povolit ukáže „Opravdu povolit (jednou)?“, druhé do 5 s povolí.
  Příkaz je vidět nad tlačítky. Vlastní text = nepovolit a napsat Claudovi, co jinak.
- **Napsat session** (i rozbalené v „Všech session“) – stejně jako z pultu bez okna; pracující session to vezme po dokončení kola.
- **Přerušit** pracující session (s potvrzením).
- **Questy** jako svitek na PC: zapsat, odškrtnout ✓, **Otevřít** odkaz (jen https). Připomínaný quest je nahoře
  (⏰, sekce se sama rozbalí) s **Vyřízeno** a **Za 10 min** jako karta připomínky na PC. **Hotové** (posledních 15) s **Vrátit**.
- **📷 Fotka** u polí Napsat session, Nový úkol a Odpovědět: telefon ji zmenší (JPEG, nejvýš 1600 px), uloží se na PC
  do složky snímků (mobil-*.jpg, po 7 dnech se smaže) a do pole se vloží cesta – Claude si obrázek otevře. Jen JPEG/PNG do 6 MB.
- **⚙ Nastavení pultu**: Lidské shrnutí od Haiku (stejný soubor pult-haiku jako zaškrtávátko v pultu na PC).
- **Štítky** jako v pultu: pečeť projektu, účet Clauda, 🔀 stejné soubory mění i jiná session, 📝 nezapsaný kontext (v rozbalené session i složka a tlačítko
  **Ať zapíše kontext**). **Změny a testy** (i přímo na kartě v „Čeká na tebe“): co session změnila v repu a jak dopadl její poslední běh testů (jako okno Změny na PC, diff nejvýš 300 řádků na soubor).
- **Odložit** a **Na později** u řádků „Čeká na tebe“ – stejné jako v pultu (Na později zapíše quest).
- **✓ Hotovo (N)**: hotové session nic nechtějí, proto mají vlastní sbalenou skupinu pod čekajícími a do počtu „čeká“
  se nepočítají. Stejně počítá titulek pultu a nabídka Abyssy na PC.
- **Akce svitku** v rozbalené session – stejný seznam a stejné metody jako svitek na ploše: Ukončit (s potvrzením),
  Uklidit svitek, Nový úkol (/clear), Převzít, Navázat, Předat. Co teď nejde (session pracuje, běží předávka), se neukáže.
  Pozor: u session v okně Windows Terminalu Ukončit / Nový úkol / Navázat ve stejném okně píšou do okna na PC – při
  zamčené obrazovce se to nepovede (hláška to řekne); session ve vestavěném terminálu velínu jdou i tak.
- Klepnutím na session se rozbalí zadání, shrnutí poslední odpovědi a kontext.
- **Nový úkol**: stejné jako pole Nový úkol v pultu – Claude text rozdělí a doporučené se po 8 s samo potvrdí (nová session).
  Karta úkolu je i na mobilu se stejnými volbami (Nová session · Vypustit agenta · Jen zapsat · Zahodit · Předat session…),
  zadání a odpovědi na doplňující otázky jdou upravit; „Zastavit“ zastaví odpočet. Na kartě jako na PC i **priorita**,
  **Složka** (běžící a naposledy použité, „Jiná složka…“ = napsat cestu), **Účet** (odhlášený nejde vybrat, varování,
  když účtu došel limit; účet s rezervou pak nabídne tlačítko **Nová session na …**) a **jako koordinátor**. Pod polem Nový úkol: **jako koordinátor** (se složkou, nebo „podle zadání“),
  **Účet** a přepínač **Průvodce zadáním** (platí i pro PC – je to stejné nastavení).
- **Pomocníci na pozadí** (workeři koordinátora): pro každého koordinátora jeho pomocníci se stavem (pracuje / hotovo /
  stojí N min / chce povolení…), modelem a začátkem závěru. Sekce se sama rozbalí, když se pomocník ptá nebo stojí.
  U koordinátora průběh „doběhlo 2/4“ (počítají se i pomocníci, kteří v řetězu teprve čekají), u pracujícího pomocníka
  „krok před N min“ od 2 minut bez kroku (svitek nebo přepis rozhovoru). Stejně na PC pultu i na kartě koordinátora (quest:206).
  **Terminál** a **Změny** jako u session, **Zastavit** na dvě klepnutí (`claude stop`, worktree s prací zůstane).
- **Claude chce vidět**: **Vyfotit okno** (okno, ve kterém jsi na PC naposledy pracoval) nebo **Celá obrazovka**
  (monitor s myší; pult se na chvilku schová) – snímek se pořídí na PC a předá Claudovi. Výřez jen na PC.
- **Psát do terminálu** (session ve vestavěném terminálu velínu i v okně Windows Terminalu – tam si okno na PC na chvíli vezme klávesnici, při zamčené obrazovce to nejde): klávesy Esc ↑ ↓ Tab ⌫ ⏎ (i volby v dialozích terminálu)
  a pole, jehož text se vloží a odešle Enterem – jako psaní na PC, včetně „!příkaz“.
- **Terminál** u karty i v rozbalené session, obnova po 2 s, jde sbalit; funguje i v režimu „cist“. Co nejblíž živému:
  session ve vestavěném terminálu velínu (tmux) = obrazovka i s barvami; session v okně Windows Terminalu se záložkou vpředu
  = text z okna (jako režim Text v pultu); jinak záloha = výtah z přepisu rozhovoru (posledních 40 zpráv).
- **✉ Komunikace** (když je zapnutá v `komunikace.txt`): stejné zprávy ze Slacku a pošty jako okno Komunikace na PC,
  Otevřít (odkaz v prohlížeči mobilu), Skrýt, Stáhnout teď. V režimu `mode = send` i **Navrhnout** (Claude napíše návrh,
  nic neodešle; co je v poli, vezme jako pokyn) a **Odeslat…** – první klepnutí ukáže, kam a jaký přesný text odejde,
  teprve „Ano, odeslat“ pošle. Rozepsaný návrh z PC je vidět i na mobilu. Výsledek odeslání přijde do hlášek.
  **Nový mail…** (Gmail a IMAP, režim send): schránka, Komu, Kopie, Předmět, text; „Odeslat…“ ukáže celý mail, pošle až
  „Ano, odeslat“. **Mail navržený session** (karta s Odeslat) je na kartě vidět celý a odejde po druhém klepnutí.
- **⚠ Chyby z produkce** (když běží hlídač, `chyby-prod.txt`): stejné chyby jako svitek na PC a k nim označené za 7 dní:
  popisek, místo v kódu, kolikrát, kolikrát za posledních 10 min, kdy poprvé a naposledy, stav. Sekce se sama rozbalí,
  když přibude chyba na svitku. Otisk chyby ani celý záznam se na web neposílají – může v nich být údaj zákazníka
  (Rozebrat jen na PC). S `chyby=oznacovat`: Hlídat, Na později, Řeší se… (odkaz), Opraveno… (revize opravy + potvrzení),
  Ignorovat (potvrzení). Zapisuje se do `hlaseni.log` jako „web (login)“.
  Čísla v nadpisu, např. „(0 čeká · 68 za týden)“: kolik chyb je teď na svitku (k vyřízení) a kolik dalších, už
  označených nebo dříve ohlášených, je za 7 dní pod nimi zašedle. Řádek hlídače pod nadpisem uvádí, kolik různých chyb
  hlídač zná od začátku sledování (zápisník se nemaže, takže číslo jen roste).
- **Postava** v hlavičce = živý obrázek Abyssy z plochy PC (každé 2 s, jen když je stránka otevřená); zešedne, když spojení spadne.

## Pult na ploše mobilu (PWA)

Otevři pult v Chromu na mobilu (`https://<počítač>.<tailnet>.ts.net/`), menu ⋮ → **Přidat na plochu** / **Instalovat aplikaci**.
Pult se pak otevírá z ikony (srpek měsíce) přes celou obrazovku, bez adresního řádku.
Když PC neodpovídá (vypnuté, bez sítě, Abyssa neběží), pult se přesto otevře a nahoře napíše „PC nedostupné“
a z kdy jsou poslední data; každých 10 s to zkouší znovu. V mobilu se ukládá jen kostra stránky (sw.js) – nikdy stav,
terminál ani zprávy. Odebrat: dlouze podržet ikonu → Odinstalovat.

## Co jde jen na PC (schválně)
„Povolit vždy“ (zapisuje pravidla natrvalo), příkazy `!…` a `/…`,
výřez obrazovky (táhne se myší), Ukázat a Odklopit (otevírají okno na PC).

## Bezpečnost a záznam
- Akce chodí jen jako POST s hlavičkou `X-Abyssa-Pult: 1` a JSON; kontroluje se `Sec-Fetch-Site` a `Origin` – cizí stránka
  v prohlížeči nic odeslat nemůže. Nejvýš 30 akcí za minutu.
- `webovy-pult-log.tsv` (vedle nastavení): kdy, kdo, co, ke které session, výsledek – **bez textu zpráv**.

## Když něco nejde
- „Pult se otevírá jen přes Tailscale“ – otevíráš `127.0.0.1` napřímo; použij adresu `…ts.net`.
- „Login … nemá přístup“ – přidej ho do `loginy=`.
- Stránka píše „Spojení s PC přerušeno“ – PC spí, Abyssa neběží nebo Serve je vypnutý (`tailscale serve status`).
