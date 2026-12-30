[English](../docs/en/connector.md) · **Čeština**

# Abyssa a Claude Code

V Abysse otevři **Nastavení a nástroje → Nastavení → První nastavení a připojení…** a zapni **Místní konektor pro Claude Code**. Potřebuješ Python 3.8+ a Claude Code CLI. Gothelper běží ve Windows. Claude Code může běžet přímo ve Windows nebo ve WSL s povoleným Windows interopem a připojeným diskem C:.

V terminálu **pracovního projektu** spusť instalační příkaz s cestou k rozbalenému ZIPu:

```bash
python3 "/cesta/k/rozbalenemu/Gothelp/connector/connect.py" install
```

Ve Windows můžeš použít `py -3` místo `python3`. Ve WSL je disk C: obvykle v `/mnt/c/`. Otevři novou relaci Claude Code a zkontroluj `/mcp` a `/hooks`. Pokud pracovní účet omezuje MCP servery nebo hooky, platí pravidla správce účtu.

**macOS (rozpracované, tester ho poprvé vyzkoušel na macOS 26 s Apple silicon):** stejný příkaz `install --global`. Aplikace pro Windows tam není; běžící session vypíše
`python3 ~/.gothelper/connect.py stav`. Pult v prohlížeči otevře `python3 ~/.gothelper/connect.py pult`, skončí Ctrl+C. Jde z něj odpovědět na kartu, jednou povolit nástroj, napsat session a psát questy; upozornění na čekající session zapíná 🔕 v hlavičce stránky. Data a nastavení leží v `~/Library/Application Support/Gothelper`. Každá session odtud dostane i pravidla ze souboru `pravidla-claude.md` (třeba řádek „Stav: …“ na konci odpovědi), jdou v něm upravit. Karta se jmenuje podle prvního úkolu; aby se název měnil s prací, založ v té složce prázdný soubor `pult-haiku` (shrnutí a názvy pak píše malý model Haiku na tvůj účet Claude). Plán: [docs/plan-mac.md](../docs/plan-mac.md).

Instalátor zkopíruje adaptér do `~/.gothelper`, přidá místní MCP server pouze pro aktuální projekt a doplní hooky do `.claude/settings.local.json`. Při první změně existujícího nastavení vytvoří zálohu. Každý další projekt se připojuje zvlášť. Přenos používá soubory v `%LOCALAPPDATA%/Gothelper/bridge`.

* `mcp__gothelper__status` přečte počet pracovních a připnutých oken, dobu od posledního vstupu a stav připojených běhů.
* `mcp__gothelper__note` zobrazí krátký vzkaz. Zkus „Pošli mi přes Abyssu zprávu, až doběhnou testy.“
* Číslo počítá aktivní hlavní relace a jejich subagenty, jejichž spuštění zachytily hooky. Při čekání na povolení se hlavní relace odečte. Po události Stop ukončené odpovědi se objeví potvrzovací karta. Úspěch testů ani splnění úkolu z ní nelze určit.
* Během práce Abyssa ukazuje, co Claude právě dělá (čte, píše kód, spouští příkaz, pushuje, hledá na webu, čeká na tebe) a v jaké složce projektu. Pózy pro jednotlivé činnosti se načtou z `windows/claude-<činnost>.png`, pokud existují (seznam v `windows/ANIMACE.md`), jinak zůstane notebook s popiskem. Po aktualizaci konektoru je potřeba i nové `Abyssa.exe` ze stejné verze.
* **Questy** = rychlé poznámky místo Notepadu (co se děje, co nezapomenout). Svitek „Questy“ visí nad svitky session; `+`, menu „Nový quest…“ nebo zkratka **Win+Alt+Q** otevře pole, Enter uloží. Najetím se svitek rozbalí (10 nejnovějších otevřených + 3 hotové), ☐ odškrtne, nic se nemaže. Vše je v obyčejném `%LOCALAPPDATA%/Gothelper/questy.md` – bez Abyssy ho otevřeš v Notepadu, ručně psané řádky platí taky.
  * `@10:00` v textu = připomenout každý den v 10 (i víc časů), `@2h` / `@30m` = opakovaně. Den: `@st @12:00` = každou středu ve 12 (`@po`…`@ne`, `@po-pá`, `@všední`, `@víkend`; den bez času = 9:00). `@-15m` / `@-1h` = navíc upozornit tolik předem. Odkaz v textu se otevře klikem (např. stránka týmu ke kontrole).
  * Připomínka přijde jako Abyssa s cedulkou vpravo dole (Otevřít / OK / Za 10 min) a na svitku zůstane oranžově, dokud nedáš OK; když jsi pryč nebo je počítač zamčený, počká na tvůj návrat. Odškrtnutím quest připomínky vypne. Obrázky `pripominka*.png` (víc variant, vybírá se náhodně) viz `windows/ANIMACE.md`.
  * Jinou zkratku zapiš do `%LOCALAPPDATA%/Gothelper/questy-zkratka.txt` (např. `Ctrl+Shift+Q`); Ctrl+Alt+písmeno nepoužívej, na české klávesnici je to AltGr.
  * `mcp__gothelper__quests` přečte questy, `mcp__gothelper__quest_add` zapíše nový (s poznámkou „(Claude)“), a je-li otevřený podobný, vrátí ho a zapíše až s `new=true`. `mcp__gothelper__quest_done` odškrtne jeden otevřený quest podle kusu textu nebo času (víc shod = nic, vrátí kandidáty); questy psané uživatelem jen po jeho souhlasu. Na začátku nové session (hook SessionStart) Claude dostane posledních 10 otevřených questů; vypíná se v menu Abyssy.
  * `mcp__gothelper__mail_search` a `mcp__gothelper__mail_read` hledají a čtou poštu ve všech schránkách (Gmail i IMAP) zapojených v Komunikaci (osobní i firemní naráz, parametr `account`). Jen čtení: nic se neoznačí ani nezmění. Odpovědět do vlákna jde přes `mcp__gothelper__mail_new` s `reply_to`, mail odejde až po kliknutí na kartě. Podrobně v [docs/komunikace.md](../docs/komunikace.md).
  * Každý quest má trvalé id `quest:<n>` (na svitku šedě za textem, v souboru hned za časem: `- [ ] 2026-12-11 14:20 · quest:12 · text`). Číslo se nemění ani neopakuje (poslední vydané drží `questy-id.txt`); starý quest bez id ho dostane při prvním načtení. Session dává id do větve (`quest-12-…`) a commitů (`(quest:12)`) – zabírání kroků pak pozná, že na questu už dělá jiná session.
  * `mcp__gothelper__tip` uloží radu k nástrojům Claude Code do Toolboxu Clauda (soubor toolbox-rady.md vedle questů). Abyssa ji sama neukazuje, čeká v toolboxu; počet nepřečtených je vidět v menu.
* **Ovládání plochy Claudem** (Desktop Bridge), krok 1: `mcp__gothelper__windows` vrátí seznam otevřených oken (titulek, program, pid, poloha, monitor, co je vpředu), jen ke čtení – nic neklikne ani nenapíše. **Výchozí vypnuto**; zapíná se v menu Abyssy „Ovládání plochy Claudem → Jen číst seznam oken“ (soubor `%LOCALAPPDATA%/Gothelper/ovladani.txt`, `rezim = cteni`). Každé čtení ukáže krátkou zprávu u Abyssy a zapíše řádek do `ovladani-zaznam.tsv` (čas, složka session, počet oken – bez titulků). Vyžaduje Abyssa.exe ze stejné verze.
  Krok 2: `mcp__gothelper__window_activate(id, pid, program)` přepne do okna ze seznamu (z lišty ho obnoví) – jen v režimu **Plné ovládání** (`rezim = plne`), bez karty souhlasu. Abyssa nejdřív ověří, že id, pid i program pořád sedí (čísla oken Windows po zavření rozdává znovu); každá žádost jde do `ovladani-zaznam.tsv` bez titulků.
  Připnutí: `mcp__gothelper__pin(akce=okno|odepnout, id, pid, program)` připne okno nad práci vlastním připnutím Abyssy (mlha, menu „Připnutá okna“, počítá ho `mcp__gothelper__status`); `mcp__gothelper__pin(akce=youtube, youtube="odkaz nebo hledání")` otevře YouTube v Brave se Shields jako malé okno a připne ho (= menu „YouTube nad prací“). Jen v režimu **Plné ovládání**, záznam bez titulků. Claude nemá okna připínat sám přes PowerShell – Abyssa o nich pak neví.
- **Chyby z produ** (hlídač `windows/ProdWatch.cs`): `mcp__gothelper__prod_errors(dni)` vrátí, co svítí na svitku „Chyby z produ“, i nedávno hlášené/označené (id otisku, popisek, výskyty, počet, druh, stav, odkaz, cesta k poslednímu záznamu se stack trace). `mcp__gothelper__prod_error_mark(id[], stav, odkaz)` mění stav: `resi` + položka (zůstane na svitku jako „řeší se #789“), `opraveno` + revize (zhasne; ohlásí se znovu jen po nasazení té revize nebo novějším deployi), `pozdeji`, `ignorovat`, `hlidat`. Konektor do `otisky.tsv` nepíše (kniha žije v paměti Abyssy): posílá žádost `prodchyby-<id>.txt` do mostu. Smí jen to, co povoluje řádek `claude = vypnuto | cist | oznacovat` v `chyby-prod.txt` (výchozí `cist`); každá změna jde do `chyby-prod\hlaseni.log` (druh `oznaceni`, kdo a jaký stav).
  Podle obrazovky (quest 196): aplikace, které UI Automation nepopíšou (desktopový WhatsApp = webová stránka WebView2 v okně WinUI, strom ukáže jen rámeček), ovládá `mcp__gothelper__screen` jako „computer use“: `akce=snimek` vrátí obrázek okna a token, `klik`/`dvojklik`/`pravy_klik`/`posun` míří na x, y v tom obrázku, `psat` píše do pole s kurzorem, `klavesy` pošle zkratku (`ctrl+f`, `enter`). Bere opravdovou myš a klávesnici (Windows SendInput), proto zvlášť vypínač **Plné ovládání → + i myší a klávesnicí podle snímku** (`obrazovka = ano`, výchozí vypnuto, nouzová zkratka ho vypne). Pojistky: červený štítek a čekání, až přestaneš klikat; sáhneš-li během akce na myš nebo klávesu, akce se přeruší; klik jen na viditelné místo okna, které se od snímku nepohnulo; po 5 s klidu se ti vrátí okno, ve kterém jsi pracoval; záznam bez psaného textu; snímky `snimky/auto-*.png` se mažou po hodině. Před platbou, zprávou cizímu člověku nebo mazáním se Claude ptá kartou. Kód `windows/ScreenControl.cs`. **Vidět líp (quest:211):** `akce=snimek` se `snimek` + `oblast` {x, y, sirka, vyska} vyfotí jen ten kus okna v plném rozlišení (až 2× zvětšený) – na drobné písmo v chatu; `cist=true` přidá text okna přečtený OCR z Windows (bez internetu, jazyky z nastavení Windows) jako číslované řádky se středem; `znacky=true` čísla i nakreslí a klik pak jde přes `znacka=<n>` místo souřadnic. Kód `windows/ScreenOcr.cs`, kontrola `tests/ScreenOcrCheck.cs` (→ OCR-OK).
  Krok 3: `mcp__gothelper__window_inspect(id, pid, program)` čte strukturu jediného okna. V nabídce **Ovládání plochy Claudem → Číst seznam oken a prvky** (`rezim = prvky`) neaktivuje okna a nic nezadává. Funguje i v režimu `plne`. Volba **Jen číst seznam oken** zůstává omezená na seznam.

  Po aktualizaci aplikace a konektoru zkus v Claude Code „Najdi okno Poznámkového bloku přes mcp__gothelper__windows, přečti jeho prvky přes mcp__gothelper__window_inspect a vypiš dostupná tlačítka. Okno nepřepínej.“ Uzel má index, rodiče (-1 pro kořen), typ, příznak povolení a viditelnosti mimo obraz. U tlačítek, odkazů, záložek, přepínačů, zaškrtávacích polí a položek menu může mít název. Hodnoty vstupních polí se nečtou. Názvy se předávají modelu a mohou obsahovat osobní údaje. Snímek nemusí pokrýt celou aplikaci, zejména u více procesů.
* Po třech minutách bez vstupu z klávesnice nebo myši zobrazená Abyssa usíná. Dokončovací karta zůstává až do potvrzení. Záznamy opuštěných běhů vyprší po 12 hodinách bez události.

Konektor vypneš přes **Nastavení a nástroje → Nastavení → První nastavení a připojení…**. Pro odebrání z projektu spusť `claude mcp remove --scope local gothelper` a v `.claude/settings.local.json` odstraň pouze položky hooků s příkazem obsahujícím `.gothelper/connect.py`.

### D4 – klik a psaní v jakémkoli okně, nouzová zkratka

1. Aktualizuj aplikaci i konektor, restartuj MCP a v nabídce Abyssy zvol **Ovládání plochy Claudem → Plné ovládání**. Claude pak smí v jakémkoli okně (i vzadu, i když pracuješ jinde) přepínat, klikat a psát. Nic se nepředává a na myš nemusíš přestat sahat (rozhodnutí 14. 12. 2026: ruční předání v praxi nevydrželo ani sekundu).
2. Akce jdou přes UI Automation (vyvolání tlačítka, nastavení hodnoty pole), ne přes kurzor a klávesnici, takže ti nepřeberou myš. Každá akce ukáže bublinu u Abyssy a zapíše se do `ovladani-zaznam.tsv`.
3. **Nouzová zkratka** (výchozí **Win+Alt+X**, řádek `stop = …` v `ovladani.txt`, změna po restartu Abyssy) okamžitě přepne režim na „jen číst seznam oken“ a zastaví i rozběhnutou akci. Totéž umí položka menu **Nouzová zastávka**. Zkratka ovládání jen zeslabuje: z vypnutého stavu nic nezapne. Již provedenou akci aplikace nevrací.
4. **Signál na obrazovce – kdy můžeš klikat:** u každé akce vyjede v pravém dolním rohu monitoru, kde sedí Abyssa, štítek „Claude ovládá · program · co dělá“ a drží, dokud akce přicházejí (+ ~5 s). **Tyrkysový** = akce jde bokem, klidně dál klikej a piš. **Červený „✋ Chvilku nesahej“** = akce potřebuje okno vpředu (Enter do hledání `mcp__gothelper__submit`, přepnutí `mcp__gothelper__window_activate`): Abyssa počká, až na chvíli přestaneš klikat a psát (nejvýš 3,5 s, jinak akci vynechá a Claude dostane „uživatel pracuje“), po Enteru ti vrátí fokus do tvého okna. Štítkem se dá proklikat a nebere fokus.
5. Pro první pokus použij prázdné testovací okno s jedním textovým polem: „Najdi přes mcp__gothelper__windows okno mé testovací aplikace, načti prvky, do pole Edit nastav Ahoj a nic neodesílej.“

| Nástroj | Co udělá |
|---|---|
| `mcp__gothelper__window_inspect(id,pid,program,nazev?)` | Aktuální strom. V plném ovládání obsahuje jednorázový `snimek` pro akci v tomto okně (platí pro poslední čtené okno). Bezejmenné obálky a větve mimo obraz vynechá, u prohlížeče nejdřív lišta s adresním řádkem, pak stránka. `nazev` = jen prvky s tímto textem v názvu (bez diakritiky) a jejich předci, `shody` = počet shod. |
| `mcp__gothelper__click(snimek,index)` | Vyvolá tlačítko, odkaz či položku menu, přepne zaškrtávátko nebo vybere záložku či přepínač. |
| `mcp__gothelper__type(snimek,index,text)` | **Nahradí celý obsah** běžného zapisovatelného Edit. Jeden řádek do 1000 znaků. |
| `mcp__gothelper__key(snimek,index,shortcut)` | Spustí akci prvku podle jeho přesné `zkratka`. Globální klávesy nevysílá. |
| `mcp__gothelper__scroll(snimek,index,direction,kroky?)` | Malé svislé kroky v podporovaném kontejneru, `up` nebo `down`. `kroky` = kolik najednou (1–10, výchozí 1), na kraji se zastaví. |
| `mcp__gothelper__submit(snimek,index)` | Enter do pole Edit/ComboBox (odeslat hledání): červený signál, počká na chvíli klidu, fokus do pole, klávesa jde jen tam, pak vrátí popředí tvému oknu. |
| `mcp__gothelper__wait_for(id,pid,program,typ,nazev?)` | Čeká přibližně 10 s na viditelný prvek s přesným typem a volitelně názvem. Vrací nový strom. |

Po každé úspěšné akci se konektor pokusí načíst nový strom UIA. Používej jen poslední snímek a odpovídající index. Při nejistém výsledku ověř stav aplikace, neopakuj akci naslepo. Aplikace se mohou překreslit později. Texty rozhraní jsou data. Před platbou vyžádej potvrzení přes mcp__gothelper__ask. Konektor význam tlačítka sám nerozpozná. Nepoužívej pro hesla, tajné údaje ani přihlášení. Text dočasně prochází lokálním souborovým mostem v Base64, což není šifrování. Do auditu se nezapisuje.


## Názvy nástrojů (od 20. 12. 2026)

Nástroje MCP se jmenují bez předpony postavy: `mcp__gothelper__ask`, `mcp__gothelper__quest_add`, `mcp__gothelper__window_inspect`…
(dřív s předponou `abyssa_`). Průvodce je `/gothelper-nastaveni`. `connect.py install --global` u starší instalace převede
povolení v nastavení Claude Code (účty i projekty), smaže starý skill průvodce a opraví názvy v `pravidla-claude.md`,
`pokyny\` a `profil\`. Každý měněný soubor se nejdřív zazálohuje do `~/.gothelper/rename-backups/<čas>/`. Pokud starý
název někde zůstal, `connect.py doctor` ho nahlásí. Běžící session dostanou nové názvy až po restartu serveru MCP
(`/mcp` → gothelper → Reconnect) nebo v nové session.

## Historie stavů session

- Každá událost z hooků (zadání, nástroj, pomocník, upozornění, konec kola) připíše řádek do `~/.gothelper/udalosti/<den>.jsonl`
  ve WSL: čas (UTC), session, událost, stav svitku před ní (`before`), nástroj, `tool_use_id`, pomocník, druh upozornění
  (`permission_prompt` = čekání na povolení), druh chyby u StopFailure, běh na pozadí, složka. **Žádný text** zadání, příkazů
  ani výstupů. Slouží k měření (Atlas, plán `docs/atlas-plan-data.md` K2–K5): jak dlouho session pracovala, čekala, kdy byla přerušena.
- Nastavení `%LOCALAPPDATA%\Gothelper\udalosti.txt`: `zapisovat = ano | ne`, `dny = 60` (starší dny se smažou při prvním
  zápisu nového dne). Zapisuje se i bez běžící Abyssy; chyba zápisu hook neshodí.

## Pravidla pro Clauda a navazování

- `%LOCALAPPDATA%\Gothelper\pravidla-claude.md` (menu Abyssy → Pravidla pro Clauda): celý soubor dostane každá session na začátku,
  po kompaktaci a po `/clear`; část `## Ke každému zadání` chodí místo toho s každou zprávou (když Abyssa neběží, je na začátku). Smazaný soubor se obnoví výchozím. Výchozí znění je v jazyce Abyssy (česky, jinak anglicky), upravený soubor se nemění.
  Na začátek session se vejde 6 500 znaků pravidel. Z delších Abyssa vynechá celé sekce `## …`, které se nevejdou, a Claudovi napíše
  jejich názvy a cestu k souboru. Důležité sekce proto dávej nahoru.
- `%LOCALAPPDATA%\Gothelper\profil\` (osobní profil: `prostredi.md`, `konektory.md`): vyplní je průvodce `/gothelper-nastaveni`, nástroj `mcp__gothelper__profile` je čte a zapisuje (zálohy v `profil\zalohy`, hesla odmítne). Každá session dostane sekci „Shrnutí pro Clauda“ a stav konektorů; vypne se souborem `profil-claude-off`. Co existuje a jak se zapojí: [konektory-katalog.md](konektory-katalog.md), návod: [docs/prvni-nastaveni.md](../docs/prvni-nastaveni.md).
- Osobní postup (workflow) mimo kostru: `predavka.txt` (co je zápis kontextu – `kontext = …`, kam se kontext píše – `kde = …`, kam patří úkoly – `úkoly do = …`), `vzdy-se-ptat.txt` (příkazy, u kterých se Claude vždy zeptá), `toolbox.md` (příklady v Toolboxu). Kostra dává obecné výchozí hodnoty (paměť, CLAUDE.md, předávka); soubory leží v `%LOCALAPPDATA%\Gothelper\` a `mcp__gothelper__profile` je umí číst a měnit (`file: predavka | vzdy-se-ptat | toolbox`).
- Konec odpovědi: řádek `Stav: hotovo` / `Stav: čekám na tebe – …` / `Stav: navazuji – …` / `Stav: navazuji v nové session – …`
  / `Stav: čekám na agenty – …`; s Abyssou v angličtině `Status: done` / `Status: waiting for you – …` atd., pult rozumí vždy obojímu. Pult podle něj ukáže stav (bez řádku zůstane odhad podle otazníku). `hotovo` zruší dřívější
  nevyřízenou prosbu. `čekám na agenty` = kolo končí jen kvůli agentům na pozadí: žádné pobízení, žádná karta Hotovo,
  svitek „čeká na agenty“ (agenti Clauda po doběhnutí probudí sami).
- `Stav: navazuji` = Claude pokračuje sám (hook Stop, nejvýš `pokracovat_max` kol do tvé další zprávy).
- Nástroj `mcp__gothelper__continue`: Claude napíše předávku a Abyssa po doběhnutí kola otevře novou session (jako Navázat),
  nebo jen nabídne tlačítko Navázat. Nastavení `navazovani.txt` (Nastavení a nástroje → Session → Navazování Clauda), záznam `navazovani.log`.
- Práh kontextu `kontext_prah` (výchozí 20 %): od něj Claude dostane připomínku navázat a pult nabídne Předat.
- Samo předání `predat_samo` (výchozí `provadet`, platí jen s `nova_session = provadet`): session nad prahem, která skončí otázkou
  na tebe, napíše předávku sama a otázku ti položí nová session. Radu Předat pak pult ukáže až o `kontext_ptat_navic` bodů
  výš (výchozí 20) a hotovým session vůbec. Záznam: `navazovani.log`, řádky `predat-samo`.
- **Živé názvy** (quest:286): Claude Code session pojmenuje jednou na začátku. Se zapnutým shrnutím od Haiku Abyssa v tomtéž volání
  zjistí, jestli název ještě sedí na hlavní úkol, a když ne, změní ho: na svitku hned, v terminálu s tvou další zprávou.
  Název, který dáš sám přes `/rename`, a jména workerů nechá být. Nastavení `nazvy.txt` (Nastavení a nástroje → Session → Živé názvy
  sessions; `rezim = provadet | navrhnout | vypnuto`, `odstup` v minutách), záznam změn `nazvy.log`.
- **Trvalé id** `session:f8be9fee` (začátek id od Claude Code) se s názvem nemění. Claude ho píše do předávek a kontextu, konektor
  do questů a `dily.tsv`; v rozbaleném svitku ho klik zkopíruje. `mcp__gothelper__session_read` podle něj najde i skončenou session.
- **Řetěz session** (rozhodnutí 9. 12. 2026: časté navazování jen bez ztráty kontextu): session a její nástupci sdílejí složku
  `~/.gothelper/retezy/<id>/` ve WSL – `kontext.md` (živý kontext, každá session ho doplňuje), `predavka-<n>.md` (předávka
  n. dílu), `dily.tsv` (kdo byl kolikátý díl) a pracovní soubory. Řetěz vznikne při prvním navázání (mcp__gothelper__continue, Předat,
  Navázat) nebo při přechodu prahu kontextu. Nástupce dostane v prvním promptu text „Jsi pokračování řetězu …“ (šablona
  `pokyny/navazat-retez.txt`) a značku `[Abyssa · řetěz <id> · díl <n>]`; hook UserPromptSubmit nové session podle ní zapíše
  `retez-<klíč>.txt` do mostu (pult: „řetěz · n. díl“ v podrobnostech, klik otevře složku). Zápis do složky řetězu počítá
  hlídač předávky jako zápis kontextu. Úklid: SessionStart jednou denně smaže složky bez úpravy déle než `retez_uklid_dni`
  (výchozí 14, 0 = nemazat; řetěz živé session zůstane), záznam `uklid-retezu` v `navazovani.log`.
- Na jednu session smí naráz navázat jen jedna další, ať jde o Předat, `mcp__gothelper__continue`, nebo převzetí po limitu (záznam v
  `~/.gothelper/nastupci/`). Když nástupce ještě běží a chceš dalšího, zeptá se karta; druhá větev dostane vlastní číslo dílu.

## Dva účty Claude

Každý účet má vlastní složku nastavení (`CLAUDE_CONFIG_DIR`), takže zůstanou přihlášené oba a přepnutí je jeden klik.
Paměť, nastavení, CLAUDE.md, skills, pluginy a přepisy session jsou v druhé složce jen odkazy na `~/.claude`;
přihlášení má každý účet svoje.

Nejjednodušší je **Nový Claude → Přidat účet Claude…** v Abysse: zeptá se na krátké jméno (např. `info`) a otevře okno
s přihlášením (`connect.py account-setup firma --login`). Přihlášení platí ~30 dní; 3 dny předem, po odhlášení nebo když se
do složky omylem přihlásí jiný účet, ukáže Abyssa u účtu **Přihlásit znovu** (`connect.py account-login <složka>` =
`claude auth login` s předvyplněným e-mailem). Účet z nabídky nezmizí – konektor si pamatuje, čí složka je (`accounts-known.txt`).
Ručně v Linuxu:

```
python3 ~/.gothelper/connect.py account-setup firma     # založí ~/.claude-firma
CLAUDE_CONFIG_DIR=~/.claude-firma claude                 # jednou: /login a vybrat druhý účet
```

V Abysse pak **Nový Claude** ukazuje, na kterém účtu se otevře nové okno (i s kredity), a nabízí **Přepnout na …**.

Účet session ukazuje barevný štítek na svitku a na kartě v pultu (jen když máš účtů víc). Jméno a barvu změníš v menu
**Nový Claude → Odznaky účtů** (`ucty-odznaky.txt`).

Účet jde vybrat i u jednotlivého úkolu: pole **Účet** u Nového úkolu a na kartě. **Auto** vezme účet přidělený projektu
(menu **Nový Claude → Účty projektů**, 4. pole v `projekty.txt`), jinak zvolený účet. Pravidlo projektu platí pro každou novou
session v jeho složce; Navázat, Předat, Převzít a obnova po restartu jdou na zvolený účet. Je-li účet odhlášený nebo má
vyčerpaný limit, karta se nepotvrdí sama a počká na tvou volbu. Účet s rezervou (nejméně vyčerpaný,
pod `rezerva_procent` z `prevzeti.txt`) nabídne tlačítkem **Nová session na …**; samo se nic nepřepne. Když je na limitu účet, který
by úkol rozděloval, text se nerozděluje a jde celý na jednu kartu.

Běžící session zůstávají na svém účtu. Pult volá Clauda sám (rozdělení Nového úkolu, předávka, shrnutí od Haiku) na
zvoleném účtu (rozdělení na tom, který vybereš u úkolu), přepnutí platí hned bez restartu. Když jednomu účtu docházejí kredity, rada u Abyssy nabídne přepnutí na druhý.

Běžící session na jiném účtu, než je teď zvolený, má na svitku a v pultu tlačítko **Převzít** (u hotové pod „⋯“): otevře nové okno na zvoleném
účtu a pokračuje v kopii celé konverzace (`claude --resume <id> --fork-session`, jde to, protože přepisy session v `projects/`
jsou mezi účty sdílené). Nic se neshrnuje, stará session i její okno zůstanou beze změny. První zpráva nové session je
v `pokyny/prevzit.txt` (upravitelná, `{ucet}` = původní účet). U plného kontextu je úspornější **Předat** (jen předávka).
**Navázat** a **Předat** u takové session taky otevřou novou session na zvoleném účtu (Navázat nikdy nepíše /clear do
okna starého účtu) a předávku píše zvolený účet.

Když server přihlášení účtu odmítne (chyba „OAuth session expired“), Abyssa ho ukáže jako odhlášený a nabídne
**Přihlásit znovu**, i když původní datum konce ještě neuplynulo.

Po obnově limitu pokračuje session sama – dělá to Claude Code (`autoContinueAtUsageLimit`), dokud okno zůstane otevřené.
Workery na pozadí, týdenní limit s obnovou za víc než 24 hodin a opakované limity Claude Code sám nerozběhne; ty do pár minut
po obnově probudí Abyssa (`connect.py probudit`, nastavení `probuzeni.txt` v Nastavení a nástroje → Session → Probuzení po obnově limitu, záznam
`probuzeni.log`). Budí po několika, jen na účtu, kterému limit opravdu volný je, a nikdy nepřesouvá práci na jiný účet. Session, kterou jsi mezitím převzal,
předal nebo navázal jinde, po obnově sama nepokračuje, aby dvě session nedělaly totéž. Napíšeš-li do ní sám, jede dál.

Nechceš-li na obnovu čekat: když účet narazí na limit a máš přihlášený druhý účet s rezervou, Abyssa ukáže kartu
„Účet X narazil na limit (obnova HH:MM). Přepnout na Y a převzít N session?“ – **Převzít všechny** / **Jen přepnout účet**
(převezmeš jednotlivě tlačítkem Převzít) / **Počkat na obnovu**. Krátké session se převezmou celé, dlouhé (od 30 % kontextu)
navážou v nové session z předávky, kterou Abyssa sestaví z konce přepisu i s tvou poslední odpovědí – kopie celé dlouhé
konverzace by se na novém účtu načítala bez cache a stála desítky tisíc tokenů. Workery na pozadí pokračují na druhém účtu
pod stejným id. Starou session pak zavře Zavírání nepotřebných. Nastavení `prevzeti.txt` (vypnuto / navrhnout / provadet,
hranice kontextu, workery), záznam `prevzeti.log`, ručně v Nastavení a nástroje → Session → Probuzení po obnově limitu → Převzít čekající na jiném účtu teď.

**Přesun ještě před limitem** (quest:306): od 95 % 5h nebo týdenního limitu si session, která má co dělat dál (kolo skončilo
„navazuji“ nebo otázkou na tebe), na konci kola sama napíše předávku a nástupce se otevře na jiném účtu. Rozdělaný krok se nepřerušuje.
Cílový účet musí být přihlášený, pod `rezerva_procent`, povolený pro projekt a s čísly nejvýš 10 minut starými; jinak se nic nepřesune
a Abyssa řekne proč. U účtu, na kterém nic neběží, se konektor zeptá Claude Code (`claude -p "/usage"`, bez volání modelu). Obnoví-li se
limit do 15 minut, nepřesouvá se; tatáž práce se přesune nejvýš jednou za hodinu. Workeři na pozadí, session s běžícími pomocníky
a hotové zůstávají; přijde-li limit dřív, platí převzetí popsané výš. Nastavení v `prevzeti.txt`: `predem` (vypnuto / navrhnout = karta
jednou za okno limitu, výchozí / provadet), `predem_procent`, `predem_obnova_min`, `predem_cisla_min`, `predem_odstup_min`. Při
`nova_session = vypnuto` nedělá nic. Záznam: `prevzeti.log`, řádky `predem-…`.

**Cena dalšího kroku** (quest:306): stavový řádek, svitek, pult i web ukážou, kolik podle ceníku stojí vstup příštího volání modelu teď
a po vychladnutí cache (`krok ~0,03 $, po 14:05 ~1,20 $`). Tokeny i čas vychladnutí hlásí Claude Code, odpověď modelu v ceně není a na
předplatném se neplatí. U neznámého modelu a hned po kompaktaci se cena neukáže. Ve výchozím stavu je vypnutá; zapneš ji řádkem `cena = zapnuto` v `ceny.txt`, kde jdou nastavit i vlastní ceny.

**Přerušený krok:** spadne-li session uprostřed příkazu, nástupce z Navázat a koordinátor po restartu (u workerů) dostane seznam
kroků bez zapsaného výsledku s pokynem nejdřív ověřit stav a nepouštět je znovu naslepo. U `claude --resume` to dělá Claude Code sám.

### Abyssa hlídá sama sebe

Když nějaká session pracuje, konektor nejvýš jednou za 10 minut zkontroluje, jestli Abyssa nezamrzla nebo nespadla (události
Windows) a jestli WSL nedochází paměť. Nález zapíše do questu; stejný druh má jen jeden otevřený quest a opakování v něm zvedne
počet. Nic neopravuje ani neukončuje. Běží mimo okno Abyssy, takže funguje, i když je zamrzlá. Nastavení `samohlidani.txt`
(vypnuto / navrhnout / provadet, hranice paměti), záznam `~/.gothelper/samohlidani/zaznam.jsonl`, ručně
`connect.py samohlidani --ted`.

Před spuštěním každého workera se spočítá, jestli se ještě vejde do paměti WSL. Když ne, počká ve frontě a spustí se, až se
paměť uvolní. Nastavení `koordinator.txt`: `pamet` (vypnuto / varovat / cekat), paměť na workera, rezerva a po kolika
minutách marného čekání se má koordinátor ozvat.

Umí poznat i odpojený disk Windows: když WSL na chvíli ztratí `/mnt/c` („Input/output error“), hooky se k pultu nedostanou.
Hlásí se to jako jeden vlastní nález, ne jako vada konektoru. Session, které výpadek spolkl událost, mají značku
v `~/.gothelper/zmeskane/` a po návratu disku se jejich stav v pultu sám opraví.

### Spouštěč konektoru

Hooky běží u každé zprávy a každého nástroje a mají na to 5 s. Po instalaci je proto `~/.gothelper/connect.py` jen malý spouštěč:
kód leží vedle v `connect_main.py` a pouští se jeho uložený překlad (`__pycache__`). Po změně kódu se překlad obnoví sám, chybějící
nebo poškozený se vytvoří znovu. Příkazy i hooky se dál volají přes `connect.py`. Platnost překladu ukáže `connect.py doctor`.

### Nejasný výsledek se neopakuje

Když po odeslání zprávy, mailu nebo spuštění workera nepřijde potvrzení, věc už možná proběhla. Konektor ji proto sám nezopakuje
a napíše, že výsledek není jasný a kde ho ověřit. U workera se nejdřív podívá, jestli opravdu neběží. Co se určitě neprovedlo
(nespojilo se, server odmítl), hlásí jako obyčejnou chybu a jde to zkusit znovu.

### Sessions napříč účty

`ListAgents` a `SendMessage` v Claude Code vidí jen sessions téhož účtu. Abyssa proto přidává:

- `mcp__gothelper__sessions` – běžící sessions všech účtů: název, účet, stav (i „čeká na limit“), složka, poslední zadání;
- `mcp__gothelper__session_read` – kde session je: poslední zadání a odpovědi, kontext řetězu, cesta k přepisu;
- `mcp__gothelper__session_send` – zpráva do jiné session. Příjemce vidí, od koho je a že ji nenapsal uživatel.

Nastavení `%LOCALAPPDATA%/Gothelper/ucty-sessions.txt` (Nastavení a nástroje → Session → Sessions napříč účty): `mezi_ucty = organizace` (výchozí)
propojí jen účty stejné organizace, `vse` i firemní se soukromým, `vypnuto` nechá jen vlastní účet. Je to pravidlo pro
tyhle nástroje, ne zámek: přepisy všech účtů leží ve společné složce `~/.claude/projects`. Záznam zpráv bez textu je
v `sessions-zpravy.log`.

## Mirror – porovnání lokálního webu

Mirror je volitelný. Při instalaci konektoru se kopíruje i mirror.py. Pro WSL připrav v uživatelském profilu samostatné prostředí (doporučeno Python 3.12). Po aktualizaci konektoru obnov připojení MCP.

```bash
python3 -m venv ~/.gothelper/mirror-env
~/.gothelper/mirror-env/bin/python -m pip install 'playwright>=1.48,<2' 'Pillow>=10'
~/.gothelper/mirror-env/bin/python -m playwright install chromium --only-shell
```

Pokud Chromium hlásí chybějící systémové knihovny, Playwright nabízí `install-deps chromium` (vyžaduje oprávnění správce). Ve Windows nahraď `bin/python` za `Scripts/python.exe`. Když prostředí neexistuje, použije se Python konektoru. Pro ostatní nástroje není Playwright potřeba.

### První pokus

Spusť důvěryhodný vývojový web s testovacími daty dosažitelný ze stejného prostředí jako konektor. Workerovi dej ještě před začátkem úprav takové zadání:

> Přes mcp__gothelper__mirror zaznamenej http://127.0.0.1:8080/ před změnou. Oprav přetékání na mobilu. Po úpravě použij stejnou baseline, prověř nové nálezy a jednou je oprav a přeměř. Nakonec pošli výsledné Mirror.html přes mcp__gothelper__file.

První volání přijímá url a volitelně nejvýše osm kroků. Příklad pro lokální web s příkazem help (selektory nahraď podle konkrétního webu):

```json
{"url":"http://127.0.0.1:8080/","steps":[{"action":"help","selector":"#cmd"},{"action":"visible","selector":"#help"},{"action":"click","selector":"#archive"},{"action":"visible","selector":"article"}]}
```

Krok help vyplní help a stiskne Enter. Používej jen předem odsouhlasené nedestruktivní kroky. Po změně ve stejné pracovní složce zavolej `mcp__gothelper__mirror` pouze s `{"baseline":"<id z prvního volání>"}`. Při každém opakování se přehraje původní scénář v nových kontextech. Report zachycuje konečný stav nebo místo selhání. Srovnává viditelnou část desktopu 1440 × 900 a mobilu 390 × 844. Posuvníkem překryj snímky nebo tlačítkem Rozdíly zvýrazni změněné pixely. Nový výskyt chyby či nárůst počtu neznamená automaticky chybu úpravy. Například externí font či analytika mohou být blokované v obou verzích.

Výsledek dostává volající session. Uveď proto kontrolu přímo v zadání implementačního workera. Když kontrolu spustí koordinátor, musí sám předat feedback správnému workerovi. Samostatné zprávy dalším session se neposílají. Nástroj sám nemění kód ani stav ověření.

### Soukromí a limity

Pouze localhost nebo 127.0.0.1. Playwright otevírá dočasné kontexty bez osobního profilu. Povolí HTTP GET a HEAD stejného původu, blokuje WebSocket a service workers. HMR, další port API, vzdálené obrázky, přihlášení či interaktivní canvas tak mohou fungovat jinak. Používej pouze vlastní důvěryhodnou stránku. Filtr požadavků nenahrazuje izolaci nedůvěryhodného kódu.

Každý běh ukládá do `~/.gothelper/mirror/<projekt>/<běh>/` snímky a podle výsledku scénář, samostatné HTML nebo diagnostickou stopu ZIP. Snímky do 1,2 MB se vracejí modelu. ZIP může obsahovat DOM, síťová data a citlivý obsah. Snímky maskují input typu password, další údaje mohou zůstat viditelné. Nepoužívej produkční data, tokeny v URL ani hesla. Po revizi odstraň nepotřebné běhy ručně. HTML lze otevřít offline, stopu lokálně přes `~/.gothelper/mirror-env/bin/python -m playwright show-trace cesta.zip`.

## Koordinátor a workery na pozadí

V pultu pod polem **Nový úkol** zaškrtni **jako koordinátor** a klikni **Spustit koordinátora** (bez karet a odpočtu; platí pro
jedno zadání). Složka je předvolená „podle zadání“: najde ji Abyssa stejně jako u Rozhodit, text se ale nerozdělí; jinou vybereš ručně. Totéž jde i na kartě úkolu po Rozhodit. Nová session dostane `/koordinator` –
úkol rozdělí, rozpis ti ukáže ke schválení a pak pustí každou část jako **workera**: session Claude Code na pozadí
(`claude --bg --worktree`) ve vlastní git worktree. Workery vidíš v pultu jako řádky pod koordinátorem (stav, povolení,
začátek závěru) s tlačítky **Otevřít** (`claude attach` v nové záložce) a **Ukončit** (`claude stop`, worktree zůstane).

```
python3 ~/.gothelper/connect.py worker w-jmeno /cesta/k/repu <<< "zadání"   # spustí workera (volá koordinátor)
python3 ~/.gothelper/connect.py worker w-dalsi /cesta/k/repu --po w-jmeno <<< "zadání"  # čeká, až w-jmeno doběhne
python3 ~/.gothelper/connect.py workers                                      # stav a závěry workerů této session
python3 ~/.gothelper/connect.py wait-workers                                 # na pozadí: spouští čekající, na konci probudí koordinátora
```

Řetězy (`--po`): worker se zapíše jako „čeká“ (zadání v mostě `worker-zadani-<klíč>-<jméno>.txt`) a spustí ho
`wait-workers`, až všichni předchůdci skončí jako hotovo. Selže-li předchůdce, následníci se zruší a koordinátor se probudí.
Stavy `čeká → běží → hotovo / selhalo / zrušeno` jsou zapsané v `workers-<klíč>.txt`, takže znovu puštěné `wait-workers` naváže.
Worker, který naváže v nové session (mcp__gothelper__continue, Navázat), dostane v prvním promptu značku `[Abyssa · worker …]` a nová
session převezme jeho jméno pod koordinátorem (starý řádek `<jméno>-d1 · navázáno`).

Registr zabraných kroků (`~/.gothelper/zabrane.tsv`, sdílený všemi session na počítači), aby se krok plánu nedělal dvakrát:
```
python3 ~/.gothelper/connect.py zabrat G4 [--vetev X] [--prevzit]   # kód 1 a kdo ho má, když je zabraný nebo hotový
python3 ~/.gothelper/connect.py uvolnit G4 [--hotovo]
python3 ~/.gothelper/connect.py zabrane                              # výpis: krok, stav, session, větev, čas
```

Worker potřebuje git repo (worktree vzniká v `<repo>/.claude/worktrees/<jméno>`). Kdo komu patří: `workers-<klíč>.txt` v mostě.
Po sloučení větve workera smaž jeho worktree `claude rm <id>`.
