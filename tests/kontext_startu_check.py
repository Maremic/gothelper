"""Kontrola, že se kontext na začátku session (hook SessionStart) neusekne uprostřed, bez Abyssy.
Spuštění: python3 tests/kontext_startu_check.py  → KONTEXT-STARTU-OK. Běží v dočasné složce (vlastní HOME i most).

Proč (30. 12. 2026, quest:310): pravidla uživatele přerostla 5 000 znaků a Abyssa zbytek tiše zahodila – Claude nedostal návod
k oknům, která nevidí. Stejně tiše mizely nejnovější questy a věta o /clear na konci."""
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

script = Path(__file__).resolve().parent.parent / "connector" / "connect.py"
HOOK_CAP = 10000   # delší výstup hooku Claude Code odloží do souboru a Claudovi ukáže jen náhled


def check(ok, what):
    if not ok:
        raise SystemExit("kontext_startu_check: " + what)


def section(name, size, end):
    lines = ["## " + name] + ["- pravidlo " + "x" * 80 for _ in range(size // 92)] + ["- " + end]
    return "\n".join(lines) + "\n\n"


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt"
    for folder in (root, home, work, root.parent / "profil"):
        folder.mkdir(parents=True)
    (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    env.pop("GOTHELPER_QUIET", None)
    env.pop("CLAUDE_CONFIG_DIR", None)
    rules = root.parent / "pravidla-claude.md"
    (root.parent / "profil" / "prostredi.md").write_text("## Shrnutí pro Clauda\n" + "- profil\n" * 130 + "- KONEC-PROFILU\n", encoding="utf-8")

    def start(source="startup"):
        given = json.dumps({"session_id": "s1", "cwd": str(work), "source": source})
        done = subprocess.run([sys.executable, "-I", str(script), "hook", "SessionStart"], input=given, text=True,
                              env=env, cwd=str(tmp), check=True, capture_output=True)
        text = json.loads(done.stdout)["hookSpecificOutput"]["additionalContext"]
        check(len(text) < HOOK_CAP, "kontext přes strop Claude Code: " + str(len(text)))
        return text

    sys.path.insert(0, str(script.parent))
    import connect
    for number in range(1, 13):
        connect.add_quest(root, "úkol číslo " + str(number) + " " + "y" * 230)

    # 1. Skutečná velikost pravidel z 30. 12. 2026 (5,8 tis. znaků): dojdou celá a zbude i na profil a nejnovější quest.
    each = "## Ke každému zadání\nJEN-SE-ZPRAVOU\n"
    rules.write_text(section("První", 2700, "KONEC-PRVNÍ") + section("Okno, které nevidíš", 2700, "KONEC-OKNA") + each, encoding="utf-8")
    text = start()
    check("KONEC-PRVNÍ" in text and "KONEC-OKNA" in text, "pravidla se usekla")
    check("JEN-SE-ZPRAVOU" not in text, "část ke každému zadání zbytečně zabírá místo i na začátku")
    check("KONEC-PROFILU" in text, "profil se nevešel")
    check("úkol číslo 12 " in text, "nejnovější quest se nevešel")
    check("mcp__gothelper__quests" in text, "chybí, kde najít questy, které se nevešly")

    # Když Abyssa neběží, se zprávou nic nechodí: ta část musí dojít aspoň na začátku.
    (root / "status.txt").unlink()
    check("JEN-SE-ZPRAVOU" in start(), "bez běžící Abyssy se část ke každému zadání ztratila")
    (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")

    # 2. Příliš dlouhá pravidla: vynechá se celá sekce, Claude dostane její název a cestu k souboru.
    rules.write_text(section("První", 3000, "KONEC-PRVNÍ") + section("Obří", 6000, "KONEC-OBŘÍ") + section("Malá", 300, "KONEC-MALÉ"),
                     encoding="utf-8")
    text = start()
    check("KONEC-PRVNÍ" in text and "KONEC-MALÉ" in text, "vešly by se obě krátké sekce")
    check("KONEC-OBŘÍ" not in text and "„Obří“" in text and str(rules) in text, "vynechaná sekce není ohlášená: " + text[:300])

    # 3. Text bez nadpisů: usekne se na konci řádku a ohlásí se to.
    rules.write_text("\n".join("- věta " + str(n) + " " + "z" * 60 + " KONEC" for n in range(200)), encoding="utf-8")
    text = start()
    check("- věta 0 " in text and str(rules) in text, "useknutý text bez nadpisů není ohlášený")
    check(all(line.endswith("KONEC") for line in text.split("\n") if line.startswith("- věta ")), "useknuto uprostřed řádku")

    # 4. Po /clear dojde i věta, že předchozí konverzace se záměrně nepřenesla.
    check("začala po /clear" in start("clear"), "věta o /clear se nevešla")

print("KONTEXT-STARTU-OK")
