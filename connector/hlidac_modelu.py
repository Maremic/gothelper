"""Hlídač nového modelu Clauda: jednou týdně, bez AI, zjistí, jestli Anthropic vydal doporučení k novému modelu nebo
podstatně změnil ta dosavadní. Když ano, dá do Přehledu dne kartu a tlačítko Zkusit založí quest. (quest:311)

Proč: každý nový model potřebuje trochu jiné pokyny. Co pomáhalo starému, nového zbytečně brzdí. Pravidla, která Abyssa posílá
každé session, je proto dobré po vydání modelu projít, a na to člověk sám nemyslí.

• Pravidla sám NIKDY nemění, jen upozorní. Upravená pravidla se k ostatním lidem dostanou s vydáním Abyssy, proto má
  hlídač smysl jen u toho, kdo Abyssu vyvíjí. Výchozí je vypnuto (den_modelu = nikdy v prehled-ranni.txt).
• Nový model = v seznamu stránek (INDEX) přibyla stránka „Prompting Claude …“.
• Změna = na sledované stránce přibylo nebo ubylo aspoň MIN_WORDS slov. Weby neposílají, kdy se stránka změnila, takže si
  hlídač pamatuje její text. Drobné úpravy se sčítají, dokud nedají dohromady dost.
• Co se nepovedlo stáhnout, to přizná a zkusí to další ráno: „nevím“ nesmí vypadat jako „beze změny“.
Paměť: ~/.gothelper/rano/modely.json, rozdíly k přečtení: ~/.gothelper/rano/modely-<id karty>.diff.
"""
import difflib
import hashlib
import json
import re
import time
from collections import Counter

INDEX = "https://platform.claude.com/llms.txt"
GUIDE = re.compile(r"^\s*- \[Prompting (Claude [A-Za-z0-9][\w .-]{1,40})\]\((https://platform\.claude\.com/[^\s)?]+\.md)\)", re.M)
MIN_WORDS = 60              # asi jeden odstavec; opravený překlep nebo přejmenovaný odkaz kartu nestojí
MIN_PAGE = 100              # stránka s méně slovy je spíš chybové hlášení než návod
TASK = "Zkalibrovat pravidla: "   # začátek questu z přijaté karty


def store_path(rano):
    return rano.home() / "modely.json"


def load(rano):
    try:
        data = json.loads(store_path(rano).read_text(encoding="utf-8"))
        if isinstance(data["modely"], list) and isinstance(data["stranky"], dict):
            return data
    except (OSError, ValueError, KeyError, TypeError):
        pass
    return {"modely": [], "stranky": {}}


def guides(index):
    """{„Claude Opus 5.6“: adresa návodu} ze seznamu stránek"""
    return {" ".join(name.split()): link for name, link in GUIDE.findall(index)}


def newest(names):
    """Z každé řady (Opus, Sonnet…) jen nejnovější verze: změny u starých modelů už nikoho nezajímají."""
    best = {}
    for name in names:
        family = re.sub(r"[\d. ]+$", "", name)
        version = tuple(int(part) for part in re.findall(r"\d+", name[len(family):]))
        if version >= best.get(family, ((), ""))[0]:
            best[family] = (version, name)
    return sorted(name for _, name in best.values())


def readable(page):
    """Text stránky bez hlavičky a adres odkazů. Mění se častěji než obsah a pro pravidla nic neznamenají."""
    page = re.sub(r"\A---\n.*?\n---\n", "", page.replace("\r", ""), flags=re.S)
    return re.sub(r"\]\([^)\s]*\)", "]", page).strip()


def moved(old, new):
    """Kolik slov přibylo a ubylo. Přesunutý odstavec se nepočítá."""
    before, after = Counter(old.split()), Counter(new.split())
    return sum((after - before).values()) + sum((before - after).values())


def label(address):
    return human(address).rsplit("/", 1)[-1]


def human(address):
    """Stránka pro člověka: totéž bez přípony .md, pod kterou web posílá čistý text."""
    return re.sub(r"\.md$", "", address)


def due(rano, options, now, everything=None):
    # Stažení nic nestojí, takže nepovedené běhy na rozdíl od běhů s AI týdenní strop nemají a zkouší se každé ráno.
    return rano.weekly_due(dict(options, pokusu_tydne=8), options["den_modelu"], ("modely", "chyba_modelu"), now, everything)


def check(connect, rano, options, now=None, fetch=None):
    """Jeden běh: vrátí záznam s nejvýš dvěma kartami, nebo RuntimeError (taky zapsaná). První běh si jen zapamatuje dnešní stav."""
    now, fetch = now or time.time(), fetch or rano.download
    data = load(rano)
    try:
        found = guides(fetch(INDEX))
    except (OSError, ValueError):
        found = {}
    if not found:
        reason = "Seznam stránek Anthropicu se nestáhl nebo má jinou podobu, nový model teď nepoznám."
        rano.log({"druh": "chyba_modelu", "duvod": reason})
        raise RuntimeError(reason)

    first, cards = not data["modely"], []

    def card(kind, **fields):
        ident = hashlib.sha256((kind + "|" + fields["nazev"] + "|" + str(int(now))).encode()).hexdigest()[:12]
        cards.append(dict(fields, id=ident, ukol=TASK, citace=""))
        return ident

    fresh = [] if first else sorted(set(found) - set(data["modely"]))
    if fresh:
        card("model", nazev="Vyšel " + rano.cut(", ".join(fresh), 120) + ", zkalibrovat?", odkaz=human(found[newest(fresh)[0]]),
             prinos="Anthropic k němu vydal doporučení. Pravidla, která Abyssa posílá každé session, jsou laděná na starší model.",
             prvni_krok="porovnat výchozí pravidla s doporučením, navrhnout hlavně co ubrat a změřit před a po (tests/mereni_pravidel)")

    # Dokud leží nerozhodnutá karta o změně, další se nedělá: rozdíl se sčítá od posledního rozhodnutí.
    waiting = any(rec["ukol"] == TASK and rec.get("zmena") and not rec["volba"] for rec in rano.recommendations() if rec.get("ukol"))
    pages, failed, changed, diffs = dict(data["stranky"]), [], [], []
    for address in dict.fromkeys(list(options["sledovat"]) + [found[name] for name in newest(found)]):
        try:
            text = readable(fetch(address))
        except (OSError, ValueError):
            text = ""
        if len(text.split()) < MIN_PAGE or re.match(r"\s*<(!doctype|html)", text, re.I):
            failed.append(address)
            continue
        old = pages.get(address)
        words = moved(old, text) if old is not None else 0
        if old is None:
            pages[address] = text
        elif words >= MIN_WORDS and not waiting:
            pages[address] = text
            changed.append((address, words))
            diffs += difflib.unified_diff(old.splitlines(), text.splitlines(), address + " dřív", address + " teď", lineterm="", n=1)
    if changed:
        ident = card("zmena", nazev="Anthropic upravil doporučení (" + rano.cut(", ".join(label(address) for address, _ in changed), 90) + "), zkalibrovat?",
                     odkaz=human(changed[0][0]), zmena=True,
                     prinos="Změněných slov: " + ", ".join(label(address) + " " + str(words) for address, words in changed)
                            + ". Může se to týkat pravidel, která Abyssa posílá každé session.", prvni_krok="")
        path = rano.home() / ("modely-" + ident + ".diff")
        cards[-1]["prvni_krok"] = "přečíst rozdíl v ~/.gothelper/rano/" + path.name + " a rozhodnout, jestli se pravidel týká"
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text("\n".join(diffs) + "\n", encoding="utf-8")

    row = {"druh": "modely", "doporuceni": cards, "nove": fresh, "stranek": len(pages), "nestazeno": failed, "prvni": first}
    # Nejdřív karta, pak paměť: kdyby to mezi tím spadlo, přijde karta dvakrát, ale neztratí se.
    rano.log(row)
    connect.atomic(store_path(rano), json.dumps({"modely": sorted(set(data["modely"]) | set(found)), "stranky": pages}, ensure_ascii=False))
    return row


def morning_note(connect, rano, options, scheduled, forced, now):
    """Část ranního běhu. Vrací řádek do přehledu, nebo prázdno."""
    if not forced and not (scheduled and due(rano, options, now)):
        return ""
    try:
        row = check(connect, rano, options, now)
    except RuntimeError as error:
        return "MODELY: " + str(error)
    said = str(len(row["doporuceni"])) + " k rozhodnutí" if row["doporuceni"] else \
        "zapamatoval jsem si dnešní stav, příště ohlásím změny" if row["prvni"] else "žádný nový model ani větší změna doporučení"
    return "MODELY: " + said + (" · nestáhlo se: " + ", ".join(label(address) for address in row["nestazeno"]) if row["nestazeno"] else "")
