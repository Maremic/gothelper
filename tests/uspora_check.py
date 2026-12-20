"""Strážce tempa a úsporný režim (U1, connector/connect.py: pace, saving_check, saving_on/off), bez Abyssy a bez Claude.
Spuštění: python3 tests/uspora_check.py  → USPORA-OK. Běží v dočasné složce (vlastní HOME i most), nic jiného nemění.

Proč (rozhodnutí 14. 12. 2026): týdenní limit jednoho účtu došel za 4 dny. Tempo = spotřeba týdne / uplynulá část týdne;
nad prahem Abyssa úsporný režim navrhne nebo zapne, každou změnu zapíše a po vypnutí vrátí původní nastavení."""
import importlib.util
import json
import os
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent
tmp = Path(tempfile.mkdtemp())
os.environ["HOME"] = str(tmp / "home")
(tmp / "home").mkdir()
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
spec.loader.exec_module(connect)
root = tmp / "Gothelper" / "most"
root.mkdir(parents=True)
base = root.parent
now = 1_800_000_000
day = 86400


def check(ok, what):
    if not ok:
        raise SystemExit("uspora_check: " + what)


def limits(name, week, days_left):
    (root / ("limits-" + name + ".txt")).write_text("10.0\n%d\n%s\n%d\n/home/x/%s\n" % (now + 3600, week, now + days_left * day, name),
                                                   encoding="utf-8")


# Tempo: 38 % po 1,6 dne ≈ 1,66×; účet po resetu se nepočítá; začátek týdne (< min_hodin) bez tempa.
limits(".claude", 38, 7 - 1.6)
limits(".claude-firma", 50, -1)
found = connect.pace(root, now, 12)
check(found["tempo"] == 1.66, "tempo " + str(found))
check(len(found["ucty"]) == 1 and found["ucty"][0][3] > now, "kdy dojde " + str(found))
limits(".claude-firma", 5, 7 - 0.2)
check({u[0]: u[1] for u in connect.pace(root, now, 12)["ucty"]}["/home/x/.claude-firma"] is None, "na začátku týdne bez tempa")

# Výchozí režim „navrhnout“: nic nemění, tempo.txt = navrh.
(base / "pult-haiku").write_text("haiku", encoding="utf-8")
connect.ensure_text(base / "navazovani.txt", connect.CONTINUE_DEFAULT)
(base / "predavka.txt").write_text("# x\r\nrežim = připomenout\r\nkde = paměť\r\n", encoding="utf-8")
connect.saving_check(root, now)
tempo = (root / "tempo.txt").read_text(encoding="utf-8").split("\n")
check(tempo[0] == "1.66" and tempo[1] == "navrh", "tempo.txt " + str(tempo))
check((base / "pult-haiku").exists() and not connect.saving_state(root), "navrhnout nesmí nic měnit")

# provadet: zapne, zapíše zálohu a log, změní tři nastavení, workery na Sonnetu.
connect.setting_line(base / "uspora.txt", {"rezim"}, "rezim = provadet")
connect.saving_check(root, now)
check(connect.saving_state(root).get("jak") == "samo", "provadet má zapnout")
check(not (base / "pult-haiku").exists(), "Haiku vypnuto")
check("pokracovat_max = 2" in (base / "navazovani.txt").read_text(encoding="utf-8"), "pokracovat_max 2")
check("režim = ukázat\r\n" in (base / "predavka.txt").read_bytes().decode("utf-8"), "predavka ukázat (CRLF zachováno)")
check(connect.saving_worker_model(root) == "sonnet", "workery sonnet")
check((root / "tempo.txt").read_text(encoding="utf-8").split("\n")[1] == "zapnuto", "tempo.txt zapnuto")

# Uživatel mezitím ručně změnil predavka.txt → při vypnutí jeho volba zůstane, ostatní se vrátí.
connect.setting_line(base / "predavka.txt", {"režim"}, "režim = vypnuto")
limits(".claude", 10, 7 - 1.6)   # tempo spadne pod práh − 0,2 → samo vypne
connect.saving_check(root, now)
check(not connect.saving_state(root), "pod prahem má samo vypnout")
check((base / "pult-haiku").read_text(encoding="utf-8") == "haiku", "Haiku vráceno")
check("pokracovat_max = 5" in (base / "navazovani.txt").read_text(encoding="utf-8"), "pokracovat_max vráceno")
check("režim = vypnuto" in (base / "predavka.txt").read_text(encoding="utf-8"), "ruční změna zůstala")
check(connect.saving_worker_model(root) is None, "workery zpět na výchozí")
log = (base / "uspora.log").read_text(encoding="utf-8")
check("\tzapnuto\tsamo" in log and "\tnechano\tpredavka.txt" in log and "\tvypnuto\t" in log, "uspora.log:\n" + log)

# Ruční zapnutí samo nevypne ani pod prahem.
connect.saving_on(root, "rucne")
connect.saving_check(root, now)
check(connect.saving_state(root).get("jak") == "rucne", "ruční zapnutí zůstává")
check(connect.saving_off(root, "rucne") and not connect.saving_state(root), "ruční vypnutí")
# Soubor predavka.txt bez řádku režim: po vypnutí se řádek zase odebere.
(base / "predavka.txt").write_text("kde = paměť\n", encoding="utf-8")
connect.saving_on(root, "rucne")
connect.saving_off(root, "rucne")
check((base / "predavka.txt").read_text(encoding="utf-8") == "kde = paměť\n", "chybějící řádek se vrátí jako chybějící")
print("USPORA-OK")
