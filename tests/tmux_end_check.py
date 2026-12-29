#!/usr/bin/env python3
"""Ukončit session ve vestavěném terminálu (windows/TmuxEnd.cs) nad vlastním zkušebním tmuxem a napodobeným Claudem.

Skutečných session ani serveru tmux -L abyssa se nedotkne. Potřebuje WSL s překladačem Windows a tmux; jinde se přeskočí."""
import os
import pathlib
import pty
import re
import shutil
import subprocess
import tempfile
import time

root = pathlib.Path(__file__).resolve().parents[1]
CSC = pathlib.Path("/mnt/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe")
distro = os.environ.get("WSL_DISTRO_NAME", "")
if not CSC.exists() or not shutil.which("tmux") or not distro:
    raise SystemExit("přeskočeno: bez WSL, tmuxu nebo překladače Windows")
SERVER = "abyssa-zk%d" % os.getpid()
FAKE = r'''import os,sys,tty
tty.setraw(0);line="";cc=0;asked=False
DIALOG="  Background work is running\r\n  The following will stop when you exit:\r\n  ❯ 1. Exit and stop tasks\r\n  enter to confirm"
sys.stdout.write("\x1b[2J\x1b[H"+(sys.argv[2].encode().decode("unicode_escape").encode("latin-1").decode() if len(sys.argv)>2 else ""));sys.stdout.flush()
log=open(sys.argv[1],"a",buffering=1);log.write("ready\n")
while True:
    c=os.read(0,1).decode("latin-1")
    if c=="\x15": line=""
    elif c=="\x1b": log.write("esc\n")
    elif c=="\x03":
        cc+=1
        if cc==2: log.write("ctrl-c\n");break
    elif c=="\r":
        log.write("enter:"+line+"\n")
        if asked: break   # potvrzená volba „Exit and stop tasks“
        if line=="/exit":
            if len(sys.argv)<=3: break
            sys.stdout.write("\x1b[2J\x1b[H"+DIALOG);sys.stdout.flush();asked=True   # Claude Code 2.1: běží práce na pozadí
        line=""
    else: line+=c
'''


def tmux(*args):
    return subprocess.run(["tmux", "-L", SERVER, *args], capture_output=True, text=True, check=True).stdout.strip()


temp = pathlib.Path(tempfile.mkdtemp(prefix="tmux-end-"))
exe = root / "windows" / "TmuxEndCheck.exe"
try:
    line = next(l for l in (root / "windows" / "Spustit.cmd").read_text(encoding="utf-8").splitlines() if 'csc.exe" /nologo' in l)
    line = line.replace("%fx%", r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319").replace("%wm%", r"C:\Windows\System32\WinMetadata").replace("/target:winexe", "/target:exe")
    line = re.sub(r'/win32icon:\S+ ', "", line)  # ikona (%ico% ze Spustit.cmd) zkušební exe nepotřebuje
    line = line.replace("/out:Abyssa.exe", "/main:TmuxEndCheckEntry /out:TmuxEndCheck.exe") + r" ..\tests\TmuxEndCheck.cs"
    args = [a.replace('"', "") for a in re.findall(r'(?:[^\s"]|"[^"]*")+', line)]
    subprocess.run([str(CSC), *args[1:]], cwd=root / "windows", check=True, stdout=subprocess.DEVNULL)
    exe.chmod(0o755)
    (temp / "fake.py").write_text(FAKE)

    def case(name, state, want, log_want, before=(), screen="", watched=False, busy=False):
        log = temp / (name + ".log")
        pane = tmux("-f", "/dev/null", "new-session", "-d", "-P", "-F", "#{pane_id}", "-s", name,
                    "exec -a claude python3 %s %s '%s'%s" % (temp / "fake.py", log, screen, " prace" if busy else "") if name != "shell" else "sleep 30")
        for _ in range(50):
            if name == "shell" or log.exists() and "ready" in log.read_text():
                break
            time.sleep(0.1)
        for keys in before:
            tmux(*keys, "-t", pane) if keys[0] == "copy-mode" else tmux("send-keys", "-t", pane, "-l", *keys)
        if watched:   # druhé okno, ve kterém se na session někdo dívá
            master, slave = pty.openpty()
            viewer = subprocess.Popen(["tmux", "-L", SERVER, "attach", "-t", pane], stdin=slave, stdout=slave, stderr=slave,
                                      start_new_session=True, env=dict(os.environ, TERM="xterm-256color", TMUX=""))
            for _ in range(50):
                if tmux("display", "-p", "-t", pane, "#{session_attached}") == "1":
                    break
                time.sleep(0.1)
        code = subprocess.run([str(exe), distro, SERVER, pane, state]).returncode
        if watched:
            viewer.kill()
            viewer.wait()
        got = log.read_text().split("\n")[1:-1] if log.exists() else []
        assert code == want and got == log_want, (name, code, got)

    tmux("-f", "/dev/null", "new-session", "-d", "-s", "drzi", "sleep 300")   # ať server neskončí s poslední session
    tmux("set", "-g", "default-shell", "/bin/bash")
    case("klid", "idle", 0, ["enter:/exit"])
    case("rozepsane", "idle", 0, ["enter:/exit"], [("rozepsany text",)])
    case("odscrollovane", "idle", 0, ["enter:/exit"], [("copy-mode",)])
    case("pracuje", "working", 0, ["esc", "ctrl-c"])
    # Zavírá Abyssa sama („sama“): jen s prázdným polem a když se na session nikdo nedívá.
    prompt = r"\x1b[38;5;240m\xe2\x9d\xaf\xc2\xa0"
    old = r"\x1b[38;5;240m\xe2\x9d\xaf \x1b[39mstarsi zadani\r\n"   # odeslané zprávy mají za ❯ obyčejnou mezeru
    case("s-prazdna", "sama", 0, ["enter:/exit"], screen=old + prompt + r"\x1b[39m")
    case("s-nabidka", "sama", 0, ["enter:/exit"], screen=old + prompt + r"\x1b[2mzkus tohle\x1b[0m")
    # Od konce prosince 2026 kreslí Claude nabídku šedou 240 místo ztlumeně; Abyssa ji brala jako rozepsaný text a session nezavřela.
    case("s-nabidka-240", "sama", 0, ["enter:/exit"], screen=r"\x1b[39m\xe2\x9d\xaf\xc2\xa0\x1b[38;5;240mzvedni prioritu\x1b[39m")
    case("s-rozepsana", "sama", 5, [], screen=old + prompt + r"\x1b[39mrozepsany text")
    case("s-jina-obrazovka", "sama", 5, [], screen=old)
    # Práce na pozadí (quest:244): dialog po /exit se zavře klávesou Esc; stejně tak dialog, který tam visí z dřívějška.
    case("s-pozadi", "sama", 6, ["enter:/exit", "esc"], screen=old + prompt, busy=True)
    # Kliknutí: poprvé práci na pozadí nechá a řekne to, podruhé ji potvrdí.
    case("r-pozadi", "idle", 6, ["enter:/exit", "esc"], screen=prompt, busy=True)
    case("r-podruhe", "podruhe", 0, ["enter:/exit", "enter:"], screen=prompt, busy=True)
    case("s-visi-dialog", "sama", 6, ["esc"], screen=old + r"  Background work is running\r\n  1. Exit and stop tasks")
    case("s-jen-text", "sama", 0, ["enter:/exit"], screen=old + r"  Background work is running\r\n" + prompt)   # slova v rozhovoru
    case("s-povoleni", "sama", 5, [], screen=old + r"  Do you want to proceed?\r\n  esc to cancel")   # cizí dialog: ani Esc
    case("s-divas-se", "sama", 7, [], screen=old + prompt, watched=True)
    case("shell", "idle", 3, [])               # v panelu není claude: nic se nenapíše
    print("ok")
finally:
    subprocess.run(["tmux", "-L", SERVER, "kill-server"], capture_output=True)
    exe.unlink(missing_ok=True)
    shutil.rmtree(temp, ignore_errors=True)
