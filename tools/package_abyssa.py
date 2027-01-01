"""Build and smoke-test the portable ZIP from a clean Git checkout and a freshly built EXE.

Two variants (decision 20. 12. 2026):
  python tools/package_abyssa.py <version>             public build: only what is in Git (free skins, CC BY 4.0)
  python tools/package_abyssa.py <version> --premium   official build: also Abyssa from GOTHELPER_PREMIUM_DIR
                                                       (or --premium <folder>), LICENSE-ART.md; without the locked characters
For the official build, copy the premium art into the checkout first (tools/premium_art.py install) and only then run
windows/Spustit.cmd /build, so the EXE gets Abyssa's icon.
"""
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parent))
import premium_art

FIXED = {
    "README.md", "ASSETS.md", "START-HERE.md", "START-HERE.cs.md", "windows/ART-CREDITS.txt", "LICENSE", "NOTICE", "LICENSE-ART.md",
    "docs/instalace.md", "docs/prvni-nastaveni.md", "docs/aktualizace.md", "docs/en/updates.md",
    # Anglické návody, na které odkazuje README a START-HERE v balíčku.
    "docs/en/installation.md", "docs/en/first-setup.md", "docs/en/connector.md", "docs/en/messages.md",
    "docs/en/web-panel.md", "docs/en/built-in-terminal.md", "docs/en/desktop-benchmark.md",
    "docs/sqlite-koordinator.md",
    "connector/README.md", "connector/connect.py", "connector/worker_store.py", "connector/academy.py", "connector/observatory.py", "connector/skeptik.py", "connector/jinak.py", "connector/rano.py", "connector/komunita.py", "connector/hlidac_modelu.py", "connector/samohlidani.py", "connector/system.py", "connector/pult.py", "connector/pult_stav.py", "connector/pult_akce.py", "connector/aktualizace.py", "connector/claims_check.py", "connector/memory_check.py", "docs/technology-atlas-catalog.json",
    "connector/messages.py", "connector/mirror.py", "connector/konektory-katalog.md", "connector/konektory-katalog.en.md",
    "connector/skills/koordinator/SKILL.md", "connector/skills/rozhod/SKILL.md", "connector/skills/jinak/SKILL.md",
    "connector/skills/gothelper-nastaveni/SKILL.md", "connector/skills/gothelper-nastaveni/SKILL.en.md",
    "windows/gothelper.ico",
    # Hlas si stáhne až uživatel; licence modelu vyžaduje, aby u toho měl její úplný text (windows/HlasMluvci.cs).
    "windows/licence/supertonic-3-OpenRAIL-M.txt", "docs/hlas.md", "docs/en/voice.md",
}
MEDIA = re.compile(
    r"windows/[\w-]+\.(?:png|ico|wav)|windows/player\.js|"
    r"windows/terminal/[\w-]+\.(?:html|js|css|conf|txt)|"
    r"windows/webovy-pult/[\w-]+\.(?:html|js|css|png|webmanifest|txt)|"
    r"(?:windows|connector)/lang/(?:[\w-]+/)*[\w-]+\.txt|"
    r"skins/[\w-]+/(?:[\w-]+/)*(?:[\w-]+\.(?:png|jpg|webp|wav)|skin\.txt)|"
    r"wallpapers/[\w-]+/(?:single|dual)\.jpg|"
    r"connector/skills/[\w-]+/SKILL\.md"
)


def selection(tracked):
    files = {name for name in tracked if name in FIXED or MEDIA.fullmatch(name)}
    missing = FIXED - files
    if missing:
        raise ValueError("Missing package files: " + ", ".join(sorted(missing)))
    # The public build has no Abyssa: the app falls back to the first shipped skin (windows/Skins.cs FirstSkin).
    if not any(re.fullmatch(r"skins/[\w-]+/skin\.txt", n) for n in files):
        raise ValueError("No skin to start with")
    leaked = [n for n in files if premium_art.is_premium(n)]
    if leaked:
        raise ValueError("Premium art in the public tree: " + ", ".join(leaked[:5]))
    if len({n.casefold() for n in files}) != len(files):
        raise ValueError("Windows filename collision")
    return sorted(files)


def premium_selection(folder):
    """Premium files for the official build (same paths as in the repo); Abyssa herself must be there.
    Characters locked in the app stay out, wallpapers included (premium_art.LOCKED_SKINS)."""
    if folder is None or not Path(folder).is_dir():
        raise ValueError("Premium art folder not found (set " + premium_art.ENV + " or pass --premium <folder>)")
    files = [n for n in premium_art.premium_files(folder) if MEDIA.fullmatch(n) and not premium_art.is_locked(n)]
    if "windows/abyssa.png" not in files:
        raise ValueError("Premium art folder has no windows/abyssa.png")
    return files


def smoke(archive, premium=False):
    with tempfile.TemporaryDirectory() as tmp:
        home = Path(tmp)
        with zipfile.ZipFile(archive) as z:
            if z.testzip():
                raise ValueError("Corrupt ZIP")
            z.extractall(home)
        # Apache-2.0 §4: a copy of the licence and the NOTICE file must travel with every copy of the program.
        for name in ("LICENSE", "NOTICE", "LICENSE-ART.md"):
            if not (home/"Abyssa"/name).is_file() or not (home/"Abyssa"/name).stat().st_size:
                raise ValueError("Missing " + name + " in the package")
        art = [p.relative_to(home/"Abyssa").as_posix() for p in (home/"Abyssa").rglob("*") if p.is_file()]
        has_premium = any(premium_art.is_premium(n) for n in art)
        if premium and not (home/"Abyssa"/"windows"/"abyssa.png").is_file():
            raise ValueError("Official build without Abyssa")
        if not premium and has_premium:
            raise ValueError("Public build contains premium art")
        folder = home/"Abyssa"/"connector"
        env = dict(os.environ, HOME=tmp, USERPROFILE=tmp, GOTHELPER_BRIDGE_DIR=str(home/"bridge"),
                   CLAUDE_CONFIG_DIR=str(home/".claude"), PYTHONUTF8="1")
        (home/"bridge").mkdir()
        result = subprocess.run([sys.executable, "-B", "connect.py", "serve"], cwd=folder, env=env,
                                input='{"jsonrpc":"2.0","id":1,"method":"tools/list"}\n',
                                text=True, encoding="utf-8", capture_output=True, timeout=30, check=True)
        names = {t["name"] for t in json.loads(result.stdout)["result"]["tools"]}
        if not {"status", "academy", "tip", "windows", "pin"} <= names:
            raise ValueError("Unexpected MCP tool list")
        subprocess.run([sys.executable, "-B", "connect.py", "db-status"], cwd=folder,
                       env=env, check=True, timeout=30)


def build(root, label, premium=None):
    """premium = folder with the premium art (official build), None = public build."""
    if not re.fullmatch(r"[a-zA-Z0-9][a-zA-Z0-9._-]{0,80}", label):
        raise ValueError("Invalid version")
    def git(*args):
        return subprocess.check_output(["git", *args], cwd=root).decode("utf-8")
    sha = git("rev-parse","HEAD").strip()
    tracked = git("ls-tree","-r","--name-only","-z","HEAD").split("\0")
    files = selection(tracked)
    extra = premium_selection(premium) if premium is not None else []
    if git("diff","--name-only","HEAD","--","windows","connector","skins","wallpapers","docs",
           "README.md","ASSETS.md","START-HERE.md","START-HERE.cs.md","LICENSE","NOTICE").strip():
        raise ValueError("Package inputs must match HEAD")
    archive = root / ("Gothelper-" + label + ("-official" if premium is not None else "") + ".zip")
    with zipfile.ZipFile(archive,"w",compression=zipfile.ZIP_DEFLATED) as z:
        for name in files + ["windows/Abyssa.exe"]:
            path = root/name
            if path.resolve()!=path.absolute() or not path.is_file() or not path.stat().st_size:
                raise ValueError("Invalid package input " + name)
            if name=="README.md":
                # Keep links to design notes out of the portable user guide.
                overview = path.read_text(encoding="utf-8").split("## On the horizon")[0]
                z.writestr("Abyssa/README.md", "[Začít / Start here](START-HERE.md)\n\n" + overview)
            else:
                z.write(path, "Abyssa/" + name)
        for name in extra:
            path = Path(premium)/name
            if path.is_symlink() or not path.is_file() or not path.stat().st_size:
                raise ValueError("Invalid premium input " + name)
            z.write(path, "Abyssa/" + name)
        variant = "official" if premium is not None else "public"
        z.writestr("Abyssa/windows/verze.txt", label + " " + sha[:10] + " " + variant + "\n")
        z.writestr("Abyssa/BUILD.txt", label + "\n" + sha + "\n" + variant + "\n")
    smoke(archive, premium is not None)
    digest = hashlib.sha256()
    with archive.open("rb") as stream:
        for data in iter(lambda: stream.read(1024*1024), b""):
            digest.update(data)
    archive.with_suffix(".zip.sha256").write_bytes((digest.hexdigest()+"  "+archive.name+"\n").encode("ascii"))
    return archive


if __name__=="__main__":
    args = sys.argv[1:]
    premium = None
    if "--premium" in args:
        at = args.index("--premium")
        given = args[at+1] if at+1 < len(args) and not args[at+1].startswith("-") else None
        del args[at:at+(2 if given else 1)]
        premium = premium_art.premium_dir(given)
        if premium is None:
            raise SystemExit("--premium needs a folder or " + premium_art.ENV)
    if len(args) != 1:
        raise SystemExit(__doc__)
    print(build(Path(__file__).resolve().parents[1], args[0], premium))
