"""Kontrola hlídání souborů napříč worktree (connector/connect.py: file_warning), bez Claude Code.
Spuštění: python3 tests/soubory_check.py  → SOUBORY-OK. Běží v dočasné složce (vlastní HOME, repo s originem), nic jiného nemění.

Proč (rozhodnutí 11. 12. 2026): ruční session ve worktree a workeři koordinátora opravili tatáž místa connect.py dvakrát –
každá ve své worktree, úkol bez id, takže to nechytilo zabírání kroků ani hlídač srážek. Teď před úpravou souboru
Claude dostane „domluvte se“, když tentýž soubor mění jiná živá session v jiné worktree (necommitnutě nebo v commitu,
který ještě není v origin/main). Vlastní worktree, mrtvá session, soubor mimo repo a režim vypnuto = ticho."""
import importlib.util
import os
import subprocess
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("soubory_check: " + what)


def git(*args):
    subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@t", "-c", "init.defaultBranch=main"] + list(args),
                   check=True, capture_output=True)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home = tmp / "Gothelper" / "most", tmp / "home"
    origin, repo, wt_b = tmp / "origin.git", tmp / "repo", tmp / "repo" / ".claude" / "worktrees" / "w-b"
    for folder in (root, home):
        folder.mkdir(parents=True)
    git("init", "-q", "--bare", str(origin))
    git("init", "-q", str(repo))
    for name in ("x.py", "y.py", "z.py"):
        (repo / name).write_text("print(1)\n", encoding="utf-8")
    git("-C", str(repo), "add", ".")
    git("-C", str(repo), "commit", "-q", "-m", "start")
    git("-C", str(repo), "remote", "add", "origin", str(origin))
    git("-C", str(repo), "push", "-q", "origin", "main")
    git("-C", str(repo), "fetch", "-q", "origin")
    git("-C", str(repo), "worktree", "add", "-q", "-b", "worktree-w-b", str(wt_b), "origin/main")

    os.environ["HOME"] = str(home)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)
    connect.FILE_CACHE_SECONDS = 0          # cache zvlášť níž; jinak by zkouška viděla stav z minulého kroku

    a, b = "a" * 32, "b" * 32

    def session(key, folder, title):
        lines = ["working", "", folder.name, "", "", str(folder), key, "", "", title, "", ""]
        (root / ("session-" + key + ".txt")).write_text("\n".join(lines), encoding="utf-8")

    session(a, repo, "Session A")
    session(b, wt_b, "Worker B")

    def edit(key, folder, name, tool="Edit"):
        place = connect.git_place(str(folder))
        return connect.file_warning(root, key, {"tool_name": tool, "tool_input": {"file_path": str(folder / name)},
                                                "cwd": str(folder)}, place)

    # Nikdo nic nemění → ticho.
    check(edit(a, repo, "x.py") is None, "ticho bez změn")

    # B má x.py necommitnutý → A dostane varování s dohodou, jen jednou.
    (wt_b / "x.py").write_text("print(2)\n", encoding="utf-8")
    told = edit(a, repo, "x.py")
    check(told and "x.py" in told and "Worker B" in told and "worktree-w-b" in told and "DOMLUVTE" in told
          and "SendMessage" in told, "necommitnutá změna nevarovala: " + str(told))
    check(edit(a, repo, "x.py") is None, "varování se opakuje")
    check(edit(a, repo, "y.py") is None, "jiný soubor varoval")

    # B má z.py v commitu své větve (ještě ne v origin/main) → varování; Write i NotebookEdit taky.
    (wt_b / "z.py").write_text("print(3)\n", encoding="utf-8")
    git("-C", str(wt_b), "commit", "-q", "-am", "z")
    told = edit(a, repo, "z.py", "Write")
    check(told and "z.py" in told, "commit mimo origin/main nevaroval: " + str(told))
    check(edit(a, repo, "x.py", "Read") is None, "čtení varovalo")

    # Vlastní worktree: B upravuje soubory, které mění jen ona sama → ticho (A nic nemění).
    check(edit(b, wt_b, "x.py") is None and edit(b, wt_b, "z.py") is None, "vlastní worktree varovala")

    # Soubor mimo repo → ticho.
    check(connect.file_warning(root, a, {"tool_name": "Edit", "tool_input": {"file_path": str(tmp / "mimo.txt")},
                                         "cwd": str(repo)}, connect.git_place(str(repo))) is None, "soubor mimo repo")

    # Až se commit B dostane do origin/main, z.py už není rozdělaný.
    git("-C", str(wt_b), "push", "-q", "origin", "HEAD:main")
    git("-C", str(wt_b), "fetch", "-q", "origin")
    check("z.py" not in connect.worktree_changes(os.path.realpath(wt_b)), "sloučený soubor pořád hlášen")

    # Mrtvá session (13 h bez pohybu, stejné pravidlo jako výpůjčka kroků) → ticho.
    (wt_b / "y.py").write_text("print(4)\n", encoding="utf-8")
    old = time.time() - 13 * 3600
    os.utime(root / ("session-" + b + ".txt"), (old, old))
    check(edit(a, repo, "y.py") is None, "mrtvá session varovala")
    os.utime(root / ("session-" + b + ".txt"), None)

    # Režim vypnuto → ticho; varovat → varuje.
    (root.parent / "navazovani.txt").write_text("zabirani = vypnuto\n", encoding="utf-8")
    check(edit(a, repo, "y.py") is None, "vypnuto varovalo")
    (root.parent / "navazovani.txt").write_text("zabirani = varovat\n", encoding="utf-8")
    check(edit(a, repo, "y.py"), "varovat nevarovalo")

    # Cache: druhý dotaz do FILE_CACHE_SECONDS gitu neptá (nová změna se ukáže až po vypršení).
    connect.FILE_CACHE_SECONDS = 60
    connect.cached_changes(os.path.realpath(wt_b), cache := {}, time.time())
    (wt_b / "nove.py").write_text("x\n", encoding="utf-8")
    check("nove.py" not in connect.cached_changes(os.path.realpath(wt_b), cache, time.time()), "cache nedrží")
    check("nove.py" in connect.cached_changes(os.path.realpath(wt_b), cache, time.time() + 61), "cache nevyprší")

    log = (home / ".gothelper" / "zabrane.log").read_text(encoding="utf-8")
    check(log.count("\tsoubor\t") == 3, "záznam v zabrane.log: " + log)

print("SOUBORY-OK")
