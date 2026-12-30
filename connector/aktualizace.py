"""Samoaktualizace Abyssy, část v konektoru (quest:291). Návod pro lidi: docs/aktualizace.md.

Dvě nezávislé věci, obě volá program Abyssa ve Windows:
1. Kopie z gitu: je v hlavní větvi (origin/main) novější verze, která prošla testy na GitHubu? (`aktualizace zkontrolovat`)
   A když ano, připravit ji a sestavit do složky aktualizace\\nova (`aktualizace pripravit VERZE`). Kopii ze ZIPu si Abyssa
   stahuje sama (windows/Aktualizace.cs), tahle část se jí netýká.
2. Výměna samotného konektoru v ~/.gothelper za ten ze složky nova (`konektor-aktualizovat`): nejdřív záloha, pak kopie,
   pak zkouška, že nový konektor odpovídá. Když ne, všechno se vrátí. `konektor-vratit` vrátí zálohu i později.
Program samotný vyměňuje windows/Vymena.cs."""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import time
import urllib.error
import urllib.request

c = None   # funkce z connect.py (atomic, overwrite_problem…); doplní connect.update_module()
BRANCH = "origin/main"
LOOK_BACK = 20        # kolik posledních sloučení projít, než najdeme takové, které prošlo testy
FAR = "/mnt/c/Windows/System32/cmd.exe"


# ---- 1. Nová verze z gitu ----
def git(repo, *args, timeout=30):
    return subprocess.run(["git", "-C", str(repo), *args], capture_output=True, text=True, timeout=timeout, stdin=subprocess.DEVNULL,
                          env=dict(os.environ, GIT_TERMINAL_PROMPT="0"))


def out(repo, *args):
    """Výstup gitu; chyba = srozumitelný konec, nikdy tiché prázdno (to by vypadalo jako „nic nového“)."""
    done = git(repo, *args)
    if done.returncode:
        sys.exit("git " + args[0] + " selhal: " + (done.stderr.strip() or "kód " + str(done.returncode))[:300])
    return done.stdout.strip()


def is_ancestor(repo, old, new):
    return git(repo, "merge-base", "--is-ancestor", old, new).returncode == 0


def required_checks(root):
    """Kontroly, které musí na GitHubu projít: řádek „testy = …“ v aktualizace.txt (soubor zakládá Abyssa)."""
    try:
        for line in (root.parent / "aktualizace.txt").read_text(encoding="utf-8-sig").splitlines():
            key, found, value = line.split("#", 1)[0].partition("=")
            if found and key.strip() == "testy":
                return [name.strip() for name in value.split(",") if name.strip()]
    except OSError:
        pass
    return ["check", "scan"]


def github_checks(slug, sha):
    """Kontroly, které na commitu proběhly: [(jméno, stav, výsledek)]. Veřejné repo jde číst bez přihlášení; soukromé přes gh."""
    path = "repos/" + slug + "/commits/" + sha + "/check-runs?per_page=100"
    try:
        request = urllib.request.Request("https://api.github.com/" + path, headers={"User-Agent": "Gothelper", "Accept": "application/vnd.github+json"})
        with urllib.request.urlopen(request, timeout=20) as answer:
            data = json.load(answer)
    except (urllib.error.URLError, OSError, ValueError) as error:
        done = None
        if shutil.which("gh"):
            done = subprocess.run(["gh", "api", path], capture_output=True, text=True, timeout=30, stdin=subprocess.DEVNULL)
        if done is None or done.returncode:
            sys.exit("GitHub neřekl, jestli prošly testy: " + str(error))
        data = json.loads(done.stdout)
    runs = data.get("check_runs") or []
    if data.get("total_count", len(runs)) > len(runs):   # přes 100 kontrol: neúplný seznam by mohl schovat spadlou
        sys.exit("GitHub vrátil neúplný seznam kontrol.")
    return [(run.get("name"), run.get("status"), run.get("conclusion")) for run in runs]


def green(runs, required):
    """Prošlo = každá povinná kontrola opravdu proběhla a uspěla a žádná jiná nespadla ani ještě neběží.
    Chybějící nebo přeskočená povinná kontrola NENÍ úspěch (stejná zásada jako quest:287)."""
    if not required or any(status != "completed" or result not in ("success", "neutral", "skipped") for _, status, result in runs):
        return False
    return all(any(name == need and result == "success" for name, _, result in runs) for need in required)


def lost_work(repo, stamp, new):
    """Přišla by výměnou za commit new nazmar práce z nainstalované verze? Text důvodu, nebo "".
    Přísnější i mírnější než overwrite_problem při ruční instalaci: slučovací commit, který jen spojil větve mezitím sloučené
    do main, nic vlastního nenese, takže nevadí. Vlastní úprava při slučování vadí."""
    old = str(stamp.get("commit") or "")
    if stamp.get("dirty"):
        return "nainstalovaná verze obsahuje neuložené změny"
    if git(repo, "cat-file", "-e", old + "^{commit}").returncode:
        return "nainstalovaný commit " + old[:7] + " v repozitáři není"
    # --cherry-pick: commit přenesený do main pod jiným číslem (stejná změna) se nepočítá jako ztracený
    lost = out(repo, "log", "--format=%h %s", "--no-merges", "--right-only", "--cherry-pick", new + "..." + old).splitlines()
    for merge in out(repo, "rev-list", "--merges", new + ".." + old).split():
        shown = git(repo, "show", "--remerge-diff", "--format=", merge)
        if shown.returncode or shown.stdout.strip():   # starší git to neumí: raději nevyměňovat
            lost.append(out(repo, "log", "-1", "--format=%h %s", merge))
    return "nainstalovaná verze má práci, která v main není: " + "; ".join(lost[:5]) if lost else ""


def installed(root):
    """Otisky nainstalované aplikace a konektoru (verze.json) a repozitář, ze kterého jsou."""
    stamps = {}
    for name, path in (("app", root.parent / "app" / "verze.json"), ("connector", Path.home() / ".gothelper" / "verze.json")):
        try:
            stamps[name] = json.loads(path.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            sys.exit("chybí otisk verze " + str(path) + " (nainstaluj jednou ručně: connect.py install-app a install --global)")
    repo = str(stamps["app"].get("repo") or "")
    if not repo or not Path(repo).is_dir():
        sys.exit("repozitář " + (repo or "?") + " není k dispozici")
    return repo, stamps


def parts(name):
    return list(c.APP_PARTS) if name == "app" else ["connector", "docs/technology-atlas-catalog.json"]


def slug_of(repo):
    found = re.search(r"github\.com[:/]([\w.-]+/[\w.-]+?)(?:\.git)?/?$", out(repo, "remote", "get-url", "origin"))
    if not found:
        sys.exit("repozitář není na GitHubu, testy nejde ověřit")
    return found.group(1)


def fetch(repo):
    done = git(repo, "fetch", "--quiet", "origin", "main", timeout=120)
    if done.returncode:
        sys.exit("git fetch selhal: " + done.stderr.strip()[:300])


def summary(repo, old, new):
    """Co verze přináší, na jeden řádek: názvy sloučených PR (GitHub je dává do těla slučovacího commitu)."""
    titles = []
    for record in out(repo, "log", "--first-parent", "--format=%s%x1f%b%x1e", old + ".." + new).split("\x1e"):
        subject, _, body = record.strip().partition("\x1f")
        if subject:
            title = body.strip().splitlines()[0] if subject.startswith("Merge pull request") and body.strip() else subject
            titles.append(" ".join(title.split()))
    return " · ".join(titles[:3]) + (c.t(" · a další: {0}", len(titles) - 3) if len(titles) > 3 else "")


def check(root):
    """`aktualizace zkontrolovat`: řádek pro Abyssu, „nova<TAB>verze<TAB>co přináší“ nebo „nic<TAB><TAB>důvod“."""
    repo, stamps = installed(root)
    fetch(repo)
    new, waiting = newest_green(repo, slug_of(repo), stamps, required_checks(root))
    if not new:
        return "nic\t\t" + (c.t("Nová verze čeká, než projdou testy na GitHubu.") if waiting else "")
    for stamp in stamps.values():
        if is_ancestor(repo, new, str(stamp.get("commit"))):
            continue   # tahle část už novou verzi má (nebo ještě novější)
        reason = lost_work(repo, stamp, new)
        if reason:
            return "nic\t\t" + c.t("Novou verzi {0} nenabízím: {1}", new[:7], " ".join(reason.split()))
    return "nova\t" + new[:7] + "\t" + summary(repo, str(stamps["app"].get("commit")), new)


def newest_green(repo, slug, stamps, required):
    """Nejnovější commit hlavní větve, který prošel testy a něco v aplikaci nebo konektoru mění: (commit nebo "", čeká se na testy?)."""
    waiting = False
    for sha in out(repo, "rev-list", "--first-parent", "-n", str(LOOK_BACK), BRANCH).split():
        changed = False
        for name, stamp in stamps.items():
            old = str(stamp.get("commit"))
            if is_ancestor(repo, sha, old):
                continue
            changed = changed or git(repo, "diff", "--quiet", old, sha, "--", *parts(name)).returncode != 0
        if not changed:
            # Aplikace i konektor mají stejný obsah jako tahle verze, nebo novější. Starší verze už nic nepřinesou, i když je
            # nainstalováno z větve, která se do main sloučila až potom (quest:315: hlásilo se, že by se její práce ztratila).
            break
        if green(github_checks(slug, sha), required):
            return sha, waiting
        waiting = True
    return "", waiting


def prepare(root, version):
    """`aktualizace pripravit VERZE`: vytáhne verzi z gitu do složky aktualizace\\nova a sestaví Abyssa.exe. Běžící Abyssy ani
    nainstalovaného konektoru se nedotkne. Podmínky z check() ověřuje znovu: od nabídky mohla uplynout hodina."""
    if not re.fullmatch(r"[0-9a-f]{7,40}", version):
        sys.exit("neplatná verze " + version)
    repo, stamps = installed(root)
    new = out(repo, "rev-parse", "--verify", version + "^{commit}")
    if not is_ancestor(repo, new, BRANCH):
        sys.exit("verze " + version + " není v hlavní větvi")
    if not green(github_checks(slug_of(repo), new), required_checks(root)):
        sys.exit("verze " + version + " nemá na GitHubu všechny testy v pořádku")
    for stamp in stamps.values():
        reason = "" if is_ancestor(repo, new, str(stamp.get("commit"))) else lost_work(repo, stamp, new)
        if reason:
            sys.exit(reason)
    app = root.parent / "app"
    if is_ancestor(repo, new, str(stamps["app"].get("commit"))) and new != stamps["app"].get("commit"):
        sys.exit("aplikace už má novější verzi")
    target = root.parent / "aktualizace" / "nova"
    if target.exists():
        shutil.rmtree(target)
    target.mkdir(parents=True)
    wanted = list(dict.fromkeys(parts("app") + parts("connector")))
    present = [part for part in wanted if git(repo, "cat-file", "-e", new + ":" + part).returncode == 0]
    with tempfile.TemporaryDirectory() as temp:
        packed = Path(temp) / "nova.tar"
        out(repo, "archive", "--format=tar", "-o", str(packed), new, "--", *present)
        with tarfile.open(packed) as archive:
            archive.extractall(target, **({"filter": "data"} if hasattr(tarfile, "data_filter") else {}))
    # Ikona Abyssy je placená grafika mimo repo: vzít ji z nainstalované aplikace, jinak by program dostal lucernu.
    icon = app / "windows" / "abyssa.ico"
    if icon.is_file() and not (target / "windows" / "abyssa.ico").exists():
        shutil.copyfile(icon, target / "windows" / "abyssa.ico")
    build(target / "windows")
    c.atomic(target / "verze.json", json.dumps({"commit": new, "branch": "main", "source": repo, "repo": repo, "dirty": False,
                                                "date": time.strftime("%Y-%m-%d %H:%M")}, ensure_ascii=False, indent=1) + "\n")
    return "pripraveno\t" + version


def build(folder):
    """Sestaví Abyssa.exe stejným skriptem jako ruční instalace. stdin je zavřený, protože skript při chybě čeká na klávesu."""
    cmd = shutil.which("cmd.exe") or FAR
    done = subprocess.run([cmd, "/d", "/c", "Spustit.cmd", "/build"], cwd=folder, stdin=subprocess.DEVNULL, capture_output=True, timeout=300)
    if done.returncode or not (folder / "Abyssa.exe").is_file():
        text = done.stdout.decode("utf-8", "replace")
        errors = [line.strip() for line in text.splitlines() if "error" in line]
        sys.exit("sestavení selhalo: " + ("; ".join(errors[:3]) or text.strip()[-300:] or "kód " + str(done.returncode)))


# ---- 2. Výměna konektoru ----
def home_folder():
    return Path.home() / ".gothelper"


def backup_folder():
    return home_folder() / "aktualizace-zaloha"


def settings_file():
    return (Path.home() / ".claude" / "settings.json").resolve()   # druhý účet na něj mívá odkaz, odkaz se nesmí přepsat souborem


def our_command(data):
    """Čím se konektor v hoocích pouští, např. „/usr/bin/python3 ~/.gothelper/connect.py“ (s celou cestou); "" = naše hooky tam nejsou.
    Nechává se dosavadní příkaz: aktualizaci může pustit jiný Python, než se kterým se instalovalo."""
    ours = {(home_folder() / "connect.py").as_posix(), str(home_folder() / "connect.py")}
    for entries in (data.get("hooks") or {}).values():
        for entry in entries:
            for hook in entry.get("hooks", []):
                command, found, _ = str(hook.get("command", "")).partition(" hook ")
                if found and any(command.rstrip("'\"").endswith(path) for path in ours):
                    return command
    return ""


def take_hooks(data, command):
    """Vyjme naše hooky z nastavení a vrátí je {událost: [záznamy]}; cizí nechá být."""
    taken = {}
    hooks = data.get("hooks") or {}
    for event in list(hooks):
        ours = [e for e in hooks[event] if any(str(h.get("command", "")).startswith(command + " ") for h in e.get("hooks", []))]
        if ours:
            taken[event] = ours
            hooks[event] = [e for e in hooks[event] if e not in ours]
            if not hooks[event]:
                del hooks[event]
    return taken


def load_settings():
    path = settings_file()
    return json.loads(path.read_text(encoding="utf-8-sig")) if path.exists() else {}


def settings_text(data):
    return json.dumps(data, ensure_ascii=False, indent=2) + "\n"


def digest(data):
    return hashlib.sha256(data).hexdigest()


def new_version():
    """Otisk připravené verze: leží o složku výš než konektor (nova\\verze.json)."""
    try:
        return json.loads((c.BASE.parent / "verze.json").read_text(encoding="utf-8"))
    except (OSError, ValueError):
        sys.exit("připravená verze nemá otisk verze.json")


def connector_update():
    """`konektor-aktualizovat`: spouští se z připravené verze (nova\\connector\\connect.py), ne z nainstalovaného konektoru.
    Nenulový návratový kód = nový konektor se nepoužil a běží zase původní; Abyssa podle něj vrátí i program."""
    target = home_folder()
    if target.resolve() == c.BASE.resolve():
        sys.exit("konektor-aktualizovat patří pustit z nové verze, ne z nainstalovaného konektoru")
    if not (target / "connect.py").exists():
        print("Konektor tady není nainstalovaný, není co aktualizovat.")
        return
    stamp = new_version()
    try:
        data = load_settings()
        command = our_command(data)
        hooks = take_hooks(json.loads(json.dumps(data)), command) if command else {}
        before = json.dumps(data, sort_keys=True)
        if command:
            c.set_hooks(data, command)
        changed = settings_text(data) if json.dumps(data, sort_keys=True) != before else ""
    except (OSError, ValueError, AttributeError) as error:
        sys.exit("nastavení Claude Code nejde přečíst (" + str(settings_file()) + "): " + str(error))
    pages = {}   # jen skilly, které už tu jsou: kdo si je smazal nebo instaloval bez nich, nechce je zpátky
    for page in sorted((c.BASE / "skills").glob("*/SKILL.md")):
        installed_page = Path.home() / ".claude" / "skills" / page.parent.name / "SKILL.md"
        if installed_page.is_file():
            pages[installed_page] = page.read_text(encoding="utf-8")
    names = [name for name, _ in c.connector_sources()] + ["connect_main.py", "connect.py", "verze.json"]
    texts = {**pages, **({settings_file(): changed} if changed else {})}
    save_backup(stamp, [target / name for name in names], texts, command, hooks)
    try:
        c.copy_connector(target)
        c.atomic(target / "verze.json", json.dumps(stamp, ensure_ascii=False, indent=1) + "\n")
        for path, text in texts.items():
            c.atomic(path, text)
        try_connector(target / "connect.py")
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        left = restore_backup()
        sys.exit("nový konektor nefunguje, vrácen původní: " + str(error)[:400] + (" – nešlo vrátit: " + "; ".join(left) if left else ""))
    print("Konektor je aktualizovaný na " + str(stamp.get("commit"))[:7] + ".")


def save_backup(stamp, files, texts, command, hooks):
    folder = backup_folder()
    if folder.exists():
        shutil.rmtree(folder)
    folder.mkdir(parents=True, mode=0o700)
    rows = []
    for number, path in enumerate(files + list(texts)):
        saved = ""   # "" = soubor předtím nebyl, při návratu se smaže
        if path.exists():
            saved = str(number)
            shutil.copyfile(path, folder / saved)
        # U skillů a settings.json si pamatujeme i nový obsah: když je člověk mezitím upraví, návrat mu úpravu nepřepíše.
        rows.append([str(path), saved, digest(texts[path].encode("utf-8")) if path in texts else ""])
    # Seznam až nakonec: dokud neexistuje, záloha se nebere jako úplná.
    c.atomic(folder / "zaloha.json", json.dumps({"commit": stamp.get("commit"), "verze": stamp.get("branch"), "soubory": rows,
                                                 "prikaz": command, "hooky": hooks}, ensure_ascii=False, indent=1) + "\n")


def restore_backup():
    """Vrátí soubory a hooky ze zálohy; vrací seznam toho, co nešlo. Úplně vrácenou zálohu smaže."""
    folder, failed = backup_folder(), []
    saved = json.loads((folder / "zaloha.json").read_text(encoding="utf-8"))
    for name, copy, written in saved["soubory"]:
        path = Path(name)
        try:
            if written and path.exists() and digest(path.read_text(encoding="utf-8").encode("utf-8")) != written:
                continue
            if copy:
                temp = path.with_name(path.name + ".vraceni")
                shutil.copyfile(folder / copy, temp)
                os.replace(temp, path)
            else:
                path.unlink(missing_ok=True)
        except OSError as error:
            failed.append(path.name + " (" + str(error) + ")")
    if saved.get("prikaz"):
        try:
            # settings.json, který člověk od aktualizace změnil, se výš přeskočil: v něm vrátit jen naše hooky.
            data = load_settings()
            current = take_hooks(data, saved["prikaz"])
            if current != saved["hooky"]:
                for event, entries in saved["hooky"].items():
                    data.setdefault("hooks", {}).setdefault(event, []).extend(entries)
                c.atomic(settings_file(), settings_text(data))
        except (OSError, ValueError, AttributeError) as error:
            failed.append("hooky (" + str(error) + ")")
    if not failed:
        shutil.rmtree(folder, ignore_errors=True)
    return failed


def connector_back(version=None):
    """`konektor-vratit [VERZE]`: vrátí konektor před poslední aktualizací. S VERZÍ jen tehdy, když záloha patří k ní: Abyssa to
    volá i po výměně, která se ke konektoru možná ani nedostala, a cizí starší záloha se tehdy vrátit nesmí."""
    try:
        saved = json.loads((backup_folder() / "zaloha.json").read_text(encoding="utf-8"))
    except (OSError, ValueError):
        print("Záloha konektoru tu není, není co vracet.")
        return
    if version and not (saved.get("verze") == version or len(version) >= 7 and str(saved.get("commit")).startswith(version)):
        print("Záloha konektoru patří k jiné verzi, nechávám být.")
        return
    failed = restore_backup()
    if failed:
        sys.exit("konektor se nepovedlo vrátit celý: " + "; ".join(failed))
    print("Konektor je vrácený.")


def try_connector(script):
    """Odpoví konektor na dotaz, jaké má nástroje? Běží v dočasné domovské složce, takže na skutečná data nesáhne."""
    with tempfile.TemporaryDirectory() as temp:
        (Path(temp) / "bridge").mkdir()
        env = {key: value for key, value in os.environ.items() if not key.startswith(("CLAUDE", "GOTHELPER", "TMUX"))}
        env.update(HOME=temp, USERPROFILE=temp, GOTHELPER_BRIDGE_DIR=str(Path(temp) / "bridge"), CLAUDE_CONFIG_DIR=str(Path(temp) / ".claude"),
                   PYTHONUTF8="1")
        done = subprocess.run([sys.executable, str(script), "serve"], input='{"jsonrpc":"2.0","id":1,"method":"tools/list"}\n', cwd=temp,
                              env=env, capture_output=True, text=True, encoding="utf-8", timeout=30)
        try:
            names = {tool["name"] for tool in json.loads(done.stdout)["result"]["tools"]}
        except (ValueError, KeyError, TypeError):
            names = set()
        if done.returncode or not {"status", "ask"} <= names:
            raise RuntimeError("neodpověděl na zkušební dotaz: " + (done.stderr.strip()[-300:] or "kód " + str(done.returncode)))
