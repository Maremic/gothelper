# Abyssa na více počítačích (etapa 1: společný přehled, jen ke čtení)

Pult ukáže i session a questy z tvých dalších počítačů, na ploše i v mobilu. Nic se tam odsud nedá spustit ani změnit.
Plán a další etapy: [plan-vice-zarizeni.md](plan-vice-zarizeni.md). Kód `windows/Zarizeni.cs` a `windows/WebPult.cs`,
test `tests/webovy_pult_check.py`. Základ (Tailscale, webový pult): [webovy-pult.md](webovy-pult.md).

**Stav:** vyzkoušeno se dvěma zkušebními servery na jednom PC, kde hlavičky od Tailscale nahrazovala předávka.
Se skutečným Tailscale a se dvěma PC zatím nevyzkoušeno.

## Pořadí zapojení (na něm záleží)
Přihlašovací jméno je na všech tvých zařízeních stejné. Dokud pult rozlišuje jen je, smělo by druhé PC totéž co mobil,
i psát do terminálu. Proto nejdřív práva, pak teprve druhý počítač:

1. V pravidlech Tailscale dej mobilu právo `ovladat` a každému PC právo `cist`:
   ```json
   "grants": [
     {"src": ["mobil"], "dst": ["prace", "doma"], "ip": ["tcp:443"],
      "app": {"maremic.github.io/cap/gothelper": [{"prava": ["ovladat"]}]}},
     {"src": ["prace", "doma"], "dst": ["prace", "doma"], "ip": ["tcp:443"],
      "app": {"maremic.github.io/cap/gothelper": [{"prava": ["cist"]}]}}
   ]
   ```
   `mobil`, `prace` a `doma` jsou jména adres z části `hosts`. Zkontroluj, že stejné právo nedává i jiné, širší pravidlo.
2. Serve musí práva předávat (Tailscale 1.92 a novější):
   `tailscale serve --bg --accept-app-caps=maremic.github.io/cap/gothelper 127.0.0.1:47390`
3. Ve `webovy-pult.txt` na každém PC:
   ```
   spojeni=zapnuto
   nazev=Doma
   barva=ruzova
   pocitace=https://prace.sit.ts.net
   ```
4. Zkontroluj mobil. Bez práva `ovladat` ho pult po zapnutí spojení odmítne.

## Nastavení
- `spojeni=vypnuto` (výchozí) | `zapnuto`: vydávat přehled ostatním a ptát se jich. Zapnutí vždy vynutí práva podle zařízení.
- `prava=login` (výchozí) | `zarizeni`: práva podle zařízení i bez spojení.
- `pocitace=`: adresy ostatních PC, jen `https://….ts.net`, nejvýš 8. Stejný seznam určuje, která stránka smí přehled číst.
- `nazev=`, `barva=` (fialova, modra, zelena, zluta, ruzova, tyrkysova): štítek tohoto PC.

## Co odchází na druhé PC
Název PC, počet čekajících, u session název, složka, stav a čas, u otevřených questů číslo a text. Bez zadání, odpovědí,
terminálu, zpráv a chyb z produkce. Čtení i odmítnutí jsou ve `webovy-pult-log.tsv` s adresou zařízení, nejvýš jednou za 10 minut.

## Když něco nejde
- „Tohle zařízení nemá v pravidlech Tailscale žádné právo“: chybí krok 1 nebo `--accept-app-caps` v kroku 2.
- „neodpovídá“ v mobilu: PC je vypnuté, nebo má vypnuté spojení či chybí adresa téhle stránky v jeho `pocitace=`.
- Zešedlé řádky jsou poslední známý stav, čas je nahoře u počítače. V telefonu se ukládají jen názvy a adresy počítačů.
