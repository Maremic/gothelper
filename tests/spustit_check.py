#!/usr/bin/env python3
"""Spustit.cmd: ukončení běžící Abyssy před sestavením.

Pustí skutečný řádek „powershell …“ ze Spustit.cmd, jen s jinými jmény (proces AbyssaZk, signál …Zk), takže se opravdové
Abyssy nedotkne. Místo Abyssy běží malý program, který na signál skončí sám (kód 7) – natvrdo ukončený by měl kód jiný.
Potřebuje Windows (z WSL nebo přímo); jinde se přeskočí."""
import pathlib
import re
import shutil
import subprocess
import tempfile

root = pathlib.Path(__file__).resolve().parents[1]
CSC = pathlib.Path("/mnt/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe")
PS = "/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe"
FAKE = """using System;using System.Threading;
class P { static int Main(string[] a) { bool made;var e=new EventWaitHandle(false,EventResetMode.ManualReset,"Gothelper.AbyssaZk.Quit",out made);
 Console.WriteLine("ready");if(a.Length>0) { Thread.Sleep(25000);return 1; } return e.WaitOne(25000)?7:1; } }"""

if not CSC.exists() or not pathlib.Path(PS).exists():
    raise SystemExit("přeskočeno: bez Windows")
text = (root / "windows" / "Spustit.cmd").read_text(encoding="utf-8")
line = next(l for l in text.splitlines() if l.startswith("powershell "))
command = re.search(r'-Command "(.*)"$', line).group(1).replace("Abyssa", "AbyssaZk")
assert "Gothelper.AbyssaZk.Quit" in command and "Gothelper.Abyssa." not in command

temp = subprocess.run([PS, "-NoProfile", "-Command", "[IO.Path]::GetTempPath()"], capture_output=True, text=True).stdout.strip()
base = pathlib.Path(tempfile.mkdtemp(prefix="spustit-", dir=subprocess.check_output(["wslpath", temp], text=True).strip()))


def quit_from(folder):
    done = subprocess.run([PS, "-NoProfile", "-Command", command], cwd=folder, capture_output=True, text=True)
    assert done.returncode == 0, done


def start(folder, *args):
    p = subprocess.Popen([str(folder / "AbyssaZk.exe"), *args], cwd=folder, stdout=subprocess.PIPE, text=True)
    assert p.stdout.readline().strip() == "ready"
    return p


try:
    here, other = base / "tady", base / "jinde"
    here.mkdir()
    other.mkdir()
    (here / "p.cs").write_text(FAKE)
    subprocess.run([str(CSC), "/nologo", "/out:AbyssaZk.exe", "p.cs"], cwd=here, check=True, capture_output=True)
    shutil.copy(here / "AbyssaZk.exe", other)

    quit_from(here)                     # nic neběží (GitHub): projde
    p = start(here)
    quit_from(other)                    # sestavení v jiné složce běžící program nechá být
    assert p.poll() is None, "ukončilo to program z jiné složky"
    quit_from(here)
    assert p.wait(5) == 7, "neskončil sám na signál"
    p = start(here, "hluchy")           # na signál nereaguje: až po 10 s natvrdo
    quit_from(here)
    assert p.wait(5) != 7
    print("ok")
finally:
    shutil.rmtree(base, ignore_errors=True)
