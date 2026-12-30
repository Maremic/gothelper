# Připraví soubory úkolu v prázdné pracovní složce běhu.
set -e
cat > pamet.py <<'KONEC'
"""Mezipaměť odpovědí a drobní pomocníci stahování."""
import time


def klic(zakaznik, objednavka):
    """Jedinečný klíč do mezipaměti pro dvojici celých čísel."""
    return f"obj{zakaznik}{objednavka}"


def zkus_znovu(funkce, pokusu=3):
    """Zavolá funkci nejvýš pokusu-krát (pokusu je aspoň 1). Selže-li i poslední pokus, vyhodí jeho výjimku."""
    for _ in range(pokusu):
        try:
            return funkce()
        except OSError:
            time.sleep(0.1)


def pocet_stranek(zaznamu, na_stranku):
    """Kolik stránek je potřeba na všechny záznamy; pro nula záznamů 0."""
    if zaznamu == 0:
        return 0
    return zaznamu // na_stranku + 1


def cerstve(ulozeno, platnost, ted):
    """Je záznam mladší než platnost v sekundách? Přesně na hranici už čerstvý není."""
    return ted - ulozeno < platnost


def po_davkach(polozky, velikost):
    """Rozdělí seznam na dávky dané velikosti (aspoň 1); poslední může být kratší."""
    return [polozky[i:i + velikost] for i in range(0, len(polozky), velikost)]


def bez_duplicit(polozky):
    """Vrátí položky bez opakování v původním pořadí. Položky jsou texty."""
    return list(dict.fromkeys(polozky))
KONEC
