"""Kontrola seznamu účtů Claude pro Abyssu (connector/connect.py: note_accounts, account-login, account-setup --login), bez Abyssy.
Spuštění: python3 tests/accounts_login_check.py  → ACCOUNTS-LOGIN-OK. Běží v dočasné složce (vlastní HOME, most a falešný
`claude`), skutečné účty ani přihlášení nečte a nemění.

Proč (rozhodnutí 9. 12. 2026): chtěl přepnout na osobní účet, ale v nabídce byl jen firemní. ~/.claude byl omylem přihlášený na firemní
(a pak chvíli odhlášený), seznam účtů se obnovoval jen při zadání. Účet teď nezmizí: složka si pamatuje svůj e-mail
a 4. sloupec říká, kdo je v ní přihlášený právě teď."""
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
        raise SystemExit("accounts_login_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, bin_dir = tmp / "most", tmp / "home", tmp / "bin"
    for folder in (root, home, bin_dir):
        folder.mkdir()
    main, info = home / ".claude", home / ".claude-firma"
    main.mkdir()
    info.mkdir()
    (info / ".gothelper-ucet").write_text("info\n", encoding="utf-8")
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root), GOTHELPER_QUIET="1",
               PATH=str(bin_dir) + os.pathsep + os.environ.get("PATH", ""))
    env.pop("CLAUDE_CONFIG_DIR", None)

    def login(config, email):
        """Jako /login: e-mail do .claude.json (výchozí účet v ~/.claude.json), datum konce do .credentials.json."""
        data = {"oauthAccount": {"emailAddress": email}} if email else {}
        (config / ".claude.json" if config != main else home / ".claude.json").write_text(json.dumps(data), encoding="utf-8")
        (config / ".credentials.json").write_text(json.dumps({"claudeAiOauth": {"accessToken": "TAJNY-KLIC", "refreshToken": "TAJNY-KLIC",
                                                                                "refreshTokenExpiresAt": 1799359795134}}), encoding="utf-8")

    def run(*args, stdin=""):
        return subprocess.run([sys.executable, "-I", str(connect)] + list(args), input=stdin, text=True, env=env,
                              cwd=str(tmp), capture_output=True)

    def rows():
        return [line.split("\t") for line in (root / "accounts.txt").read_text(encoding="utf-8").splitlines()]

    # 1. Oba účty přihlášené: složka, e-mail, konec přihlášení (ms), kdo je přihlášený teď.
    login(main, "prvni@example.cz")
    login(info, "info@example.cz")
    check(run("accounts").returncode == 0, "connect.py accounts skončil chybou")
    check(rows() == [[str(main), "prvni@example.cz", "1799359795134", "prvni@example.cz"],
                     [str(info), "info@example.cz", "1799359795134", "info@example.cz"]], "accounts.txt: " + repr(rows()))
    check("TAJNY-KLIC" not in "".join(p.read_text(encoding="utf-8") for p in root.glob("*.txt")), "do mostu se dostal token")

    # 2. Vada z 9. 12.: ~/.claude omylem přihlášený na firemní účet → osobní v seznamu zůstane, 4. sloupec ukáže firemní.
    login(main, "info@example.cz")
    run("accounts")
    check(rows()[0] == [str(main), "prvni@example.cz", "1799359795134", "info@example.cz"], "omylem jiný účet: " + repr(rows()[0]))
    check(rows()[1][1] == "info@example.cz", "druhý účet se změnil: " + repr(rows()[1]))

    # 3. Odhlášený (/logout): e-mail zůstane, přihlášený nikdo. Obnoví se i začátkem session (SessionStart), ne až zadáním.
    login(main, "")
    hook = subprocess.run([sys.executable, "-I", str(connect), "hook", "SessionStart"], input=json.dumps({"session_id": "s1"}),
                          text=True, env=env, cwd=str(tmp), capture_output=True)
    check(hook.returncode == 0, "SessionStart: " + hook.stderr)
    check(rows()[0][1:] == ["prvni@example.cz", "1799359795134", ""], "odhlášený po SessionStart: " + repr(rows()[0]))

    # 3b. Vada ze 17. 12. 2026: server přihlášení odmítl, Claude Code smazal klíče, ale e-mail i datum konce nechal.
    login(main, "prvni@example.cz")
    (main / ".credentials.json").write_text(json.dumps({"claudeAiOauth": {"accessToken": "", "refreshToken": "", "expiresAt": 0,
                                                                          "refreshTokenExpiresAt": 1799359795134}}), encoding="utf-8")
    run("accounts")
    check(rows()[0][1:] == ["prvni@example.cz", "1799359795134", ""], "účet bez klíčů se tváří jako přihlášený: " + repr(rows()[0]))
    login(main, "")

    # 4. Přihlásit znovu: `claude auth login` s e-mailem účtu, ve správné složce; seznam se hned obnoví.
    fake = bin_dir / "claude"
    fake.write_text("#!" + sys.executable + "\n" + """import json, os, sys
from pathlib import Path
home = Path(os.environ["HOME"])
config = Path(os.environ.get("CLAUDE_CONFIG_DIR") or home / ".claude")
assert sys.argv[1:3] == ["auth", "login"], sys.argv
email = sys.argv[sys.argv.index("--email") + 1] if "--email" in sys.argv else "novy@example.cz"
(home / "volani.txt").open("a").write(str(config) + " " + " ".join(sys.argv[1:]) + "\\n")
target = config / ".claude.json" if os.environ.get("CLAUDE_CONFIG_DIR") else home / ".claude.json"
target.write_text(json.dumps({"oauthAccount": {"emailAddress": email}}))
""", encoding="utf-8")
    fake.chmod(0o755)
    result = run("account-login", str(main), stdin="\n")
    check(result.returncode == 0, "account-login: " + result.stdout + result.stderr)
    check((home / "volani.txt").read_text().splitlines()[-1] == str(main) + " auth login --email prvni@example.cz",
          "přihlášení výchozího účtu: " + (home / "volani.txt").read_text())
    check(rows()[0][3] == "prvni@example.cz", "po přihlášení: " + repr(rows()[0]))
    check(run("account-login", str(home / ".claude-cizi"), stdin="\n").returncode != 0, "neznámá složka se nesmí přihlašovat")

    # 5. Přidat účet z Abyssy: account-setup <jméno> --login založí složku a přihlásí ji (bez CLAUDE_CONFIG_DIR jiné složky).
    result = run("account-setup", "test-2", "--login", stdin="\n")
    check(result.returncode == 0, "account-setup --login: " + result.stdout + result.stderr)
    check((home / "volani.txt").read_text().splitlines()[-1] == str(home / ".claude-test-2") + " auth login",
          "přihlášení nového účtu: " + (home / "volani.txt").read_text())
    check([r[0] for r in rows()] == [str(main), str(info), str(home / ".claude-test-2")], "nový účet v seznamu: " + repr(rows()))
    check(rows()[2][3] == "novy@example.cz", "nový účet přihlášený: " + repr(rows()[2]))
    # Společná pravidla pro všechny projekty (~/.claude/rules) má i nový účet, jako odkaz na stejnou složku.
    rules = home / ".claude-test-2" / "rules"
    check(rules.is_symlink() and rules.resolve() == (main / "rules").resolve(), "společná pravidla u nového účtu nejsou odkazem")
    check(run("account-setup", "Spatne Jmeno", "--login", stdin="\n").returncode != 0, "neplatné jméno účtu prošlo")

print("ACCOUNTS-LOGIN-OK")
