"""Nastavení, které se právě ukládá (soubor je na okamžik prázdný), konektor nesmí přepsat výchozím obsahem (quest:312).
Spuštění: python3 tests/ukladane_nastaveni_check.py  → UKLADANE-NASTAVENI-OK. Běží v dočasné složce."""
import importlib.machinery
import importlib.util
import os
import sys
import tempfile
import threading
import time
from pathlib import Path

source = Path(__file__).resolve().parent.parent / "connector" / "connect.py"
with tempfile.TemporaryDirectory() as tmp:
    os.environ["HOME"] = tmp
    sys.dont_write_bytecode = True
    loader = importlib.machinery.SourceFileLoader("konektor", str(source))
    connect = importlib.util.module_from_spec(importlib.util.spec_from_loader("konektor", loader))
    loader.exec_module(connect)
    path = Path(tmp) / "nastaveni.txt"
    path.write_text("", encoding="utf-8")
    saving = threading.Thread(target=lambda: (time.sleep(0.08), path.write_text("rezim = moje\n", encoding="utf-8")))
    saving.start()
    text = connect.ensure_text(path, "rezim = vychozi\n")
    saving.join()
    if text != "rezim = moje\n" or path.read_text(encoding="utf-8") != "rezim = moje\n":
        raise SystemExit("ukladane_nastaveni_check: rozepsané nastavení se nahradilo výchozím: " + repr(text))
    for prepare in (lambda: path.write_text("", encoding="utf-8"), path.unlink):   # opravdu prázdný nebo chybějící = výchozí obsah
        prepare()
        if connect.ensure_text(path, "rezim = vychozi\n") != "rezim = vychozi\n":
            raise SystemExit("ukladane_nastaveni_check: výchozí nastavení se nezaložilo")
print("UKLADANE-NASTAVENI-OK")
