#!/usr/bin/env python3
"""Převod session je vidět (windows/Transit.cs): kdo je nástupce, kdy hlásit zdržení a chybu. Potřebuje WSL s překladačem Windows; jinde se přeskočí."""
import pathlib
import re
import subprocess
import sys

root = pathlib.Path(__file__).resolve().parents[1]
CSC = pathlib.Path("/mnt/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe")
if not CSC.exists():
    raise SystemExit("přeskočeno: bez překladače Windows")
exe = root / "windows" / "TransitCheck.exe"
try:
    line = next(l for l in (root / "windows" / "Spustit.cmd").read_text(encoding="utf-8").splitlines() if 'csc.exe" /nologo' in l)
    line = line.replace("%fx%", r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319").replace("%wm%", r"C:\Windows\System32\WinMetadata").replace("/target:winexe", "/target:exe")
    line = re.sub(r'/win32icon:\S+ ', "", line)
    line = line.replace("/out:Abyssa.exe", "/main:TransitCheckEntry /out:TransitCheck.exe") + r" ..\tests\TransitCheck.cs"
    args = [a.replace('"', "") for a in re.findall(r'(?:[^\s"]|"[^"]*")+', line)]
    subprocess.run([str(CSC), *args[1:]], cwd=root / "windows", check=True)
    exe.chmod(0o755)
    done = subprocess.run([str(exe), *sys.argv[1:]], capture_output=True, text=True)
    assert done.returncode == 0, "krok %d %s" % (done.returncode, done.stdout)
    # Čekající úkol odchází jen přes terminál; tichou cestou by se poslal při každém průchodu znovu (quest:219).
    route = (root / "windows" / "PultRoute.cs").read_text(encoding="utf-8")
    retry = route[route.index("void RetryPending("):route.index("void BuildPendingRow(")]
    assert "SendToSession(s.Key,t.Prompt,new PultRow(),viaTerminal:true)" in retry
    print("prevod_check: OK")
finally:
    exe.unlink(missing_ok=True)
