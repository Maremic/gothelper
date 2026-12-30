"""Rozdělení textu na úkoly (Rozhodit v pultu), když model vrátí rozbitou odpověď (quest:285). Bez Abyssy a bez skutečného Clauda.
Spuštění: python3 tests/rozdeleni_check.py  → ROZDELENI-OK. Běží v dočasné složce."""
import os
import subprocess
import sys
import tempfile
from pathlib import Path

connect = Path(__file__).resolve().parent.parent / "connector" / "connect.py"
GOOD = '{"tasks": [{"title": "Ceník", "target": "new", "prompt": "Uprav ceník"}]}'
BAD = '{"tasks": [{"title": "Ceník" "target": "new"}]}'   # chybí čárka, jako 29. 12. 2026

with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, tools = tmp / "Gothelper" / "most", tmp / "home", tmp / "bin"
    for folder in (root, tools, home / ".gothelper"):
        folder.mkdir(parents=True)
    fake = tools / "claude"   # každé volání vydá další připravenou odpověď
    fake.write_text('#!/bin/sh\necho x >> "%s/volani"\nn=$(wc -l < "%s/volani")\ncat "%s/odpoved-$((n))"\n' % (tmp, tmp, tmp), encoding="utf-8")
    fake.chmod(0o755)
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root), PATH=str(tools) + os.pathsep + os.environ["PATH"])

    def split(*answers):
        (tmp / "volani").unlink(missing_ok=True)
        for old in tmp.glob("odpoved-*"):
            old.unlink()
        for at, answer in enumerate(answers, 1):
            (tmp / ("odpoved-" + str(at))).write_text(answer, encoding="utf-8")
        (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")
        (root / "route-in-abcdef123456.txt").write_text("Uprav ceník", encoding="utf-8")
        subprocess.run([sys.executable, str(connect), "route", "abcdef123456"], env=env, cwd=str(tmp), check=True, timeout=60)
        return (root / "route-out-abcdef123456.txt").read_text(encoding="utf-8"), len((tmp / "volani").read_text().split())

    for answers, start, calls in (((GOOD,), "ok\nCeník\tnew", 1), ((BAD, GOOD), "ok\nCeník\tnew", 2), (("nic", BAD), "error\t", 2)):
        text, count = split(*answers)
        if not text.startswith(start) or count != calls:
            raise SystemExit("rozdeleni_check: %r → %r po %d voláních" % (answers, text, count))
print("ROZDELENI-OK")
