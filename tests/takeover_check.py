"""Kontrola „Převzít“ (connector/connect.py takeover), bez Abyssy a bez skutečného Clauda.
Spuštění: python3 tests/takeover_check.py  → TAKEOVER-OK. Běží v dočasné složce (vlastní HOME, most a falešný claude).

Proč (rozhodnutí 9. 12. 2026): po přepnutí účtu má jít stará session převzít – nová session na zvoleném účtu pokračuje v kopii
celé konverzace (claude --resume <id> --fork-session), ne ve shrnutí. Bez přepisu se vrátí k běžnému Navázat (start)."""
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
        raise SystemExit("takeover_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work, bin_dir = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt", tmp / "bin"
    for folder in (root, home, work, bin_dir):
        folder.mkdir(parents=True)
    seen = tmp / "argv.json"
    fake = bin_dir / "claude"
    fake.write_text("#!" + sys.executable + "\nimport json, sys\nopen(" + repr(str(seen)) + ", 'w').write(json.dumps(sys.argv[1:]))\n",
                    encoding="utf-8")
    fake.chmod(0o755)
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root), PATH=str(bin_dir) + os.pathsep + os.environ["PATH"])
    env.pop("CLAUDE_CONFIG_DIR", None)
    transcript = tmp / "prepis.jsonl"
    transcript.write_text(json.dumps({"type": "user", "message": {"content": "Oprav prosím hlídač chyb na produkci"}}) + "\n",
                          encoding="utf-8")

    def session(path):
        lines = ["idle", "", "projekt", "Oprav hlídač", "1765270000", str(work), "uuid-stare-session", "Ubuntu",
                 str(path), "Hlídač chyb", "", "/home/uzivatel/.claude"]
        (root / "session-ab12.txt").write_text("\n".join(lines), encoding="utf-8")

    def run():
        seen.unlink(missing_ok=True)
        subprocess.run([sys.executable, "-I", str(connect), "takeover", "ab12"], env=env, cwd=str(work), check=True,
                       capture_output=True, text=True)
        return json.loads(seen.read_text(encoding="utf-8"))

    # 1) Přepis existuje → celá konverzace jako kopie, první zpráva z pokyny/prevzit.txt s původním účtem.
    session(transcript)
    (root / "handoff-ab12.txt").write_text("failed\nstará chyba", encoding="utf-8")
    argv = run()
    check(argv[:4] == ["--resume", "uuid-stare-session", "--fork-session", "--"], "čekal jsem --resume <id> --fork-session: " + str(argv))
    check("/home/uzivatel/.claude" in argv[4] and "převzal" in argv[4], "první zpráva neříká, odkud se přebírá: " + argv[4])
    check((root / "handed-ab12.txt").exists(), "svitek staré session se neoznačil jako předaný")
    check(not (root / "handoff-ab12.txt").exists(), "stará značka předávky zůstala")
    check((root.parent / "pokyny" / "prevzit.txt").exists(), "chybí upravitelný text pokyny/prevzit.txt")

    # 2) Text v pokynech upravený uživatelem platí.
    (root.parent / "pokyny" / "prevzit.txt").write_text("Pokračuj, předtím účet {ucet}.\n", encoding="utf-8")
    argv = run()
    check(argv[4] == "Pokračuj, předtím účet /home/uzivatel/.claude.", "upravený text se nepoužil: " + argv[4])

    # 3) Přepis chybí → běžné Navázat se shrnutím (jen první zpráva, žádné --resume).
    (root / "handed-ab12.txt").unlink()
    session(tmp / "chybi.jsonl")
    argv = run()
    check(len(argv) == 1 and "--resume" not in argv, "bez přepisu měl přijít běžný start: " + str(argv))

print("TAKEOVER-OK")
