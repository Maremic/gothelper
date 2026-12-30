"""Kontrola samoaktualizace v konektoru (connector/aktualizace.py, quest:291) bez Abyssy, bez sítě a bez Windows.
Spuštění: python3 tests/aktualizace_check.py  → AKTUALIZACE-OK. Všechno v dočasné složce: vlastní HOME, vlastní repozitář,
odpovědi GitHubu a sestavení programu jsou napodobené.

Co hlídá: nabídne se jen verze, která na GitHubu opravdu prošla povinnými testy (chybějící není zelená), nepřijde se o nesloučenou
práci a nepovedený konektor se celý vrátí včetně hooků."""
import json
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path
from unittest.mock import patch

here = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(here / "connector"))
import connect  # noqa: E402

update = connect.update_module()


def check(ok, what):
    if not ok:
        raise SystemExit("aktualizace_check: " + str(what))


def git(folder, *args):
    return subprocess.run(["git", "-C", str(folder), "-c", "user.name=t", "-c", "user.email=t@t", *args],
                          check=True, capture_output=True, text=True).stdout.strip()


def refused(what, call, *args):
    """Volání musí skončit srozumitelnou chybou (SystemExit s textem), ve které je what."""
    try:
        call(*args)
    except SystemExit as error:
        check(what in str(error.code), "čekal jsem „" + what + "“, přišlo: " + str(error.code))
        return
    check(False, "mělo to skončit chybou: " + what)


# ---- 1. co je zelené ----
OK = [("check", "completed", "success"), ("scan", "completed", "success")]
need = ["check", "scan"]
check(update.green(OK, need), "obě povinné prošly")
check(update.green(OK + [("local-fixture", "completed", "skipped")], need), "přeskočená nepovinná nevadí")
for name, runs in {"chybí check": OK[1:], "nic neproběhlo": [], "povinná přeskočená": [OK[0], ("scan", "completed", "skipped")],
                   "jiná spadla": OK + [("overlay", "completed", "failure")], "jiná zrušená": OK + [("overlay", "completed", "cancelled")],
                   "ještě běží": OK + [("zip", "in_progress", None)], "povinná spadla v jednom běhu": OK + [("scan", "completed", "failure")]}.items():
    check(not update.green(runs, need), "není zelené: " + name)
check(not update.green(OK, []), "bez povinných testů se nesmí aktualizovat")

with tempfile.TemporaryDirectory() as tmp, patch.object(Path, "home", return_value=Path(tmp) / "home"):
    tmp = Path(tmp)
    home, repo, origin, root = tmp / "home", tmp / "repo", tmp / "origin.git", tmp / "Gothelper" / "bridge"
    for folder in (home / ".gothelper", root, root.parent / "app" / "windows"):
        folder.mkdir(parents=True)
    git(tmp, "init", "-q", "--bare", "-b", "main", str(origin))
    git(tmp, "clone", "-q", str(origin), str(repo))
    git(repo, "checkout", "-q", "-B", "main")

    def commit(path, text, message):
        (repo / path).parent.mkdir(parents=True, exist_ok=True)
        (repo / path).write_text(text)
        git(repo, "add", "-A")
        git(repo, "commit", "-q", "-m", message)
        return git(repo, "rev-parse", "HEAD")

    def merge(branch, number, title):
        git(repo, "merge", "-q", "--no-ff", "-m", "Merge pull request #%d from x/%s" % (number, branch), "-m", title, branch)
        git(repo, "push", "-q", "origin", "main")
        return git(repo, "rev-parse", "HEAD")

    commit("windows/Spustit.cmd", "rem\n", "začátek")
    commit("connector/connect.py", "# konektor\n", "konektor")
    commit("skins/volny/skin.txt", "volný\n", "skin")
    old = commit("windows/A.cs", "stará\n", "A")
    git(repo, "push", "-q", "origin", "main")

    def install(app, connector=None, **extra):
        for path, sha in ((root.parent / "app" / "verze.json", app), (home / ".gothelper" / "verze.json", connector or app)):
            path.write_text(json.dumps({"commit": sha, "branch": "main", "repo": str(repo), "dirty": False, **extra}))

    results = {}   # commit → co by řekl GitHub
    asked = []

    def github(slug, sha):
        asked.append(sha)
        return results.get(sha, [])

    fakes = [patch.object(update, "github_checks", github), patch.object(update, "slug_of", lambda repo: "x/y")]
    for fake in fakes:
        fake.start()

    # ---- 2. kontrola ----
    install(old)
    check(update.check(root) == "nic\t\t" and not asked, "nejnovější verze: nic a žádný dotaz na GitHub")

    git(repo, "checkout", "-q", "-b", "novinka")
    commit("windows/A.cs", "nová\n", "A nová")
    git(repo, "checkout", "-q", "main")
    first = merge("novinka", 7, "Nová funkce")
    answer = update.check(root).split("\t")
    check(answer[0] == "nic" and "testy" in answer[2], "bez testů se nesmí nabídnout: " + str(answer))
    results[first] = OK
    check(update.check(root) == "nova\t" + first[:7] + "\tNová funkce", update.check(root))

    # Novější sloučení spadlo → nabídne se poslední zelené. Změna jen v dokumentaci není důvod k aktualizaci.
    git(repo, "checkout", "-q", "-b", "rozbita")
    commit("connector/connect.py", "# rozbitý\n", "rozbitý")
    git(repo, "checkout", "-q", "main")
    broken = merge("rozbita", 8, "Rozbitá")
    results[broken] = OK + [("overlay", "completed", "failure")]
    check(update.check(root).startswith("nova\t" + first[:7]), "spadlá verze přeskočit na poslední zelenou")
    results[broken] = OK
    check(update.check(root) == "nova\t" + broken[:7] + "\tRozbitá · Nová funkce", update.check(root))
    install(broken)
    commit("docs/navod.md", "x\n", "jen návod")
    git(repo, "push", "-q", "origin", "main")
    results[git(repo, "rev-parse", "HEAD")] = OK
    check(update.check(root) == "nic\t\t", "změna jen v dokumentaci")
    install(broken, connector=first)
    check(update.check(root).startswith("nova\t"), "pozadu je jen konektor")

    # Jiné povinné testy z nastavení.
    install(old)
    (root.parent / "aktualizace.txt").write_text("rezim = navrhnout\ntesty = check, scan, overlay   # i okna\n")
    check(update.check(root).startswith("nic\t"), "overlay neproběhl, tedy není zelené")
    (root.parent / "aktualizace.txt").unlink()

    # ---- 3. neztratit práci ----
    git(repo, "checkout", "-q", "-b", "moje", old)
    mine = commit("windows/B.cs", "moje\n", "Moje nesloučená věc")
    install(mine)
    check(update.check(root).startswith("nic\t") and "Moje nesloučená věc" in update.check(root), "nesloučená práce")
    refused("Moje nesloučená věc", update.prepare, root, broken[:7])
    install(old, dirty=True)
    check("neuložené" in update.check(root), "necommitnuté změny")
    install("f" * 40)
    check("není" in update.check(root), "neznámý commit")
    # Slučovací commit mimo main, který jen spojil sloučené větve, aktualizaci nebrání…
    git(repo, "checkout", "-q", "-b", "combo", old)
    git(repo, "merge", "-q", "--no-ff", "-m", "combo", "novinka")
    install(git(repo, "rev-parse", "HEAD"))
    check(update.check(root).startswith("nova\t"), "čistý slučovací commit: " + update.check(root))
    # …s vlastní úpravou přidanou při slučování ano.
    (repo / "windows" / "A.cs").write_text("upraveno při slučování\n")
    git(repo, "commit", "-q", "-a", "--amend", "--no-edit")
    install(git(repo, "rev-parse", "HEAD"))
    check(update.check(root).startswith("nic\t"), "slučovací commit s vlastní úpravou")
    git(repo, "checkout", "-q", "main")

    # ---- 4. příprava ----
    install(old)
    (root.parent / "app" / "windows" / "abyssa.ico").write_text("placená ikona")
    nova = root.parent / "aktualizace" / "nova"
    (nova / "windows").mkdir(parents=True)
    (nova / "windows" / "zbytek.cs").write_text("z minula")
    built = []

    def build(folder):
        built.append((folder / "abyssa.ico").exists())   # ikona musí být na místě už při sestavení
        (folder / "Abyssa.exe").write_text("exe")

    with patch.object(update, "build", build):
        check(update.prepare(root, broken[:7]) == "pripraveno\t" + broken[:7], "příprava")
    check(built == [True], "ikona před sestavením")
    names = sorted(path.relative_to(nova).as_posix() for path in nova.rglob("*") if path.is_file())
    check(names == ["connector/connect.py", "skins/volny/skin.txt", "verze.json", "windows/A.cs", "windows/Abyssa.exe",
                    "windows/Spustit.cmd", "windows/abyssa.ico"], names)
    stamp = json.loads((nova / "verze.json").read_text())
    check(stamp["commit"] == broken and stamp["repo"] == str(repo) and not stamp["dirty"], stamp)
    check((nova / "windows" / "A.cs").read_text() == "nová\n", "obsah z verze, ne z pracovní složky")
    refused("neplatná", update.prepare, root, "main; rm")
    refused("není v hlavní", update.prepare, root, mine[:7])
    results[broken] = OK[:1]
    refused("testy", update.prepare, root, broken[:7])
    results[broken] = OK

    def failing(folder):
        sys.exit("sestavení selhalo: A.cs error CS1002")
    with patch.object(update, "build", failing):
        refused("sestavení selhalo", update.prepare, root, broken[:7])
    check(not (nova / "verze.json").exists(), "nesestavená verze nesmí mít otisk")
    # Nainstalovaná zkušební větev se mezitím sloučila (quest:315): obsah je stejný jako v main, takže není co nabízet.
    # Dřív se hledalo dál ve starších verzích a Abyssa hlásila, že by výměnou přišla o práci, která už v main je.
    base = git(repo, "rev-parse", "HEAD")
    git(repo, "checkout", "-q", "-b", "zkouska")
    trial = commit("windows/C.cs", "zkouška\n", "Zkušební věc")
    git(repo, "checkout", "-q", "-b", "jina", base)
    commit("connector/connect.py", "# jiný\n", "jiný konektor")
    git(repo, "checkout", "-q", "main")
    other = merge("jina", 9, "Jiný konektor")
    results[other] = OK
    install(trial, connector=other)
    check("Zkušební věc" in update.check(root), "před sloučením se zkušební práce hlídá: " + update.check(root))
    results[merge("zkouska", 10, "Zkouška")] = OK
    check(update.check(root) == "nic\t\t", "sloučená zkušební větev: " + update.check(root))
    # Další skutečná změna se nabídne: nejdřív čeká na testy (bez řeči o ztracené práci), pak projde.
    git(repo, "checkout", "-q", "-b", "dalsi")
    commit("windows/C.cs", "další\n", "další")
    git(repo, "checkout", "-q", "main")
    later = merge("dalsi", 11, "Další")
    check(update.check(root).startswith("nic\t") and "testy" in update.check(root), "čeká na testy: " + update.check(root))
    results[later] = OK
    check(update.check(root).startswith("nova\t" + later[:7]), "další verze: " + update.check(root))
    for fake in fakes:
        fake.stop()

# ---- 5. výměna konektoru a návrat ----
with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    home, bridge, tools, nova = tmp / "home", tmp / "Gothelper" / "bridge", tmp / "bin", tmp / "nova"
    for folder in (home, bridge, tools, nova / "docs"):
        folder.mkdir(parents=True)
    (tools / "claude").write_text("#!/bin/sh\nexit 0\n")
    (tools / "claude").chmod(0o755)
    env = {k: v for k, v in os.environ.items() if not k.startswith(("CLAUDE", "GOTHELPER", "TMUX"))}
    env.update(HOME=str(home), GOTHELPER_BRIDGE_DIR=str(bridge), PATH=str(tools) + os.pathsep + env["PATH"])

    def run(script, *args):
        return subprocess.run([sys.executable, str(script), *args], capture_output=True, text=True, env=env, cwd=tmp, timeout=90,
                              stdin=subprocess.DEVNULL)

    def tree():
        found = {}
        for path in sorted(home.rglob("*")):
            if path.is_file() and "__pycache__" not in path.parts:
                found[path.relative_to(home).as_posix()] = path.read_bytes()
        return found

    shutil.copytree(here / "connector", nova / "connector", ignore=shutil.ignore_patterns("__pycache__"))
    shutil.copy(here / "docs" / "technology-atlas-catalog.json", nova / "docs")
    (nova / "verze.json").write_text(json.dumps({"commit": "a" * 40, "branch": "main", "repo": "/x"}))
    new, launcher = nova / "connector" / "connect.py", home / ".gothelper" / "connect.py"
    settings = home / ".claude" / "settings.json"

    done = run(new, "konektor-aktualizovat")
    check(done.returncode == 0 and "není nainstalovaný" in done.stdout and not launcher.exists(), "bez konektoru nic neinstalovat")

    check(run(here / "connector" / "connect.py", "install", "--global").returncode == 0, "instalace")
    # Napodobit starší instalaci: jiný příkaz Pythonu, chybějící hook, cizí hook, vlastní nastavení, smazaný jeden skill.
    data = json.loads(settings.read_text(encoding="utf-8"))
    text = json.dumps(data).replace(sys.executable, "/usr/bin/python-stary")
    data = json.loads(text)
    del data["hooks"]["StopFailure"]
    data["hooks"]["Stop"].append({"hooks": [{"type": "command", "command": "muj-skript"}]})
    data["model"] = "opus"
    settings.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    old_settings = data
    skills = home / ".claude" / "skills"
    shutil.rmtree(skills / "rozhod")
    (skills / "koordinator" / "SKILL.md").write_text("starší znění", encoding="utf-8")
    (home / ".gothelper" / "connect_main.py").write_text((home / ".gothelper" / "connect_main.py").read_text(encoding="utf-8") + "\n# stará verze\n", encoding="utf-8")
    (home / ".gothelper" / "komunita.py").unlink()   # soubor, který ve staré verzi nebyl
    before = tree()

    def update_ok():
        done = run(new, "konektor-aktualizovat")
        check(done.returncode == 0, "aktualizace: " + done.stderr[-500:])

    update_ok()
    check((home / ".gothelper" / "connect_main.py").read_bytes() == new.read_bytes(), "kód je z nové verze")
    check(json.loads((home / ".gothelper" / "verze.json").read_text())["commit"] == "a" * 40, "otisk nové verze")
    now = json.loads(settings.read_text(encoding="utf-8"))
    ours = [h["command"] for entries in now["hooks"].values() for e in entries for h in e["hooks"] if ".gothelper" in h["command"]]
    check(all(command.startswith("/usr/bin/python-stary ") for command in ours) and len(ours) == len(set(ours)), "hooky dosavadním příkazem, bez dvojích")
    check(any(c.endswith("hook StopFailure") for c in ours) and now["model"] == "opus" and "muj-skript" in json.dumps(now), "chybějící hook přibyl, cizí zůstal")
    check((skills / "koordinator" / "SKILL.md").read_text(encoding="utf-8") != "starší znění" and not (skills / "rozhod").exists(), "skilly")

    # Návrat: cizí verze nic nevrátí; správná vrátí soubory i hooky, ale nepřepíše, co člověk mezitím změnil sám.
    after = tree()
    check(run(launcher, "konektor-vratit", "v9.9.9").returncode == 0 and tree() == after, "záloha jiné verze se nesmí vrátit")
    now["model"] = "sonnet"
    settings.write_text(json.dumps(now), encoding="utf-8")
    done = run(launcher, "konektor-vratit", "a" * 7)
    check(done.returncode == 0, "návrat: " + done.stderr[-500:])
    back = json.loads(settings.read_text(encoding="utf-8"))
    check(back["model"] == "sonnet" and "StopFailure" not in back["hooks"], "nastavení po návratu")
    key = lambda entry: json.dumps(entry, sort_keys=True)
    check({e: sorted(map(key, v)) for e, v in back["hooks"].items()} == {e: sorted(map(key, v)) for e, v in old_settings["hooks"].items()}, "hooky po návratu")
    settings.write_bytes(before[".claude/settings.json"])
    check(tree() == before, "po návratu jsou soubory stejné jako předtím: " + str([k for k in {*tree(), *before} if tree().get(k) != before.get(k)]))
    check(run(launcher, "konektor-vratit").returncode == 0 and tree() == before, "druhý návrat nic neudělá")

    # Skill, který si člověk po aktualizaci upravil, návrat nechá být.
    update_ok()
    (skills / "koordinator" / "SKILL.md").write_text("moje úprava", encoding="utf-8")
    check(run(launcher, "konektor-vratit", "a" * 7).returncode == 0, "návrat s upraveným skillem")
    check((skills / "koordinator" / "SKILL.md").read_text(encoding="utf-8") == "moje úprava", "úprava skillu přežila")
    (skills / "koordinator" / "SKILL.md").write_text("starší znění", encoding="utf-8")
    settings.write_bytes(before[".claude/settings.json"])

    # Nepovedené verze: spadne hned při spuštění serveru, chybí jí soubor, nebo mlčí → nenulový kód a všechno jako předtím.
    good = new.read_text(encoding="utf-8")
    serve = 'elif action == ["serve"]:\n        '
    check(good.count(serve) == 1, "místo pro rozbití konektoru")
    for name, code in (("padá", 'raise RuntimeError("rozbitý")'), ("mlčí", "sys.exit(0)")):
        new.write_text(good.replace(serve, serve + code + "\n        "), encoding="utf-8")
        done = run(new, "konektor-aktualizovat")
        check(done.returncode and "vrácen původní" in done.stderr, name + ": " + done.stderr[-300:])
        check(tree() == before, name + ": všechno jako předtím")
    new.write_text(good, encoding="utf-8")
    (nova / "connector" / "mirror.py").unlink()
    done = run(new, "konektor-aktualizovat")
    check(done.returncode and tree() == before, "chybějící soubor: " + done.stderr[-300:])
    shutil.copy(here / "connector" / "mirror.py", nova / "connector")

    # Ruční instalace z rozbaleného ZIPu: otisk je z BUILD.txt a doctor neradí instalaci z gitu.
    (nova / "BUILD.txt").write_text("v0.6.0-alpha\n" + "b" * 40 + "\npublic\n")
    check(run(new, "install", "--global", "--bez-skills", "--prepsat").returncode == 0, "instalace ze ZIPu")
    stamp = json.loads((home / ".gothelper" / "verze.json").read_text())
    check(stamp["branch"] == "v0.6.0-alpha" and stamp["commit"] == "b" * 40 and "repo" not in stamp, stamp)
    lines = []
    with patch.object(Path, "home", return_value=home):
        connect.doctor_versions(lambda ok, text: lines.append((ok, text)), bridge)
    check(len(lines) == 1 and lines[0][0] is True and "v0.6.0-alpha" in lines[0][1], lines)

    # Nečitelné nastavení Claude Code: skončit dřív, než se cokoli změní.
    settings.write_text("{rozbité", encoding="utf-8")
    broken_state = tree()
    check(run(new, "konektor-aktualizovat").returncode != 0 and tree() == broken_state, "rozbité settings.json")

print("AKTUALIZACE-OK")
