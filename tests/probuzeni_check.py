"""Probuzení sessions po obnově limitu (connector/connect.py wake_after_limit), bez Abyssy a bez skutečného Clauda.
Spuštění: python3 tests/probuzeni_check.py  → PROBUZENI-OK. Běží v dočasné složce (vlastní HOME a most).

Proč (rozhodnutí 17. 12. 2026): workery na pozadí a sessions po týdenním limitu Claude Code sám nerozběhne."""
import hashlib
import importlib.util
import json
import os
import subprocess
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("probuzeni_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    home, root = tmp / "home", tmp / "Gothelper" / "most"
    root.mkdir(parents=True)
    account = home / ".claude"
    (account / "sessions").mkdir(parents=True)
    (account / "projects" / "p").mkdir(parents=True)
    os.environ.update(HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    os.environ.pop("CLAUDE_CONFIG_DIR", None)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)
    now = time.time()
    RESET = now - 600
    sent = []
    connect.deliver = lambda key, text, priority=None, prefix=None: sent.append((key, prefix + text))
    process = subprocess.Popen(["sleep", "60"])
    (root.parent / "probuzeni.txt").write_text("rezim = provadet\nnajednou = 10\n", encoding="utf-8")

    def limit(reset):
        return {"type": "assistant", "error": "rate_limit", "quotaLimits": {"resetsAt": reset}, "message": {"content": [{"type": "text", "text": "limit"}]}}

    def system(text):
        return {"type": "system", "subtype": "informational", "content": text}

    def key_of(ident):
        return hashlib.sha256(ident.encode()).hexdigest()[:32]

    def run(rows, status="idle", **kw):
        """Jediná session s daným přepisem; vrátí výsledky jedné kontroly."""
        run.n += 1
        ident = "%08d-aaaa" % run.n
        for old in (account / "sessions").glob("*.json"):
            old.unlink()
        (account / "sessions" / (str(process.pid) + ".json")).write_text(json.dumps(
            {"pid": process.pid, "sessionId": ident, "name": "w-" + str(run.n), "status": status}))
        (account / "projects" / "p" / (ident + ".jsonl")).write_text("".join(json.dumps(r) + "\n" for r in rows))
        if kw.pop("handed", False):
            (root / ("handed-" + key_of(ident) + ".txt")).write_text("handed")
        return [row[0] for row in connect.wake_after_limit(root, now=kw.pop("at", now), **kw)]
    run.n = 0

    try:
        # 1. Worker po obnově: probudí se jednou, podruhé po téže obnově už ne. Zpráva se nevydává za uživatele.
        check(run([limit(RESET)]) == ["probuzena"], "worker po obnově se neprobudil")
        check("automaticky" in sent[-1][1] and "Není to souhlas" in sent[-1][1], "text zprávy: " + sent[-1][1])
        check(connect.wake_after_limit(root, now=now + 300) == [], "stejná session se budila dvakrát")
        # 1b. Poškozený řádek v záznamu nesmí schovat ty za ním; do nezapisovatelného záznamu se nebudí vůbec; převzatá
        # session se nebudí, ani když její proces skončil a značka v mostě zmizela (revize 17. 12. 2026).
        log = root.parent / "probuzeni.log"
        log.write_text("rozbitý řádek\n" + log.read_text(encoding="utf-8"), encoding="utf-8")
        check(connect.wake_after_limit(root, now=now + 300) == [], "poškozený záznam → budilo se znovu")
        saved, count = log.read_text(encoding="utf-8"), len(sent)
        log.unlink()
        log.mkdir()
        check(run([limit(RESET)]) == ["chyba"] and len(sent) == count, "budilo se bez možnosti zápisu do záznamu")
        log.rmdir()
        log.write_text(saved, encoding="utf-8")
        taken = key_of("%08d-aaaa" % (run.n + 1))
        connect.mark_handed(root, taken)
        (root / ("handed-" + taken + ".txt")).unlink()
        check(run([limit(RESET)]) == [], "převzatá session s ukončeným procesem se probudila")
        # 2. Nebudit: před obnovou, pracující, převzatá, po zrušení uživatelem, s novým zadáním, po dni, bez limitu.
        native = system("Usage limit reached · set to continue automatically at 2:20pm")
        for what, got in {
            "před obnovou": run([limit(now + 60)]),
            "pracující": run([limit(RESET)], status="busy"),
            "převzatá": run([limit(RESET)], handed=True),
            "zrušené čekání": run([limit(RESET), native, system("Automatic continue cancelled")]),
            "nové zadání": run([limit(RESET), {"type": "user", "message": {"content": "jedeme dál"}}]),
            "stará obnova": run([limit(now - 2 * 86400)]),
            "bez limitu": run([{"type": "assistant", "message": {"content": [{"type": "text", "text": "hotovo"}]}}]),
            "pokračuje Claude Code sám": run([limit(RESET), native]),
        }.items():
            check(got == [], what + ": nemělo se budit, " + str(got))
        # 3. Vlastní pokračování Claude Code se nepovedlo (uspaný počítač) → po čtvrt hodině navíc pomůže Abyssa.
        check(run([limit(RESET), native], at=now + 900) == ["probuzena"], "záloha za Claude Code nezabrala")
        # 4. Týden ještě vyčerpaný → nebudit. Po obnově týdne ano.
        limits = root / "limits-.claude.txt"
        limits.write_text("0\n0\n100\n" + str(int(now + 9999)) + "\n/x\n")
        check(run([limit(RESET)]) == [], "budilo se do vyčerpaného týdne")
        limits.write_text("100\n" + str(int(RESET)) + "\n100\n" + str(int(RESET)) + "\n/x\n")
        check(run([limit(RESET)]) == ["probuzena"], "po obnově týdne se nebudilo")
        # 5. Režimy a strop najednou.
        settings = root.parent / "probuzeni.txt"
        settings.write_text("rezim = navrhnout\n", encoding="utf-8")
        count = len(sent)
        check(run([limit(RESET)]) == ["ceka"] and len(sent) == count, "navrhnout nesmí nic poslat")
        check(run([limit(RESET)], force=True) == ["probuzena"], "klik v menu neprobudil")
        settings.write_text("rezim = vypnuto\n", encoding="utf-8")
        check(run([limit(RESET)]) == [], "vypnuto budilo")
        settings.write_text("rezim = provadet\nnajednou = 0\n", encoding="utf-8")
        check(run([limit(RESET)]) == ["pozdeji"], "strop najednou neplatí")
        # 5b. Worker, kterému Claude Code ukončil proces (zůstala jen uložená úloha): spustí se znovu pod stejným id,
        # ve své worktree, na svém účtu a s původními volbami. Úloha blokovaná otázkou na uživatele se nebudí.
        settings.write_text("rezim = provadet\n", encoding="utf-8")
        for old in (account / "sessions").glob("*.json"):
            old.unlink()
        seen, tree = tmp / "volani.json", tmp / "wt"
        tree.mkdir()
        fake = tmp / "claude"
        fake.write_text("#!/usr/bin/env python3\nimport json, os, sys\njson.dump([sys.argv[1:], os.getcwd(), sorted(k for k in os.environ "
                        "if k.startswith('CLAUDE'))], open(" + repr(str(seen)) + ", 'w'))\nprint('backgrounded · ffffffff · w')\n", encoding="utf-8")
        fake.chmod(0o755)
        connect.claude_cli = lambda: str(fake)
        os.environ["CLAUDE_CODE_SESSION_ID"] = "cizi"

        def parked(ident, rows):
            job = account / "jobs" / ident[:8]
            job.mkdir(parents=True)
            (job / "state.json").write_text(json.dumps({"state": "blocked", "sessionId": ident, "name": "w-spici", "cwd": str(tmp),
                                                        "worktreePath": str(tree), "respawnFlags": ["--name", "w-spici", "--model", "opus"]}))
            (account / "projects" / "p" / (ident + ".jsonl")).write_text("".join(json.dumps(r) + "\n" for r in rows))
        parked("eeeeeeee-1111", [{"type": "assistant", "message": {"content": [{"type": "text", "text": "Mám pushnout?"}]}}])
        check(connect.wake_after_limit(root, now=now) == [] and not seen.exists(), "budil se worker, který čeká na uživatele")
        parked("ffffffff-1111", [limit(RESET)])
        check([r[0] for r in connect.wake_after_limit(root, now=now)] == ["probuzena"], "uspaný worker se neprobudil")
        argv, cwd, names = json.loads(seen.read_text())
        check(len(argv) == 4 and argv[:3] == ["--resume", "ffffffff-1111", "--bg"] and "automaticky" in argv[3], "volby navíc založí kopii: " + str(argv))
        check(cwd == str(tree) and names == [], "složka nebo prostředí workera: " + str((cwd, names)))
        check(connect.wake_after_limit(root, now=now + 300) == [], "uspaný worker se spustil dvakrát")

        # 5c. Claude Code přesto založil kopii (jiné id) → zastavit a ohlásit, ne tvrdit, že worker pokračuje.
        parked("99999999-1111", [limit(RESET)])
        check([r[0] for r in connect.wake_after_limit(root, now=now)] == ["chyba"], "kopie prošla jako probuzený worker")
        check(json.loads(seen.read_text())[0] == ["stop", "ffffffff"], "kopie zůstala běžet")
        seen.unlink()
        check(connect.wake_after_limit(root, now=now + 300) == [] and not seen.exists(), "po kopii se zakládala další")
        for old in (account / "jobs").glob("*/state.json"):
            old.unlink()

        # 6. Nedoručitelná session: tři pokusy a dost.
        settings.write_text("rezim = provadet\n", encoding="utf-8")

        def broken(*args, **kw):
            raise ValueError("nemá schránku")
        connect.deliver = broken
        check(run([limit(RESET)]) == ["chyba"], "chyba doručení se neohlásila")
        more = [connect.wake_after_limit(root, now=now + i) for i in (1, 2, 3)]
        check([len(m) for m in more] == [1, 1, 0], "pokusy o doručení: " + str(more))
    finally:
        process.kill()
        process.wait()

print("PROBUZENI-OK")
