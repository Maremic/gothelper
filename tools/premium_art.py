"""Prémiová grafika Gothelperu: co do veřejného repa nepatří a odkud ji vezme oficiální sestavení.

Proč (rozhodnutí 20. 12. 2026): kód je zdarma (Apache-2.0) a ze zdrojáků si každý sestaví funkční Gothelper s volnými
skiny (kostlivec, technická verze; CC BY 4.0). Postava Abyssa a prémiové skiny (čaroděj, čarodějnice, nekromantka,
rytíř) jsou placené – jen v oficiálním sestavení, pod licencí LICENSE-ART.md. Leží mimo repo ve složce, kterou
určí proměnná prostředí GOTHELPER_PREMIUM_DIR (stejná struktura cest jako v repu: windows/abyssa.png, skins/rytir/…).

Tenhle soubor je jediné místo, které říká, co je prémiové. Čtou ho tools/package_abyssa.py (oficiální ZIP),
connector/connect.py install-app a testy (tests/premium_art_check.py: ve veřejném stromu nesmí být nic prémiového).

Použití:
  python3 tools/premium_art.py list              vypíše prémiové soubory, které jsou teď v repu (má být prázdné)
  python3 tools/premium_art.py install [složka]  nakopíruje prémiovou grafiku do pracovní kopie (git ji ignoruje),
                                                 ať jde Spustit.cmd sestavit a spustit s Abyssou; složka = GOTHELPER_PREMIUM_DIR
  python3 tools/premium_art.py move <složka>     přesune prémiové soubory z repa do složky (kopie, kontrola SHA-256,
                                                 teprve pak smazání v repu); použito jednou při oddělení
"""
import hashlib
import os
from pathlib import Path
import shutil
import sys

ENV = "GOTHELPER_PREMIUM_DIR"

# Skiny a tapety placených postav (složky skins/<id>/ a wallpapers/<id>/). sweet-daymares = volitelné pózy Abyssy.
PREMIUM_SKINS = frozenset({"carodej", "carodejnice", "nekromant", "rytir", "sweet-daymares"})
PREMIUM_WALLPAPERS = frozenset({"abyssa", "carodej", "carodejnice", "nekromant", "rytir"})

# Postavy, které jsou v aplikaci zamčené (nejdou zvolit, windows/Skins.cs SkinOffer), a proto se do oficiálního ZIPu
# nebalí ani s tapetami (rozhodnutí 29. 12. 2026: kupující by je ve složce našel, ale nemohl použít). Prémiové zůstávají,
# do veřejného repa dál nesmí. Až se některá odemkne v SkinOffer, vyškrtni ji i tady (hlídá tests/premium_art_check.py).
LOCKED_SKINS = frozenset({"carodej", "carodejnice", "nekromant", "rytir"})

# Obrázky ve windows/, které nejsou postavou Abyssy (ozdoby, lucerny, karty, polička) – zůstávají volné (CC BY 4.0).
# Všechny ostatní windows/*.png jsou Abyssa (pózy, karty s ní, vykukující hlava, chobotnička…) a ikona abyssa.ico.
FREE_WINDOWS_ART = frozenset({
    "shelf.png", "curios.png", "gauge-1.png", "gauge-2.png", "gauge-3.png", "karta-ramec.png",
    "pult-roh.png", "pult-prouzek.png", "pult-pecet.png", "terminal-corner.png", "session-scroll.png",
})


def is_premium(name):
    """True pro cestu v repu (s lomítky, relativní ke kořeni), která patří do prémiové grafiky."""
    parts = name.replace("\\", "/").split("/")
    if parts[0] == "art" and len(parts) > 1:
        return True
    if parts[0] == "skins" and len(parts) > 2:
        return parts[1].lower() in PREMIUM_SKINS
    if parts[0] == "wallpapers" and len(parts) > 2:
        return parts[1].lower() in PREMIUM_WALLPAPERS
    if parts[0] == "windows" and len(parts) == 2:
        low = parts[1].lower()
        return low == "abyssa.ico" or (low.endswith(".png") and low not in FREE_WINDOWS_ART)
    return False


def is_locked(name):
    """True pro soubor zamčené postavy (její skin nebo tapeta): do oficiálního ZIPu nejde."""
    parts = name.replace("\\", "/").split("/")
    return parts[0] in ("skins", "wallpapers") and len(parts) > 2 and parts[1].lower() in LOCKED_SKINS


def premium_dir(given=None):
    """Složka s prémiovou grafikou: argument, jinak GOTHELPER_PREMIUM_DIR; None, když není zadaná."""
    value = given or os.environ.get(ENV, "")
    return Path(value).expanduser() if value else None


def premium_files(folder):
    """Prémiové soubory ve složce (relativní cesty s lomítky), seřazené. Jiné soubory (README, licence) se přeskočí."""
    folder = Path(folder)
    found = []
    for path in sorted(folder.rglob("*")):
        if path.is_file() and not path.is_symlink():
            name = path.relative_to(folder).as_posix()
            if is_premium(name):
                found.append(name)
    return found


def sha256(path):
    digest = hashlib.sha256()
    with open(path, "rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def move(root, target):
    """Kopie prémiových souborů z repa do target (zachová cesty), ověří SHA-256 a teprve pak je v repu smaže.
    Vrací seznam (cesta, sha256). Existující jiný soubor v cíli = chyba (nic nepřepisuje)."""
    root, target = Path(root), Path(target)
    moved = []
    for name in premium_files(root):
        source, dest = root / name, target / name
        digest = sha256(source)
        if dest.exists():
            if sha256(dest) != digest:
                raise SystemExit("V cíli už je jiný soubor: " + str(dest))
        else:
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(source, dest)
            if sha256(dest) != digest:
                raise SystemExit("Kopie nesedí: " + str(dest))
        moved.append((name, digest))
    for name, _ in moved:
        (root / name).unlink()
    return moved


def install(root, folder):
    """Nakopíruje prémiovou grafiku do pracovní kopie (soubory jsou v .gitignore). Vrací počet souborů."""
    files = premium_files(folder)
    for name in files:
        dest = Path(root) / name
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(Path(folder) / name, dest)
    return len(files)


def main(argv):
    root = Path(__file__).resolve().parents[1]
    command = argv[1] if len(argv) > 1 else "list"
    if command == "list":
        for name in premium_files(root):
            print(name)
    elif command == "install":
        folder = premium_dir(argv[2] if len(argv) > 2 else None)
        if folder is None or not folder.is_dir():
            raise SystemExit("Zadej složku s prémiovou grafikou (argument nebo " + ENV + ").")
        print("nakopírováno:", install(root, folder))
    elif command == "move" and len(argv) > 2:
        moved = move(root, Path(argv[2]).expanduser())
        print("přesunuto:", len(moved))
    else:
        raise SystemExit(__doc__)


if __name__ == "__main__":
    main(sys.argv)
