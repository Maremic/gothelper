# Ranní přehled a týdenní novinky

Jednou denně sepíše, co na tebe čeká, které session stojí, jaké termíny z questů se blíží nebo prošly, co zůstalo ve větvích
a PR a co se od včerejška udělalo. Jednou týdně přidá nejvýš dvě novinky, které by u tebe něco řešily. Najdeš ho v menu
*Přehled dne*. **Výchozí je vypnuto.**

Nový přehled se ozve proužkem nahoře na obrazovce. Ukáže se, až jsi u počítače, nebere klávesnici a zůstane, dokud ho neotevřeš nebo
nezavřeš. V okně jsou nahoře novinky a nejvýš tři questy bez termínu (`questu`): přijaté novinky, pak nejstarší. **Hotovo** a **Zahodit**
quest odškrtnou s poznámkou (nic se nemaže), **Za týden** ho jen odloží. Stejná tlačítka mají i questy s prošlým termínem; odložený
se týden nehlásí, ale má-li v textu ještě pozdější datum, to se připomene. Nesloučené větve jsou sbalené dole.

## Zapnutí
1. V `%LOCALAPPDATA%\Gothelper\prehled-ranni.txt` nastav `rezim` (soubor vznikne při prvním `connect.py rano`):
   - `navrhnout`: přehled sám, novinky s tlačítky Zkusit / Ne,
   - `provadet`: novinky se rovnou zapíšou do questů. Nic dalšího samo nedělá.
2. `python3 ~/.gothelper/connect.py rano-casovac zapnout`. Potřebuje systemd ve WSL. Zmeškaný běh se dožene po startu WSL.

Vypnutí: `rezim = vypnuto`, nebo `rano-casovac vypnout` (smaže i soubory časovače).

| Příkaz | Co udělá |
|---|---|
| `rano` | přehled teď, uloží se do Přehledu dne |
| `rano --vypis` | jen vypíše |
| `rano --novinky` | i s výběrem novinek (stojí tokeny, platí týdenní strop) |
| `rano-quest ČÍSLO hotovo\|tyden\|zahodit` | totéž co tlačítka u questu |
| `rano-casovac stav\|ukaz\|zapnout\|vypnout` | časovač; `ukaz` jen vypíše jeho soubory |
| `rano-prehled` | kolik doporučení jsi vzal a co to stálo |

## Pojistky
- Sběr je bez AI a v repech nic nemění. Hlavní větev porovnává s posledním staženým stavem, sám nic nestahuje.
- Model, který novinky vybírá, nemá žádné nástroje, tedy ani web. Vidí totiž questy a e-mail účtu a mohl by je poslat ven
  v dotazu. Zdroje stahuje konektor a ven jde jen adresa zdroje.
- Doporučení musí doslova citovat položku ze zdroje, jinak se zahodí. Odkaz doplňuje konektor, ne model.
- Stropy: `pokusu_tydne`, `minut`, `limit_uctu` (účet s malou rezervou se nepoužije). Záznam: `~/.gothelper/rano/zaznam.jsonl`.

Větev sloučenou squashem pozná jen podle PR na GitHubu. Bez `gh` ji bude hlásit dál a přehled na to upozorní.

Kód: `connector/rano.py`, `windows/DayOverview.cs`; test `tests/rano_check.py`.
