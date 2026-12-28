"""Kontrola ranního přehledu (connector/rano.py) s falešným claude a gh, bez Abyssy, bez sítě a bez tokenů.
Spuštění: python3 tests/rano_check.py [obrázek.png]  → RANO-OK. Nic mimo dočasnou složku nemění a časovač nezapíná.
Kde je překladač .NET (Windows/WSL), ověří i okno Přehled dne (tests/RanoCheck.cs)."""
import base64
import datetime
import importlib.util
import json
import os
import re
import subprocess
import sys
import tempfile
import time
from pathlib import Path
from unittest.mock import patch

here = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
sys.modules["connect"] = connect   # rano_run si modul najde podle jména
spec.loader.exec_module(connect)
rano = connect.rano_module()
CSC = Path("/mnt/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe")


def check(ok, what):
    if not ok:
        raise SystemExit("rano_check: " + what)


def git(folder, *args):
    return subprocess.run(["git", "-C", str(folder), "-c", "user.name=t", "-c", "user.email=t@t", *args], check=True, capture_output=True, text=True).stdout.strip()


def commit(repo, name, text):
    (repo / name).write_text(text)
    git(repo, "add", ".")
    git(repo, "commit", "-q", "-m", name)


# Termíny z questů: jen datum pozdější než vznik questu, historická data v poznámkách se nehlásí.
today = datetime.date(2026, 12, 26)
quests = [(False, "2026-12-14 10:00", "Zeptat se v týdnu od 14. 12. 2026 na zálohy", 1), (False, "2026-12-10 10:00", "Vada (10. 12.) opravit do 12. 12.", 2),
          (False, "2026-12-10 10:00", "Oprava zapsaná (Claude, 17. 12.)", 3), (False, "2026-12-20 10:00", "Obrázky do 2. 1.", 4),
          (False, "2026-12-20 10:00", "Až koncem ledna 28. 1. 2027", 5), (True, "2026-12-20 10:00", "Hotové do 27. 12.", 6),
          (False, "2026-12-22 14:50", "Večer (22. 12. 2026) nastavit", 7), (False, "2026-12-20 10:00", "Adresa 127.0.0.1 a verze 2.5.1", 8), (False, "", "do 27. 12.", 9)]
terms = [(str(when), text.split(" ")[0]) for when, text in rano.quest_terms(quests, today, 7)]
check(terms == [("2026-12-12", "quest:2"), ("2026-12-22", "quest:7"), ("2027-01-02", "quest:4")], "termíny " + str(terms))

# Prošlé termíny: tlačítka má jen quest s číslem; odložený zmizí na týden, ale jeho pozdější datum se ohlásí dál.
both = [(False, "2026-12-01 10:00", "Zkusit do 20. 12., nejpozději do 30. 12.", 30)]
day_of = datetime.date.fromisoformat
check([q[0] for q in rano.overdue_quests(quests, today, {})] == [2, 7], "prošlé termíny")
check([q[0] for q in rano.overdue_quests(quests, today, {2: today})] == [7], "odložený prošlý termín")
check([str(t[0]) for t in rano.quest_terms(both, today, 7)] == ["2026-12-20"] and [str(t[0]) for t in rano.quest_terms(both, today, 7, {30: today})] == ["2026-12-30"], "pozdější datum")
check([q[0] for q in rano.overdue_quests(both, day_of("2026-12-31"), {30: today})] == [30], "termín prošlý až po odložení")

# Questy k vyřízení: přijatá novinka první, pak nejstarší; bez termínů, připomínek, hotových a odložených; vyřízené ubírají z počtu.
stamp = time.mktime((2026, 12, 26, 8, 0, 0, 0, 0, -1))
pool = quests[2:6] + [(False, "2026-12-01 10:00", "Starý", 20), (False, "2026-12-02 10:00", "Mladší", 21), (False, "2026-12-03 10:00", "Třetí", 22),
                      (False, "2026-12-25 10:00", "Zkusit: novinka", 23), (False, "2026-11-01 10:00", "Směna @10:00", 24),
                      (False, "2026-11-01 10:00", "Úklid @po-pá", 25), (False, "2026-11-01 10:00", "Bez čísla", 0)]


def picked(*done):
    return [q[0] for q in rano.daily_quests(pool, today, 3, [dict(druh="quest", id=i, volba=v, cas=stamp - age * 86400) for i, v, age in done], stamp)]


check(picked() == [23, 20, 21], "výběr questů " + str(picked()))
check(picked((20, "tyden", 1)) == [23, 21, 22] and picked((20, "tyden", 8)) == [23, 20, 21], "odložení o týden")
check(picked((20, "tyden", 0)) == [23, 21] and picked((90, "hotovo", 0), (91, "zahodit", 0), (92, "hotovo", 0)) == [], "denní počet")
nothing = {"zdroj": [], "projekt": [], "stranka": [], "whatsapp": []}
check(rano.parse_settings("questu = 0\nradku = 0") == dict(nothing, questu=0), "questu = 0 vypíná")

# Nastavení: překlep nic nezapne, háčky nevadí, smazané zdroje znamenají žádné stahování.
check(rano.parse_settings(rano.SETTINGS)["rezim"] == "vypnuto" and len(rano.parse_settings(rano.SETTINGS)["zdroj"]) == 4, "výchozí nastavení")
check(rano.parse_settings("rezim = zapnuto")["rezim"] == "vypnuto", "překlep v režimu")
odd = rano.parse_settings("Režim = provádět\nden_novinek = Pátek\ncas = 25:00\nzdroj = file:///etc/passwd\nmodel = a; rm\nminut = 0\n# rezim = vypnuto")
check(odd == dict(nothing, rezim="provadet", den_novinek="patek"), "nastavení " + str(odd))

# Kdy pustit novinky (26. 12. 2026 je sobota).
now = time.mktime((2026, 12, 26, 8, 0, 0, 0, 0, -1))
options = dict(rano.parse_settings(rano.SETTINGS))
run_ok, run_bad = {"druh": "novinky", "cas": now - 86400, "doporuceni": []}, {"druh": "chyba", "cas": now - 86400}
check(rano.news_due(options, now, []), "zmeškané pondělí se má dohnat")
check(not rano.news_due(dict(options, den_novinek="nedele"), now, []) and not rano.news_due(dict(options, den_novinek="nikdy"), now, []), "den novinek")
check(not rano.news_due(options, now, [run_ok]) and rano.news_due(options, now, [run_bad]) and not rano.news_due(options, now, [run_bad] * 2), "strop běhů")
check(rano.news_due(options, now, [dict(run_ok, cas=now - 7 * 86400)]), "další týden")

fresh = datetime.datetime.now(datetime.timezone.utc) + datetime.timedelta(hours=1)   # novější než první běh v tomhle testu
atom = ("<feed xmlns='http://www.w3.org/2005/Atom'><entry><title>Nová věc</title><link rel='alternate' href='https://a.example/1'/><updated>"
        + fresh.isoformat() + "</updated><content type='html'>&lt;p&gt;Umí hlídat paměť sama &amp;amp; hlásí to.&lt;/p&gt;</content></entry>"
        "<entry><title>Stará</title><link href='https://a.example/0'/><updated>2020-01-01T00:00:00Z</updated></entry>"
        "<entry><title>Program</title><link href='file:///c:/x.exe'/><updated>" + fresh.isoformat() + "</updated></entry></feed>")
rss = ("<rss><channel><item><title>Druhá</title><link>https://b.example/2</link><pubDate>" + fresh.strftime("%a, %d %b %Y %H:%M:%S +0000")
       + "</pubDate><description>Popis druhé novinky</description></item></channel></rss>")
feeds = {"https://a": atom, "https://b": rss, "https://c": "<html>", "https://d": "<!DOCTYPE x [<!ENTITY a 'b'>]><rss/>"}
items, failed = rano.collect_news(list(feeds), time.time() - 86400, feeds.__getitem__)
check([i[1] for i in items] == ["https://a.example/1", "https://b.example/2"] and failed == ["https://c", "https://d"], "zdroje " + str((items, failed)))
check(items[0][3] == "Umí hlídat paměť sama & hlásí to.", "text položky " + items[0][3])

with tempfile.TemporaryDirectory() as tmp, patch.object(Path, "home", return_value=Path(tmp)), patch.dict(os.environ):
    tmp = Path(tmp)
    root = tmp / "data" / "most"
    root.mkdir(parents=True)
    tools = tmp / "bin"
    tools.mkdir()
    os.environ["GOTHELPER_BRIDGE_DIR"] = str(root)
    os.environ["PATH"] = str(tools) + os.pathsep + os.environ["PATH"]
    connect.HANDED_DIR = tmp / "prevzate"

    # Git: sloučená, přenesená rebasem, sloučená squashem (pozná se z PR), navazující dvojice a hlavní větev.
    repo = tmp / "prace"
    repo.mkdir()
    git(repo, "init", "-q", "-b", "main")
    commit(repo, "a", "1")
    for name, start in (("rebase", "main"), ("squash", "main"), ("prvni", "main"), ("druha", "prvni"), ("s-pr", "main")):
        git(repo, "checkout", "-q", "-b", name, start)
        commit(repo, name, name)
    git(repo, "checkout", "-q", "main")
    commit(repo, "posun", "x")
    git(repo, "cherry-pick", "rebase")
    git(repo, "branch", "slouceno")
    git(repo, "remote", "add", "origin", "https://github.com/x/prace.git")
    git(repo, "worktree", "add", "-q", str(tmp / "wt-prvni"), "prvni")
    (tmp / "wt-prvni" / "a").write_text("rozdělané")
    prs = [{"number": 1, "title": "Squash", "headRefName": "squash", "state": "MERGED", "isDraft": False, "headRefOid": git(repo, "rev-parse", "squash")},
           {"number": 2, "title": "Otevřené", "headRefName": "s-pr", "state": "OPEN", "isDraft": True, "headRefOid": "x"}]
    (tools / "gh").write_text("#!/bin/sh\ncat <<'X'\n" + json.dumps(prs) + "\nX\n")
    (tools / "gh").chmod(0o755)
    before = git(repo, "for-each-ref")
    check(rano.repositories("auto") == [repo], "worktree není samostatné repo")
    state = rano.repo_state(repo, 14, time.time())
    check([(name, n) for name, n, _ in state["vetve"]] == [("druha", 2)], "větve " + str(state))
    check(state["pr"] == [(2, "Otevřené", True)] and state["zmeny"] == ["wt-prvni"] and state["gh"], "PR a změny " + str(state))
    (tools / "gh").write_text("#!/bin/sh\nexit 1\n")
    check(not rano.repo_state(repo, 14, time.time())["gh"], "výpadek GitHubu se má přiznat")
    check(rano.repo_state(repo, 14, time.time() + 30 * 86400) is None and rano.repo_state(tmp, 14, time.time()) is None, "stará nebo žádná repa")
    check(git(repo, "for-each-ref") == before, "sběr nesmí nic změnit")

    # Svitky session: otázka, předaná session, zaseklá práce, slíbené pokračování.
    def session(key, state, title, brief=None, old=0):
        path = root / ("session-" + key * 32 + ".txt")
        path.write_text("\n".join([state, "", "prace", "", "1", "", "uuid", "", "", title, "", "", ""]))
        if brief:
            (root / ("brief-" + key * 32 + ".txt")).write_text(brief)
        os.utime(path, (time.time() - old,) * 2)

    session("a", "idle", "Ptá se", "question|ai\nMám to sloučit?\n")
    session("b", "idle", "Ptá se dlouho", "repeat:" + str(int(time.time()) - 5 * 3600 - 60) + "|ai\nKterý návrh?\n")
    session("c", "idle", "Předaná", "question\nStará otázka?\n")
    (root / ("handed-" + "c" * 32 + ".txt")).write_text("handed")
    session("d", "working", "Zaseklá", old=2 * 3600)
    session("e", "working", "Pracuje")
    session("f", "idle", "Slíbila", "continue\n\n→ dál", old=2 * 3600)
    waiting, stalled = rano.session_items(connect, root, time.time())
    check([w.split(":")[0] for w in waiting] == ["Ptá se dlouho", "Ptá se"] and "(před 5 h)" in waiting[0], "čeká " + str(waiting))
    check(sorted(s.split(":")[0] for s in stalled) == ["Slíbila", "Zaseklá"], "stojí " + str(stalled))

    day = root.parent / "prehled"
    day.mkdir()
    (day / (time.strftime("%Y-%m-%d") + ".tsv")).write_text("08:00\tPráce\tcommit\tx\n08:01\tPráce\tcommit\ty\n08:02\tPráce\tkontext\tz\n")
    root.parent.joinpath("questy.md").write_text("- [ ] 2026-01-01 10:00 · quest:1 · Abyssa: hlídat paměť\n- [ ] 2026-01-01 10:00 · quest:2 · Číslo účtu 123\n")

    # Vypnuto: časovač nic neudělá a nic nezapíše.
    check("vypnutý" in rano.morning(connect, root, scheduled=True) and not list(day.glob("*-rano.txt")) and not rano.rows(), "vypnuto")
    setting = root.parent / "prehled-ranni.txt"
    check(setting.read_text(encoding="utf-8") == rano.SETTINGS, "založené nastavení")
    text = rano.morning(connect, root, only_print=True)
    check(not list(day.glob("*-rano.txt")), "--vypis nesmí zapisovat")
    check(all(part in text for part in ("ČEKÁ NA TEBE (2)", "STOJÍ (2)", "NESLOUČENÉ · prace", "Práce: 2× commit", "GitHub neodpověděl")), "přehled:\n" + text)

    check(text.splitlines()[0].endswith("· čeká na tebe 2 · stojí 2 · termíny 0 · questy 2 · novinky 0"), "první řádek " + text.splitlines()[0])
    check(text.index("HOTOVO OD") < text.index(rano.BRANCHES) < text.index("NESLOUČENÉ · prace"), "větve patří na konec")

    # Tlačítka u questu: hotovo a zahodit odškrtnou s poznámkou, odložený zůstane otevřený; už odškrtnutý nevadí, nesmysl neprojde.
    saved, record = root.parent.joinpath("questy.md").read_text(), rano.home() / "zaznam.jsonl"
    for ident, choice in (("1", "hotovo"), ("2", "tyden"), ("1", "zahodit")):
        connect.rano_run(root, ["rano-quest", ident, choice])
    after = root.parent.joinpath("questy.md").read_text()
    check("[x] 2026-01-01 10:00 · quest:1" in after and "(hotovo: ranní přehled, " in after and "zahozeno" not in after and "[ ] 2026-01-01 10:00 · quest:2" in after, after)
    check((day / "questy-dnes.tsv").read_text() == "" and "hotovo 1 · za týden 1 · zahozeno 0" in rano.summary(), rano.summary())
    for bad in (("2", "smazat"), ("2; rm", "hotovo")):
        try:
            rano.settle(connect, root, *bad)
            check(False, "neplatná volba questu prošla")
        except ValueError:
            pass
    root.parent.joinpath("questy.md").write_text(saved)
    record.unlink()
    rano.publish(connect, root)
    check([l.split("\t")[0] for l in (day / "questy-dnes.tsv").read_text().splitlines()] == ["1", "2"], "questy pro okno")

    # Novinky: model nemá žádné nástroje, soukromé questy bez klíčového slova nedostane a vymyšlená citace neprojde.
    secret = "ghp_" + "aB3" * 12
    setting.write_text("rezim = navrhnout\nden_novinek = pondeli\nzdroj = https://a\nzdroj = https://b\npopis = pult " + secret + "\n", encoding="utf-8")
    good = {"polozka": 1, "nazev": "Hlídání\tpaměti", "prinos": "U nás by to řešilo pády.", "prvni_krok": "Zkusit na jedné session.", "citace": "Umí hlídat paměť sama"}
    (tmp / "odpoved.json").write_text(json.dumps({"usage": {"input_tokens": 100, "output_tokens": 20}, "structured_output": {"doporuceni": [
        good, dict(good, polozka=2)]}}))
    (tools / "claude").write_text("#!" + sys.executable + "\nimport json,os,sys\nb=" + repr(str(tmp)) + "\n"
                                  "json.dump([sys.argv[1:],sys.stdin.read(),os.environ.get('CLAUDE_CONFIG_DIR')],open(b+'/dostal.json','w'))\nprint(open(b+'/odpoved.json').read())\n")
    (tools / "claude").chmod(0o755)
    usage = {".claude": (80.0, time.time() + 999, 5.0, 0.0), ".claude-b": (20.0, time.time() + 999, 5.0, 0.0)}
    patches = [patch.object(connect, "account_folders", lambda: [tmp / name for name in usage]), patch.object(connect, "account_email", lambda f: "x@y.cz"),
               patch.object(connect, "account_logged_out", lambda f: False), patch.object(connect, "account_usage", lambda r, f: usage[f.name]),
               patch.object(connect, "stuck_on_limit", lambda r, n: {}), patch.object(rano, "download", feeds.__getitem__)]
    for p in patches:
        p.start()
    row = rano.news(connect, root, rano.settings(root), fetch=feeds.__getitem__)
    check(len(row["doporuceni"]) == 1 and row["vyrazeno"] == 1 and row["doporuceni"][0]["odkaz"] == "https://a.example/1" and row["tokeny"] == 120, "novinky " + str(row))
    args, prompt, account = json.loads((tmp / "dostal.json").read_text())
    check(args[args.index("--tools") + 1] == "" and "--safe-mode" in args and "--strict-mcp-config" in args, "model nesmí mít nástroje")
    check(account == str(tmp / ".claude-b"), "účet s rezervou")
    check("hlídat paměť" in prompt and "Číslo účtu" not in prompt and secret not in prompt and "CP-SAT" in prompt, "co model dostal")
    rano.publish(connect, root)
    ident = row["doporuceni"][0]["id"]
    check((day / "novinky.tsv").read_text().split("\t")[:2] == [ident, "Hlídání paměti"], "soubor pro okno")
    dump = (day / "novinky.tsv").read_text(encoding="utf-8")

    # Rozhodnutí z okna: důvod v base64, quest jen jednou, neznámé id nebo volba neprojde.
    with patch("builtins.print"):
        connect.rano_run(root, ["rano-volba", ident, "ne", base64.b64encode("už máme „jinak“".encode()).decode()])
    check(rano.recommendations()[0]["duvod"] == "už máme „jinak“" and not (day / "novinky.tsv").read_text(), "zamítnutí")
    check("(ne: už máme „jinak“)" in rano.news_prompt(items, connect, root, rano.settings(root), rano.recommendations()), "důvod v dalším výběru")
    for _ in range(2):
        rano.choose(connect, root, ident, "zkusit")
    found = [q for q in connect.quests(root) if q[2].startswith("Zkusit: ")]
    check(len(found) == 1 and "https://a.example/1" in found[0][2], "quest " + str(found))
    for bad in (("nic", "zkusit"), (ident, "smazat")):
        try:
            rano.choose(connect, root, *bad)
            check(False, "neplatná volba prošla")
        except ValueError:
            pass

    # Strop: druhý běh ještě smí (a selže), třetí už ne; chyba modelu přehled nezastaví.
    (tmp / "odpoved.json").write_text(json.dumps({"is_error": True, "result": "limit"}))
    text = rano.morning(connect, root, with_news=True)
    check("Výběr novinek selhal: limit" in text and "ČEKÁ NA TEBE" in text and list(day.glob("*-rano.txt")), "chyba novinek")
    check("Strop 2" in rano.morning(connect, root, with_news=True), "strop")
    check("Doporučení: 1 · zkusit 1" in rano.summary() and "nepovedených: 1" in rano.summary(), rano.summary())
    usage[".claude-b"] = (75.0, time.time() + 999, 5.0, 0.0)
    check(rano.pick_account(connect, root, 70, time.time()) is None, "bez rezervy žádný účet")
    usage[".claude-b"] = (75.0, time.time() - 1, 5.0, 0.0)
    check(rano.pick_account(connect, root, 70, time.time()) == tmp / ".claude-b", "po obnově staré procento neplatí")

    # Režim provadet zapíše quest sám.
    (tmp / "odpoved.json").write_text(json.dumps({"structured_output": {"doporuceni": [dict(good, polozka=2, citace="Popis druhé novinky")]}}))
    (rano.home() / "zaznam.jsonl").unlink()
    setting.write_text(setting.read_text(encoding="utf-8").replace("navrhnout", "provadet"), encoding="utf-8")
    rano.news(connect, root, rano.settings(root), fetch=feeds.__getitem__)
    check(rano.recommendations()[0]["volba"] == "zkusit" and any("https://b.example/2" in q[2] for q in connect.quests(root)), "provadet")

    # Časovač: jen ukázka, nic se nezapisuje. Cesty s mezerou musí být v uvozovkách.
    shown = rano.timer(connect, root, "ukaz", tmp / "s mezerou" / "connect.py")
    check("OnCalendar=*-*-* 07:30:00" in shown and "Persistent=true" in shown and '/s mezerou/connect.py" rano --casovac' in shown, "časovač\n" + shown)
    check(not (tmp / ".config").exists(), "ukázka nesmí zapsat časovač")
    # Prošlý termín: do okna jde s dnem termínu, Za týden ho schová i z textu a neubere z denního počtu questů bez termínu.
    late = "- [ ] 2026-01-01 10:00 · quest:3 · Zeptat se do 5. 1. 2026\n"
    root.parent.joinpath("questy.md").write_text(saved + late)
    rano.publish(connect, root)
    check((day / "terminy-dnes.tsv").read_text().split("\t")[:2] == ["3", "2026-01-05"], "termíny pro okno")
    check("prošlo 5. 1. – quest:3" in rano.morning(connect, root, only_print=True), "prošlý termín v textu")
    connect.rano_run(root, ["rano-quest", "3", "tyden"])
    text = rano.morning(connect, root, only_print=True)
    check((day / "terminy-dnes.tsv").read_text() == "" and "quest:3" not in text and "termíny 0 · questy 2" in text, "odložený termín:\n" + text)
    check("quest:3" in root.parent.joinpath("questy.md").read_text() and "[x]" not in root.parent.joinpath("questy.md").read_text(), "odložení nesmí odškrtnout")
    root.parent.joinpath("questy.md").write_text(saved)
    record.unlink()

    # Opakované opravy: ze session jen to, co člověk sám napsal (i z pultu), každá zpráva jednou.
    now = time.time()

    def said(session, *texts, folder="-prace", age=1, **more):
        path = tmp / ".claude" / "projects" / folder / (session * 8 + "-x.jsonl")
        path.parent.mkdir(parents=True, exist_ok=True)
        with open(path, "a", encoding="utf-8") as handle:
            for number, text in enumerate(texts):
                when = datetime.datetime.fromtimestamp(now - age * 86400 + number, datetime.timezone.utc).isoformat().replace("+00:00", "Z")
                handle.write(json.dumps(dict({"type": "user", "timestamp": when, "message": {"content": text}}, **more), ensure_ascii=False) + "\n")

    said("a", "to je zase staré logo webu", "ano", "Naváž na předchozí session podle předávky staré logo", "<command-name>/clear</command-name>",
         "podívej se <pasted_content id=\"1\">cizí text o logu</pasted_content> na to prosím", "klíč je " + secret, age=3)
    said("b", [{"type": "text", "text": "dole je pořád staré logo"}], age=1)
    said("b", "to je zase staré logo webu", age=1)   # kopie z navázané session
    said("c", "Another Claude session sent a message:\n[Někdo z pultu Abyssy] proč je tam staré logo", isMeta=True, age=2)
    said("c", "Another Claude session sent a message:\nstaré logo hlásí jiná session", isMeta=True, age=2)
    said("c", "úloha na pozadí doběhla, logo", origin={"kind": "task-notification"}, age=2)
    said("d", "zadání od koordinátora o logu", "tady jsem psal už já sám", folder="-prace--claude-worktrees-w-logo", age=2)
    said("e", "hodně stará výtka k logu", age=40)
    messages = rano.user_messages(connect, now - 21 * 86400)
    texts = [m[3] for m in messages]
    check(texts[:2] == ["to je zase staré logo webu", "podívej se na to prosím"] and secret not in str(texts) and texts[2].startswith("klíč je "), "zprávy " + str(texts))
    check(sorted(texts[3:]) == ["dole je pořád staré logo", "proč je tam staré logo", "tady jsem psal už já sám"], "zprávy " + str(texts))
    with patch.object(rano, "MESSAGE_CHARS", 70):
        check([m[3] for m in rano.user_messages(connect, now - 21 * 86400)] == ["dole je pořád staré logo"], "při nedostatku místa zůstanou nejnovější")

    # Nález platí jen s doslovnou citací ze dvou session a čerstvý; už nabídnutý se neopakuje, dokud se to nestane znovu.
    number = {text: i for i, text in enumerate(texts, 1)}
    found_fix = {"druh": "vada", "nazev": "Staré logo", "co": "Bere se staré logo.", "zdroj": "Starý návod.", "naprava": "Opravit návod.", "drive": 0,
                 "doklady": [{"cislo": number["to je zase staré logo webu"], "citace": "zase staré logo"}, {"cislo": number["dole je pořád staré logo"], "citace": "„pořád staré logo“"}]}
    habit = dict(found_fix, druh="zvyk", nazev="Zvyk", doklady=[found_fix["doklady"][0], {"cislo": number["proč je tam staré logo"], "citace": "proč je tam staré"}])
    bad = [dict(found_fix, doklady=found_fix["doklady"][:1]), dict(found_fix, doklady=found_fix["doklady"][:1] * 2), dict(found_fix, druh="jiné"), dict(found_fix, co=""), "x",
           dict(found_fix, doklady=[found_fix["doklady"][0], {"cislo": number["dole je pořád staré logo"], "citace": "vymyšlená citace"}]),
           dict(found_fix, doklady=[found_fix["doklady"][0], {"cislo": 99, "citace": "pořád staré logo"}, None])]
    kept, rejected = rano.proven([found_fix, habit] + bad, messages, [], now)
    check([k["nazev"] for k in kept] == ["Zvyk", "Staré logo"] and rejected == len(bad), "nálezy " + str((kept, rejected)))
    check(rano.proven([found_fix], messages, [], now + 9 * 86400) == ([], 0), "týden klidu = nenabízet")
    old = dict(kept[1], volba="", rozhodnuto=0)
    for before, again in ((old, False), (dict(old, volba="ne", rozhodnuto=now), False), (dict(old, volba="zdroj", rozhodnuto=now - 2 * 86400), True)):
        for drive, marks in ((1, []), (0, old["zpravy"])):   # pozná to model, nebo konektor podle stejných zpráv
            kept = rano.proven([dict(found_fix, drive=drive)], messages, [dict(before, zpravy=marks)], now)[0]
            check(bool(kept) == again and all(k["vratilo_se"] for k in kept), "opakování " + str((before["volba"], drive, kept)))

    # Celý běh: vypnuto, dokud si člověk den nezvolí; model bez nástrojů; tlačítka jen zapíšou quest, a to i v režimu provadet.
    (rano.home() / "zaznam.jsonl").unlink(missing_ok=True)
    options = rano.settings(root)
    check(options["den_oprav"] == "nikdy" and not rano.corrections_due(options, now, []) and rano.corrections_due(dict(options, den_oprav="pondeli"), now, []), "výchozí vypnuto")
    check(not rano.corrections_due(dict(options, den_oprav="pondeli"), now, [{"druh": "opravy", "cas": now}]), "jednou týdně")
    check(rano.corrections_due(dict(options, den_oprav="pondeli"), now, [{"druh": "novinky", "cas": now}]), "novinky neubírají běh opravám")
    (tmp / "odpoved.json").write_text(json.dumps({"usage": {"input_tokens": 50, "output_tokens": 5}, "structured_output": {"nalezy": [found_fix, habit, bad[0]]}}))
    questy = len(connect.quests(root))
    with patch("builtins.print"):
        connect.rano_run(root, ["rano", "--opravy"])
    args, prompt, account = json.loads((tmp / "dostal.json").read_text())
    check(args[args.index("--tools") + 1] == "" and "doklady" in args[args.index("--json-schema") + 1] and args[args.index("--model") + 1] == "sonnet", "volání modelu")
    check("pořád staré logo" in prompt and secret not in prompt and "cizí text" not in prompt, "co model dostal")
    text = next(day.glob("*-rano.txt")).read_text(encoding="utf-8")
    check("· opakované opravy 2" in text.splitlines()[0] and "2 k rozhodnutí (prošel jsem 6 tvých zpráv)" in text and "Staré logo (2× ve 2 session" in text, text)
    check(len(connect.quests(root)) == questy, "samo se nic nezapisuje ani v režimu provadet")
    fixes = (day / "opravy.tsv").read_text(encoding="utf-8")
    first, second = [line.split("\t") for line in fixes.splitlines()]
    check(first[2] == "Zvyk" and "zvyk session" in first[1] and second[5].count(" ¦ ") == 1 and "„pořád staré logo“" in second[5], "soubor pro okno " + fixes)
    for _ in range(2):
        rano.choose(connect, root, second[0], "zdroj")
    rano.choose(connect, root, first[0], "ne")
    added = connect.quests(root)[questy:]
    check(len(added) == 1 and added[0][2].startswith("Opravit zdroj: Staré logo – Opravit návod.") and not (day / "opravy.tsv").read_text(), "quest " + str(added))
    try:
        rano.choose(connect, root, first[0], "zkusit")
        check(False, "volba novinky u opravy prošla")
    except ValueError:
        pass
    check("Opakované opravy: běhů 1 · nepovedených 0 · nabídnuto 2 · opravit zdroj 1 · pravidlo 0 · ne 1 · tokenů 55" in rano.summary(), rano.summary())
    row = rano.find_corrections(connect, root, rano.settings(root))
    check(row["nalezy"] == [] and row["vyrazeno"] == 1 and "1. " in json.loads((tmp / "dostal.json").read_text())[1].split("# ZPRÁVY")[0], "rozhodnuté se nenabídne znovu")
    check("Strop 2" in rano.morning(connect, root, with_corrections=True), "strop oprav")

    for p in patches:
        p.stop()

if CSC.exists():
    exe, data, data2 = here / "windows" / "RanoCheck.exe", here / "windows" / "RanoCheck.tsv", here / "windows" / "RanoCheck2.tsv"
    try:
        data.write_text(dump + "zlé id\tx\tx\tx\tx\n" + "abcd\tmálo polí\n", encoding="utf-8")
        data2.write_text(fixes + "zlé id\tx\tx\tx\tx\tx\n" + "abcd\tmálo polí\n", encoding="utf-8")
        line = next(l for l in (here / "windows" / "Spustit.cmd").read_text(encoding="utf-8").splitlines() if 'csc.exe" /nologo' in l)
        line = line.replace("%fx%", r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319").replace("%wm%", r"C:\Windows\System32\WinMetadata").replace("/target:winexe", "/target:exe")
        line = re.sub(r"/win32icon:\S+ ", "", line).replace("/out:Abyssa.exe", "/main:RanoCheckEntry /out:RanoCheck.exe") + r" ..\tests\RanoCheck.cs"
        subprocess.run([str(CSC), *[a.replace('"', "") for a in re.findall(r'(?:[^\s"]|"[^"]*")+', line)][1:]], cwd=here / "windows", check=True)
        exe.chmod(0o755)
        done = subprocess.run([str(exe), data.name, data2.name] + (["RanoCheck.png"] if len(sys.argv) > 1 else []), cwd=here / "windows", capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=60)
        check(done.returncode == 0, "okno: " + done.stdout + done.stderr)
        if len(sys.argv) > 1:
            Path(sys.argv[1]).write_bytes((here / "windows" / "RanoCheck.png").read_bytes())
    finally:
        for leftover in (exe, data, data2, here / "windows" / "RanoCheck.png"):
            leftover.unlink(missing_ok=True)
print("RANO-OK" + ("" if CSC.exists() else " (bez okna, chybí .NET)"))
