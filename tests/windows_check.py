"""Kontrola nástroje mcp__gothelper__windows (connector/connect.py: list_windows), bez Abyssy: místo ní odpovídá vlákno v testu.
Spuštění: python3 tests/windows_check.py  → WINDOWS-OK. Běží v dočasné složce (vlastní HOME i most), nic jiného nemění.

Proč (Desktop Bridge, krok 1, 8. 12. 2026): Claude smí jen ČÍST seznam oken a jen když
to uživatel zapne v Abysse. Hlídá se: vypnuto = chyba s návodem, zapnuto = seznam, Abyssa neběží = chyba, žádosti se po sobě uklidí."""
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
        raise SystemExit("windows_check: " + what)


def fake_abyssa(root, mode, stop):
    """Answers okna-<id>.txt like windows/DesktopBridge.cs does."""
    while not stop.is_set():
        (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")
        for request in root.glob("okna-*.txt"):
            folder = request.read_text(encoding="utf-8").strip()
            request.unlink()
            answer = {"rezim": mode}
            if mode == "cteni":
                answer["okna"] = [{"id": "0x1A2B", "pid": 42, "program": "chrome", "titulek": "Objednávka – " + folder,
                                   "vpredu": True, "minimalizovane": False, "monitor": 1}]
            (root / (request.stem + ".json")).write_text(json.dumps(answer), encoding="utf-8")
        time.sleep(0.05)


def call(env, cwd):
    messages = [{"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2025-06-18"}},
                {"jsonrpc": "2.0", "id": 2, "method": "tools/list"},
                {"jsonrpc": "2.0", "id": 3, "method": "tools/call", "params": {"name": "windows", "arguments": {}}}]
    done = subprocess.run([sys.executable, "-I", str(connect), "serve"], input="\n".join(json.dumps(m) for m in messages) + "\n",
                          text=True, env=env, cwd=str(cwd), capture_output=True, timeout=30)
    replies = {r.get("id"): r for r in (json.loads(line) for line in done.stdout.splitlines() if line.strip())}
    check(any(t["name"] == "windows" for t in replies[2]["result"]["tools"]), "nástroj chybí v tools/list")
    return replies[3]["result"]


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt"
    for folder in (root, home, work):
        folder.mkdir(parents=True)
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    env.pop("CLAUDE_CONFIG_DIR", None)

    result = call(env, work)
    check(result.get("isError") and "neběží" in result["content"][0]["text"], "bez Abyssy má přijít chyba: " + str(result))

    for mode in ("vypnuto", "cteni"):
        stop = threading.Event()
        thread = threading.Thread(target=fake_abyssa, args=(root, mode, stop), daemon=True)
        thread.start()
        time.sleep(0.2)
        try:
            result = call(env, work)
        finally:
            stop.set()
            thread.join()
        text = result["content"][0]["text"]
        if mode == "vypnuto":
            check(result.get("isError") and "Jen číst seznam oken" in text, "vypnuto má vrátit chybu s návodem: " + text)
        else:
            check(not result.get("isError"), "zapnuto nemá být chyba: " + text)
            data = json.loads(text)
            check(data["pocet"] == 1 and data["okna"][0]["titulek"] == "Objednávka – projekt", "seznam / složka session nesedí: " + text)
        check(not list(root.glob("okna-*")), "žádost nebo odpověď zůstala v mostě")

print("WINDOWS-OK")
