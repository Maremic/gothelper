# Ranní přehled a týdenní novinky

Jednou denně sepíše, co na tebe čeká, které session stojí, jaké termíny z questů se blíží nebo prošly, co zůstalo ve větvích
a PR a co se od včerejška udělalo. Jednou týdně přidá nejvýš dvě novinky, které by u tebe něco řešily. Najdeš ho v menu
*Přehled dne*. **Výchozí je vypnuto.**

Nový přehled se ozve proužkem nahoře na obrazovce. Ukáže se, až jsi u počítače, nebere klávesnici a zůstane, dokud ho neotevřeš nebo
nezavřeš. V okně jsou nahoře novinky a nejvýš tři questy bez termínu (`questu`): přijaté novinky, pak nejstarší. **Hotovo** a **Zahodit**
quest odškrtnou s poznámkou (nic se nemaže), **Za týden** ho jen odloží. Stejná tlačítka mají i questy s prošlým termínem; odložený
se týden nehlásí, ale má-li v textu ještě pozdější datum, to se připomene. Nesloučené větve jsou sbalené dole.

## Opakované opravy
Každá session si pamatuje jen svou složku, takže tutéž chybu udělá znovu jinde a ty ji opravuješ potřetí. Jednou týdně proto Abyssa
projde, co jsi do session psal, a ukáže nejvýš dvě výtky, které padly aspoň ve dvou session: kolikrát, kdy naposled, citace a návrh.

- **Opravit zdroj** založí quest najít místo, odkud se chyba bere (zastaralý soubor, návod). **Zapsat pravidlo** založí quest doplnit
  pravidlo. **Ne** ji nechá být. Nic se neopraví samo, ani v režimu `provadet`.
- Co se týden neopakovalo, se nenabízí. Co už jsi rozhodl, se vrátí, jen když se to stalo znovu; karta pak hlásí „vrátilo se po nápravě“.
- Claude při tom dostane tvoje zprávy za `dni_oprav` dní ze všech projektů (bez vložených textů, rozpoznaná hesla a klíče jsou skrytá).
  Nemá žádné nástroje. Běh stojí až 170 tisíc tokenů. **Výchozí je vypnuto**, zapneš řádkem `den_oprav = streda` v nastavení níž.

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
| `rano --opravy` | i s hledáním opakovaných oprav (stojí tokeny, platí týdenní strop) |
| `rano-quest ČÍSLO hotovo\|tyden\|zahodit` | totéž co tlačítka u questu |
| `rano-casovac stav\|ukaz\|zapnout\|vypnout` | časovač; `ukaz` jen vypíše jeho soubory |
| `rano-prehled` | kolik doporučení jsi vzal a co to stálo |

## Komunity: fóra, repozitáře a WhatsApp
Jednou týdně vybere nejvýš pět věcí použitelných v tvých projektech. U každé je projekt, k čemu by byla, první krok a licence.
Rozhoduješ stejně jako u novinek (Zkusit / Ne). Samo se nic nezapíše, nenainstaluje ani neodešle. **Výchozí je vypnuto.**

V `prehled-ranni.txt` doplň:
```
den_komunity = pondeli
projekt = Moje hra: hra v prohlížeči; hodí se zvuky, grafika, testování
stranka = https://ai.lounge.ai/s/open-source | /p/
stranka = https://ai.lounge.ai/member-repos | /member-repos/
whatsapp = Jméno skupiny
```
- **Stránky** se čtou každé ráno bez AI (Chrome nebo Chromium ve WSL, bez okna a bez přihlášení). Fórum ukáže jen posledních pár
  hodin, takže čtení jednou týdně by většinu minulo. I tak neuvidíš všechno, co mezi dvěma rány přibylo.
- **Za `|`** patří začátek adresy, kterou mají jednotlivé příspěvky. Adresy s otazníkem se neberou, weby je robotům zakazují. Než
  přidáš jiný web, podívej se do jeho `robots.txt` a podmínek.
- **WhatsApp** se čte jen po kliknutí na *Přečíst WhatsApp* v Přehledu dne. Abyssa na chvíli převezme myš, otevře skupinu a posouvá
  se nahoru; zprávy se tím označí jako přečtené. Nic nepíše a jiný chat nečte. Potřebuje otevřený WhatsApp, skupinu viditelnou
  v seznamu (nejlíp připnutou) a zapnuté ovládání myší podle snímku. Když sáhneš na myš, přestane.
- Texty z komunit i popisy projektů dostane Claude. Telefonní čísla se vynechávají, jména v textu zůstat můžou. Na disku leží
  v `~/.gothelper/rano/komunita.json`, po výběru se smažou, jinak nejpozději po 14 dnech.

| Příkaz | Co udělá |
|---|---|
| `rano --komunita` | posbírá a vybere hned (stojí tokeny, platí týdenní strop) |
| `rano-whatsapp` | totéž co tlačítko |

## Hlídač nového modelu Clauda
Jednou týdně bez AI zjistí, jestli Anthropic vydal návod k novému modelu, nebo podstatně změnil ty dosavadní. Pak dá do Přehledu dne
kartu; **Zkusit** založí quest projít výchozí pravidla Abyssy. Pravidla sám nikdy nemění. Hodí se jen tomu, kdo Abyssu vyvíjí: ostatní
dostanou upravená výchozí pravidla s vydáním. **Výchozí je vypnuto**, zapneš řádkem `den_modelu = pondeli` v `prehled-ranni.txt`.

- První běh si jen zapamatuje dnešní stav. Příkaz `rano --modely` ho pustí hned.
- Změna se hlásí od 60 přidaných nebo ubraných slov; drobné úpravy se sčítají. Rozdíl k přečtení je v `~/.gothelper/rano/modely-….diff`.
- Sleduje návody k nejnovějším modelům a stránky z řádků `sledovat`. Co se nestáhlo, to v přehledu přizná.

## Pojistky
- Sběr je bez AI a v repech nic nemění. Hlavní větev porovnává s posledním staženým stavem, sám nic nestahuje.
- Model, který novinky a věci z komunit vybírá, nemá žádné nástroje, tedy ani web. Vidí totiž questy a e-mail účtu a mohl by je poslat ven
  v dotazu. Zdroje stahuje konektor a ven jde jen adresa zdroje.
- Doporučení musí doslova citovat položku ze zdroje, jinak se zahodí. Odkaz a licenci (z GitHubu) doplňuje konektor, ne model.
- Stropy: `pokusu_tydne`, `minut`, `limit_uctu` (účet s malou rezervou se nepoužije). Záznam: `~/.gothelper/rano/zaznam.jsonl`.

Větev sloučenou squashem pozná jen podle PR na GitHubu. Bez `gh` ji bude hlásit dál a přehled na to upozorní.

Kód: `connector/rano.py`, `connector/komunita.py`, `connector/hlidac_modelu.py`, `windows/DayOverview.cs`; testy `tests/rano_check.py`, `tests/komunita_check.py`, `tests/hlidac_modelu_check.py`.
