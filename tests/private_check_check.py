"""Pojistky veřejného repa (docs/verejne-pojistky.md): hook před commitem (tools/git-hooks/pre-commit) zastaví commit
s testovacím tajemstvím i s testovacím jménem ze soukromého seznamu, čistý commit pustí; tools/private_check.py
najde jméno v souborech i ve zprávě commitu, nevypíše ho, bez seznamu projde s upozorněním; doctor hlásí stav seznamu.
Spuštění: python3 tests/private_check_check.py → PRIVATE-OK. Běží v dočasné složce (vlastní git repo a most), nic
jiného nemění. Bez gitleaks se část s tajemstvím přeskočí.
"""
import importlib.util
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent
CHECK = here / "tools" / "private_check.py"
NAME = "Zdislava Testovací"          # vymyšlené jméno, které se „nesmí“ zveřejnit
PATTERNS = "# testovací seznam\n" + r"Zdislava\s+Testovac" + "\nfirma-xyz\\.cz\n"


def check(ok, what):
    if not ok:
        raise SystemExit("private_check_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    repo, root = tmp / "repo", tmp / "Gothelper" / "bridge"
    root.mkdir(parents=True)
    (tmp / "Gothelper" / "profil").mkdir()
    env = dict(os.environ, GOTHELPER_BRIDGE_DIR=str(root), GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@t.example",
               GIT_COMMITTER_NAME="t", GIT_COMMITTER_EMAIL="t@t.example")
    for key in ("PRIVATE_PATTERNS", "PRIVATE_PATTERNS_FILE", "GITHUB_ACTIONS"):
        env.pop(key, None)

    def git(*args, ok=True):
        result = subprocess.run(["git", "-C", str(repo), *args], capture_output=True, text=True, env=env)
        check(result.returncode == 0 or not ok, "git " + " ".join(args) + ": " + result.stderr)
        return result

    def scan(*args, extra=None):
        return subprocess.run([sys.executable, str(CHECK), "--repo", str(repo), *args], capture_output=True, text=True,
                              env=dict(env, **(extra or {})))

    subprocess.run(["git", "init", "-q", "-b", "main", str(repo)], check=True)
    shutil.copy(here / ".gitleaks.toml", repo / ".gitleaks.toml")
    git("config", "core.hooksPath", str(here / "tools" / "git-hooks"))   # hook z tohoto repa, jako po zapnutí v klonu
    (repo / "README.md").write_text("Návod: cesta ~/gothelp, příklad /home/user/a a C:\\Users\\Uzivatel, adresa info@example.com\n",
                                    encoding="utf-8")
    git("add", "-A")

    # 1) Bez seznamu: čisté repo projde, ale s upozorněním.
    result = scan()
    check(result.returncode == 0 and "UPOZORNĚNÍ" in result.stderr, "bez seznamu má projít s upozorněním: " + result.stderr)
    git("commit", "-qm", "init")

    # 2) Seznam v profilu (lokální cesta): čisté repo projde, doctor ho vidí.
    profile = tmp / "Gothelper" / "profil" / "verejne-vzory.txt"
    profile.write_text(PATTERNS, encoding="utf-8")
    result = scan()
    check(result.returncode == 0 and "2 osobních vzorů" in result.stdout, "čisté repo se seznamem má projít: " + result.stdout + result.stderr)

    # 3) Jméno ze seznamu v novém souboru: hook commit zastaví a jméno nevypíše.
    (repo / "notes.md").write_text("Napsal " + NAME + ".\n", encoding="utf-8")
    git("add", "notes.md")
    result = git("commit", "-qm", "poznamka", ok=False)
    check(result.returncode != 0 and "notes.md:1 – osobní vzor č. 1" in result.stderr, "hook má zastavit jméno: " + result.stderr)
    check("Zdislava" not in result.stdout + result.stderr, "nález nesmí vypsat samotné jméno")
    # Stejně v CI: seznam z proměnné PRIVATE_PATTERNS (GitHub secret), celé soubory.
    result = scan(extra={"PRIVATE_PATTERNS": PATTERNS, "GITHUB_ACTIONS": "true"})
    check(result.returncode == 1 and "notes.md:1 – osobní vzor č. 1" in result.stderr, "CI má najít jméno: " + result.stderr)
    git("rm", "-q", "--cached", "notes.md")
    (repo / "notes.md").unlink()

    # 4) Obecné vzory: cesta s uživatelským jménem a skutečný e-mail (i bez seznamu).
    # Složené po částech, ať tenhle soubor sám kontrolou projde.
    (repo / "conf.py").write_text('P = "/ho' + 'me/zdislava/x"\nM = "zdislava' + '@firma-abc.cz"\nOK = "x@example.com"\n', encoding="utf-8")
    git("add", "conf.py")
    result = scan("--staged", extra={"PRIVATE_PATTERNS_FILE": str(tmp / "nic.txt")})
    check(result.returncode == 1 and "conf.py:1 – cesta /home/<jméno>" in result.stderr and "conf.py:2 – e-mailová adresa" in result.stderr
          and "conf.py:3" not in result.stderr, "obecné vzory: " + result.stderr)
    git("rm", "-q", "--cached", "conf.py")
    (repo / "conf.py").unlink()

    # 5) Jméno ve zprávě commitu (commit s --no-verify, jako by hook nebyl zapnutý): CI ho najde v rozmezí commitů.
    (repo / "a.txt").write_text("a\n")
    git("add", "a.txt")
    git("commit", "-q", "--no-verify", "-m", "Opraveno podle " + NAME)
    result = scan("--commits", "HEAD~1..HEAD", extra={"PRIVATE_PATTERNS": PATTERNS})
    check(result.returncode == 1 and "zpráva:1 – osobní vzor č. 1" in result.stderr, "jméno ve zprávě commitu: " + result.stderr)
    result = scan("--commits", "HEAD~1", extra={"PRIVATE_PATTERNS": PATTERNS})
    check(result.returncode == 0, "čistý commit má projít: " + result.stderr)

    # 6) Rozbitý vzor v seznamu = chyba (jinak by se tiše nepoužil).
    result = scan(extra={"PRIVATE_PATTERNS": "Zdislava(\n"})
    check(result.returncode == 2 and "řádku 1" in result.stderr, "neplatný vzor: " + result.stderr)

    # 7) Testovací tajemství: hook (gitleaks) commit zastaví; čistý commit projde.
    gitleaks = shutil.which("gitleaks") or str(Path.home() / ".local" / "bin" / "gitleaks")
    if Path(gitleaks).exists():
        (repo / "key.py").write_text('k = "' + "ghp_" + "A1b2C3d4E5f6G7h8I9j0K1l2M3n4O5p6Q7r8" + '"\n')
        git("add", "key.py")
        result = git("commit", "-qm", "klic", ok=False)
        check(result.returncode != 0 and "leaks found: 1" in result.stdout + result.stderr, "hook má zastavit tajemství: " + result.stdout + result.stderr)
        git("rm", "-q", "--cached", "key.py")
        (repo / "key.py").unlink()
        secrets = "tajemství zastaveno"
    else:
        secrets = "bez gitleaks: tajemství přeskočeno"
    (repo / "b.txt").write_text("čisté\n", encoding="utf-8")
    git("add", "b.txt")
    git("commit", "-qm", "ciste")

    # 8) Doctor: seznam nastavený / chybí / rozbitý.
    os.environ["GOTHELPER_BRIDGE_DIR"] = str(root)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    c = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(c)

    def doctor():
        out = []
        c.doctor_private(lambda ok, text: out.append((ok, text)), root)
        return out[0]

    check(doctor() == (True, "seznam osobních vzorů: 2 vzorů"), "doctor se seznamem: " + str(doctor()))
    profile.write_text("ok\n(rozbite\n", encoding="utf-8")
    check(doctor()[0] is False and "řádku 2" in doctor()[1], "doctor s rozbitým vzorem: " + str(doctor()))
    profile.unlink()
    check(doctor()[0] is None and "chybí" in doctor()[1], "doctor bez seznamu: " + str(doctor()))

print("PRIVATE-OK (" + secrets + ")")
