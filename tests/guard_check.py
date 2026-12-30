"""Kontrola hlídače „vždy se ptát“ (connector/connect.py: ask_guard, guard_text, ask_migrate, guard, install), bez Abyssy.
Spuštění: python3 tests/guard_check.py  → GUARD-OK. Nic mimo dočasnou složku nemění."""
import importlib.util
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent
script = here / "connector" / "connect.py"
spec = importlib.util.spec_from_file_location("connect", script)
connect = importlib.util.module_from_spec(spec)
spec.loader.exec_module(connect)


def check(ok, what):
    if not ok:
        raise SystemExit("guard_check: " + what)


def bash(command, cwd=None):
    return {"tool_name": "Bash", "tool_input": {"command": command}, **({"cwd": str(cwd)} if cwd else {})}


def git(folder, *args):
    subprocess.run(["git", "-C", str(folder), "-c", "user.name=t", "-c", "user.email=t@example.invalid", *args],
                   check=True, capture_output=True)


# Musí se zeptat: díry z rozboru 2.1 a 2.2 (docs/atlas-plan-guard.md) i dřívější vzory.
ASK = [
    "git push --force origin main", "git push -f", "git push origin +main", "git push origin main", "git push origin HEAD:master", "git push -u origin 'main'", "git push --force-with-lease",
    "git push origin --delete stara", "git push origin :stara",
    "git reset --hard HEAD~1", "git clean -fd", "git stash", "git pull --autostash",
    "git checkout -- .", "git checkout .", "git restore .", "git branch -D vetev", "git branch --delete --force vetev",
    "git worktree remove --force ../wt", "git worktree remove -f ../wt",
    "rm -rf build", "rm -fr build", "rm -r -f build", "rm --recursive --force build", "rm -R -f build", "rm build -rf",
    "find . -name '*.log' -delete",
    "bash <<'EOF'\nrm -rf /tmp/x\nEOF", "ssh prod <<EOF\ngit reset --hard\nEOF", "mysql db <<SQL\nDROP TABLE users;\nSQL",
    "cd x && sh <<-EOF\n\tgit push --force\n\tEOF", "cat <<'EOF' | bash\nrm -rf x\nEOF",
    "php artisan tinker --execute 'cache()->flush()'", "cat .env", "grep DB_ /srv/app/.env.production",
    "cat ~/.ssh/id_ed25519", "head ~/.claude/.credentials.json", "scp prod:/srv/app/.env .", "echo 'TRUNCATE TABLE a' | mysql",
]
# Nesmí se ptát: běžná práce a heredoc jako data (commit zpráva, soubor přes cat).
PASS = [
    "git push -u origin vetev", "git status", "git stash list", "git branch -d hotova",
    "git branch -a --format='%(refname)'", "git restore --staged .", "git checkout -b nova", "git checkout main",
    "rm soubor.txt", "rm -r prazdna", "rm -f soubor", "find . -name '*.log'", "git worktree remove ../wt",
    "git commit -F - <<'EOF'\nrm -rf a git push --force\nEOF", "cat > a.sh <<'EOF'\nrm -rf build\nEOF",
    "git log --oneline -5", "cat .env.example", "cat ~/.ssh/id_rsa.pub", "grep -n \"\\\\.env\" CLAUDE.md", "ls -la .env",
]

with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root = tmp / "Gothelper" / "bridge"
    root.mkdir(parents=True)
    for command in ASK:
        check(connect.ask_guard(root, bash(command)), "nezeptal se u: " + command)
    for command in PASS:
        check(not connect.ask_guard(root, bash(command)), "zbytečně se ptá u: " + command + " (" + connect.ask_guard(root, bash(command)) + ")")
    check(not connect.ask_guard(root, {"tool_name": "Read", "tool_input": {"file_path": "x"}}), "soudí jiný nástroj než Bash")

    # Migrace: soubor z verze 1 s vlastním vzorem a vlastní úpravou rm -rf → nové vzory doplněné, úpravy zůstanou.
    rules = root.parent / connect.ASK_FILE
    old = ("režim = ptát\n"
           "vynucený push (přepíše historii na GitHubu) = " + connect.ASK_REPLACED["vynucený push (přepíše historii na GitHubu)"] + "\n"
           "rm -rf (smaže složku natrvalo) = \\brm\\s+-rf\\b\n"
           "můj vzor = \\bdeploy\\b\n")
    rules.write_text(old, encoding="utf-8")
    check(connect.ask_guard(root, bash("git push origin +main")), "migrace nepřepsala starý vzor force push")
    check(connect.ask_guard(root, bash("./deploy now")), "migrace smazala vlastní vzor")
    check(not connect.ask_guard(root, bash("rm --recursive --force x")), "migrace přepsala vlastní úpravu vzoru")
    check(connect.ask_guard(root, bash("find . -delete")), "migrace nedoplnila nový vzor")
    text = rules.read_text(encoding="utf-8")
    check("# vzory verze " + str(connect.ASK_VERSION) in text, "migrace nezapsala verzi")
    check(connect.ask_migrate(text) is None, "migrace by proběhla znovu")
    # Smazaný vzor se po migraci nevrátí.
    rules.write_text("\n".join(l for l in text.splitlines() if not l.startswith("find -delete")) + "\n", encoding="utf-8")
    check(not connect.ask_guard(root, bash("find . -delete")), "smazaný vzor se vrátil")
    # Vypnuto = nic se neptá.
    rules.write_text("# vzory verze 2\nrežim = vypnuto\n", encoding="utf-8")
    check(not connect.ask_guard(root, bash("rm -rf x")), "vypnutý hlídač se ptá")
    rules.unlink()

    # Soubor verze 3 s ručně dopsaným vzorem (jiný popis): nezdvojí se. Smazaný starší výchozí vzor se zvednutím verze nevrátí.
    main_rule = next(l for l in connect.ASK_DEFAULT.splitlines() if l.startswith("push do hlavní větve"))
    pattern = main_rule.partition(" = ")[2]
    three = "\n".join(l for l in connect.ASK_DEFAULT.replace("# vzory verze 4", "# vzory verze 3").splitlines()
                      if not l.startswith(("push do hlavní větve", "find -delete"))) + "\n"
    migrated = connect.ask_migrate(three)
    check(migrated.count(pattern) == 1 and main_rule in migrated, "migrace z verze 3 nedoplnila push do hlavní větve")
    check("find -delete" not in migrated, "migrace z verze 3 vrátila smazaný vzor")
    migrated = connect.ask_migrate(three + "můj push = " + pattern + "\n")
    check(migrated.count(pattern) == 1 and "můj push = " in migrated, "migrace zdvojila ručně dopsaný vzor")

    # Push bez názvu větve (quest:329): rozhoduje větev, na které složka opravdu je.
    on_main, on_work, detached = tmp / "hlavni", tmp / "prac ovni", tmp / "oddeleny"
    for folder, branch in ((on_main, "main"), (on_work, "prace"), (detached, "main")):
        folder.mkdir()
        git(folder, "init", "-q", "-b", branch)
        git(folder, "commit", "-q", "--allow-empty", "-m", "a")
    git(on_work, "branch", "main")
    git(detached, "checkout", "-q", "--detach")
    (on_main / "soubor").write_text("x", encoding="utf-8")
    helper = "git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push"
    bare = ["git push", "git push origin", "git push origin HEAD", "git push -u origin HEAD", "git push -u origin @", "git push 2>&1 | tail -3",
            "git status && git push", "(git push)", "GIT_TRACE=1 git push", "bash -lc \"git push\"", "git push # hotovo", helper,
            helper + " origin HEAD", "git push \\\n  origin HEAD", "git push -o ci.skip", "git push --follow-tags",
            "git push -u origin \"$(git branch --show-current)\"", "git push > /tmp/log"]
    for command in bare:
        check(connect.ask_guard(root, bash(command, on_main)), "na main se nezeptal u: " + command)
        got = connect.ask_guard(root, bash(command, on_work))
        check(not got, "na pracovní větvi se zbytečně ptá u: " + command + " (" + got + ")")
    for command, cwd in [
        ("git -C " + str(on_main) + " push", on_work), ("cd " + str(on_main) + " && git push", on_work),
        ("ls; cd " + str(on_main) + "; git add . ; git push", on_work), ("git checkout main && git merge prace && git push", on_work),
        ("git switch main; git push", on_work),
        ("git -C '" + str(on_work) + "' checkout main && git -C '" + str(on_work) + "' push", tmp), ("git checkout - && git push", on_work), ("git checkout soubor && git push", on_main),
        ("git push --all", on_work), ("git push --mirror", on_work), ("git push origin :", on_work), ("git push origin prace:main", on_work),
        ("git push origin \"$VETEV\"", on_work), ("cd $SLOZKA && git push", on_work), ("git push", tmp / "neni"), ("git push", tmp),
    ]:
        check(connect.ask_guard(root, bash(command, cwd)), "nezeptal se u: " + command + " v " + cwd.name)
    for command, cwd in [
        ("cd '" + str(on_work) + "' && git push", on_main), ("git -C \"" + str(on_work) + "\" push", on_main),
        ("git checkout -b nova && git push -u origin HEAD", on_main), ("git switch -c nova && git push", on_main),
        ("git fetch origin", on_main), ("git log --oneline -3", on_main), ("git pull", on_main), ("grep -rn 'git push' docs", on_main),
        ("git push --dry-run", on_main), ("git push --tags", on_main), ("git push origin v1.0", on_main), ("git push origin prace", on_main),
        ("git push", detached), ("npm run push", on_main),
    ]:
        got = connect.ask_guard(root, bash(command, cwd))
        check(not got, "zbytečně se ptá u: " + command + " v " + cwd.name + " (" + got + ")")
    # Větev, která podle nastavení gitu posílá do main, i když se jmenuje jinak.
    git(on_work, "config", "branch.prace.merge", "refs/heads/main")
    check(not connect.ask_guard(root, bash("git push", on_work)), "simple: git takový push sám odmítne, není se na co ptát")
    git(on_work, "config", "push.default", "upstream")
    check(connect.ask_guard(root, bash("git push", on_work)), "push.default=upstream do main prošel")
    git(on_work, "config", "push.default", "simple")
    git(on_work, "config", "remote.origin.push", "HEAD:refs/heads/main")
    check(connect.ask_guard(root, bash("git push", on_work)), "remote.origin.push do main prošel")
    # Kdo si vzor smaže, toho se hlídač na holý push neptá, ani když větev nejde zjistit.
    rules.write_text(three.replace("# vzory verze 3", "# vzory verze 4"), encoding="utf-8")
    check(not connect.ask_guard(root, bash("git push", on_main)) and not connect.ask_guard(root, bash("git push", tmp / "neni")),
          "holý push se ptá i bez vzoru")
    rules.unlink()

    # Hook „guard“ jako proces: bez Abyssy (most bez online stavu), rozbitý vstup = zeptat se, běžný příkaz = nic.
    env = dict(os.environ, GOTHELPER_BRIDGE_DIR=str(root))

    def run(stdin):
        out = subprocess.run([sys.executable, str(script), "guard"], input=stdin, capture_output=True, text=True, env=env, timeout=20)
        check(out.returncode == 0, "guard skončil chybou: " + out.stderr)
        return json.loads(out.stdout)["hookSpecificOutput"]["permissionDecision"] if out.stdout.strip() else ""

    check(run(json.dumps(bash("rm -rf /tmp/x"))) == "ask", "guard proces se nezeptal")
    check(run(json.dumps(bash("ls -la"))) == "", "guard proces se ptá u ls")
    check(run("tohle není json") == "ask", "guard propustil rozbitý vstup")
    check("vždy se ptát" in (root.parent / connect.LOG_FILE).read_text(encoding="utf-8"), "guard nezapsal do záznamu")

# G2: pravidla pro tajemství v settings.json – doplní chybějící, vlastní nechá, podruhé nic nezdvojí.
data = {"permissions": {"ask": ["Bash(git push *)"], "allow": ["Read(x)"]}}
connect.add_secret_rules(data)
connect.add_secret_rules(data)
ask = data["permissions"]["ask"]
check(ask[0] == "Bash(git push *)" and len(ask) == len(set(ask)) == 1 + len(connect.SECRET_ASK), "pravidla pro tajemství: " + str(ask))
check("Read(//**/.env)" in ask and "Edit(~/.ssh/**)" in ask, "chybí základní pravidla pro tajemství")

print("GUARD-OK")
