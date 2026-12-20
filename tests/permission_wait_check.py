"""Karta povolení (hook PermissionRequest) čeká, dokud se volba nevyřídí (uživatel 16. 12. 2026: „nepočká na mou volbu“ –
dřív po 120 s vypršela). Ověří: karta platí hodiny, klik povolí, Esc (signál od Claude Code) kartu uklidí a staré
odpovědi bez karty se smažou."""
import json
import os
import signal
import subprocess
import sys
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent
RUN = ("import importlib.util,sys;from pathlib import Path;"
       "s=importlib.util.spec_from_file_location('connect',sys.argv[1]);c=importlib.util.module_from_spec(s);"
       "s.loader.exec_module(c);c.permission(Path(sys.argv[2]))")
DATA = {"session_id": "test-povoleni", "tool_name": "Bash", "tool_input": {"command": "ls", "description": "Vypsat složku"},
        "cwd": "/tmp", "permission_suggestions": []}


def start(root):
    (root / "status.txt").write_text("0\n0\n0\navailable\n0\n", encoding="utf-8")
    proc = subprocess.Popen([sys.executable, "-c", RUN, str(here / "connector" / "connect.py"), str(root)],
                            stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True)
    proc.stdin.write(json.dumps(DATA))
    proc.stdin.close()
    for _ in range(100):
        cards = list(root.glob("ask-perm*.txt"))
        if cards:
            return proc, cards[0]
        time.sleep(0.05)
    raise AssertionError("karta povolení nevznikla")


with tempfile.TemporaryDirectory() as folder:
    root = Path(folder) / "bridge"
    root.mkdir()

    # Karta platí hodiny, ne dvě minuty; klik „Povolit“ dojde.
    proc, card = start(root)
    deadline = int(card.read_text(encoding="utf-8").splitlines()[0])
    assert deadline - time.time() > 7 * 3600, deadline - time.time()
    answer = root / ("answer-" + card.name[len("ask-"):])
    answer.write_text("option\nPovolit", encoding="utf-8")
    out = proc.stdout.read()
    proc.wait(timeout=10)
    assert json.loads(out)["hookSpecificOutput"]["decision"]["behavior"] == "allow", out
    assert not card.exists() and not answer.exists()

    # Esc v terminálu: Claude Code hook ukončí signálem → karta zmizí z pultu.
    proc, card = start(root)
    proc.send_signal(signal.SIGTERM)
    proc.wait(timeout=10)
    assert not card.exists(), "karta po ukončení hooku visí dál"

    # Odpověď bez karty starší než hodina se smaže, čerstvá a ta s kartou zůstanou.
    old, fresh = root / "answer-permaaa-1.txt", root / "answer-permbbb-2.txt"
    kept, kept_ask = root / "answer-permccc-3.txt", root / "ask-permccc-3.txt"
    for path in (old, fresh, kept, kept_ask):
        path.write_text("option\nPovolit", encoding="utf-8")
    for path in (old, kept):
        os.utime(path, (time.time() - 7200, time.time() - 7200))
    spec_path = here / "connector" / "connect.py"
    subprocess.run([sys.executable, "-c", "import importlib.util,sys;from pathlib import Path;"
                    "s=importlib.util.spec_from_file_location('c',sys.argv[1]);c=importlib.util.module_from_spec(s);"
                    "s.loader.exec_module(c);c.forget_stale_answers(Path(sys.argv[2]))", str(spec_path), str(root)], check=True)
    assert not old.exists() and fresh.exists() and kept.exists()

print("ok")
