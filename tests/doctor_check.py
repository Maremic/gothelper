"""Kontrola doctora (connector/connect.py: doctor_versions, doctor_logins, doctor_transcript, doctor_secrets, doctor_telemetry, install-app), bez Abyssy.
Spuštění: python3 tests/doctor_check.py  → DOCTOR-OK. Běží v dočasné složce (vlastní HOME, most i git), nic jiného nemění.

Proč (rozhodnutí 8. 12. 2026): doctor hlídá, že Abyssa sedí s Claude Code a s main. Musí poznat nesloučenou větev, brzy
propadlé přihlášení a změněný formát přepisu – a nesmí plašit, když je všechno v pořádku."""
import importlib.util
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("doctor_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    home, root = tmp / "home", tmp / "Gothelper" / "bridge"
    for folder in (home / ".claude" / "projects" / "p", root):
        folder.mkdir(parents=True)
    os.environ.update(HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    os.environ.pop("CLAUDE_CONFIG_DIR", None)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    c = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(c)
    acc = home / ".claude"

    def run(check_fn, *args):
        out = []
        check_fn(lambda ok, text: out.append((ok, text)), *args)
        return out

    # 4. přihlášení: za 2 dny = varování, za 20 dní = v pořádku
    for days, ok in ((2, False), (20, True)):
        (acc / ".credentials.json").write_text(json.dumps({"claudeAiOauth": {"refreshTokenExpiresAt": (time.time() + days * 86400) * 1000}}))
        check(run(c.doctor_logins, [acc])[0][0] is ok, "přihlášení za " + str(days) + " dní má být " + str(ok))

    # 5. přepis: úplný projde, bez toolUseResult a ai-title nahlásí, co chybí
    full = [
        {"type": "assistant", "timestamp": "t", "cwd": "/x", "message": {"content": [{"type": "text", "text": "a"}, {"type": "tool_use", "id": "1", "name": "Bash", "input": {}}]}},
        {"type": "user", "toolUseResult": {}, "message": {"content": [{"type": "tool_result", "tool_use_id": "1", "content": "ok"}]}},
        {"type": "ai-title", "aiTitle": "Název"},
    ]
    path = acc / "projects" / "p" / "a.jsonl"
    path.write_text("".join(json.dumps(r) + "\n" for r in full))
    check(run(c.doctor_transcript, [acc]) [0][0] is True, "úplný přepis má projít")
    path.write_text("".join(json.dumps({k: v for k, v in r.items() if k != "toolUseResult"}) + "\n" for r in full[:2]))
    result = run(c.doctor_transcript, [acc])[0]
    check(result[0] is False and "toolUseResult" in result[1] and "ai-title" in result[1], "chybějící klíče přepisu: " + result[1])

    # 1. + S2: install-app z nesloučené větve → otisk, záloha exe, doctor hlásí nesloučenou větev
    repo = tmp / "repo"
    (repo / "windows").mkdir(parents=True)
    (repo / "connector").mkdir()
    (repo / "windows" / "Spustit.cmd").write_text("rem")
    g = lambda *a: subprocess.run(["git", "-C", str(repo), *a], check=True, capture_output=True)
    g("init", "-q", "-b", "main")
    g("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "--allow-empty", "-m", "main")
    g("update-ref", "refs/remotes/origin/main", "HEAD")
    g("checkout", "-q", "-b", "vetev")
    g("add", "-A")
    g("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "větev")
    c.BASE = repo / "connector"
    app = root.parent / "app"
    (app / "windows").mkdir(parents=True)
    (app / "windows" / "Abyssa.exe").write_text("stará")
    premium = tmp / "premium"
    (premium / "windows").mkdir(parents=True)
    (premium / "windows" / "abyssa.png").write_text("abyssa")
    os.environ["GOTHELPER_PREMIUM_DIR"] = str(premium)
    try:
        c.install_app(root)
    finally:
        del os.environ["GOTHELPER_PREMIUM_DIR"]
    check((app / "windows" / "abyssa.png").read_text() == "abyssa", "install-app: prémiová grafika z GOTHELPER_PREMIUM_DIR chybí")
    stamp = json.loads((app / "verze.json").read_text())
    check(stamp["branch"] == "vetev" and stamp["repo"] == str(repo), "otisk verze: " + str(stamp))
    check((app / "windows" / "Abyssa.exe").read_text() == "stará", "install-app nesmí přepsat exe")
    check(any(p.name.startswith("Abyssa-pred-") for p in (app / "windows").iterdir()), "záloha exe chybí")
    (app / "windows" / "Pult.cs").write_text("//")
    os.utime(app / "windows" / "Pult.cs", (time.time() + 300, time.time() + 300))
    check("starší než zdrojáky" in run(c.doctor_versions, root)[0][1], "exe starší než .cs má hlásit")
    os.utime(app / "windows" / "Abyssa.exe", (time.time() + 600, time.time() + 600))
    versions = run(c.doctor_versions, root)
    check("starší" not in versions[0][1], "čerstvé exe nemá hlásit: " + versions[0][1])
    check(versions[0][0] is False and "NESLOUČENÉ" in versions[0][1], "nesloučená větev: " + versions[0][1])
    check(versions[1][0] is None, "konektor bez otisku = neznámá verze")
    g("checkout", "-q", "main")
    g("merge", "-q", "vetev")
    g("update-ref", "refs/remotes/origin/main", "HEAD")
    check(run(c.doctor_versions, root)[0][0] is True, "po sloučení má aplikace sedět: " + run(c.doctor_versions, root)[0][1])
    (repo / "connector" / "x.py").write_text("#")
    g("add", "-A")
    g("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "jen konektor")
    g("update-ref", "refs/remotes/origin/main", "HEAD")
    check(run(c.doctor_versions, root)[0][0] is True, "commit jen v konektoru nemá aplikaci dělat pozadu: " + run(c.doctor_versions, root)[0][1])
    (repo / "windows" / "Novy.cs").write_text("//")
    g("add", "-A")
    g("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "aplikace")
    g("update-ref", "refs/remotes/origin/main", "HEAD")
    check("pozadu" in run(c.doctor_versions, root)[0][1], "commit v aplikaci má hlásit pozadu")

    # G3: instalace z jiné větve nepřepíše potichu nainstalovanou verzi
    c.install_app(root)  # main (nainstalováno: commit „aplikace“)
    g("checkout", "-q", "-b", "jina", "HEAD~1")
    try:
        c.install_app(root)
        check(False, "install-app z větve bez nainstalovaných commitů má skončit")
    except SystemExit as stop:
        check("aplikace" in str(stop) and "--prepsat" in str(stop), "varování má vypsat ztracený commit: " + str(stop))
    check(json.loads((app / "verze.json").read_text())["branch"] == "main", "po varování se otisk nesmí změnit")
    c.install_app(root, force=True)
    check(json.loads((app / "verze.json").read_text())["branch"] == "jina", "--prepsat má instalovat")
    g("checkout", "-q", "main")
    c.install_app(root)  # main obsahuje „jina“ (předek) → bez varování
    check(json.loads((app / "verze.json").read_text())["branch"] == "main", "novější větev má projít bez --prepsat")
    stamp = json.loads((app / "verze.json").read_text())
    stamp["commit"] = "0" * 40
    (app / "verze.json").write_text(json.dumps(stamp))
    check("nezná" in c.overwrite_problem(stamp, repo), "neznámý commit má varovat")

    # 6. G4 sken tajemství: bez gitleaks varuje; s ním a se zapnutým hookem v klonu Abyssy projde, bez hooku varuje.
    real_which = c.shutil.which
    c.shutil.which = lambda name: None
    check(run(c.doctor_secrets)[0][0] is False, "bez gitleaks má doctor varovat")
    fake = tmp / "bin" / "gitleaks"
    fake.parent.mkdir()
    fake.write_text("#!/bin/sh\necho 8.30.1\n")
    fake.chmod(0o755)
    c.shutil.which = lambda name: str(fake)
    clone = tmp / "klon"
    (clone / "tools" / "git-hooks").mkdir(parents=True)
    (clone / "tools" / "git-hooks" / "pre-commit").write_text("#!/bin/sh\n")
    subprocess.run(["git", "init", "-q", str(clone)], check=True)
    (home / ".gothelper").mkdir(exist_ok=True)
    (home / ".gothelper" / "verze.json").write_text(json.dumps({"repo": str(clone)}))
    check(run(c.doctor_secrets)[0][0] is False, "bez core.hooksPath má doctor varovat")
    subprocess.run(["git", "-C", str(clone), "config", "core.hooksPath", "tools/git-hooks"], check=True)
    result = run(c.doctor_secrets)[0]
    check(result[0] is True and "8.30.1" in result[1], "se zapnutým hookem má projít: " + str(result))
    # Nastavení zapnuté, ale stará větev soubor hooku nemá: varovat a neradit nastavení, které už platí.
    (clone / "tools" / "git-hooks" / "pre-commit").unlink()
    result = run(c.doctor_secrets)[0]
    check(result[0] is False and "přepni" in result[1] and "git config" not in result[1], "chybějící soubor hooku: " + str(result))
    c.shutil.which = real_which

    # 7. K3 telemetrie: nezapojená = jen poznámka; zapojená a služba stojí = varování; běží + čerstvá data = v pořádku.
    check(run(c.doctor_telemetry, [acc])[0][0] is None, "bez sběrače i env má být jen poznámka")
    (acc / "settings.json").write_text(json.dumps({"env": {"CLAUDE_CODE_ENABLE_TELEMETRY": "1",
                                                            "OTEL_EXPORTER_OTLP_ENDPOINT": "http://127.0.0.1:4318"}}))
    state = tmp / "otelcol-stav"
    state.write_text("inactive")
    systemctl = tmp / "bin" / "systemctl"
    systemctl.write_text("#!/bin/sh\ncat " + str(state) + "\n")
    systemctl.chmod(0o755)
    os.environ["PATH"] = str(systemctl.parent) + os.pathsep + os.environ["PATH"]
    result = run(c.doctor_telemetry, [acc])[0]
    check(result[0] is False and "služba otelcol inactive" in result[1], "stojící služba má varovat: " + str(result))
    state.write_text("active")
    otel = home / ".gothelper" / "otel"
    otel.mkdir(parents=True)
    result = run(c.doctor_telemetry, [acc])[0]
    check(result[0] is False and "zatím nic není" in result[1], "bez dat má varovat: " + str(result))
    (otel / "metrics.jsonl").write_text("{}\n")
    result = run(c.doctor_telemetry, [acc])[0]
    check(result[0] is True, "běžící služba s daty má projít: " + str(result))
    # Po víkendu: data i poslední práce jsou tři dny staré a právě začala nová session → žádný planý poplach.
    weekend = time.time() - 3 * 86400
    os.utime(otel / "metrics.jsonl", (weekend, weekend))
    talks = acc / "projects" / "projekt-telemetrie"
    talks.mkdir(parents=True)
    for name, stamp in (("patek.jsonl", weekend), ("prave-ted.jsonl", time.time())):
        (talks / name).write_text("{}\n")
        os.utime(talks / name, (stamp, stamp))
    result = run(c.doctor_telemetry, [acc])[0]
    check(result[0] is True, "po dnech bez práce nemá varovat: " + str(result))
    # Pracovalo se včera, data skončila před třemi dny → sběr opravdu nefunguje.
    os.utime(talks / "patek.jsonl", (time.time() - 86400, time.time() - 86400))
    result = run(c.doctor_telemetry, [acc])[0]
    check(result[0] is False and "nic nepřibylo" in result[1], "sběr bez nových dat má varovat: " + str(result))
    (otel / "metrics.jsonl").touch()
    other = home / ".claude-firma"
    other.mkdir()
    result = run(c.doctor_telemetry, [acc, other])[0]
    check(result[0] is False and ".claude-firma" in result[1], "účet bez env má varovat: " + str(result))

    # Čistá instalace (ohlas z Macu 30. 12. 2026): session běží, ale žádné zadání ještě nebylo, takže není ani přepis. Dřív z toho
    # vznikl quest „nesedí přepisy konverzací“ a zůstal viset, i když doctor o chvíli později hlásil v pořádku.
    fresh = tmp / "cista"
    (fresh / ".claude" / "sessions").mkdir(parents=True)
    (fresh / ".claude" / "sessions" / "1.json").write_text(json.dumps(dict(dict.fromkeys(c.DOCTOR_CARD_KEYS, "x"), pid=os.getpid())))
    fake = tmp / "claude"
    fake.write_text("#!/bin/sh\necho '9.9.9 (Claude Code)'\n")
    fake.chmod(0o755)
    c.claude_cli = lambda: str(fake)
    c.Path.home, real_home = staticmethod(lambda: fresh), c.Path.home

    def talks_line():
        return next((ok, text) for ok, text in c.doctor_check() if "přepisy konverzací" in text)
    try:
        check(talks_line()[0] is None, "bez první konverzace nejde přepisy ověřit: " + str(talks_line()))
        c.doctor_auto_run(root, "9.9.9 (Claude Code)")
        check(not c.DOCTOR_SEEN.exists() and not any(c.DOCTOR_QUEST in q[2] for q in c.quests(root)), "čistá instalace nesmí založit quest ani se odbýt")
        (fresh / ".claude" / "history.jsonl").write_text("{}\n")
        check(talks_line()[0] is False, "zadání už bylo a přepis chybí = opravdová závada")
        (fresh / ".claude" / "projects" / "p").mkdir(parents=True)
        (fresh / ".claude" / "projects" / "p" / "a.jsonl").write_text("{}\n")
        check(talks_line()[0] is True, "s přepisem má projít")
    finally:
        c.Path.home = real_home
    # Quest z doctora se odškrtne sám, jakmile už není co hlásit.
    c.doctor_quest(root, c.DOCTOR_QUEST + "9.9.9 nesedí přepisy konverzací")
    c.doctor_check = lambda: [(True, "vše")]
    c.doctor_auto_run(root, "9.9.9 (Claude Code)")
    left = [q for q in c.quests(root) if c.DOCTOR_QUEST in q[2]]
    check(len(left) == 1 and left[0][0], "quest z doctora se měl odškrtnout: " + str(left))

print("DOCTOR-OK")
