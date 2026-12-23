"""Kontrola skeptika (connector/skeptik.py) s falešným claude, bez Abyssy a bez tokenů.
Spuštění: python3 tests/skeptik_check.py  → SKEPTIK-OK. Nic mimo dočasnou složku nemění."""
import importlib.util
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path
from unittest.mock import patch

here = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
spec.loader.exec_module(connect)
skeptik = connect.skeptik_module()


def check(ok, what):
    if not ok:
        raise SystemExit("skeptik_check: " + what)


def git(folder, *args):
    subprocess.run(["git", "-C", str(folder), "-c", "user.name=t", "-c", "user.email=t@t", *args], check=True, capture_output=True)


def finding(quote, file="a.py"):
    return {"nadpis": "Dělení nulou", "soubor": file, "radek": 1, "citace": quote, "scenar": "n = 0\tpád\ndruhý řádek",
            "dopad": "C:\\nic", "zavaznost": "vysoká"}


with tempfile.TemporaryDirectory() as tmp, patch.object(Path, "home", return_value=Path(tmp)), patch.dict(os.environ):
    tmp = Path(tmp)
    root = tmp / "data" / "most"
    root.mkdir(parents=True)
    os.environ["GOTHELPER_BRIDGE_DIR"] = str(root)
    os.environ["CLAUDE_CONFIG_DIR"] = "/cizi-ucet"
    repo = tmp / "repo"
    repo.mkdir()
    git(repo, "init", "-q", "-b", "main")
    (repo / "a.py").write_text("x = 1\n")
    git(repo, "add", ".")
    git(repo, "commit", "-q", "-m", "start")
    key = "a" * 32
    connect.note_base(root, key, "UserPromptSubmit", {"cwd": str(repo)})
    secret = "ghp_" + "aB3" * 12
    (repo / "a.py").write_text("y = 1   / n\ntoken = '" + secret + "'\n")
    (tmp / "mimo.py").write_text("tajny_radek = 1\n")
    transcript = tmp / "prepis.jsonl"
    transcript.write_text("\n".join(json.dumps(r) for r in [
        {"type": "user", "message": {"content": "Spočítej podíl <system-reminder>pravidla</system-reminder>"}},
        {"type": "user", "isMeta": True, "message": {"content": "META"}},
        {"type": "assistant", "message": {"content": [{"type": "text", "text": "Mám to udělat?"}]}},
        {"type": "user", "message": {"content": "ano"}},
        {"type": "assistant", "message": {"content": [{"type": "text", "text": "Hotovo, ověřeno."}]}}]) + "\n")
    lines = ["idle", "", "repo", "", "1", str(repo), "uuid", "Ubuntu", str(transcript), "", "", str(tmp / ".claude-b"), ""]
    session = root / ("session-" + key + ".txt")
    session.write_text("\n".join(lines))

    # Falešný claude uloží, co dostal, a vrátí připravenou odpověď.
    fake = tmp / "claude"
    fake.write_text("#!" + sys.executable + "\nimport json,os,sys\nb=" + repr(str(tmp)) + "\n"
                    "json.dump([sys.argv[1:],sys.stdin.read(),os.getcwd(),os.environ.get('CLAUDE_CONFIG_DIR')],open(b+'/dostal.json','w'))\n"
                    "print(open(b+'/odpoved.json').read())\n")
    fake.chmod(0o755)

    def run(found, error=False):
        (tmp / "odpoved.json").write_text(json.dumps({"is_error": error, "result": "limit", "usage": {"input_tokens": 100, "output_tokens": 20,
            "cache_read_input_tokens": 7}, "structured_output": {"nalezy": found, "zaver": "Prošel jsem a.py."}}))
        with patch.object(connect, "claude_cli", return_value=str(fake)), patch.object(sys, "stdout") as out:
            connect.skeptik_run(root, key)
        return out.buffer.write.call_args[0][0].decode("utf-8")

    text = run([finding("y = 1 / n"), finding("tohle v kódu není"), finding("tajny_radek = 1", "../mimo.py")])
    if sys.argv[1:2] == ["--dump"]:
        Path(sys.argv[2]).write_text(text, encoding="utf-8")
    rows = [line.split("\t") for line in text.splitlines()]
    check([r[0] for r in rows] == ["@beh", "@nalez"], "zůstat má jen nález s doloženou citací: " + text)
    check(rows[0][3] == "120" and rows[0][4] == "2", "tokeny a počet vyřazených")
    check(len(rows[1]) == 9 and rows[1][7] == "n = 0 pád\\ndruhý řádek" and rows[1][8] == "C:\\\\nic", "převod tabulátoru, řádku a lomítka")
    args, prompt, cwd, account = json.loads((tmp / "dostal.json").read_text())
    check(args[args.index("--tools") + 1] == "Read,Grep,Glob" and "--safe-mode" in args, "jen čtení a bez hooků")
    check(cwd == str(repo) and account == str(tmp / ".claude-b"), "složka a účet kontrolované session")
    check("Spočítej podíl" in prompt and "\nano" in prompt and "Hotovo, ověřeno." in prompt and "+y = 1   / n" in prompt, "zadání, závěr, diff")
    check("META" not in prompt and "pravidla</" not in prompt and secret not in prompt, "nic navíc a žádné tajemství")

    ident = rows[0][1]
    skeptik.mark(ident, "1", "skutecna")
    skeptik.mark(ident, "1", "plana")
    check("skutečných 0 · planých 1 · bez verdiktu 0" in skeptik.summary(), "platí poslední verdikt")
    for bad in ((ident, "2", "plana"), (ident, "1", "asi"), ("nic", "1", "plana")):
        try:
            skeptik.mark(*bad)
        except ValueError:
            continue
        check(False, "neplatný verdikt prošel: " + str(bad))

    check(run([], error=True).startswith("@chyba\tKontrola selhala: limit"), "chyba claude")
    check("nepovedených 1" in skeptik.summary(), "chyba v přehledu")
    config = root.parent / "skeptik.txt"
    config.write_text("denne = 2\n")
    check("strop 2" in run([]), "denní strop počítá i nepovedené")
    config.write_text("vypnuto\n")
    check("vypnutý" in run([]), "vypínač")
    config.write_text("denne = 50\n")
    limits = root / ("limits-" + connect.account_slug(tmp / ".claude-b") + ".txt")
    limits.write_text("100\n99999999999\n0\n0\n")
    check("vyčerpaný limit" in run([]), "vyčerpaný účet")
    limits.unlink()
    git(repo, "checkout", "-q", "a.py")
    check("nic nezměnila" in run([]), "beze změn")

    # Vyhodnocení pokusu: 10 kontrol, 3 se skutečnou chybou, 1 planý.
    skeptik.log_path().unlink()
    for i in range(10):
        skeptik.log({"druh": "beh", "beh": str(i), "nalezy": [{}] if i < 4 else [], "vyrazeno": 0, "tokeny": 10, "tokeny_cache": 0, "sekund": 1})
    check("doplň verdikty" in skeptik.summary(), "chybí verdikty")
    for i in range(4):
        skeptik.mark(str(i), 1, "skutecna" if i < 3 else "plana")
    check("Pokus: vyplatí se" in skeptik.summary(), "3 z 10")
    skeptik.mark("2", 1, "plana")
    check("nevyplatí se" in skeptik.summary(), "2 z 10")
print("SKEPTIK-OK")
