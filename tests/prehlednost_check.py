#!/usr/bin/env python3
"""Přehlednost pultu: jedna barva = jeden stav, karta hotové session má jednu hlavní akci, ve velínu není čekající věc dvakrát
(a žádná se neztratí) a vypnuté animace Windows platí i pro postavu a ruce z okraje. Kontroly jsou v tools/PanelScreenshot.cs
ClarityCheck.

Běží na kopii s prázdnými daty jako snímek pultu, skutečné Abyssy se nedotkne. S cestou k souboru .png uloží snímek velínu."""
import pathlib
import shutil
import sys

root = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "tools"))
import panel_screenshot as shot

if not shot.CSC.exists():
    raise SystemExit("přeskočeno: bez překladače Windows")
work = shot.workdir().with_name("gothelper-prehlednost")
shutil.rmtree(work, ignore_errors=True)
try:
    exe = shot.build(work)
    shot.shoot(exe, "cs", "prehlednost", pathlib.Path(sys.argv[1]) if sys.argv[1:] else work / "okno.png")
    print("prehlednost_check: OK")
finally:
    shutil.rmtree(work, ignore_errors=True)
