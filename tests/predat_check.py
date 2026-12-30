"""Předat do běžící session (U3, connector/connect.py: handoff, handoff_in_session, continue_new), bez Abyssy a bez Claude.
Spuštění: python3 tests/predat_check.py  → PREDAT-OK. Běží v dočasné složce (vlastní HOME i most), nic jiného nemění.

Proč (rozhodnutí 14. 12. 2026, šetření kreditů): dřív Předat vždy pouštěl kopii session (--fork-session), která celou konverzaci
načetla znovu bez cache (~2,6 $). Teď výzva jde do běžící session, ta zavolá mcp__gothelper__continue; kopie jen jako záloha."""
import importlib.util
import json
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
connect._language = "cs"   # jazyk předem: jeho zjištění pouští wslpath a počítalo by se jako kopie session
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

# 5) Session stojí na limitu účtu (28. 12. 2026): výzva se neposílá a kopie nepouští, předávka je hned z přepisu; bez volného
#    účtu srozumitelná chyba místo desetiminutového čekání. Po obnově limitu platí běžná cesta.
transcript = tmp / "limit.jsonl"


def on_limit(resets):
    transcript.write_text("\n".join(json.dumps(row) for row in [
        {"type": "user", "message": {"content": "Dodělej prosím přehled mezd"}},
        {"type": "assistant", "error": "rate_limit", "quotaLimits": {"resetsAt": resets}, "message": {"content": [{"type": "text", "text": "limit"}]}},
        {"type": "user", "isMeta": True, "message": {"content": "Klikl jsem v pultu na Předat"}},
        {"type": "assistant", "error": "rate_limit", "quotaLimits": {"resetsAt": resets}, "message": {"content": [{"type": "text", "text": "limit"}]}},
    ]) + "\n", encoding="utf-8")


(root / ("session-" + key + ".txt")).write_text("\n".join(["idle", "", "projekt", "zadání", "", str(tmp), "sid-1", "", str(transcript),
                                                           "Název", "", str(tmp / "home" / ".claude")]) + "\n", encoding="utf-8")
settings.write_text(settings.read_text(encoding="utf-8").replace("predat = kopie", "predat = session"), encoding="utf-8")
connect.deliver = lambda k, text, priority=None: sent.append(text) or no_box(k, text)
sent.clear()
marker = root / ("handoff-" + key + ".txt")
os.environ["CLAUDE_CONFIG_DIR"] = str(tmp / "home" / ".claude-druhy")
on_limit(time.time() + 3600)
connect.handoff(root, key)
state = marker.read_text(encoding="utf-8").split("\n")
check(state[0] == "ready" and "Dodělej prosím přehled mezd" in Path(state[1]).read_text(encoding="utf-8"), "předávka na limitu: " + str(state))
check(not sent and len(forks) == 2, "session na limitu nemá dostat výzvu ani kopii")
os.environ.pop("CLAUDE_CONFIG_DIR")
connect.handoff(root, key)
check(marker.read_text(encoding="utf-8").startswith("failed\nÚčet je na limitu"), "bez volného účtu má být důvod")
on_limit(time.time() - 60)
connect.handoff(root, key)
check(len(sent) == 1 and len(forks) == 3, "po obnově limitu má jít běžná cesta")
log = (root.parent / "navazovani.log").read_text(encoding="utf-8")
check("\tpredat\t" in log and "\tpredat-hotovo\t" in log, "záznam v navazovani.log")
print("PREDAT-OK")
