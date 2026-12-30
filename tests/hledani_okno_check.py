#!/usr/bin/env python3
"""Hledání Clauda v okně prvního nastavení (windows/Profile.cs AddSetupScan, GH-05): doběhne, neblokuje okno, ukáže nálezy a opravu.

Co hledání pozná, zkouší tests/test_claude_discovery.py. Potřebuje WSL s překladačem Windows; s cestou k .png uloží snímky."""
import pathlib
import shutil
import sys

root = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "tools"))
import panel_screenshot as shot

if not shot.CSC.exists():
    raise SystemExit("přeskočeno: bez překladače Windows")
work = shot.workdir().with_name("gothelper-hledani")
shutil.rmtree(work, ignore_errors=True)
try:
    exe = shot.build(work)
    for lang in ("cs", "en"):
        shot.shoot(exe, lang, "hledani", pathlib.Path(sys.argv[1]).with_suffix("." + lang + ".png") if sys.argv[1:] else None)
finally:
    shutil.rmtree(work, ignore_errors=True)
print("hledani_okno_check: OK")
