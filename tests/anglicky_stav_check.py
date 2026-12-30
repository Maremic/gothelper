"""Kontrola, že člověk s Abyssou v angličtině dostane anglická pravidla a „Status: done“, a že se v češtině nic nezměnilo (quest:45).
Spuštění: python3 tests/anglicky_stav_check.py  → ANGLICKY-STAV-OK. Běží v dočasné složce, nic jiného nemění.

Proč (30. 12. 2026): okna Abyssy anglicky uměla, ale pravidla pro Clauda byla jen česká, takže anglicky mluvící člověk četl na konci
každé odpovědi „Stav: hotovo“."""
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

connector = Path(__file__).resolve().parent.parent / "connector"
sys.path.insert(0, str(connector))
import connect  # noqa: E402


def check(ok, what):
    if not ok:
        raise SystemExit("anglicky_stav_check: " + what)


# Pult pozná stav z obou jazyků, ať je Abyssa přepnutá jakkoli.
for line, expected in {
        "Status: done": ("done", ""),
        "**Status:** done.": ("done", ""),
        "`Status: waiting for you – should I push?`": ("question", "should I push?"),
        "Status: waiting for you — should I push?": ("question", "should I push?"),
        "Status: waiting for your agent choice – A or B?": ("question", "A or B?"),
        "Status: continuing – tests": ("continue", "tests"),
        "Status: continuing in a new session – long context": ("continue-new", "long context"),
        "Status: waiting for agents – review": ("agents", "review"),
        "Status: 200 OK": (None, ""),
        "Status: abandoned": (None, ""),
        "Stav: hotovo": ("done", ""),
        "Stav: čekám na tebe – mám pushnout?": ("question", "mám pushnout?"),
        "Stav: navazuji – testy": ("continue", "testy"),
        "Stav: navazuji v nové session – kontext": ("continue-new", "kontext"),
        "Stav: čekám na agenty – revize": ("agents", "revize")}.items():
    check(connect.answer_status("Text.\n\n" + line) == expected, line + " → " + repr(connect.answer_status(line)))

# Co konektor Claudovi předepisuje, musí sám přečíst.
for code in ("cs", "en"):
    connect._language = code
    for kind in ("done", "continue", "continue-new"):
        check(connect.answer_status(connect.status_line(kind, "x")) == (kind, "x"), code + ": vlastní řádek " + kind)
    texts = json.dumps(connect.offered_tools(), ensure_ascii=False)
    check(("Czech" in texts, "Stav: navazuji" in texts) == ((True, True) if code == "cs" else (False, False)), code + ": jazyk v popisech nástrojů")

with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home = tmp / "Gothelper" / "most", tmp / "home"
    root.mkdir(parents=True)
    home.mkdir()
    env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    env.pop("GOTHELPER_QUIET", None)
    env.pop("CLAUDE_CONFIG_DIR", None)
    rules = root.parent / "pravidla-claude.md"

    def hook(event, code, **extra):
        (root.parent / "jazyk.txt").write_text(code, encoding="utf-8")
        (root / "status.txt").write_text("1\n0\n0\navailable\n0\n", encoding="utf-8")
        data = dict({"session_id": "s1", "cwd": str(tmp), "transcript_path": str(tmp / "chybi.jsonl"), "hook_event_name": event}, **extra)
        return subprocess.run([sys.executable, "-I", str(connector / "connect.py"), "hook", event], input=json.dumps(data), text=True,
                              env=env, cwd=str(tmp), check=True, capture_output=True).stdout

    out = hook("UserPromptSubmit", "en", prompt="Do it")
    check("Status: done" in out and "Stav:" not in out, "zadání anglicky: " + out[:300])
    out = hook("SessionStart", "en")
    check("End of every reply" in out and "Stav:" not in out and "With every message" not in out, "začátek session anglicky: " + out[:300])
    out = hook("Stop", "en", last_assistant_message="Step.\nStatus: continuing – tests")
    check('"block"' in out and "Status: continuing" in out and "Stav:" not in out, "pokračování anglicky: " + out[:300])
    # Neupravený soubor jde za jazykem, upravený zůstane.
    out = hook("UserPromptSubmit", "cs", prompt="Udělej to")
    check("Stav: hotovo" in out and "Status:" not in out, "zpátky do češtiny: " + out[:300])
    hook("UserPromptSubmit", "en", prompt="x")
    check("Status: done" in rules.read_text(encoding="utf-8"), "neupravený český soubor se nevyměnil za anglický")
    rules.write_text("## With every message\nMy rule.\n", encoding="utf-8")
    out = hook("UserPromptSubmit", "cs", prompt="x")
    check("My rule." in out and rules.read_text(encoding="utf-8") == "## With every message\nMy rule.\n", "upravená pravidla se přepsala")
print("ANGLICKY-STAV-OK")
