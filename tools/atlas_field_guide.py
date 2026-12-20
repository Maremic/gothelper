"""Generátor čitelného průvodce (field guide) Technology Atlasu z katalogu JSON.

Co to dělá pro nás: katalog docs/technology-atlas-catalog.json je jediný zdroj pravdy o technikách, které Abyssa
může doporučit. Dřív se k němu ručně psal Markdown, který se rozjel (30 sekcí místo 41, zastaralý úvod). Teď se
Markdown jen vygeneruje: upravíš JSON, spustíš tenhle skript a průvodce sedí. Test tests/atlas_catalog_check.py
hlídá, že commitnutý průvodce odpovídá katalogu.

Spuštění (jen standardní knihovna Pythonu, bez sítě):
  python3 tools/atlas_field_guide.py           # přepíše průvodce
  python3 tools/atlas_field_guide.py --check   # nic nepíše, skončí chybou, když průvodce nesedí s katalogem
Cestu k průvodci bere z katalogu (schema.field_guide), nic není napsané natvrdo kromě cesty ke katalogu."""
import json
import sys
from pathlib import Path

REPO = Path(__file__).resolve().parent.parent
CATALOG = REPO / "docs" / "technology-atlas-catalog.json"



def load(path=CATALOG):
    return json.loads(Path(path).read_text(encoding="utf-8"))


def _license_line(item):
    if item.get("license"):
        text = f"{item['tool']}: {item['license']} ({item['source']})"
    else:
        text = f"{item['tool']}: neověřeno ({item['source']})"
    return text + (f" – {item['note']}" if item.get("note") else "")


def render(catalog):
    """Vrátí celý Markdown průvodce. Stejný katalog dá vždy stejný text (žádné časy běhu), aby šel porovnat testem."""
    schema = catalog["schema"]
    out = [
        "# Technology Atlas — field guide",
        "",
        f"<!-- Generováno z {CATALOG.relative_to(REPO).as_posix()} skriptem tools/atlas_field_guide.py. "
        "Neupravuj ručně: změň katalog a skript spusť znovu. -->",
        "",
        f"Katalog verze {catalog['version']}, aktualizace {catalog['updated']}, záznamů: {len(catalog['entries'])}.",
        "",
        catalog["scope"],
        "",
        "## Stavy",
        "",
    ]
    out += [f"- **{name}** – {meaning}" for name, meaning in schema["statuses"].items()]
    out += ["", f"Pilíře podle `{schema['pillars_source']}`: " + ", ".join(schema["pillars"]) + ".", ""]

    out += ["## Přehled", "", "| Id | Název | Pilíř | Stav |", "|---|---|---|---|"]
    out += [f"| {e['id']} | {e['name']} | {e['pillar']} | {e['status']} |" for e in catalog["entries"]]
    out.append("")

    for e in catalog["entries"]:
        out += [f"## {e['id']} — {e['name']}", "", e["body_cs"], ""]
        out.append(f"- Stav: {e['status']} (záznam zkontrolován {e['checked_at']}) · Pilíř: {e['pillar']}")
        out.append(f"- Nástroje: {e['tools']}")
        out.append(f"- Hledat též: {', '.join(e['aliases_cs'])}")
        out.append(f"- Kdy se hodí: {e['trigger']}")
        for key, text in e["applications"].items():
            # Popisky použití podle projektu bere z katalogu (schema.app_labels); neznámý klíč se ukáže tak, jak je.
            out.append(f"- {schema.get('app_labels', {}).get(key, key)}: {text}")
        out.append(f"- Ověření: {e['validation']}")
        out.append(f"- Co neumí: {e['limits']}")
        out.append(f"- Kdy se nevyplatí: {e['not_worth_when']}")
        out.append(f"- Alternativy: {', '.join(e['alternatives'])}")
        out.append(f"- Co už máme v kódu: {e['in_code']}")
        out.append(f"- Cena: {e['cost']}")
        if e["licenses"]:
            out.append("- Licence:")
            out += [f"  - {_license_line(item)}" for item in e["licenses"]]
        if e.get("caution"):
            out.append(f"- Pozor: {e['caution']}")
        source = e["source"] + (f" ({e['source_note']})" if e.get("source_note") else "")
        out.append(f"- Zdroj: {source}")
        if e.get("reference"):
            repo = e.get("reference_repo")
            where = f" – {schema.get('external_repos', {}).get(repo, repo)}" if repo else ""
            out.append(f"- Podrobnosti: `{e['reference']}`{where}")
        out.append("")
    return "\n".join(out)


def main(argv):
    catalog = load()
    target = REPO / catalog["schema"]["field_guide"]
    text = render(catalog)
    if "--check" in argv:
        current = target.read_text(encoding="utf-8") if target.exists() else ""
        if current != text:
            print(f"{target.relative_to(REPO)} nesedí s katalogem – spusť python3 tools/atlas_field_guide.py")
            return 1
        print("FIELD-GUIDE-OK")
        return 0
    target.write_text(text, encoding="utf-8", newline="\n")
    print(f"{target.relative_to(REPO)}: {len(catalog['entries'])} záznamů")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
