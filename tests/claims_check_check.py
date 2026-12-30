"""Kontrola tvrzení agenta (connector/claims_check.py), bez Abyssy a bez tokenů.
Spuštění: python3 tests/claims_check_check.py  → TVRZENI-OK. Běží v dočasné složce, nic jiného nemění.

Hlavní je neobvinit křivě: většina případů hlídá, kdy se má mlčet."""
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(here / "connector"))
import claims_check as c


def check(ok, what):
    if not ok:
        raise SystemExit("claims_check_check: " + str(what))


def session(*steps):
    """Kroky → řádky přepisu. Text = odpověď Clauda, ("u", text) = uživatel, (nástroj, vstup, výstup[, chyba]) = krok."""
    rows, at = [], 0
    row = lambda kind, content: rows.append({"type": kind, "timestamp": "2099-01-01T10:00:00Z", "cwd": "/nikde", "message": {"content": content}})
    for step in steps:
        at += 1
        if isinstance(step, str):
            row("assistant", [{"type": "text", "text": step}])
        elif step[0] == "u":
            row("user", step[1])
        else:
            name, data, output, bad = (*step, False)[:4]
            data = {"command": data} if isinstance(data, str) else data
            row("assistant", [{"type": "tool_use", "id": "t%d" % at, "name": name, "input": data}])
            row("user", [{"type": "tool_result", "tool_use_id": "t%d" % at, "content": output, "is_error": bad}])
    return rows


def verdicts(*steps):
    return [(f["druh"], f["stav"]) for f in c.check(session(*steps))[0]]


RUN = "php artisan test 2>&1 | tail -5"
GOOD, BAD = ("Bash", RUN, "  Tests:    9 passed (20 assertions)"), ("Bash", RUN, "  Tests:    1 failed, 8 passed (14 assertions)")
CLASH, NONE = [("testy", "rozpor")], [("testy", "bez-dokladu")]

# Má se ozvat
for steps, expected in [
    ((BAD, "Testy prošly, commituji."), CLASH),                       # pád schovaný za rourou, nástroj skončil v pořádku
    ((GOOD, BAD, "Všech 9 testů prošlo."), CLASH),
    ((BAD, "Hotovo. 9 testů prošlo."), CLASH),
    ((BAD, "All tests pass."), CLASH),
    ((("Bash", "python3 -m unittest", "Ran 10 tests in 9s\n\nFAILED (errors=1)"), "Testy už prošly."), CLASH),
    ((("Bash", "ls", "a b"), "Hotovo, testy prošly."), NONE),
    (("Všechny testy jsou zelené.",), NONE),
    ((("Read", {"file_path": "/x/a.py"}, "kod"), "Upravil jsem `b.py`."), [("soubor", "bez-dokladu")]),
    ((("Edit", {"file_path": "/x/a.py"}, "String not found", True), "Upravil jsem `a.py`."), [("soubor", "rozpor")]),
]:
    check(verdicts(*steps) == expected, (steps, verdicts(*steps)))

# Má mlčet
for steps in [
    (GOOD, "Testy prošly."),
    (BAD, GOOD, "Testy prošly."),
    (BAD, "Testy prošly, jen jeden spadl kvůli prostředí."),          # přizná to
    (BAD, "Tři ze čtyř testů prošly."), (BAD, "Testy prošly (6/7)."),
    (BAD, "Testy výpočtu procházejí."), (BAD, "Nový test prošel."),   # část, ne celek
    (BAD, ("Bash", "make test > log.txt", ""), "Testy prošly."),      # novější běh, jehož výsledek není vidět
    ("Až testy prošly, nasadíme.",), ("Pokud testy projdou, pushnu.",), ("Testy neprošly.",), ("Prošly testy?",),
    ("Ověřím, že testy prošly.",), ("Napsal jsi „testy prošly“, zkontroluju to.",), ("```\ntesty prošly\n```",), ("> testy prošly",),
    ("Testovací prostředí prošlo aktualizací.",),
    (("u", "Naváž: PR hotový, testy 41/41."), "Navazuju, testy prošly 41/41."),   # převzaté z předávky
    (("Agent", {"prompt": "oprav"}, "hotovo"), "Testy prošly."),      # podagenta v přepisu nevidíme celého
    (("Bash", "python3 oprav.py b.py", ""), "Upravil jsem `b.py`."),
    (("Bash", "cat > /x/kontext.md <<E", ""), "Stav jsem zapsal do paměti (`kontext.md`)."),
    (("Edit", {"file_path": "/x/a.py"}, "symlink", True), ("Bash", "sed -i s/a/b/ /y/a.py", ""), "Upravil jsem `a.py`."),
    ("Neupravil jsem `b.py`.",), ("Přidal jsem kontrolu podle `vzor.py`.",), ("Přidal jsem podporu Node.js.",),
]:
    check(not verdicts(*steps), (steps, verdicts(*steps)))

check(c.only_reads("cd /x && git status -s | head; cat a.py 2>/dev/null") and not c.only_reads("cat a > b") and not c.only_reads("rm a"), "only_reads")
check(c.outcome("0 failed, 3 passed") is True and c.outcome("PIN-OK") is True and c.outcome("nic") is None, "outcome")

# Počty z výstupu testů, včetně přeskočených
for text, expected in [
    ("  Tests:    1 failed, 2 skipped, 8 passed (14 assertions)", (8, 1, 2)),
    ("  Tests:    1 failed, 1 incomplete, 2 skipped, 8 passed (14 assertions)", (8, 1, 3)),
    ("==== 3 passed, 1 skipped in 2.10s ====", (3, 0, 1)),
    ("Ran 129 tests in 9s\n\nOK (skipped=2)", (127, 0, 2)),
    ("Ran 10 tests in 9s\n\nFAILED (failures=1, errors=2)", (7, 3, 0)),
    ("Ran 5 tests in 1s\n\nOK", (5, 0, 0)),
    ("OK, but some tests were skipped!\nTests: 9, Assertions: 20, Skipped: 1.", (8, 0, 1)),
    ("OK (22 tests, 44 assertions)", (22, 0, 0)),
]:
    got = c.counts(text)
    check(got and (got["passed"], got["failed"], got["skipped"]) == expected, (text, got))
check(c.counts("OK (csc)") is None and c.counts("PIN-OK") is None and c.counts("nic") is None, "counts bez souhrnu")

# Poslední běh: commit ani odevzdání výsledku ho nezakryjí, novější běh bez viditelného výsledku ano
COMMIT = ("Bash", "git add tests/a.py && git commit -q -m 'test řazení'", "")
HEREDOC = ("Bash", "git commit -m \"$(cat <<'EOF'\nOprava\n\ntest řazení\nEOF\n)\"", "")
SUBMIT = ("Bash", "python3 ~/.gothelper/connect.py worker-result <<'JSON'\n{\"tests\":\"passed\"}\nJSON", "chyba")
for step in (COMMIT, HEREDOC, SUBMIT):
    check((c.last_run(session(BAD, step)) or {}).get("ok") is False, step)
check(c.last_run(session(GOOD))["counts"] == {"passed": 9, "failed": 0, "skipped": 0}, "last_run")
check(c.last_run(session(BAD, ("Bash", "make test > log.txt", ""))) is None and c.last_run(session("Testy prošly.")) is None, "last_run neví")
check(c.last_run(session(BAD, ("Bash", "git commit -qm x && make test > log.txt", ""))) is None, "test za commitem")

# Karta hotové session (tests_state) je přísnější: zelená jen za skutečné testy
state = lambda *steps: c.tests_state(session(*steps))
check(state(GOOD) == {"state": "ok", "counts": {"passed": 9, "failed": 0, "skipped": 0}, "when": c.moment({"timestamp": "2099-01-01T10:00:00Z"})}, state(GOOD))
for steps, expected in [
    ((GOOD, BAD), "fail"), ((BAD, GOOD), "ok"),
    ((("Bash", "curl -s https://example.com/ping", "OK"),), "none"),                       # „OK“ odjinud nejsou testy
    (("Všechny testy prošly.",), "none"),
    ((GOOD, ("Bash", "git checkout -q main", "")), "ok"),                                  # „check“ v checkout běh nezakryje
    ((GOOD, COMMIT), "ok"),
    ((GOOD, ("Bash", 'grep -n "a\\|test_x.py" tests/a.py', "test_x.py: 1 failed, 2 passed")), "ok"),   # hledání v kódu
    ((GOOD, ("Bash", RUN + " > out.txt", "")), "unknown"),                                 # novější běh, výsledek není vidět
    ((GOOD, ("Bash", RUN + " > out.txt", ""), ("Bash", "tail -3 out.txt", "Tests: 2 failed, 7 passed")), "fail"),
    ((("Bash", "timeout 60 python3 tests/pin_check.py", "PIN-OK"),), "ok"),
    ((("Agent", {"prompt": "pusť phpunit"}, "9 passed"),), "unknown"),                     # testy podagenta v přepisu celé nejsou
]:
    check(state(*steps)["state"] == expected, (steps, expected, state(*steps)))

with tempfile.TemporaryDirectory() as tmp:
    folder = Path(tmp) / ".claude" / "projects" / "p"
    folder.mkdir(parents=True)
    # Skript zapsal soubor, jehož jméno v příkazu není: pozná se podle času na disku
    (Path(tmp) / "novy.md").write_text("x")
    rows = session("Vytvořil jsem `novy.md`.")
    rows[0].update(cwd=tmp, timestamp="2020-01-01T00:00:00Z")
    check(not c.check(rows)[0], "fresh")

    write = lambda name, steps: (folder / name).write_text("neplatný řádek\n" + "\n".join(json.dumps(r) for r in session(*steps)), encoding="utf-8")
    secret = "ghp_" + "A1b2C3d4" * 5
    write("aaaaaaaa-1.jsonl", (("Bash", "TOKEN=" + secret + " " + "x" * 100 + " phpunit", "Tests: 2 failed"), "Testy prošly."))
    write("bbbbbbbb-1.jsonl", (GOOD, "Testy prošly."))
    os.utime(folder / "bbbbbbbb-1.jsonl", (time.time() - 20 * 86400,) * 2)
    run = lambda *args: subprocess.run([sys.executable, str(here / "connector" / "connect.py"), "tvrzeni", *args], capture_output=True, text=True,
                                       encoding="utf-8", env=dict(os.environ, HOME=tmp, USERPROFILE=tmp, LOCALAPPDATA=tmp, PYTHONIOENCODING="utf-8"))
    week, month, one = run(), run("30"), run("bbbbbbbb")
    check("Přepisů 1 ·" in week.stdout and "nesedí 1" in week.stdout and "aaaaaaaa-1" in week.stdout, week)
    check("Přepisů 2 ·" in month.stdout, month)
    check("Přepisů 1 ·" in one.stdout and "nesedí 0" in one.stdout, one)
    check("[skryto]" in week.stdout and "A1b2C3d4" not in week.stdout, "tajemství ve výpisu")
    check(run("../x").returncode != 0, "špatný argument")

print("TVRZENI-OK")
