#!/usr/bin/env python3
"""Snímek pultu do README na vymyšlených datech (docs/img/panel.png anglicky, docs/img/panel.cs.png česky).

Proč ne obyčejný snímek obrazovky: na skutečném pultu jsou názvy session, složky a otázky z práce, a ty do veřejného
repa nesmí. Skript proto sestaví zvláštní program z kopie windows/, ve které složku s nastavením
(%LOCALAPPDATA%) nahradí prázdnou složkou vedle programu – k datům skutečné Abyssy se nedostane a běžící Abyssy se
nedotkne. Vymyšlené session jsou v tools/PanelScreenshot.cs. Vychází vždy s volným skinem, bez prémiové grafiky.

Použití (WSL): python3 tools/panel_screenshot.py [en|cs]"""
import pathlib
import re
import shutil
import subprocess
import sys

root = pathlib.Path(__file__).resolve().parents[1]
CSC = pathlib.Path("/mnt/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe")
DATA = "Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)"
SHOW = "pult.Show();pult.Activate();"
OUT = {"en": root / "docs/img/panel.png", "cs": root / "docs/img/panel.cs.png"}


def build(work):
    """Kopie windows/ a skins/ do work, přesměrovaná data, okno mimo obrazovku a bez převzetí klávesnice."""
    tracked = subprocess.run(["git", "ls-files", "windows", "skins"], cwd=root, capture_output=True, text=True, check=True).stdout.splitlines()
    for name in tracked:   # jen soubory z gitu: prémiovou grafiku v pracovní kopii git ignoruje
        target = work / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(root / name, target)
    for path in (work / "windows").glob("*.cs"):
        code = path.read_text(encoding="utf-8-sig")
        code = code.replace(DATA, 'System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"data")')
        # Media.cs tak jen hledá nainstalovaný prohlížeč, data nečte
        assert path.name == "Media.cs" or "LocalApplicationData" not in code, "%s čte skutečnou složku s daty" % path.name
        if path.name == "Pult.cs":
            assert code.count(SHOW) == 1
            code = code.replace(SHOW, "pult.ShowActivated=false;pult.ShowInTaskbar=false;pult.Left=-20000;pult.Show();")
        path.write_text(code, encoding="utf-8")
    shutil.copyfile(root / "tools/PanelScreenshot.cs", work / "windows/PanelScreenshot.cs")
    line = next(l for l in (root / "windows/Spustit.cmd").read_text(encoding="utf-8").splitlines() if 'csc.exe" /nologo' in l)
    line = line.replace("%fx%", r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319").replace("%wm%", r"C:\Windows\System32\WinMetadata")
    line = re.sub(r"/win32icon:\S+ ", "", line).replace("/target:winexe", "/target:exe")
    line = line.replace("/out:Abyssa.exe", "/main:PanelScreenshotEntry /out:PanelScreenshot.exe") + " PanelScreenshot.cs"
    args = [a.replace('"', "") for a in re.findall(r'(?:[^\s"]|"[^"]*")+', line)]
    subprocess.run([str(CSC), *args[1:]], cwd=work / "windows", check=True)
    exe = work / "windows/PanelScreenshot.exe"
    exe.chmod(0o755)
    return exe


def main():
    temp = subprocess.run(["/mnt/c/Windows/System32/cmd.exe", "/c", "echo %TEMP%"], cwd="/mnt/c", capture_output=True, text=True).stdout.strip()
    base = pathlib.Path(subprocess.run(["wslpath", temp], capture_output=True, text=True, check=True).stdout.strip())
    work = base / "gothelper-panel-screenshot"
    shutil.rmtree(work, ignore_errors=True)
    try:
        exe = build(work)
        for lang in sys.argv[1:] or OUT:
            data = work / "windows/data/Gothelper"
            shutil.rmtree(data, ignore_errors=True)
            data.mkdir(parents=True)
            (data / "jazyk.txt").write_text(lang, encoding="utf-8")
            subprocess.run([str(exe), "panel.png", lang], cwd=work / "windows", check=True, timeout=60)
            shutil.copyfile(work / "windows/panel.png", OUT[lang])
            print(OUT[lang].relative_to(root))
    finally:
        shutil.rmtree(work, ignore_errors=True)


main()
