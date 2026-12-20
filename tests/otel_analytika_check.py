"""Kontrola souhrnu dne z OTel (connector/connect.py: otel_records, otel_summary, otel_day = `connect.py analytika`).
Spuštění: python3 tests/otel_analytika_check.py  → OTEL-OK. Běží v dočasné složce (vlastní HOME, most i složka otel).

Proč (rozhodnutí 14. 12. 2026, K3): z telemetrie Claude Code chceme za den vidět cenu po session, čekání na povolení,
chyby nástrojů a režii hooků – bez otevírání 40 MB jsonl ručně."""
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

script = Path(__file__).resolve().parent.parent / "connector" / "connect.py"


def check(ok, what):
    if not ok:
        raise SystemExit("otel_analytika_check: " + what)


def rec(stamp, name, **attrs):
    return {"timeUnixNano": str(int(stamp * 1e9)), "body": {"stringValue": name},
            "attributes": [{"key": k, "value": {"stringValue": str(v)}} for k, v in attrs.items()]}


day = "2026-12-14"
noon = time.mktime(time.strptime(day + " 12:00", "%Y-%m-%d %H:%M"))
records = [
    rec(noon, "claude_code.api_request", **{"session.id": "aaaa1111-x", "cost_usd": "1.5", "cache_outcome": "hit", "output_tokens": "100"}),
    rec(noon, "claude_code.api_request", **{"session.id": "aaaa1111-x", "cost_usd": "0.5", "cache_outcome": "cold", "output_tokens": "50"}),
    rec(noon, "claude_code.api_request", **{"session.id": "bbbb2222-y", "cost_usd": "3", "cache_outcome": "hit"}),
    rec(noon, "claude_code.tool_result", **{"session.id": "aaaa1111-x", "tool_name": "Bash", "success": "false"}),
    rec(noon, "claude_code.tool_result", **{"session.id": "aaaa1111-x", "tool_name": "Bash", "success": "true"}),
    rec(noon, "claude_code.hook_execution_complete", **{"session.id": "aaaa1111-x", "hook_event": "PreToolUse", "total_duration_ms": "200"}),
    rec(noon, "claude_code.hook_execution_complete", **{"session.id": "aaaa1111-x", "hook_event": "PermissionRequest", "total_duration_ms": "60000"}),
    rec(noon, "claude_code.api_error", **{"session.id": "bbbb2222-y"}),
    rec(noon - 86400, "claude_code.api_request", **{"session.id": "cccc3333-z", "cost_usd": "99"}),  # včerejšek: nepočítat
]
with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    otel, bridge = tmp / "otel", tmp / "most" / "bridge"
    otel.mkdir()
    bridge.mkdir(parents=True)
    half = len(records) // 2
    for name, part in (("logs.jsonl", records[:half]), ("logs-2026-12-14T10-00-00.000.jsonl", records[half:])):
        line = {"resourceLogs": [{"scopeLogs": [{"logRecords": part}]}]}
        (otel / name).write_text(json.dumps(line) + "\nnení json\n", encoding="utf-8")
    env = dict(os.environ, HOME=str(tmp), GOTHELPER_OTEL_DIR=str(otel), GOTHELPER_BRIDGE_DIR=str(bridge))
    out = subprocess.run([sys.executable, str(script), "analytika", day], env=env, capture_output=True, text=True)
    check(out.returncode == 0, "příkaz selhal: " + out.stderr[-400:])
    data = json.loads((tmp / "most" / "prehled" / (day + "-otel.json")).read_text(encoding="utf-8"))
    check(data["cena_usd"] == 5.0, "cena %r (včerejšek se nesmí počítat)" % data["cena_usd"])
    check(data["session"] == 2 and data["dotazy"] == 3 and data["cache_hit_pct"] == 67, "session/dotazy/cache %r" % data)
    check(data["cekani_povoleni_min"] == 1.0, "čekání na povolení %r" % data["cekani_povoleni_min"])
    check("PermissionRequest" not in data["hooky"] and data["hooky"]["PreToolUse"]["celkem_s"] == 0.2, "hooky %r" % data["hooky"])
    check(data["nastroje"]["Bash"] == {"pocet": 2, "chyby": 1} and data["chyby_api"] == 1, "nástroje %r" % data["nastroje"])
    check(data["po_session"][0]["session"] == "bbbb2222", "řazení podle ceny %r" % data["po_session"])
    text = (tmp / "most" / "prehled" / (day + "-otel.txt")).read_text(encoding="utf-8")
    check(text.startswith("2 session, $5.00") and "bbbb2222" in text, "text pro Přehled dne %r" % text)
    bad = subprocess.run([sys.executable, str(script), "analytika", "14.12."], env=env, capture_output=True, text=True)
    check(bad.returncode != 0, "špatné datum mělo selhat")
print("OTEL-OK")
