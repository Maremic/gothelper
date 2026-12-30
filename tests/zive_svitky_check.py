"""Svitky dlouho nečinných session (quest:244), bez Abyssy a bez skutečného Clauda.
Spuštění: python3 tests/zive_svitky_check.py  → ZIVE-SVITKY-OK. Běží v dočasné složce (vlastní HOME i most).

Proč (27. 12. 2026): Abyssa mazala svitek po 12 h bez zápisu, i když Claude běžel, a deset čekajících session zmizelo z pultu.
Tady: živá session starší 12 h v mostu zůstane, mrtvá zmizí, chybějící svitek živé se doplní (oba účty) a otázka session,
kterou Abyssa zavřela, přežije její konec i restart WSL a odpověď ji znovu otevře."""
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
        raise SystemExit("zive_svitky_check: " + what)


def key_of(session):
    return hashlib.sha256(session.encode()).hexdigest()[:32]


processes = []
with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work, tools = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt", tmp / "bin"
    for folder in (root, work, tools, home / ".gothelper"):
        folder.mkdir(parents=True)
    first, second = home / ".claude", home / ".claude-druhy"
    for account in (first, second):
        (account / "sessions").mkdir(parents=True)
    (first / "projects" / "projekt").mkdir(parents=True)
    (second / "projects").symlink_to(first / "projects")   # účty sdílejí přepisy, stejně jako doopravdy
    (second / ".gothelper-ucet").write_text("druhy\n", encoding="utf-8")
    fake = tools / "claude"
    fake.write_text("#!/bin/sh\npwd\nfor a in \"$@\"; do printf 'ARG:%s\\n' \"$a\"; done\n", encoding="utf-8")
    fake.chmod(0o755)
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root), WSL_DISTRO_NAME="Zkouska",
               PATH=str(tools) + os.pathsep + os.environ["PATH"])
    for name in ("GOTHELPER_QUIET", "CLAUDE_CONFIG_DIR", "TMUX", "TMUX_PANE"):
        env.pop(name, None)
    for script in ("cekej", "bg-spare"):   # jméno skriptu = druhé slovo příkazové řádky, jako „claude bg-spare“
        (tmp / script).write_text("read -r x\n", encoding="utf-8")
    now, DAY = time.time(), 86400

    def online():
        (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")

    def run(*args, given=None, uptime=None):
        online()
        (home / ".gothelper" / "sweep.stamp").unlink(missing_ok=True)   # úklid jinak nejvýš jednou za 30 s
        # uptime = jak dlouho „běží“ WSL (svitek starší než jeho start je po restartu); výchozí 9 dní
        code = ("import builtins, io, runpy, sys; real = builtins.open; "
                "builtins.open = lambda p, *a, **k: io.StringIO('" + str(uptime or 9 * DAY) + " 0') if p == '/proc/uptime' else real(p, *a, **k); "
                "sys.argv = sys.argv[1:]; runpy.run_path(sys.argv[0], run_name='__main__')")
        done = subprocess.run([sys.executable, "-I", "-c", code, str(connect), *args], input=given, env=env, cwd=str(tmp),
                              text=True, capture_output=True, timeout=60)
        check(done.returncode == 0, " ".join(args) + ": " + done.stderr[-600:])
        return done.stdout

    def process(account, session, alive=True, since=DAY, environ=(), args=("claude", "cekej"), **info):
        """Záznam běžící session, jak ho vede Claude Code. Proces zastupuje bash, který čeká na vstup; alive=False = číslo procesu už má někdo jiný."""
        proc = subprocess.Popen(list(args), executable="/bin/bash", cwd=str(tmp), stdin=subprocess.PIPE, env=dict(env, **dict(environ)))
        processes.append(proc)
        for _ in range(50):   # až po exec je prostředí i čas startu na místě
            if Path("/proc/%d/cmdline" % proc.pid).read_bytes():
                break
            time.sleep(0.02)
        ticks = Path("/proc/%d/stat" % proc.pid).read_text().rsplit(") ", 1)[1].split()[19]
        stamp = int((now - since) * 1000)
        entry = {"pid": proc.pid, "sessionId": session, "cwd": str(work), "procStart": ticks if alive else "1", "kind": "interactive",
                 "entrypoint": "cli", "status": "idle", "startedAt": stamp - 1000, "statusUpdatedAt": stamp, "promptedAt": stamp - 5000,
                 "name": "Jméno z registru", **info}
        (account / "sessions" / (str(proc.pid) + ".json")).write_text(json.dumps(entry), encoding="utf-8")
        return proc

    def transcript(session, question):
        path = first / "projects" / "projekt" / (session + ".jsonl")
        path.write_text("\n".join(json.dumps(row) for row in (
            {"type": "user", "cwd": str(work), "message": {"content": "Uprav ceník"}},
            {"type": "user", "message": {"content": [{"type": "tool_result", "content": "x" * 500_000}]}},   # dlouhá práce po zadání
            {"type": "ai-title", "aiTitle": "Ceník pro " + session[:4]},
            {"type": "assistant", "message": {"content": [{"type": "text", "text": "Ceník je připravený.\n\nStav: čekám na tebe – " + question}]}})) + "\n", encoding="utf-8")
        return path

    def scroll(session, account, path="", pane="", age=DAY, state="idle"):
        target = root / ("session-" + key_of(session) + ".txt")
        target.write_text("\n".join([state, "", "projekt", "Uprav ceník", "1700000000", str(work), session, "Zkouska", str(path),
                                     "Ceník", "", str(account), pane]), encoding="utf-8")
        os.utime(target, (now - age, now - age))
        return target

    def ident(letter):
        return "-".join([letter * 8, letter * 4, letter * 4, letter * 4, letter * 12])

    try:
        # 1) Svitek starý den: živá session zůstane (na obou účtech), mrtvá zmizí i s kartami, i když její číslo procesu má někdo jiný.
        live, other, dead, reused = ident("a"), ident("b"), ident("c"), ident("d")
        process(first, live)
        process(second, other)
        process(first, reused, alive=False)
        kept = [scroll(live, first), scroll(other, second)]
        lost = [scroll(dead, first), scroll(reused, first)]
        (root / ("brief-" + key_of(dead) + ".txt")).write_text("question\nMám?\n", encoding="utf-8")
        run("obnova-sken")
        check(all(path.exists() for path in kept), "svitek živé session starší 12 h zmizel")
        check(not any(path.exists() for path in lost), "svitek mrtvé session zůstal")
        check(not (root / ("brief-" + key_of(dead) + ".txt")).exists(), "karta mrtvé session zůstala")
        check(abs(kept[0].stat().st_mtime - (now - DAY)) < 2, "úklid změnil čas svitku živé session")

        # 1b) quest:246: disk Windows zmizel (most nejde číst), Stop se do pultu nedostal. Po návratu se svitek opraví podle
        # Claude Code; svitek, který mezitím zapsal novější hook, zůstane.  Náskok 2 min: pod zátěží trvají hooky déle než 5 s.
        ended, newer = ident("7"), ident("8")
        process(first, ended)
        process(first, newer)
        stale = scroll(ended, first, transcript(ended, "smím ceník nasadit?"), age=300, state="working")
        fresh = scroll(newer, first, transcript(newer, "smím?"), age=-120, state="working")
        broken = ("import builtins, errno, io, pathlib, runpy, sys\n"
                  "real = pathlib.Path.stat\n"
                  "def stat(self, **k):\n"
                  "    if str(self).startswith(" + repr(str(root)) + "): raise OSError(errno.EIO, 'Input/output error')\n"
                  "    return real(self, **k)\n"
                  "pathlib.Path.stat = stat\n"
                  "sys.argv = sys.argv[1:]; runpy.run_path(sys.argv[0], run_name='__main__')")
        for session in (ended, newer):
            done = subprocess.run([sys.executable, "-I", "-c", broken, str(connect), "hook", "Stop"], env=env, cwd=str(tmp), text=True,
                                  input=json.dumps({"session_id": session, "hook_event_name": "Stop"}), capture_output=True, timeout=60)
            check(done.returncode == 0, "hook při odpojeném disku spadl: " + done.stderr[-400:])
        marks = home / ".gothelper" / "zmeskane"
        check(sorted(p.name for p in marks.iterdir()) == sorted(map(key_of, (ended, newer))), "hook nenechal značku o zmeškané události")
        run("obnova-sken")
        check(stale.read_text(encoding="utf-8").startswith("idle\n"), "session skončená při výpadku dál „pracuje“")
        check("smím ceník nasadit?" in (root / ("brief-" + key_of(ended) + ".txt")).read_text(encoding="utf-8"), "chybí otázka z výpadku")
        check(fresh.read_text(encoding="utf-8").startswith("working\n"), "oprava přepsala novější svitek")
        check(not any(marks.iterdir()), "značky po opravě zůstaly")

        # 1c) Claude Code utnul hook Stop po 5 s (29. 12. 2026): svitek už byl „idle“, shrnutí odpovědi se zapsat nestihlo a hotová
        # session se hlásila jako „nemá řádek Stav“. Shrnutí se doplní z přepisu; pracující ani právě doběhlé se nesahá.
        cut, busy, just, unread = (hashlib.md5(name.encode()).hexdigest() for name in ("useknuta", "pracuje", "ted", "bez-prepisu"))
        cut, busy, just, unread = ("-".join([h[:8], h[8:12], h[12:16], h[16:20], h[20:]]) for h in (cut, busy, just, unread))
        for session in (cut, busy, just, unread):
            process(first, session)
            path = transcript(session, "x")
            path.write_text(path.read_text(encoding="utf-8").replace("Stav: čekám na tebe – x", "Stav: hotovo")
                            .replace(json.dumps("Stav: čekám na tebe – x")[1:-1], "Stav: hotovo")
                            + json.dumps({"type": "system", "subtype": "away_summary", "content": "Recap bez stavu"}) + "\n", encoding="utf-8")
            scroll(session, first, "" if session == unread else path, age=5 if session == just else 300, state="working" if session == busy else "idle")
        rows = {row.split("\t")[0]: row.split("\t") for row in run("zavirani").splitlines()}
        check(rows[key_of(cut)][1] == "zavrit" and rows[key_of(cut)][3] == "hotovo", "useknutý hook Stop: " + repr(rows[key_of(cut)]))
        check(abs((root / ("brief-" + key_of(cut) + ".txt")).stat().st_mtime - (now - 300)) < 2, "doplněné shrnutí vypadá jako nová odpověď")
        for session, what in ((busy, "pracující"), (just, "právě doběhlé")):
            check(not (root / ("brief-" + key_of(session) + ".txt")).exists(), "shrnutí se doplnilo session " + what)
        check("nemá řádek" not in rows[key_of(unread)][3], "chybějící shrnutí se vydává za chybějící řádek Stav: " + repr(rows[key_of(unread)]))

        # 2) Chybějící svitek živé session se doplní: název, zadání, otázka a čas poslední činnosti. Jiné procesy ne.
        lost_first, lost_second, closed = ident("e"), ident("f"), ident("1")
        worker, spare, quiet, printed, gone = ident("2"), ident("3"), ident("4"), ident("5"), ident("6")
        tmux = {"TMUX": "/tmp/tmux-1/abyssa,1,1", "TMUX_PANE": "%7"}
        for session in (lost_first, lost_second, closed, worker, spare, quiet, printed, gone):
            transcript(session, "smím ceník nasadit?")
        process(first, lost_first, environ=tmux)
        process(second, lost_second, since=2 * DAY, status="waiting", environ={"TMUX": "/tmp/tmux-1/default,1,1", "TMUX_PANE": "%7"})
        process(first, closed)
        (root / ("gone-" + key_of(closed) + ".txt")).write_text("gone", encoding="utf-8")   # okno jsi zavřel
        process(first, worker, kind="bg")
        process(first, spare, args=("claude", "bg-spare"))
        process(first, quiet, environ={"GOTHELPER_QUIET": "1"})
        process(first, printed, entrypoint="sdk-cli")
        process(first, gone, alive=False)
        run("obnova-sken")
        made = [root / ("session-" + key_of(s) + ".txt") for s in (lost_first, lost_second)]
        check(not any(path.exists() for path in made), "svitek se doplnil hned (končící session by se na chvíli vrátila)")
        waits = home / ".gothelper" / "chybejici-svitky.json"
        waits.write_text(json.dumps({k: v - 120 for k, v in json.loads(waits.read_text(encoding="utf-8")).items()}), encoding="utf-8")
        run("zavirani")   # stačí běžná kontrola Abyssy, session nikdo nic nepíše
        check(all(path.exists() for path in made), "chybějící svitek živé session se nedoplnil")
        lines = made[0].read_text(encoding="utf-8").split("\n")
        check(lines[0] == "idle" and lines[2:6] == ["projekt", "Uprav ceník", str(int(now - DAY - 5)), str(work)] and lines[6] == lost_first
              and lines[7] == "Zkouska" and lines[9] == "Ceník pro eeee" and lines[11:] == [str(first), "%7"], "doplněný svitek: " + repr(lines))
        check(abs(made[0].stat().st_mtime - (now - DAY)) < 5, "klid se počítá od obnovy, ne od poslední činnosti")
        brief = (root / ("brief-" + key_of(lost_first) + ".txt")).read_text(encoding="utf-8").split("\n")
        check(brief[0] == "question" and "smím ceník nasadit" in brief[1], "otázka se nedoplnila: " + repr(brief))
        lines = made[1].read_text(encoding="utf-8").split("\n")
        check(lines[0] == "waiting" and lines[11:] == [str(second), ""], "svitek druhého účtu: " + repr(lines))
        for session, what in ((closed, "zavřená tebou"), (worker, "worker"), (spare, "náhradní proces"), (quiet, "tichý běh Abyssy"),
                              (printed, "claude -p"), (gone, "mrtvá")):
            check(not (root / ("session-" + key_of(session) + ".txt")).exists(), "svitek dostala i session, která nemá: " + what)

        # 3) Čekající session: verdikt „uspat“, po konci Clauda otázka v mostu zůstane, i přes restart WSL.
        asks = ident("9")
        key, path = key_of(asks), transcript(asks, "smím ceník nasadit?")
        proc = process(first, asks, environ=dict(tmux, TMUX_PANE="%9"))
        target = scroll(asks, first, path, "%9")
        card, mark, letter = (root / (name + key + ".txt") for name in ("brief-", "spi-", "vzbudit-"))
        card.write_text("question\nSmím ceník nasadit?\nCeník je připravený.", encoding="utf-8")
        settings = root.parent / "zavirani.txt"
        settings.write_text(settings.read_text(encoding="utf-8").replace("rezim = navrhnout", "rezim = provadet").replace("kontrolovat_pr = ano", "kontrolovat_pr = ne"), encoding="utf-8")
        row = next(r for r in run("zavirani").splitlines() if r.startswith(key)).split("\t")
        check(row[1] == "zavrit" and row[8] == "ano", "čekající den se nemá uspat: " + repr(row))
        mark.write_text("uspana", encoding="utf-8")   # Abyssa těsně před /exit
        run("hook", "SessionEnd", given=json.dumps({"session_id": asks, "cwd": str(work), "reason": "prompt_input_exit"}))
        proc.kill()
        proc.wait()
        run("obnova-sken")
        check(target.exists() and card.read_text(encoding="utf-8").startswith("question\nSmím ceník"), "otázka zavření nepřežila")
        check(target.read_text(encoding="utf-8").split("\n")[12] == "", "uspaná session drží číslo zaniklého panelu")
        check(abs(target.stat().st_mtime - (now - DAY)) < 2, "zavření změnilo čas svitku")
        run("obnova-sken", uptime=600)
        check(target.exists() and mark.exists() and card.exists(), "otázka nepřežila restart WSL")
        check(not kept[0].exists(), "zkouška restartu: svitek obyčejné session měl zmizet")
        row = next(r for r in run("zavirani").splitlines() if r.startswith(key)).split("\t")
        check(row[1] == "nechat", "uspaná se nabízí k zavření znovu: " + repr(row))

        # 4) Odpověď z pultu ji znovu otevře a doručí se jako první zpráva; druhá odpověď hned po ní nezaloží druhého Clauda.
        def send(text):
            (root / "send-abcdef123456.txt").write_text(key + "\n" + text, encoding="utf-8")
            return run("send", "abcdef123456").strip()

        check(send("Ano, nasaď to.\nA pošli odkaz.") == "obnovit", "odpověď uspané session se nepředala k otevření")
        check(send("Ještě něco").startswith("error\t"), "druhá odpověď během otevírání prošla")
        check(run("obnovit", key).splitlines() == [str(work), "ARG:--resume", "ARG:" + asks, "ARG:--", "ARG:[uživatel z pultu Abyssy] Ano, nasaď to.",
              "A pošli odkaz."], "claude se nespustil s odpovědí")
        before = target.read_text(encoding="utf-8").split("\n")
        run("hook", "SessionEnd", given=json.dumps({"session_id": asks, "cwd": str(work)}))
        check(letter.exists() and mark.exists(), "odpověď zmizela dřív, než ji session převzala")
        proc = process(first, asks)
        run("obnovit", key)   # už běží: druhý Claude nad stejným rozhovorem ne
        run("hook", "SessionStart", given=json.dumps({"session_id": asks, "cwd": str(work), "source": "resume", "transcript_path": str(path)}))
        after = target.read_text(encoding="utf-8").split("\n")
        check(not mark.exists() and not letter.exists(), "probuzená session je pořád vedená jako uspaná")
        check(after[3:5] == before[3:5], "start probuzené změnil čas zadání, pult by hlásil doručeno předčasně")
        # Běžný konec probuzené session (bez značky) uklidí všechno jako dřív.
        run("hook", "SessionEnd", given=json.dumps({"session_id": asks, "cwd": str(work)}))
        check(not target.exists() and not card.exists(), "běžný konec session svitek neuklidil")

        # Svitek, který jsi uklidil (gone-), vrátí až další zpráva v session; tím značka zmizí a příště se zase smí doplnit.
        gone_mark = root / ("gone-" + key + ".txt")
        gone_mark.write_text("gone", encoding="utf-8")
        run("hook", "UserPromptSubmit", given=json.dumps({"session_id": asks, "cwd": str(work), "prompt": "Ahoj", "transcript_path": str(path)}))
        check(target.exists() and not gone_mark.exists(), "uklizený svitek se po nové zprávě nevrátil")

        # 5) Značka zůstala po zavření, které se nepovedlo (session běží dál): sama zmizí a session je zase obyčejná.
        target = scroll(asks, first, path, "%9")
        mark.write_text("uspana", encoding="utf-8")
        os.utime(mark, (now - 300, now - 300))
        run("obnova-sken")
        check(target.exists() and not mark.exists(), "značka po nepovedeném zavření zůstala")
    finally:
        for proc in processes:
            proc.kill()
            proc.wait()
print("ZIVE-SVITKY-OK")
