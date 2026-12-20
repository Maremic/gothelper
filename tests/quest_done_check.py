"""Kontrola odškrtnutí questu (connector/connect.py quest_done, nástroj mcp__gothelper__quest_done), bez Abyssy.
Spuštění: python3 tests/quest_done_check.py  → QUEST-DONE-OK. Běží v dočasné složce, nic jiného nemění.

Proč (uživatel 11. 12. 2026: „dokážeme questy odškrtávat přes session, co to dokončí?“): session smí odškrtnout jen jeden
jednoznačný quest; víc shod ani žádná nesmí nic změnit. Odškrtnutý řádek musí dál sedět na formát, který čte Quests.cs."""
import importlib.util
import sys
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
sys.argv = ["connect.py"]
spec.loader.exec_module(connect)

with tempfile.TemporaryDirectory() as tmp:
    root = Path(tmp) / "Gothelper" / "most"
    root.mkdir(parents=True)
    path = root.parent / "questy.md"
    path.write_text("# Questy – rychlé poznámky (Abyssa)\r\n\r\n"
                    "- [x] 2026-12-01 10:00 · Koordinátor hotový dřív\r\n"
                    "- [ ] 2026-12-11 13:20 · Pult/koordinátor: volba jen na kartě (Claude)\r\n"
                    "- [ ] 2026-12-11 13:30 · Pult: hlášky v pruhu (Claude)\r\n"
                    "- [ ] 2026-12-11 14:00 · zavolat Janě\r\n", encoding="utf-8")
    connect.quests(root)                # první čtení doplní id (quest:1…4); dál se soubor mění jen odškrtnutím
    assert "quest:4 · zavolat Janě\r\n" in path.read_bytes().decode("utf-8"), path.read_bytes()
    before = path.read_bytes()
    many = connect.quest_done(root, "pult")
    assert "Víc questů" in many and path.read_bytes() == before, many
    none = connect.quest_done(root, "nic takového")
    assert "Žádný" in none and path.read_bytes() == before, none
    done_already = connect.quest_done(root, "hotový dřív")   # odškrtnutý se znovu neodškrtává
    assert "Žádný" in done_already, done_already
    ok = connect.quest_done(root, "KOORDINATOR: volba")       # bez diakritiky a velikosti písmen
    assert ok.startswith("Odškrtnuto:"), ok
    by_time = connect.quest_done(root, "2026-12-11 14:00")
    assert by_time.startswith("Odškrtnuto:"), by_time
    text = path.read_bytes().decode("utf-8")
    assert "\r\n" in text and text.count("[x]") == 3 and text.count("[ ]") == 1, text
    states = {item[2].split(" (hotovo")[0]: item[0] for item in connect.quests(root)}
    assert states["Pult/koordinátor: volba jen na kartě (Claude)"] and not states["Pult: hlášky v pruhu (Claude)"], states
    assert states["zavolat Janě"], states
print("QUEST-DONE-OK")
