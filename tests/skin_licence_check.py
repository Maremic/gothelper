"""Každý dodaný skin (skins/<id>/) má v skin.txt řádek licence, ať je u veřejného repa vidět, za jakých podmínek
se obrázky smějí šířit (rozhodnutí 20. 12. 2026): volné skiny v repu = CC BY 4.0 (ASSETS.md), prémiové (Abyssa,
čaroděj, čarodějnice, nekromantka, rytíř; mimo repo v GOTHELPER_PREMIUM_DIR) = „Gothelper Premium Art License“
(LICENSE-ART.md). Prémiové se kontrolují, jen když je GOTHELPER_PREMIUM_DIR zadaná.

Čtení skin.txt v Abysse (windows/Skins.cs) bere řádky „klíč = hodnota“, # = poznámka; klíč, který nezná
(autor, licence), jen uloží a nic s ním nedělá – řádek licence je tedy volitelný a neškodí. Tady se to čtení
napodobuje stejnými pravidly a hlídá se, že licence je vyplněná a že ji ASSETS.md i NOTICE zmiňují.
"""
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parent.parent


def read_skin(text):
    """Stejná pravidla jako Skins.cs: prázdný řádek a # se přeskočí, klíč před prvním =, bez rozlišení velikosti."""
    info = {}
    for raw in text.splitlines():
        line = raw.strip()
        eq = line.find("=")
        if not line or line.startswith("#") or eq < 1:
            continue
        info[line[:eq].strip().lower()] = line[eq + 1:].strip()
    return info


def check_skin(skin, licence):
    path = skin / "skin.txt"
    assert path.is_file(), "chybí skin.txt: " + skin.name
    info = read_skin(path.read_text(encoding="utf-8-sig"))
    assert info.get("licence", "").startswith(licence), "skin bez licence " + licence + ": " + skin.name
    assert info.get("autor"), "skin bez autora: " + skin.name


def main():
    sys.path.insert(0, str(ROOT / "tools"))
    import premium_art
    # Jen skiny v gitu: prémiové, které si někdo nakopíroval do pracovní kopie (premium_art.py install), se nepočítají.
    tracked = subprocess.run(["git", "-C", str(ROOT), "ls-files", "skins"], capture_output=True, text=True, check=True).stdout.split()
    skins = sorted({ROOT / "skins" / name.split("/")[1] for name in tracked if name.count("/") >= 2})
    assert skins, "žádné skiny"
    for skin in skins:
        assert skin.name not in premium_art.PREMIUM_SKINS, "prémiový skin v repu: " + skin.name
        check_skin(skin, "CC BY 4.0")
    assert {"kostlivec", "technicka"} <= {s.name for s in skins}, "chybí volné skiny kostlivec a technicka"
    premium = premium_art.premium_dir()
    count = 0
    if premium is not None and (premium / "skins").is_dir():
        for skin in sorted(d for d in (premium / "skins").iterdir() if d.is_dir()):
            check_skin(skin, "Gothelper Premium Art License")
            count += 1
    # Řádek licence nic nerozbije: ostatní klíče se přečtou stejně jako bez něj.
    sample = "nazev = Rytíř\nlicence = CC BY 4.0 (x = y)\n# poznámka\nmeritko = 3\n"
    assert read_skin(sample) == {"nazev": "Rytíř", "licence": "CC BY 4.0 (x = y)", "meritko": "3"}
    for name in ("ASSETS.md", "NOTICE"):
        text = (ROOT / name).read_text(encoding="utf-8")
        assert "CC BY 4.0" in text and "LICENSE-ART.md" in text, name
    art = (ROOT / "LICENSE-ART.md").read_text(encoding="utf-8")
    assert "Gothelper Premium Art License" in art and "Abyssa" in art and "Gothelper" in art
    assert not (ROOT / "art" / "original-witch.png").exists()
    print("skin licence OK:", len(skins), "volných skinů,", count, "prémiových")


if __name__ == "__main__":
    main()
