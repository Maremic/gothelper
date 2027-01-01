"""Kontrola stavu svitku, který konektor zapisuje z hooků Claude Code (connector/connect.py, hook), bez Abyssy.
Spuštění: python3 tests/hook_state_check.py  → HOOK-STATE-OK. Běží v dočasné složce (vlastní HOME i most), nic jiného nemění.

Proč (rozhodnutí 8. 12. 2026): doběhlá session nenaskočila na pult a neměla Ukončit. Konektor po Stop přepsal „idle“
na „done“, po konci pomocníka na „child_done“ a upozornění na nečinnost (idle_prompt) z ní udělalo „čeká na volbu“.
Test projde celé kolo: zadání → nástroj → pomocník → Stop → konec pomocníka → nečinnost → povolení → konec session."""
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent
connect = here / "connector" / "connect.py"


def check(ok, what):
    if not ok:
        raise SystemExit("hook_state_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work = tmp / "most", tmp / "home", tmp / "projekt"
    for folder in (root, home, work):
        folder.mkdir()
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    env.pop("GOTHELPER_QUIET", None)
    env.pop("CLAUDE_CONFIG_DIR", None)
    session = "test-session-1"

    def online():
        # Abyssa běží: status.txt mladší než 12 s (connect.py status).
        (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")

    def hook(event, **extra):
        online()
        data = {"session_id": session, "cwd": str(work), "transcript_path": str(tmp / "chybi.jsonl"), "hook_event_name": event}
        data.update(extra)
        return subprocess.run([sys.executable, "-I", str(connect), "hook", event], input=json.dumps(data), text=True,
                       env=env, cwd=str(tmp), check=True, capture_output=True).stdout

    def state():
        files = list(root.glob("session-*.txt"))
        return files[0].read_text(encoding="utf-8").splitlines()[0] if files else None

    hook("UserPromptSubmit", prompt="Oprav pult")
    check(state() == "working", "po zadání má být working, je " + repr(state()))
    line = list(root.glob("session-*.txt"))[0].read_text(encoding="utf-8").splitlines()
    check(line[3] == "Oprav pult", "zadání se nezapsalo do svitku: " + repr(line[3]))
    hook("PreToolUse", tool_name="Read", tool_input={"file_path": str(work / "a.txt")})
    check(state() == "working", "PreToolUse: " + repr(state()))

    def doing():
        return list(root.glob("session-*.txt"))[0].read_text(encoding="utf-8").splitlines()[1]

    # Slovo činnosti po doběhnutí nástroje (plán K1): po Bash „run“, po PostToolUse zpět „think“ – jinak hlídač zaseknutí
    # (Health.cs) měří přemýšlení delším prahem pro příkaz.
    hook("PreToolUse", tool_name="Bash", tool_input={"command": "ls"})
    check(doing() == "run", "PreToolUse Bash má dát run, je " + repr(doing()))
    hook("PostToolUse", tool_name="Bash", tool_input={"command": "ls"}, tool_response={})
    check(doing() == "think", "po PostToolUse má být think, je " + repr(doing()))
    # Doklad testů (quest:270): jen u workera a jen po příkazu, který zkouší kód, se zapíše otisk obsahu jeho složky.
    def tested(command):
        hook("PostToolUse", tool_name="Bash", tool_use_id="toolu_1", tool_input={"command": command}, tool_response={})
        runs = list(root.glob("testrun-*.txt"))
        return runs[0].read_text(encoding="utf-8").splitlines() if runs else None

    subprocess.run(["git", "init", "-q", str(work)], check=True, env=env)
    check(tested("pytest") is None, "otisk testů se zapsal i mimo workera")
    workers = root / "workers-koord.txt"
    workers.write_text("\t".join(["aa", "id", session, str(work), "1", "", "běží", "", ""]) + "\n", encoding="utf-8")
    check(tested("ls tests") is None, "čtení není běh testů")
    run = tested("pytest")
    check(run and run[0] == "toolu_1" and len(run[1]) == 40, "otisk běhu testů: " + repr(run))
    workers.unlink()
    hook("PreToolUse", tool_name="Bash", tool_input={"command": "false"})
    hook("PostToolUseFailure", tool_name="Bash", tool_input={"command": "false"}, error="exit 1")
    check(doing() == "think", "po PostToolUseFailure má být think, je " + repr(doing()))
    # Nejasný konec (quest:288): příkaz, který něco mění, po vypršení času → hned „ověř stav“, ne až po třetím selhání.
    def told(event, command, **extra):
        out = hook(event, tool_name="Bash", tool_input=dict({"command": command}, **extra.pop("vstup", {})), **extra)
        return json.loads(out)["hookSpecificOutput"]["additionalContext"] if out.strip() else ""

    dropped = "fatal: the remote end hung up unexpectedly"
    check("Neopakuj" in told("PostToolUseFailure", "git push origin vetev", error=dropped), "po spadlém pushi chybí „ověř stav“")
    check("možná už proběhl" in told("PreToolUse", "git push origin vetev"), "před opakováním nejasného kroku chybí připomínka")
    told("PostToolUseFailure", "gh issue create -t x", error="timed out")
    told("PostToolUse", "gh issue create -t x", tool_response={})
    check(not told("PreToolUse", "gh issue create -t x"), "po úspěchu se připomínka nemá opakovat")
    check(not told("PostToolUseFailure", "git push origin vetev", error="! [rejected] main -> main (fetch first)"), "jasné odmítnutí není nejasný konec")
    check(not told("PostToolUseFailure", "git push origin vetev", error="Could not resolve host: github.com"), "spojení nevzniklo, nic neproběhlo")
    check(not told("PostToolUseFailure", "pytest tests", error="Exit code 124 timed out"), "čtecí příkaz nemá varovat")
    check("běží dál" in told("PostToolUse", "ssh server ./nasadit", tool_response={"backgroundTaskId": "b1"}), "příkaz odsunutý na pozadí po vypršení času")
    check(not told("PostToolUse", "ssh server ./nasadit", vstup={"run_in_background": True}, tool_response={"backgroundTaskId": "b1"}), "záměrně na pozadí nevaruje")
    sent = hook("PostToolUseFailure", tool_name="mcp__slack__slack_send_message", tool_input={"text": "x"}, error="Request timed out")
    check("Neopakuj" in sent, "nástroj konektoru, který odesílá: " + repr(sent))
    check(not hook("PostToolUseFailure", tool_name="mcp__slack__slack_read_channel", tool_input={}, error="Request timed out").strip(), "čtení nevaruje")
    # Hodně různých chyb (quest:335): do „Čeká na tebe“ patří jen řada selhání bez jediného úspěchu. 1. 1. 2027 tam svítila
    # session, které se během čtvrt hodiny nepovedlo sedm různých kroků, ale desítky dalších mezi nimi prošly.
    def loop():
        files = list(root.glob("loop-*.txt"))
        return files[0].read_text(encoding="utf-8").splitlines()[:2] if files else None

    hook("UserPromptSubmit", prompt="Další úkol")
    for number in range(7):
        told("PostToolUseFailure", "ls chybi-" + str(number), error="exit 2")
        told("PostToolUse", "ls je-" + str(number), tool_response={})
    check(loop() is None, "selhání proložená úspěchy nejsou smyčka: " + repr(loop()))
    for number in range(6):
        told("PostToolUseFailure", "ls zase-" + str(number), error="exit 2")
    check(loop() == ["mnoho", "6"], "šest selhání za sebou má být smyčka: " + repr(loop()))
    told("PostToolUse", "ls je", tool_response={})
    check(loop() is None, "úspěšný krok má řadu selhání ukončit: " + repr(loop()))
    for number in range(3):
        told("PostToolUseFailure", "pytest tests", error="exit 1")
        told("PostToolUse", "ls je", tool_response={})
    check(loop() == ["stejne", "3"], "stejný příkaz selhávající dokola je smyčka i mezi úspěchy: " + repr(loop()))
    hook("UserPromptSubmit", prompt="Oprav pult")
    limits = root.parent / "hlidac.txt"
    limits.write_text("meni = muj-skript\\.sh\n", encoding="utf-8")
    check("Neopakuj" in told("PostToolUseFailure", "./muj-skript.sh", error="timed out"), "vlastní vzor meni neplatí")
    limits.write_text("nejiste = 0\n", encoding="utf-8")
    check(not told("PostToolUseFailure", "git push", error=dropped), "nejiste = 0 má hlášku vypnout")
    limits.unlink()
    hook("SubagentStart", agent_id="pomocnik-1")
    check(state() == "working", "začátek pomocníka nesmí měnit stav: " + repr(state()))
    hook("SubagentStop", agent_id="pomocnik-1")
    check(state() == "working", "konec pomocníka nesmí měnit stav: " + repr(state()))
    hook("Stop")
    check(state() == "idle", "po Stop má být idle (hotovo), je " + repr(state()))
    check(len(list(root.glob("done-*.txt"))) == 1, "po Stop chybí karta Hotovo")
    # Po doběhnutí: pomocník, kterého si Claude Code pouští sám (návrh dalšího zadání), a upozornění na nečinnost.
    hook("SubagentStart", agent_id="navrh")
    hook("SubagentStop", agent_id="navrh")
    check(state() == "idle", "pomocník po doběhnutí z hotové session udělal " + repr(state()))
    hook("Notification", notification_type="idle_prompt", message="Claude is waiting for your input")
    check(state() == "idle", "idle_prompt z hotové session udělal " + repr(state()))
    # Zastavený pomocník (TaskStop, 29. 12. 2026) neohlásí SubagentStop: jeho značka zůstala a session, která čekala
    # na uživatele, se tvářila až 12 h jako pracující. Platí seznam background_tasks, který Claude Code posílá se Stop.
    def helpers():
        return len(list(root.glob("child-*.txt")))

    def cards():
        return len(list(root.glob("done-*.txt")))

    before = cards()
    hook("UserPromptSubmit", prompt="Pusť dva pomocníky")
    hook("SubagentStart", agent_id="zastaveny")
    hook("SubagentStart", agent_id="bezici")
    hook("Stop", background_tasks=[{"id": "bezici", "type": "subagent", "status": "running"}])
    check(helpers() == 1 and cards() == before, "běžící pomocník má zůstat a karta počkat: " + repr((helpers(), cards() - before)))
    hook("Stop")
    check(helpers() == 1, "starší Claude Code seznam neposílá: značka se nesmí smazat naslepo")
    hook("Stop", background_tasks=[])
    check(helpers() == 0 and cards() == before + 1, "zastavený pomocník drží session jako pracující: " + repr((helpers(), cards() - before)))
    for card in root.glob("done-*.txt"):
        card.unlink()
    (root / "done-prvni.txt").write_text("done\n", encoding="utf-8")   # dál se počítá od jedné karty jako dřív
    # Skutečná volba (povolení) během práce: čeká na tebe.
    hook("UserPromptSubmit", prompt="Pokračuj")
    hook("Notification", notification_type="permission_prompt", message="Claude needs your permission")
    check(state() == "waiting", "povolení má být waiting, je " + repr(state()))
    hook("Notification", notification_type="idle_prompt")
    check(state() == "waiting", "idle_prompt nesmí shodit čekající volbu: " + repr(state()))
    hook("PostToolUse", tool_name="Bash", tool_input={"command": "true"}, tool_response={})
    check(state() == "working", "po volbě má pracovat: " + repr(state()))
    # Kolo ukončil limit účtu (StopFailure místo Stop, 9. 12. 2026): svitek hotový, aby šlo Navázat / Předat.
    hook("StopFailure", error="rate_limit", last_assistant_message="You've hit your 5-hour limit")
    check(state() == "idle", "po StopFailure má být idle, je " + repr(state()))
    brief = list(root.glob("brief-*.txt"))[0].read_text(encoding="utf-8").splitlines()
    check(brief[0] == "question|fail:rate_limit" and "limit" in brief[1], "pult nehlásí limit: " + repr(brief))
    check(len(list(root.glob("done-*.txt"))) == 2, "po StopFailure chybí karta pro pult")
    hook("SessionEnd")
    check(state() is None, "po SessionEnd má svitek zmizet, zůstal " + repr(state()))

    # Historie stavů (plán K2): každá událost jeden řádek v ~/.gothelper/udalosti/<den>.jsonl, se stavem PŘED událostí,
    # bez textu zadání a výstupů; vypínač v udalosti.txt.
    days = list((home / ".gothelper" / "udalosti").glob("*.jsonl"))
    check(len(days) == 1, "historie: čekal jsem jeden soubor dne, je " + repr(days))
    text = days[0].read_text(encoding="utf-8")
    rows = [json.loads(line) for line in text.splitlines()]
    # Pořadí hlídáme přes první výskyt, ne pevnou pozici: test výš volá i další nástroje (Bash), které se taky zapíšou.
    events = [r["event"] for r in rows]
    sub = next((r for r in rows if r["event"] == "SubagentStart"), {})
    check(events[:2] == ["UserPromptSubmit", "PreToolUse"] and "SubagentStart" in events, "historie: pořadí " + repr(events[:8]))
    check(rows[0]["before"] == "" and rows[1]["before"] == "working", "historie: stav před událostí " + repr(rows[:2]))
    check(rows[1].get("tool") == "Read" and sub.get("agent_id") == "pomocnik-1", "historie: nástroj/pomocník " + repr([rows[1], sub]))
    check(any(r.get("notification") == "permission_prompt" for r in rows), "historie: chybí čekání na povolení")
    check(any(r["event"] == "StopFailure" and r.get("error") == "rate_limit" for r in rows), "historie: StopFailure bez druhu chyby")
    check("Oprav pult" not in text and "5-hour" not in text, "historie nesmí obsahovat text zadání ani odpovědi")
    check(all(r["session"] == session and r["ts"].endswith("Z") for r in rows), "historie: session/čas")
    (tmp / "udalosti.txt").write_text("zapisovat = ne\n", encoding="utf-8")
    hook("UserPromptSubmit", prompt="dalsi")
    check(len(days[0].read_text(encoding="utf-8").splitlines()) == len(rows), "historie: zapisovat = ne se nedodrželo")

print("HOOK-STATE-OK")
