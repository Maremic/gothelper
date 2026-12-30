"""Přesun session na jiný účet před limitem (connector/connect.py early_move, quest:306), bez Abyssy a bez Clauda.
Spuštění: python3 tests/presun_check.py  → PRESUN-OK. Běží v dočasné složce (vlastní HOME, most a falešný claude).

Proč (rozhodnutí 30. 12. 2026): převzetí po limitu přijde, až když session spadne. Přesun předem má být plynulý, ale nesmí
přerušit práci, založit dva nástupce, skákat mezi účty ani rozhodovat podle starých čísel."""
import contextlib
import hashlib
import importlib.util
import io
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("presun_check: " + str(what))


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    home, root, bin_dir = tmp / "home", tmp / "Gothelper" / "most", tmp / "bin"
    for folder in (home, root, bin_dir):
        folder.mkdir(parents=True)
    os.environ.update(HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root), PATH=str(bin_dir) + os.pathsep + os.environ["PATH"])
    for name in ("CLAUDE_CONFIG_DIR", "GOTHELPER_QUIET"):
        os.environ.pop(name, None)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)
    main, firma, treti = home / ".claude", home / ".claude-firma", home / ".claude-treti"
    for folder in (main, firma, treti):
        folder.mkdir()
        (folder / ".claude.json").write_text(json.dumps({"oauthAccount": {"emailAddress": folder.name[1:] + "@example.org"}}))
        if folder != main:
            (folder / connect.ACCOUNT_MARK).write_text("x\n")
    now = time.time()
    spawned, settings, log = [], root.parent / "prevzeti.txt", root.parent / "prevzeti.log"
    connect.connector_spawn = lambda *args: spawned.append(args)
    (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")
    WORK, ASK, DONE = "Krok.\nStav: navazuji – testy", "Krok.\nStav: čekám na tebe – mám pushnout?", "Krok.\nStav: hotovo"

    def usage(folder, five, week, reset=7200, age=0):
        path = root / ("limits-" + connect.account_slug(folder) + ".txt")
        path.write_text("\n".join([str(five), str(int(now + reset)), str(week), str(int(now + 300000)), str(folder)]) + "\n")
        os.utime(path, (time.time() - age,) * 2)

    def session(ident, cwd="/home/user/projekt"):
        key = hashlib.sha256(ident.encode()).hexdigest()[:32]
        (root / ("session-" + key + ".txt")).write_text("\n".join(
            ["idle", "", "projekt", "zadání", "", cwd, ident, "Ubuntu", "", "Titul " + ident, "", str(main), ""]), encoding="utf-8")
        return key

    def stop(key, answer=WORK, **extra):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            moved = connect.early_move(root, key, dict({"last_assistant_message": answer}, **extra))
        check(moved == bool(out.getvalue()), "výstup hooku nesedí s výsledkem")
        return json.loads(out.getvalue())["reason"] if moved else ""

    def outcomes():
        return [line.split("\t")[3] for line in log.read_text(encoding="utf-8").splitlines()] if log.exists() else []

    def fresh():
        """Nová session a čistý záznam, dobré účty."""
        fresh.n += 1
        log.unlink(missing_ok=True)
        for note in root.glob("note-*.txt"):
            note.unlink()
        (root / "ucet.txt").unlink(missing_ok=True)
        (root / "limity-uctu.txt").unlink(missing_ok=True)
        spawned.clear()
        usage(main, 96, 40)
        usage(firma, 20, 30)
        usage(treti, 50, 30)
        return session("s" + str(fresh.n))
    fresh.n = 0

    # 1. Výchozí režim je karta; vypínač platí.
    key = fresh()
    check(connect.takeover_settings(root)["predem"] == "navrhnout" and connect.takeover_settings(root)["predem_procent"] == 95, "výchozí nastavení")
    settings.write_text("predem = vypnuto\n", encoding="utf-8")
    check(not stop(key) and not spawned, "vypnuto, a přesto přesouvá")
    settings.write_text("predem = provadet\n", encoding="utf-8")

    # 2. Práh: pod ním nic, od něj ano; stačí i samotný týdenní limit. Hranice jde změnit.
    usage(main, 94, 40)
    check(not stop(key), "přesun pod prahem")
    usage(main, 10, 95)
    check("týdenní limit" in stop(key), "týdenní okno se nehlídá")
    key = fresh()
    usage(main, 85, 40)
    settings.write_text("predem = provadet\npredem_procent = 80\n", encoding="utf-8")
    check(stop(key), "vlastní práh neplatí")
    settings.write_text("predem = provadet\n", encoding="utf-8")

    # 3. Nepřerušovat a nepřesouvat zbytečně: hotová, čeká na agenty, běží pomocník nebo úloha, obnova za chvíli.
    key = fresh()
    check(not stop(key, DONE) and not stop(key, "x\nStav: čekám na agenty – testy") and not stop(key, "bez stavu"), "přesun session, která nemá co předat")
    check(not stop(key, background_tasks=[{"id": "a"}]), "přesun při běžící úloze na pozadí")
    child = root / ("child-" + key + "-x.txt")
    child.write_text("working")
    check(not stop(key), "přesun při běžícím pomocníkovi")
    child.unlink()
    usage(main, 97, 40, reset=600)
    check(not stop(key), "přesun, i když se limit za 10 minut obnoví")

    # 4. Celý přesun: pokyn → předávka od session → nástupce na jiném účtu; druhý nástupce nevznikne.
    key = fresh()
    text = stop(key)
    check("claude-firma@example.org" in text and "mcp__gothelper__continue" in text and "souhlas zatím NEDAL" not in text, text)
    check(not (root / "ucet.txt").exists(), "nová okna se přepnula dřív, než je předávka")
    connect.own_session_key = lambda: key
    (root.parent / "navazovani.txt").write_text("nova_session = navrhnout\nnova_session_za_hodinu = 0\n", encoding="utf-8")
    connect.continue_new(root, {"handoff": "Cíl: zkouška přesunu. " * 5}, {"online": True})
    check((root / ("continue-" + key + ".txt")).read_text(encoding="utf-8").startswith("provadet"), "nástupce se neotevře sám")
    check(Path((root / "ucet.txt").read_text()) == firma, "nástupce by běžel na starém účtu")
    check(outcomes() == ["predem-vyzva", "predem-presun"], outcomes())
    check(any("pokračuje na" in n.read_text(encoding="utf-8") for n in root.glob("note-*.txt")), "uživatel se o přesunu nedozvěděl")
    check(not stop(key) and not stop(key, "x\nStav: navazuji v nové session – limit"), "druhý přesun téže session")
    # Narazí-li ještě na limit, převzetí ji už nebere (byl by druhý nástupce).
    connect.limit_candidates = lambda folder: [(("s" + str(fresh.n)), "x", False, None)] if folder == main else []
    connect.limit_stop = lambda path: (now + 7200, False)
    row = (root / ("session-" + key + ".txt"))
    row.write_text(row.read_text(encoding="utf-8").replace("Ubuntu\n\n", "Ubuntu\n/prepis.jsonl\n"), encoding="utf-8")
    check(connect.stuck_on_limit(root, now) == {}, "převzetí po limitu by otevřelo druhého nástupce")
    (root / ("continue-" + key + ".txt")).unlink()
    check(connect.stuck_on_limit(root, now), "bez předávky má převzetí po limitu platit dál")
    # Záznam přesunu neblokuje nabídku převzetí ostatních session téhož okna.
    offered = []
    connect.limit_takeover(root, ask=lambda *a: offered.append(a) or connect.TAKEOVER_WAIT)
    check(offered, "po přesunu se převzetí po limitu už nenabídlo")

    # 5. Nástupce (týž řetěz) se do hodiny nepřesune zpátky, později ano.
    chain = connect.chain_of(root, key)
    heir = session("nastupce")
    connect.join_chain(root, heir, chain[0], 2, after=key[:8])
    check(not stop(heir) and "predem-ne" in outcomes(), "práce skočila hned na další účet")
    log.write_text(log.read_text(encoding="utf-8").replace(time.strftime("%Y-"), "2001-"), encoding="utf-8")
    check(stop(heir), "po odstupu se přesun nepovolil")

    # 6. Předávku nenapsala: pokyn se neopakuje a pozdější navázání účet nepřepne.
    key = fresh()
    check(stop(key) and not stop(key), "pokyn se opakuje v kruhu")
    check(connect.move_wanted(root, key) is None, "značka přesunu zůstala viset")
    # Předávku uložil server nástrojů spuštěný před instalací: o přesunu neví a účet nepřepne (naživo 30. 12. 2026, 3 ze 3
    # nástupců). Dokončí to hook Stop, ten běží vždy s novým kódem a dřív, než Abyssa nástupce otevře.
    key = fresh()
    check(stop(key), "pokyn k přesunu nepřišel")
    (root / ("continue-" + key + ".txt")).write_text("navrhnout\nlimit účtu", encoding="utf-8")
    check(not stop(key, "x\nStav: navazuji v nové session – limit"), "druhý pokyn po předávce")
    check((root / "ucet.txt").exists() and Path((root / "ucet.txt").read_text()) == firma, "předávka ze starého serveru: nástupce by běžel na účtu před limitem")
    check((root / ("continue-" + key + ".txt")).read_text(encoding="utf-8") == "provadet\nlimit účtu", "nástupce by čekal na kliknutí")
    check(outcomes() == ["predem-vyzva", "predem-presun"] and connect.move_wanted(root, key) is None, outcomes())

    # 7. Otázka jde do předávky doslova a bez souhlasu; předání jinou cestou má přednost.
    key = fresh()
    text = stop(key, ASK)
    check("mám pushnout?" in text and "souhlas zatím NEDAL" in text, text)
    for kind in ("predat-", "handoff-", "continue-", "prevzeti-", "handed-"):
        key = fresh()
        (root / (kind + key + ".txt")).write_text("x")
        check(not stop(key), "předání už běží jinudy: " + kind)

    # 8. Cílový účet: bez rezervy, odhlášený, stará čísla → nic, důvod jednou v záznamu i u Abyssy.
    key = fresh()
    usage(firma, 92, 30)
    usage(treti, 5, 93)
    check(not stop(key) and not stop(key), "přesun na účet bez rezervy")
    check(outcomes() == ["predem-ne"] and len(list(root.glob("note-*.txt"))) == 1, "důvod má zaznít jednou: " + str(outcomes()))
    check("bez rezervy (5h 92 %" in log.read_text(encoding="utf-8"), log.read_text(encoding="utf-8"))
    key = fresh()
    usage(firma, 0, 0, age=900)
    usage(treti, 0, 0, age=900)
    check(not stop(key) and spawned == [("limity-uctu",)], "stará čísla cíle: má si říct o nová: " + str(spawned))
    usage(firma, 0, 0)
    check(stop(key), "s čerstvými čísly se nepřesunulo")
    key = fresh()
    usage(main, 99, 40, age=900)
    check(not stop(key) and spawned, "rozhodnutí podle starých čísel vlastního účtu")
    key = fresh()
    (firma / ".credentials.json").write_text(json.dumps({"claudeAiOauth": {"refreshToken": "", "accessToken": ""}}))
    check("claude-treti@" in stop(key), "přesun na odhlášený účet")
    (firma / ".credentials.json").unlink()
    key = fresh()
    (root / "ucet.txt").write_text(str(treti))
    check("claude-treti@" in stop(key), "účet zvolený uživatelem má přednost")

    # 9. Projekt s přiděleným účtem nikam jinam.
    (root.parent / "projekty.txt").write_text("projekt = Projekt | P | #000000 | .claude\n", encoding="utf-8")
    key = fresh()
    check(not stop(key) and "přidělený účet" in log.read_text(encoding="utf-8"), "projekt odešel ze svého účtu")
    (root.parent / "projekty.txt").write_text("projekt = Projekt | P | #000000 | .claude-treti\n", encoding="utf-8")
    key = fresh()
    check("claude-treti@" in stop(key), "projekt má jít na svůj účet")
    (root.parent / "projekty.txt").unlink()

    # 10. Režim navrhnout: karta jednou za okno; souhlas platí pro všechny, stojící session dostane výzvu hned.
    settings.write_text("predem = navrhnout\n", encoding="utf-8")
    key, sent = fresh(), []
    connect.deliver = lambda k, text, prefix=None: sent.append((k, prefix))
    check(not stop(key) and spawned == [("presun-karta", key, str(main))], "karta se nespustila: " + str(spawned))
    connect.move_card(root, key, main, lambda *a: "")
    spawned.clear()
    check(not stop(key) and not spawned and not sent, "po odmítnutí se ptá znovu")
    key = fresh()
    connect.move_card(root, key, main, lambda *a: connect.MOVE_YES)
    check(sent == [(key, connect.MOVE_PREFIX)] and connect.move_wanted(root, key)[0] == firma, "stojící session nedostala výzvu")
    check(connect.machine_prompt({"prompt": connect.MOVE_PREFIX + "x"}), "výzva se tváří jako text uživatele")
    check(stop(session("dalsi")), "souhlas neplatí pro další session")

    # 11. Čísla z /usage: formáty data, nečitelný výpis není „volno“, nic se nezapíše.
    at = time.mktime((2026, 12, 30, 11, 0, 0, 0, 0, -1))
    text = ("Current session: 2% used · 4h of 5h · resets Dec 30, 12:30pm (Europe/Prague)\n"
            "Current week (all models): 36% used · day 4 of 7 · resets Jan 3, 2027, 7am (Europe/Prague)\n")
    want = (2.0, int(time.mktime((2026, 12, 30, 12, 30, 0, 0, 0, -1))), 36.0, int(time.mktime((2027, 1, 3, 7, 0, 0, 0, 0, -1))))
    check(connect.parse_usage(text, at) == want, connect.parse_usage(text, at))
    check(connect.parse_usage(text.replace("2% used · 4h of 5h · resets Dec 30, 12:30pm (Europe/Prague)", "0% used"), at)[:2] == (0.0, 0), "nepoužitý účet")
    check(connect.usage_reset("3am", at) == int(time.mktime((2026, 12, 31, 3, 0, 0, 0, 0, -1))), "čas bez data")
    check(connect.parse_usage("Please run /login", at) is None and connect.parse_usage(text.replace("resets Dec", "resets Foo"), at) is None, "nečitelný výpis")
    fake = bin_dir / "claude"
    fake.write_text("#!" + sys.executable + "\nimport os\nif 'firma' in os.environ.get('CLAUDE_CONFIG_DIR', ''): print(" + repr(text) + ")\n"
                    "else: print('Please run /login')\n", encoding="utf-8")
    fake.chmod(0o755)
    usage(firma, 99, 99, age=900)
    usage(treti, 77, 7, age=900)
    usage(main, 96, 40)
    check(sorted(connect.limits_refresh(root)) == [(".claude-firma", "ok"), (".claude-treti", "nezjisteno")], "dotaz na čísla účtů")
    check(connect.account_usage(root, firma)[2] == 36.0 and connect.account_usage(root, treti)[0] == 77.0, "zápis čísel")

    # 12. Skutečný hook Stop: přesun má přednost před „navazuji“ a uloží jediný pokyn.
    settings.write_text("predem = provadet\n", encoding="utf-8")
    key = fresh()
    done = subprocess.run([sys.executable, "-I", str(here / "connector" / "connect.py"), "hook", "Stop"], text=True, capture_output=True, cwd=str(tmp),
                          input=json.dumps({"session_id": "s" + str(fresh.n), "cwd": str(tmp), "last_assistant_message": WORK}), env=dict(os.environ))
    check("na účtu claude-firma@" in json.loads(done.stdout)["reason"], "hook Stop: " + done.stdout + done.stderr[-300:])
print("PRESUN-OK")
