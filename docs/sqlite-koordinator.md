# K5 – SQLite pro koordinátor

Po zapnutí čte a zapisuje Python ve WSL do `~/.gothelper/state-v1/workers.sqlite3`.
Databáze patří jednomu linuxovému uživateli a jedné cestě k mostu. Neumisťuj ji na /mnt/c.
Uchovává registry workerů, závislosti, čekající zadání, změny stavů od importu,
výsledky včetně ověření a rezervace kroků. Pult Windows dál čte výpisy
`workers-*.txt`. Jejich úklid už koordinátorovi nesmaže frontu.

Živost sessions, dotazy, přenos přes most a čtení závěrů Claude zůstávají beze změny.
Účty ve stejném domovském adresáři zatím sdílejí registr. Zadání a výsledky mohou
obsahovat citlivá data. Databázi ani exporty necommituj.

## Zapnutí ve WSL

1. Nech doběhnout práci, zastav plánovače včetně `wait-workers`, staré konektory, hooky a pult.
   Zálohuj most a `~/.gothelper`. Aktualizuj instalaci konektoru včetně `worker_store.py`.
   Nekombinuj staré a nové zapisující procesy.
2. Ve stejném profilu a se stejnou cestou k mostu spusť následující příkazy.

```bash
python3 ~/.gothelper/connect.py db-init
python3 ~/.gothelper/connect.py db-status
```

3. Ověř počty workerů, výsledků a rezervací a výsledek kontroly `ok`. Pak spusť pult a nové sessions.

Bez inicializace platí původní režim. Import načte dostupné registry, jejich čekající
zadání a připojené výsledky a soubor `~/.gothelper/zabrane.tsv`. Dříve uklizené
registry nedokáže rekonstruovat. Původní soubory při importu zůstávají.
Chybějící zadání nebo neplatný formát zastaví import před aktivací. Opakovaná
inicializace existující databázi nepřepíše.

## Obnova

- Pro obnovu výpisů spusť `python3 ~/.gothelper/connect.py db-refresh`.
- Při pádu během startu následníka se záznamem v `launch` ověř přes `claude agents`,
  zda už běží. Další průchod plánovače označí nejasný start za chybu a automaticky ho neopakuje.
  Tato ochrana se vztahuje na frontu se závislostmi.
- Pokud chybí databáze uvnitř `state-v1`, obnov ji ze zálohy. Samotná přítomnost
  adresáře zapíná databázový režim. Nepřejmenovávej ho za provozu.

## Návrat k souborům

Znovu zastav všechny zapisující procesy a pult. Spusť
`python3 ~/.gothelper/connect.py db-export`. Při nedořešeném startu je export blokovaný.
Po úspěchu příkaz vypíše novou složku `~/.gothelper/export-…`. Archivuj staré
registry, zadání a výsledky z mostu i původní TSV. Přenes obsah exportované složky
`bridge/` do mostu a exportovaný soubor `zabrane.tsv` do `~/.gothelper/`.
Ostatní soubory mostu ponech. Až poté přejmenuj `state-v1` na volné záložní jméno
a ověř přes `db-status` souborový režim. Historie změn zůstává pouze v záloze databáze.

## Deník, projektová paměť a Academy

Po aktualizaci obou modulů se tabulky doplní při prvním použití. Pokud už K5 běží, neopakuj
`db-init`. Pro celou databázi včetně všech profilů používej `db-backup`. Výstupem je cesta
k samostatné kopii ověřené přes `integrity_check`. Příkaz `db-export` dál exportuje pouze
koordinátor do starého formátu. Pro obnovu celé zálohy zastav zapisující procesy, archivuj
celý adresář state-v1 a do nového prázdného state-v1 s právy 700 vrať workers.sqlite3.
Použij původní cestu k mostu a zkontroluj db-status.

Příkazy spouštěj ve WSL ze stejné složky a pod stejným profilem Claude jako session.
Pro následující příklady si nastav cestu v shellu.

```bash
abyssa=~/.gothelper/connect.py
python3 "$abyssa" db-sessions
python3 "$abyssa" db-desktop
python3 "$abyssa" db-backup
```

- `db-sessions` vrátí poslední událost až 50 sessions. Pro detail vlož celý 32znakový
  klíč do `db-history KLÍČ`. Výpis obsahuje nejvýše 100 událostí včetně připojení k řetězu.
  Poslední událost nedokazuje, že proces pořád běží.
- `db-desktop` zobrazí až 100 volání MCP podle času, typu, klíče session (pokud dostupný)
  a výsledku ok/error/cancelled. Neukládá argumenty ani výstup. Úspěch popisuje odpověď MCP,
  skutečný výsledek na obrazovce tím není ověřen.
- Obě historie respektují `zapisovat` a `dny` v udalosti.txt. Výchozí úklid při novém
  zápisu odstraní události starší 60 dnů napříč profily. Při zamčené DB se záznam může vynechat.
  Starší JSONL se nedoplňují. Časy výpisů jsou UTC.

### Paměť na výslovný zápis

```bash
echo 'Testy v tomto projektu spouštíme ve WSL.' | python3 "$abyssa" db-memory add
python3 "$abyssa" db-memory
```

Smazání přes `db-memory delete ID`. Posledních pět poznámek se při SessionStart předává
Claudovi jako kontext v rámci společného limitu 9000 znaků. Platí vypínač profilu,
tichý režim a výjimka pro /clear. Nikdy nezadávej tajné údaje. Kontrola typických
klíčů nezachytí vše. Text přidaný do kontextu může odejít poskytovateli modelu.

### Procvičování

Nové rady z `tip` se ukládají i do Academy se zdrojem. Přidat lze také vlastní téma.
Zkopíruj skutečné ID z výpisu místo ukázkové 7.

```bash
echo 'Proč B v grafu A → B čeká na dokončení A?' | python3 "$abyssa" db-academy add
python3 "$abyssa" db-academy
python3 "$abyssa" db-academy miss 7 3
python3 "$abyssa" db-academy due
```

`miss` zvýší počet chyb, `later` jen odloží opakování. Poslední parametr je 1 až 365 dní,
výchozí jeden den. `know` označí zvládnuté téma a `save` uložené, obě volby zastaví připomínání.
`delete` odebere položku z DB. U všech voleb následuje ID. Na začátku nebo při obnovení
session přijde nejvýš jedna naplánovaná připomínka za 24 hodin v daném profilu a složce
přes systemMessage. Vypnutí profilu ji potlačí. Přečtení karty v Toolboxu nemění znalost.

Deník, tipy a paměť se filtrují podle skutečných cest k CLAUDE_CONFIG_DIR a pracovní
složce. Podadresáře a worktrees mají vlastní pohled. Jde o filtr, všichni s přístupem
k souboru DB mohou číst všechny profily. Poznámky a tipy zůstávají do smazání.

## Obnova živých sessions

Při zápisu výpisu pultu se hook pokusí v řetězu rodičovských procesů najít vlastní
Claude session podle registru aktuálního účtu. V režimu SQLite při zapnutém záznamu
událostí uloží poslední stav, pracovní cesty, ID session, distribuci, profil, ID startu
Linuxu, PID a čas vzniku procesu. Text zadání a vygenerovaný titul z kopie vynechá.

Při běžném úklidu z hooku nebo stavového řádku (nejvýše jednou za 30 sekund na profil,
pouze s online pultem) a při ručním `db-refresh` se doplní chybějící výpisy aktuálního
profilu. Shodovat se musí proces včetně času startu i registr Claude. Obnovený soubor
dostane původní čas aktivity. Rezervace tak nestárne od okamžiku obnovy. Při vypnutém
záznamu nebo překročení limitu dní se kopie při kontrole vyřadí. Při chybě čtení
registru se obnova odloží. Bez ověřitelného rodiče se dál používá běžný výpis.

Obnova nespouští Clauda, neopakuje nástroje a nevrací rozpracované karty. Po restartu
WSL se staré procesy neobnovují. Historie je dostupná samostatně přes db-sessions.
Starší sessions se začnou ukládat až po prvním zápisu z aktualizovaného hooku.

Výpis, který pult smaže schválně (okno terminálu zavřené), dostane značku `gone-<klíč>.txt`
a obnova ho nevrátí, dokud session sama znovu nezapíše. Session obnovená přes
`claude --continue/--resume` (nový proces, stejné ID) si výpis ponechá. Zastaralý záznam
se zapomene a další hook ho zapíše znovu. Po pádu bez SessionEnd se s výpisem uklidí
i karty a značky session. Nedostupná nebo zamčená databáze hook neshodí, pomůcky
(řetěz, zabírání, výsledky workerů) se jen přeskočí.

### Ověření před nasazením

V testovacím profilu se dvěma sessions ověř chybějící výpis jedné z nich přes db-refresh.
Zkontroluj nezměněný čas aktivity a druhou session. Zopakuj po /clear, po ukončení
a při přepnutí účtu. Ověř i pád WSL, starý proces se nesmí objevit v pultu.
Před zkouškou zálohuj profil, most a databázi. Testovací registr v automatických
testech nenahrazuje zkoušku s konkrétní verzí Claude Code.

## Dynamické lekce Academy

Aktualizuj aplikaci i konektor včetně academy.py a otevři novou session. Nové lekce vznikají na vyžádání v chatu. Původní tipy v db-academy jsou vedené samostatně. Pro lekce slouží MCP nástroj `mcp__gothelper__academy`.

- `inspect` zjistí konkrétní verzi přes `composer:vendor/balíček`, `npm:název` nebo `claude-code`. Používej skutečná jména balíčků, například `composer:laravel/framework`. Konektor čte composer.lock a package-lock.json v pracovní složce MCP. Neprochází nadřazené složky ani symlinky, limit souboru je 16 MiB. Zámek určuje verzi v projektu, nasazený server může mít jinou. Pro Claude Code použije místní `claude --version`. Bez rozpoznané verze nelze lekci uložit.
- `save` vyžaduje téma, shodnou verzi, název, výklad, otázku a HTTPS zdroj bez parametrů. Přečtení správné oficiální dokumentace je úkol Clauda. Konektor ověřuje formát odkazu a verzi, sám stránku nestahuje. Datum v databázi je čas zápisu. Při změně obsahu nebo verze se zvýší číslo revize, stará odpověď se odmítne a zachová se počet chyb. Předchozí výklad se přepíše.
- `list` zkontroluje posledních 50 lekcí účtu a složky. Pro konkrétní balíček vrať výklad zadáním target. Při neznámé nebo změněné verzi a po 30 dnech se starý obsah nezobrazuje. Start a obnovení session kontrolují lokální zámky a stáří, verzi Claude Code porovnává až výslovný dotaz MCP. Nové vydání bez změny zámku zjistí Claude na vyžádání přes „Co se změnilo?“.
- `feedback` vyžaduje výslovnou volbu a aktuální revizi. Znám a Uložit vypnou opakování. Připomenout a Chyba nastaví termín za den, Chyba navíc zvýší počítadlo. V běžné session může přijít jedno upozornění za 24 hodin na profil a projekt. Při /clear, vypnutém profilu a tichém režimu se neukazuje. Samotné upozornění nespouští web ani model.

Databáze je místní, obsah je čitelný pro uživatele s přístupem k souboru. Do lekcí nevkládej citlivé údaje ani firemní kód. Chceš-li ověřit chování, změň v testovací kopii verzi závislosti a zkontroluj, že list vrátí version_changed a nezobrazí původní výklad.

## Observatory a fronta revizí

Ve WSL po aktualizaci konektoru spusť ve složce projektu:

```bash
python3 ~/.gothelper/connect.py observatory
python3 ~/.gothelper/connect.py observatory 2026-12-15
```

Souhrn počítá události aktuálního účtu a přesné pracovní složky v místním dni.
Potřebuje SQLite, zapnutý profil a záznam událostí. Údaje z volitelného OTel
přiřazuje přes celý uložený klíč session. Pokud se stejná session během dne objevila
i v jiné složce nebo pod jiným účtem, její OTel se vynechá. Neúplný deník ani
chybějící záznamy nelze rekonstruovat. Počet pokrytých sessions je otel_sessions.
Hodnota null znamená nedostupná data. Cena je odhad z událostí, čas čekání součet
délky hooků PermissionRequest. Chyby z hooků a OTel se nesčítají.

`mcp__gothelper__academy` umí dvě další akce. `suggest` dává Claudovi dnešní souhrn, včetně
odhadovaných nákladů, pokud jsou dostupné. `progress` seskupuje vlastní hodnocení
posledních 50 lekcí podle technologie a odděluje neaktuální revize. Tyto akce
nevracejí zadání, přepisy, názvy projektů, ID sessions ani obsah výstupů nástrojů.
Přehled `analytika` má nadále jiný rozsah a může obsahovat názvy sessions.

Nabídky po dokončení zapíná přepínač v Toolboxu → Academy pro celý místní profil Windows.
Vypnuté rady po dokončení, vypnutý profil, vypnutá historie a tichý režim nabídku potlačí.
Při třech hlášeních PostToolUseFailure stejného nástroje od posledního zadání do jedné
hodiny může po Stop vzniknout karta, nejvýše jednou za 24 hodin na účet a složku.
Hook čte lokální deník. Nečte objemné soubory OTel a nevolá model.
V mostu vznikne dočasný signál bez textu nástroje. Přeskočení ho odstraní.
Zadání lze vložit jen do prázdné dostupné odpovědi původní nečinné session.

V session koordinátora použij `python3 ~/.gothelper/connect.py worker-review`.
Výstup řadí výsledky podle počtu přímých čekajících následníků. `repair` označuje
selhání, otázky, chybějící důkaz nebo změnu worktree, `review` čeká na nezávislou kontrolu.
Výsledek se může po vypsání změnit. Příkaz nic neschvaluje, nespouští testy ani opravy.
Pole `tests` rozlišuje `full` (celá sada, nic nespadlo ani se nepřeskočilo), `partial` (prošlo jen něco),
`failed` a `not_run`; `tests_why` uvádí důvod: `scope_partial` cílené testy, `scope_missing` worker rozsah neuvedl,
`skipped` přeskočené testy, `transcript_failed` poslední běh testů v přepisu workera spadl,
`tested_other` poslední testy běžely na jiném obsahu složky, než má odevzdaný commit (worker po nich ještě něco změnil),
`run_unseen` celou sadu jen tvrdí worker, v přepisu její běh není vidět, `content_unknown` nejde zjistit, na jakém
obsahu testy běžely (nespustil je Bash, obří repo). „Nevíme“ se tak nikdy neukáže jako `full`. Rozsah a počty udává worker,
přeskočené a spadlé testy se navíc čtou z jeho přepisu. Částečný výsledek jde přijmout, jen se neoznačí za ověřený.
Kontrola worktree používá git status a HEAD. Přesný commit znovu ověří verify-worker.
