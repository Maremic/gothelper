"""Kontrola rad do Toolboxu (connector/connect.py add_tip, Academy A1), bez Abyssy.
Spuštění: python3 tests/tips_check.py  → TIPS-OK. Běží v dočasné složce, nic jiného nemění.

Proč (roadmapa 8. 12. 2026, A1): u rady má být zdroj a klíč session, aby ji Abyssa ukázala až po doběhnutí té session
(Toolbox.cs GuideTips) – formát řádku musí sedět s tím, co čte Toolbox.cs (TipLine, TipSession, „ — zdroj: “)."""
import importlib.util
import re
import sys
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
sys.argv = ["connect.py"]
spec.loader.exec_module(connect)

with tempfile.TemporaryDirectory() as tmp:
    root = Path(tmp) / "Gothelper" / "most"
    root.mkdir(parents=True)
    connect.add_tip(root, "Na opakovanou kontrolu se hodí /loop.", "https://code.claude.com/docs/en/loop", "ab12" * 8)
    connect.add_tip(root, "Bez zdroje a session.")
    lines = (root.parent / "toolbox-rady.md").read_text(encoding="utf-8").splitlines()
    tip_line = re.compile(r"^[-*]\s*\[([ xX])\]\s*(?:(\d{4}-\d{2}-\d{2} \d{1,2}:\d{2})\s*·\s*)?(.*)$")
    first, second = (tip_line.match(line) for line in lines[-2:])
    assert first and first.group(1) == " " and first.group(2), lines[-2]
    text = first.group(3)
    assert re.search(r"<!--\s*s:(" + "ab12" * 8 + r")\s*-->$", text), text
    assert " — zdroj: https://code.claude.com/docs/en/loop <!--" in text, text
    assert second and second.group(3) == "Bez zdroje a session.", lines[-1]
print("TIPS-OK")
