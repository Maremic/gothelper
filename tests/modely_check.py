"""Model workerů koordinátora (U2, connector/connect.py: model_settings, worker_model, sonnet_trouble, escalate_worker,
schedule_workers), bez Abyssy a bez Claude. Spuštění: python3 tests/modely_check.py → MODELY-OK. Dočasná složka.

Proč (rozhodnutí 14. 12. 2026): workery na Sonnetu šetří kredity, ale nesmí to stát kvalitu – selhaný, neúspěšný nebo
zaseknutý worker na Sonnetu jde znovu na Opusu (provadet sám, navrhnout jako návrh koordinátorovi)."""
import importlib.util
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
# Ať test nezávisí na tom, kolik paměti má počítač zrovna volné (hlídání paměti zkouší pamet_workeru_check.py).
connect.worker_room = lambda *_: ("vypnuto", None, "")
root = tmp / "Gothelper" / "most"
root.mkdir(parents=True)
coordinator = "c" * 32
agents, launched, stopped = {}, [], []


def check(ok, what):
    if not ok:
        raise SystemExit("modely_check: " + what)


def fake_launch(name, place, prompt, prepared=False, model=""):
    ident = "%06x" % (len(launched) + 1)
    launched.append((name, model, prompt))
    agents[ident] = {"state": "working", "sessionId": "sess-" + name, "cwd": str(place)}
    return ident, agents[ident]


connect.launch_worker = fake_launch
connect.stop_worker = stopped.append
settings = root.parent / "modely-workeru.txt"

# Výchozí nastavení: navrhnout, pochybnosti = opus.
rules = connect.model_settings(root)
check(rules["rezim"] == "navrhnout" and rules["pochybnosti"] == "opus" and "testy" in rules["sonnet"], "výchozí " + str(rules))
check(connect.worker_model(root, coordinator, "w-a", "Sonnet") == "sonnet", "model z --model")
connect.setting_line(settings, {"rezim"}, "rezim = vypnuto")
check(connect.worker_model(root, coordinator, "w-a", "sonnet") == "", "vypnuto = model se ignoruje")


def setup(mode):
    connect.setting_line(settings, {"rezim"}, "rezim = " + mode)
    agents.clear()
    launched.clear()
    agents["000aaa"] = {"state": "failed", "sessionId": "sess-a"}
    connect.write_worker_lines(root, coordinator, [
        ["w-a", "000aaa", "sess-a", str(tmp), "1", "", "běží", "", "sonnet"],
        ["w-b", "", "", str(tmp), "1", "w-a", "čeká", "", ""]])
    connect.atomic(connect.worker_brief_path(root, coordinator, "w-a"), "Zadání A")


# provadet: selhaný worker na Sonnetu → w-a-opus na Opusu, následník čeká na nového.
setup("provadet")
lines, cancelled, started = connect.schedule_workers(root, coordinator, dict(agents), [])
rows = {r[0]: r for r in connect.worker_lines(root, coordinator)}
check(launched and launched[0][0] == "w-a-opus" and launched[0][1] == "opus" and "Zadání A" in launched[0][2], "spuštění " + str(launched))
check(rows["w-a"][6] == "navázáno" and rows["w-b"][5] == "w-a-opus" and rows["w-b"][6] == "čeká", "řádky " + str(rows))
check(not cancelled and "w-a-opus" in started, "následník se nesmí zrušit")

# navrhnout: nic se nespouští, návrh pro koordinátora; následník selhaného se zruší jako dřív.
setup("navrhnout")
suggested = []
connect.schedule_workers(root, coordinator, dict(agents), suggested)
check(suggested == [("w-a", "selhal")] and not launched, "návrh " + str(suggested))
again = []
connect.schedule_workers(root, coordinator, dict(agents), again)
check(not again, "návrh se nemá opakovat")

# Worker na Opusu nebo bez modelu se nepřepíná.
check(connect.sonnet_trouble(root, coordinator, ["w", "1", "s", ".", "1", "", "běží", "", "opus"], {"state": "failed"}, True, 20) is None, "opus")
log = (root.parent / "koordinator-zaznam.tsv").read_text(encoding="utf-8")
check("na Opus w-a → w-a-opus: selhal" in log and "model w-a: sonnet" in log, "záznam:\n" + log)
print("MODELY-OK")
