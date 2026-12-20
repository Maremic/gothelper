"""Kontrola účtu pro pultová volání Clauda (connector/connect.py, pult_env): po přepnutí účtu v Abysse (ucet.txt)
jedou rozdělení Nového úkolu, předávka i Haiku na novém účtu bez restartu.
Spuštění: python3 tests/account_check.py  → ACCOUNT-OK. Běží v dočasné složce (vlastní HOME i most), nic jiného nemění."""
import importlib.util
import os
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("account_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    os.environ["HOME"] = str(tmp)
    os.environ["CLAUDE_CONFIG_DIR"] = str(tmp / ".claude-firma")
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)
    root = tmp / "most"
    root.mkdir()
    (tmp / ".claude").mkdir()
    (tmp / ".claude-firma").mkdir()
    (tmp / ".claude-firma" / connect.ACCOUNT_MARK).write_text("info\n")

    check(connect.pult_env(root)["CLAUDE_CONFIG_DIR"] == str(tmp / ".claude-firma"), "bez volby má zůstat zděděný účet")
    (root / "ucet.txt").write_text(str(tmp / ".claude"))   # Abyssa píše bez konce řádku
    check("CLAUDE_CONFIG_DIR" not in connect.pult_env(root), "volba ~/.claude = výchozí účet bez CLAUDE_CONFIG_DIR")
    os.environ.pop("CLAUDE_CONFIG_DIR")
    (root / "ucet.txt").write_text(str(tmp / ".claude-firma") + "\n")
    env = connect.pult_env(root, GOTHELPER_QUIET="1")
    check(env.get("CLAUDE_CONFIG_DIR") == str(tmp / ".claude-firma") and env["GOTHELPER_QUIET"] == "1", "přepnutí na druhý účet se neprojevilo")
    (root / "ucet.txt").write_text(str(tmp / ".claude-smazany"))
    check("CLAUDE_CONFIG_DIR" not in connect.pult_env(root), "neznámá složka nesmí projít")
print("ACCOUNT-OK")
