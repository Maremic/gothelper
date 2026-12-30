"""Kontrola, že nové znění výchozích pravidel pro Clauda dorazí i lidem, kteří už Abyssu mají (connector/connect.py: OLD_RULES).
Spuštění: python3 tests/vychozi_pravidla_check.py  → VYCHOZI-PRAVIDLA-OK. Běží v dočasné složce, nic jiného nemění.

Proč (30. 12. 2026, quest:311): kdo si pravidla neupravil, dostane s aktualizací nové znění sám. Abyssa takový soubor pozná podle
otisku starého textu v OLD_RULES. Zapomene-li se otisk připsat, lidé zůstanou potichu na starých pravidlech.

Měníš RULES_DEFAULT? 1) změř to (tests/mereni_pravidel/spustit.py), 2) dnešní hodnotu AKTUALNI přidej do OLD_RULES a do VYDANE,
3) do AKTUALNI napiš nový otisk, který ti tahle kontrola vypíše."""
import hashlib
import importlib.util
import sys
import tempfile
from pathlib import Path

AKTUALNI = "f5a1662ec2227884"
ANGLICKA = "d863d9e01afc8b90"   # RULES_DEFAULT_EN
VYDANE = {"8e13599f66babacf"}   # znění, se kterými vyšla v0.4 až v0.6.1

connector = Path(__file__).resolve().parent.parent / "connector" / "connect.py"
sys.path.insert(0, str(connector.parent))
spec = importlib.util.spec_from_file_location("connect", connector)
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


def check(ok, what):
    if not ok:
        raise SystemExit("vychozi_pravidla_check: " + what)


now = hashlib.sha256(module.RULES_DEFAULT.strip().encode()).hexdigest()[:16]
check(now == AKTUALNI, "RULES_DEFAULT se změnil (" + now + "), postup je nahoře v tomhle souboru")
check(now not in module.OLD_RULES, "dnešní znění je mezi starými")
english = hashlib.sha256(module.RULES_DEFAULT_EN.strip().encode()).hexdigest()[:16]
check(english == ANGLICKA, "RULES_DEFAULT_EN se změnil (" + english + "), postup je nahoře v tomhle souboru (ANGLICKA místo AKTUALNI)")
check(english not in module.OLD_RULES, "dnešní anglické znění je mezi starými")
check(VYDANE <= module.OLD_RULES, "v OLD_RULES chybí vydané znění " + ", ".join(sorted(VYDANE - module.OLD_RULES)))

module._language = "cs"   # kontrola nesmí záviset na jazyku Abyssy na tomhle počítači
with tempfile.TemporaryDirectory() as tmp:
    root = Path(tmp) / "Gothelper" / "most"
    root.mkdir(parents=True)
    path = root.parent / "pravidla-claude.md"
    # Neupravený starý soubor (Windows konce řádků) se povýší, upravený zůstane.
    old = "# staré výchozí znění\n- pravidlo"
    module.OLD_RULES.add(hashlib.sha256(old.encode()).hexdigest()[:16])
    path.write_bytes(old.replace("\n", "\r\n").encode())
    check(module.claude_rules(root)[1] and path.read_bytes().decode().replace("\r\n", "\n") == module.RULES_DEFAULT, "staré znění se nepovýšilo")
    path.write_text(old + " moje", encoding="utf-8")
    module.claude_rules(root)
    check(path.read_text(encoding="utf-8") == old + " moje", "upravená pravidla se přepsala")
print("VYCHOZI-PRAVIDLA-OK")
