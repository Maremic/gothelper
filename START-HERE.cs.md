[English](START-HERE.md) · **Čeština**

# Začni tady

Gothelper ukazuje, které session Claude Code pracují a které čekají na tebe. Je to **raná alfa**: počítej s nedodělky a vyzkoušej ho nejdřív v testovací složce. Aplikace není podepsaná, takže Windows SmartScreen může zobrazit varování.

Potřebuješ Windows 10 nebo 11. Pro část s Claude Code také Claude Code CLI a Python 3.8+, obojí na stejném místě (WSL nebo Windows). Nejlíp je vyzkoušené WSL s tmuxem.

## 1. Spusť postavu

1. Z [Releases](https://github.com/Maremic/gothelper/releases) stáhni `Gothelper-<verze>.zip` a k němu soubor `.sha256`.
2. Stažený soubor ověř v PowerShellu a výsledek porovnej s prvním údajem v souboru `.sha256`:

   ```powershell
   Get-FileHash -Algorithm SHA256 -Path .\Gothelper-<verze>.zip
   ```

3. ZIP rozbal do `C:\Programs`, aby vzniklo `C:\Programs\Abyssa\windows\Abyssa.exe`, a tenhle soubor spusť. Když ho rozbalíš jinam, uprav cesty níž.
4. Zadej, jak ti má Gothelper říkat. Jazyk se nastaví podle Windows (čeština nebo angličtina); změníš ho u ikony vedle hodin: *Nastavení a nástroje → Nastavení → Jazyk / Language*. Ve stejné nabídce je i technický vzhled bez postavy.

Pokud Claude Code nepoužíváš, tady můžeš skončit.

## 2. Připoj Claude Code

1. Po zadání jména se otevře průvodce. Kdykoli ho najdeš v nabídce *Nastavení a nástroje → Nastavení → První nastavení a připojení…*. Klikni na **Najít Clauda v počítači** nebo vyber, kde Claude Code spouštíš, a zaškrtni místní konektor. Ovládání plochy a sdílení s týmem nech vypnuté.
2. Otevři terminál v **prázdné testovací složce** a vlož do něj instalační příkaz z průvodce. Vypadá takhle:

   ```bash
   # WSL
   python3 /mnt/c/Programs/Abyssa/connector/connect.py install --bez-skills
   # Windows
   py -3 C:\Programs\Abyssa\connector\connect.py install --bez-skills
   ```

   Přidá MCP server, hooky a případně stavový řádek, a to jen pro tuhle složku. `--bez-skills` nechá tvoje společné skilly Claude beze změny.
3. V té složce otevři novou session Claude Code. V `/mcp` má být `gothelper`, v `/hooks` položky s `connect.py`.
4. Do session vlož zkušební zprávu z průvodce. Průvodce po krocích ukáže, co se potvrdilo (projekt a hook, odpověď Clauda, nástroje Abyssy), a session se objeví v pultu. Tlačítko **Zkusit první úkol** pak připraví v pultu úkol, který projekt jen přečte. Druhou krátkou zprávu pošli přímo z pultu a ověř, že dorazila.
5. Když něco nefunguje, spusť `python3 ~/.gothelper/connect.py doctor`.

Dobré vědět:

- Co znamenají svitky, štítky a jak se s Abyssou pracuje, vysvětlí *Nápověda* v nabídce nebo „?“ v liště pultu.
- Claude dostává kontext projektu včetně questů a poznámek, které povolíš, a čerpá tvůj tarif nebo kredity.
- Pult drží stav v obyčejných souborech. Úložiště SQLite je volitelné a experimentální, pro první zkoušku ho nech vypnuté.
- Koordinátora a průvodce nastavením přidáš později opakovanou instalací bez `--bez-skills`. Stejnojmenné skilly se zazálohují do `~/.gothelper/skill-backups`.

## 3. Aktualizace

Novou verzi ti Gothelper nabídne kartou, vymění se po kliknutí a při potížích vrátí předchozí ([podrobnosti a nastavení](docs/aktualizace.md)). Kvůli tomu se jednou denně zeptá GitHubu, jestli něco vyšlo; jde to vypnout.

Ručně: ukonči Gothelper z nabídky, rozbal nový ZIP přes jeho složku a znovu spusť `connect.py install`. Aplikace a konektor musí mít stejnou verzi. Nastavení a questy zůstanou v `%LOCALAPPDATA%\Gothelper`.

## 4. Odinstalace

Zavření okna hooky neodstraní. Ve složce, kde jsi konektor instaloval, spusť:

```bash
# WSL
python3 ~/.gothelper/connect.py uninstall
# Windows
py -3 "$HOME\.gothelper\connect.py" uninstall
```

Pokud jsi instaloval s `--global`, přidej `--global`. Příkaz odebere jen hooky, stavový řádek a záznam MCP od Gothelperu. Pak Gothelper ukonči a smaž jeho složku. Tvoje data zůstanou v `~/.gothelper` a `%LOCALAPPDATA%\Gothelper`, dokud je nesmažeš; jsou tam i questy.

## Známá omezení alfy

- Většina dokumentace, průvodce nastavením a pokyny pro Clauda jsou česky.
- Část propojení stojí na neoficiálním chování Claude Code, takže ho jeho aktualizace může rozbít.
- Vestavěný terminál, pomocníci na pozadí a webový pult potřebují WSL.
- Program nemá podpis pro Windows (code signing), takže SmartScreen může varovat.

## Zpětná vazba

[Založ issue](https://github.com/Maremic/gothelper/issues) s verzí z `BUILD.txt`, údajem Windows nebo WSL, krokem, co jsi čekal(a) a co se stalo. `python3 ~/.gothelper/connect.py pilot-report` vypíše krátký místní přehled a nic neodesílá. Vynech přepisy session, osobní cesty, zdrojový kód, klíče a snímky se soukromým obsahem. Bezpečnostní chyby hlas soukromě podle [SECURITY.md](https://github.com/Maremic/gothelper/blob/main/SECURITY.md).
