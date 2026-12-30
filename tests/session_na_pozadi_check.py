"""Session přesunutá na pozadí (quest:317–319), bez Abyssy a bez skutečného Clauda.
Spuštění: python3 tests/session_na_pozadi_check.py  → SESSION-NA-POZADI-OK. Běží v dočasné složce (vlastní HOME i most).

Proč (30. 12. 2026): po přesunu na pozadí měl pult dva řádky pro jednu práci, prázdné zásobní session vypadaly jako hotové
a „Ukončit“ poslalo /exit do jiné session. Tady: jeden řádek s terminálem, prázdné zmizí a ukončení zavře správnou session."""
import hashlib
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

connect = Path(__file__).resolve().parent.parent / "connector" / "connect.py"
processes = []


def check(ok, what):
    if not ok:
        raise SystemExit("session_na_pozadi_check: " + what)


def key_of(session):
    return hashlib.sha256(session.encode()).hexdigest()[:32]


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work, tools = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt", tmp / "bin"
    account = home / ".claude"
    for folder in (root, work, tools, home / ".gothelper", account / "sessions", account / "projects"):
        folder.mkdir(parents=True)
    fake = tools / "claude"   # „claude stop <úloha>“: zapíše se a ukončí proces, jehož číslo má v souboru
    fake.write_text('#!/bin/sh\necho "$*" >> "%s/volani"\n[ "$1" = stop ] && [ -f "%s/$2" ] && kill $(cat "%s/$2")\nexit 0\n' % (tmp, tmp, tmp), encoding="utf-8")
    fake.chmod(0o755)
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root), WSL_DISTRO_NAME="Zkouska", PATH=str(tools) + os.pathsep + os.environ["PATH"])
    for name in ("GOTHELPER_QUIET", "CLAUDE_CONFIG_DIR", "CLAUDE_JOB_DIR", "TMUX", "TMUX_PANE"):
        env.pop(name, None)
    (tmp / "cekej").write_text("read -r x\n", encoding="utf-8")

    def run(*args, given=None, want=0, **extra):
        (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")
        (home / ".gothelper" / "sweep.stamp").unlink(missing_ok=True)
        done = subprocess.run([sys.executable, str(connect), *args], input=given, env=dict(env, **extra), cwd=str(tmp), text=True, capture_output=True, timeout=60)
        check(done.returncode == want, "%s: kód %s, čekal jsem %s %s" % (" ".join(args), done.returncode, want, done.stderr[-600:]))

    def process(session, pane="", **info):
        extra = {"TMUX": "/tmp/tmux-1/abyssa,1,1", "TMUX_PANE": pane} if pane else {}
        proc = subprocess.Popen(["claude", "cekej"], executable="/bin/bash", cwd=str(tmp), stdin=subprocess.PIPE, env=dict(env, **extra))
        processes.append(proc)
        for _ in range(100):
            if b"cekej" in Path("/proc/%d/cmdline" % proc.pid).read_bytes():
                break
            time.sleep(0.02)
        ticks = Path("/proc/%d/stat" % proc.pid).read_text().rsplit(") ", 1)[1].split()[19]
        (account / "sessions" / (str(proc.pid) + ".json")).write_text(json.dumps({
            "pid": proc.pid, "sessionId": session, "cwd": str(work), "procStart": ticks, "kind": "interactive", "entrypoint": "cli",
            "status": "idle", "startedAt": int(time.time() * 1000), **info}), encoding="utf-8")
        if info.get("jobId"):
            (tmp / info["jobId"]).write_text(str(proc.pid), encoding="utf-8")
        return proc

    def scroll(session, prompt="Uprav ceník", pane=""):
        path = root / ("session-" + key_of(session) + ".txt")
        path.write_text("\n".join(["idle", "", "projekt", prompt, "1700000000", str(work), session, "Zkouska", "", "Ceník", "", str(account), pane]), encoding="utf-8")
        return path

    def ended(proc):
        try:
            proc.wait(10)
            return True
        except subprocess.TimeoutExpired:
            return False

    def ident(letter):
        return "-".join([letter * 8, letter * 4, letter * 4, letter * 4, letter * 12])

    try:
        old, moved, spare, other, alone = (ident(x) for x in "abcde")
        window = process(old, "%7", parkedJobId="bbbbbbbb")
        child = process(moved, kind="bg", jobId="bbbbbbbb")
        process(spare, kind="bg", jobId="cccccccc")
        busy = process(other, kind="bg", jobId="dddddddd", status="busy")
        rest = process(alone, "%8", parkedJobId="99999999")   # úloha na pozadí už skončila, zbylo jen okno
        rows = {s: scroll(s, "" if s == spare else "Uprav ceník", pane) for s, pane in
                ((old, "%7"), (moved, ""), (spare, ""), (other, ""), (alone, "%8"))}
        (root / ("retez-" + key_of(old) + ".txt")).write_text("retez-1\n4\n/slozka\n\nCeník", encoding="utf-8")
        run("obnova-sken")
        check(not rows[old].exists(), "zůstaly dva řádky pro jednu práci")
        check(rows[moved].read_text(encoding="utf-8").split("\n")[12] == "%7", "session na pozadí nemá terminál")
        check((root / ("pozadi-" + key_of(moved) + ".txt")).read_text(encoding="utf-8") == "bbbbbbbb", "chybí značka session na pozadí")
        check((root / ("retez-" + key_of(moved) + ".txt")).exists(), "díl řetězu se ztratil")
        check(not rows[spare].exists(), "prázdná zásobní session zůstala v pultu")
        check(rows[other].exists() and rows[alone].exists(), "zmizel řádek pracující session nebo zbylého okna")
        check((root / ("pozadi-" + key_of(alone) + ".txt")).exists(), "zbylé okno by dostalo /exit")

        # Hook session na pozadí panel nesmaže a prázdná se při startu do pultu nezapíše.
        job = str(account / "jobs" / "bbbbbbbb")
        run("hook", "UserPromptSubmit", given=json.dumps({"session_id": moved, "cwd": str(work), "prompt": "Pokračuj"}), CLAUDE_JOB_DIR=job)
        check(rows[moved].read_text(encoding="utf-8").split("\n")[12] == "%7", "další zadání terminál smazalo")
        run("hook", "SessionStart", given=json.dumps({"session_id": spare, "cwd": str(work), "source": "startup"}), CLAUDE_JOB_DIR=str(account / "jobs" / "cccccccc"))
        check(not rows[spare].exists(), "prázdná zásobní session se při startu zapsala do pultu")

        # Abyssa sama pracující session nezavře; na klepnutí skončí session i její okno a ostatní běží dál.
        run("ukoncit-pozadi", key_of(other), "sama", want=6)
        check(busy.poll() is None, "pracující session skončila sama")
        run("ukoncit-pozadi", key_of(moved))
        check(ended(child) and ended(window), "session na pozadí nebo její okno běží dál")
        stops = [line for line in (tmp / "volani").read_text(encoding="utf-8").splitlines() if line.startswith("stop")]   # konektor se ptá i na verzi
        check(stops == ["stop bbbbbbbb"], "ukončila se jiná session")
        check(not rows[moved].exists() and not (root / ("pozadi-" + key_of(moved) + ".txt")).exists(), "po ukončení zůstal řádek")
        run("ukoncit-pozadi", key_of(alone))
        check(ended(rest) and not rows[alone].exists(), "zbylé okno nejde ukončit")
        check(busy.poll() is None and rows[other].exists(), "ukončení se dotklo jiné session")
        run("ukoncit-pozadi", key_of(moved), want=3)
        plain = ident("f")
        normal = process(plain, "%9")
        run("ukoncit-pozadi", key_of(plain), want=4)
        check(normal.poll() is None, "ukončila se obyčejná session")
    finally:
        for proc in processes:
            proc.kill()
            proc.wait()
print("SESSION-NA-POZADI-OK")
