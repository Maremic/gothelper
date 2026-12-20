"""Rychlé nástroje během čekající otázky (U5, connector/connect.py: quick_request, respond, ask), bez Abyssy a bez Claude.
Spuštění: python3 tests/quick_tools_check.py  → QUICK-OK. Běží v dočasné složce (vlastní HOME i most), nic jiného nemění.

Proč (rozhodnutí 14. 12. 2026, šetření kreditů): mcp__gothelper__ask čeká na kartu, Claude Code ji po 120 s přesune na pozadí a Claude
zavolá mcp__gothelper__quest_add. Ten dřív čekal ve frontě za otázkou, taky skončil na pozadí a jeho dokončení stálo kolo navíc."""
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent
connect = here / "connector" / "connect.py"


def check(ok, what):
    if not ok:
        raise SystemExit("quick_tools_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home = tmp / "Gothelper" / "most", tmp / "home"
    root.mkdir(parents=True)
    home.mkdir()
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    env.pop("CLAUDE_CONFIG_DIR", None)
    (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")
    server = subprocess.Popen([sys.executable, "-I", str(connect), "serve"], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                              text=True, env=env, cwd=str(tmp))

    def send(ident, name, arguments):
        server.stdin.write(json.dumps({"jsonrpc": "2.0", "id": ident, "method": "tools/call",
                                       "params": {"name": name, "arguments": arguments}}) + "\n")
        server.stdin.flush()

    send(1, "ask", {"question": "Platí to?", "options": ["Ano", "Ne"], "timeout_minutes": 1})
    for _ in range(100):
        if list(root.glob("ask-*.txt")):
            break
        time.sleep(0.05)
    started = time.time()
    send(2, "quest_add", {"text": "Rychlý quest během otázky"})
    first = json.loads(server.stdout.readline())
    check(first["id"] == 2 and "zapsán" in first["result"]["content"][0]["text"], "quest_add má odpovědět hned: " + str(first))
    check(time.time() - started < 10, "quest_add trval příliš dlouho")
    send(3, "screenshot", {})   # pomalý nástroj zůstává ve frontě za otázkou
    key = list(root.glob("ask-*.txt"))[0].stem[4:]
    (root / ("answer-" + key + ".tmp")).write_text("option\nAno", encoding="utf-8")
    (root / ("answer-" + key + ".tmp")).replace(root / ("answer-" + key + ".txt"))
    second = json.loads(server.stdout.readline())
    check(second["id"] == 1 and "Ano" in second["result"]["content"][0]["text"], "odpověď na otázku: " + str(second))
    server.kill()   # snímek ve frontě by čekal na Abyssu; stačí, že nepředběhl otázku
    server.wait(timeout=10)
    check("Rychlý quest během otázky" in (root.parent / "questy.md").read_text(encoding="utf-8"), "quest v questy.md")
print("QUICK-OK")
