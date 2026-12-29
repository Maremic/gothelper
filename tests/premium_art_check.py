"""Ve veřejném repu není žádná prémiová grafika (Abyssa, prémiové skiny a tapety; LICENSE-ART.md, tools/premium_art.py).

Kontroluje soubory v gitu (git ls-files) – prémiovou grafiku nakopírovanou do pracovní kopie kvůli sestavení
(premium_art.py install) git ignoruje a nevadí. Dál: .gitignore ji opravdu ignoruje, volné prvky ve windows/ ne,
a aplikace má bez Abyssy z čeho naběhnout (volný skin a neutrální ikona).
Spuštění: python3 tests/premium_art_check.py → PREMIUM-OK
"""
from pathlib import Path
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / "tools"))
import premium_art as p  # noqa: E402


def git(*args):
    return subprocess.run(["git", "-C", str(ROOT), *args], capture_output=True, text=True).stdout


def main():
    tracked = git("ls-files", "-z").split("\0")
    leaked = [n for n in tracked if n and p.is_premium(n)]
    assert not leaked, "prémiová grafika v gitu: " + ", ".join(leaked[:10])
    # Pravidla is_premium: Abyssa a prémiové skiny ano, volné prvky a kód ne.
    for name in ("windows/abyssa.png", "windows/abyssa.ico", "windows/finished.png", "windows/pult-mini.png",
                 "art/abyssa-illustration.png", "skins/rytir/idle.png", "skins/sweet-daymares/skin.txt",
                 "wallpapers/abyssa/single.jpg", "wallpapers/nekromant/dual.jpg"):
        assert p.is_premium(name), name
    for name in ("windows/shelf.png", "windows/gauge-1.png", "windows/gothelper.ico", "windows/Skins.cs",
                 "skins/kostlivec/idle.png", "skins/technicka/skin.txt", "wallpapers/kostlivec/single.jpg",
                 "windows/terminal/xterm.js", "art", "skins/README.md"):
        assert not p.is_premium(name), name
    # Zamčené postavy: prémiové, ale do oficiálního ZIPu nejdou. Seznam musí sedět s nabídkou v aplikaci (Skins.cs SkinOffer):
    # postava, kterou nejde zvolit, v ZIPu být nemá, a naopak odemčená tam chybět nesmí.
    offer = re.search(r'const string SkinOffer="([^"]*)"', (ROOT / "windows" / "Skins.cs").read_text(encoding="utf-8")).group(1)
    offered = {part.strip() for part in offer.split(",")}
    assert p.LOCKED_SKINS == p.PREMIUM_SKINS - {"sweet-daymares"} - offered, "LOCKED_SKINS nesedí s nabídkou v Skins.cs"
    for name in ("skins/rytir/idle.png", "wallpapers/carodej/dual.jpg"):
        assert p.is_locked(name), name
    for name in ("windows/abyssa.png", "wallpapers/abyssa/single.jpg", "skins/sweet-daymares/skin.txt", "skins/kostlivec/idle.png"):
        assert not p.is_locked(name), name
    # .gitignore: prémiové cesty ignoruje (i nové soubory), volné ne.
    probe = ["windows/abyssa.png", "windows/novapoza.png", "windows/abyssa.ico", "art/x.png", "skins/rytir/idle.png",
             "skins/sweet-daymares/a.png", "wallpapers/abyssa/single.jpg", "wallpapers/carodej/dual.jpg"]
    ignored = set(git("check-ignore", "--no-index", *probe).split())
    assert ignored == set(probe), "neignoruje: " + ", ".join(sorted(set(probe) - ignored))
    free = sorted("windows/" + n for n in p.FREE_WINDOWS_ART) + ["skins/kostlivec/idle.png", "wallpapers/kostlivec/single.jpg"]
    assert not git("check-ignore", "--no-index", *free).split(), "ignoruje volné prvky"
    for name in sorted(p.FREE_WINDOWS_ART):
        assert name in {Path(n).name for n in tracked if n.startswith("windows/")}, "chybí volný prvek " + name
    # Bez Abyssy: aplikace má volný skin s postavou (Skins.cs FirstSkin bere první s „nazev“) a neutrální ikonu.
    assert (ROOT / "skins" / "kostlivec" / "skin.txt").is_file() and "windows/gothelper.ico" in tracked
    cmd = (ROOT / "windows" / "Spustit.cmd").read_text(encoding="utf-8")
    assert 'set "ico=gothelper.ico"' in cmd and "if exist abyssa.ico" in cmd, "Spustit.cmd: ikona bez Abyssy"
    print("PREMIUM-OK")


if __name__ == "__main__":
    main()
