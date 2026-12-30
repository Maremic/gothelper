"""Kontrola řetězu session (connector/connect.py: chain_of, join_chain, chain_adopt, continue_new, continuation_prompt,
chain_cleanup), bez Abyssy. Spuštění: python3 tests/retez_check.py  → RETEZ-OK. Běží v dočasné složce (vlastní HOME i most).

Proč (rozhodnutí 9. 12. 2026): navazovat v nové session už od 20 % kontextu jen tehdy, když řetěz session (předchůdce → nástupce
→ …) nepřijde o kontext. Ten drží složka řetězu ~/.gothelper/retezy/<id>/ (kontext.md, předávky, pracovní soubory);
nástupce ji pozná podle značky v prvním promptu a staré složky se samy uklidí."""
import hashlib
import importlib.util
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent
script = here / "connector" / "connect.py"


def check(ok, what):
    if not ok:
        raise SystemExit("retez_check: " + what)


def key_of(session):
    return hashlib.sha256(session.encode()).hexdigest()[:32]


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt"
    for folder in (root, home, work):
        folder.mkdir(parents=True)
    # Konektor si cesty (~/.gothelper/…) bere z HOME při načtení, proto HOME před importem.
    os.environ["HOME"] = str(home)
    spec = importlib.util.spec_from_file_location("connect", script)
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)
    chains = home / ".gothelper" / "retezy"
    check(connect.CHAINS == chains, "složka řetězů mimo HOME: " + str(connect.CHAINS))
    (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")
    # Začátek session (SessionStart) pouští na pozadí kontrolu doctor-auto. Ta zapisuje do HOME ještě ve chvíli, kdy test končí
    # a maže svou složku: „Directory not empty: home“ (quest:84). Vypnout ji stejně, jako to může udělat uživatel.
    (root.parent / "doctor-off").touch()
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    env.pop("GOTHELPER_QUIET", None)
    env.pop("CLAUDE_CONFIG_DIR", None)

    def session_file(session, title):
        lines = ["idle", "", "projekt", "zadání", str(int(time.time())), str(work), session, "Ubuntu", "", title, "", ""]
        (root / ("session-" + key_of(session) + ".txt")).write_text("\n".join(lines), encoding="utf-8")

    def hook(event, session, **extra):
        os.utime(root / "status.txt")   # Abyssa „běží“: po 12 s bez změny souboru by ji hook bral jako vypnutou (quest:307)
        data = {"session_id": session, "cwd": str(work), "transcript_path": str(tmp / "chybi.jsonl"), "hook_event_name": event}
        data.update(extra)
        return subprocess.run([sys.executable, "-I", str(script), "hook", event], input=json.dumps(data), text=True,
                              env=env, cwd=str(tmp), check=True, capture_output=True).stdout

    def chain_lines(session):
        path = root / ("retez-" + key_of(session) + ".txt")
        return path.read_text(encoding="utf-8").splitlines() if path.exists() else []

    # 1. díl: mcp__gothelper__continue založí řetěz, předávka jde do jeho složky jako predavka-1.md.
    session_file("s1", "Řetěz kontextu – zkouška")
    connect.own_session_key = lambda: key_of("s1")
    text, failed = connect.continue_new(root, {"handoff": "Cíl: zkouška řetězu. Hotovo: nic. Zbývá: všechno, v pořadí.", "why": "test"},
                                        {"online": True})
    check(not failed, "mcp__gothelper__continue selhal: " + text)
    first = chain_lines("s1")
    check(len(first) == 5 and first[1] == "1", "1. díl nemá řetěz: " + repr(first))
    ident, folder = first[0], Path(first[2])
    check(ident.endswith("-retez-kontextu-zkouska-" + key_of("s1")[:6]), "čitelné id řetězu: " + ident)
    check(folder == chains / ident and (folder / "kontext.md").exists(), "složka řetězu / kontext.md chybí: " + str(folder))
    check((folder / "predavka-1.md").read_text(encoding="utf-8").startswith("Cíl: zkouška"), "předávka není v řetězu")
    check(str(folder / "kontext.md") in text, "mcp__gothelper__continue neřekl, kde je kontext.md: " + text)
    check((root / ("handoff-" + key_of("s1") + ".txt")).read_text(encoding="utf-8").split("\n")[1] == str(folder / "predavka-1.md"),
          "značka předávky neukazuje do řetězu")

    # První prompt nástupce: předávka + text řetězu + značka (díl 2).
    prompt = connect.continuation_prompt(root, key_of("s1"))
    check(str(folder / "predavka-1.md") in prompt, "prompt nemá předávku: " + prompt)
    check("2. díl" in prompt and str(folder) + "/kontext.md" in prompt, "prompt nemá text řetězu: " + prompt)
    check(prompt.rstrip().endswith("[Abyssa · řetěz " + ident + " · díl 2 · po " + key_of("s1")[:8] + "]"), "prompt nemá značku řetězu: " + prompt[-120:])

    # 2. díl: hook UserPromptSubmit nové session pozná značku a zapíše ji do řetězu.
    session_file("s2", "Řetěz kontextu – zkouška")
    hook("UserPromptSubmit", "s2", prompt=prompt)
    check(chain_lines("s2")[:2] == [ident, "2"], "nástupce nezdědil řetěz: " + repr(chain_lines("s2")))
    rows = (folder / "dily.tsv").read_text(encoding="utf-8").splitlines()
    check([r.split("\t")[0] for r in rows] == ["1", "2"], "dily.tsv: " + repr(rows))
    check("\tretez\t" in (root.parent / "navazovani.log").read_text(encoding="utf-8"), "přihlášení do řetězu chybí v logu")
    # Značka citovaná později řetěz nezmění; značka neexistujícího řetězu se nepřijme.
    hook("UserPromptSubmit", "s2", prompt="viz [Abyssa · řetěz jiny-retez-abc · díl 7]")
    check(chain_lines("s2")[:2] == [ident, "2"], "pozdější značka přepsala řetěz")
    hook("UserPromptSubmit", "s3", prompt="[Abyssa · řetěz neexistuje-123 · díl 2]")
    check(not chain_lines("s3"), "přijat řetěz bez složky")
    # Po kompaktaci (SessionStart) se session dozví, že je v řetězu.
    out = subprocess.run([sys.executable, "-I", str(script), "hook", "SessionStart"], input=json.dumps({"session_id": "s2"}),
                         text=True, env=env, cwd=str(tmp), capture_output=True).stdout
    check("2. díl řetězu " + ident in out, "SessionStart nepřipomněl řetěz: " + out[-300:])

    # 2. díl navazuje dál: předávka predavka-2.md, nástupce je 3. díl téhož řetězu.
    connect.own_session_key = lambda: key_of("s2")
    connect.continue_new(root, {"handoff": "Krátká předávka, detail je v kontext.md řetězu (cíl, hotovo, zbývá)."}, {"online": True})
    check((folder / "predavka-2.md").exists(), "druhá předávka chybí")
    prompt = connect.continuation_prompt(root, key_of("s2"))
    check("[Abyssa · řetěz " + ident + " · díl 3 · po " in prompt and "3. díl" in prompt, "třetí díl: " + prompt[-200:])

    # Zápis do složky řetězu = zápis kontextu pro hlídač předávky (Write i příkazem).
    _, context = connect.handoff_settings(root)
    check(connect.milestone_of({"tool_name": "Write", "tool_input": {"file_path": str(folder / "kontext.md")}}, context) == ("kontext", "kontext.md"),
          "Write do kontext.md řetězu není zápis kontextu")
    check(connect.milestone_of({"tool_name": "Bash", "tool_input": {"command": "echo 5 >> ~/.gothelper/retezy/" + ident + "/mereni.txt"}},
                               context) == ("kontext", "příkazem"), "zápis příkazem do složky řetězu není zápis kontextu")

    # Připomínka nad prahem (výchozí 20 %) založí řetěz session, která ho ještě nemá, a řekne, kam psát.
    (root / ("context-" + key_of("s4") + ".txt")).write_text("25\n", encoding="utf-8")
    out = hook("UserPromptSubmit", "s4", prompt="dál")
    check("práh 20 %" in out and "retezy/" in out and "kontext.md" in out, "připomínka bez složky řetězu: " + out[-300:])
    check(chain_lines("s4")[:2][1:] == ["1"], "připomínka nezaložila řetěz")

    # Úklid: složka, ve které se 20 dní nic nezměnilo, zmizí; čerstvá a řetěz živé session (s2) zůstanou.
    old = chains / "20261101-0900-stara-prace-abcdef"
    (old / "pod").mkdir(parents=True)
    (old / "pod" / "mereni.txt").write_text("x", encoding="utf-8")
    fresh = chains / "20261101-0900-cerstva-abcdef"
    fresh.mkdir()
    (fresh / "kontext.md").write_text("x", encoding="utf-8")
    past = time.time() - 20 * 86400
    for path in [old / "pod" / "mereni.txt", old / "pod", old, fresh, folder] + list(folder.iterdir()):
        os.utime(path, (past, past))
    connect.chain_cleanup(root, force=True)
    check(not old.exists(), "stará složka řetězu zůstala")
    check(fresh.exists(), "smazaná složka s čerstvým souborem (rozhoduje nejnovější soubor uvnitř)")
    check(folder.exists(), "smazán řetěz živé session")
    check("\tuklid-retezu\t20261101-0900-stara-prace-abcdef\t" in (root.parent / "navazovani.log").read_text(encoding="utf-8"),
          "úklid chybí v logu")
    # Jednou denně: druhý úklid týž den nic nedělá; přes SessionStart po smazání značky ano.
    old.mkdir()
    os.utime(old, (past, past))
    connect.chain_cleanup(root)
    check(old.exists(), "úklid běžel podruhé týž den")
    (chains / ".uklid").unlink()
    subprocess.run([sys.executable, "-I", str(script), "hook", "SessionStart"], input=json.dumps({"session_id": "s9"}),
                   text=True, env=env, cwd=str(tmp), capture_output=True, check=True)
    check(not old.exists(), "SessionStart neuklidil")
    # Vypnuto: retez_uklid_dni = 0.
    settings = root.parent / "navazovani.txt"
    check("retez_uklid_dni = 14" in settings.read_text(encoding="utf-8"), "výchozí navazovani.txt nemá retez_uklid_dni")
    settings.write_text(settings.read_text(encoding="utf-8").replace("retez_uklid_dni = 14", "retez_uklid_dni = 0"), encoding="utf-8")
    old.mkdir()
    os.utime(old, (past, past))
    connect.chain_cleanup(root, force=True)
    check(old.exists(), "vypnutý úklid mazal")

    # Strop samo navázání za hodinu platí pro jeden řetěz (28. 12. 2026): souběžné úkoly se nesčítají, smyčka jednoho se zastaví.
    settings.write_text(settings.read_text(encoding="utf-8").replace("nova_session = navrhnout", "nova_session = provadet"), encoding="utf-8")
    check("nova_session_za_hodinu = 3" in settings.read_text(encoding="utf-8"), "výchozí strop už není 3, uprav zkoušku")

    def wish(session):
        connect.own_session_key = lambda: key_of(session)
        connect.continue_new(root, {"handoff": "Cíl: zkouška stropu navázání za hodinu, jinak nic dalšího.", "why": "test"}, {"online": True})
        return (root / ("continue-" + key_of(session) + ".txt")).read_text(encoding="utf-8").split("\n")
    for number in range(5):
        session_file("u" + str(number), "Úkol " + str(number))
        check(wish("u" + str(number))[0] == "provadet", "strop sečetl různé řetězy (úkol " + str(number) + ")")
    session_file("smycka", "Smyčka")
    for _ in range(3):
        check(wish("smycka") == ["provadet", "test"], "strop zastavil řetěz moc brzy")
    mode, why = wish("smycka")
    check(mode == "navrhnout" and "3× (strop 3); test" in why, "smyčku jednoho řetězu strop nezastavil nebo chybí důvod: " + repr((mode, why)))

print("RETEZ-OK")
