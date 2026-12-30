"""Kolikrát hook sáhne na disk Windows (connector/connect.py ensure_text, atomic; quest:312), bez Abyssy a Claude Code.
Spuštění: python3 tests/hook_disk_check.py  → HOOK-DISK-OK. Běží v dočasné složce (vlastní HOME i most), nic jiného nemění.

Proč: Claude Code dá hooku 5 s a pak ho ukončí. Každý přístup do mostu na disku Windows stojí milisekundy, na zatíženém
počítači desítky až stovky, takže rozhoduje jejich počet. Test proto neměří čas (na každém stroji jiný), ale počítá přístupy."""
import collections
import importlib.util
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent
connect = here / "connector" / "connect.py"
# Pustí skutečný hook a Python u toho hlásí každé otevření souboru a založení složky. Na konci vypíše jejich seznam.
COUNTER = '''
import atexit, json, runpy, sys
seen, report = [], sys.argv.pop(1)
def note(name, args):
    if name in ("open", "os.mkdir") and isinstance(args[0], (str, bytes)):
        seen.append([name, args[0] if isinstance(args[0], str) else args[0].decode()])
sys.addaudithook(note)
def save():
    rows = list(seen)
    with open(report, "w", encoding="utf-8") as out:
        json.dump(rows, out)
atexit.register(save)
sys.argv.pop(0)
runpy.run_path(sys.argv[0], run_name="__main__")
'''


def check(ok, what):
    if not ok:
        raise SystemExit("hook_disk_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp).resolve()
    windows, home, work = tmp / "Gothelper", tmp / "home", tmp / "projekt"
    root = windows / "bridge"
    for folder in (root, home, work):
        folder.mkdir(parents=True)
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    for name in ("GOTHELPER_QUIET", "CLAUDE_CONFIG_DIR", "TMUX", "TMUX_PANE"):
        env.pop(name, None)

    def hook(event, **extra):
        """(výstup hooku, kolikrát otevřel který soubor nastavení, kolikrát zakládal složku na disku Windows)"""
        (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")   # Abyssa běží
        data = dict({"session_id": "test-session-1", "cwd": str(work), "transcript_path": str(tmp / "chybi.jsonl"),
                     "hook_event_name": event}, **extra)
        report = tmp / "pristupy.json"
        done = subprocess.run([sys.executable, "-I", "-c", COUNTER, str(report), str(connect), "hook", event], input=json.dumps(data),
                              text=True, env=env, cwd=str(tmp), capture_output=True)
        check(done.returncode == 0, event + " spadl: " + done.stderr[-600:])
        rows = json.loads(report.read_text(encoding="utf-8"))
        opened = collections.Counter(Path(path).name for name, path in rows if name == "open" and Path(path).parent == windows)
        return done.stdout, opened, sum(name == "os.mkdir" and path.startswith(str(windows)) for name, path in rows)

    calls = (("SessionStart", {"source": "startup"}), ("UserPromptSubmit", {"prompt": "Oprav #1234"}),
             ("PreToolUse", {"tool_name": "Bash", "tool_input": {"command": "ls"}}),
             ("PostToolUse", {"tool_name": "Bash", "tool_input": {"command": "ls"}, "tool_response": {}}),
             ("Stop", {"last_assistant_message": "Hotovo."}))
    for event, extra in calls:   # první kolo založí chybějící nastavení
        hook(event, **extra)
    settings = windows / "navazovani.txt"
    check("zabirani" in settings.read_text(encoding="utf-8"), "chybějící nastavení se nezaložilo")

    for event, extra in calls:
        _, opened, folders = hook(event, **extra)
        check(opened, event + ": nečetlo se žádné nastavení, test nic neměří")
        repeated = {name: times for name, times in opened.items() if times > 1}
        check(not repeated, event + " čte totéž nastavení opakovaně: " + repr(repeated))
        check(not folders, event + " " + str(folders) + "× zakládá složku, která už existuje")

    # Změna nastavení platí hned pro další hook a prázdný soubor se doplní výchozím obsahem.
    rules = windows / "pravidla-claude.md"
    rules.write_text("## Ke každému zadání\nZkušební pravidlo.\n", encoding="utf-8")
    check("Zkušební pravidlo." in hook("UserPromptSubmit", prompt="a")[0], "změněné pravidlo se do dalšího zadání nedostalo")
    rules.write_text(" \n", encoding="utf-8")
    hook("UserPromptSubmit", prompt="b")
    check("## Ke každému zadání" in rules.read_text(encoding="utf-8"), "prázdný soubor pravidel se nedoplnil")

    # Dlouho běžící části konektoru (serve, wait-workers) si nastavení nepamatují, změnu poznají za běhu.
    spec = importlib.util.spec_from_file_location("connect", connect)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    spot = tmp / "nova" / "slozka" / "volba.txt"
    check(module.ensure_text(spot, "a = 1\n") == "a = 1\n" and spot.read_bytes() == b"a = 1\r\n", "nastavení v nové složce se nezaložilo")
    spot.write_text("a = 2\n", encoding="utf-8")
    check(module.ensure_text(spot, "a = 1\n") == "a = 2\n", "mimo hook se vrátilo staré nastavení")

    # Nepovedený zápis ohlásí původní chybu a nenechá po sobě rozepsaný soubor.
    (spot.parent / "obsazeno").mkdir()
    try:
        module.atomic(spot.parent / "obsazeno", "x")
        check(False, "zápis přes složku měl skončit chybou")
    except OSError:
        pass
    check(not list(spot.parent.glob("*.tmp")), "po chybě zůstal rozepsaný soubor")

print("HOOK-DISK-OK")
