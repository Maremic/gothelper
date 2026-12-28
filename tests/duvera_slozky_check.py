"""Dialog „Trust this folder?“ (connector/connect.py trust_dialog_keys, trust_card, quest:259) v opravdovém tmuxu, bez Clauda.
Spuštění: python3 tests/duvera_slozky_check.py  → DUVERA-SLOZKY-OK (bez tmuxu jen část s obrazovkou).

Proč (28. 12. 2026): session z pultu stály ve skrytém terminálu na dotazu, jestli věřit složce, a v pultu nebyly vidět.
Hlavní pravidlo: bez kliknutí člověka se složce nikdy nevěří."""
import importlib.util
import os
import shutil
import subprocess
import sys
import tempfile
import threading
import time
from pathlib import Path

spec = importlib.util.spec_from_file_location("connect", Path(__file__).resolve().parent.parent / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
spec.loader.exec_module(connect)

# Opsáno z Claude Code 2.1.358.
DIALOG = """ Trust this folder?
 /home/user/project
 Files here can run code without asking. Learn more
 {a}No, exit
 {b}Yes, I trust this folder
 enter to confirm · esc to cancel
"""
P, N = "\u276f ", "  "


def check(ok, what):
    if not ok:
        raise SystemExit("duvera_slozky_check: " + what)


keys = connect.trust_dialog_keys
check(keys(DIALOG.format(a=P, b=N)) == "Down", "předvybrané No, exit: nejdřív najet na Yes, ne Enter")
check(keys(DIALOG.format(a=N, b=P)) == "Enter", "kurzor na Yes: potvrdit")
check(keys(DIALOG.format(a=P, b=N), connect.TRUST_NO) == "Enter", "odmítnutí: potvrdit No, exit")
check(keys(DIALOG.format(a=N, b=P), connect.TRUST_NO) == "Up", "odmítnutí: vrátit se na No, exit")
check(keys("Trust this folder?\nYes, I trust this folder\n\u276f \n  auto mode on") is None, "text v konverzaci není dialog")
check(keys(DIALOG.format(a=N, b=N)) is None, "bez kurzoru nic nemačkat")
check(keys(DIALOG.format(a=P, b=N).replace("Yes, I trust this folder", "Something new")) is None, "neznámá podoba: nic nemačkat")
check(keys("") is None, "prázdné okno")
check(connect.account_dialog_keys(DIALOG.format(a=P, b=N)) is None, "hlídač účtu nesmí sahat na dialog důvěry")

# Náhradní Claude: kreslí stejný dialog a zapíše, co člověk vybral.
FAKE = '''import sys, termios, tty
tty.setcbreak(0)
at = 0
while True:
    rows = [("\\u276f " if i == at else "  ") + name for i, name in enumerate(["No, exit", "Yes, I trust this folder"])]
    print("\\033[2J\\033[H Trust this folder?\\n /home/user/project\\n " + "\\n ".join(rows) + "\\n enter to confirm · esc to cancel", flush=True)
    key = sys.stdin.read(1)
    if key == "\\033":
        key = sys.stdin.read(2)[-1]
        at = 1 if key == "B" else 0 if key == "A" else at
    elif key in "\\r\\n":
        open(sys.argv[1], "w").write("yes" if at else "no")
        print("\\033[2J\\033[Hhotovo", flush=True)
        sys.stdin.read(1)
'''


def run(choice):
    """Pustí hlídač na náhradní dialog; choice = na co se v kartě klikne (None = na nic). Vrací (co dialog dostal, text karty)."""
    with tempfile.TemporaryDirectory() as folder:
        folder = Path(folder)
        root = folder / "bridge"
        root.mkdir()
        (folder / "fake.py").write_text(FAKE, encoding="utf-8")
        tmux = ["tmux", "-S", str(folder / "s"), "-f", "/dev/null", "-u"]
        pane = subprocess.run(tmux + ["new-session", "-d", "-P", "-F", "#{pane_id}", "-x", "100", "-y", "30", "-c", str(folder),
                                      sys.executable, str(folder / "fake.py"), str(folder / "out")],
                              capture_output=True, text=True, check=True).stdout.strip()
        os.environ["TMUX"] = str(folder / "s") + ",0,0"   # hlídač se ptá serveru, ve kterém session běží
        connect.shared = lambda: root
        watch = threading.Thread(target=connect.watch_account_dialog, args=(pane, 2), daemon=True)
        try:
            watch.start()
            until, card = time.time() + 15, None
            while not card and time.time() < until:
                card = next(iter(root.glob("ask-*.txt")), None)
                time.sleep(0.1)
            check(card, "karta v pultu se neobjevila")
            text = card.read_text(encoding="utf-8")
            if choice is None:
                time.sleep(3)
                check(card.exists(), "karta zmizela, i když dialog pořád stojí")
            else:
                (root / card.name.replace("ask-", "answer-")).write_text("option\n" + choice, encoding="utf-8")
                watch.join(20)
                check(not watch.is_alive(), "hlídač po odpovědi neskončil")
            out = folder / "out"
            return (out.read_text() if out.exists() else ""), text
        finally:
            subprocess.run(tmux + ["kill-server"], capture_output=True)
            watch.join(20)
            check(not list(root.glob("ask-*.txt")), "po konci session zůstala karta viset")


if shutil.which("tmux"):
    answer, card = run(None)
    check(answer == "", "bez kliknutí se nesmí nic potvrdit")
    check("potvrzení složky" in card and connect.TRUST_YES in card and "Složka: " in card, "karta neříká, co se potvrzuje")
    check(run(connect.TRUST_YES)[0] == "yes", "kliknutí na Věřit nedošlo do dialogu")
    check(run(connect.TRUST_NO)[0] == "no", "kliknutí na Nevěřit nedošlo do dialogu")
print("DUVERA-SLOZKY-OK")
