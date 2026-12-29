#!/usr/bin/env python3
"""Program se musí rozběhnout i při abecedním pořadí zdrojových souborů, ne jen v pořadí ze Spustit.cmd (quest:291).
Třída je rozdělená do desítek souborů a C# plní statická pole v pořadí, v jakém soubory dostal překladač. Spustit.cmd je má
v ručním pořadí, test na GitHubu abecedně: pole, které čte jiné pole z pozdějšího souboru, tam dostane null a program hned spadne.
Spuštění: python3 tests/poradi_souboru_check.py. Přeloží program abecedně a jen naplní třídu; okna neotevírá."""
import pathlib
import re
import shutil
import subprocess
import tempfile

root = pathlib.Path(__file__).resolve().parents[1]
FX = pathlib.Path("/mnt/c/Windows/Microsoft.NET/Framework64/v4.0.30319")
PS = "/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe"
if not (FX / "csc.exe").exists() or not pathlib.Path(PS).exists():
    raise SystemExit("přeskočeno: bez Windows")


def win(path):
    return subprocess.check_output(["wslpath", "-w", str(path)], text=True).strip()


temp = subprocess.run([PS, "-NoProfile", "-Command", "[IO.Path]::GetTempPath()"], capture_output=True, text=True).stdout.strip()
base = pathlib.Path(tempfile.mkdtemp(prefix="poradi-", dir=subprocess.check_output(["wslpath", temp], text=True).strip()))
try:
    script = (root / "windows" / "Spustit.cmd").read_text(encoding="utf-8")
    refs = [r.replace('"', "").replace("%fx%", win(FX)).replace("%wm%", r"C:\Windows\System32\WinMetadata")
            for r in re.findall(r'/r:("[^"]+"|\S+)', script)]
    names = sorted(p.name for p in (root / "windows").glob("*.cs"))
    for name in names:
        shutil.copy(root / "windows" / name, base)
    for label, order in (("abecedne", names),):
        done = subprocess.run([str(FX / "csc.exe"), "/nologo", "/codepage:65001", "/target:winexe", "/out:" + label + ".exe",
                               *["/r:" + r for r in refs], *order], cwd=base, capture_output=True)
        assert done.returncode == 0, done.stdout.decode("utf-8", "replace")[-800:]
        code = ("try { $t=[Reflection.Assembly]::LoadFile('%s').GetType('Abyssa');"
                "[Runtime.CompilerServices.RuntimeHelpers]::RunClassConstructor($t.TypeHandle);'ok' }"
                "catch { $e=$_.Exception; while($e.InnerException) { $e=$e.InnerException }; $e.GetType().Name+' '+$e.StackTrace }") % win(base / (label + ".exe"))
        out = subprocess.run([PS, "-NoProfile", "-STA", "-Command", code], capture_output=True, text=True, errors="replace").stdout.strip()
        assert out == "ok", label + ": " + out[:600]
    print("poradi_souboru_check: OK")
finally:
    shutil.rmtree(base, ignore_errors=True)
