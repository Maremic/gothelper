"""Kontrola obnovy session po restartu (connector/connect.py: restore_capture, restore_open, `obnova-sken`, `obnovit`), bez Abyssy.
Spuštění: python3 tests/restore_check.py  → RESTORE-OK. Běží v dočasné složce (vlastní HOME, most, falešný claude), nic jiného nemění.

Proč (rozhodnutí 16. 12. 2026): restart počítače shodil 26 session a obnovovaly se ručně. Svitky spadlých session se teď před
smazáním zapíšou do obnova.json, rozdělené na rozdělané / čekající / řetěz / hotové / workery, a `connect.py obnovit` je vrátí
přes claude --resume ve složce projektu (koordinátor dostane seznam workerů, řetěz novou session z předávky)."""
import hashlib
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
        raise SystemExit("restore_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work, tools = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt", tmp / "bin"
    for folder in (root, home, work / "podslozka", tools):
        folder.mkdir(parents=True)
    fake = tools / "claude"
    fake.write_text("#!/bin/sh\npwd\nfor a in \"$@\"; do printf 'ARG:%s\\n' \"$a\"; done\n", encoding="utf-8")
    fake.chmod(0o755)
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root), PATH=str(tools) + os.pathsep + os.environ["PATH"])
    env.pop("CLAUDE_CONFIG_DIR", None)
    transcript = tmp / "prepis.jsonl"
    transcript.write_text(json.dumps({"type": "mode"}) + "\n" + json.dumps({"type": "user", "cwd": str(work)}) + "\n", encoding="utf-8")

    # Přepis, který končí uprostřed příkazu: první krok má výsledek, push a čtení ne (quest:249).
    cut = tmp / "useknuty.jsonl"
    step = lambda ident, name, data: json.dumps({"type": "assistant", "timestamp": "2026-12-16T10:00:00Z", "message": {"content": [
        {"type": "tool_use", "id": ident, "name": name, "input": data}]}})
    cut.write_text("\n".join([
        json.dumps({"type": "user", "cwd": str(work)}), step("a", "Bash", {"command": "git commit -m hotovy-krok"}),
        json.dumps({"type": "user", "message": {"content": [{"type": "tool_result", "tool_use_id": "a", "content": "ok"}]}}),
        step("a", "Bash", {"command": "git commit -m hotovy-krok"}).replace('"assistant"', '"api-request-blob"'),   # opis hotového kroku
        step("b", "Bash", {"command": "git push origin zkouska"}), step("c", "Read", {"file_path": "/x/jen-cteni.txt"})]) + "\n", encoding="utf-8")

    def session(key, state, sid, pane="", transcript=transcript):
        # 13 řádků svitku: stav, činnost, složka, zadání, čas, cwd, id, distribuce, přepis, název, místo, účet, panel tmuxu
        (root / ("session-" + key + ".txt")).write_text("\n".join([state, "edit", "projekt", "zadání", "0", str(work / "podslozka"), sid,
                                                                     "Ubuntu", str(transcript), "Název " + key[:4], "", str(home / ".claude-firma"), pane]) + "\n", encoding="utf-8")

    session("e" * 32, "working", "77777777-7777-7777-7777-777777777777", transcript=cut)   # spadla uprostřed pushe
    keys = {name: name[0] * 32 for name in ("aprace", "bceka", "chotovo", "dretez")}
    session(keys["aprace"], "working", "11111111-1111-1111-1111-111111111111", "%3")
    session(keys["bceka"], "idle", "22222222-2222-2222-2222-222222222222")
    (root / ("brief-" + keys["bceka"] + ".txt")).write_text("question\nMám pushnout?\n", encoding="utf-8")
    session(keys["chotovo"], "idle", "33333333-3333-3333-3333-333333333333")
    (root / ("brief-" + keys["chotovo"] + ".txt")).write_text("done\n\nVše hotové\n", encoding="utf-8")
    session(keys["dretez"], "idle", "44444444-4444-4444-4444-444444444444", transcript=cut)
    handoff = tmp / "predavka.md"
    handoff.write_text("Předávka: zbývá krok 3.\n", encoding="utf-8")
    (root / ("handoff-" + keys["dretez"] + ".txt")).write_text("ready\n" + str(handoff) + "\n", encoding="utf-8")
    worker = "55555555-5555-5555-5555-555555555555"
    worker_key = hashlib.sha256(worker.encode()).hexdigest()[:32]
    session(worker_key, "working", worker, transcript=cut)
    (root / ("workers-" + keys["aprace"] + ".txt")).write_text("\t".join(["w-testy", "bg1", worker, "/tmp/wt-x", "2026-12-16 11:00", "", "", "", ""]) + "\n", encoding="utf-8")
    # Svitky zapsané 2 hodiny zpátky, WSL v testu „běží“ hodinu (viz run): psaly se před jeho startem, takže jejich session
    # spadly; mladší než stari_dni → zachytí se.
    old = time.time() - 7200
    for path in root.glob("session-*.txt"):
        os.utime(path, (old, old))

    # Konektor pozná spadlou session podle /proc/uptime (svitek starší než start WSL). Skutečná doba běhu počítače by výsledek
    # testu měnila (17. 12. 2026 padal, jakmile WSL běželo déle než 2 hodiny), proto ji test konektoru podstrčí pevnou.
    # Falešný claude hned skončí, hlídač náběhu (quest:284) by ho proto právem vrátil do nabídky: tady je vypnutý, zkouší se níž.
    uptime = ("import builtins, io, runpy, subprocess, sys; real = builtins.open; popen = subprocess.Popen; "
              "subprocess.Popen = type('P', (popen,), {'__init__': lambda s, a, *r, **k: popen.__init__(s, ['true'] if 'obnova-hlidac' in a else a, *r, **k)}); "
              "builtins.open = lambda p, *a, **k: io.StringIO('3600.00 0.00') if p == '/proc/uptime' else real(p, *a, **k); "
              "sys.argv = sys.argv[1:]; runpy.run_path(sys.argv[0], run_name='__main__')")

    def run(*args):
        return subprocess.run([sys.executable, "-I", "-c", uptime, str(connect)] + list(args), env=env, cwd=str(tmp), text=True,
                              capture_output=True, check=True).stdout

    run("obnova-sken")
    check(not list(root.glob("session-*.txt")), "spadlé svitky měly zmizet z mostu")
    check((tmp / "Gothelper" / "obnova.txt").exists(), "obnova.txt s výchozím nastavením chybí")
    data = json.loads((tmp / "Gothelper" / "obnova.json").read_text(encoding="utf-8"))
    groups = {e["key"]: e for e in data["sessions"]}
    check(len(groups) == 6, "čekal jsem 6 zachycených session, je " + str(len(groups)))
    check(groups[keys["aprace"]]["group"] == "rozdelane", "pracující session = rozdělaná")
    check(groups[keys["bceka"]]["group"] == "ceka" and "pushnout" in groups[keys["bceka"]]["detail"], "otázka = čeká na tebe")
    check(groups[keys["chotovo"]]["group"] == "hotovo", "hotová session = hotovo")
    check(groups[keys["dretez"]]["group"] == "retez" and groups[keys["dretez"]].get("prompt"), "předávka bez nástupce = řetěz s promptem")
    check(groups[worker_key]["group"] == "worker" and groups[worker_key]["coordinator"] == keys["aprace"], "worker patří koordinátorovi")
    check(groups[keys["aprace"]]["cwd"] == str(work), "složka projektu z přepisu, ne podsložka ze svitku")
    check("zachyceno" in (tmp / "Gothelper" / "obnova.log").read_text(encoding="utf-8"), "zachycení chybí v obnova.log")

    out = run("obnovit", keys["aprace"])
    check(out.splitlines()[0] == str(work), "claude --resume musí běžet ve složce projektu")
    check("ARG:--resume" in out and "ARG:11111111-1111-1111-1111-111111111111" in out, "koordinátor se obnoví přes --resume")
    check("w-testy" in out and worker in out, "koordinátor dostane seznam workerů")
    check("Poslední příkaz" not in out, "koordinátor má vlastní zprávu")

    def warned(text):
        return "git push origin zkouska" in text and "ověř" in text and "hotovy-krok" not in text and "jen-cteni" not in text

    check(warned(out), "koordinátor se nedozvěděl o přerušeném kroku workera (nebo dostal i hotové a čtecí): " + out)
    out = run("obnovit", "e" * 32)
    check(warned(out) and "Poslední příkaz mohl" in out and "--resume" in out, "obnovená session se nedozvěděla o přerušeném pushi: " + out)
    out = run("obnovit", keys["bceka"])
    check(out.count("ARG:") == 2, "čekající session se obnoví bez zprávy navíc")
    out = run("obnovit", keys["dretez"])
    check("--resume" not in out and str(handoff) in out and "díl 2" in out, "řetěz = nová session z předávky, další díl")
    check(warned(out), "nástupce se nedozvěděl o přerušeném kroku: " + out)
    # Abyssa po rozhodnutí přejmenuje obnova.json; právě spouštěná session ho najde i tak.
    (tmp / "Gothelper" / "obnova.json").rename(tmp / "Gothelper" / "obnova-vyrizeno.json")
    check("ARG:--resume" in run("obnovit", keys["chotovo"]), "obnovit čte i obnova-vyrizeno.json")

    check("[Abyssa · koordinátor po " + keys["aprace"] + "]" in run("obnovit", keys["aprace"]), "kopie na jiném účtu by své workery nenašla")

    # Přepis s nulami na konci (výpadek proudu): před otevřením se odříznou, zbytek zůstane (quest:221).
    saved = home / ".claude" / "projects" / "-projekt" / "11111111-1111-1111-1111-111111111111.jsonl"
    saved.parent.mkdir(parents=True)
    saved.write_bytes(b'{"a": "\\u0000"}\n{"b": 2}' + b"\0" * 70000)
    run("obnovit", keys["aprace"])
    check(saved.read_bytes() == b'{"a": "\\u0000"}\n{"b": 2}\n', "nuly na konci přepisu: " + repr(saved.read_bytes()[-40:]))
    run("obnovit", keys["aprace"])
    check(saved.read_bytes() == b'{"a": "\\u0000"}\n{"b": 2}\n', "zdravý přepis se nesmí měnit")

    # Claude se zrovna přeinstalovává (quest:221): počkat na něj; nevrátí-li se, session zůstane v nabídce i s workery.
    good = fake.read_text(encoding="utf-8")
    fake.write_text("#!/bin/sh\nif [ ! -e " + str(tmp / "podruhe") + " ]; then touch " + str(tmp / "podruhe") + "; exit 1; fi\n" + good[len("#!/bin/sh\n"):], encoding="utf-8")
    check("ARG:--resume" in run("obnovit", keys["chotovo"]) and (tmp / "podruhe").exists(), "obnova nepočkala, až claude naběhne")
    fake.write_text("#!/bin/sh\nexit 1\n", encoding="utf-8")
    code = ("import importlib.util as u, sys; from pathlib import Path; s = u.spec_from_file_location('connect', sys.argv[1]); "
            "c = u.module_from_spec(s); s.loader.exec_module(c); c.CLAUDE_WAIT = 0; c.restore_open(Path(sys.argv[2]), sys.argv[3])")
    done = subprocess.run([sys.executable, "-c", code, str(connect), str(root), keys["aprace"]], env=env, cwd=work, capture_output=True, text=True)
    check(done.returncode and "vrátila do nabídky" in done.stderr, "nefunkční claude: " + done.stdout + done.stderr[-400:])
    offered = json.loads((tmp / "Gothelper" / "obnova.json").read_text(encoding="utf-8"))["sessions"]
    check({e["key"] for e in offered} > {keys["aprace"]} and any(e["group"] == "worker" for e in offered), "session se do nabídky nevrátila: " + str(offered))
    check("nepovedlo se" in (tmp / "Gothelper" / "obnova.log").read_text(encoding="utf-8"), "neúspěch chybí v obnova.log")
    fake.write_text(good, encoding="utf-8")

    # Naběhla opravdu? (quest:284) Claude, který hned skončí, se vrátí do nabídky; ten, který se ohlásí a vydrží, ne.
    offer, log = tmp / "Gothelper" / "obnova.json", tmp / "Gothelper" / "obnova.log"

    def attempt(key, setup=""):
        """Abyssa kartu odškrtla (obnova-vyrizeno.json) a otevřela session i s hlídačem."""
        if offer.exists():
            os.replace(offer, tmp / "Gothelper" / "obnova-vyrizeno.json")
        script = ("import importlib.util as u, sys; from pathlib import Path; s = u.spec_from_file_location('connect', sys.argv[1]); "
                  "c = u.module_from_spec(s); s.loader.exec_module(c); " + setup + "c.restore_open(Path(sys.argv[2]), sys.argv[3])")
        return subprocess.run([sys.executable, "-c", script, str(connect), str(root), key], env=env, cwd=work, capture_output=True, text=True, timeout=60)

    def until(ready, what, limit=30):
        deadline = time.time() + limit
        while not ready():
            check(time.time() < deadline, what)
            time.sleep(0.2)

    def returned(key):
        rows = json.loads(offer.read_text(encoding="utf-8"))["sessions"] if offer.exists() else []
        return next((e for e in rows if e["key"] == key), None)

    for count in (1, 2):
        attempt(keys["aprace"])
        until(lambda: (returned(keys["aprace"]) or {}).get("failed") == count, "session, která hned skončila, se nevrátila do nabídky")
    row = returned(keys["aprace"])
    check(row["detail"].count("nepovedla") == 1 and "2×" in row["detail"], "důvod v nabídce: " + row["detail"])
    check(any(e["group"] == "worker" for e in json.loads(offer.read_text(encoding="utf-8"))["sessions"]), "s koordinátorem se vrátí i workeři")
    # Řetěz: první neúspěšný start si nesmí nechat zabrané místo nástupce, jinak by se druhý odmítl.
    offer.write_text(json.dumps(data), encoding="utf-8")   # původní nabídka se všemi zachycenými session
    attempt(keys["dretez"])
    until(lambda: returned(keys["dretez"]), "řetěz se nevrátil do nabídky")
    check("díl 2" in attempt(keys["dretez"]).stdout, "druhý pokus o řetěz se odmítl")
    until(lambda: (returned(keys["dretez"]) or {}).get("failed") == 2, "řetěz se podruhé nevrátil")
    # Cizí vlastník dočasné složky: Claude se vůbec nespustí a hláška řekne proč.
    offer.write_text(json.dumps(data), encoding="utf-8")
    done = attempt(keys["aprace"], "c.task_outputs = lambda: Path('/'); ")
    check(done.returncode and "patří jinému uživateli" in done.stderr and "ARG:" not in done.stdout, "cizí vlastník složky: " + done.stdout + done.stderr)
    check(returned(keys["aprace"])["failed"] == 1, "cizí vlastník: session se nevrátila do nabídky")
    # Živá session: ohlásí se v sessions/<pid>.json a vydrží → do nabídky se nevrací.
    os.replace(offer, tmp / "Gothelper" / "obnova-vyrizeno.json")
    (home / ".claude" / "sessions").mkdir(parents=True, exist_ok=True)
    living = subprocess.Popen(["sleep", "60"])
    watch = ("import importlib.util as u, sys; from pathlib import Path; s = u.spec_from_file_location('connect', sys.argv[1]); "
             "c = u.module_from_spec(s); s.loader.exec_module(c); c.RESTORE_SETTLED = 2; pid = int(sys.argv[4]); "
             "c.watch_restore(Path(sys.argv[2]), sys.argv[3], pid, str(c.process_identity(pid)[1]))")
    try:
        (home / ".claude" / "sessions" / (str(living.pid) + ".json")).write_text(json.dumps({"pid": living.pid, "sessionId": "x",
            "procStart": Path("/proc/%d/stat" % living.pid).read_text().rpartition(")")[2].split()[19]}), encoding="utf-8")
        subprocess.run([sys.executable, "-c", watch, str(connect), str(root), keys["aprace"], str(living.pid)], env=env, check=True, timeout=30)
    finally:
        living.kill()
        living.wait()
    check(not offer.exists() and "naběhla" in log.read_text(encoding="utf-8"), "živá session se vrátila do nabídky")

    # Vypnuto: nic se nezachytí, svitky se jen smažou jako dřív.
    (tmp / "Gothelper" / "obnova.txt").write_text("rezim = vypnuto\n", encoding="utf-8")
    session("f" * 32, "working", "66666666-6666-6666-6666-666666666666")
    os.utime(root / ("session-" + "f" * 32 + ".txt"), (old, old))
    run("obnova-sken")
    check(not (tmp / "Gothelper" / "obnova.json").exists(), "vypnutá obnova nemá nic zapsat")
    check(not (root / ("session-" + "f" * 32 + ".txt")).exists(), "i vypnutá obnova svitek smaže")

print("RESTORE-OK")
