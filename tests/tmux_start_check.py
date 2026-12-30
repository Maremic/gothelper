#!/usr/bin/env python3
"""Nová session v tmuxu: Abyssa nesmí zamrznout, když WSL neodpovídá, a opakování nesmí otevřít dva Claudy (quest:238).

Vlastní zkušební tmux, serveru tmux -L abyssa se nedotkne. Potřebuje WSL s překladačem Windows a tmux; jinde se přeskočí."""
import os
import pathlib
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
SERVER = "abyssa-start%d" % os.getpid()
exe = root / "windows" / "TmuxStartCheck.exe"
try:
    line = next(l for l in (root / "windows" / "Spustit.cmd").read_text(encoding="utf-8").splitlines() if 'csc.exe" /nologo' in l)
    line = line.replace("%fx%", r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319").replace("%wm%", r"C:\Windows\System32\WinMetadata").replace("/target:winexe", "/target:exe")
    line = re.sub(r'/win32icon:\S+ ', "", line)
    line = line.replace("/out:Abyssa.exe", "/main:TmuxStartCheckEntry /out:TmuxStartCheck.exe") + r" ..\tests\TmuxStartCheck.cs"
    args = [a.replace('"', "") for a in re.findall(r'(?:[^\s"]|"[^"]*")+', line)]
    subprocess.run([str(CSC), *args[1:]], cwd=root / "windows", check=True)
    exe.chmod(0o755)
    for what in (["visi", distro], ["nastupce"]):
        done = subprocess.run([str(exe), *what]).returncode
        assert done == 0, "%s: %d" % (what[0], done)

    # Předání (Sessions.cs RunHandoff, quest:273): opakovaný pokus nespustí druhou předávku a ta přežije i pád spojení.
    with tempfile.TemporaryDirectory() as folder:
        out, mark = pathlib.Path(folder) / "predavka", "zk%d" % os.getpid()
        try:
            done = subprocess.run([str(exe), "predavka", distro, mark, str(out)]).returncode
            assert done == 0, "predavka: %d" % done
            until = time.time() + 20
            while time.time() < until and "konec" not in out.read_text():
                time.sleep(.3)
            assert out.read_text() == "x\nkonec\n", out.read_text()
        finally:
            shutil.rmtree("/tmp/abyssa-predat-" + mark, ignore_errors=True)
    # Předání ani nová session v tmuxu nespouští nové wsl.exe naslepo: při plné paměti nenaběhne a nikdo se to nedozví.
    sessions = (root / "windows" / "Sessions.cs").read_text(encoding="utf-8")
    body = sessions[sessions.index("void RunHandoff("):sessions.index("void TakeOver(")]
    assert "Process.Start" not in body and "shell.Run(script" in body and body.count("ContinueLog(") == 1

    def start(name):
        return subprocess.run([str(exe), "start", distro, SERVER, name], capture_output=True, text=True).stdout.strip()

    first = start("a-120000-1")
    assert re.fullmatch(r"%\d+", first), first
    assert start("a-120000-1") == first               # opakovaný pokus najde tutéž session
    assert start("a-120000-12") not in ("", first)    # podobné jméno je jiná session
    names = subprocess.run(["tmux", "-L", SERVER, "ls", "-F", "#{session_name}"], capture_output=True, text=True).stdout.split()
    assert sorted(names) == ["a-120000-1", "a-120000-12"], names
    # Z vlákna okna se na tmux nečeká: StartInTmux volá jen úloha na pozadí.
    source = (root / "windows" / "Terminals.cs").read_text(encoding="utf-8").replace("\r\n", "\n")
    assert source.count("StartInTmux(shell") == 1 and "tmuxQueue=tmuxQueue.ContinueWith(before => {\n            string error;int code;string pane=StartInTmux(" in source
    print("tmux_start_check: OK")
finally:
    subprocess.run(["tmux", "-L", SERVER, "kill-server"], capture_output=True)
    exe.unlink(missing_ok=True)
