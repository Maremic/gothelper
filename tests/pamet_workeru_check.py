"""Kontrola, že se worker nespustí do plné paměti (quest:260, connector/connect.py: worker_room), bez Claude Code.
Paměť i spouštění workerů jsou podvržené. Spuštění: python3 tests/pamet_workeru_check.py  → PAMET-WORKERU-OK."""
import contextlib
import importlib.util
import io
import os
import subprocess
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("pamet_workeru_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, repo = tmp / "Gothelper" / "most", tmp / "home", tmp / "repo"
    for folder in (root, home, repo):
        folder.mkdir(parents=True)
    subprocess.run(["git", "init", "-q", str(repo)], check=True)
    os.environ["HOME"] = os.environ["CLAUDE_CONFIG_DIR"] = str(home)
    (home / ".claude.json").write_text('{"projects": {"' + str(repo) + '": {"hasTrustDialogAccepted": true}}}', encoding="utf-8")
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)

    memory, agents, launched, coordinator = {"volno": 9000}, {}, [], "c" * 32
    settings = root.parent / "koordinator.txt"

    def fake_launch(name, place, prompt, prepared=False, model=""):
        ident = "%06x" % (len(launched) + 1)
        launched.append((name, prompt, model))
        agents[ident] = {"state": "working", "sessionId": "sess-" + name, "cwd": str(place)}
        return ident, agents[ident]

    connect.own_session_key = lambda: coordinator
    connect.agents_by_id = lambda: dict(agents)
    connect.launch_worker = fake_launch
    connect.WAKE_POLL = 0
    connect.samohlidani_module().memory = lambda: dict(memory)

    def run(fn, *args, **more):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            fn(root, *args, **more)
        return out.getvalue()

    def spawn(name, after=(), model=""):
        connect.sys.stdin = io.StringIO("zadání " + name)
        return run(connect.spawn_worker, name, str(repo), after, model=model)

    def rows():
        return {line[0]: line for line in connect.worker_lines(root, coordinator)}

    def schedule():
        held = []
        return connect.schedule_workers(root, coordinator, dict(agents), None, held)[2], [name for name, _ in held]

    def age(name):
        """Worker už běží déle než náběh: jeho paměť je vidět v měření a místo se mu nedrží."""
        lines = connect.worker_lines(root, coordinator)
        for line in lines:
            if line[0] == name:
                line[4] = "1"
        connect.write_worker_lines(root, coordinator, lines)

    def finish(name):
        agents[rows()[name][1]]["state"] = "done"

    # Dost paměti: spustí se hned a soubor s nastavením vznikne i s popisem.
    check("běží" in spawn("w-a"), "s volnou pamětí se worker nespustil")
    check("pamet = cekat" in settings.read_text(encoding="utf-8-sig") and connect.wake_enabled(root), "výchozí nastavení")

    # Přesně jedno místo, ale drží se pro čerstvý w-a → w-b čeká; po náběhu w-a se spustí se svým zadáním i modelem.
    memory["volno"] = 1500 + 800
    check("čeká na paměť" in spawn("w-b", model="opus"), "čerstvě spuštěnému workerovi se nedrží místo")
    check(rows()["w-b"][6] == "čeká" and rows()["w-b"][2] == "", "w-b není ve frontě: " + str(rows()["w-b"]))
    check("w-b · čeká na volnou paměť" in run(connect.list_workers), "výpis neříká, na co w-b čeká")
    check(schedule() == ([], ["w-b"]), "w-b neměl začít")
    age("w-a")
    check(schedule() == (["w-b"], []), "w-b se po uvolnění nespustil")
    check(launched[-1] == ("w-b", "zadání w-b", "opus"), "w-b dostal jiné zadání nebo model: " + str(launched[-1]))
    check(schedule() == ([], []), "w-b se spustil podruhé")

    # O 1 MB míň, než je potřeba: nevejde se.
    age("w-b")
    memory["volno"] -= 1
    check(connect.worker_room(root, connect.worker_lines(root, coordinator))[1] == 0, "hranice")

    # Dva následníci, jedno místo: v jednom kole začne jen jeden.
    spawn("w-c", ["w-a"])
    spawn("w-d", ["w-a"])
    finish("w-a")
    check(schedule() == ([], ["w-c", "w-d"]), "následníci začali bez paměti")
    memory["volno"] += 1
    check(schedule() == (["w-c"], ["w-d"]), "na jedno místo se nespustil právě jeden")

    # Nikdo neběží a paměť se neuvolní: wait-workers se ozve, místo aby mlčel 8 hodin.
    memory["volno"] = 500
    finish("w-b")
    finish("w-c")
    clock = [connect.time.time()]
    real = connect.time

    class Clock:
        def __getattr__(self, name):
            return getattr(real, name)

        def time(self):
            return clock[0]

        def sleep(self, _):
            clock[0] += 60

    connect.time = Clock()
    out = run(connect.wait_workers)
    connect.time = real
    check("Na paměť WSL čekají už 30 min: w-d" in out and rows()["w-d"][6] == "čeká", "wait-workers se neozval: " + out[:300])
    record = (root.parent / "koordinator-zaznam.tsv").read_text(encoding="utf-8")
    check(record.count("čeká na paměť w-d") == 1, "čekání se má zapsat jednou, ne každé kolo")

    # Režimy: varovat spustí a upozorní, vypnuto spustí mlčky; mimo Linux (paměť nejde zjistit) se neomezuje.
    settings.write_text("probouzet = ne\npamet = varovat\n", encoding="utf-8")
    check("Pozor, paměť" in spawn("w-e") and rows()["w-e"][6] == "běží", "varovat")
    check(not connect.wake_enabled(root), "vypínač probouzení přestal platit")
    settings.write_text("pamet = vypnuto\n", encoding="utf-8")
    check("Pozor" not in spawn("w-f") and rows()["w-f"][6] == "běží", "vypnuto")
    settings.write_text("pamet = čekat\n", encoding="utf-8")
    memory.clear()
    check("běží" in spawn("w-g"), "bez údaje o paměti se worker nespustil")

print("PAMET-WORKERU-OK")
