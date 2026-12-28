"""Kontrola samo zabírání kroků (connector/connect.py: auto_claim, prompt_claims, chain_claims, claim_alive s výpůjčkou),
bez Claude Code. Spuštění: python3 tests/zabirani_check.py  → ZABIRANI-OK.

Proč (rozhodnutí 11. 12. 2026): registr zabraných kroků nikdo nevolal, takže dvě session dělaly tentýž úkol. Hook teď zabírá sám
z větve / commitu / PR, druhé session řekne „domluvte se“, řetěz kroky předá nástupci a zaseklá session krok po čase pustí."""
import importlib.util
import os
import subprocess
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("zabirani_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, repo = tmp / "Gothelper" / "most", tmp / "home", tmp / "repo"
    for folder in (root, home, repo):
        folder.mkdir(parents=True)
    subprocess.run(["git", "init", "-q", str(repo)], check=True)
    subprocess.run(["git", "-C", str(repo), "remote", "add", "origin", "git@github.com:Maremic/Gothelp.git"], check=True)
    os.environ["HOME"] = str(home)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)

    a, b, c = "a" * 32, "b" * 32, "c" * 32
    for key in (a, b, c):
        (root / ("session-" + key + ".txt")).write_text("working\n", encoding="utf-8")
    place = str(repo) + "|main"

    def bash(key, command, title="Session " + "x"):
        return connect.auto_claim(root, key, {"tool_name": "Bash", "tool_input": {"command": command}, "cwd": str(repo)}, place, title)

    # Rozpoznání id: data nejsou úkol, čísla i kroky plánu dostanou jméno repa.
    check(connect.repo_name(str(repo)) == "gothelp", "jméno repa z origin: " + connect.repo_name(str(repo)))
    check(connect.step_ids("integrace-2026-12-11", "gothelp") == [], "datum ve větvi bráno jako úkol")
    check(connect.step_ids("fix/123-hledani", "gothelp", True) == ["gothelp#123"], "číslo z větve")
    check(connect.step_ids("Hledání: jeden seznam (#123, K1)", "web") == ["web#123", "web:K1"], "commit s číslem a krokem")
    check(connect.step_ids("UTF-8 v tests/1234/x-555 a G2 mimo závorku", "web") == [], "falešné id z volného textu")
    check(connect.claim_source("git status") is None and connect.claim_source("ls") is None, "nezměnový příkaz zabírá")
    check(connect.claim_source("git worktree add ../wt -b ukol-1400 origin/main") == ("ukol-1400", "ukol-1400"), "větev z worktree add")
    check(connect.claim_source("git checkout -b fix/123-x && git push")[1] == "fix/123-x", "větev z checkout -b")

    # Jen první řádek zprávy a název PR; zmínky v těle a v popisu nejsou práce (quest:100).
    source = lambda command: (connect.claim_source(command) or (None,))[0]
    check(source('git commit -m "Hledání (#123)" -m "navazuje na #128"') == "Hledání (#123)", "tělo commitu")
    check(source("git add -A && git commit -q -F - <<'EOF'\nOprava (#5123)\n\nviz #128\nEOF\ngit push") == "Oprava (#5123)", "commit -F -")
    check(source("git commit -am \"$(cat <<'EOF'\nOprava „a“ it's (#123)\n\nviz PR #128\nEOF\n)\"") == "Oprava „a“ it's (#123)", "commit z bloku")
    check(source('git push && gh pr create --title "Hledání (#123)" --body "viz (PR #128)"') == "Hledání (#123)", "popis PR")
    check(source("gh pr create \\\n --body-file x.md \\\n --title 'Hledání #123'") == "Hledání #123", "PR na více řádků")
    check(source('git commit -m "A (#123)"; gh pr create -t "B (#124)" -b "#125"') == "A (#123)\nB (#124)", "commit i PR")
    check(source("git commit --amend --no-edit") == "", "commit bez zprávy")
    # Zadání workera jen mluví o gitu: koordinátor jeho krok nezabere (quest:197).
    check(source("connect.py worker w-a <<'EOF'\nudělej quest:195, git worktree add -b x; git commit -m \"(quest:195)\"\nEOF") is None, "zadání workera v bloku")
    check(source("connect.py worker w-a 'quest:195: na konci git commit -m x a gh pr create'") is None, "zadání workera v uvozovkách")

    # Session A commituje → krok je její (větev přebírá z place).
    check(bash(a, 'git commit -m "Hledání (#123)"', "Hledání A") is None, "vlastní zabrání varovalo")
    rows = connect.read_claims()
    check(len(rows) == 1 and rows[0][0] == "gothelp#123" and rows[0][1] == a[:8] and rows[0][3] == "main", "zabrání A: " + repr(rows))
    check(bash(a, 'git commit -m "dál #123"', "Hledání A") is None and len(connect.read_claims()) == 1, "opakovaný commit A přidal řádek")

    # Session B na tomtéž: varování s dohodou, jen jednou; B krok nedostane.
    told = bash(b, "git checkout -b fix/123-jinak")
    check(told and "DOMLUVTE" in told and "Hledání A" in told and "SendMessage" in told, "srážka nevarovala: " + str(told))
    check(bash(b, 'git commit -m "#123 dál"') is None, "varování se opakuje")
    check(connect.read_claims()[0][1] == a[:8], "B přebrala krok A")

    # Zadání zmíní číslo, které drží jiná živá session.
    note = connect.prompt_claims(root, b, "podívej se na #123 a #99")
    check(note and "gothelp#123" in note, "zadání se zmínkou nevarovalo")
    check(connect.prompt_claims(root, a, "#123") is None, "vlastní krok hlášen jako cizí")
    # „Běží ta session?“ prochází most na disku Windows: ptát se jen u kroků, které zadání zmiňuje (quest:241, limit hooku 5 s).
    asked, real = [], connect.claim_alive
    connect.claim_alive = lambda where, owner: asked.append(owner) or real(where, owner)
    connect.prompt_claims(root, b, "podívej se na #99999")
    connect.claim_alive = real
    check(not asked, "živost se zjišťuje i u kroků, které zadání nezmiňuje")

    # Výpůjčka: A se 13 h nepohnula → neběží, C dostane „naváž na větev a převezmi“.
    old = time.time() - 13 * 3600
    os.utime(root / ("session-" + a + ".txt"), (old, old))
    check(not connect.claim_alive(root, a[:8]), "výpůjčka nevypršela")
    told = bash(c, 'git commit -m "#123"')
    check(told and "neběží" in told and "--prevzit" in told, "opuštěný krok: " + str(told))
    check(connect.prompt_claims(root, b, "#123") is None, "opuštěný krok hlášen jako živý")

    # Režim varovat: nový krok se nezapíše; vypnuto: nic.
    (root.parent / "navazovani.txt").write_text("zabirani = varovat\n", encoding="utf-8")
    bash(b, 'git commit -m "#2001"')
    check(not any(r[0] == "gothelp#2001" for r in connect.read_claims()), "varovat zabral krok")
    (root.parent / "navazovani.txt").write_text("zabirani = vypnuto\n", encoding="utf-8")
    check(bash(c, 'git commit -m "#123"') is None, "vypnuto varovalo")
    (root.parent / "navazovani.txt").write_text("zabirani = zabirat\n", encoding="utf-8")

    # Řetěz: krok dílu 1 (A) přejde na nástupce C.
    chain = home / ".gothelper" / "retezy" / "r1"
    chain.mkdir(parents=True)
    (chain / "dily.tsv").write_text("1\t" + a[:8] + "\t2026-12-11 13:37\tA\n2\t" + c[:8] + "\t2026-12-11 14:00\t\n", encoding="utf-8")
    connect.chain_claims(root, c, chain)
    check(connect.read_claims()[0][1] == c[:8], "řetěz nepředal krok")

    # Hotový krok: kdo ho znovu commituje, dostane upozornění.
    connect.release_step(root, "gothelp#123", True)
    told = bash(a, 'git commit -m "#123 znovu"')
    check(told and "HOTOVÝ" in told, "hotový krok bez upozornění")
    check((home / ".gothelper" / "zabrane.log").exists(), "chybí záznam")

    # Nápověda ani přepínač místo id kroku nesmí založit zámek (23. 12. 2026: v registru ležel krok „--help“).
    before = connect.read_claims()
    env = dict(os.environ, LOCALAPPDATA=str(tmp))
    for args, code in ((["zabrat", "--help"], 0), (["uvolnit", "-h"], 0), (["zabrat", "G4", "--help"], 0), (["--help"], 0),
                       (["install-app", "--help"], 0), (["zabrat", "--vetev", "x"], 1)):
        done = subprocess.run(["python3", str(here / "connector" / "connect.py"), *args], capture_output=True, text=True, env=env,
                              cwd=str(tmp))
        check(done.returncode == code and "zabrat KROK" in done.stdout + done.stderr, " ".join(args) + ": " + done.stdout + done.stderr)
    check(connect.read_claims() == before, "nápověda založila zámek")
    check(not (tmp / "--help").exists(), "install-app --help vzal přepínač jako složku")

print("ZABIRANI-OK")
