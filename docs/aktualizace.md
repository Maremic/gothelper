[English](en/updates.md) · **Čeština**

# Aktualizace Gothelperu

Gothelper si novou verzi najde sám, nabídne ji proužkem nahoře na obrazovce a po kliknutí se vymění. Když se nová verze nerozběhne, vrátí se předchozí.

## Co uvidíš

1. Proužek **„Je nová verze …“** s tlačítky **Aktualizovat** a **Tuhle vynechat**.
2. Po kliknutí na Aktualizovat se nová verze připraví na pozadí. Vymění se, až žádná session nepracuje a nečeká žádná karta.
   Nechceš-li čekat, klikni na **Vyměnit hned**: session poběží dál, jen rozepsané odpovědi v pultu nejdřív odešli.
3. Gothelper se na chvíli zavře a spustí znovu. Do minuty musí nová verze potvrdit, že běží, a konektor musí odpovědět na zkušební
   dotaz. Jinak se obojí vrátí a řekne ti proč. Vrácenou verzi už sám nenabízí. Jak to dopadlo, napíše zase proužek nahoře.

Nastavení, questy ani obrázky, které nová verze neobsahuje, se nemažou. Běžící session Claude Code dál používají konektor, se kterým
začaly; nový dostanou po otevření nové session.

## Nastavení

Nabídka u ikony vedle hodin: *Nastavení a nástroje → Nastavení → Aktualizace Gothelperu*. Je tam i **Zkontrolovat teď** (výsledek
se ukáže přímo pod ním, s fajfkou), **Vrátit předchozí verzi** a **Záznam aktualizací**. Soubor s nastavením je `%LOCALAPPDATA%\Gothelper\aktualizace.txt`:

| Řádek | Co dělá | Výchozí |
|---|---|---|
| `rezim` | `navrhnout` = proužek s nabídkou, `provadet` = vymění se sama, až bude klid, `vypnuto` = ani se neptá na novou verzi | `navrhnout` |
| `kontrola_h` | po kolika hodinách se podívat po nové verzi | `24` |
| `klid_min` | u `provadet`: kolik minut se nikdo nesmí dotknout myši ani klávesnice | `5` |
| `predbezne` | alfy a bety: `auto` = jen když už takovou máš, `ano`, `ne` | `auto` |
| `testy` | jen kopie z gitu: kontroly, které musí na GitHubu projít | `check, scan` |

## Odkud se nová verze bere

- **ZIP z GitHubu:** z [vydání](https://github.com/Maremic/gothelper/releases) tohoto projektu. Stažený soubor musí mít platný podpis
  autora; bez něj se nenainstaluje. Dotaz na GitHub jde ve výchozím nastavení jednou denně a neobsahuje nic o tobě, GitHub ale jako
  každý web vidí tvoji IP adresu. `rezim = vypnuto` ho vypne.
- **Placená kopie s Abyssou:** program se aktualizuje stejně, tvoje grafika zůstane. Nové obrázky postav jsou v novém ZIPu na itch.io.
- **Kopie nainstalovaná aplikací itch.io:** aktualizuje ji aplikace itch.io, Gothelper sám nic nestahuje.
- **Kopie z gitu** (`connect.py install-app`): bere hlavní větev, ale jen commit, na kterém na GitHubu prošly všechny kontroly z řádku
  `testy` a žádná jiná nespadla. Chybějící kontrola se nepočítá jako úspěch. Když nainstalovaná verze obsahuje práci, která v hlavní
  větvi není, aktualizace se nenabídne. Sestavuje se u tebe na počítači.

## Když se něco pokazí

- Co se dělo, je v `%LOCALAPPDATA%\Gothelper\aktualizace\aktualizace.log`.
- **Vypnul se počítač uprostřed výměny:** při dalším spuštění to Gothelper pozná a předchozí verzi vrátí.
- **Nová verze se nelíbí:** *Vrátit předchozí verzi* a pak v proužku nahoře **Vrátit**. Záloha zůstává do příští aktualizace.
- **Gothelper vůbec nenaběhne:** rozbal ZIP přes jeho složku ručně a spusť `connect.py install`. Data jsou jinde a nepřijdeš o ně.

## Jak to dělají ostatní

Výměnu odděleným procesem, zámek a návrat jsme převzali od [Velopacku](https://docs.velopack.io/integrating/overview), podepsaná vydání
od [WinSparkle](https://github.com/vslavik/winsparkle). Hotový balíček jsme nepoužili: Velopack při aktualizaci
[nahrazuje celou složku programu](https://docs.velopack.io/integrating/preserved-files), takže by placená kopie přišla o grafiku,
WinSparkle jen spustí instalátor, a konektor ve WSL nevymění ani jeden. Kopie z itch.io necháváme na
[aplikaci itch](https://itch.io/docs/itch/integrating/updates.html).

Jak se vydání podepisuje: [pilot-vydani.md](https://github.com/Maremic/gothelper/blob/main/docs/pilot-vydani.md).
