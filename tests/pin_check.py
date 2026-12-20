"""Kontrola nástroje mcp__gothelper__pin (connector/connect.py: pin_window), bez Abyssy: místo ní odpovídá vlákno v testu.
Spuštění: python3 tests/pin_check.py  → PIN-OK. Běží v dočasné složce (vlastní HOME i most), nic jiného nemění.

Proč (14. 12. 2026): Uživatel chtěl „připnutou hudbu nad prací v Abysse“. Claude neměl nástroj a okno dal navrch sám přes
PowerShell – Abyssa o něm nevěděla (bez mlhy, nešlo vrátit z menu, mcp__gothelper__status 0 připnutých, obešel vypínač i záznam).
Hlídá se: žádost nese složku session + akci + okno (nebo text pro YouTube), výsledky dojdou srozumitelně, u YouTube se vrátí
id okna pro další čtení, špatné id se neodešle, bez Abyssy chyba a v mostě po sobě nic nezůstane."""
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
        raise SystemExit("pin_check: " + what)


def fake_abyssa(root, mode, stop, seen):
    """Answers pripnuti-<id>.txt like windows/DesktopBridge.cs PinRequest does."""
    while not stop.is_set():
        (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")
        for request in root.glob("pripnuti-*.txt"):
            lines = request.read_text(encoding="utf-8").split("\n")
            request.unlink()
            seen.append(lines)
            answer = {}
            if mode != "plne":
                answer["vysledek"] = "vypnuto"
            elif lines[1] == "youtube":
                answer = {"vysledek": "pripnuto", "id": "0xBEEF", "pid": 7, "program": "brave"}
            elif lines[2:5] != ["0x1A2B", "42", "brave"]:
                answer["vysledek"] = "neexistuje"
            else:
                answer["vysledek"] = "pripnuto" if lines[1] == "okno" else "odepnuto"
            (root / (request.stem + ".json")).write_text(json.dumps(answer), encoding="utf-8")
        time.sleep(0.05)


def call(env, cwd, arguments):
    messages = [{"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2025-06-18"}},
                {"jsonrpc": "2.0", "id": 2, "method": "tools/list"},
                {"jsonrpc": "2.0", "id": 3, "method": "tools/call", "params": {"name": "pin", "arguments": arguments}}]
    done = subprocess.run([sys.executable, "-I", str(connect), "serve"], input="\n".join(json.dumps(m) for m in messages) + "\n",
                          text=True, env=env, cwd=str(cwd), capture_output=True, timeout=40)
    replies = {r.get("id"): r for r in (json.loads(line) for line in done.stdout.splitlines() if line.strip())}
    check(any(t["name"] == "pin" for t in replies[2]["result"]["tools"]), "nástroj chybí v tools/list")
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
    check(not list(root.glob("pripnuti-*")), "žádost nebo odpověď zůstala v mostě (" + mode + ")")
    return reply["result"], seen


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt"
    for folder in (root, home, work):
        folder.mkdir(parents=True)
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    env.pop("CLAUDE_CONFIG_DIR", None)
    good = {"akce": "okno", "id": "0x1A2B", "pid": 42, "program": "brave"}

    result = call(env, work, good)["result"]
    check(result.get("isError") and "neběží" in result["content"][0]["text"], "bez Abyssy má přijít chyba: " + str(result))

    result, seen = run(root, env, work, "plne", good)
    text = result["content"][0]["text"]
    check(not result.get("isError") and "připnuté" in text, "plné ovládání má okno připnout: " + text)
    check(seen == [["projekt", "okno", "0x1A2B", "42", "brave"]], "žádost má nést složku, akci, id, pid a program: " + str(seen))

    result, _ = run(root, env, work, "plne", dict(good, akce="odepnout"))
    check(not result.get("isError") and "vrácené" in result["content"][0]["text"], "odepnout: " + str(result))

    result, seen = run(root, env, work, "plne", {"akce": "youtube", "youtube": "  Trivium   Until The World Goes Cold "})
    text = result["content"][0]["text"]
    check(seen == [["projekt", "youtube", "Trivium Until The World Goes Cold"]], "youtube žádost: " + str(seen))
    check(not result.get("isError") and "0xBEEF" in text and "brave" in text, "youtube má vrátit okno: " + text)

    result, _ = run(root, env, work, "plne", dict(good, pid=43))
    check(result.get("isError") and "neexistuje" in result["content"][0]["text"], "jiný pid = okno neexistuje: " + str(result))

    for mode in ("vypnuto", "cteni"):
        result, _ = run(root, env, work, mode, good)
        check(result.get("isError") and "Plné ovládání" in result["content"][0]["text"], mode + " má vrátit chybu s návodem")

    for bad in (dict(good, id="1A2B"), {"akce": "okno"}, {"akce": "zavrit"}):
        reply = call(env, work, bad)
        check(("error" in reply or reply.get("result", {}).get("isError")) and not list(root.glob("pripnuti-*")),
              "vadná žádost se nemá odeslat: " + str(bad) + " → " + str(reply))

print("PIN-OK")
