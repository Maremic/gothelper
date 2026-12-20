"""Kontrola katalogu Technology Atlasu (docs/technology-atlas-catalog.json), bez Abyssy a bez sítě.
Spuštění: python3 tests/atlas_catalog_check.py  → ATLAS-CATALOG-OK. Nic nemění, jen čte.

Proč (plán docs/atlas-plan-academy.md, krok K1): katalog je zdroj, ze kterého Abyssa bude hledat vhodnou techniku
k zadání (K3) a ze kterého se generuje čitelný field guide (K2). Když záznamu chybí české aliasy nebo stav, hledání
ho na české zadání nenajde, a když se stav liší od protokolu, rada by tvrdila víc, než je ověřeno. Field guide
(docs/technology-atlas-field-guide.md) musí odpovídat výstupu tools/atlas_field_guide.py (K2). Co je povinné,
jaké stavy a pilíře platí, říká sám katalog v sekci "schema" – test nic z toho nemá napsané natvrdo."""
import json
import re
import sys
from pathlib import Path

here = Path(__file__).resolve().parent.parent
catalog = json.loads((here / "docs" / "technology-atlas-catalog.json").read_text(encoding="utf-8"))
schema = catalog["schema"]
problems = []


def bad(entry_id, text):
    problems.append(f"{entry_id}: {text}")


assert catalog["version"] >= 3, "katalog má být ve verzi 3 nebo novější"
assert re.fullmatch(r"\d{4}-\d{2}-\d{2}", catalog["updated"]), catalog["updated"]

seen = set()
for entry in catalog["entries"]:
    eid = entry.get("id", "?")
    if not re.fullmatch(r"[A-Z]+-\d{2}", eid):
        bad(eid, "id má tvar PREFIX-00")
    if eid in seen:
        bad(eid, "id se opakuje")
    seen.add(eid)
    for field in schema["required"]:
        value = entry.get(field)
        # Prázdný seznam licencí je v pořádku (metoda, ne software); ostatní pole musí mít obsah.
        if value is None or (value in ("", {}) or (value == [] and field != "licenses")):
            bad(eid, f"chybí povinné pole {field}")
    if entry.get("status") not in schema["statuses"]:
        bad(eid, f"neznámý stav {entry.get('status')!r} (povolené: {', '.join(schema['statuses'])})")
    if entry.get("pillar") not in schema["pillars"]:
        bad(eid, f"neznámý pilíř {entry.get('pillar')!r}")
    if "reason" in entry:
        bad(eid, "pole reason bylo zrušeno (jen opakovalo applications)")
    aliases = entry.get("aliases_cs") or []
    if not all(isinstance(a, str) and a.strip() for a in aliases) or len(aliases) < 3:
        bad(eid, "aliases_cs má mít aspoň 3 neprázdná česká slova nebo fráze")
    if any(v.strip().lower() == "transfer only if relevant" for v in entry.get("applications", {}).values()):
        bad(eid, "applications obsahuje výplň místo použití")
    if not all(isinstance(a, str) and a.strip() for a in entry.get("alternatives", [])):
        bad(eid, "alternatives má být seznam textů")
    if not str(entry.get("source", "")).startswith("https://"):
        bad(eid, "source má být přímý odkaz https://")
    if not re.fullmatch(r"\d{4}-\d{2}-\d{2}", str(entry.get("checked_at", ""))):
        bad(eid, "checked_at má být datum RRRR-MM-DD")
    for item in entry.get("licenses", []):
        if not item.get("tool") or not str(item.get("source", "")).startswith("https://"):
            bad(eid, f"licence {item} potřebuje nástroj a zdroj https://")
        # Neověřená licence se nehádá: zůstane null a poznámka řekne proč.
        if item.get("license") is None and not item.get("note"):
            bad(eid, f"licence {item.get('tool')} je neověřená, ale chybí poznámka")
    repo = entry.get("reference_repo")
    if repo and repo not in schema.get("external_repos", {}):
        bad(eid, f"reference_repo {repo!r} není popsané v schema.external_repos")

# Field guide se generuje z katalogu (K2): commitnutý soubor musí přesně odpovídat tomu, co by vyrobil generátor,
# a mít sekci pro každý záznam. Jinak by člověk četl jiný obsah, než z jakého Abyssa radí.
sys.path.insert(0, str(here / "tools"))
import atlas_field_guide  # noqa: E402

guide_path = here / schema["field_guide"]
expected = atlas_field_guide.render(catalog)
if not guide_path.exists() or guide_path.read_text(encoding="utf-8") != expected:
    problems.append(f"{schema['field_guide']} nesedí s katalogem – spusť python3 tools/atlas_field_guide.py")
for eid in seen:
    if f"\n## {eid} — " not in expected:
        problems.append(f"{eid}: chybí sekce ve field guide")

if problems:
    print("\n".join(problems))
    sys.exit(1)
print("ATLAS-CATALOG-OK")
