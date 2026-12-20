# Abyssa pro kolegy

Abyssa ukazuje, které relace Claude Code pracují a které čekají na tebe. Pro první zkoušku stačí Windows a jedna testovací složka. Použij vlastní účet. Neposílej ostatním své nastavení, přihlašovací údaje ani databázi.

## 1. Spusť postavu

Stáhni ZIP z důvěryhodného sestavení. Pokud máš z GitHub Actions vnější archiv `abyssa-zip.zip`, nejprve ho rozbal. Uvnitř najdeš vlastní `Gothelper-….zip` a soubor `.sha256`. V PowerShellu v této složce spusť následující příkaz pro konkrétní ZIP.

```powershell
Get-FileHash -Algorithm SHA256 -Path .\Gothelper-pilot-ABC.zip
```

Nahraď ukázkový název skutečným. Porovnej celý výsledek s prvním údajem v odpovídajícím souboru `.sha256`. Kontrolní součet odhalí poškození při přenosu. Při neshodě nebo varování firemní ochrany se obrať na správce.

Rozbal ZIP do nové složky. Tento návod počítá s cestou `C:\Programy\Abyssa\windows\Abyssa.exe`. Spusť ji a vyber si oslovení. Přes nabídku u hodin můžeš přepnout na technický vzhled bez postavy. Pro práci bez Claude Code tady můžeš skončit.

## 2. Vyzkoušej pult s Claude Code

Pro pilot doporučujeme čerstvý profil bez jiné instalace Abyssy. Konektor i při místní instalaci aktualizuje sdílené soubory v `~/.gothelper`. Nejdřív zálohuj případnou starší instalaci a nastavení. Pokud už Abyssu používáš v práci, testuj v odděleném uživatelském profilu.

Zapni v nabídce Vzhled místní konektor pro Claude Code. Ovládání plochy a sdílení v síti ponech vypnuté. V terminálu WSL otevři **prázdnou testovací složku** a spusť:

```bash
python3 /mnt/c/Programy/Abyssa/connector/connect.py install --bez-skills
```

Ve Windows použij v testovací složce `py -3 C:\Programy\Abyssa\connector\connect.py install --bez-skills`. Instalace přidá místní MCP a hooky pro tento projekt a může doplnit stavový řádek. S přepínačem `--bez-skills` nechá společné příkazy beze změny.

**Doporučeno pro pilot: zapni rovnou SQLite** (ve WSL, hned po instalaci, dokud neběží žádná relace Claude Code ani pult). Stav pultu, workerů a rezervací se pak drží v jedné databázi místo textových souborů a přežije restart WSL. Každý kolega má vlastní databázi, nic se nesdílí.

```bash
python3 ~/.gothelper/connect.py db-init
python3 ~/.gothelper/connect.py db-status
```

`db-status` má skončit výsledkem kontroly `ok`. Když `db-init` skončí chybou, pošli správci její text a pokračuj bez SQLite – původní režim dál funguje. Podrobnosti a obnova: [SQLite pro koordinátor](docs/sqlite-koordinator.md).

1. Otevři v téže složce novou relaci Claude Code. V `/mcp` hledej gothelper, v `/hooks` connect.py.
2. Zadej „Odpověz pouze slovem hotovo. Nepoužívej nástroje.“ Ověř v pultu dokončení a pošli druhou krátkou zprávu přímo z pultu. Zkontroluj, že dorazila do správné relace.
3. Ukonči relaci a ověř, že v pultu nezůstala aktivní. Když něco selže, ve WSL spusť `python3 ~/.gothelper/connect.py doctor`. Zprávu si před sdílením projdi.

Claude může spotřebovat kredity a přijímá kontext projektu, včetně povolených poznámek a questů. Podrobnosti najdeš v [instalaci a soukromí](docs/instalace.md).

## 3. Další možnosti

- Pro průvodce a koordinátor zopakuj instalaci bez `--bez-skills`. Přidá sdílené příkazy do `~/.claude/skills`. Odlišné stejnojmenné soubory SKILL.md nejdřív zazálohuje do `~/.gothelper/skill-backups`. Poté v nové relaci použij `/gothelper-nastaveni` nebo `/koordinator`.
- Máš-li už starší instalaci Abyssy, před `db-init` postupuj podle [SQLite pro koordinátor](docs/sqlite-koordinator.md) (záloha, zastavení starých procesů).
- V režimu plného ovládání může Claude pracovat i s jinými okny bez ručního předání každého z nich. Výchozí nouzová zkratka Win+Alt+X přepíná na čtení. Před případným použitím ověř její funkci v testovacím okně.

## Zpětná vazba a ukončení

Pro stručnou místní kontrolu spusť ve WSL `python3 ~/.gothelper/connect.py pilot-report` nebo ve Windows v PowerShellu `py -3 "$HOME/.gothelper/connect.py" pilot-report`. Výpis uvádí platformu, verzi Pythonu, dostupnost příkazu claude, stav mostu, úložiště a přítomnost souborů. Nic neodesílá. Při zkoušce bez sdílených příkazů je `coordinator_skill: false` v pořádku. Výpis neověřuje přihlášení ani funkčnost hooků.

Pošli správci verzi z BUILD.txt, Windows nebo WSL, krok, očekávaný výsledek a co se stalo. Vynech přepisy chatu, cesty s osobními údaji, zdrojový kód, klíče a obsah obrazovky. Při odinstalaci postupuj podle [návodu](docs/instalace.md#odinstalace). Samotné zavření okna neodstraní hooky.
