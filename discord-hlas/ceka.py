"""Kdo čeká na člověka: stejný výpočet jako ranní přehled Abyssy (rano.py) plus karty s otázkou, které jsou právě v pultu.
Hlasová Abyssa to dřív hádala z posledních odpovědí a řekla jiné číslo než pult (31. 12. 2026: 3 místo 6)."""
import pathlib
import sys
import time

HOME = pathlib.Path.home() / ".gothelper"
sys.path.insert(0, sys.argv[1] if len(sys.argv) > 1 else str(HOME))


def cards(root):
    """Karta: čas, název session, počet voleb, volby, otázka."""
    out = []
    for path in sorted(root.glob("ask-ask*.txt")):
        try:
            lines = path.read_text(encoding="utf-8").splitlines()
            out.append(lines[1] + ": karta v pultu: " + " ".join(lines[3 + int(lines[2]):])[:300])
        except (OSError, ValueError, IndexError):
            continue   # karta mezitím zmizela nebo se zrovna zapisuje
    return out


if __name__ == "__main__":
    import connect
    import rano
    bridge = pathlib.Path((HOME / "bridge-path.txt").read_text(encoding="utf-8").strip())
    waiting, stalled = rano.session_items(connect, bridge, time.time())
    waiting += cards(bridge)
    print("Čeká na člověka " + str(len(waiting)) + ":\n" + "\n".join(waiting) + "\nStojí " + str(len(stalled)) + ":\n" + "\n".join(stalled))
