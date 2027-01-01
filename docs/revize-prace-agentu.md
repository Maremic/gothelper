# Kontrola práce agentů v Abysse

Návrh k diskusi. Při práci v PhpStormu zdržovalo přepínání mezi agenty. Pult už zná jejich úkoly a stav. Další krok je umožnit člověku zkontrolovat změnu a poslat připomínku přímo z místa, kde se dozvěděl, že agent skončil.

## Jak má vypadat jedna kontrola

1. U dokončené odpovědi v pultu kliknu na **Změny a testy**. Vidím zadání, projekt, větev a rozsah porovnání. Dokončení odpovědi samo o sobě nepotvrzuje úspěch testů.
2. Vyberu soubor a přečtu si přidané a odebrané řádky s okolním kódem. Náhled je pouze pro čtení. Přímo z diffu můžu rozbalit celý soubor, vyhledat v projektu použití změněné metody a vrátit se na původní řádek. U obrázku nebo binárního souboru stačí uvést druh změny.
3. U konkrétního řádku můžu napsat „Co se stane, když objednávka nemá adresu?“ Připomínka se souborem, řádkem a úryvkem se pošle session daného úkolu. Pult drží místo v seznamu, takže můžu rovnou zkontrolovat dalšího workera.
4. Až worker připomínku zapracuje, otevřu změny od poslední kontroly a ověřím opravu přímo v pultu.

## Jedno pole pro odpovědi i revizi

Pult má jedno stálé textové pole. Výběrem session určím příjemce běžné odpovědi. Otevřením revize z úkolu se pole naváže na session tohoto úkolu. Klik na řádek diffu přidá k rozepsané zprávě odnímatelný odkaz na soubor, řádky a úryvek z právě zobrazeného snímku. Nad polem vždy vidím jméno příjemce a připojený úryvek. Enter pošle zprávu existující cestou pultu přímo dané session.

Rozepsaný text i vybraný řádek patří původní session. Po přepnutí na jinou se zobrazí její vlastní koncept. Příchozí upozornění příjemce samo nezmění. Pokud původní session skončila, text zůstane k dispozici a uživatel může zvolit nového příjemce.

## Čemu musí jít věřit

U samostatné worktree zachytit výchozí revizi při zadání úkolu a při otevření náhledu porovnat s aktuálním stavem včetně commitnutých, rozpracovaných i nových souborů. Již existující rozpracované změny vyznačit. Pokud agent během čtení pokračuje, zachovat otevřený snímek a nabídnout obnovení. Ve sdílené nebo dříve rozpracované složce nelze z git diffu určit autorství. Takový náhled označit jako změny pracovní složky a ukázat, proti čemu se porovnává.

První verzi ověřit na dvou workerech. Z pultu má jít poznat, který změnil hledaný soubor, přečíst příslušnou úpravu a vrátit komentář správnému workerovi a ověřit jeho následnou opravu bez otevření PhpStormu nebo hledání terminálu. Tím lze posoudit, jestli pult proti původnímu postupu skutečně šetří přepínání.

## Poznámky k současné Abysse

- Zachovat tiché reakce, pohled za kurzorem, paměť oblíbeného místa a malé oznámení, když už člověk sleduje příslušnou session. Kontrolu změn otevírat na vyžádání.
- V `windows/Scene.cs` obsluhuje `Tick()` efekty i pracovní informace. Nezachycená chyba jednoho kroku zastaví společný časovač. Oddělit selhání volitelných efektů tak, aby dál přicházely otázky a výsledky.
- Soubory s `partial class Abyssa` sdílejí stav napříč funkcemi. Při přidání náhledu držet načtený diff a jeho rozsah pohromadě mimo stav animací.
- `connector/connect.py` spojuje MCP, hooky, účty, oprávnění a workery. Při dalších úpravách oddělovat tyto části postupně a ověřovat i instalaci konektoru do projektu.

## Úkoly (seznam z tohoto návrhu, 7. 12. 2026)

Odškrtávat (`[ ]` → `[x]`) ve stejném commitu jako změnu. Pořadí = doporučené; každý bod samostatný PR, build + smoke test.

- [x] **Stabilita `Tick()` (první, malé)** – hotovo 7. 12. (`windows/TickSteps.cs`, test `tests/TickCheck.cs`): dnes je celý krok ve `windows/Scene.cs` v jednom `try/catch`; chyba v kterémkoli
      efektu (mlha, chapadla, rámečky) nastaví `faulted`, zastaví časovač a schová postavu – přestanou chodit i otázky a výsledky
      (`PollBridge`). Obalit volitelné efekty zvlášť (chyba = zapsat do `last-error.txt` a vypnout jen ten efekt), `PollBridge`,
      svitky a questy nechat běžet. Test: smoke test s efektem, který vyhodí výjimku, a otázka pořád dojde.
- [x] **Výchozí revize úkolu** – hotovo 7. 12. v konektoru (`note_base` v `connector/connect.py`, most `base-<klíč>.txt`, test `tests/base_check.py`); zapisuje se při prvním sáhnutí session na repo, ne jen z pultu: při zadání úkolu z pultu (Nový úkol / worker ve vlastní worktree) uložit složku, větev a
      `git rev-parse HEAD`; u složky, která už měla necommitnuté změny, si je poznamenat (vyznačit v náhledu).
- [x] **Zobrazit změny (jen čtení)** – první verze 7. 12. (`windows/PultChanges.cs`, `connect.py changes`, testy `tests/base_check.py` + `tests/ChangesCheck.cs`); okno zatím nevyzkoušené v běžící Abysse: u dokončené odpovědi v pultu tlačítko, které ukáže zadání, projekt, větev, proti čemu
      se porovnává, seznam souborů a diff (commitnuté + rozpracované + nové soubory). Obrázek/binární soubor = jen druh změny.
      Ve sdílené složce popisek „změny pracovní složky“. Pokud agent mezitím pokračuje, držet otevřený snímek a nabídnout obnovení.
      Načtený diff držet pohromadě mimo stav animací (ne další pole v `partial class Abyssa` vedle animací).
- [ ] **Rozbalit celý soubor a najít použití** změněné metody z diffu, návrat na původní řádek.
- [x] **Připomínka k řádku** – hotovo 30. 12. (`windows/PultNotes.cs`, test `tests/poznamky_diff_check.py`), víc poznámek najednou, viz níž; v běžící Abysse zatím nevyzkoušené: klik na řádek diffu přidá k rozepsané zprávě odnímatelný odkaz (soubor, řádky, úryvek ze
      zobrazeného snímku); nad polem je vidět příjemce a úryvek; Enter pošle existující cestou pultu session daného úkolu.
- [ ] **Koncept podle session:** rozepsaný text i vybraný řádek patří session (pult už drží rozepsané odpovědi podle řádku,
      `pultDrafts` v `Pult.cs` – rozšířit, ne psát znovu); příchozí upozornění příjemce nepřepne; skončená session = text zůstane
      a jde vybrat nového příjemce.
- [ ] **Změny od poslední kontroly:** zapamatovat si revizi při kontrole a příště ukázat jen novější změny.
- [ ] **Ověření na dvou workerech:** poznat, který změnil hledaný soubor, vrátit mu připomínku a ověřit opravu bez PhpStormu
      a bez hledání terminálu. Zapsat sem, jestli to opravdu šetří přepínání.
- [ ] **`connector/connect.py` (2 586 řádků) rozdělit postupně** na MCP, hooky, účty, oprávnění a workery; po každém kroku
      ověřit i instalaci konektoru do projektu.

Zachovat: tiché reakce, pohled za kurzorem, paměť oblíbeného místa, malé oznámení, když člověk session už sleduje.
Kontrola změn se otevírá jen na vyžádání.

## K4 – první úpravy pultu, 14. 12. 2026

Dosavadní fronta, pořadí položek, zkratky, koncepty a odesílání zůstávají. Nové ovládání je v náhledu změn.

- V rozbalených pomocnících otevři **Změny** u živé session. Je-li dostupné hlášení K2, nahoře je commit, stav odevzdání a výsledek testů hlášený workerem. Při rozdílu pracovní složky se ukáže varování. Přehled nic neschvaluje.
- V běžné session klikni do textu řádku diffu a zvol **Do odpovědi**. Do viditelného pole stejné session se za rozepsaný text připojí repo, cesta, číslo a řádek ze snímku. U smazání je uvedené původní číslo a případně původní cesta. Připomínku lze upravit nebo smazat jako běžný text. Odesílá se až z pultu. Výběr více řádků použije začátek výběru.
- **Poznámky k řádkům** (30. 12. 2026): klikni na řádek diffu, napiš poznámku do pole pod ním a dej Enter (Shift+Enter = nový řádek). Tak projdi všechny soubory; poznámka je vidět pod řádkem i v seznamu, × ji smaže. **Vložit do odpovědi (N)** je připojí za rozepsaný text téže session jako jednu očíslovanou zprávu, odešleš ji v pultu. Poznámky přežijí Obnovit i zavření okna, restart Abyssy ne. U pomocníka bez pole odpovědi je **Kopírovat poznámky**.
- **Kopírovat řádek** funguje i u tichého workera bez vlastního pole. Nevkládat výběr automaticky do koordinátora, požadavku na povolení nebo jiné session. Ctrl+C dál kopíruje obyčejný výběr.
- **Obnovit** označí tečkou nové a změněné náhledy oproti předchozímu neprázdnému seznamu v otevřeném okně. Porovnává zobrazený text a počty, takže změnu mimo zkrácený náhled se stejnými počty nemusí poznat. Úplná revize od uloženého bodu zbývá. Při chybě WSL zůstane starší snímek.

### Změny a testy jedním klikem (30. 12. 2026, quest:332)

Tlačítko **Změny a testy** je přímo na kartě hotové session. Nahoře v okně je poslední běh testů: prošly, spadly, výsledek nejde
poznat, nebo žádné neběžely. Konektor ho čte z přepisu session (`tests_state` v `connector/claims_check.py`) a testy sám nespouští.
Soubory změněné až po testech vypíše zvlášť, na ty výsledek neplatí. Poslední běh může být jen jeden test, ne celá sada; říká to
počet. Testy, které pustil pomocník session, v jejím přepisu vidět nejsou.

### Zbývá ověřit na Windows

Spusť ChangesCheck s výstupem base_check.py --dump. V pultu otevři dvě session se stejně pojmenovaným souborem, rozepsanou odpovědí a změnou v jiném repu. Zkontroluj příjemce, původní koncept, přechod na povolení během čtení, tichého workera, opakované Obnovit a přepnutí session při pomalé odpovědi WSL. Zkontroluj, že žádný klik do diffu nic neodeslal.

## Prověřit – skeptik (pokus od 23. 12. 2026)

Tlačítko **Prověřit** u doběhlé session pustí novou session Claude bez historie, jen pro čtení. Dostane zadání, závěr a diff
a vrátí nejvýš 3 nálezy s citací kódu. Nález, jehož citace v kódu ani v diffu není, konektor zahodí. Nic se nespouští, neopravuje
ani neodesílá samo. Po doběhnutí se ozve okénko nad pultem a výsledek zůstane na tlačítku u session. Kód: `connector/skeptik.py`, `windows/PultSkeptik.cs`; testy `tests/skeptik_check.py`, `tests/SkeptikCheck.cs`.

- **K opravě** = skutečná chyba, vloží se do rozepsané odpovědi session. **Planý poplach** = jen se zapíše.
- Nastavení `%LOCALAPPDATA%\Gothelper\skeptik.txt`: vypnuto, model, denní strop, čas, velikost diffu.
- Vyhodnocení: `python3 ~/.gothelper/connect.py skeptik-prehled`. Po 10 kontrolách: aspoň 3 z 10 se skutečnou chybou a planých
  méně než polovina → navrhovat kontrolu automaticky u rizikových změn. Jinak zahodit a zůstat u `/code-review`.
- Skeptik kód nespouští a je to stejný model, takže nenahrazuje testy ani kontrolu člověkem. Ve sdílené složce může diff
  obsahovat i cizí změny.

## Jinak – pohled zvenčí před stavbou (zkouška od 1. 1. 2027)

Skeptik kontroluje hotovou práci, **/jinak** se dívá na větší úkol dřív, než se začne stavět. Kdo čte náš kód, ten z něj i vymýšlí,
proto jsou kroky dva: slepá rešerše (jen web, prázdná složka, dostane jen popis problému) a porovnání (jen čtení repa, bez webu).
Výsledek je návrh verdiktu: bereme / zkusit na malém / zatím ne / nesmysl pro naši velikost. Rozhoduje člověk; důvod se uloží
a další porovnání v témže repu ho dostane. Kód: `connector/jinak.py`, `connector/skills/jinak/SKILL.md`; test `tests/jinak_check.py`.

- Nastavení `%LOCALAPPDATA%\Gothelper\jinak.txt`: `rezim` (`provadet` = Claude ho u většího úkolu pustí sám, `navrhnout` = nabídne ho,
  `vypnuto`), denní strop, čas, model a `zakazana` = slova, která nesmí do vyhledávače.
- Co je větší úkol, posuzuje Claude podle věty, kterou dostane na začátku session. Není to tvrdá pojistka, může ho vynechat.
- Popis problému odchází do vyhledávače. Tajemství se maskují, zakázaná slova běh zastaví, zbytek hlídá jen pokyn ve skillu.
- Vyhodnocení: `python3 ~/.gothelper/connect.py jinak-prehled`. Po 3 rozhodnutých bězích aspoň 1 „bereme“ nebo „zkusit“, jinak vypnout.
