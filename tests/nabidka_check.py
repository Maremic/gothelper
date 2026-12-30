#!/usr/bin/env python3
"""Každá položka nabídky má místo v plánu (windows/Menu.cs MenuPlan) a každý řádek plánu svou položku; nic není dvakrát.

Položky zakládají různé soubory, plán je hledá podle začátku textu. Přejmenovaná nebo nová položka by jinak tiše spadla mimo skupiny."""
import pathlib
import re

root = pathlib.Path(__file__).resolve().parents[1] / "windows"
source = {f.name: f.read_text(encoding="utf-8-sig") for f in root.glob("*.cs")}
plan_text = source["Menu.cs"].split("MenuPlan={", 1)[1].split("\n    };", 1)[0]
plan_text = re.sub(r'new\[\]\{"[^"]*"', "", plan_text)   # první text řádku je název skupiny
plan = [p for p in re.findall(r'"([^"]+)"', plan_text) if p != "-"]
assert len(plan) > 30 and len(plan) == len(set(plan)), [p for p in plan if plan.count(p) > 1]

NAME = '"\\s*\\+\\s*Jmeno\\((\\d)\\)\\s*(?:\\+\\s*")?'
labels = {}
for file, text in source.items():
    if file == "Menu.cs":
        continue
    text = re.sub(NAME, lambda m: "{%s}" % m[1] + ("" if m[0].endswith('"') else '"'), text)
    for m in re.finditer(r'\bmenu\.Items\.Add\("([^"]+)', text):
        labels[m[1]] = file
    for var, label in re.findall(r'(\w+)=(?:\w+=)?new (?:System\.Windows\.)?(?:Forms\.)?ToolStripMenuItem\("([^"]+)', text):
        if re.search(r"\bmenu\.Items\.(?:Add\(%s\)|AddRange)" % var, text) or re.search(r"return (?:%s;|new\b[^;\n]*\b%s\b)" % (var, var), text):
            labels[label] = file
    if file == "DesktopTidy.cs":   # podnabídka Nástroje se v plánu rozpouští
        for m in re.finditer(r'tools\.DropDownItems\.Add\("([^"]+)', text):
            labels[m[1]] = file
        for var, label in re.findall(r'(\w+)=new Forms\.ToolStripMenuItem\("([^"]+)', text):
            if "tools.DropDownItems.Add(%s)" % var in text:
                labels[label] = file
labels.pop("Nástroje", None)
labels["Quest"] = "Quests.cs"   # text s počtem se skládá za běhu
lost = [(l, f) for l, f in labels.items() if not any(l.startswith(p) for p in plan)]
assert not lost, "mimo plán nabídky: %s" % lost
empty = [p for p in plan if not any(l.startswith(p) for l in labels)]
assert not empty, "řádek plánu bez položky: %s" % empty
print("nabidka_check: OK (%d položek)" % len(labels))
