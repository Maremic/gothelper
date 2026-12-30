#!/usr/bin/env python3
"""Nová session se otevře tam, kam má, a pozná se, jestli naběhla (windows/Launch.cs, connect.py begin a started; GH-01, GH-02).

Část s konektorem běží všude. Výběr cíle a kontrola složky potřebují WSL s překladačem Windows, jinde se přeskočí.
S cestou k .png uloží snímek pultu."""
import importlib.util
import json
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile

root = pathlib.Path(__file__).resolve().parents[1]
CSC = pathlib.Path("/mnt/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe")

# begin → starting → hook začátku session ho smaže. Náhradní claude jen vypíše, co dostal.
with tempfile.TemporaryDirectory() as temp:
    temp = pathlib.Path(temp)
    bridge, tools = temp / "bridge", temp / "bin"
    bridge.mkdir()
    tools.mkdir()
    fake = tools / "claude"
    fake.write_text('#!/bin/sh\necho "start=$GOTHELPER_START zadani=$1"\n')
    fake.chmod(0o755)
    env = dict(os.environ, HOME=str(temp), GOTHELPER_BRIDGE_DIR=str(bridge), PATH=str(tools) + ":/usr/bin:/bin")
    for name in ("TMUX_PANE", "GOTHELPER_START"):
        env.pop(name, None)
    connect = [sys.executable, str(root / "connector" / "connect.py")]
    ident = "abcdef123456"
    (bridge / ("begin-" + ident + ".txt")).write_text("Uprav ceník", encoding="utf-8")
    done = subprocess.run([*connect, "begin", ident], env=env, capture_output=True, text=True)
    assert done.stdout.strip() == "start=" + ident + " zadani=Uprav ceník", done
    starting = bridge / ("starting-" + ident + ".txt")
    assert not (bridge / ("begin-" + ident + ".txt")).exists() and starting.read_text(encoding="utf-8") == "Uprav ceník", \
        "po předání Claudovi musí zadání zůstat, dokud se session neohlásí"
    hook = json.dumps({"session_id": "00000000-0000-4000-8000-000000000001", "cwd": str(temp), "source": "startup"})
    quiet = dict(env, GOTHELPER_QUIET="1")
    subprocess.run([*connect, "hook", "SessionStart"], env=quiet, input=hook, capture_output=True, text=True)
    assert starting.exists(), "cizí session (bez čísla startu) nesmí start potvrdit"
    subprocess.run([*connect, "hook", "SessionStart"], env=dict(quiet, GOTHELPER_START=ident), input=hook, capture_output=True, text=True)
    assert not starting.exists(), "hook začátku session start nepotvrdil"
    # Prázdná session z menu a neznámé číslo.
    (bridge / "begin-aaaaaaaaaaaa.txt").write_text("", encoding="utf-8")
    done = subprocess.run([*connect, "begin", "aaaaaaaaaaaa"], env=env, capture_output=True, text=True)
    assert done.stdout.strip() == "start=aaaaaaaaaaaa zadani=", done
    done = subprocess.run([*connect, "begin", "000000"], env=env, capture_output=True, text=True)
    assert done.stdout.strip() == "start= zadani=", done
print("spusteni_check: konektor OK")

if not CSC.exists():
    raise SystemExit("přeskočeno: bez překladače Windows")
exe = root / "windows" / "SpusteniCheck.exe"
try:
    line = next(l for l in (root / "windows" / "Spustit.cmd").read_text(encoding="utf-8").splitlines() if 'csc.exe" /nologo' in l)
    line = line.replace("%fx%", r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319").replace("%wm%", r"C:\Windows\System32\WinMetadata").replace("/target:winexe", "/target:exe")
    line = re.sub(r'/win32icon:\S+ ', "", line)
    line = line.replace("/out:Abyssa.exe", "/main:SpusteniCheckEntry /out:SpusteniCheck.exe") + r" ..\tests\SpusteniCheck.cs"
    args = [a.replace('"', "") for a in re.findall(r'(?:[^\s"]|"[^"]*")+', line)]
    subprocess.run([str(CSC), *args[1:]], cwd=root / "windows", check=True)
    exe.chmod(0o755)
    done = subprocess.run([str(exe)], capture_output=True, text=True)
    assert done.returncode == 0, "krok %d %s" % (done.returncode, done.stdout)

    # Kontrola složky doopravdy: neexistující, bez claude, bez konektoru, v pořádku, claude nejde spustit.
    with tempfile.TemporaryDirectory() as temp:
        temp = pathlib.Path(temp)
        (temp / "bin").mkdir()
        env = {"HOME": str(temp), "PATH": "/usr/bin:/bin", "WSL_DISTRO_NAME": "Zkouska"}

        def check(cwd):
            script = subprocess.run([str(exe), cwd], capture_output=True, text=True).stdout
            return subprocess.run(["bash", "-c", script], env=env, capture_output=True, text=True).returncode

        assert check(str(temp / "neni")) == 44
        assert check(str(temp)) == 42
        (temp / ".local" / "bin").mkdir(parents=True)
        claude = temp / ".local" / "bin" / "claude"
        claude.write_text("#!/bin/sh\n")
        claude.chmod(0o755)
        assert check(str(temp)) == 43
        (temp / ".gothelper").mkdir()
        (temp / ".gothelper" / "connect.py").write_text("")
        assert check(str(temp)) == 0
        claude.write_text("#!/bin/sh\nexit 1\n")
        assert check(str(temp)) == 45, "claude, který nejde spustit"
        claude.unlink()
        claude.symlink_to(temp / "smazana-verze")
        assert check(str(temp)) == 45, "rozbitý odkaz"
finally:
    exe.unlink(missing_ok=True)

# Totéž v opravdovém okně pultu (tools/PanelScreenshot.cs LaunchCheck), na kopii s prázdnými daty mimo obrazovku.
sys.path.insert(0, str(root / "tools"))
import panel_screenshot as shot

work = shot.workdir().with_name("gothelper-spusteni")
shutil.rmtree(work, ignore_errors=True)
try:
    shot.shoot(shot.build(work), "cs", "start", pathlib.Path(sys.argv[1]) if sys.argv[1:] else None)
finally:
    shutil.rmtree(work, ignore_errors=True)
print("spusteni_check: OK")
