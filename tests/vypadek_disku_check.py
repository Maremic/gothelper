"""wait-workers přežije výpadek disku Windows (connector/connect.py wait_workers, quest:257), bez Claude Code.
Spuštění: python3 tests/vypadek_disku_check.py  → VYPADEK-DISKU-OK.

Proč (27. 12. 2026): disk C: ve WSL na šest minut zmizel („Input/output error“), čekání spadlo a koordinátor se už neozval.
Výpadek se tu předstírá: dokud je `gone`, každé čtení a zápis ve složce mostu skončí stejnou chybou."""
import contextlib
import errno
import importlib.util
import io
import os
import subprocess
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("vypadek_disku_check: " + what)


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

    gone, agents, launched, coordinator = [False], {}, [], "c" * 32
    for name in ("read_text", "write_text", "unlink", "exists", "is_dir", "stat"):
        real = getattr(Path, name)

        def broken(self, *args, _real=real, **more):
            if gone[0] and str(self).startswith(str(root.parent)):
                raise OSError(errno.EIO, "Input/output error")
            return _real(self, *args, **more)
        setattr(Path, name, broken)

    def fake_launch(name, place, prompt, prepared=False, model=""):
        ident = "%06x" % (len(launched) + 1)
        launched.append(name)
        agents[ident] = {"state": "working", "sessionId": "sess-" + name, "cwd": str(place)}
        if name == "w-b":
            gone[0] = True   # disk zmizí přesně mezi spuštěním a zápisem do seznamu
        return ident, agents[ident]

    naps = []

    def nap(_seconds):
        naps.append(gone[0])
        check(len(naps) < 200, "wait-workers se zacyklil")
        if gone[0] and naps[-3:] == [True] * 3:
            gone[0] = False   # po třech marných pokusech se disk vrátí
            for agent in agents.values():
                agent["state"] = "done"

    connect.own_session_key = lambda: coordinator
    connect.agents_by_id = lambda: dict(agents)
    connect.launch_worker = fake_launch
    connect.samohlidani_module().memory = lambda: {"volno": 90000}
    connect.time = type("Clock", (), {"__getattr__": lambda self, name: getattr(__import__("time"), name), "sleep": staticmethod(nap)})()

    def run(fn, *args):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            fn(root, *args)
        return out.getvalue()

    def spawn(name, after=()):
        connect.sys.stdin = io.StringIO("zadání " + name)
        run(connect.spawn_worker, name, str(repo), after)

    # Výpadek uprostřed čekání: seznam zůstane celý, následník se spustí právě jednou a koordinátor se dozví výsledek.
    spawn("w-a")
    spawn("w-b", ["w-a"])
    gone[0] = True
    out = run(connect.wait_workers)
    check("odpojený" in out, "výpadek se neohlásil: " + out[:300])
    check("Všichni workeři doběhli" in out.replace("\n", " "), "po návratu disku se koordinátor neozval: " + out[:300])
    check(launched == ["w-a", "w-b"], "worker se po výpadku spustil jinak než jednou: " + str(launched))
    states = {line[0]: line[6] for line in connect.worker_lines(root, coordinator)}
    check(states == {"w-a": "hotovo", "w-b": "hotovo"}, "stavy po výpadku: " + str(states))

    # Jiná chyba než odpojený disk se nesmí schovat.
    connect.wait_workers_once = lambda *_: (_ for _ in ()).throw(PermissionError(errno.EACCES, "x"))
    try:
        connect.wait_workers(root)
        check(False, "chyba práv se schovala")
    except PermissionError:
        pass

print("VYPADEK-DISKU-OK")
