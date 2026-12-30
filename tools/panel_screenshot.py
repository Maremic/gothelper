#!/usr/bin/env python3
"""Snímky pultu (docs/img/panel*.png) a velínu (docs/img/control-room*.png) do README na vymyšlených datech, anglicky a česky.

Proč ne obyčejný snímek obrazovky: na skutečném pultu jsou názvy session, složky a otázky z práce, a ty do veřejného
repa nesmí. Skript proto sestaví zvláštní program z kopie windows/, ve které složku s nastavením
(%LOCALAPPDATA%) nahradí prázdnou složkou vedle programu – k datům skutečné Abyssy se nedostane a běžící Abyssy se
nedotkne. Vymyšlené session jsou v tools/PanelScreenshot.cs. Vychází vždy s volným skinem, bez prémiové grafiky.

Použití (WSL, nebo přímo Windows jako v CI): python3 tools/panel_screenshot.py [panel|velin]"""
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile

root = pathlib.Path(__file__).resolve().parents[1]
CSC = pathlib.Path(("C:" if os.name == "nt" else "/mnt/c") + "/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe")
DATA = "Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)"
SHOW = "pult.ShowActivated=!quiet;"
OUT = {(kind, lang): root / "docs/img" / (name + (".cs" if lang == "cs" else "") + ".png")
       for kind, name in (("panel", "panel"), ("velin", "control-room")) for lang in ("en", "cs")}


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
            code = code.replace(SHOW, "quiet=true;pult.ShowActivated=false;pult.ShowInTaskbar=false;pult.Left=-20000;")
        if path.name == "Scene.cs":   # Place: karta Hotovo a klobouk by se jinak ukázaly na skutečné obrazovce
            here = "x=Math.Round(x);y=Math.Round(y);"
            assert code.count(here) == 1
            code = code.replace(here, "x=-20000;y=0;")
        if path.name == "Velin.cs":   # velín se roztahuje přes skutečný hlavní monitor; tady přes vymyšlený 1600×900 mimo obrazovku
            here = "var a=Forms.Screen.PrimaryScreen.WorkingArea;"
            assert code.count(here) == 1
            code = code.replace(here, "var a=new System.Drawing.Rectangle(-20000,0,(int)(1600/scale.M11),(int)(900/scale.M22));")
        if path.name == "Team.cs":   # AskLine: otázka na jméno taky mimo obrazovku
            assert code.count("dialog.Show();dialog.Activate();") == 1
            code = code.replace("dialog.Show();dialog.Activate();", "dialog.Left=-20000;dialog.ShowActivated=false;dialog.Show();")
        if path.name == "Art.cs":   # restart po změně vzhledu by spustil další kopii; tady se jen počítá (tests/prvni_jmeno_check.py)
            assert code.count("void RestartForArt() {") == 1
            code = code.replace("void RestartForArt() {", "int restarts;\n    void RestartForArt() {\n        restarts++;if(restarts>0) return;")
        if path.name == "Profile.cs":   # první nastavení a připojení
            assert code.count("win.Show();win.Activate();") == 1
            code = code.replace("win.Show();win.Activate();", "win.WindowStartupLocation=WindowStartupLocation.Manual;win.Left=-20000;win.ShowActivated=false;win.ShowInTaskbar=false;win.Show();")
        if path.name == "SettingsHub.cs":
            assert code.count("window.Show();") == 1 and code.count("window.Activate();") == 1   # ShowPaper: nastavení i nápověda
            code = code.replace("window.Show();", "window.WindowStartupLocation=WindowStartupLocation.Manual;window.Left=-20000;window.ShowActivated=false;window.ShowInTaskbar=false;window.Show();")
            code = code.replace("window.Activate();", "")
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


def workdir():
    """Složka na straně Windows: program ze složky WSL by .NET nespustil s plnými právy."""
    if os.name == "nt":
        return pathlib.Path(tempfile.gettempdir()) / "gothelper-panel-screenshot"
    temp = subprocess.run(["/mnt/c/Windows/System32/cmd.exe", "/c", "echo %TEMP%"], cwd="/mnt/c", capture_output=True, text=True).stdout.strip()
    base = pathlib.Path(subprocess.run(["wslpath", temp], capture_output=True, text=True, check=True).stdout.strip())
    return base / "gothelper-panel-screenshot"


def shoot(exe, lang, kind, output):
    """Spustí sestavený program s prázdnými daty a obrázek zkopíruje do output. kind = panel | velin | nastaveni | napoveda[číslo kapitoly]."""
    work = exe.parents[1]
    data = work / "windows/data/Gothelper"
    shutil.rmtree(data, ignore_errors=True)
    data.mkdir(parents=True)
    (data / "jazyk.txt").write_text(lang, encoding="utf-8")
    if not kind.startswith("jmeno"):   # „jmeno“ zkouší první spuštění, jinak by se Abyssa ptala na jméno
        (data / "jmeno.txt").write_text("Alex", encoding="utf-8")
    subprocess.run([str(exe), "panel.png", lang, kind], cwd=work / "windows", check=True, timeout=60)
    if output:
        shutil.copyfile(work / "windows/panel.png", output)


def main():
    work = workdir()
    shutil.rmtree(work, ignore_errors=True)
    try:
        exe = build(work)
        for (kind, lang), output in OUT.items():
            if sys.argv[1:] and kind not in sys.argv[1:]:
                continue
            shoot(exe, lang, kind, output)
            print(output.relative_to(root))
    finally:
        shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    main()
