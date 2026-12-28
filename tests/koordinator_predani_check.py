"""Koordinátor předá práci i s workery (coordinator_adopt, quest:188) a mrtvý worker jde vyřadit (remove_worker, quest:179).
Bez Claude Code, seznam workerů v souborech i v SQLite. Spuštění: python3 tests/koordinator_predani_check.py  → KOORDINATOR-PREDANI-OK."""
import contextlib
import hashlib
import importlib.util
import io
import os
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("koordinator_predani_check: " + what)


def key_of(session):
    return hashlib.sha256(session.encode()).hexdigest()[:32]


def scenario(sqlite):
    with tempfile.TemporaryDirectory() as tmp:
        tmp = Path(tmp)
        root, home = tmp / "Gothelper" / "most", tmp / "home"
        for folder in (root, home):
            folder.mkdir(parents=True)
        os.environ["HOME"] = str(home)
        os.environ.pop("CLAUDE_CONFIG_DIR", None)
        spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
        connect = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(connect)
        old, new, third = "a" * 32, key_of("nova"), key_of("treti")
        done, runs, waits = (["w-hotovy", "aaaaaa", "s-hotovy", str(tmp), "1", "", "hotovo", "", ""],
                             ["w-bezi", "bbbbbb", "s-bezi", str(tmp), "1", "", "běží", "", ""],
                             ["w-ceka", "", "", str(tmp), "1", "w-bezi", "čeká", "", ""])
        if sqlite:
            with contextlib.redirect_stdout(io.StringIO()):
                connect.db_command(root, "db-init")
        connect.write_worker_lines(root, old, [done, runs, waits], {"w-ceka": "zadání pro w-ceka"})
        result = dict(version=1, coordinator=old, task="w-hotovy", session="s-hotovy", project=str(tmp), commit="1" * 40, base=None,
                      status="submitted", tests="passed", questions=[], artifacts=[], summary="ok", evidence="ok")
        connect.save_result(root, old, done, result)

        # Zadání nástupce vyjmenuje workery, řekne pustit čekání a nese značku; session bez workerů nic takového nedostane.
        note = connect.coordinator_handover(root, old)
        check("w-bezi (běží)" in note and "wait-workers" in note and connect.COORDINATOR_MARK.search(note), "dovětek: " + note)
        check(connect.coordinator_handover(root, new) == "", "session bez workerů není koordinátor")

        connect.coordinator_adopt(root, new, {"prompt": "pokračuj" + note})
        names = [line[0] for line in connect.worker_lines(root, new)]
        check(names == ["w-hotovy", "w-bezi", "w-ceka"], "nástupce workery nemá: " + str(names))
        check(connect.worker_lines(root, old) == [] and not (root / ("workers-" + old + ".txt")).exists(), "seznam zůstal i u staré session")
        check((connect.read_result(root, new, done) or {}).get("commit") == "1" * 40, "odevzdaný výsledek se ztratil")
        text = (connect.worker_db(root).reserve(new, "w-ceka") if sqlite else
                connect.worker_brief_path(root, new, "w-ceka").read_text(encoding="utf-8"))
        check(text == "zadání pro w-ceka", "zadání čekajícího workera se ztratilo")
        check(connect.worker_of(root, key_of("s-bezi"))[0] == new, "worker nepatří novému koordinátorovi")

        # Podruhé se nic nezmění; další předání jde dál, i když značka ještě ukazuje na první session.
        connect.coordinator_adopt(root, new, {"prompt": note})
        check(len(connect.worker_lines(root, new)) == 3, "opakovaná značka něco změnila")
        connect.coordinator_adopt(root, third, {"prompt": note})
        check(len(connect.worker_lines(root, third)) == 3 and connect.coordinator_now(old) == third, "druhé předání")

        # Worker, který navázal ještě se značkou první session, se přihlásí u té poslední.
        connect.worker_adopt(root, key_of("s-dalsi"), {"session_id": "s-dalsi", "cwd": str(tmp),
                                                       "prompt": "[Abyssa · worker w-bezi · koordinátor " + old + "]"})
        rows = {line[0]: line for line in connect.worker_lines(root, third)}
        check(rows["w-bezi"][2] == "s-dalsi" and rows["w-bezi-d1"][6] == "navázáno", "navazující worker se ztratil: " + str(rows))

        # Čekání, které ještě běží ve staré session, neřekne „všichni doběhli“.
        real, calls = connect.worker_lines, []
        connect.own_session_key = lambda: old
        connect.agents_by_id = lambda: {}
        connect.worker_lines = lambda r, c: [list(runs)] if c == old and not calls.append(1) and len(calls) == 1 else real(r, c)
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            connect.wait_workers(root)
        connect.worker_lines = real
        check("převzala" in out.getvalue() and "doběhli" not in out.getvalue(), "staré čekání: " + out.getvalue())

        # Vyřazení mrtvého workera: běžícího ani neověřeného ne, spadlého ano a jméno je zase volné.
        connect.own_session_key = lambda: third
        connect.session_entry = lambda key=None, pid=None: None
        lines = connect.worker_lines(root, third)
        lines.append(["w-spadl", "cccccc", "s-spadl", str(tmp), "1", "", "běží", "", ""])
        connect.write_worker_lines(root, third, lines)

        def remove():
            out = io.StringIO()
            try:
                with contextlib.redirect_stdout(out):
                    connect.remove_worker(root, "w-spadl")
            except SystemExit as stop:
                return str(stop)
            return out.getvalue()

        check("nejde ověřit" in remove(), "bez výpisu session se nesmí nic vyřadit")
        connect.agents_by_id = lambda: {"cccccc": {"state": "working"}}
        check("pořád běží" in remove(), "běžící worker se nesmí vyřadit")
        connect.agents_by_id = lambda: {"dddddd": {"state": "working"}}
        check("je vyřazený" in remove(), "spadlého workera nešlo vyřadit")
        check("w-spadl" not in [line[0] for line in connect.worker_lines(root, third)], "vyřazený worker zůstal v seznamu")
        check("u tebe není" in remove(), "podruhé není co vyřadit")


scenario(False)
scenario(True)
print("KOORDINATOR-PREDANI-OK")
