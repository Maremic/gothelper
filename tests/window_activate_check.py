"""Kontrola nástroje mcp__gothelper__window_activate (connector/connect.py: activate_window), bez Abyssy: místo ní odpovídá vlákno v testu.
Spuštění: python3 tests/window_activate_check.py  → ACTIVATE-OK. Běží v dočasné složce (vlastní HOME i most), nic jiného nemění.

Proč (Desktop Bridge, krok 2, 9. 12. 2026): v režimu „plne“ Claude přepne do okna rovnou,
bez karty (uživatel: „s plochou nemám problém“). Hlídá se: žádost nese složku session + id + pid + program (Abyssa podle nich ověří,
že je to pořád totéž okno), každý výsledek (aktivováno / okno neexistuje / vypnuto) dojde Claudovi srozumitelně, špatné id se ani
neodešle, Abyssa neběží = chyba a v mostě po sobě nic nezůstane."""
import json
import os
import subprocess
import sys
import tempfile
import threading
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent
connect = here / "connector" / "connect.py"


def check(ok, what):
    if not ok:
        raise SystemExit("window_activate_check: " + what)


def fake_abyssa(root, mode, stop, seen):
    """Answers aktivace-<id>.txt like windows/DesktopBridge.cs does."""
    while not stop.is_set():
        (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")
        for request in root.glob("aktivace-*.txt"):
            lines = request.read_text(encoding="utf-8").split("\n")
            request.unlink()
            seen.append(lines)
            if mode == "pracuje":
                result = "zaneprazdnen"   # uživatel kliká/píše – Abyssa okno nepřebrala (ControlCue.cs)
            elif mode != "plne":
                result = "vypnuto"
            elif lines[1:4] != ["0x1A2B", "42", "chrome"]:
                result = "neexistuje"
            else:
                result = "aktivovano"
            (root / (request.stem + ".json")).write_text(json.dumps({"vysledek": result}), encoding="utf-8")
        time.sleep(0.05)


def call(env, cwd, arguments):
    messages = [{"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2025-06-18"}},
                {"jsonrpc": "2.0", "id": 2, "method": "tools/list"},
                {"jsonrpc": "2.0", "id": 3, "method": "tools/call", "params": {"name": "window_activate", "arguments": arguments}}]
    done = subprocess.run([sys.executable, "-I", str(connect), "serve"], input="\n".join(json.dumps(m) for m in messages) + "\n",
                          text=True, env=env, cwd=str(cwd), capture_output=True, timeout=30)
    replies = {r.get("id"): r for r in (json.loads(line) for line in done.stdout.splitlines() if line.strip())}
    check(any(t["name"] == "window_activate" for t in replies[2]["result"]["tools"]), "nástroj chybí v tools/list")
    return replies[3]


def run(root, env, work, mode, arguments):
    stop, seen = threading.Event(), []
    thread = threading.Thread(target=fake_abyssa, args=(root, mode, stop, seen), daemon=True)
    thread.start()
    time.sleep(0.2)
    try:
        reply = call(env, work, arguments)
    finally:
        stop.set()
        thread.join()
    check(not list(root.glob("aktivace-*")), "žádost nebo odpověď zůstala v mostě (" + mode + ")")
    return reply["result"], seen


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt"
    for folder in (root, home, work):
        folder.mkdir(parents=True)
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    env.pop("CLAUDE_CONFIG_DIR", None)
    good = {"id": "0x1A2B", "pid": 42, "program": "chrome"}

    result = call(env, work, good)["result"]
    check(result.get("isError") and "neběží" in result["content"][0]["text"], "bez Abyssy má přijít chyba: " + str(result))

    result, seen = run(root, env, work, "plne", good)
    text = result["content"][0]["text"]
    check(not result.get("isError") and "vpředu" in text, "plné ovládání má okno přepnout: " + text)
    check(seen == [["projekt", "0x1A2B", "42", "chrome"]], "žádost má nést složku session, id, pid a program: " + str(seen))

    result, _ = run(root, env, work, "plne", dict(good, pid=43))
    text = result["content"][0]["text"]
    check(result.get("isError") and "neexistuje" in text, "jiný pid = okno neexistuje: " + text)

    result, _ = run(root, env, work, "pracuje", good)
    text = result["content"][0]["text"]
    check(result.get("isError") and "kliká nebo píše" in text, "zaneprazdnen má říct, že uživatel pracuje: " + text)

    for mode in ("vypnuto", "cteni"):
        result, _ = run(root, env, work, mode, good)
        text = result["content"][0]["text"]
        check(result.get("isError") and "Plné ovládání" in text, mode + " má vrátit chybu s návodem: " + text)

    reply = call(env, work, dict(good, id="1A2B"))
    check("error" in reply and not list(root.glob("aktivace-*")), "špatné id se nemá vůbec odeslat: " + str(reply))

print("ACTIVATE-OK")
