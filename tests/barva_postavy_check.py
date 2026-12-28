#!/usr/bin/env python3
"""Barva postavy a oken (windows/SkinTint.cs): kostlivci se obarví oděv a kosti zůstanou, volba je v nabídce jen jednou
a technická verze umí i vlastní barvu. Kontroly jsou v tools/PanelScreenshot.cs ColorCheck. S cestou k souboru .png uloží přehled všech póz.

Běží na kopii s prázdnými daty jako snímek pultu, skutečné Abyssy se nedotkne."""
import pathlib
import shutil
import sys

root = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "tools"))
import panel_screenshot as shot

if not shot.CSC.exists():
    raise SystemExit("přeskočeno: bez překladače Windows")
work = shot.workdir().with_name("gothelper-barva")
shutil.rmtree(work, ignore_errors=True)
try:
    exe = shot.build(work)
    shot.shoot(exe, "cs", "barvy", pathlib.Path(sys.argv[1]) if sys.argv[1:] else work / "barvy.png")
    print("barva_postavy_check: OK")
finally:
    shutil.rmtree(work, ignore_errors=True)
