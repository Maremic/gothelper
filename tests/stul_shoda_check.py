#!/usr/bin/env python3
"""Terminál na stole ukazuje session ze svitku (windows/EmbeddedTerminal.cs SwitchScript) – nad vlastním zkušebním tmuxem.

Serveru tmux -L abyssa se nedotkne. Potřebuje WSL s překladačem Windows a tmux; jinde se přeskočí."""
import os
import pathlib
import pty
import re
import shutil
import subprocess
import time

root = pathlib.Path(__file__).resolve().parents[1]
CSC = pathlib.Path("/mnt/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe")
distro = os.environ.get("WSL_DISTRO_NAME", "")
if not CSC.exists() or not shutil.which("tmux") or not distro:
    raise SystemExit("přeskočeno: bez WSL, tmuxu nebo překladače Windows")
SERVER = "abyssa-shoda%d" % os.getpid()
exe = root / "windows" / "StulShodaCheck.exe"
clients = []


def tmux(*args):
    return subprocess.run(["tmux", "-L", SERVER, *args], capture_output=True, text=True, check=True).stdout.strip()


def attach(pane, mark):
    """Připojí klienta stejně jako EmbeddedTerminal.Start: číslo svého procesu si zapíše do volby mark."""
    master, slave = pty.openpty()
    clients.append((subprocess.Popen(["tmux", "-u", "-L", SERVER, "attach", "-t", pane, ";", "set", "-gF", mark, "#{client_pid}"],
                                     stdin=slave, stdout=slave, stderr=slave, start_new_session=True,
                                     env=dict(os.environ, TERM="xterm-256color", TMUX="")), master))
    os.close(slave)
    return clients[-1][0]


def shown():
    return dict(l.split() for l in tmux("list-clients", "-F", "#{client_pid} #{pane_id}").splitlines())


def switch(mark, pane):
    return subprocess.run([str(exe), distro, SERVER, mark, pane], capture_output=True).returncode


def run(what):
    done = subprocess.run([str(exe), distro, what, SERVER], capture_output=True, text=True)
    assert done.returncode == 0, done
    return done.stdout.split()


try:
    line = next(l for l in (root / "windows" / "Spustit.cmd").read_text(encoding="utf-8").splitlines() if 'csc.exe" /nologo' in l)
    line = line.replace("%fx%", r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319").replace("%wm%", r"C:\Windows\System32\WinMetadata").replace("/target:winexe", "/target:exe")
    line = re.sub(r'/win32icon:\S+ ', "", line)
    line = line.replace("/out:Abyssa.exe", "/main:StulShodaCheckEntry /out:StulShodaCheck.exe") + r" ..\tests\StulShodaCheck.cs"
    args = [a.replace('"', "") for a in re.findall(r'(?:[^\s"]|"[^"]*")+', line)]
    subprocess.run([str(CSC), *args[1:]], cwd=root / "windows", check=True)
    exe.chmod(0o755)
    assert subprocess.run([str(exe), "kam"]).returncode == 0   # tmux, nebo okno
    done = subprocess.run([str(exe), "prace"]).returncode   # nová session nebere stůl, když v něm pracuješ
    assert done == 0, "prace: %d" % done
    done = subprocess.run([str(exe), "odchod"]).returncode   # doběhlá session, která přišla sama, stůl pustí
    assert done == 0, "odchod: %d" % done

    # Volba v nabídce přepíše jen své řádky, poznámky a ostatní nastavení nechá.
    setting = root / "windows" / "StulShodaCheck.txt"
    setting.write_text("# poznámka nove-session = x\nostatni = slozit\nstul = 55\nnove-session = tmux\n", encoding="utf-8")
    for mode, expected in (("okna", ["# poznámka nove-session = x", "ostatni = monitor", "stul = 55", "nove-session = okno"]),
                           ("pult", ["# poznámka nove-session = x", "ostatni = monitor", "stul = 55", "nove-session = tmux",
                                     "sloupce = ano", "stul-terminal = vestaveny"])):
        assert subprocess.run([str(exe), "rezim", setting.name, mode], cwd=root / "windows").returncode == 0
        assert setting.read_text(encoding="utf-8").splitlines() == expected, setting.read_text(encoding="utf-8")

    a, b = (tmux("-f", "/dev/null", "new-session", "-d", "-P", "-F", "#{pane_id}", "-s", n, "sleep 120") for n in "ab")
    desk = attach(a, "@abyssa-klient-1")
    # Hned po připojení: skript si na zápis klienta počká.
    assert switch("@abyssa-klient-1", b) == 0 and shown()[str(desk.pid)] == b
    # Druhý terminál (zkouška, odklopené okno) se připojil později: přepíná se dál jen stůl.
    other = attach(b, "@jiny")
    time.sleep(1)
    assert switch("@abyssa-klient-1", a) == 0 and shown() == {str(desk.pid): a, str(other.pid): b}, shown()
    # Odklopit všechny: b už okno má, a leží jen na stole → otevřít jen a. Vrátit: zavře se odklopené okno, stůl a session zůstanou.
    assert run("bez-okna") == [a], run("bez-okna")
    assert run("vratit") == [b] and shown() == {str(desk.pid): a}, shown()
    assert sorted(run("bez-okna")) == sorted([a, b]) and run("vratit") == []
    other = attach(b, "@jiny")
    time.sleep(1)
    # Už tam je → nic se nestane; neexistující panel → chyba a stůl zůstane, kde byl.
    assert switch("@abyssa-klient-1", a) == 0 and switch("@abyssa-klient-1", "%999") != 0 and shown()[str(desk.pid)] == a
    # Klient stolu skončil → chyba (Abyssa se připojí znovu) a cizí terminál se nepřepne.
    desk.kill()
    desk.wait()
    time.sleep(0.5)
    assert switch("@abyssa-klient-1", a) != 0 and shown() == {str(other.pid): b}, shown()
    # Skutečný terminál stolu: jedno spojení na všechna přepnutí, výpadek WSL ohlásí a po něm session sám dožene.
    code = subprocess.run([str(exe), "spojeni", distro, SERVER, a, b], timeout=700).returncode
    assert code == 0, "spojeni: %d" % code
    print("stul_shoda_check: OK")
finally:
    subprocess.run(["tmux", "-L", SERVER, "kill-server"], capture_output=True)
    for process, master in clients:
        process.kill()
        process.wait()
        os.close(master)
    exe.unlink(missing_ok=True)
    (root / "windows" / "StulShodaCheck.txt").unlink(missing_ok=True)
