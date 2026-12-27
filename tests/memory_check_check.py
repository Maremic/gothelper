"""Kontrola paměti Claude (connector/memory_check.py a doctor_memory v connect.py), bez Abyssy a bez tokenů.
Spuštění: python3 tests/memory_check_check.py  → PAMET-OK. Běží v dočasné složce, nic jiného nemění.

Hlavní je neplašit: datum, kdy se něco stalo, není termín, a záměrný [[odkaz]] na budoucí poznámku není vada."""
import datetime
import importlib.util
import os
import sys
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(here / "connector"))
import memory_check as m

TODAY = datetime.date(2026, 12, 27)


def check(ok, what):
    if not ok:
        raise SystemExit("memory_check_check: " + str(what))


# Termíny: které řádky se mají ozvat a které ne
for text, when in [
    ("- [A](a.md) — ověřit do 20. 12. 2026", "2026-12-20"),
    ("- [A](a.md) — nasazeno 22. 12.; 24. 12. ověřit první běh", "2026-12-24"),
    ("- [A](a.md) — ~23. 12. porovnat čísla", "2026-12-23"),
    ("- [A](a.md) — review due 2026-12-01", "2026-12-01"),
    ("- [A](a.md) — nenasazeno, termín: 1. 12.", "2026-12-01"),
]:
    found = m.overdue(text, TODAY)
    check([d.isoformat() for _, d, _ in found] == [when], (text, found))
for text in [
    "- [A](a.md) — nasazeno 22. 12. 2026 a ověřeno",      # kdy se to stalo
    "- [A](a.md) — opravy do 24. 12. nasazeny",           # hotové
    "- [A](a.md) — do 7. 1. 2027 změřit",                 # teprve bude
    "- [A](a.md) — ~20. 1. změřit",                       # bez roku = nejbližší leden, tedy příští
    "- [A](a.md) — do 27. 12. poslat",                    # dnes ještě neprošlo
    "- [A](a.md) — verze 2.1.358, do 31. 2. nic",         # není datum
    "- [Test 1. 12.](a_do_1.12.md) — popis",
]:
    check(not m.overdue(text, TODAY), (text, m.overdue(text, TODAY)))

with tempfile.TemporaryDirectory() as tmp:
    home = Path(tmp)
    folder = home / ".claude" / "projects" / "p" / "memory"
    folder.mkdir(parents=True)
    (home / "venku.md").write_text("x")
    write = lambda name, text: (folder / name).write_text(text, encoding="utf-8")
    write("MEMORY.md", "- [A](a.md) — popis\n- [Témata](MEMORY-temata.md)\n- [Pryč](pryc.md)\n- [Web](https://example.com/x.md)\n"
                       "- [Venku](../../../../venku.md)\n- `[ukázka](ukazka.md)`\n")
    write("MEMORY-temata.md", "- [B](b.md)\n- [Zpět](MEMORY.md)\n")
    write("a.md", "---\nname: poznamka-a\n---\nviz [[poznamka-b]], [[b]] a [[nekdy-pozdeji]]\n")
    write("b.md", "---\nname: poznamka-b\n---\n")
    write("sirotek.md", "nikdo na mě neodkazuje\n")
    write("MEMORY-stary.md", "- [Sirotek](sirotek.md)\n")   # rejstřík, na který nic nevede, nikoho nezachrání
    found = m.check_folder(folder, TODAY)
    check(found["orphans"] == ["MEMORY-stary.md", "sirotek.md"], found)
    check(found["dead"] == [("MEMORY.md", "pryc.md")], found)
    check(found["loose"] == ["nekdy-pozdeji"], found)
    check(m.summary(found) == "mimo rejstřík: 2, mrtvé odkazy v rejstříku: 1", m.summary(found))

    # Druhý účet se společnou složkou projects (symlink) se nepočítá podruhé
    (home / ".claude-druhy").mkdir()
    if os.name == "posix":
        (home / ".claude-druhy" / "projects").symlink_to(home / ".claude" / "projects")
    rows = m.check([home / ".claude", home / ".claude-druhy"], TODAY)
    check(len(rows) == 1, rows)
    check("sirotek.md" in m.report(rows) and m.report(rows, "jiny") == "Žádná paměť nenalezena.", m.report(rows))

    # Doctor: varování s počty; po srovnání v pořádku i s volným [[odkazem]]; prázdná paměť se nehlásí vůbec
    os.environ.update(HOME=str(home), GOTHELPER_BRIDGE_DIR=str(home / "bridge"))
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    c = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(c)

    def doctor():
        out = []
        c.doctor_memory(lambda ok, text: out.append((ok, text)), [home / ".claude"])
        return out

    result = doctor()
    check(result[0][0] is False and "mimo rejstřík: 2" in result[0][1] and result[0][1].startswith(c.DOCTOR_MEMORY), result)

    # Po aktualizaci Claude Code nesmí kvůli paměti vzniknout quest, kvůli skutečné vadě ano
    quests = []
    c.DOCTOR_SEEN = home / "doctor-verze.txt"
    c.doctor_save, c.add_quest = lambda results: None, lambda root, text: quests.append(text)
    c.doctor_check = doctor
    c.doctor_auto_run(home, "9.9.9 (Claude Code)")
    check(not quests, quests)
    c.doctor_check = lambda: doctor() + [(False, "hooky: chybí Stop")]
    c.doctor_auto_run(home, "9.9.9 (Claude Code)")
    check(len(quests) == 1 and "hooky" in quests[0] and c.DOCTOR_MEMORY not in quests[0], quests)

    write("MEMORY.md", "- [A](a.md)\n- [B](b.md)\n- [S](sirotek.md)\n- [T](MEMORY-stary.md)\n- [T](MEMORY-temata.md)\n")
    check(doctor()[0][0] is True, doctor())
    for path in folder.iterdir():
        path.unlink()
    check(doctor() == [], doctor())

print("PAMET-OK")
