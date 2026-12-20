"""Kontrola osobních údajů před zveřejněním: projde soubory v gitu a hledá, co do veřejného repa nepatří – jména lidí,
firem a adresy ze soukromého seznamu a k tomu obecné stopy (cesta /home/<jméno>, C:\\Users\\<jméno>, skutečný e-mail).
Tajemství (klíče, tokeny) hlídá zvlášť gitleaks; tahle kontrola je jeho dvojče pro osobní údaje (docs/verejne-pojistky.md).

Proč soukromý seznam: kdyby seznam jmen ležel v repu, sám by je prozradil. Bere se proto odjinud, v tomto pořadí:
  1. proměnná PRIVATE_PATTERNS (text seznamu; v GitHub Actions z GitHub secretu stejného jména),
  2. proměnná PRIVATE_PATTERNS_FILE (cesta k souboru),
  3. soubor verejne-vzory.txt v osobním profilu Abyssy (%LOCALAPPDATA%\\Gothelper\\profil, viz connect.py profile_dir).
Jeden řádek = jeden vzor (regulární výraz, bez ohledu na velikost písmen), # = poznámka. Bez seznamu kontrola projde
s upozorněním a hlídá jen obecné vzory.

Nálezy se vypisují jen jako „soubor:řádek – druh“, nikdy samotný text: výpis z CI je u veřejného repa veřejný.

Spuštění (z kořene repa):
  python3 tools/private_check.py               všechny soubory v gitu (tak to dělá CI)
  python3 tools/private_check.py --staged      jen přidané řádky v připraveném commitu (hook před commitem)
  python3 tools/private_check.py --commits A..B   zprávy a přidané řádky commitů v rozmezí (CI u PR a pushe)
Výsledek: 0 = čisto, 1 = nález, 2 = rozbitý seznam vzorů.

Planý poplach v obecných vzorech (vymyšlená adresa v testu): přidej úzký vzor do tools/private-allow.txt.
"""
import argparse
import importlib.util
import os
import re
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO_CODE = HERE.parent
ALLOW_FILE = HERE / "private-allow.txt"

# Obecné vzory: nic neprozradí, a přesto chytí nejčastější únik – cestu s uživatelským jménem a skutečnou e-mailovou adresu.
# Zástupná jména (user, uzivatel, x…) projdou, ta se v návodech a testech píšou schválně.
PLACEHOLDER = r"(?:user|users|uzivatel|username|me|ja|x|runner|runneradmin|public|default)\b"
GENERIC = [
    ("cesta /home/<jméno>", re.compile(r"/home/(?!" + PLACEHOLDER + r")[A-Za-z_][\w.-]*", re.IGNORECASE)),
    ("cesta Users\\<jméno>", re.compile(r"(?:\b[A-Za-z]:[\\/]+|/mnt/[a-z]/)Users[\\/]+(?!" + PLACEHOLDER + r")[A-Za-z_][\w.-]*",
                                        re.IGNORECASE)),
    ("e-mailová adresa", re.compile(r"[\w.%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}")),
]
# Adresy, které nikoho neprozradí: vyhrazené domény pro příklady (RFC 2606) a obecné adresy služeb.
SAFE_EMAIL = re.compile(r"@(?:[\w-]+\.)*(?:example(?:\.[a-z]+)?|[\w-]+\.(?:example|test|invalid|localhost))$"
                        r"|^noreply@anthropic\.com$|@users\.noreply\.github\.com$|^git@github\.com$", re.IGNORECASE)
MAX_SIZE = 2_000_000


def load_connect():
    """connect.py ze stejného repa: odtud se bere název souboru se seznamem a cesta k profilu (jedno místo pravdy)."""
    spec = importlib.util.spec_from_file_location("connect", REPO_CODE / "connector" / "connect.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def pattern_source(connect):
    """(text seznamu, odkud je) nebo ("", None), když seznam není nastavený."""
    if os.environ.get("PRIVATE_PATTERNS", "").strip():
        return os.environ["PRIVATE_PATTERNS"], "proměnná PRIVATE_PATTERNS"
    if os.environ.get("PRIVATE_PATTERNS_FILE"):
        path = Path(os.environ["PRIVATE_PATTERNS_FILE"])
        return (path.read_text(encoding="utf-8-sig"), str(path)) if path.exists() else ("", None)
    if os.environ.get("GITHUB_ACTIONS"):
        return "", None  # v CI profil není; hledat ho přes Windows by jen zdrželo
    try:
        path = connect.profile_dir(connect.shared()) / connect.PRIVATE_PATTERNS_FILE
    except Exception:  # bez Windows/Abyssy (jiný počítač, CI) se profil najít nedá – to není chyba
        return "", None
    return (path.read_text(encoding="utf-8-sig"), str(path)) if path.exists() else ("", None)


def allowed(text, allow):
    return any(pattern.search(text) for pattern in allow)


def findings_in(text, private, allow):
    """Druhy nálezů v jednom řádku (bez samotného textu)."""
    kinds = ["osobní vzor č. " + str(number) for number, pattern in private if pattern.search(text)]
    for name, pattern in GENERIC:
        for match in pattern.finditer(text):
            found = match.group(0)
            if name == "e-mailová adresa" and SAFE_EMAIL.search(found):
                continue
            if not allowed(found, allow):
                kinds.append(name)
                break
    return kinds


def git(*args, cwd):
    return subprocess.run(["git", *args], capture_output=True, cwd=cwd, check=True).stdout


def read_text(data):
    """Bajty → text; binární soubor (obrázek, exe) a obří soubor se přeskočí."""
    if len(data) > MAX_SIZE or b"\0" in data[:8192]:
        return None
    return data.decode("utf-8", errors="ignore")


def added_lines(diff):
    """Výstup git diff -U0 → (soubor, číslo řádku, text) pro každý přidaný řádek."""
    path, number = None, 0
    for row in diff.splitlines():
        if row.startswith("+++ "):
            path = row[6:] if row.startswith("+++ b/") else None
        elif row.startswith("@@"):
            hunk = re.search(r"\+(\d+)", row)
            number = int(hunk.group(1)) if hunk else 0
        elif row.startswith("+") and path:
            yield path, number, row[1:]
            number += 1


def scan_tree(repo, private, allow):
    out = []
    for name in git("ls-files", "-z", cwd=repo).decode("utf-8", errors="replace").split("\0"):
        file = repo / name
        if not name or not file.is_file():
            continue
        text = read_text(file.read_bytes())
        for number, row in enumerate((text or "").splitlines(), 1):
            out += [name + ":" + str(number) + " – " + kind for kind in findings_in(row, private, allow)]
    return out


def scan_diff(diff, prefix, private, allow):
    out = []
    for path, number, row in added_lines(diff):
        out += [prefix + path + ":" + str(number) + " – " + kind for kind in findings_in(row, private, allow)]
    return out


def scan_commits(repo, revs, private, allow):
    out = []
    for sha in git("rev-list", "--no-merges", revs, cwd=repo).decode().split():
        short = "commit " + sha[:9] + " "
        message = git("log", "-1", "--format=%B", sha, cwd=repo).decode("utf-8", errors="ignore")
        for number, row in enumerate(message.splitlines(), 1):
            out += [short + "zpráva:" + str(number) + " – " + kind for kind in findings_in(row, private, allow)]
        diff = git("show", "--format=", "-U0", "--no-color", "--no-ext-diff", sha, cwd=repo).decode("utf-8", errors="ignore")
        out += scan_diff(diff, short, private, allow)
    return out


def warn(text):
    # V GitHub Actions jako žluté upozornění u běhu, jinde obyčejný řádek na chybový výstup.
    print(("::warning::" if os.environ.get("GITHUB_ACTIONS") else "UPOZORNĚNÍ: ") + text, file=sys.stderr)


def main(argv=None):
    parser = argparse.ArgumentParser(description="Kontrola osobních údajů před zveřejněním (viz docs/verejne-pojistky.md).")
    parser.add_argument("--staged", action="store_true", help="jen přidané řádky v připraveném commitu")
    parser.add_argument("--commits", metavar="ROZMEZÍ", help="zprávy a přidané řádky commitů, např. origin/main..HEAD")
    parser.add_argument("--repo", default=".", help="složka repa (výchozí: aktuální)")
    args = parser.parse_args(argv)
    repo = Path(git("rev-parse", "--show-toplevel", cwd=args.repo).decode().strip())

    connect = load_connect()
    text, where = pattern_source(connect)
    patterns, bad = connect.private_patterns(text)
    if bad:
        print("CHYBA: seznam osobních vzorů (" + str(where) + ") má neplatný vzor na řádku " + ", ".join(map(str, bad)), file=sys.stderr)
        return 2
    if not patterns:
        warn("seznam osobních vzorů není nastavený – hlídám jen obecné vzory (docs/verejne-pojistky.md)")
    private = list(enumerate(patterns, 1))
    allow, _ = connect.private_patterns(ALLOW_FILE.read_text(encoding="utf-8") if ALLOW_FILE.exists() else "")

    if args.staged:
        diff = git("diff", "--cached", "-U0", "--no-color", "--no-ext-diff", "--diff-filter=ACMR", cwd=repo).decode("utf-8", errors="ignore")
        found, what = scan_diff(diff, "", private, allow), "připravený commit"
    elif args.commits:
        found, what = scan_commits(repo, args.commits, private, allow), "commity " + args.commits
    else:
        found, what = scan_tree(repo, private, allow), "soubory v gitu"

    if found:
        print("Osobní údaje (" + what + "): " + str(len(found)) + " nálezů. Text se schválně nevypisuje; otevři místo a uprav ho"
              " (jméno → „uživatel“, cesta → ~/…, adresa → …@example.com).", file=sys.stderr)
        for row in found[:200]:
            print("  " + row, file=sys.stderr)
        if len(found) > 200:
            print("  … a dalších " + str(len(found) - 200), file=sys.stderr)
        return 1
    print("OK: osobní údaje – " + what + " čisté (" + str(len(patterns)) + " osobních vzorů" + (" z " + where if where else "") + ")")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except subprocess.CalledProcessError as error:  # rozmezí commitů neexistuje, složka není repo…
        print("CHYBA: git " + " ".join(error.cmd[1:]) + ": " + (error.stderr or b"").decode("utf-8", errors="ignore").strip(), file=sys.stderr)
        sys.exit(2)
