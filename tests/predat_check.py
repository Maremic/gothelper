"""Předat do běžící session (U3, connector/connect.py: handoff, handoff_in_session, continue_new), bez Abyssy a bez Claude.
Spuštění: python3 tests/predat_check.py  → PREDAT-OK. Běží v dočasné složce (vlastní HOME i most), nic jiného nemění.

Proč (rozhodnutí 14. 12. 2026, šetření kreditů): dřív Předat vždy pouštěl kopii session (--fork-session), která celou konverzaci
načetla znovu bez cache (~2,6 $). Teď výzva jde do běžící session, ta zavolá mcp__gothelper__continue; kopie jen jako záloha."""
import importlib.util
import os
import tempfile
import threading
import time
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
key = "a" * 32
(root / ("session-" + key + ".txt")).write_text("\n".join(["x", "x", "projekt", "zadání", "", str(tmp), "sid-1", "", "", "Název"]) + "\n",
                                               encoding="utf-8")
connect.own_session_key = lambda: key
forks = []
connect.subprocess.run = lambda *a, **k: forks.append(a) or (_ for _ in ()).throw(OSError("kopie"))


def check(ok, what):
    if not ok:
        raise SystemExit("predat_check: " + what)


# 1) Session běží: výzva dorazí, session zavolá mcp__gothelper__continue → předávka hotová, žádná kopie, žádný continue- návrh.
sent = []


def fake_deliver(k, text, priority=None):
    sent.append(text)
    # Jako by session za chvíli zavolala nástroj mcp__gothelper__continue (MCP server běží v jiném procesu, stejný most).
    threading.Timer(0.3, lambda: sent.append(connect.continue_new(root, {"handoff": "Cíl: test. " * 10}, {"online": True}))).start()


connect.deliver = fake_deliver
connect.handoff(root, key)
marker = (root / ("handoff-" + key + ".txt")).read_text(encoding="utf-8").split("\n")
check(marker[0] == "ready" and Path(marker[1]).read_text(encoding="utf-8").startswith("Cíl: test."), "předávka ze session: " + str(marker))
check("continue" in sent[0], "výzva neříká mcp__gothelper__continue")
check(not forks, "pustila se kopie, i když session předávku napsala")
check(not (root / ("continue-" + key + ".txt")).exists(), "Předat nemá zakládat druhý návrh continue-")
check(not (root / ("predat-" + key + ".txt")).exists(), "značka predat- zůstala")
check("navazuji v nové session" in sent[1][0], "odpověď nástroje: " + sent[1][0])

# 2) Session neběží (deliver selže) → záloha kopií (zde podstrčená kopie selže → failed).
def no_box(k, text, priority=None):
    raise ValueError("session nemá schránku zpráv")


connect.deliver = no_box
connect.handoff(root, key)
check(len(forks) == 1, "bez schránky se měla pustit kopie")
check((root / ("handoff-" + key + ".txt")).read_text(encoding="utf-8").startswith("failed"), "kopie selhala → failed")

# 3) Nastavení predat = kopie → výzva se vůbec neposílá.
settings = root.parent / "navazovani.txt"
settings.write_text(settings.read_text(encoding="utf-8").replace("predat = session", "predat = kopie"), encoding="utf-8")
sent.clear()
connect.deliver = fake_deliver
connect.handoff(root, key)
check(not sent and len(forks) == 2, "predat = kopie má jít rovnou kopií")

# 4) Běžné mcp__gothelper__continue (bez Předat) dál zakládá continue- návrh.
connect.continue_new(root, {"handoff": "Cíl: jiný. " * 10}, {"online": True})
check((root / ("continue-" + key + ".txt")).exists(), "mcp__gothelper__continue bez Předat má založit continue-")
log = (root.parent / "navazovani.log").read_text(encoding="utf-8")
check("\tpredat\t" in log and "\tpredat-hotovo\t" in log, "záznam v navazovani.log")
print("PREDAT-OK")
