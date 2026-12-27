"""Kontrola paměti Claude Code (~/.claude*/projects/<projekt>/memory/). Jen čte soubory, nic nemění a nestojí žádné tokeny.

Proč: Claude na začátku session dostane jen rejstřík MEMORY.md. Poznámka, na kterou rejstřík neodkazuje, jako by nebyla;
odkaz na smazaný soubor vede do prázdna; termín, který prošel, nikdo nepřipomene.

Rejstřík = MEMORY.md a každý MEMORY-*.md, na který se z něj dá dojít (dlouhý rejstřík se dělí na víc souborů).
Co se hlásí:
  orphans  poznámky, na které žádný rejstřík neodkazuje
  dead     odkazy v rejstříku na soubor, který není
  overdue  termíny v MEMORY.md, které prošly
  loose    odkazy [[název]] bez poznámky – jen informace, bývají záměrné (téma, které se teprve zapíše)
Termíny jsou odhad z textu: raději něco přehlédnout než hlásit každé datum, kdy se něco stalo."""
import datetime
import re
from pathlib import Path

INDEX = "MEMORY.md"
LINK = re.compile(r"\]\(\s*<?([^)>#\s]+\.md)>?(?:#[^)]*)?\s*\)")
WIKI = re.compile(r"\[\[([^\]|#\n]+)")
NAME = re.compile(r"^name:\s*[\"']?(.+?)[\"']?\s*$", re.M)
CODE = re.compile(r"```.*?```|`[^`\n]*`", re.S)

# 2027-01-21 | 21. 1. 2027 | 21. 1. (rok chybí → ten, který je nejblíž dnešku)
DATE = re.compile(r"(?<![\d.])(?:(\d{4})-(\d{2})-(\d{2})|(\d{1,2})\.\s?(\d{1,2})\.(?:\s?(20\d{2}))?)(?!\d)")
# Slovo těsně před datem, které z něj dělá termín …
BEFORE = re.compile(r"(?:~|\b(?:do|nejpozději|termín|deadline|due|by|until)(?:\s+(?:do|on|by))?:?)\s*$", re.I)
# … nebo práce, která se k datu má udělat (kdekoli za datem ve stejném úseku).
TASK = re.compile(r"\b(?:zkontrolovat|ověřit|změřit|přeměřit|porovnat|vyhodnotit|posoudit|poslat|zaslat|urgovat|připomenout|rozhodnout"
                  r"|dokončit|odstranit|smazat|zapnout|vypnout|nasadit|zavolat|zeptat"
                  r"|check|verify|measure|compare|evaluate|review|send|remind|decide|finish|remove|deploy)\b", re.I)
# Úsek o hotové věci termín není („opravy do 24. 12. nasazeny“). \b: „nenasazeno“ hotové není.
DONE = re.compile(r"\b(?:hotov|nasazen|ověřen|zkontrolován|změřen|odeslán|poslán|zapnut|vypnut|smazán|vyřešen|vyřízen|zapsán|dokončen"
                  r"|sloučen|zrušen|odložen|done|deployed|verified|merged|sent|finished|cancell?ed)\w*\b", re.I)
SPLIT = re.compile(r"[;,()]|\s[–—-]\s|\*\*|\bzbývá\b:?|→")


def read(path):
    try:
        return path.read_text(encoding="utf-8-sig", errors="replace")
    except OSError:
        return ""


def day(match, today):
    """Datum z nálezu, nebo None (31. 2., verze 5.13.)."""
    year, month, date = match.group(1), match.group(2), match.group(3)
    if not year:
        date, month, year = match.group(4), match.group(5), match.group(6)
    found = []
    for candidate in [int(year)] if year else (today.year - 1, today.year, today.year + 1):
        try:
            found.append(datetime.date(candidate, int(month), int(date)))
        except ValueError:
            pass
    return min(found, key=lambda d: abs((d - today).days)) if found else None


def overdue(text, today):
    """[(číslo řádku, datum, úsek)] – termíny, které prošly. Dnešní termín ještě neprošel."""
    found = []
    for number, row in enumerate(text.splitlines(), 1):
        row = LINK.sub("]", CODE.sub(" ", row))
        for part in SPLIT.split(row):
            if DONE.search(part):
                continue
            for match in DATE.finditer(part):
                if not (BEFORE.search(part[:match.start()]) or TASK.search(part[match.end():])):
                    continue
                when = day(match, today)
                if when and when < today:
                    found.append((number, when, " ".join(part.split())))
                    break  # jeden úsek = jeden termín
    return found


def check_folder(folder, today=None):
    """Nálezy jedné složky paměti, nebo None, když v ní nejsou žádné poznámky."""
    folder, today = Path(folder), today or datetime.date.today()
    files = {p.relative_to(folder).as_posix(): p for p in sorted(folder.rglob("*.md")) if p.is_file()}
    if not files:
        return None
    texts = {name: read(path) for name, path in files.items()}
    linked, dead, seen, queue = set(), [], set(), [INDEX]
    while queue:
        index = queue.pop(0)
        if index in seen or index not in files:
            continue
        seen.add(index)
        for target in LINK.findall(CODE.sub(" ", texts[index])):
            if "://" in target:
                continue
            path = (folder / target).resolve()
            try:
                name = path.relative_to(folder.resolve()).as_posix()
            except ValueError:   # soubor mimo paměť (třeba předávka)
                name = None
            if name in files:
                linked.add(name)
                if re.fullmatch(r"MEMORY-[^/]*\.md", name):
                    queue.append(name)
            elif not path.exists() and (index, target) not in dead:
                dead.append((index, target))
    known = set()
    for name, text in texts.items():
        known.add(Path(name).stem)
        head = re.match(r"---\n(.*?)\n---", text, re.S)
        slug = NAME.search(head.group(1)) if head else None
        if slug:
            known.add(slug.group(1))
    plain = {n.lower().replace("_", "-") for n in known}
    loose = sorted({w.strip() for t in texts.values() for w in WIKI.findall(CODE.sub(" ", t))
                    if w.strip().lower().replace("_", "-").removesuffix(".md") not in plain})
    return {"notes": len(files) - len(seen), "index": INDEX in files,
            "orphans": [n for n in files if n not in linked and n != INDEX],
            "dead": dead, "overdue": overdue(texts.get(INDEX, ""), today), "loose": loose}


def folders(accounts):
    """Složky paměti všech účtů. Účty mívají projects/ společné přes symlink – každá skutečná složka jen jednou."""
    seen = {}
    for account in accounts:
        for folder in sorted((Path(account) / "projects").glob("*/memory")):
            seen.setdefault(folder.resolve(), folder)
    return list(seen.values())


def check(accounts, today=None):
    """[(název projektu, složka, nálezy)] pro každou neprázdnou paměť."""
    rows = ((folder.parent.name, folder, check_folder(folder, today)) for folder in folders(accounts))
    return [row for row in rows if row[2]]


def summary(found):
    """Jedna věta o nálezech, nebo prázdný text, když není co opravit. Volné [[odkazy]] nejsou vada."""
    parts = []
    if not found["index"]:
        parts.append("chybí rejstřík " + INDEX)
    elif found["orphans"]:
        parts.append("mimo rejstřík: " + str(len(found["orphans"])))
    if found["dead"]:
        parts.append("mrtvé odkazy v rejstříku: " + str(len(found["dead"])))
    if found["overdue"]:
        parts.append("prošlé termíny: " + str(len(found["overdue"])))
    return ", ".join(parts)


def report(rows, project=""):
    """Podrobný výpis pro `connect.py pamet [PROJEKT]`; project = část názvu složky projektu."""
    out = []
    for name, folder, found in rows:
        if project.lower() not in name.lower():
            continue
        out.append(("⚠ " if summary(found) else "✓ ") + name + " · poznámek " + str(found["notes"])
                   + (" · " + summary(found) if summary(found) else ""))
        out.append("  " + str(folder))
        out += ["  mimo rejstřík: " + n for n in found["orphans"]]
        out += ["  mrtvý odkaz: " + index + " → " + target for index, target in found["dead"]]
        out += ["  prošlý termín: " + INDEX + ":" + str(number) + " · " + when.isoformat() + " · " + text
                for number, when, text in found["overdue"]]
        if found["loose"]:
            out.append("  · [[odkazy]] bez poznámky (můžou být záměrné): " + ", ".join(found["loose"]))
    return "\n".join(out) or "Žádná paměť nenalezena."
