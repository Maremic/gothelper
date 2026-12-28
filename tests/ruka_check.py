#!/usr/bin/env python3
"""Kostěná ruka kostlivce z okraje obrazovky (windows/BoneArm.cs): kosti nemění délku, ruka vyrůstá z okraje a nikde není useknutá.
Kontroly jsou v tools/PanelScreenshot.cs BoneCheck. S cestou k souboru .png uloží pás snímků pohybu.

Běží na kopii s prázdnými daty jako snímek pultu, skutečné Abyssy se nedotkne."""
import pathlib
import shutil
import sys

root = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "tools"))
import panel_screenshot as shot

if not shot.CSC.exists():
    raise SystemExit("přeskočeno: bez překladače Windows")
work = shot.workdir().with_name("gothelper-ruka")
shutil.rmtree(work, ignore_errors=True)
try:
    exe = shot.build(work)
    shot.shoot(exe, "cs", "ruka", pathlib.Path(sys.argv[1]) if sys.argv[1:] else work / "ruka.png")
    print("ruka_check: OK")
finally:
    shutil.rmtree(work, ignore_errors=True)
