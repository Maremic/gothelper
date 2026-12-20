"""Kontrola nástrojů mcp__gothelper__prod_errors a mcp__gothelper__prod_error_mark (connector/connect.py), bez Abyssy: místo ní odpovídá
vlákno v testu. Spuštění: python3 tests/prod_errors_check.py  → PROD-ERRORS-OK. Běží v dočasné složce, nic jiného nemění.

Proč (14. 12. 2026): Claude má udržovat přehled chyb z produ bez klikání do oken. Kniha otisků žije v paměti Abyssy, takže
konektor nesmí psát do otisky.tsv – posílá žádost prodchyby-<id>.txt a Abyssa (windows/ProdWatch.cs ProdRequest) odpoví.
Hlídá se: tvar žádosti, předání odpovědi i cesty k záznamu chyby, vypínač (vypnuto / cist), vadná žádost se neodešle,
bez Abyssy chyba a v mostě po sobě nic nezůstane."""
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
ID = "4682cc68cd"


def check(ok, what):
    if not ok:
        raise SystemExit("prod_errors_check: " + what)


def fake_abyssa(root, mode, stop, seen):
    while not stop.is_set():
        (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")
        for request in root.glob("prodchyby-*.txt"):
            req = json.loads(request.read_text(encoding="utf-8"))
            request.unlink()
            seen.append(req)
            answer = {"rezim": mode, "hlidac": "Sleduji server · 3 známých chyb"}
            if mode == "vypnuto":
                answer["vysledek"] = "vypnuto"
            elif req["akce"] == "seznam":
                answer.update(vysledek="ok", znamych=3, posledni_deploy="16fd23d7e",
                              chyby=[{"id": ID, "popisek": "FioException v Fio.php", "stav": "hlidat", "na_svitku": True}])
            elif mode != "oznacovat":
                answer["vysledek"] = "jen-cteni"
            else:
                done = [{"id": i, "popisek": "Fio", "stav_text": "opraveno " + req["odkaz"]} for i in req["id"] if i == ID]
                answer.update(vysledek="ok" if done else "nenalezeno", oznaceno=done,
                              nenalezeno=[i for i in req["id"] if i != ID])
            (root / (request.stem + ".json")).write_text(json.dumps(answer), encoding="utf-8")
        time.sleep(0.05)


def call(env, cwd, name, arguments):
    messages = [{"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2025-06-18"}},
                {"jsonrpc": "2.0", "id": 2, "method": "tools/list"},
                {"jsonrpc": "2.0", "id": 3, "method": "tools/call", "params": {"name": name, "arguments": arguments}}]
    done = subprocess.run([sys.executable, "-I", str(connect), "serve"], input="\n".join(json.dumps(m) for m in messages) + "\n",
                          text=True, env=env, cwd=str(cwd), capture_output=True, timeout=40)
    replies = {r.get("id"): r for r in (json.loads(line) for line in done.stdout.splitlines() if line.strip())}
    check(any(t["name"] == name for t in replies[2]["result"]["tools"]), name + " chybí v tools/list")
    return replies[3]


def run(root, env, work, mode, name, arguments):
    stop, seen = threading.Event(), []
    thread = threading.Thread(target=fake_abyssa, args=(root, mode, stop, seen), daemon=True)
    thread.start()
    time.sleep(0.2)
    try:
        reply = call(env, work, name, arguments)
    finally:
        stop.set()
        thread.join()
    check(not list(root.glob("prodchyby-*")), "žádost nebo odpověď zůstala v mostě (" + mode + ")")
    return reply.get("result", reply), seen


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt"
    for folder in (root, home, work, tmp / "Gothelper" / "chyby-prod"):
        folder.mkdir(parents=True)
    (tmp / "Gothelper" / "chyby-prod" / (ID + ".txt")).write_text("[2026-12-14] production.ERROR: Fio", encoding="utf-8")
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    env.pop("CLAUDE_CONFIG_DIR", None)

    result = call(env, work, "prod_errors", {})["result"]
    check(result.get("isError") and "neběží" in result["content"][0]["text"], "bez Abyssy má přijít chyba: " + str(result))

    result, seen = run(root, env, work, "cist", "prod_errors", {"dni": 3})
    data = json.loads(result["content"][0]["text"])
    check(seen == [{"akce": "seznam", "dni": 3, "slozka": "projekt"}], "žádost o seznam: " + str(seen))
    check(data["chyby"][0]["id"] == ID and data["chyby"][0]["soubor"].endswith(ID + ".txt") and data["posledni_deploy"] == "16fd23d7e",
          "seznam má nést chyby, cestu k záznamu a poslední deploy: " + str(data))

    mark = {"id": [ID, "0000000000"], "stav": "opraveno", "odkaz": " 61d04cb5e "}
    result, seen = run(root, env, work, "oznacovat", "prod_error_mark", mark)
    text = result["content"][0]["text"]
    check(seen == [{"akce": "oznacit", "id": [ID, "0000000000"], "stav": "opraveno", "odkaz": "61d04cb5e", "slozka": "projekt"}],
          "žádost o označení: " + str(seen))
    check(not result.get("isError") and "opraveno 61d04cb5e" in text and "0000000000" in text, "označení a nenalezené id: " + text)

    result, _ = run(root, env, work, "cist", "prod_error_mark", {"id": [ID], "stav": "resi", "odkaz": "#456"})
    check(result.get("isError") and "claude = oznacovat" in result["content"][0]["text"], "režim cist nesmí měnit stav: " + str(result))
    result, _ = run(root, env, work, "vypnuto", "prod_errors", {})
    check(result.get("isError") and "vypnul" in result["content"][0]["text"], "vypnuto: " + str(result))

    for bad in ({"id": [ID], "stav": "opraveno", "odkaz": "#456"}, {"id": [ID], "stav": "resi"}, {"id": ["XYZ"], "stav": "hlidat"},
                {"id": [ID], "stav": "smazat"}):
        reply = call(env, work, "prod_error_mark", bad)
        check(("error" in reply or reply.get("result", {}).get("isError")) and not list(root.glob("prodchyby-*")),
              "vadná žádost se nemá odeslat: " + str(bad) + " → " + str(reply))

print("PROD-ERRORS-OK")
