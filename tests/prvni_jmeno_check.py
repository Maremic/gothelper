#!/usr/bin/env python3
"""První spuštění u nového člověka: nejdřív otázka na jméno, pult až po ní (windows/Pult.cs OpenPultAtStart, Profile.cs AskUserName).
Kontrola je v tools/PanelScreenshot.cs FirstNameCheck. Běží na kopii s prázdnými daty mimo obrazovku, skutečné Abyssy se nedotkne."""
import pathlib
import shutil
import sys

root = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "tools"))
import panel_screenshot as shot

if not shot.CSC.exists():
    raise SystemExit("přeskočeno: bez překladače Windows")
work = shot.workdir().with_name("gothelper-prvni-jmeno")
shutil.rmtree(work, ignore_errors=True)
try:
    shot.shoot(shot.build(work), "cs", "jmeno", None)
    print("prvni_jmeno_check: OK")
finally:
    shutil.rmtree(work, ignore_errors=True)
