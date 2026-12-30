#!/usr/bin/env python3
"""První spuštění u nového člověka: úvodní dotazník (windows/Dotaznik.cs), pult až po něm. Zavření nic nezmění, projití se změnou
postavy a barvy uloží oboje a restartuje jen jednou, anglicky nezbyla čeština. Kontroly jsou v tools/PanelScreenshot.cs IntroCheck.
Běží na kopii s prázdnými daty mimo obrazovku, skutečné Abyssy se nedotkne. S cestou k souboru .png uloží obrázky kroků."""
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
    exe = shot.build(work)
    for lang, kind in (("cs", "jmeno"), ("cs", "jmenoprojit"), ("en", "jmenoprojit")):
        shot.shoot(exe, lang, kind, None)
    for lang in ("cs", "en") if sys.argv[1:] else ():
        for step in range(4):
            shot.shoot(exe, lang, "jmeno%d" % step, pathlib.Path(sys.argv[1]).with_suffix(".%s%d.png" % (lang, step)))
    print("prvni_jmeno_check: OK")
finally:
    shutil.rmtree(work, ignore_errors=True)
