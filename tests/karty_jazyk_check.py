#!/usr/bin/env python3
"""Karta „Hotovo“, klobouk v rohu a dok technické verze mluví jazykem aplikace; v angličtině v nich nezbyla čeština.
Kontrola je v tools/PanelScreenshot.cs CardLanguageCheck.

Běží na kopii s prázdnými daty jako snímek pultu, skutečné Abyssy se nedotkne."""
import pathlib
import shutil
import sys

root = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "tools"))
import panel_screenshot as shot

if not shot.CSC.exists():
    raise SystemExit("přeskočeno: bez překladače Windows")
work = shot.workdir().with_name("gothelper-karty-jazyk")
shutil.rmtree(work, ignore_errors=True)
try:
    exe = shot.build(work)
    for lang in ("cs", "en"):
        for kind in ("karty", "karty-technicka"):   # s postavou a bez ní
            shot.shoot(exe, lang, kind, None)
    print("karty_jazyk_check: OK")
finally:
    shutil.rmtree(work, ignore_errors=True)
