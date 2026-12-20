"""G6: maskování tajemství v titulcích oken a názvech prvků (connector/connect.py: mask_secrets).
Spuštění: python3 tests/mask_secrets_check.py  → MASK-OK. Nic mimo paměť nemění.

Proč (quest 120/148, 14. 12. 2026): mcp__gothelper__windows / mcp__gothelper__window_inspect / mcp__gothelper__wait_for posílají titulky a názvy
do přepisu session. Klíč v titulku terminálu nebo v adrese prohlížeče se tam nesmí dostat celý; běžný text, cesty,
hashe commitů a česká slova se měnit nesmí."""
import json
import sys
import tempfile
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "connector"))
import connect as c  # noqa: E402


def check(ok, what):
    if not ok:
        raise SystemExit("mask_secrets_check: " + what)


secrets = [
    "ghp_" + "A1b2C3d4E5f6G7h8I9j0K1l2M3n4O5p6Q7r8",
    "github_pat_" + "11ABCDEFG0123456789_abcdefghijklmnopqrstuvwxyz",
    "sk-ant-" + "api03-AbCdEfGhIjKlMnOpQrStUvWxYz0123456789",
    "sk-proj-" + "AbCdEfGhIjKlMnOp1234",
    "AKIA" + "IOSFODNN7EXAMPLE",
    "xoxb-" + "1234567890-abcdefghij",
    "glpat-" + "abcdefghij1234567890",
    "eyJhbGciOiJIUzI1NiJ9." + "eyJzdWIiOiIxMjM0NTY3ODkwIn0." + "dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U",
    "Zx9" + "Q2mV7tL4pR8sW1nK6yB3cD5fG0hJ2aE",
]
for secret in secrets:
    title = "bash – export TOKEN=" + secret + " – Windows Terminal"
    masked = c.mask_secrets(title)
    check(secret not in masked and "[skryto]" in masked, "neskryl " + secret[:12] + ": " + masked)
    check(masked.startswith("bash – export TOKEN=") and masked.endswith(" – Windows Terminal"), "rozbil okolí: " + masked)

keep = [
    "Objednávka č. 2026-12-14 – Obchod – Google Chrome",
    "C:\\Users\\user\\AppData\\Local\\Gothelper\\profil",
    "Merge aedc4c3f1b2a9d8e7c6b5a4f3e2d1c0b9a8f7e6d · Maremic/Gothelp",  # 40 znaků hex = hash commitu
    "jana@PC: ~/gothelp-g6",
    "nejneobhospodařovávatelnějšími_poznámkami_k_předávce",
    "skupina-ai-spolupracovnici-a-ukolnicek-oddeleni",  # dlouhé, ale bez číslic
    "~/.gothelper/retezy/20261214-2123-plan-abyssy-a-stav-repozitare-e3c9f8",  # název složky s čísly
    "id 550e8400-e29b-41d4-a716-446655440000",  # UUID
    "sha256 9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08",  # hash souboru
    "",
]
for text in keep:
    check(c.mask_secrets(text) == text, "změnil běžný text: " + text)
check(c.mask_secrets(None) is None and c.mask_secrets(5) == 5, "jiný typ než text musí projít beze změny")

# mcp__gothelper__windows: titulek z odpovědi Abyssy je maskovaný.
with tempfile.TemporaryDirectory() as tmp:
    root = Path(tmp)

    def answer(request, payload):
        request.write_text(payload)
        reply = {"rezim": "cteni", "okna": [{"id": "0x1", "pid": 1, "program": "WindowsTerminal",
                                             "titulek": "export GH=" + secrets[0]}]}
        (root / (request.stem + ".json")).write_text(json.dumps(reply))
    with patch.object(c, "atomic", answer):
        text, failed = c.list_windows(root, {"online": True})
    check(not failed and secrets[0] not in text and "[skryto]" in text, "mcp__gothelper__windows neskryl titulek: " + text)

# mcp__gothelper__window_inspect (a tím i mcp__gothelper__wait_for): název tlačítka je maskovaný.
with tempfile.TemporaryDirectory() as tmp:
    root = Path(tmp)
    nodes = [{"index": 0, "rodic": -1, "typ": "Window", "povoleno": True, "mimoObraz": False},
             {"index": 1, "rodic": 0, "typ": "Button", "povoleno": True, "mimoObraz": False,
              "nazev": "Kopírovat " + secrets[2]}]

    def answer(request, payload):
        request.write_text(payload)
        request.with_suffix(".json").write_text(json.dumps({"vysledek": "ok", "prvky": nodes, "omezeno": False}))
    with patch.object(c, "atomic", answer):
        text, failed = c.inspect_window(root, {"id": "0x1AF", "pid": 42, "program": "App"}, {"online": True})
    check(not failed and secrets[2] not in text and "Kopírovat sk-a" in text, "mcp__gothelper__window_inspect neskryl název: " + text)

print("MASK-OK")
