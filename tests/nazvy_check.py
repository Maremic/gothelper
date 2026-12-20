"""Kontrola přejmenování nástrojů abyssa_* → názvy bez předpony (quest:202, connector/connect.py: migrate_names).
Spuštění: python3 tests/nazvy_check.py  → NAZVY-OK. Běží v dočasné složce (vlastní HOME), skutečná nastavení nemění.

Proč (rozhodnutí 20. 12. 2026): Gothelper jde jako open source a Abyssa je jen výchozí postava, takže nástroje MCP se
jmenují mcp__gothelper__ask místo mcp__gothelper__abyssa_ask. Starší instalace mají staré názvy v povoleních Claude Code,
ve skillu průvodce a v pravidlech pro Clauda. `install` je převede; tady se ověří, že převede přesně je a nic jiného.
Druhá část hlídá repo: starý název nástroje nesmí zůstat nikde mimo samotnou migraci."""
import importlib.util
import json
import os
import re
import subprocess
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent
OLD = "abyssa" + "_"  # rozdělené, ať tenhle soubor sám neobsahuje starý název


def check(ok, what):
    if not ok:
        raise SystemExit("nazvy_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    home, root = tmp / "home", tmp / "Gothelper" / "most"
    root.mkdir(parents=True)
    os.environ["HOME"] = str(home)
    os.environ.pop("CLAUDE_CONFIG_DIR", None)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)

    names = {tool["name"] for tool in connect.TOOLS}
    check(names and not any(name.startswith(OLD) for name in names), "nástroje mají pořád starou předponu")
    check({"ask", "quest_add", "window_inspect", "continue"} <= names, "chybí očekávané nové názvy")

    # 1) povolení: starý název → nový, zástupný vzor taky, všechno ostatní beze změny
    main = home / ".claude"
    (main / "skills" / "abyssa-nastaveni").mkdir(parents=True)
    (main / "skills" / "abyssa-nastaveni" / "SKILL.md").write_text("---\nname: abyssa-nastaveni\n---\nvlastní úprava\n")
    (main / "skills" / "vlastni").mkdir()
    (main / "skills" / "vlastni" / "SKILL.md").write_text("cizí skill")
    settings = {
        "model": "opus",
        "env": {"X": "mcp__gothelper__" + OLD + "ask"},  # mimo povolení: nesahat
        "permissions": {
            "allow": ["Bash(ls:*)", "mcp__gothelper__" + OLD + "ask", "mcp__gothelper__" + OLD + "mail_*",
                      "mcp__gothelper__quest_add", "mcp__gothelper__" + OLD + "quest_add", "mcp__other__" + OLD + "x"],
            "ask": ["mcp__gothelper__" + OLD + "*"],
            "deny": ["Read(./.env)"],
            "defaultMode": "auto",
        },
        "hooks": {"PreToolUse": [{"matcher": "mcp__gothelper__" + OLD + "ask", "hooks": [{"type": "command", "command": "x"}]},
                                 {"matcher": "Bash", "hooks": [{"type": "command", "command": "y"}]}]},
    }
    (main / "settings.json").write_text(json.dumps(settings))
    second = home / ".claude-druhy"
    second.mkdir()
    untouched = json.dumps({"permissions": {"allow": ["Bash(git status)"]}})
    (second / "settings.json").write_text(untouched)
    project = tmp / "projekt"
    (project / ".claude").mkdir(parents=True)
    (project / ".claude" / "settings.local.json").write_text(json.dumps({"permissions": {"allow": ["mcp__gothelper__" + OLD + "windows"]}}))
    (main / ".claude.json").write_text(json.dumps({"projects": {str(project): {}}}))

    rules = "Zavolej " + OLD + "continue a kartou `" + OLD + "ask`, plný mcp__gothelper__" + OLD + "quest_done; /abyssa-nastaveni.\n"
    (root.parent / "pravidla-claude.md").write_bytes(b"\xef\xbb\xbf" + rules.replace("\n", "\r\n").encode())
    (root.parent / "questy.md").write_text("- [ ] poznámka o " + OLD + "ask\n")  # data uživatele: zůstane
    (root.parent / "pokyny").mkdir()
    (root.parent / "pokyny" / "predat-session.txt").write_text("hned zavolej " + OLD + "continue")
    (root.parent / "pokyny" / "jine.txt").write_text("bez starých názvů")

    check(len(connect.old_names_left(root)) == 5, "doctor nenašel všechna stará místa: " + str(connect.old_names_left(root)))
    changed = connect.migrate_names(root)
    check(len(changed) == 5, "změněno jinde, než čekám: " + str(changed))

    data = json.loads((main / "settings.json").read_text())
    check(data["permissions"]["allow"] == ["Bash(ls:*)", "mcp__gothelper__ask", "mcp__gothelper__mail_*",
                                           "mcp__gothelper__quest_add", "mcp__other__" + OLD + "x"], "allow: " + str(data["permissions"]["allow"]))
    check(data["permissions"]["ask"] == ["mcp__gothelper__*"], "zástupný vzor")
    check(data["hooks"]["PreToolUse"][0]["matcher"] == "mcp__gothelper__ask", "matcher hooku")
    settings["permissions"].pop("allow"), settings["permissions"].pop("ask"), data["permissions"].pop("allow"), data["permissions"].pop("ask")
    settings["hooks"]["PreToolUse"][0].pop("matcher"), data["hooks"]["PreToolUse"][0].pop("matcher")
    check(data == settings, "změnilo se i něco jiného než povolení a matchery")
    check((second / "settings.json").read_text() == untouched, "soubor bez starých názvů se nemá přepisovat")
    check(json.loads((project / ".claude" / "settings.local.json").read_text())["permissions"]["allow"] == ["mcp__gothelper__windows"],
          "povolení v projektu")

    raw = (root.parent / "pravidla-claude.md").read_bytes()
    check(raw.startswith(b"\xef\xbb\xbf") and b"\r\n" in raw, "pravidla: BOM a konce řádků zůstanou")
    check(raw.decode("utf-8-sig") == ("Zavolej mcp__gothelper__continue a kartou `mcp__gothelper__ask`, plný mcp__gothelper__quest_done; "
                                      "/gothelper-nastaveni.\r\n"), "pravidla: " + raw.decode("utf-8-sig"))
    check(OLD in (root.parent / "questy.md").read_text(), "questy se nemají přepisovat")
    check((root.parent / "pokyny" / "predat-session.txt").read_text() == "hned zavolej mcp__gothelper__continue", "pokyny")
    check(not (main / "skills" / "abyssa-nastaveni").exists() and (main / "skills" / "vlastni" / "SKILL.md").exists(), "skill")

    backups = list((home / ".gothelper" / "rename-backups").iterdir())
    check(len(backups) == 1, "jedna složka záloh")
    saved = {p.name: p for p in backups[0].rglob("*") if p.is_file()}
    check(len(saved) == 5, "záloha každého změněného místa: " + str(sorted(saved)))
    check(any(json.loads(p.read_text()).get("model") == "opus" for n, p in saved.items() if n.endswith("settings.json")), "záloha původního settings.json")
    check(any(p.read_text() == "---\nname: abyssa-nastaveni\n---\nvlastní úprava\n" for p in saved.values()), "záloha starého skillu")

    check(connect.old_names_left(root) == [], "po migraci doctor pořád hlásí: " + str(connect.old_names_left(root)))
    check(connect.migrate_names(root) == [], "druhé spuštění nemá nic měnit")

# 2) repo: starý název nástroje nikde mimo migraci (blok „Přejmenování nástrojů“ v connect.py) a tento test
files = subprocess.run(["git", "ls-files"], cwd=here, capture_output=True, text=True, check=True).stdout.split()
found = []
for name in files:
    path = here / name
    if name == "tests/nazvy_check.py" or not path.is_file():
        continue
    try:
        text = path.read_text(encoding="utf-8")
    except (UnicodeDecodeError, OSError):
        continue
    if name == "connector/connect.py":
        start, end = text.index("# ---- Přejmenování nástrojů"), text.index("def old_names_left(")
        text = text[:start] + text[end:]
    found += [name + ": " + hit for hit in re.findall(r"\b" + OLD + r"[a-z_*]+", text)]
check(not found, "starý název nástroje v repu: " + ", ".join(found[:10]))
print("NAZVY-OK")
