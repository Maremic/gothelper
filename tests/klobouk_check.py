#!/usr/bin/env python3
"""Na schovanou Abyssu (klobouk v rohu, windows/PeekHat.cs) jde kliknout všude, ne jen úplně nahoře (hlášeno 29. 12. 2026).
Windows propouští klik skrz úplně průhledné body okna, proto se měří krytí vykresleného klobouku v klidu i zvednutého po najetí.
Spuštění: python3 tests/klobouk_check.py. Žádné okno neotevírá; obrázek je volný skin z repa."""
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


SCRIPT = r"""
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,PresentationFramework,WindowsBase
$t=[Reflection.Assembly]::LoadFile('%s').GetType('Abyssa')
$make=$t.GetMethod('HatStage',[Reflection.BindingFlags]'Static,NonPublic')
$art=New-Object Windows.Media.Imaging.BitmapImage (New-Object Uri '%s')
foreach($kind in 'obrazek','klobouk') { foreach($rise in 24,0) {
  $image=New-Object Windows.Controls.Image; $image.Source=$art; $image.Width=160; $image.Height=90
  $image.RenderTransform=New-Object Windows.Media.TranslateTransform 0,$rise
  if($kind -eq 'klobouk') { $given=New-Object object[] 1; $given[0]=$image.PSObject.BaseObject; $stage=$make.Invoke($null,$given) } else { $stage=New-Object Windows.Controls.Canvas; $stage.Width=160; $stage.Height=90; [void]$stage.Children.Add($image) }
  $size=New-Object Windows.Size 160,90
  $stage.Measure($size); $stage.Arrange((New-Object Windows.Rect $size)); $stage.UpdateLayout()
  $shot=New-Object Windows.Media.Imaging.RenderTargetBitmap 160,90,96,96,([Windows.Media.PixelFormats]::Pbgra32)
  $shot.Render($stage); $bytes=New-Object byte[] (160*90*4); $shot.CopyPixels($bytes,640,0)
  $holes=0; $corner=0
  for($y=30;$y -lt 88;$y+=2) { for($x=14;$x -lt 146;$x+=2) { if($bytes[($y*160+$x)*4+3] -eq 0) { $holes++ } } }
  for($y=0;$y -lt 20;$y+=2) { for($x=0;$x -lt 8;$x+=2) { if($bytes[($y*160+$x)*4+3] -ne 0) { $corner++ } } }
  "$kind $rise $holes $corner" } }
"""
temp = subprocess.run([PS, "-NoProfile", "-Command", "[IO.Path]::GetTempPath()"], capture_output=True, text=True).stdout.strip()
base = pathlib.Path(tempfile.mkdtemp(prefix="klobouk-", dir=subprocess.check_output(["wslpath", temp], text=True).strip()))
try:
    script = (root / "windows" / "Spustit.cmd").read_text(encoding="utf-8")
    refs = [r.replace('"', "").replace("%fx%", win(FX)).replace("%wm%", r"C:\Windows\System32\WinMetadata")
            for r in re.findall(r'/r:("[^"]+"|\S+)', script)]
    for path in (root / "windows").glob("*.cs"):
        shutil.copy(path, base)
    shutil.copy(sorted((root / "skins").glob("*/peek-hat.png"))[0], base / "hat.png")
    done = subprocess.run([str(FX / "csc.exe"), "/nologo", "/codepage:65001", "/target:winexe", "/out:a.exe", *["/r:" + r for r in refs], "*.cs"],
                          cwd=base, capture_output=True)
    assert done.returncode == 0, done.stdout.decode("utf-8", "replace")[-800:]
    (base / "mereni.ps1").write_text(SCRIPT % (win(base / "a.exe"), win(base / "hat.png")), encoding="utf-8-sig")
    done = subprocess.run([PS, "-NoProfile", "-STA", "-ExecutionPolicy", "Bypass", "-File", win(base / "mereni.ps1")], capture_output=True, text=True, errors="replace")
    rows = {tuple(line.split()[:2]): tuple(map(int, line.split()[2:])) for line in done.stdout.splitlines() if len(line.split()) == 4}
    assert len(rows) == 4, done.stdout[-400:] + done.stderr[-800:]
    print("díry (v klidu / po najetí): samotný obrázek", rows["obrazek", "24"][0], "/", rows["obrazek", "0"][0],
          "· klobouk", rows["klobouk", "24"][0], "/", rows["klobouk", "0"][0])
    assert rows["obrazek", "24"][0] and rows["obrazek", "0"][0], "měření nepoznalo díry v samotném obrázku"
    for rise in ("24", "0"):
        assert rows["klobouk", rise] == (0, 0), "klobouk má díry nebo zakrývá roh: " + str(rows)
    print("klobouk_check: OK")
finally:
    shutil.rmtree(base, ignore_errors=True)
