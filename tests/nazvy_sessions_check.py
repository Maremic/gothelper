"""Kontrola živých názvů a trvalého id session (connector/connect.py, „Živý název session“, quest:286), bez Abyssy a bez Clauda.
Spuštění: python3 tests/nazvy_sessions_check.py  → NAZVY-SESSIONS-OK. Běží v dočasné složce (vlastní HOME i most).

Proč (29. 12. 2026): Claude Code session pojmenuje jednou a název pak zastará. Haiku ho smí změnit, ale nikdy ne ten, který dal
člověk (/rename), ani jméno workera; a název v terminálu se nesmí zaměnit s názvem na svitku, jinak se nenajde záložka."""
import hashlib
import importlib.util
import json
import os
import subprocess
import sys
import tempfile
import uuid
from pathlib import Path

here = Path(__file__).resolve().parent.parent
script = here / "connector" / "connect.py"


def check(ok, what):
    if not ok:
        raise SystemExit("nazvy_sessions_check: " + what)


def key_of(session):
    return hashlib.sha256(session.encode()).hexdigest()[:32]


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work, tools = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt", tmp / "bin"
    for folder in (root, home, work, tools):
        folder.mkdir(parents=True)
    os.environ["HOME"] = str(home)
    os.environ.pop("CLAUDE_CONFIG_DIR", None)
    os.environ.pop("GOTHELPER_QUIET", None)
    os.environ["PATH"] = str(tools) + os.pathsep + os.environ["PATH"]
    spec = importlib.util.spec_from_file_location("connect", script)
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)
    env = dict(os.environ, GOTHELPER_BRIDGE_DIR=str(root))
    projects = home / ".claude" / "projects" / "-projekt"
    projects.mkdir(parents=True)
    # Místo Clauda skript: vypíše připravenou odpověď a schová si, na co byl tázán.
    fake = tools / "claude"
    fake.write_text("#!/bin/sh\nprintf '%s\\n' \"$@\" > '" + str(tmp / "dotaz") + "'\ncat '" + str(tmp / "odpoved") + "'\n", encoding="utf-8")
    fake.chmod(0o755)

    def write(session, *rows):
        with open(projects / (session + ".jsonl"), "a", encoding="utf-8") as out:
            for row in rows:
                out.write(json.dumps(row, ensure_ascii=False) + "\n")

    def new(title="Původní název"):
        session = str(uuid.uuid4())
        write(session, {"type": "ai-title", "aiTitle": title}, {"type": "user", "cwd": str(work), "message": {"content": "Oprav hledání autorů v katalogu"}})
        hook("UserPromptSubmit", session, prompt="Oprav hledání autorů v katalogu")
        return session

    def renamed(session, title):
        write(session, {"type": "custom-title", "customTitle": title})

    def hook(event, session, **extra):
        (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")
        data = {"session_id": session, "cwd": str(work), "transcript_path": str(projects / (session + ".jsonl")), "hook_event_name": event, **extra}
        out = subprocess.run([sys.executable, "-I", str(script), "hook", event], input=json.dumps(data), text=True, env=env, cwd=str(tmp),
                             check=True, capture_output=True).stdout
        return json.loads(out)["hookSpecificOutput"] if out.strip() else {}

    def terminal(session):
        return connect.session_lines(root / ("session-" + key_of(session) + ".txt"))[9]

    def answer(session, name):
        """Session odpoví a Haiku k tomu navrhne název."""
        hook("Stop", session, last_assistant_message="Hotovo, opraveno.")
        key = key_of(session)
        # Totéž, co write_brief se zapnutým Haiku, jen bez procesu na pozadí.
        real, connect.subprocess.Popen = connect.subprocess.Popen, lambda *a, **k: None
        (root.parent / "pult-haiku").write_text("haiku", encoding="utf-8")
        try:
            connect.write_brief(root, key, {"last_assistant_message": "Hotovo, opraveno."})
        finally:
            connect.subprocess.Popen = real
        (tmp / "odpoved").write_text("OTÁZKA: -\nSHRNUTÍ: Oprava je hotová.\nNÁZEV: " + name + "\n", encoding="utf-8")
        connect.humanize(root, key)
        (root.parent / "pult-haiku").unlink()   # jinak by hook Stop pustil Haiku na pozadí
        brief = (root / ("brief-" + key + ".txt")).read_text(encoding="utf-8")
        log = home / ".gothelper" / "brief-ai.log"
        check(not log.exists(), "Haiku selhal: " + (log.read_text(encoding="utf-8") if log.exists() else ""))
        check("NÁZEV" not in brief and "Oprava je hotová." in brief, "název se zapletl do shrnutí: " + brief)
        return (tmp / "dotaz").read_text(encoding="utf-8")

    def setting(mode, gap=0):
        (root.parent / "nazvy.txt").write_text("rezim = " + mode + "\nodstup = " + str(gap) + "\n", encoding="utf-8")

    # 1) /rename: Abyssa čte daný název, i když je za ním ještě automatický (vada do 29. 12. 2026)
    one = new()
    check(terminal(one) == "Původní název", "automatický název: " + terminal(one))
    renamed(one, "Můj název")
    write(one, {"type": "ai-title", "aiTitle": "Původní název"})
    hook("Stop", one, last_assistant_message="Hotovo.")
    check(terminal(one) == "Můj název", "ruční /rename Abyssa nevidí: " + terminal(one))

    # 2) ruční název se nemění a Haiku se na něj ani neptá
    setting("provadet")
    asked = answer(one, "Úplně jiný úkol")
    check("NÁZEV" not in asked and not (root / ("nazev-" + key_of(one) + ".txt")).exists(), "přepsal se ruční název")

    # 3) změna: svitek hned, terminál až s dalším zadáním, a jen jednou
    two = new()
    asked = answer(two, "„Import knih z Discogs“")
    check("Dosavadní název: Původní název" in asked and "- Oprav hledání autorů v katalogu" in asked, "Haiku nemá podklady: " + asked)
    # „pusť testy“ není nový úkol: bez téhle věty nechal Haiku nepoužitelný název stát ve více než půlce pokusů (29. 12. 2026)
    check("pojmenuj úkol, ke kterému patří" in asked, "Haiku neví, co s dílčím krokem: " + asked)
    check(connect.shown_name(root, key_of(two)) == "Import knih z Discogs", "svitek: " + connect.shown_name(root, key_of(two)))
    check(terminal(two) == "Původní název", "název v terminálu se změnil dřív, než ho má záložka")
    out = hook("UserPromptSubmit", two, prompt="Pokračuj")
    check(out.get("sessionTitle") == "Import knih z Discogs" and terminal(two) == "Import knih z Discogs", "hook název nevrátil: " + repr(out))
    renamed(two, "Import knih z Discogs")
    check("sessionTitle" not in hook("UserPromptSubmit", two, prompt="A dál"), "název se vrací pořád dokola")

    # 4) vlastní název Abyssa pozná jako svůj a smí ho změnit znovu; stejný název nic nedělá, odstup platí
    count = len(connect.names_log(root))
    answer(two, "import knih z discogs")
    answer(two, "Import knih z Discogs po dávkách")
    answer(two, "-")
    check(len(connect.names_log(root)) == count, "zapsala se změna na tentýž název")
    setting("provadet", 20)
    answer(two, "Ceny aukcí")
    check(connect.shown_name(root, key_of(two)) == "Import knih z Discogs", "neplatí odstup mezi změnami")
    setting("provadet")
    answer(two, "Ceny aukcí")
    check(connect.shown_name(root, key_of(two)) == "Ceny aukcí", "druhá změna neprošla")

    # 5) /rename mezi návrhem a dalším zadáním vyhraje
    renamed(two, "Nech to být")
    out = hook("UserPromptSubmit", two, prompt="Dál")
    check("sessionTitle" not in out and connect.shown_name(root, key_of(two)) == "Nech to být", "návrh přebil ruční název: " + repr(out))

    # 6) navrhnout = jen záznam, vypnuto = ani dotaz
    three = new("Třetí")
    setting("navrhnout")
    answer(three, "Něco nového")
    check(connect.shown_name(root, key_of(three)) == "Třetí" and connect.names_log(root)[-1][1] == "navrh", "režim navrhnout mění název")
    setting("vypnuto")
    check("NÁZEV" not in answer(three, "Něco nového"), "vypnuto se pořád ptá")
    setting("provadet")

    # 7) stejný název jako jiná otevřená session: do terminálu nejde (záložky by nešly rozeznat)
    four = new("Čtvrtá")
    answer(four, "Třetí")
    check("sessionTitle" not in hook("UserPromptSubmit", four, prompt="Dál") and terminal(four) == "Čtvrtá", "dvě záložky se stejným názvem")

    # 8) worker: jméno se nemění
    five = new("w-hledani")
    (root / "workers-koord.txt").write_text("\t".join(["w-hledani", "id", five, str(work), "1", "", "běží", "", ""]) + "\n", encoding="utf-8")
    check("NÁZEV" not in answer(five, "Jiné jméno"), "worker se přejmenoval")

    # 9) řetěz: mění se společný název, zdědí ho i další díl, terminál dostane číslo dílu
    six, seven = new("Řetěz začal"), new("Naváž na předávku")
    ident = connect.chain_of(root, key_of(six), create=True)[0]
    connect.join_chain(root, key_of(seven), ident, 2, after=key_of(six)[:8])
    check(connect.shown_name(root, key_of(seven)) == "Řetěz začal", "díl nemá společný název")
    (root / ("handed-" + key_of(six) + ".txt")).write_text("handed", encoding="utf-8")
    answer(seven, "Nový hlavní úkol")
    check([connect.shown_name(root, key_of(s)) for s in (six, seven)] == ["Nový hlavní úkol"] * 2, "název řetězu se nezměnil všem dílům")
    check(hook("UserPromptSubmit", seven, prompt="Dál").get("sessionTitle") == "Nový hlavní úkol · díl 2", "terminál dalšího dílu")
    renamed(seven, "Nový hlavní úkol · díl 2")
    eight = new("Další díl")
    connect.join_chain(root, key_of(eight), ident, 3, after=key_of(seven)[:8])
    check(connect.shown_name(root, key_of(eight)) == "Nový hlavní úkol", "další díl nezdědil živý název")
    renamed(eight, "Pojmenoval jsem řetěz")
    hook("Stop", eight, last_assistant_message="Hotovo.")
    check(connect.shown_name(root, key_of(seven)) == "Pojmenoval jsem řetěz", "/rename se nepropsal do názvu řetězu")

    # 10) trvalé id: v záznamu dílů, a session podle něj jde dohledat i po skončení, i podle staršího klíče ze záznamů
    rows = (connect.CHAINS / ident / "dily.tsv").read_text(encoding="utf-8").splitlines()
    check(rows[1].split("\t")[4:] == [key_of(six)[:8], "session:" + seven[:8]], "dily.tsv bez id: " + rows[1])
    for wanted in ("session:" + two[:8], two[:8], key_of(two)[:8]):
        text = connect.peer_read(root, {"session": wanted})
        check(two in text and "skončila" in text, "session nejde dohledat podle " + wanted)
    try:
        connect.peer_read(root, {"session": "session:00000000"})
        check(False, "neznámé id něco našlo")
    except ValueError:
        pass
    hook("SessionEnd", two)
    check(not (root / ("nazev-" + key_of(two) + ".txt")).exists(), "po konci session zůstal nazev-")
print("NAZVY-SESSIONS-OK")
