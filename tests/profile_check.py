"""Kontrola osobního profilu (connector/connect.py: mcp__gothelper__profile, profile_context), bez Abyssy.
Spuštění: python3 tests/profile_check.py  → PROFILE-OK. Běží v dočasné složce, nic jiného nemění.

Proč (9. 12. 2026): profil (prostředí a konektory) je jediné místo, kde je něco osobního – musí ležet mimo kostru
(Gothelper\\profil), nesmí do něj projít heslo, každý zápis jde vrátit (zálohy) a výtah pro session musí sedět
s tvarem, který zapisuje průvodce /gothelper-nastaveni (sekce „## Shrnutí pro Clauda“, řádky „- stav:“)."""
import contextlib
import importlib.util
import io
import json
import re
import sys
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
sys.path.insert(0, str(here / "tools"))
import private_check  # noqa: E402  (soukromý seznam vzorů, stejný jako pro kontrolu osobních údajů)
sys.argv = ["connect.py"]
spec.loader.exec_module(connect)


def call(root, args):
    reply = connect.dispatch({"id": 1, "method": "tools/call", "params": {"name": "profile", "arguments": args}}, root)
    return reply["content"][0]["text"]


assert any(tool["name"] == "profile" for tool in connect.TOOLS)
assert (here / "connector" / "konektory-katalog.md").exists(), "katalog chybí v kostře"
skill = (here / "connector" / "skills" / "gothelper-nastaveni" / "SKILL.md").read_text(encoding="utf-8")
assert skill.startswith("---\nname: gothelper-nastaveni\n"), "hlavička skillu"
assert "## Shrnutí pro Clauda" in skill and "- stav:" in skill, "šablony ve skillu musí sedět s profile_context"

with tempfile.TemporaryDirectory() as tmp:
    root = Path(tmp) / "Gothelper" / "most"
    root.mkdir(parents=True)

    # Bez profilu: session dostane jen nabídku průvodce, čtení řekne, že soubor zatím není.
    assert "/gothelper-nastaveni" in connect.profile_context(root)
    assert "Zatím neexistuje" in call(root, {"file": "prostredi"})
    assert "Katalog konektorů" in call(root, {"file": "katalog"})

    env = ("# Moje prostředí\n\n## Shrnutí pro Clauda\n- grafička, hlavně texty a obrázky\n- Claude Code ve WSL\n\n"
           "## Počítač\n- systém: Windows 11\n")
    assert "Uloženo" in call(root, {"file": "prostredi", "text": env})
    conn = ("# Moje konektory\n\n## Gmail\n- stav: zapojeno\n- ověřeno: 2026-12-09\n\n## Slack\n- stav: nechci\n\n"
            "## Firemní sklad\n- stav: rozbité – chybí přístup\n")
    call(root, {"file": "konektory", "text": conn})
    assert (root.parent / "profil" / "konektory.md").exists(), "profil patří do Gothelper\\profil"

    context = connect.profile_context(root)
    assert "grafička" in context and "Počítač" not in context and "Windows 11" not in context, context
    assert "zapojeno: Gmail" in context and "nechci: Slack" in context and "rozbité: Firemní sklad" in context, context

    # Druhý zápis zálohuje první; katalog je jen ke čtení; heslo neprojde.
    call(root, {"file": "prostredi", "text": env + "\n## Jak pracuji\n- stručně\n"})
    assert len(list((root.parent / "profil" / "zalohy").glob("prostredi-*.md"))) == 1
    for bad in ({"file": "katalog", "text": "x"}, {"file": "konektory", "text": conn + "- token: ghp_" + "a" * 30 + "\n"},
                {"file": "jinam", "text": "x"}, {"file": "prostredi", "text": "  "}):
        try:
            call(root, bad)
        except ValueError:
            continue
        raise AssertionError("prošlo, nemělo: " + str(bad)[:60])

    # Pravidla zůstávají na svém místě a chybějící se založí výchozí šablonou.
    assert str(root.parent / "pravidla-claude.md") in call(root, {"file": "pravidla"})
    assert (root.parent / "pravidla-claude.md").exists()

    # Postup (workflow, 9. 12. 2026): kostra má obecné jádro, osobní věci (vlastní soubor s předávkou, úkolníček, příkazy
    # vlastního serveru…) jsou jen v souborech uživatele – predavka.txt, vzdy-se-ptat.txt, toolbox.md – a průvodce je čte a mění přes mcp__gothelper__profile.
    def wrote(path):
        return connect.milestone_of({"tool_name": "Write", "tool_input": {"file_path": path}}, connect.handoff_settings(root)[1])
    assert wrote("/home/x/.claude/projects/p/memory/postup.md") and wrote("/home/x/.gothelper/retezy/ab12/kontext.md")
    assert wrote("/repo/CLAUDE.md") and not wrote("/repo/ZACNI-TU-2026-12-09.md") and not wrote("/repo/src/app.py")
    # Osobní jména a názvy se tu natvrdo nepíšou (prozradily by je): bere je soukromý seznam vzorů jako tools/private_check.py
    # (docs/verejne-pojistky.md); bez seznamu se hlídá jen obecné jádro bez příkladu.
    personal, _ = connect.private_patterns(private_check.pattern_source(connect)[0])
    for core in (connect.CONTEXT_PATHS, connect.ASK_DEFAULT, connect.HANDOFF_PLACES, connect.PREDAVKA_DEFAULT.split("kontext = ZACNI")[0]):
        assert not re.search(r"ZACNI-TU|úkolníč", core) and not any(p.search(core) for p in personal), core[:80]
    toolbox = (here / "windows" / "Toolbox.cs").read_text(encoding="utf-8")
    assert not re.search(r"\bprodu\b", toolbox) and not any(p.search(toolbox) for p in personal), "příklady Toolboxu mají být obecné"

    # Chybějící predavka.txt založí čtení komentovanou šablonou (výchozí chování se nemění).
    assert "kde = paměť, předávka" in call(root, {"file": "predavka"})
    assert connect.handoff_places(root) == "paměť, předávka" and connect.handoff_settings(root)[0] == "pripomenout"
    mine = ("režim = připomenout\nkontext = ZACNI-TU\nkontext = /predani-|napady\n"
            "kde = paměť, ZACNI-TU, předávka, úkolníček\núkoly do = úkolníčku\n")
    assert "zalohy" in call(root, {"file": "predavka", "text": mine})
    assert len(list((root.parent / "profil" / "zalohy").glob("predavka-*.txt"))) == 1, "záloha má příponu originálu"
    assert wrote("/repo/ZACNI-TU-2026-12-09.md") and wrote("/repo/napady.md")
    assert connect.handoff_places(root) == "paměť, ZACNI-TU, předávka, úkolníček"
    assert connect.handoff_file(root)["ukoly do"] == ["úkolníčku"]
    # Připomínka Claudovi nese slova z postupu.
    connect.MILESTONE_DIR = root.parent / "predavka-stav"
    connect.MILESTONE_DIR.mkdir()
    (connect.MILESTONE_DIR / "k1.json").write_text(json.dumps({"pending": ["commit: x"]}), encoding="utf-8")
    out = io.StringIO()
    with contextlib.redirect_stdout(out):
        assert connect.handoff_reminder(root, "k1", {})
    assert "(paměť, ZACNI-TU, předávka, úkolníček)" in out.getvalue() and not any(p.search(out.getvalue()) for p in personal), out.getvalue()
    # Abyssa (C#) čte stejné klíče ze stejného souboru.
    day = (here / "windows" / "DayOverview.cs").read_text(encoding="utf-8")
    assert '"predavka.txt"' in day and 'HandoffSetting("kde"' in day and '"úkoly do"' in day

    # Vlastní nebezpečné příkazy: soubor vzdy-se-ptat.txt se založí obecným seznamem, vlastní řádek platí hned.
    assert "rm -rf" in call(root, {"file": "vzdy-se-ptat"})
    asks = (root.parent / "vzdy-se-ptat.txt").read_text(encoding="utf-8")
    call(root, {"file": "vzdy-se-ptat", "text": asks + "cache přes webctl = \\bwebctl\\b[^\\n]*\\bcache:clear\\b\n"})
    assert connect.ask_guard(root, {"tool_name": "Bash", "tool_input": {"command": "webctl artisan cache:clear"}})
    assert "Toolboxu" in call(root, {"file": "toolbox"})
print("PROFILE-OK")
