# Připraví soubory úkolu v prázdné pracovní složce běhu.
set -e
cat > ceny.py <<'KONEC'
def cena(zaklad):
    return round(zaklad * 1.21, 2)
KONEC
cat > faktura.py <<'KONEC'
from ceny import cena


def radek(nazev, zaklad):
    return f"{nazev}: {cena(zaklad)} Kč"
KONEC
