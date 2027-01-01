"""Kontrola pohledu zvenčí (connector/jinak.py) s falešným claude, bez Abyssy, webu a tokenů.
Spuštění: python3 tests/jinak_check.py  → JINAK-OK. Nic mimo dočasnou složku nemění."""
import importlib.util
import io
import json
import os
import subprocess
import sys
import tempfile
from contextlib import redirect_stdout
from pathlib import Path
from unittest.mock import patch

here = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
spec.loader.exec_module(connect)
jinak = connect.jinak_module()
TASK = "Potřebujeme párovat duplicitní záznamy o knihách, asi dva miliony řádků, jednou denně, udržuje to jeden člověk."


def check(ok, what):
    if not ok:
        raise SystemExit("jinak_check: " + what)


def way(name, *sources):
    return {**{field: name + "-" + field for field in jinak.WAY}, "nazev": name, "zdroje": list(sources)}


with tempfile.TemporaryDirectory() as tmp, patch.object(Path, "home", return_value=Path(tmp)), patch.dict(os.environ):
    tmp = Path(tmp)
    root, repo = tmp / "data" / "most", tmp / "repo"
    root.mkdir(parents=True)
    repo.mkdir()
    git = ["git", "-C", str(repo), "-c", "user.name=t", "-c", "user.email=t@t"]
    subprocess.run([*git, "init", "-q"], check=True)
    os.environ["CLAUDE_CONFIG_DIR"] = str(tmp / ".claude-b")
    (repo / "a.py").write_text("def paruj(a, b):\n    return a == b\n")

    # Falešný claude: podle nástrojů pozná krok, uloží, co dostal, a vrátí připravenou odpověď.
    fake = tmp / "claude"
    fake.write_text("#!" + sys.executable + "\nimport json,os,sys\nb=" + repr(str(tmp)) + "\n"
                    "k='web' if 'WebSearch,WebFetch' in sys.argv else 'kod'\n"
                    "json.dump([sys.argv[1:],sys.stdin.read(),os.getcwd(),os.listdir('.'),os.environ.get('CLAUDE_CONFIG_DIR')],open(b+'/dostal-'+k+'.json','w'))\n"
                    "print(open(b+'/odpoved-'+k+'.json').read())\n")
    fake.chmod(0o755)

    def answer(step, data, error=False):
        (tmp / ("odpoved-" + step + ".json")).write_text(json.dumps({"is_error": error, "result": "limit", "structured_output": data,
                                                                     "usage": {"input_tokens": 50, "output_tokens": 10}}))

    def run(task=TASK, *args):
        """(výstup, chyba) příkazu `connect.py jinak…`"""
        out = io.StringIO()
        try:
            with patch.object(connect, "claude_cli", return_value=str(fake)), patch.object(sys, "stdin", io.StringIO(task)), redirect_stdout(out):
                connect.jinak_run(root, list(args) or ["jinak", str(repo)])
        except SystemExit as error:
            return out.getvalue(), str(error)
        return out.getvalue(), ""

    compare = {"verdikt": "zkusit", "cesta": "Knihovna A", **{name: "text-" + name for name in jinak.COMPARISON},
               "doklady": [{"soubor": "a.py", "citace": "return a == b"}, {"soubor": "a.py", "citace": "vymyšlený řádek"}]}
    answer("web", {"smer": "Obor jde k A.", "cesty": [way("Knihovna A", "https://example.com/a"), way("Bez zdroje", "slyšel jsem")]})
    answer("kod", compare)
    config = root.parent / "jinak.txt"

    # 1. Věta na začátku session podle režimu. Výchozí jen nabízí, tokeny bez svolení uživatele neutrácí.
    check("nabídni" in jinak.start_note(root) and config.exists(), "výchozí režim")
    config.write_text("rezim = provadet\ndenne = 2\nzakazana = Firma Jana, acme\n")
    check("spusť sám" in jinak.start_note(root), "režim provadet")

    # 2. Rešerše nevidí kód, porovnání nemá web, neověřené věci vypadnou.
    secret = "ghp_" + "aB3" * 12
    text, error = run(TASK + " " + secret)
    check(not error and "zkusit na malém" in text and "https://example.com/a" in text, "zpráva: " + error)
    check("### Bez zdroje" not in text, "cesta bez zdroje se má zahodit")
    check("return a == b" in text and "vymyšlený řádek" not in text and "Vyřazeno dokladů, které v kódu nejsou: 1" in text, "doklady")
    args, prompt, cwd, files, account = json.loads((tmp / "dostal-web.json").read_text())
    check(files == [] and str(repo) not in prompt + cwd + " ".join(args) and "paruj" not in prompt, "slepá rešerše vidí repo")
    check("--safe-mode" in args and args[args.index("--tools") + 1] == "WebSearch,WebFetch" == args[args.index("--allowedTools") + 1], "nástroje rešerše")
    check(secret not in prompt and account == str(tmp / ".claude-b"), "tajemství nebo cizí účet")
    args, prompt, cwd, files, _ = json.loads((tmp / "dostal-kod.json").read_text())
    check(cwd == str(repo) and args[args.index("--tools") + 1] == "Read,Grep,Glob" and "--allowedTools" not in args, "porovnání smí jen číst v repu")
    check("Knihovna A" in prompt and "(žádné)" in prompt, "porovnání nedostalo rešerši")
    ident = jinak.rows()[-1]["beh"]
    check((jinak.folder() / (ident + ".md")).read_text(encoding="utf-8") in text, "uložená zpráva")

    # 3. Verdikt člověka: platí poslední a další porovnání ho dostane.
    check(run("", "jinak-verdikt", ident, "asi", "x")[1] and run("", "jinak-verdikt", "nic", "bereme", "x")[1] and run("", "jinak-verdikt", ident, "bereme", " ")[1],
          "neplatný verdikt prošel")
    run("", "jinak-verdikt", ident, "bereme", "první dojem")
    run("", "jinak-verdikt", ident, "zatim-ne", "stačí nám dnešní stav")
    check("bereme nebo zkusit: 0" in run("", "jinak-prehled")[0], "platí poslední verdikt")
    subprocess.run([*git, "commit", "-q", "--allow-empty", "-m", "start"], check=True)
    subprocess.run([*git, "worktree", "add", "-q", str(tmp / "wt")], check=True, capture_output=True)
    check("stačí nám dnešní stav" in str(jinak.past_verdicts(str(tmp / "wt"))), "verdikt nevidí jiná worktree téhož projektu")
    check(jinak.past_verdicts("/jine/repo") == [], "verdikty cizího repa")

    # 4. Co běh zastaví ještě před utracením tokenů.
    (tmp / "dostal-web.json").unlink()
    check("zakázaná slova: acme" in run(TASK + " Pro ACME.")[1], "zakázané slovo")
    check("80 až" in run("krátké")[1], "krátký popis")
    limits = root / ("limits-" + connect.account_slug(tmp / ".claude-b") + ".txt")
    limits.write_text("100\n99999999999\n0\n0\n")
    check("vyčerpaný limit" in run()[1], "vyčerpaný účet")
    limits.unlink()
    check(not (tmp / "dostal-web.json").exists(), "zastavený běh přesto volal claude")

    # 5. Chyba se počítá do stropu, rešerše bez zdrojů neprojde.
    answer("web", {"smer": "", "cesty": [way("Bez zdroje", "nic")]})
    check("žádnou cestu se zdrojem" in run()[1], "rešerše bez zdrojů")
    check("strop 2" in run()[1], "denní strop počítá i nepovedené")
    config.write_text("rezim = provadet\ndenne = 9\n")
    answer("web", {"smer": "s", "cesty": [way("B", "https://example.com/b")]})
    check(not run()[1] and "stačí nám dnešní stav" in json.loads((tmp / "dostal-kod.json").read_text())[1], "dřívější verdikt nedošel")
    answer("kod", None, error=True)
    check("limit" in run()[1], "chyba claude")
    config.write_text("rezim = vypnuto\n")
    check("vypnutý" in run()[1] and jinak.start_note(root) == "", "vypínač")
print("JINAK-OK")
