"""Kontrola pravidel pro Clauda a navazování (connector/connect.py: claude_rules, answer_status, keep_going, brief), bez Abyssy.
Spuštění: python3 tests/continue_check.py  → CONTINUE-OK. Běží v dočasné složce (vlastní HOME i most), nic jiného nemění.

Proč (rozhodnutí 8. 12. 2026): pravidla od uživatele má Abyssa Claudovi dávat a držet (pravidla-claude.md), poslední řádek odpovědi
„Stav: …“ říká pultu přesně, co Claude chce, a „Stav: navazuji“ nechá Clauda pokračovat samo – se stropem kol."""
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent
connect = here / "connector" / "connect.py"


def check(ok, what):
    if not ok:
        raise SystemExit("continue_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt"
    for folder in (root, home, work):
        folder.mkdir(parents=True)
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    env.pop("GOTHELPER_QUIET", None)
    env.pop("CLAUDE_CONFIG_DIR", None)

    def hook(event, answer=None, **extra):
        (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")
        data = {"session_id": "s1", "cwd": str(work), "transcript_path": str(tmp / "chybi.jsonl"), "hook_event_name": event}
        if answer is not None:
            data["last_assistant_message"] = answer
        data.update(extra)
        done = subprocess.run([sys.executable, "-I", str(connect), "hook", event], input=json.dumps(data), text=True,
                              env=env, cwd=str(tmp), check=True, capture_output=True)
        return done.stdout

    def brief():
        files = list(root.glob("brief-*.txt"))
        return files[0].read_text(encoding="utf-8").split("\n") if files else []

    # Zadání: pravidla se založí výchozím textem a část „Ke každému zadání“ dorazí Claudovi.
    out = hook("UserPromptSubmit", prompt="Udělej to")
    rules = root.parent / "pravidla-claude.md"
    check(rules.exists(), "pravidla-claude.md se nezaložil")
    check("Stav: hotovo" in out, "připomínka konce odpovědi nedorazila: " + out[:200])
    # SessionStart: celá pravidla.
    out = subprocess.run([sys.executable, "-I", str(connect), "hook", "SessionStart"], input=json.dumps({"session_id": "s1"}), text=True,
                         env=env, cwd=str(tmp), capture_output=True).stdout
    check("Navázání v nové session" in out, "SessionStart bez pravidel: " + out[:200])
    # Uživatelova úprava pravidel platí (soubor se nepřepíše výchozím).
    rules.write_text("# můj\n## Ke každému zadání\nVždy česky.\n", encoding="utf-8")
    out = hook("UserPromptSubmit", prompt="Další")
    check("Vždy česky." in out and "Stav: hotovo" not in out, "upravená pravidla neplatí: " + out[:200])

    # Otázka → pult „question“ s textem za pomlčkou; hotovo prosbu zruší.
    hook("Stop", answer="Udělal jsem A.\n\nStav: čekám na tebe – mám pushnout?")
    check(brief()[:2] == ["question", "mám pushnout?"], "otázka ze Stav: " + repr(brief()[:2]))
    check(list((home / ".gothelper" / "asked").glob("*.txt")), "otázka se nezapamatovala")
    out = hook("UserPromptSubmit", prompt="ano")
    check("mám pushnout?" in out, "připomínka čekající prosby nedorazila: " + out[:200])
    check(not list((home / ".gothelper" / "asked").glob("*.txt")), "odpověď uživatele nezrušila dřívější prosbu")
    # Další, podobná otázka po uživatelově odpovědi je nová, ne „pořád táž prosba“ (8. 12. 2026).
    hook("Stop", answer="Pushnuto.\n\nStav: čekám na tebe – mám pushnout i druhou větev?")
    check(brief()[0] == "question", "nová otázka po odpovědi vyšla jako opakování: " + repr(brief()[:1]))
    hook("UserPromptSubmit", prompt="ano")
    hook("Stop", answer="Pushnuto.\n\n**Stav:** hotovo")
    check(brief()[0] == "done", "hotovo: " + repr(brief()[:1]))
    check(not list((home / ".gothelper" / "asked").glob("*.txt")), "hotovo nezrušilo dřívější prosbu")
    check("Stav" not in "\n".join(brief()[2:]), "řádek Stav zůstal ve shrnutí")

    # Navazuji: Stop vrátí block (Claude pokračuje), po stropu (výchozí 5) už ne; nová zpráva počítá znovu.
    for round_ in range(1, 6):
        out = hook("Stop", answer="Krok " + str(round_) + "\nStav: navazuji – další krok")
        check('"decision": "block"' in out and str(round_) + "/5" in out, "kolo " + str(round_) + " nepokračuje: " + out[:200])
    out = hook("Stop", answer="Krok 6\nStav: navazuji – další krok")
    check("block" not in out, "strop kol nezastavil")
    check(brief()[0] == "continue", "pult má ukázat pokračuje sám: " + repr(brief()[:1]))
    hook("UserPromptSubmit", prompt="dál")
    check("1/5" in hook("Stop", answer="x\nStav: navazuji – y"), "nová zpráva nezačala počítat kola znovu")
    # Čekám na agenty (rozhodnutí 9. 12. 2026): žádné pobízení prázdnými koly, pult „čeká na agenty“, ne otázka ani Hotovo.
    for card in root.glob("done-*.txt"):
        card.unlink()
    hook("UserPromptSubmit", prompt="pusť agenty")
    out = hook("Stop", answer="Pustil jsem dva agenty.\nStav: čekám na agenty – testy a revize")
    check("block" not in out, "čekání na agenty pobízí kolem: " + out[:200])
    check(brief()[:2] == ["agents", ""] and "testy a revize" in "\n".join(brief()[2:]), "pult: " + repr(brief()))
    check(not list(root.glob("done-*.txt")), "čekání na agenty vyrobilo kartu Hotovo")
    check(not list((home / ".gothelper" / "asked").glob("*.txt")), "čekání na agenty se zapamatovalo jako prosba")
    hook("Stop", answer="Agenti doběhli.\nStav: hotovo")
    check(list(root.glob("done-*.txt")), "hotovo po agentech nemá kartu Hotovo")
    # Vypnuto v navazovani.txt.
    settings = root.parent / "navazovani.txt"
    settings.write_text(settings.read_text(encoding="utf-8").replace("pokracovat = provadet", "pokracovat = vypnuto"), encoding="utf-8")
    check("block" not in hook("Stop", answer="x\nStav: navazuji – y"), "vypnuté pokračování pustilo dál")
    log = (root.parent / "navazovani.log").read_text(encoding="utf-8")
    check(log.count("\tpokracuje\t") == 6 and "\tstop\t" in log, "záznam navazování: " + log[-300:])
    # Práh kontextu (kontext_prah, rozhodnutí 9. 12.: předávat mnohem dřív než na 70 %): výchozí 20 % (s řetězem kontextu), nastavitelný.
    import hashlib
    context = root / ("context-" + hashlib.sha256(b"s1").hexdigest()[:32] + ".txt")
    context.write_text("40\n", encoding="utf-8")
    check("práh 20 %" in hook("UserPromptSubmit", prompt="a"), "nad výchozím prahem chybí připomínka navázání")
    context.write_text("15\n", encoding="utf-8")
    check("Kontext session" not in hook("UserPromptSubmit", prompt="a"), "pod prahem připomínka nemá být")
    check("kontext_prah = 20" in settings.read_text(encoding="utf-8"), "výchozí navazovani.txt nemá kontext_prah")
    settings.write_text(settings.read_text(encoding="utf-8").replace("kontext_prah = 20", "kontext_prah = 25"), encoding="utf-8")
    context.write_text("30\n", encoding="utf-8")
    check("práh 25 %" in hook("UserPromptSubmit", prompt="a"), "vlastní práh z navazovani.txt neplatí")

    # Samo předání (28. 12. 2026): session nad prahem, která čeká na uživatele, napíše předávku sama; ptát se má jen přerostlá.
    def auto(percent, answer="A.\nStav: čekám na tebe – mám pushnout?", fresh=True):
        if fresh:
            hook("UserPromptSubmit", prompt="a")
        context.write_text(str(percent) + "\n", encoding="utf-8")
        return "práci předej hned" in hook("Stop", answer=answer)
    check(not auto(30), "bez nova_session = provadet se nepředává samo")
    settings.write_text(settings.read_text(encoding="utf-8").replace("nova_session = navrhnout", "nova_session = provadet"), encoding="utf-8")
    check(auto(30), "čekající session nad prahem se nepředala sama")
    check(not auto(30, fresh=False), "výzva k předání se opakuje v kruhu")
    check(brief()[:2] == ["question", "mám pushnout?"], "bez předávky musí otázka zůstat v pultu: " + repr(brief()[:2]))
    check(auto(44) and not auto(45), "hranice prahu + 20 bodů neplatí")
    check(not auto(24), "pod prahem se nepředává")
    check(not auto(30, "A.\nStav: hotovo") and not auto(30, "A.\nStav: čekám na agenty – testy"), "předala se hotová session nebo čekající na agenty")
    ident = hashlib.sha256(b"s1").hexdigest()[:32]
    for busy in ("handoff-" + ident, "predat-" + ident, "child-" + ident + "-x"):
        (root / (busy + ".txt")).write_text("writing", encoding="utf-8")
        check(not auto(30), "předání běží jinudy nebo pracuje pomocník: " + busy[:8])
        (root / (busy + ".txt")).unlink(missing_ok=True)
    settings.write_text(settings.read_text(encoding="utf-8").replace("predat_samo = provadet", "predat_samo = vypnuto"), encoding="utf-8")
    check(not auto(30), "vypínač predat_samo neplatí")
    check("\tpredat-samo\t" in (root.parent / "navazovani.log").read_text(encoding="utf-8"), "samo předání není v záznamu")

print("CONTINUE-OK")
