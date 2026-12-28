"""Hlídání session a workerů, kteří se dlouho nehýbou (agents_watch, quiet_workers; quest:262, 206, 207), bez Claude Code.
Čas, doručení zprávy i výpis session jsou podvržené. Spuštění: python3 tests/hlidani_agentu_check.py  → HLIDANI-AGENTU-OK."""
import contextlib
import hashlib
import importlib.util
import io
import os
import tempfile
import time as real
from pathlib import Path

here = Path(__file__).resolve().parent.parent
MIN = 60


def check(ok, what):
    if not ok:
        raise SystemExit("hlidani_agentu_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, outputs = tmp / "Gothelper" / "most", tmp / "home", tmp / "vystupy"
    for folder in (root, home):
        folder.mkdir(parents=True)
    os.environ["HOME"] = str(home)
    os.environ.pop("CLAUDE_CONFIG_DIR", None)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)

    clock, sent, on_sleep = [real.time()], [], [lambda: None]
    began = clock[0]

    class Clock:
        def __getattr__(self, name):
            return getattr(real, name)

        def time(self):
            return clock[0]

        def sleep(self, seconds):
            clock[0] += seconds
            check(clock[0] - began < 40 * 86400, "hlídání nikdy neskončilo")
            on_sleep[0]()

    connect.time = Clock()
    connect.task_outputs = lambda: outputs
    connect.deliver = lambda key, text, priority=None, prefix=None: sent.append((clock[0], prefix + text))
    connect.session_entry = lambda key=None, pid=None: ({"pid": 1}, home)

    session = "11111111-2222-3333-4444-555555555555"
    key = hashlib.sha256(session.encode()).hexdigest()[:32]
    transcript = home / ".claude" / "projects" / "-projekt" / (session + ".jsonl")
    output = outputs / "-projekt" / session / "tasks" / "b1.output"
    helper = transcript.parent / session / "subagents" / "agent-1.jsonl"
    for path in (transcript, output, helper):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text("{}\n", encoding="utf-8")

    def touch(path):
        os.utime(path, (clock[0], clock[0]))

    def scroll(state="idle", kind="agents", stamp="100"):
        (root / ("session-" + key + ".txt")).write_text("\n".join([state, "", "projekt", "", stamp, "", session, "", str(transcript), "", "", "", ""]), encoding="utf-8")
        (root / ("brief-" + key + ".txt")).write_text(kind + "\n\n", encoding="utf-8")

    def watch():
        """Pustí hlídání a vrátí, po kolika minutách pobídlo (None = skončilo bez pobídky)."""
        for path in (transcript, output, helper):
            touch(path)
        start, count = clock[0], len(sent)
        done = connect.agents_watch(root, key)
        check(done == (len(sent) > count), "návratová hodnota nesedí s pobídkou")
        return round((sent[-1][0] - start) / MIN) if done else None

    # Ticho: pobídka po 20 minutách, další v témž čekání po 40 a 80, po novém zadání zase po 20.
    scroll()
    check([watch(), watch(), watch()] == [20, 40, 80], "odstup pobídek: " + str([round(t - began) // MIN for t, _ in sent]))
    check(connect.machine_prompt({"prompt": sent[0][1]}), "pobídka se nesmí počítat jako odpověď uživatele")
    scroll(stamp="200")
    check(watch() == 20, "nové zadání má počítat od začátku")

    # Dokud se hýbe výstup úlohy nebo pomocník, nepobízí se.
    for moving in (output, helper):
        scroll(stamp=moving.name)
        moves = [0]

        def step(path=moving):
            moves[0] += 1
            if moves[0] <= 60:
                touch(path)
        on_sleep[0] = step
        check(watch() == 80, "pohyb souboru " + moving.name + " se nepočítal")
        on_sleep[0] = lambda: None

    # Session zase pracuje, doběhla, skončila nebo je hlídání vypnuté: žádná pobídka.
    for state, kind in (("working", "agents"), ("idle", "done")):
        scroll(state, kind, "300")
        check(watch() is None, "pobídka ve stavu " + state + "/" + kind)
    scroll(stamp="300")
    settings = root.parent / "hlidac.txt"
    settings.write_text("agenti = 0\n", encoding="utf-8")
    check(watch() is None, "vypínač agenti = 0")
    settings.write_text("agenti = 5\n", encoding="utf-8")
    check(watch() == 5, "počet minut z hlidac.txt")
    settings.unlink()

    # Počítač spal osm hodin: hned po probuzení se nepobízí.
    scroll(stamp="400")
    naps = [0]

    def sleepy():
        naps[0] += 1
        if naps[0] == 3:
            clock[0] += 8 * 3600
    on_sleep[0] = sleepy
    check(watch() == 8 * 60 + 23, "spánek počítače se počítal jako ticho")
    on_sleep[0] = lambda: None

    # wait-workers: worker, který skončil kolo bez „Stav: hotovo“, koordinátora probudí po 20 minutách, ne po 8 hodinách – a jen jednou.
    coordinator = "c" * 32
    connect.own_session_key = lambda: coordinator
    connect.agents_by_id = lambda: {"aaaaaa": {"state": "blocked"}}
    connect.write_worker_lines(root, coordinator, [["w-a", "aaaaaa", session, str(tmp), str(int(clock[0])), "", "běží", "", ""]])

    def wait():
        touch(transcript)
        touch(output)
        touch(helper)
        start, out = clock[0], io.StringIO()
        with contextlib.redirect_stdout(out):
            connect.wait_workers(root)
        return round((clock[0] - start) / MIN), out.getvalue()

    minutes, text = wait()
    check(minutes == 20 and "w-a: 20 min, skončil kolo bez" in text, "stojící worker: " + str(minutes) + " " + text[:300])
    check(connect.quiet_workers(root, coordinator, connect.worker_lines(root, coordinator), connect.agents_by_id(), 0) == [], "totéž ticho se hlásí podruhé")
    connect.agents_by_id = lambda: {"aaaaaa": {"state": "working"}}
    minutes, text = wait()
    check(minutes == 20 and "neudělal žádný krok" in text, "pracující worker, který stojí: " + str(minutes) + " " + text[:300])
    waiting = connect.waiting_file(coordinator, "ceka")
    os.utime(waiting, (clock[0], clock[0]))
    check(connect.waiting_beats(coordinator), "běžící wait-workers se nepozná")
    clock[0] += 600
    check(not connect.waiting_beats(coordinator), "skončené wait-workers se bere jako běžící")

print("HLIDANI-AGENTU-OK")
