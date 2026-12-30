"""G5: sken tajemství před git commit/push (connector/connect.py: git_secret_scan, v hlídači guard) a začernění
výstupu Bash (mask_tool_output, hook PostToolUse). Spuštění: python3 tests/secret_scan_check.py → SCAN-OK.
Běží v dočasné složce (vlastní git repo a most), nic jiného nemění. Bez gitleaks se část s gitem přeskočí.

Proč (docs/atlas-plan-guard.md G5, 14. 12. 2026): Claude nesmí potichu commitnout nebo pushnout klíč a token,
který uvidí ve výstupu příkazu, nemá dostat celý (ať ho nepřepíše do souboru nebo zprávy)."""
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
from contextlib import redirect_stdout
from pathlib import Path

here = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(here / "connector"))
import connect as c  # noqa: E402


def check(ok, what):
    if not ok:
        raise SystemExit("secret_scan_check: " + what)


token = "ghp_" + "A1b2C3d4E5f6G7h8I9j0K1l2M3n4O5p6Q7r8"

# Výstup Bash: tajemství začerněné + upozornění; čistý výstup beze změny a bez výpisu.
for response, masked in (({"stdout": "GH=" + token + "\n", "stderr": "", "interrupted": False}, True),
                         ({"stdout": "On branch main\n", "stderr": "", "interrupted": False}, False)):
    buffer = io.StringIO()
    with redirect_stdout(buffer):
        c.mask_tool_output({"tool_name": "Bash", "tool_response": response})
    if not masked:
        check(buffer.getvalue() == "", "čistý výstup se nemá přepisovat")
        continue
    out = json.loads(buffer.getvalue())["hookSpecificOutput"]
    check(out["hookEventName"] == "PostToolUse" and token not in json.dumps(out), "výstup Bash neskrytý: " + str(out))
    check(out["updatedToolOutput"]["interrupted"] is False and "[skryto]" in out["updatedToolOutput"]["stdout"], "tvar výstupu")
    check("Neopakuj" in out["additionalContext"], "chybí upozornění Claudovi")
buffer = io.StringIO()
with redirect_stdout(buffer):
    c.mask_tool_output({"tool_name": "Read", "tool_response": {"stdout": token}})
check(buffer.getvalue() == "", "maskuje se jen Bash")

# Složka gitu z příkazu.
check(c.git_scan_folder("cd ~/wt-x && git commit -m a", "/x") == Path.home() / "wt-x", "cd na začátku")
check(c.git_scan_folder("git -C /repo push", "/x") == Path("/repo"), "git -C")
check(c.git_scan_folder("git -c 'a.b=c d' -C '/muj repo' push", "/x") == Path("/muj repo"), "-C za jinou volbou, cesta s mezerou")
check(c.git_scan_folder("git -C /jine status; git push", "/x") == Path("/x"), "-C patří jinému příkazu než push")
check(c.git_secret_scan("git status && ls", "/") == "", "jiný git příkaz se neskenuje")

if not (shutil.which("gitleaks") or (Path.home() / ".local" / "bin" / "gitleaks").exists()):
    print("SCAN-OK (bez gitleaks: část s gitem přeskočena)")
    raise SystemExit(0)

with tempfile.TemporaryDirectory() as tmp:
    repo, bare = Path(tmp) / "repo", Path(tmp) / "bare.git"
    g = lambda *a: subprocess.run(["git", "-C", str(repo), *a], check=True, capture_output=True)  # noqa: E731
    subprocess.run(["git", "init", "-q", "--bare", str(bare)], check=True)
    subprocess.run(["git", "init", "-q", "-b", "main", str(repo)], check=True)
    g("config", "user.email", "t@t"), g("config", "user.name", "t")
    (repo / "README").write_text("ahoj\n")
    g("add", "-A"), g("commit", "-qm", "init"), g("remote", "add", "origin", str(bare)), g("push", "-q", "-u", "origin", "main")

    (repo / "a.py").write_text('k = "' + token + '"\n')
    check("a.py:1" in c.git_secret_scan("git add -A && git commit -m x", str(repo)), "nový soubor s klíčem před add+commit")
    check(c.git_secret_scan("git commit -m x", str(repo)) == "", "bez add se nesledovaný soubor necommitne")
    g("add", "a.py")
    check("a.py:1" in c.git_secret_scan("git commit -m x", str(repo)), "klíč v indexu před commitem")
    g("commit", "-qm", "klic")
    check("a.py:1" in c.git_secret_scan("git -C " + str(repo) + " push", "/"), "klíč v commitu před pushem")
    # quest:330: hodnota -c v uvozovkách s mezerou (přihlášení přes gh) sken dřív úplně přeskočila.
    for options in ("-c credential.helper= -c 'credential.helper=!gh auth git-credential'",
                    '-c "credential.helper=!gh auth git-credential"', "-c credential.helper='!gh auth git-credential'",
                    "-c 'a.b=c d' -C '" + str(repo) + "'"):
        check("a.py:1" in c.git_secret_scan("git " + options + " push", str(repo)), "push s volbou v uvozovkách: " + options)
    g("push", "-q")
    check(c.git_secret_scan("git push", str(repo)) == "", "už pushnutý commit znovu nehlásit")

    # Hlídač jako proces: klíč v indexu → zeptat se.
    (repo / "b.py").write_text('k2 = "' + token.replace("A1", "Z9") + '"\n')
    g("add", "b.py")
    root = Path(tmp) / "Gothelper" / "bridge"
    root.mkdir(parents=True)
    env = dict(os.environ, GOTHELPER_BRIDGE_DIR=str(root))
    stdin = json.dumps({"tool_name": "Bash", "cwd": str(repo), "tool_input": {"command": "git commit -m b"}})
    out = subprocess.run([sys.executable, str(here / "connector" / "connect.py"), "guard"], input=stdin,
                         capture_output=True, text=True, env=env, timeout=20)
    decision = json.loads(out.stdout or "{}").get("hookSpecificOutput", {})
    check(decision.get("permissionDecision") == "ask" and "b.py" in decision.get("permissionDecisionReason", ""),
          "hlídač se před commitem s klíčem nezeptal: " + out.stdout + out.stderr)

print("SCAN-OK")
