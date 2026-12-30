[English](en/installation.md) · **Čeština**

# Abyssa – instalace a používání (česky)

Pomocnice na ploše Windows pro práci s **Claude Code**. Hlídá, co dělají všechny tvoje session, a dovolí ti je řídit
z jednoho místa, aniž bys přepínal mezi terminály.

- **Pult**: přehled běžících session (pracuje / čeká na tebe / hotovo), odpověď do kterékoli session bez přepínání okna,
  „Nový úkol“, který sám navrhne, kam úkol patří (nová session, běžící session, subagent, poznámka).
- **Karty s otázkami a povolením**: když Claude potřebuje rozhodnutí nebo souhlas, objeví se karta u Abyssy.
  Nemusíš hlídat terminál.
- **Koordinátor** (`/koordinator`, `/rozhod`): rozdělí větší úkol mezi workery na pozadí, každý ve vlastní git worktree.
- **Questy**: rychlé poznámky a připomínky (Win+Alt+Q), Claude je vidí na začátku session.
- Hlídač smyček, přehled dne, rozložení oken, dva účty Claude, skiny postavy a další drobnosti v menu.

> Stav: raná alfa, rychle se vyvíjí. Část funkcí stojí na neoficiálních částech Claude Code (viz
> [Na čem Abyssa stojí](#na-čem-abyssa-stojí)), takže po aktualizaci Claude Code se může něco rozbít.

## Co potřebuješ
- Windows 10 nebo 11 (.NET Framework 4.8 je ve Windows už obsažený)
- [Claude Code](https://docs.claude.com/en/docs/claude-code) ve Windows nebo ve WSL
- Python 3.8+ (tam, kde běží Claude Code)

## Instalace
1. Na stránce **Releases** tohoto repa stáhni nejnovější `Gothelper-vX.Y.zip` (veřejné sestavení s volnými skiny; oficiální sestavení s Abyssou se prodává zvlášť [na itch.io](https://mortician.itch.io/gothelper)) a rozbal ho třeba do `C:\Programs\Abyssa`.
2. Ověř zdroj a kontrolní součet podle [rychlého startu](../START-HERE.cs.md). Spusť `windows\Abyssa.exe`.
   Sestavení není podepsané. Při varování se obrať na správce.
3. Otevře se **úvodní dotazník**: jazyk, jak tě má Abyssa oslovovat (jméno uvidí Claude ve zprávách z pultu), postava, barva a krátká
   nápověda s tlačítkem *Připojit Claude Code* a přehledem všeho, co jde připojit nebo zapnout (GitHub, kalendář, pošta, prohlížeč, Slack,
   ovládání plochy, pult v mobilu, hlas, víc účtů, koordinátor). Nic z toho se nezapne samo. Každý krok jde přeskočit. Po změně postavy nebo barvy se Abyssa na konci jednou
   restartuje. Znovu ho otevřeš v menu → *Nastavení a nástroje → Nastavení → Úvodní dotazník…*
4. V okně *První nastavení a připojení* (otevře ho tlačítko *Připojit Claude Code*, později menu Abyssy → pravý klik na ikonu v oznamovací
   oblasti → *Nastavení a nástroje → Nastavení → První nastavení a připojení…*) zapni **Místní konektor pro Claude Code**.
5. V terminálu **svého projektu** spusť (cestu uprav podle toho, kam jsi ZIP rozbalil):
   ```bash
   # WSL
   python3 /mnt/c/Programs/Abyssa/connector/connect.py install
   # Windows
   py -3 C:\Programs\Abyssa\connector\connect.py install
   ```
   Pro první pokus přidej `--bez-skills`. Jinak i místní instalace přidá sdílené příkazy a zazálohuje
   rozdílné původní SKILL.md pod `~/.gothelper/skill-backups`. Samotný konektor v `~/.gothelper` je sdílený.
   S `--global` se konektor připojí pro všechny projekty najednou, bez něj jen pro aktuální projekt.
6. Otevři novou session Claude Code. V `/mcp` musí být `gothelper` a v `/hooks` položky s `.gothelper/connect.py`.
7. Kontrola: `python3 ~/.gothelper/connect.py doctor` by měl skončit hláškou „Všechno sedí“.

Podrobnosti ke konektoru, questům a dvěma účtům najdeš v [connector/README.md](../connector/README.md).

### Jazyk
Vybereš ho v prvním kroku úvodního dotazníku (předvybraný je podle Windows), později ho změníš v menu → *Nastavení a nástroje → Nastavení → Jazyk / Language*.
Překlad je obyčejný textový soubor `windows/lang/<kód>.txt` (řádek „český text<TAB>překlad“, popis v `windows/Lang.cs`).
Nový jazyk = zkopírovat `en.txt`, přepsat první řádek (`# Deutsch`) a překlady. Co chybí, zůstane česky.

### Aktualizace
Novou verzi Gothelper najde a nabídne sám, viz [Aktualizace](aktualizace.md). Ručně: stáhni nový ZIP, ukonči Abyssu (menu → *Ukončit*),
rozbal ho přes její složku a znovu spusť `connect.py install`.
Konektor a `Abyssa.exe` musí být ze stejné verze. Nastavení a questy zůstanou v `%LOCALAPPDATA%\Gothelper`.

### Odinstalace
1. Ve složce projektu spusť `python3 ~/.gothelper/connect.py uninstall` (u instalace s `--global` přidej `--global`).
   Odebere jen hooky, stavový řádek a záznam MCP od Gothelperu, ostatní nastavení nechá.
2. Ukonči Abyssu a smaž její složku. Zálohy původních příkazů jsou v `~/.gothelper/skill-backups`.
3. Sdílené soubory v `~/.gothelper` a `%LOCALAPPDATA%\Gothelper` odstraň až po záloze a ověření,
   že je žádný další projekt nepoužívá. Obsahují i questy a případnou databázi.

## Co Abyssa čte, zapisuje a posílá
- Ve WSL lze zapnout [SQLite](sqlite-koordinator.md). Ukládá i zadání čekajících workerů a jejich výsledky.
  Uložené projektové poznámky může předávat do kontextu Claude. Pro pilot ji nech vypnutou.
- Ovládání plochy je volitelné. Plný režim umožňuje akce i v oknech na pozadí. Viz [rychlý start](../START-HERE.cs.md).
- **Hooky Claude Code** (oficiální rozhraní) jí hlásí, co session dělají. Konektor si zapisuje stav do
  `%LOCALAPPDATA%\Gothelper\bridge`.
- **Nový úkol v pultu** (rozdělení textu na úkoly) a volitelné **shrnutí odpovědí** (zapíná se souborem `pult-haiku`) volají
  `claude` s malým modelem. Stojí to tvoje kredity.
- **[Ranní přehled](ranni-prehled.md)** je vypnutý, dokud ho nezapneš. Čte svitky session, questy, místní git a seznam tvých PR
  na GitHubu. Jednou týdně stáhne veřejné zdroje novinek z nastavení a pošle je Claudovi s otevřenými questy, ve kterých je
  některé ze slov z nastavení. Stojí to tvoje kredity.
- **Aktualizace**: jednou denně dotaz na GitHub, jestli vyšla nová verze. Neobsahuje nic o tobě. Vypíná se v menu, viz [Aktualizace](aktualizace.md).
- **Tým v síti** je vypnutý, dokud ho nezapneš. Pak posílá kolegům v místní síti jen čísla (počet session, % limitů),
  nic z kódu ani ze zadání.
- **Hlídač předávky**: po commitu, pushi nebo PR bez zápisu kontextu (paměť, předávka) Claude jednou dostane připomínku, ať ho
  zapíše. Nechceš-li to, zapiš do `%LOCALAPPDATA%\Gothelper\predavka.txt` řádek `režim = vypnuto` (nebo `ukázat` = jen 📝 v pultu).
- Snímek obrazovky pro Clauda (`screenshot`) vznikne jen s tvým souhlasem na kartě.
- Přihlašovací údaje Claude Abyssa nečte. Přístupový klíč ke schránce zpráv mezi session (viz níže) čte jen z tvé domovské
  složky a používá ho jen v tvém počítači.

## Na čem Abyssa stojí
Oficiálně: hooky, MCP server, skills a přepínače příkazové řádky Claude Code.
**Neoficiálně** (Anthropic tyto části nepopisuje a může je kdykoli změnit):
- seznam běžících session `~/.claude*/sessions/<pid>.json` (pult, živé session),
- schránka zpráv mezi session (`messagingSocketPath` + `peerToken`): odpověď z pultu bez přepínání okna,
- přepisy konverzací `~/.claude*/projects/*/*.jsonl` (živý terminál v pultu, přehled dne),
- `claude agents --json --all` (workeři koordinátora).

Konektor to po každé aktualizaci Claude Code zkontroluje sám: při první nové session spustí na pozadí kontrolu,
a když něco nesedí, zapíše quest. Vypíná se souborem `%LOCALAPPDATA%\Gothelper\doctor-off`. Ručně kdykoli:
`python3 ~/.gothelper/connect.py doctor`.
Naposledy ověřeno s Claude Code 2.1.337 (7. 12. 2026).

Kontrola tvrzení: `python3 ~/.gothelper/connect.py tvrzeni` projde přepisy za 7 dní (nebo `tvrzeni 30`, `tvrzeni <ID session>`)
a vypíše, kde Claude napsal „testy prošly“ nebo „upravil jsem X“ a přepis to vyvrací nebo po tom nemá stopu. Jen čte, bez tokenů.
Raději něco přehlédne, než aby křivě obvinila: prázdný výpis není důkaz, že testy běžely.

Doctor hlídá i paměť Claude Code: poznámky, na které neodkazuje `MEMORY.md` (ani `MEMORY-*.md`, na který z něj vede odkaz),
mrtvé odkazy v rejstříku a termíny, které prošly. Podrobný výpis: `python3 ~/.gothelper/connect.py pamet [PROJEKT]`. Jen čte,
nic neopravuje a nestojí tokeny. Termíny jsou odhad z textu, některé může přehlédnout.

## Vývoj
- `windows/` je zdroják v C# (WPF). Sestavíš ho dvojklikem na `windows\Spustit.cmd`, které použije překladač zabudovaný
  ve Windows. Nový soubor `.cs` přidej do `Spustit.cmd`.
- `connector/connect.py` je konektor pro Claude Code: MCP server a hooky v jednom souboru, jen se standardní knihovnou Pythonu.
- `skins/<skin>/` obsahuje pózy postavy. Popis slotů najdeš v `windows/ANIMACE.md`, původ a licence obrázků v [ASSETS.md](../ASSETS.md).
- `tests/` obsahuje smoke test překryvné vrstvy. Běží v GitHub Actions na čistém Windows; na stroji s běžícími session může
  padat kvůli živému stavu.
- Release: `git tag v0.1 && git push origin v0.1` spustí workflow `release.yml`, které sestaví exe a připraví koncept vydání se ZIPem.
  Zveřejní ho až podpis: `python3 tools/podepsat_vydani.py podepsat v0.1 <klíč>`.

