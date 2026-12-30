"""Kontrola hlídače nového modelu (connector/hlidac_modelu.py) s falešným webem: bez sítě a bez tokenů.
Spuštění: python3 tests/hlidac_modelu_check.py → HLIDAC-MODELU-OK. Nic mimo dočasnou složku nemění."""
import importlib.util
import sys
import tempfile
import time
from pathlib import Path
from unittest.mock import patch

here = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
sys.modules["connect"] = connect
spec.loader.exec_module(connect)
rano = connect.rano_module()
import hlidac_modelu as watch  # noqa: E402 – složku konektoru přidá do cesty až rano_module()


def check(ok, what):
    if not ok:
        raise SystemExit("hlidac_modelu_check: " + what)


BASE = "https://platform.claude.com/docs/en/prompting-claude-"
NOTES = "https://code.claude.com/docs/en/memory.md"
default = rano.parse_settings(rano.SETTINGS)
options = dict(default, den_modelu="pondeli", sledovat=[NOTES])


def index(*names):
    return "# Seznam\n- [Prompting best practices](https://platform.claude.com/docs/en/best.md)\n" + "".join(
        "- [Prompting Claude " + name + "](" + BASE + name.lower().replace(" ", "-").replace(".", "-") + ".md)\n" for name in names)


def page(*more):
    return "---\ntitle: x\n---\n# Návod\n\n" + " ".join("slovo%d" % i for i in range(150)) + "\n\n" + "\n\n".join(more)


# Nastavení: vypnuto; starší soubor bez řádku „sledovat“ dostane výchozí stránky, vlastní řádky je nahradí.
check(default["den_modelu"] == "nikdy" and len(default["sledovat"]) == 3 and "sledovat" not in rano.parse_settings("rezim = navrhnout"), "výchozí nastavení")
check(rano.parse_settings("sledovat = https://a.example/x.md\nsledovat = file:///etc/passwd")["sledovat"] == ["https://a.example/x.md"], "vlastní stránky")

# Kdy běžet (28. 12. 2026 je pondělí): jednou týdně, po nepovedeném stažení znovu další ráno.
monday = time.mktime((2026, 12, 28, 8, 0, 0, 0, 0, -1))
ran, broken = {"druh": "modely", "cas": monday, "doporuceni": []}, {"druh": "chyba_modelu", "cas": monday}
check(not watch.due(rano, default, monday, []) and watch.due(rano, options, monday, []), "den hlídače")
check(not watch.due(rano, options, monday + 86400, [ran]) and watch.due(rano, options, monday + 5 * 86400, [broken] * 5), "opakování")

# Nejnovější z každé řady: 5.10 je víc než 5.9.
check(watch.newest(["Claude Opus 5.9", "Claude Opus 5.10", "Claude Opus 5", "Claude Haiku 5.5"]) == ["Claude Haiku 5.5", "Claude Opus 5.10"], "nejnovější")
check(watch.moved("a b c", "c a b") == 0 and watch.moved("a b", "a c") == 2, "počet slov")

with tempfile.TemporaryDirectory() as tmp, patch.object(Path, "home", return_value=Path(tmp)):
    root = Path(tmp) / "data" / "most"
    root.mkdir(parents=True)
    web = {watch.INDEX: index("Opus 5.5", "Opus 5.6", "Haiku 5.5"), BASE + "opus-5-6.md": page(), BASE + "haiku-5-5.md": page(), NOTES: page()}
    asked = []

    def fetch(address):
        asked.append(address)
        if address not in web:
            raise OSError("404")
        return web[address]

    def run(when):
        return watch.check(connect, rano, options, monday + when * 86400, fetch)

    # První běh jen zapamatuje stav; starý Opus 5.5 se nestahuje.
    row = run(0)
    check(row["prvni"] and not row["doporuceni"] and not row["nestazeno"] and BASE + "opus-5-5.md" not in asked, "první běh " + str(row))
    check(not run(1)["doporuceni"], "beze změny")

    # Změna jen v hlavičce nebo v adrese odkazu kartu nedělá.
    web[NOTES] = page().replace("title: x", "title: y " * 90)
    check(not run(2)["doporuceni"], "hlavička")

    # Drobné úpravy se sčítají: 40 slov ještě ne, dalších 40 už ano.
    small = " ".join("nove%d" % i for i in range(40))
    web[NOTES] = page(small)
    check(not run(3)["doporuceni"], "drobná úprava")
    web[NOTES] = page(small, " ".join("dalsi%d" % i for i in range(40)))
    cards = run(4)["doporuceni"]
    check(len(cards) == 1 and "memory" in cards[0]["nazev"] and "memory 80" in cards[0]["prinos"] and cards[0]["odkaz"] == NOTES[:-3], "sečtená změna " + str(cards))
    diff = (rano.home() / ("modely-" + cards[0]["id"] + ".diff")).read_text(encoding="utf-8")
    check("+" + small in diff and "dalsi39" in diff, "rozdíl k přečtení")

    # Dokud karta čeká, další změna ji nezdvojí; po „Ne“ se ohlásí.
    web[NOTES] = page()
    check(not run(5)["doporuceni"], "nerozhodnutá karta se nezdvojí")
    rano.choose(connect, root, cards[0]["id"], "ne")
    check(len(run(6)["doporuceni"]) == 1, "změna po rozhodnutí")

    # Nový model: karta i při čekající změně, okno ji přečte a Zkusit založí quest s odkazem. Podruhé už nová není.
    web[watch.INDEX] = index("Opus 5.5", "Opus 5.6", "Haiku 5.5", "Opus 5.7")
    web[BASE + "opus-5-7.md"] = page()
    cards = run(7)["doporuceni"]
    check([c["nazev"] for c in cards] == ["Vyšel Claude Opus 5.7, zkalibrovat?"] and cards[0]["odkaz"] == BASE + "opus-5-7", "nový model " + str(cards))
    rano.publish(connect, root)
    lines = [line.split("\t") for line in (root.parent / "prehled" / "novinky.tsv").read_text(encoding="utf-8").splitlines()]
    check(len(lines) == 2 and all(len(line) == 5 and all(line) for line in lines), "soubor pro okno " + str(lines))
    rano.choose(connect, root, cards[0]["id"], "zkusit")
    quests = [text for done, _, text, _ in connect.quests(root) if not done]
    check(len(quests) == 1 and quests[0].startswith("Zkalibrovat pravidla: Vyšel Claude Opus 5.7") and BASE + "opus-5-7" in quests[0] and "mereni_pravidel" in quests[0], "quest " + str(quests))
    check(not run(8)["nove"], "model se nehlásí dvakrát")

    # Nevím není beze změny: nestažená nebo prázdná stránka se přizná a paměť zůstane.
    del web[NOTES]
    web[BASE + "haiku-5-5.md"] = "<!DOCTYPE html>" + " chyba" * 200
    before = watch.load(rano)
    check(run(9)["nestazeno"] == [NOTES, BASE + "haiku-5-5.md"] and watch.load(rano) == before, "nestažené stránky")
    web[watch.INDEX] = "Údržba"
    with patch.object(rano, "download", fetch):
        said = watch.morning_note(connect, rano, options, True, False, monday + 14 * 86400)
        check(said.startswith("MODELY: Seznam stránek") and watch.load(rano) == before, "nečitelný seznam " + said)
        check(watch.morning_note(connect, rano, default, True, False, monday) == "", "vypnuto mlčí")

print("HLIDAC-MODELU-OK")
