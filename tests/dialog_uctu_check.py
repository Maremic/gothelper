"""Dialog „session patří jinému účtu“ (connector/connect.py account_dialog_keys, quest:215), bez tmuxu a bez Clauda.
Spuštění: python3 tests/dialog_uctu_check.py  → DIALOG-UCTU-OK.

Proč (21. 12. 2026): Claude Code 2.1.353 se u --resume na jiném účtu ptá, čí session je; převzetí po limitu na tom stálo.
Obrazovky níž jsou opsané z oken, která tehdy stála (zkrácené)."""
import importlib.util
from pathlib import Path

spec = importlib.util.spec_from_file_location("connect", Path(__file__).resolve().parent.parent / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
spec.loader.exec_module(connect)

FIRST = """  ⎿  You've hit your 5-hour limit · resets 3pm (Europe/Prague)
  This session belongs to another account
  Started as    another account
  Logged in as  info@example.cz
  {a}Exit Claude Code
  {b}Change login
  {c}Copy to info@example.cz and continue
  enter to confirm · esc to exit
"""
SECOND = """  Copy this session to info@example.cz?
  Continuing this conversation in a new account shares its history with that account.
  {a}Continue
  {b}Go Back
  enter to confirm · esc to cancel
"""
P, N = "\u276f ", "  "


def keys(screen, expected, what):
    got = connect.account_dialog_keys(screen)
    if got != expected:
        raise SystemExit("dialog_uctu_check: " + what + ": čekal jsem " + str(expected) + ", je " + str(got))


keys(FIRST.format(a=P, b=N, c=N), "Down", "první dialog, kurzor na Exit")
keys(FIRST.format(a=N, b=P, c=N), "Down", "první dialog, kurzor na Change login")
keys(FIRST.format(a=N, b=N, c=P), "Enter", "první dialog, kurzor na kopii")
keys(SECOND.format(a=N, b=P), "Up", "potvrzení, kurzor na Go Back")
keys(SECOND.format(a=P, b=N), "Enter", "potvrzení, kurzor na Continue")
# Text dialogu jen v konverzaci (rozbor téhle chyby) a běžný vstup ❯ – nic nemačkat.
keys("This session belongs to another account\nCopy this session to x\nGo Back\nExit Claude Code\n\u276f \n  auto mode on", None,
     "text v konverzaci")
keys("", None, "prázdné okno")
print("DIALOG-UCTU-OK")
