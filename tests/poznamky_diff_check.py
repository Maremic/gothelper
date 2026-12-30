#!/usr/bin/env python3
"""Poznámky k řádkům změn (quest:306, windows/PultNotes.cs): víc poznámek z různých souborů jde do odpovědi session jako jedna
zpráva, za rozepsaný text, a samo se nic neodešle. Kontroly jsou v tools/PanelScreenshot.cs NotesCheck.

Běží na kopii s prázdnými daty, skutečné Abyssy se nedotkne. S cestou k souboru .png uloží snímek okna Změny."""
import pathlib
import shutil
import sys

root = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "tools"))
import panel_screenshot as shot

if not shot.CSC.exists():
    raise SystemExit("přeskočeno: bez překladače Windows")
work = shot.workdir().with_name("gothelper-poznamky")
shutil.rmtree(work, ignore_errors=True)
try:
    exe = shot.build(work)
    shot.shoot(exe, "cs", "poznamky", pathlib.Path(sys.argv[1]) if sys.argv[1:] else work / "okno.png")
    print("poznamky_diff_check: OK")
finally:
    shutil.rmtree(work, ignore_errors=True)
