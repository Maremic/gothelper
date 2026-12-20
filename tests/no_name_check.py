"""Výchozí texty, které čte Claude (pravidla, pokyny pro pult, popisy nástrojů, skills), texty v Abysse ani komentáře
v kódu nemají natvrdo jméno autora nebo jiné osobní údaje. Abyssa je veřejná: jméno člověka u počítače se bere z nastavení
(user_name() ← %LOCALAPPDATA%\\Gothelper\\jmeno.txt, v Abysse Jmeno()), jinde se píše „uživatel“ (rozhodnutí 9. 12. 2026).

Jména se tu natvrdo nepíšou (sama by je prozradila): bere je ze soukromého seznamu vzorů jako kontrola osobních údajů
tools/private_check.py (proměnná PRIVATE_PATTERNS / PRIVATE_PATTERNS_FILE / verejne-vzory.txt v profilu Abyssy, viz
docs/verejne-pojistky.md), k tomu jméno z jmeno.txt, je-li nastavené. Bez seznamu se hledání jmen přeskočí s upozorněním.

Hlídá se:
- žádný výchozí text v connect.py (konstanty, TOOLS, pult_prefix/pult_context, rozdělovač) neobsahuje vzor ze seznamu,
- zdrojové soubory konektoru, Abyssy, testů a nástrojů (connector/, windows/, tests/, tools/) včetně komentářů,
  skills a překladů taky ne – nález se vypíše jen jako soubor:řádek, bez textu (výpis z CI je veřejný),
- nastavené jméno se do textů pro Clauda opravdu dostane (pult_prefix, ROUTE_SYSTEM).
"""
import importlib.util
import json
import re
import sys
from pathlib import Path

here = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
spec.loader.exec_module(connect)

sys.path.insert(0, str(here / "tools"))
import private_check  # noqa: E402

# Vzory jmen: soukromý seznam (stejný jako pro private_check) + jméno z jmeno.txt (to se čte dřív, než ho test přepíše).
patterns, broken = connect.private_patterns(private_check.pattern_source(connect)[0])
if broken:
    raise SystemExit("CHYBA: seznam osobních vzorů má neplatný vzor na řádku " + ", ".join(map(str, broken)))
own = connect.user_name() if sys.platform == "win32" or Path("/mnt/c").exists() else "uživatel"
if own and own != "uživatel":
    patterns.append(re.compile(r"\b" + re.escape(own) + r"\b", re.IGNORECASE))
if not patterns:
    print("UPOZORNĚNÍ: seznam osobních vzorů není nastavený – jména se nehledají (docs/verejne-pojistky.md)")
failures = []


def has_name(text):
    return any(pattern.search(text) for pattern in patterns)


def check(ok, what):
    if not ok:
        failures.append(what)


# 1) Bez nastaveného jména: „uživatel“, a v žádném výchozím textu jméno není.
connect._user_name = ""
texts = {k: v for k, v in vars(connect).items() if k.isupper() and isinstance(v, str) and len(v) > 40}
texts["TOOLS"] = json.dumps(connect.TOOLS, ensure_ascii=False)
texts["pult_prefix()"] = connect.pult_prefix()
texts["pult_context()"] = connect.pult_context()
for key, text in texts.items():
    check(not has_name(text), "výchozí text " + key + " obsahuje jméno")
check(connect.pult_prefix() == "[uživatel z pultu Abyssy] ", "bez jmeno.txt má pult psát „uživatel“: " + connect.pult_prefix())

# 2) Nastavené jméno se v textech pro Clauda objeví.
connect._user_name = "Jana"
check(connect.pult_prefix() == "[Jana z pultu Abyssy] ", "pult_prefix nebere jméno z nastavení: " + connect.pult_prefix())
check("Jana" in connect.pult_context(), "pult_context nebere jméno z nastavení")
check("Jana" in connect.ROUTE_SYSTEM.replace("{name}", connect.user_name()), "ROUTE_SYSTEM nemá místo pro jméno")

# 3) Zdrojové soubory celé, i s komentáři: konektor, skills, Abyssa, překlady, testy, nástroje. Jen soubor:řádek.
SOURCES = ("*.py", "*.cs", "*.md", "*.txt", "*.conf", "*.cmd", "*.ps1", "*.json", "*.html")
scanned = 0
for folder in ("connector", "windows", "tests", "tools"):
    for path in sorted((here / folder).rglob("*")):
        if not path.is_file() or not any(path.match(glob) for glob in SOURCES) or "__pycache__" in path.parts:
            continue
        scanned += 1
        for number, line in enumerate(path.read_text(encoding="utf-8-sig", errors="ignore").splitlines(), 1):
            if has_name(line):
                failures.append("jméno v " + str(path.relative_to(here)) + ":" + str(number))

if failures:
    print("CHYBA:\n- " + "\n- ".join(failures))
    raise SystemExit(1)
print("OK: výchozí texty bez jména (" + str(len(texts)) + " textů z connect.py, " + str(scanned) + " souborů i s komentáři, "
      + str(len(patterns)) + " vzorů)")
