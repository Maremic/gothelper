#!/usr/bin/env python3
"""Okno Nastavení a nástroje (windows/SettingsHub.cs) nad skutečnou nabídkou: krátká hlavní nabídka, žádná prázdná skupina,
hledání bez diakritiky i v podnabídkách a klik, který opravdu změní nastavení. Kontroly jsou v tools/PanelScreenshot.cs HubCheck.

Běží na kopii s prázdnými daty jako snímek pultu, skutečné Abyssy se nedotkne. S cestou k souboru .png uloží i obrázek okna."""
import pathlib
import shutil
import sys

root = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "tools"))
import panel_screenshot as shot

if not shot.CSC.exists():
    raise SystemExit("přeskočeno: bez překladače Windows")
work = shot.workdir().with_name("gothelper-nastaveni-okno")
shutil.rmtree(work, ignore_errors=True)
try:
    exe = shot.build(work)
    for lang in ("cs", "en"):
        out = pathlib.Path(sys.argv[1]).with_suffix("." + lang + ".png") if sys.argv[1:] else work / "okno.png"
        shot.shoot(exe, lang, "nastaveni", out)
    print("nastaveni_okno_check: OK")
finally:
    shutil.rmtree(work, ignore_errors=True)
