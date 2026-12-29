#!/usr/bin/env python3
"""Hláška „Jsem aktualizovaná“ se ukáže hned po výměně, ne až po příštím startu (quest:291). Jen na Windows, jinde se přeskočí.

Výměna zapíše vysledek.txt až potom, co se nová Abyssa ohlásí (po 10 s) a vymění se konektor. Kdo by se díval jen při ohlášení,
přišel by brzy. Test proto pustí pozdější tik (UpdateTick) a čeká, že výsledek přečte a smaže. Pracuje v dočasné složce:
skutečné složky Abyssy se nedotkne, před tikem si to ověří."""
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


# updateBorn=1: první tik už byl. updateBusy: skončit hned po přečtení výsledku. „jak=test“ = žádná bublina, ta by chtěla okna.
SCRIPT = r"""
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,PresentationFramework,WindowsBase
$t=[Reflection.Assembly]::LoadFile('%s').GetType('Abyssa')
$s=[Reflection.BindingFlags]'Static,NonPublic'; $i=[Reflection.BindingFlags]'Instance,NonPublic'
$t.GetField('ToolboxHome',$s).SetValue($null,'%s')
$dir=$t.GetProperty('updateDir',$s).GetValue($null,$null)
if($dir -ne '%s') { throw "spatna slozka: $dir" }
$a=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($t)
$t.GetField('updateBorn',$i).SetValue($a,[double]1)
$t.GetField('updateBusy',$i).SetValue($a,$true)
[void]$t.GetMethod('UpdateTick',$i).Invoke($a,$null)
'tik hotov'
"""
temp = subprocess.run([PS, "-NoProfile", "-Command", "[IO.Path]::GetTempPath()"], capture_output=True, text=True).stdout.strip()
base = pathlib.Path(tempfile.mkdtemp(prefix="vysledek-", dir=subprocess.check_output(["wslpath", temp], text=True).strip()))
try:
    script = (root / "windows" / "Spustit.cmd").read_text(encoding="utf-8")
    refs = [r.replace('"', "").replace("%fx%", win(FX)).replace("%wm%", r"C:\Windows\System32\WinMetadata")
            for r in re.findall(r'/r:("[^"]+"|\S+)', script)]
    for path in (root / "windows").glob("*.cs"):
        shutil.copy(path, base)
    done = subprocess.run([str(FX / "csc.exe"), "/nologo", "/codepage:65001", "/target:winexe", "/out:a.exe", *["/r:" + r for r in refs], "*.cs"],
                          cwd=base, capture_output=True)
    assert done.returncode == 0, done.stdout.decode("utf-8", "replace")[-800:]
    folder = base / "aktualizace"
    folder.mkdir()
    result = folder / "vysledek.txt"
    result.write_text("jak=test\r\nverze=1\r\nproc=\r\n", encoding="utf-8")
    (base / "tik.ps1").write_text(SCRIPT % (win(base / "a.exe"), win(base), win(folder)), encoding="utf-8-sig")
    done = subprocess.run([PS, "-NoProfile", "-STA", "-ExecutionPolicy", "Bypass", "-File", win(base / "tik.ps1")],
                          capture_output=True, text=True, errors="replace", timeout=60)
    assert "tik hotov" in done.stdout, done.stdout[-400:] + done.stderr[-800:]
    assert not result.exists(), "pozdější tik výsledek výměny nepřečetl, hláška by přišla až po příštím startu"
    print("vysledek_vymeny_check: OK")
finally:
    shutil.rmtree(base, ignore_errors=True)
