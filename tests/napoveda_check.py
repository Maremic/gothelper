#!/usr/bin/env python3
"""Okno Nápověda (windows/Help.cs): každá kapitola má obsah, anglická verze nemá zbylou češtinu a karta „radí“ nápovědu nabídne
jen jednou. Kontroly jsou v tools/PanelScreenshot.cs HelpCheck.

Běží na kopii s prázdnými daty jako snímek pultu, skutečné Abyssy se nedotkne. S cestou k souboru .png uloží obrázky kapitol."""
import pathlib
import shutil
import sys

root = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "tools"))
import panel_screenshot as shot

if not shot.CSC.exists():
    raise SystemExit("přeskočeno: bez překladače Windows")
work = shot.workdir().with_name("gothelper-napoveda-okno")
shutil.rmtree(work, ignore_errors=True)
try:
    exe = shot.build(work)
    for lang in ("cs", "en"):
        for chapter in range(5) if sys.argv[1:] else [0]:
            out = pathlib.Path(sys.argv[1]).with_suffix(".%s%d.png" % (lang, chapter)) if sys.argv[1:] else work / "okno.png"
            shot.shoot(exe, lang, "napoveda%d" % chapter, out)
    print("napoveda_check: OK")
finally:
    shutil.rmtree(work, ignore_errors=True)
