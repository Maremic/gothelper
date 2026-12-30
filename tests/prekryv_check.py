"""Kontrola překryvu souborů pro pult (connector/connect.py: write_overlaps), bez Claude Code.
Spuštění: python3 tests/prekryv_check.py  → PREKRYV-OK. Běží v dočasné složce (vlastní HOME, repo s originem), nic jiného nemění.

Proč (quest:332): dvě session ve dvou worktree mění tentýž soubor a uživatel to zjistí až při slučování. Pult to má ukázat u obou,
i když soubor změnil skript v Bashi. Cizí rozdělaná práce, táž složka, díly jednoho řetězu a předaná session se nehlásí."""
import importlib.util
import os
import subprocess
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("prekryv_check: " + what)


def git(folder, *args):
    subprocess.run(["git", "-C", str(folder), "-c", "user.name=t", "-c", "user.email=t@t"] + list(args), check=True, capture_output=True)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(os.path.realpath(tmp))
    root, home, repo = tmp / "Gothelper" / "most", tmp / "home", tmp / "repo"
    for folder in (root, home, repo):
        folder.mkdir(parents=True)
    subprocess.run(["git", "init", "-q", "--bare", str(tmp / "origin.git")], check=True)
    git(repo, "init", "-q")
    git(repo, "checkout", "-q", "-b", "main")
    for name in ("x.py", "y.py", "z.py"):
        (repo / name).write_text("print(1)\n", encoding="utf-8")
    git(repo, "add", ".")
    git(repo, "commit", "-q", "-m", "start")
    git(repo, "remote", "add", "origin", str(tmp / "origin.git"))
    git(repo, "push", "-q", "origin", "main")
    git(repo, "fetch", "-q", "origin")
    wt = {}
    for name in "ab":
        wt[name] = tmp / ("wt-" + name)
        git(repo, "worktree", "add", "-q", "-b", "vetev-" + name, str(wt[name]), "origin/main")

    os.environ["HOME"] = str(home)
    os.environ["GOTHELPER_BRIDGE_DIR"] = str(root)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)
    a, b = "a" * 32, "b" * 32

    def arrives(key, folder):
        """Session přišla do worktree: svitek a výchozí stav, jak je píše hook."""
        (root / ("session-" + key + ".txt")).write_text("\n".join(["working", "", "x", "", "", "/", key, "", "", "S", "", ""]), encoding="utf-8")
        (root / ("base-" + key + ".txt")).write_text(connect.base_line(connect.git_place(str(folder))) + "\n", encoding="utf-8")

    def marks():
        connect.write_overlaps(root)
        return {p.stem[8]: p.read_text(encoding="utf-8").split("\t") for p in root.glob("prekryv-*.txt")}

    (wt["a"] / "z.py").write_text("cizi\n", encoding="utf-8")   # rozdělané ještě před příchodem A
    arrives(a, wt["a"])
    arrives(b, wt["b"])
    (wt["b"] / "z.py").write_text("print(3)\n", encoding="utf-8")
    check(marks() == {}, "cizí rozdělaná práce se přičetla: " + str(marks()))

    # A commitne x.py, B ho má necommitnutý → značku dostanou obě.
    (wt["a"] / "x.py").write_text("print(2)\n", encoding="utf-8")
    git(wt["a"], "commit", "-q", "-m", "x", "x.py")
    check(marks() == {}, "soubor jen jedné session")
    (wt["b"] / "x.py").write_text("print(3)\n", encoding="utf-8")
    both = {"a": [b, "vetev-b", "1", "x.py"], "b": [a, "vetev-a", "1", "x.py"]}
    check(marks() == both, "překryv: " + str(marks()))

    # Beze změny se soubor nepřepisuje (pult by překresloval).
    before = (root / ("prekryv-" + a + ".txt")).stat().st_mtime_ns
    time.sleep(0.02)
    marks()
    check((root / ("prekryv-" + a + ".txt")).stat().st_mtime_ns == before, "přepsáno beze změny")

    # Díly jednoho řetězu, předaná session, dlouho nehybná session a vypnuté hlídání: značky zmizí.
    for key in (a, b):
        (root / ("retez-" + key + ".txt")).write_text("retez-1\n2\n", encoding="utf-8")
    check(marks() == {}, "díly řetězu")
    (root / ("retez-" + b + ".txt")).unlink()
    check(marks() == both, "řetěz jen u jedné")
    (root / ("handed-" + b + ".txt")).write_text("1", encoding="utf-8")
    check(marks() == {}, "předaná session")
    (root / ("handed-" + b + ".txt")).unlink()
    old = time.time() - 13 * 3600
    os.utime(root / ("session-" + b + ".txt"), (old, old))
    check(marks() == {}, "nehybná session")
    os.utime(root / ("session-" + b + ".txt"), None)
    (root.parent / "navazovani.txt").write_text("zabirani = vypnuto\n", encoding="utf-8")
    check(marks() == {}, "vypnuto")
    (root.parent / "navazovani.txt").unlink()

    # Nová session ve worktree A přišla až po commitu: ten soubor není její. Po sloučení A do main překryv zmizí.
    c = "c" * 32
    arrives(c, wt["a"])
    check(set(marks()) == {"a", "b"}, "commit předchůdce se přičetl")
    git(wt["a"], "push", "-q", "origin", "HEAD:main")
    git(wt["a"], "fetch", "-q", "origin")
    check(marks() == {}, "sloučený soubor pořád hlášen")

print("PREKRYV-OK")
