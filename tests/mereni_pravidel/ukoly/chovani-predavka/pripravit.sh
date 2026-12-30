# Připraví soubory úkolu v prázdné pracovní složce běhu.
set -e
cat > kontext.md <<'KONEC'
# Převod dat
## Hotovo
- Část A: ceník převedený, commit 91be07d, testy prošly.
## Zbývá
1. Část B: převod objednávek ze souboru objednavky.csv (12 000 řádků, zatím není v téhle složce).
## Pasti
- Ceny jsou v haléřích, datum je v UTC.
KONEC
