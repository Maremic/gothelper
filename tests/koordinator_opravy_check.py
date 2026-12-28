"""Kontrola tří oprav koordinátora z testu 11. 12. 2026 (connector/connect.py), bez Claude Code – spouštění workerů,
`claude agents` a přepisy session jsou podvržené. Spuštění: python3 tests/koordinator_opravy_check.py  → KOORD-OK.

1) Následník dostane závěry předchůdců rovnou v zadání (predecessor_conclusions) a `connect.py workers` z workera
   ukáže workery jeho koordinátora (dřív „Žádní workeři“).
2) Závěr workera není jeho odpověď na připomínku hlídače předávky (worker_conclusion) a workerům se připomínka neposílá.
3) Složka bez důvěry v aktivním profilu (CLAUDE_CONFIG_DIR) se odhalí před spuštěním, s přesným příkazem (trust_problem)."""
import contextlib
import hashlib
import importlib.util
import io
import json
import os
import subprocess
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("koordinator_opravy_check: " + what)


def text_row(kind, text):
    content = text if kind == "user" else [{"type": "text", "text": text}]
    return {"type": kind, "message": {"content": content}}


def hook_row(reason):
    return {"type": "attachment", "attachment": {"type": "hook_blocking_error", "hookName": "Stop", "hookEvent": "Stop",
                                                 "blockingError": {"blockingError": reason}}}


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, repo = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekty" / "repo"
    profile = home / ".claude-firma"
    for folder in (root, home, repo, profile):
        folder.mkdir(parents=True)
    subprocess.run(["git", "init", "-q", str(repo)], check=True)
    os.environ["HOME"] = str(home)
    os.environ["CLAUDE_CONFIG_DIR"] = str(profile)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)
    # Ať test nezávisí na tom, kolik paměti má počítač zrovna volné (hlídání paměti zkouší pamet_workeru_check.py).
    connect.worker_room = lambda *_: ("vypnuto", None, "")

    def trust(*folders, config=profile / ".claude.json"):
        config.write_text(json.dumps({"projects": {str(f): {"hasTrustDialogAccepted": True} for f in folders}}), encoding="utf-8")

    # ---- 3) důvěra ke složce podle aktivního profilu ----
    check(connect.trust_problem(repo) == "", "bez .claude.json se nemá nic hlásit (rozhodne Claude Code)")
    trust(repo, config=home / ".claude.json")          # potvrzeno pod druhým profilem – tomuhle nepomůže
    trust(tmp / "jinde")
    problem = connect.trust_problem(repo)
    check("není v profilu " + str(profile / ".claude.json") in problem, "důvěra z jiného profilu prošla: " + problem)
    check("cd " + str(repo) + " && CLAUDE_CONFIG_DIR=" + str(profile) + " claude" in problem, "chybí přesný příkaz: " + problem)
    trust("/", str(home))                               # kořen a domov se nepočítají
    check(connect.trust_problem(repo) != "", "kořen nebo domov udělil důvěru")
    trust(repo.parent)                                  # nadřazená složka projektu ano
    check(connect.trust_problem(repo) == "", "důvěra nadřazené složky neplatí")
    trust(repo)
    check(connect.trust_problem(repo) == "", "důvěryhodná složka hlášena")
    del os.environ["CLAUDE_CONFIG_DIR"]                 # bez profilu = ~/.claude.json, příkaz bez proměnné
    trust(tmp / "jinde", config=home / ".claude.json")
    problem = connect.trust_problem(repo)
    check("cd " + str(repo) + " && claude\n" in problem, "příkaz bez profilu: " + problem)
    os.environ["CLAUDE_CONFIG_DIR"] = str(profile)

    coordinator = "c" * 32
    agents, launched = {}, []

    def fake_launch(name, place, prompt, prepared=False, model=""):
        ident = "%06x" % (len(launched) + 1)
        launched.append((name, prompt))
        agents[ident] = {"state": "working", "sessionId": "sess-" + name, "cwd": str(place / ".claude" / "worktrees" / name)}
        return ident, agents[ident]

    connect.own_session_key = lambda: coordinator
    connect.agents_by_id = lambda: dict(agents)
    connect.launch_worker = fake_launch

    def spawn(name, after=(), prompt="zadání"):
        connect.sys.stdin = io.StringIO(prompt)
        out = io.StringIO()
        try:
            with contextlib.redirect_stdout(out):
                connect.spawn_worker(root, name, str(repo), after)
        except SystemExit as stop:
            return "EXIT " + str(stop)
        return out.getvalue()

    # Nedůvěryhodná složka: worker se nespustí ani nezapíše (ani s --po, aby nespadl až po hodinách čekání).
    trust(tmp / "jinde")
    check(spawn("w-a").startswith("EXIT Složka " + str(repo) + " není v profilu"), "nedůvěryhodná složka prošla")
    check(not launched and connect.worker_lines(root, coordinator) == [], "po odmítnutí se něco spustilo/zapsalo")
    trust(repo)

    # ---- 2) závěr workera bez dovětku k připomínce předávky ----
    def transcript(session, rows):
        folder = home / ".claude" / "projects" / "-repo"
        folder.mkdir(parents=True, exist_ok=True)
        (folder / (session + ".jsonl")).write_text("".join(json.dumps(r, ensure_ascii=False) + "\n" for r in rows), encoding="utf-8")

    reminder = connect.HANDOFF_MARK + ": v téhle session proběhlo commit – a kontext se od té doby nezapsal. Teď ho krátce zapiš."
    check(spawn("w-a").startswith("Worker w-a běží"), "w-a se nespustil")
    transcript("sess-w-a", [text_row("user", "zadání A"), text_row("assistant", "Pracuji."),
                            text_row("assistant", "Závěr A: větev w-a, commit abc123, testy OK."),
                            hook_row(reminder), {"type": "system", "subtype": "stop_hook_summary"},
                            text_row("assistant", "Kontext není potřeba zapisovat: zkušební commit.\n\nStav: hotovo")])
    check(connect.worker_conclusion("sess-w-a") == "Závěr A: větev w-a, commit abc123, testy OK.",
          "závěr je dovětek k hooku: " + connect.worker_conclusion("sess-w-a"))
    # Jiný Stop hook (např. „Stav: navazuji“) dovětek nedělá – práce za ním je skutečná.
    transcript("sess-x", [text_row("user", "z"), text_row("assistant", "mezikrok"), hook_row("Pokračuj, Stav: navazuji."),
                          text_row("assistant", "Opravdový závěr po pokračování.")])
    check(connect.worker_conclusion("sess-x") == "Opravdový závěr po pokračování.", "jiný hook zahodil závěr")
    # Po nové zprávě (dotaz z pultu) platí zase nová odpověď.
    transcript("sess-y", [text_row("user", "z"), text_row("assistant", "Závěr 1"), hook_row(reminder), text_row("assistant", "dovětek"),
                          text_row("user", "A co testy?"), text_row("assistant", "Testy prošly, závěr 2.")])
    check(connect.worker_conclusion("sess-y") == "Testy prošly, závěr 2.", "odpověď po nové zprávě se nevzala")
    check(connect.worker_conclusion("neni") == "" and connect.worker_conclusion("") == "", "chybějící přepis")

    # Hlídač předávky workera nezastaví, obyčejnou session ano.
    worker_key = hashlib.sha256(b"sess-w-a").hexdigest()[:32]
    plain_key = "e" * 32
    for key in (worker_key, plain_key):
        connect.MILESTONE_DIR.mkdir(parents=True, exist_ok=True)
        (connect.MILESTONE_DIR / (key + ".json")).write_text(json.dumps({"pending": ["commit"]}), encoding="utf-8")
    out = io.StringIO()
    with contextlib.redirect_stdout(out):
        check(connect.handoff_reminder(root, worker_key, {}) is False, "hlídač předávky zastavil workera")
        check(connect.handoff_reminder(root, plain_key, {}) is True, "hlídač předávky nezastavil obyčejnou session")
    check(connect.HANDOFF_MARK in out.getvalue(), "připomínka nezačíná značkou, podle které se pozná dovětek")

    # ---- 1) následník dostane závěry předchůdců v zadání ----
    check("čeká na w-a" in spawn("w-b", ["w-a"], "zadání B"), "w-b nečeká")
    agents["000001"]["state"] = "done"
    _, _, started = connect.schedule_workers(root, coordinator, dict(agents))
    check(started == ["w-b"], "w-b se nespustil: " + str(started))
    prompt = launched[-1][1]
    check(prompt.startswith("zadání B") and "### w-a" in prompt and "commit abc123" in prompt, "zadání w-b bez závěru w-a: " + prompt)
    check("Kontext není potřeba" not in prompt, "do zadání se dostal dovětek k hooku")

    # `connect.py workers` z workera: vypíše workery koordinátora i se závěrem předchůdce.
    connect.own_session_key = lambda: hashlib.sha256(b"sess-w-b").hexdigest()[:32]
    out = io.StringIO()
    with contextlib.redirect_stdout(out):
        connect.list_workers(root)
    shown = out.getvalue()
    check("Jsi worker w-b" in shown and "## w-a · hotovo" in shown and "commit abc123" in shown, "workers z workera: " + shown)
    connect.own_session_key = lambda: "9" * 32
    out = io.StringIO()
    with contextlib.redirect_stdout(out):
        connect.list_workers(root)
    check(out.getvalue().strip() == "Žádní workeři.", "cizí session vidí workery: " + out.getvalue())

print("KOORD-OK")
