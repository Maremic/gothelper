#!/usr/bin/env python3
"""Průvodce /gothelper-nastaveni, katalog konektorů a popisy příkazů v jazyce Abyssy. Česky se instaluje přesně soubor z repa, anglicky překlad.
Dva jazyky vedle sebe se časem rozejdou, proto se porovnává stavba: stejné nadpisy, položky, soubory a příkazy."""
import importlib.util
import pathlib
import re
import sys
import tempfile
from unittest.mock import patch

root = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "connector"))
spec = importlib.util.spec_from_file_location("connect", root / "connector" / "connect.py")
c = importlib.util.module_from_spec(spec)
sys.argv = ["connect.py"]
spec.loader.exec_module(c)
DIACRITICS = re.compile("[áčďéěíňóřšťúůýžÁČĎÉĚÍŇÓŘŠŤÚŮÝŽ]")


def speak(code):
    c._language, c._words, c._word_prefixes = code, None, []


def shape(text):
    """Nadpisy (úrovně), počet odrážek a kroků, řádky tabulek, bloky kódu a příkazy v `…`, které musí být v obou jazycích."""
    lines = text.splitlines()
    codes = sorted({code for code in re.findall(r"`([^`\n]+)`", text)
                    if re.match(r"(mcp__|gh |claude |uname|echo |/|--|~/\.|python3 ~|profil-|file: )", code) and "<" not in code and "claude-" not in code})
    return ([len(line) - len(line.lstrip("#")) for line in lines if line.startswith("#")],
            sum(bool(re.match(r"\s*- ", line)) for line in lines), sum(bool(re.match(r"\s*\d+\. ", line)) for line in lines),
            sum(line.startswith("|") for line in lines), text.count("```"), codes)


skills = root / "connector" / "skills"
guide, catalogue = skills / "gothelper-nastaveni", root / "connector" / "konektory-katalog.md"
speak("cs")
for folder in sorted(skills.iterdir()):
    assert c.skill_text(folder) == (folder / "SKILL.md").read_text(encoding="utf-8"), "česky beze změny: " + folder.name
assert c.profile_path(root, "katalog") == catalogue

speak("en")
english = c.skill_text(guide)
assert english == (guide / "SKILL.en.md").read_text(encoding="utf-8") and english.startswith("---\nname: gothelper-nastaveni\ndescription: ")
assert shape(english)[:5] == shape((guide / "SKILL.md").read_text(encoding="utf-8"))[:5], "průvodce: jiná stavba než česky"
czech_codes, english_codes = shape((guide / "SKILL.md").read_text(encoding="utf-8"))[5], shape(english)[5]
assert czech_codes == english_codes, set(czech_codes) ^ set(english_codes)
# Česky smí zůstat jen to, co se píše do nastavení nebo čte ze starého profilu.
rest = english
for kept in ("`stav: zapojeno / později / nechci / rozbité`", "`úkoly do = …`"):
    assert kept in rest, kept
    rest = rest.replace(kept, "")
assert not DIACRITICS.search(rest), [line for line in rest.splitlines() if DIACRITICS.search(line)]

translated = c.profile_path(root, "katalog")
assert translated.name == "konektory-katalog.en.md" and translated in [path for _, path in c.connector_sources()], "katalog se neinstaluje"
text = translated.read_text(encoding="utf-8")
assert shape(text)[:5] == shape(catalogue.read_text(encoding="utf-8"))[:5] and shape(text)[5] == shape(catalogue.read_text(encoding="utf-8"))[5], "katalog: jiná stavba"
left = [line for line in text.splitlines() if DIACRITICS.search(line.replace("Čeština", "").replace("Všechno sedí", ""))]
assert not left, left

# /koordinator a /rozhod: přeložený popis a pokyn mluvit anglicky, tělo stejné.
for name in ("koordinator", "rozhod"):
    czech, mixed = (skills / name / "SKILL.md").read_text(encoding="utf-8"), c.skill_text(skills / name)
    head, body = mixed.split("\n---\n", 1)
    assert head.startswith("---\nname: " + name + "\ndescription: ") and not DIACRITICS.search(head), "popis bez překladu (změnil se v SKILL.md?): " + name
    assert body == c.SKILL_NOTE + czech.split("\n---\n", 1)[1], name

# Instalace podle jazyka; profil psaný podle anglických šablon čte konektor stejně jako český.
with tempfile.TemporaryDirectory() as home:
    with patch.object(pathlib.Path, "home", lambda: pathlib.Path(home)):
        c.install_skills()
        target = pathlib.Path(home) / ".claude" / "skills" / "gothelper-nastaveni"
        assert (target / "SKILL.md").read_text(encoding="utf-8") == english and [p.name for p in target.iterdir()] == ["SKILL.md"]
    bridge = pathlib.Path(home) / "Gothelper" / "bridge"
    (bridge.parent / "profil").mkdir(parents=True)
    blocks = re.findall(r"```markdown\n(.*?)```", english, flags=re.S)
    (bridge.parent / "profil" / "prostredi.md").write_text(blocks[0], encoding="utf-8")
    (bridge.parent / "profil" / "konektory.md").write_text(blocks[1], encoding="utf-8")
    context = c.profile_context(bridge)
    assert "<role and main work, in one sentence>" in context and "Windows 11" not in context, context
    assert "connected: Gmail; no: Slack; broken: <company system>" in context, context
speak("de")   # jazyk bez překladu: vše česky, nic nespadne
assert c.skill_text(guide) == (guide / "SKILL.md").read_text(encoding="utf-8") and c.profile_path(root, "katalog") == catalogue
print("pruvodce_jazyk_check: OK")
