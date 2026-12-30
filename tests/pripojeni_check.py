#!/usr/bin/env python3
"""Stav připojení po krocích v prvním nastavení a první úkol (windows/SetupSteps.cs, connect.py note_mcp_alive, GH-03).

Zápis konektoru o MCP běží všude. Okno potřebuje WSL s překladačem Windows; s cestou k .png uloží snímky."""
import json
import os
import subprocess
import tempfile
import pathlib
import shutil
import sys

root = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "tools"))
import panel_screenshot as shot

# Volání nástroje status zanechá v mostu složku, ze které přišlo; jiný požadavek ne.
with tempfile.TemporaryDirectory() as temp:
    temp = pathlib.Path(temp).resolve()
    bridge, project = temp / "bridge", temp / "projekt"
    bridge.mkdir()
    project.mkdir()
    env = dict(os.environ, HOME=str(temp), USERPROFILE=str(temp), GOTHELPER_BRIDGE_DIR=str(bridge), PYTHONUTF8="1")
    env.pop("CLAUDE_CONFIG_DIR", None)

    def ask(method, params):
        line = json.dumps(dict(jsonrpc="2.0", id=1, method=method, params=params)) + "\n"
        done = subprocess.run([sys.executable, str(root / "connector" / "connect.py"), "serve"], input=line, env=env, cwd=project,
                              capture_output=True, text=True, timeout=20)
        return json.loads(done.stdout.splitlines()[0])

    assert "result" in ask("tools/list", {}) and not (bridge / "mcp-overeni.txt").exists()
    assert "result" in ask("tools/call", {"name": "status", "arguments": {}})
    assert (bridge / "mcp-overeni.txt").read_text(encoding="utf-8").splitlines() == ["", str(project)]
print("pripojeni_check: konektor OK")

if not shot.CSC.exists():
    raise SystemExit("přeskočeno: bez překladače Windows")
work = shot.workdir().with_name("gothelper-pripojeni")
shutil.rmtree(work, ignore_errors=True)
try:
    exe = shot.build(work)
    for lang in ("cs", "en"):
        shot.shoot(exe, lang, "pripojeni", pathlib.Path(sys.argv[1]).with_suffix("." + lang + ".png") if sys.argv[1:] else None)
finally:
    shutil.rmtree(work, ignore_errors=True)
print("pripojeni_check: OK")
