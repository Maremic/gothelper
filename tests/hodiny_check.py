#!/usr/bin/env python3
"""Přesýpací hodiny při čekání (quest:275): okénko odesílání drží do výsledku a tlačítka mají hodiny. Potřebuje WSL s překladačem Windows; jinde se přeskočí.
S cestou k PNG (windowsovou) navíc uloží náhled."""
import pathlib
import re
import subprocess
import sys

root = pathlib.Path(__file__).resolve().parents[1]
CSC = pathlib.Path("/mnt/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe")
if not CSC.exists():
    raise SystemExit("přeskočeno: bez překladače Windows")
exe = root / "windows" / "HodinyCheck.exe"
try:
    line = next(l for l in (root / "windows" / "Spustit.cmd").read_text(encoding="utf-8").splitlines() if 'csc.exe" /nologo' in l)
    line = line.replace("%fx%", r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319").replace("%wm%", r"C:\Windows\System32\WinMetadata").replace("/target:winexe", "/target:exe")
    line = re.sub(r'/win32icon:\S+ ', "", line)
    line = line.replace("/out:Abyssa.exe", "/main:HodinyCheckEntry /out:HodinyCheck.exe") + r" ..\tests\HodinyCheck.cs"
    args = [a.replace('"', "") for a in re.findall(r'(?:[^\s"]|"[^"]*")+', line)]
    subprocess.run([str(CSC), *args[1:]], cwd=root / "windows", check=True)
    exe.chmod(0o755)
    done = subprocess.run([str(exe), *sys.argv[1:]], capture_output=True, text=True)
    assert done.returncode == 0, "krok %d %s %s" % (done.returncode, done.stdout, done.stderr)
    print("hodiny_check: OK")
finally:
    exe.unlink(missing_ok=True)
