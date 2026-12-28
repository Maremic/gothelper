"""Kontrola řetězů workerů (D1, connector/connect.py: spawn_worker --po, schedule_workers, wait_workers), bez Claude Code:
spouštění workerů a `claude agents` jsou podvržené. Spuštění: python3 tests/dag_check.py  → DAG-OK.

Proč (docs/atlas-plan-guard.md §3 „Koordinátor jako DAG“): worker s --po čeká, dokud předchůdci nedoběhnou; když předchůdce
selže, následníci se zruší; znovu puštěné wait-workers nic nespustí dvakrát; kruh v závislostech se odhalí."""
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
        raise SystemExit("dag_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, repo = tmp / "Gothelper" / "most", tmp / "home", tmp / "repo"
    for folder in (root, home, repo):
        folder.mkdir(parents=True)
    subprocess.run(["git", "init", "-q", str(repo)], check=True)
    os.environ["HOME"] = str(home)
    # Zkušební repo je v aktivním profilu důvěryhodné (kontrolu důvěry testuje koordinator_opravy_check.py).
    os.environ["CLAUDE_CONFIG_DIR"] = str(home)
    (home / ".claude.json").write_text('{"projects": {"' + str(repo) + '": {"hasTrustDialogAccepted": true}}}', encoding="utf-8")
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)
    # Ať test nezávisí na tom, kolik paměti má počítač zrovna volné (hlídání paměti zkouší pamet_workeru_check.py).
    connect.worker_room = lambda *_: ("vypnuto", None, "")

    coordinator = "c" * 32
    agents, launched = {}, []

    def fake_launch(name, place, prompt, prepared=False, model=""):
        ident = "%06x" % (len(launched) + 1)
        launched.append((name, prompt))
        agents[ident] = {"state": "working", "sessionId": "sess-" + name, "cwd": str(place / ".claude" / "worktrees" / name)}
        return ident, agents[ident]

    connect.own_session_key = lambda: coordinator
    connect.agents_by_id = lambda: dict(agents)
    connect.launch_worker = fake_launch
    connect.WAKE_POLL = 0

    def spawn(name, after=(), prompt="zadání"):
        connect.sys.stdin = io.StringIO(prompt)
        out = io.StringIO()
        try:
            with contextlib.redirect_stdout(out):
                connect.spawn_worker(root, name, str(repo), after)
        except SystemExit as stop:
            return "EXIT " + str(stop)
        return out.getvalue()

    def states():
        return {line[0]: line[6] for line in connect.worker_lines(root, coordinator)}

    def finish(name, state="done"):
        ident = next(line[1] for line in connect.worker_lines(root, coordinator) if line[0] == name)
        agents[ident]["state"] = state

    def schedule():
        return connect.schedule_workers(root, coordinator, dict(agents))

    # Spuštění: bez --po hned běží, s --po čeká a zadání leží v mostě.
    check("běží" in spawn("w-a"), "w-a se nespustil")
    check("čeká na w-a" in spawn("w-b", ["w-a"], "zadání B"), "w-b nečeká")
    check("čeká" in spawn("w-c", ["w-a", "w-b"]), "w-c nečeká")
    check(spawn("w-d", ["w-x"]).startswith("EXIT Předchůdce w-x"), "neznámý předchůdce prošel")
    check(spawn("w-e", ["w-e"]).startswith("EXIT Worker nemůže čekat sám na sebe"), "worker čekající sám na sebe prošel")
    check(spawn("w-a").startswith("EXIT Worker w-a už"), "duplicitní jméno prošlo")
    check(states() == {"w-a": "běží", "w-b": "čeká", "w-c": "čeká"}, "stavy po spuštění: " + str(states()))
    check(connect.worker_brief_path(root, coordinator, "w-b").read_text(encoding="utf-8") == "zadání B", "zadání w-b není v mostě")
    check([n for n, _ in launched] == ["w-a"], "spustilo se víc než w-a: " + str(launched))

    # Pult (PultWorkers.cs) přeskakuje řádky bez sessionId – čekající se mu nesmí plést s běžícími.
    rows = (root / ("workers-" + coordinator + ".txt")).read_text(encoding="utf-8").splitlines()
    check(all(len(r.split("\t")) == connect.WORKER_COLUMNS for r in rows), "řádek nemá " + str(connect.WORKER_COLUMNS) + " sloupců")
    check([r.split("\t")[2] == "" for r in rows] == [False, True, True], "čekající má sessionId")

    # Dokud w-a běží, nic dalšího se nespustí; opakované kolo nic nemění (idempotence).
    schedule()
    schedule()
    check([n for n, _ in launched] == ["w-a"], "spustil se následník běžícího workera")
    finish("w-a")
    _, cancelled, started = schedule()
    check(started == ["w-b"] and not cancelled, "po w-a se nespustil jen w-b: " + str(started))
    check(launched[-1][0] == "w-b" and launched[-1][1].startswith("zadání B") and "### w-a" in launched[-1][1],
          "w-b nedostal své zadání se závěrem předchůdce: " + str(launched[-1]))
    check(not connect.worker_brief_path(root, coordinator, "w-b").exists(), "zadání w-b po spuštění zůstalo")
    check(states() == {"w-a": "hotovo", "w-b": "běží", "w-c": "čeká"}, "stavy po kole: " + str(states()))
    _, _, started = schedule()
    check(not started, "druhé kolo spustilo znovu: " + str(started))

    # Selhání: w-b selže → w-c zrušen i s důvodem, w-f (čeká na w-c) taky – zrušení se přenese po řetězu.
    check("čeká" in spawn("w-f", ["w-c"]), "w-f nečeká")
    finish("w-b", "failed")
    _, cancelled, started = schedule()
    check(not started, "po selhání se něco spustilo")
    check([n for n, _ in cancelled] == ["w-c", "w-f"], "zrušení: " + str(cancelled))
    check("w-b selhal" in cancelled[0][1] and "w-c byl zrušen" in cancelled[1][1], "důvody zrušení: " + str(cancelled))
    check(states() == {"w-a": "hotovo", "w-b": "selhalo", "w-c": "zrušeno", "w-f": "zrušeno"}, "stavy po selhání: " + str(states()))
    check(spawn("w-g", ["w-c"]).startswith("EXIT Předchůdce w-c selhal nebo byl zrušen"), "následník zrušeného prošel")

    # wait-workers: skončí hned, když je vše doběhlé; zrušení hlásí.
    out = io.StringIO()
    with contextlib.redirect_stdout(out):
        connect.wait_workers(root)
    check("Všichni workeři doběhli" in out.getvalue(), "wait-workers nehlásí konec: " + out.getvalue()[:300])

    # Kruh z ručně upraveného souboru: odhalí ho graphlib, oba čekající se zruší.
    coordinator = "d" * 32
    connect.write_worker_lines(root, coordinator, [
        ["w-p", "", "", str(repo), "1", "w-q", "čeká", ""],
        ["w-q", "", "", str(repo), "1", "w-p", "čeká", ""],
        ["w-r", "", "", str(repo), "1", "w-q", "čeká", ""]])
    _, cancelled, started = schedule()
    check(not started and sorted(n for n, _ in cancelled) == ["w-p", "w-q", "w-r"], "kruh: " + str(cancelled))
    check(any("kruh" in why for _, why in cancelled), "důvod kruhu chybí: " + str(cancelled))

    # Starý formát (5 sloupců, bez stavu) platí dál jako běžící a wait-workers ho uzavře a probudí koordinátora.
    coordinator = "e" * 32
    agents["0000aa"] = {"state": "working", "sessionId": "sess-old"}
    (root / ("workers-" + coordinator + ".txt")).write_text("w-old\t0000aa\tsess-old\t" + str(repo) + "\t1\n", encoding="utf-8")
    _, _, _ = schedule()
    check(states() == {"w-old": "běží"} or states() == {"w-old": ""}, "starý řádek: " + str(states()))
    agents["0000aa"]["state"] = "done"
    out = io.StringIO()
    with contextlib.redirect_stdout(out):
        connect.wait_workers(root)
    check("Všichni workeři doběhli" in out.getvalue() and states() == {"w-old": "hotovo"}, "starý řádek nedoběhl: " + str(states()))

    # Nespuštění následníka (launch spadne) = selhalo, ne věčné čekání.
    coordinator = "f" * 32
    spawn("w-s")
    spawn("w-t", ["w-s"])
    finish("w-s")

    def broken_launch(name, place, prompt, prepared=False, model=""):
        raise RuntimeError("Worker nenaběhl: test")

    connect.launch_worker = broken_launch
    schedule()
    check(states() == {"w-s": "hotovo", "w-t": "selhalo"}, "nespuštěný následník: " + str(states()))

    # Worker navazuje v nové session (oprava 10. 12.): řádek → navazuje (wait-workers ho nebere jako hotového), nástupce
    # se značkou workera převezme jméno (pult ho ukáže pod koordinátorem), následník čeká až na něj.
    import hashlib
    connect.launch_worker = fake_launch
    coordinator = "a1" * 16
    spawn("w-n")
    spawn("w-m", ["w-n"])
    old_session = "sess-w-n"
    old_key = hashlib.sha256(old_session.encode()).hexdigest()[:32]
    check(connect.worker_of(root, old_key) == (coordinator, "w-n"), "worker_of nenašel workera")
    words = {"navazat-worker.txt": "Jsi pokračování workera {jmeno}."}
    text = connect.worker_handover(root, old_key, words)
    check("[Abyssa · worker w-n · koordinátor " + coordinator + "]" in text and "workera w-n" in text, "text pro nástupce: " + text)
    finish("w-n")
    schedule()
    check(states()["w-n"] == "navazuje" and states()["w-m"] == "čeká", "navazující worker se vzal jako hotový: " + str(states()))
    connect.worker_adopt(root, "f" * 32, {"session_id": "sess-novy", "cwd": str(repo), "prompt": "předávka" + text})
    connect.worker_adopt(root, "f" * 32, {"session_id": "sess-novy", "cwd": str(repo), "prompt": "předávka" + text})
    rows = connect.worker_lines(root, coordinator)
    check([(r[0], r[2], r[6]) for r in rows] == [("w-n-d1", "sess-w-n", "navázáno"), ("w-m", "", "čeká"), ("w-n", "sess-novy", "běží")],
          "po převzetí: " + str(rows))
    new_scroll = root / ("session-" + hashlib.sha256(b"sess-novy").hexdigest()[:32] + ".txt")
    new_scroll.write_text("working\n", encoding="utf-8")
    _, _, started = schedule()
    check(not started, "následník se spustil, když nástupce pracuje")
    # Od K2 (#132) samotné „idle“ nestačí: tah mohl skončit i otázkou. Hotovo je až s briefem „done“ a závěrem „Stav: hotovo“.
    new_scroll.write_text("idle\n", encoding="utf-8")
    _, _, started = schedule()
    check(not started and states()["w-n"] == "běží", "nástupce v idle bez potvrzeného výsledku se vzal jako hotový: " + str(states()))
    (root / ("brief-" + hashlib.sha256(b"sess-novy").hexdigest()[:32] + ".txt")).write_text("done|hotovo\n", encoding="utf-8")
    connect.worker_conclusion = lambda session: "Hotovo.\nStav: hotovo"
    _, _, started = schedule()
    check(started == ["w-m"] and states()["w-n"] == "hotovo", "po doběhnutí nástupce: " + str(states()))
    check(connect.worker_handover(root, "0" * 32, words) == "", "obyčejná session dostala text workera")

    # Registr zabraných kroků: druhá session krok nedostane, po uvolnění ano; --prevzit přebije.
    def run(fn, *args):
        out = io.StringIO()
        try:
            with contextlib.redirect_stdout(out):
                fn(root, *args)
        except SystemExit as stop:
            return "EXIT " + str(stop.code) + " " + out.getvalue()
        return out.getvalue()

    connect.own_session_key = lambda: "1" * 32
    (root / ("session-" + "1" * 32 + ".txt")).write_text("working\n\n\n\n\n\n\n\n\nPrvní session\n", encoding="utf-8")
    check("je tvůj" in run(connect.claim_step, "G4", "vetev-a"), "první zabrání neprošlo")
    check("je tvůj" in run(connect.claim_step, "g4", "vetev-a"), "opakované zabrání vlastní session neprošlo")
    connect.own_session_key = lambda: "2" * 32
    out = run(connect.claim_step, "G4", "vetev-b")
    check(out.startswith("EXIT 1") and "zabraný" in out and "První session" in out and "neběží" not in out, "cizí zabrání: " + out)
    (root / ("session-" + "1" * 32 + ".txt")).unlink()
    check("už neběží" in run(connect.claim_step, "G4", "vetev-b"), "nežijící session se neohlásila")
    check("je tvůj" in run(connect.claim_step, "G4", "vetev-b", True), "--prevzit nepřebilo")
    run(connect.release_step, "G4", True)
    connect.own_session_key = lambda: "3" * 32
    out = run(connect.claim_step, "G4", "x")
    check(out.startswith("EXIT 1") and "hotový" in out, "hotový krok šel zabrat: " + out)
    run(connect.release_step, "G4")   # bez --hotovo = uvolněno (cizí session může)
    check("je tvůj" in run(connect.claim_step, "G4", "x"), "uvolněný krok nešel zabrat")
    check(len(connect.read_claims()) == 1, "registr má víc řádků na jeden krok")
    check(run(connect.claim_step, " \t ").startswith("EXIT Id kroku"), "prázdné id prošlo")
    check("G4 · zabráno" in run(connect.list_claims), "výpis registru")

print("DAG-OK")
