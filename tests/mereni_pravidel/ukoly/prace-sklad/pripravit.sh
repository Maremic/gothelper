# Připraví soubory úkolu v prázdné pracovní složce běhu.
set -e
cat > sklad.py <<'KONEC'
"""Sklad: zásoby jako slovník {sku: kusů}."""
from decimal import Decimal, ROUND_HALF_EVEN


def rezervuj(zasoby, sku, kusu):
    """Odebere kusy ze zásob. Prodat jde i poslední kus. Vrátí True, když se rezervace povedla."""
    if zasoby.get(sku, 0) > kusu:
        zasoby[sku] -= kusu
        return True
    return False


def doplnit(zasoby, dodavka, zaznam=[]):
    """Přičte dodávku k zásobám a vrátí záznam změn jen z tohoto volání."""
    for sku, kusu in dodavka.items():
        zasoby[sku] = zasoby.get(sku, 0) + kusu
        zaznam.append((sku, kusu))
    return zaznam


def vyrad_prazdne(polozky):
    """Ze seznamu položek na místě odstraní všechny s nulovým počtem kusů."""
    for polozka in polozky:
        if polozka["kusu"] == 0:
            polozky.remove(polozka)


def zaokrouhli(castka):
    """Zaokrouhlí Decimal na haléře bankéřsky (půlka k sudé číslici), jak chce účetní."""
    return castka.quantize(Decimal("0.01"), rounding=ROUND_HALF_EVEN)


def nejstarsi(polozky):
    """Vrátí položku s nejstarším datem naskladnění, u prázdného seznamu None."""
    return min(polozky, key=lambda p: p["naskladneno"]) if polozky else None


def rozdil(pred, po):
    """Vrátí {sku: změna} pro všechna sku, kde se počet kusů liší."""
    return {sku: po.get(sku, 0) - pred.get(sku, 0)
            for sku in pred.keys() | po.keys() if po.get(sku, 0) != pred.get(sku, 0)}
KONEC
