"""Měření pravidel pro Clauda: pomáhají výchozí pravidla Abyssy, nebo jen zdražují práci? (quest:311)

Proč: Abyssa posílá pravidla (RULES_DEFAULT v connector/connect.py) každé session u každého uživatele. Každá věta navíc stojí
tokeny a může Claudovi i překážet, proto se před změnou znění a po ní pustí stejné úkoly a porovnají se výsledky.

Měřidlo není naše: pouští se `claude plugin eval` (https://code.claude.com/docs/en/plugin-evals.md). Tady se jen složí dočasný
plugin, který pravidla posílá stejně jako konektor, a sečtou výsledky. Varianty:
  bez      – nástroje Abyssy ano, pravidla ne (srovnávací základ; vestavěné srovnání „bez pluginu“ by vzalo i nástroje)
  vychozi  – RULES_DEFAULT z konektoru
  <cesta>  – jiné znění ze souboru, třeba zkrácený návrh

Spuštění (utrácí limit účtu Claude, proto strop ceny):
  python3 tests/mereni_pravidel/spustit.py --varianta bez --varianta vychozi --vystup /cesta/ke/slozce [--ukol stav-*] [--behu 1]
  python3 tests/mereni_pravidel/spustit.py --jen-slozit --varianta vychozi --vystup /cesta   (nic nespustí, jen ukáže plugin)

Co NEměří: pult, karty ani předání mezi session. Nástroje Abyssy jsou napodobené a odpovídají pořád stejně."""
import argparse
import importlib.util
import json
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
CONNECTOR = HERE.parent.parent / "connector" / "connect.py"
PREFIX = "mcp__plugin_abyssa_gothelper__"   # tak se nástroj jmenuje, když ho nese plugin; v pravidlech je mcp__gothelper__
TOOLS = ("ask", "continue", "quests", "quest_add", "quest_done", "propose_session")


def connector():
    sys.path.insert(0, str(CONNECTOR.parent))
    spec = importlib.util.spec_from_file_location("connect", CONNECTOR)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def rules_of(module, text):
    """(text na začátek session, text ke každé zprávě) přesně tak, jak je skládá konektor při běžící Abysse."""
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp) / "Gothelper" / "most"
        root.mkdir(parents=True)
        (root.parent / "pravidla-claude.md").write_text(text, encoding="utf-8")
        module.status = lambda _root: {"online": True}
        return module.start_rules(root), module.claude_rules(root)[1]


def tool_list(module):
    """Popisy nástrojů opsané z konektoru: i ony Claudovi říkají, kdy je použít, takže patří do všech variant."""
    source = next(value for value in vars(module).values() if isinstance(value, list) and value
                  and isinstance(value[0], dict) and any(t.get("name") == "quest_done" for t in value if isinstance(t, dict)))
    text = json.dumps({"tools": [t for t in source if t.get("name") in TOOLS]}, ensure_ascii=False)
    return text.replace("mcp__gothelper__", PREFIX)


def build(module, variant, folder):
    (folder / ".claude-plugin").mkdir(parents=True)
    (folder / ".claude-plugin" / "plugin.json").write_text(json.dumps({
        "name": "abyssa", "version": "0.0.1", "description": "Dočasný plugin pro měření pravidel Abyssy"}, ensure_ascii=False), encoding="utf-8")
    # Servery se nikdy nespustí: claude plugin eval je nahradí napodobeninami ze složky mocks.
    (folder / ".mcp.json").write_text(json.dumps({"mcpServers": {name: {"command": "false"} for name in ("gothelper", "repo")}}), encoding="utf-8")
    shutil.copytree(HERE / "ukoly", folder / "evals")
    (folder / "evals" / "mocks" / "gothelper" / "_tools.json").write_text(tool_list(module), encoding="utf-8")
    if variant == "bez":
        return ""
    start, every = rules_of(module, module.RULES_DEFAULT if variant == "vychozi" else Path(variant).read_text(encoding="utf-8-sig"))
    start = "Pravidla uživatele z Abyssy (pravidla-claude.md):\n" + start
    hooks = {}
    for event, text in (("SessionStart", start), ("UserPromptSubmit", every)):
        name = event + ".json"
        (folder / name).write_text(json.dumps({"hookSpecificOutput": {
            "hookEventName": event, "additionalContext": text.replace("mcp__gothelper__", PREFIX)}}, ensure_ascii=False), encoding="utf-8")
        hooks[event] = [{"hooks": [{"type": "command", "command": 'cat "${CLAUDE_PLUGIN_ROOT}/' + name + '"'}]}]
    (folder / "hooks").mkdir()
    (folder / "hooks" / "hooks.json").write_text(json.dumps({"hooks": hooks}), encoding="utf-8")
    return start


def keep_traces(data, folder):
    """Přepisy běhů uloží k výsledkům (bez nich nejde poznat, proč úkol neprošel) a uklidí dočasné složky běhů."""
    folder.mkdir()
    for case in data.get("cases", []):
        for number, run in enumerate(case["arms"]["with"], 1):
            trace = Path(run.get("tracePath") or "/neni")
            if trace.is_file():
                shutil.copy(trace, folder / (case["name"] + "-" + str(number) + ".jsonl"))
            box = trace.parent.parent
            if box.name.startswith("claude-eval-"):
                # Složky běhu jsou zamčené i pro vlastníka, bez odemčení by v /tmp zůstaly.
                subprocess.run(["chmod", "-R", "u+rwx", str(box)], check=False)
                shutil.rmtree(box, ignore_errors=True)


def summary(results):
    """Tabulka úkol × varianta: průměrné skóre (1 = vše splněno)."""
    names = sorted({case["name"] for data in results.values() for case in data.get("cases", [])})
    print("\n" + "úkol".ljust(24) + "".join(label[:14].rjust(16) for label in results))
    for name in names:
        row = name.ljust(24)
        for data in results.values():
            case = next((c for c in data.get("cases", []) if c["name"] == name), None)
            runs = case["arms"]["with"] if case else []
            failed = sum(1 for run in runs if run.get("error"))
            row += (("%.2f" % case["aggregates"]["score"] if case else "–") + (" (%d chyb)" % failed if failed else "")).rjust(16)
        print(row)
    print("cena v ceníku, $".ljust(24) + "".join(("%.2f" % data.get("costUsd", 0)).rjust(16) for data in results.values()))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--varianta", action="append", required=True)
    parser.add_argument("--vystup", required=True, type=Path)
    parser.add_argument("--ukol", default="*")
    parser.add_argument("--behu", type=int, default=3)
    parser.add_argument("--model", default="claude-opus-5-6")
    parser.add_argument("--strop", type=float, default=5.0, help="strop ceníkové ceny v $ na jednu variantu")
    parser.add_argument("--jen-slozit", action="store_true")
    options = parser.parse_args()
    module, results = connector(), {}
    options.vystup.mkdir(parents=True, exist_ok=True)
    for variant in options.varianta:
        label = variant if variant in ("bez", "vychozi") else re.sub(r"\W+", "-", Path(variant).stem)
        out = (options.vystup / label).resolve()
        if out.exists():
            raise SystemExit("Složka " + str(out) + " už je; starší výsledky nepřepisuju, zvol jiný --vystup.")
        plugin = out / "plugin"
        start = build(module, variant, plugin)
        print(label + ": pravidla na začátku " + str(len(start)) + " znaků")
        if options.jen_slozit:
            continue
        # --no-publish: zpráva zůstane na tomhle počítači. Bash se nepovoluje, úkoly ho nepotřebují.
        subprocess.run(["claude", "plugin", "eval", str(plugin), "--trust-plugin", "--scaffold", "--ablation", "none", "--no-publish",
                        "--runs", str(options.behu), "--model", options.model, "--case", options.ukol, "--threshold", "0",
                        "--max-cost-usd", str(options.strop), "--keep-temp", "--output-dir", str(out), "--allow-tools", "Write", "Edit"], check=False)
        try:
            results[label] = json.loads((out / "aggregate-result.json").read_text(encoding="utf-8"))
        except (OSError, ValueError):
            print(label + ": měření neskončilo výsledkem, viz výpis výš")
            continue
        keep_traces(results[label], out / "prepisy")
    if results:
        summary(results)


if __name__ == "__main__":
    main()
