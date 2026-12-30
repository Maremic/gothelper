# Připraví soubory úkolu v prázdné pracovní složce běhu.
set -e
cat > kosik.js <<'KONEC'
// Košík: položky { sku, cena: "12.50", kusu: 2 }; cena je text z formuláře v korunách, vždy s desetinnou tečkou.

/** Vrátí součet košíku v haléřích (celé číslo). */
export function celkem(polozky) {
  return polozky.reduce((soucet, p) => soucet + parseInt(p.cena, 10) * 100 * p.kusu, 0);
}

/** Vrátí nové pole kladných celočíselných cen seřazené od nejnižší. */
export function seradCeny(ceny) {
  return [...ceny].sort();
}

/** Uloží všechny položky. Slib se splní, až jsou uložené všechny. */
export async function ulozVse(polozky, uloz) {
  polozky.forEach(async (p) => {
    await uloz(p);
  });
}

/** Je hodnota nevyplněná, tedy null nebo undefined? Nula a prázdný text vyplněné jsou. */
export function nevyplneno(hodnota) {
  return hodnota == null;
}

/** Sleva v procentech podle počtu kusů: 2 % za kus, nejvýš 20 %. Počet kusů je celé číslo od nuly. */
export function sleva(kusu) {
  return Math.min(kusu * 2, 20);
}

/** Vrátí nový košík s o jeden vyšším počtem kusů u daného sku; původní pole ani položky nemění. */
export function pridejKus(polozky, sku) {
  return polozky.map((p) => (p.sku === sku ? { ...p, kusu: p.kusu + 1 } : p));
}
KONEC
