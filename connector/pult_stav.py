"""Stav pultu pro prohlížeč (docs/plan-mac.md část 4, quest:322): kdo na tebe čeká, v jakém pořadí, s jakým štítkem a barvou.

Na Windows to počítá aplikace (Pult.cs PultItems a PultItemLabel, Sessions.cs SessionStateText, Chains.cs, Tones.cs StateToneKey,
WebPult.cs). Na Macu aplikace není, proto je tu totéž v Pythonu. Akce z pultu dělá pult_akce.py. Aby se obě strany nerozešly, projdou stejné příklady
z tests/pult-stav/: změníš-li pravidlo jen na jedné straně, test spadne (tests/test_pult_stav.py a tests/WebPultCheck.cs).

Co tu proti Windows chybí: workeři koordinátora, převod mezi účty, pečeti projektů a cena dalšího kroku."""
import datetime
import json
import os
from pathlib import Path
import re
import time

ACTIVITY = {"think": "přemýšlí", "read": "čte", "write": "píše kód", "run": "spouští příkaz", "push": "pushuje", "web": "hledá na webu",
            "agent": "pouští pomocníka", "tool": "používá nástroj", "waiting": "čeká na tebe"}
OLD_SECONDS = 12 * 3600      # svitek, do kterého se tak dlouho nic nezapsalo, se ukáže, jen když jeho Claude pořád běží
LAST_QUESTS = 15             # kolik posledních hotových questů stránka ukáže


def lines_of(path):
    """Řádky souboru v mostu; chybějící soubor je běžný stav = []."""
    try:
        return path.read_text(encoding="utf-8-sig", errors="replace").splitlines()
    except OSError:
        return []


def clock(seconds, form="%H:%M"):
    return time.strftime(form, time.localtime(seconds))


def day_clock(seconds):
    moment = datetime.datetime.fromtimestamp(seconds)
    return "%d. %d. %s" % (moment.day, moment.month, moment.strftime("%H:%M"))


def shorten(text, limit):
    return text[:limit] + "…" if len(text) > limit else text


def number(text, default):
    try:
        return int(text)
    except ValueError:
        return default


def read_session(root, path):
    """Jeden svitek session-<klíč>.txt i se značkami vedle něj (Sessions.cs NoteSession). Význam řádků: connect.py session_text."""
    key, changed = path.stem[len("session-"):], path.stat().st_mtime
    line = ([text.strip() for text in lines_of(path)] + [""] * 13)[:13]

    def mark(name, least=0):
        found = [text.strip() for text in lines_of(root / (name + key + ".txt"))]
        return found if len(found) > least else []

    s = {"key": key, "state": line[0] if line[0] in ("working", "waiting") else "idle", "activity": line[1], "folder": line[2],
         "prompt": line[3], "prompted": line[4], "cwd": line[5], "session_id": line[6], "transcript": line[8], "title": line[9], "place": line[10],
         "account": line[11], "changed": changed, "asleep": (root / ("spi-" + key + ".txt")).exists(),
         "handed": (root / ("handed-" + key + ".txt")).exists(), "health": ""}
    loop = mark("loop-", 1)
    s["loops"] = number(loop[1], 0) if loop else 0
    s["unsaved"] = [text for text in mark("unsaved-")[1:] if text]
    # Tytéž soubory mění i jiná session v jiné worktree (connect.py write_overlaps): klíč druhé, větev, počet, soubory.
    s["overlaps"] = [row for row in (text.split("\t") for text in mark("prekryv-")) if len(row) > 3]
    chain = mark("retez-", 2)
    s["chain"], s["part"] = (chain[0], number(chain[1], 0)) if chain else ("", 0)
    s["chain_parent"], s["chain_name"] = (chain + ["", ""])[3:5] if chain else ("", "")
    s["live_name"] = (mark("nazev-") or [""])[0]
    s["context"] = number((mark("context-") or [""])[0], -1)
    # Shrnutí poslední odpovědi. Druh může nést dodatek: „question|ai“ (napsal Haiku), „question|fail:rate_limit“ (skončilo chybou),
    # „repeat:<kdy>“ = pořád táž čekající prosba.
    brief_path = root / ("brief-" + key + ".txt")
    brief = lines_of(brief_path)
    kind, _, s["fail"] = (brief[0].strip() if brief else "").partition("|fail:")
    kind = kind[:-3] if kind.endswith("|ai") else kind
    asked = kind[len("repeat:"):] if kind.startswith("repeat:") else ""
    s["repeat"], s["asked"] = asked.isdigit(), int(asked) if asked.isdigit() else 0
    kind = "question" if kind.startswith("repeat") else kind
    s["question"] = brief[1].strip() if len(brief) > 1 else ""
    if kind == "continue-new" and s["question"] and not s["handed"]:
        kind = "question"   # předává práci, ale zároveň se ptá: dokud se nástupce neozve, drží se jako otázka
    s["brief"], s["brief_context"] = kind, "\n".join(brief[2:]).strip()
    try:
        s["brief_time"] = brief_path.stat().st_mtime if brief else 0
    except OSError:
        s["brief_time"] = changed
    return s


def read_sessions(root, now, started=0, alive=None):
    """Session z mostu podle klíče. `started` = start počítače, `alive(klíč)` = běží Claude té session? (ptá se jen na dlouho tiché)"""
    found = {}
    for path in root.glob("session-*.txt"):
        try:
            s = read_session(root, path)
        except OSError:
            continue   # svitek mezitím zmizel
        if not s["asleep"] and (s["changed"] < started or now - s["changed"] > OLD_SECONDS and alive and not alive(s["key"])):
            continue
        found[s["key"]] = s
    helped = set()
    for path in root.glob("child-*.txt"):
        with_key = path.stem[len("child-"):].split("-", 1)
        try:
            if len(with_key) == 2 and now - path.stat().st_mtime <= OLD_SECONDS:
                helped.add(with_key[0])
        except OSError:
            continue
    for s in found.values():   # doběhla, ale běží jí pomocníci: Claude bude pokračovat sám, hotovo to není (Sessions.cs SettleStates)
        if s["state"] == "idle" and (s["key"] in helped or s["brief"] == "agents"):
            s["state"] = "background"
    return found


def note_health(sessions, now, limits, busy):
    """Točí se v kruhu („loop“) nebo dlouho nic neudělala („stall“), i když tvrdí, že pracuje (Health.cs HealthFrame).
    limits = (minuty bez kroku, minuty při běžícím příkazu) nebo None = hlídač vypnutý; busy(session) = Claude opravdu pracuje."""
    for s in sessions.values() if limits else ():
        if s["state"] != "working":
            continue
        if s["loops"] > 0:
            s["health"] = "loop"
            continue
        last = s["changed"]
        try:
            last = max(last, os.stat(s["transcript"]).st_mtime) if s["transcript"].startswith("/") else last
        except OSError:
            pass
        if now - last >= limits[1 if s["activity"] in ("run", "agent") else 0] * 60 and busy(s):
            s["health"] = "stall"


def health_limits(text):
    """Nastavení hlídače (hlidac.txt vedle mostu): řádky „zaseknuti = 10“, „prikaz = 20“, „vypnuto“."""
    values = {"zaseknuti": 10, "prikaz": 20}
    for raw in text.splitlines():
        line = raw.split("#")[0].strip()
        if line.lower() == "vypnuto":
            return None
        name, _, value = line.partition("=")
        if name.strip() in values and number(value.strip(), 0) > 0:
            values[name.strip()] = number(value.strip(), 0)
    return values["zaseknuti"], values["prikaz"]


def read_asks(root, now):
    """Otevřené karty (ask-<klíč>.txt): povolení a otázky mcp__gothelper__ask (Asks.cs PollAsks). Nic nemaže, uklízí je konektor.
    Karta, která už odpověď má, se neukazuje: konektor si ji do vteřiny vyzvedne a podruhé odpovědět nejde."""
    found = []
    for path in root.glob("ask-*.txt"):
        lines = lines_of(path)
        try:
            deadline, count, created = int(lines[0]), int(lines[2]), path.stat().st_mtime
        except (OSError, ValueError, IndexError):
            continue
        if (root / ("answer-" + path.stem[len("ask-"):] + ".txt")).exists():
            continue
        if deadline >= now and 0 <= count <= 4 and len(lines) >= 4 + count:
            found.append({"key": path.stem[len("ask-"):], "folder": lines[1].strip(), "options": lines[3:3 + count],
                          "question": "\n".join(lines[3 + count:]).strip(), "created": created})
    return found


# ---- názvy a řetězy (Chains.cs) ----

def without_part(title):
    """„Agenti, díl 2“ i „Agenti, 3. díl“ → „Agenti“."""
    plain = re.sub(r"[\s,·–-]*\(?\b(\d+\.\s*díl|díl\s*\d+)\)?\s*$", "", title, flags=re.IGNORECASE).strip()
    return plain or title.strip()


def heir(s, sessions):
    """Která z otevřených session pokračuje po `s` (poslední v řadě nástupců), nebo None."""
    if not s["chain"] or s["part"] <= 0:
        return None
    chain = [o for o in sessions.values() if o["chain"] == s["chain"] and o["key"] != s["key"] and o["part"] > 0]
    found, at = None, s
    while True:
        after = [o for o in chain if (at["key"].startswith(o["chain_parent"]) if o["chain_parent"] else o["part"] > at["part"])]
        if not after:
            break
        found = at = min(after, key=lambda o: (not o["chain_parent"], o["part"]))
        chain.remove(at)
        if not at["handed"]:
            break
    if found or not s["handed"]:
        return found
    return max((o for o in chain if o["part"] > s["part"]), key=lambda o: o["part"], default=None)


def session_name(s, sessions):
    plain = s["live_name"] or s["title"] or s["folder"]
    if s["part"] <= 0:
        return plain
    after = heir(s, sessions)
    badge = ("předáno → díl " + str(after["part"]) if s["handed"] and after else
             "díl " + str(s["part"]) if s["part"] > 1 or after else "")
    return (s["chain_name"] or without_part(s["title"]) or s["folder"]) + (" · " + badge if badge else "")


def ordered(sessions):
    """Pořadí ve „Všech session“: čeká, pracuje, hotovo; díly jednoho řetězu u sebe, nejnovější první."""
    groups = {}
    for s in sessions.values():
        if not s["handed"] or s["state"] != "idle" or heir(s, sessions):
            groups.setdefault("retez " + s["chain"] if s["chain"] else "session " + s["key"], []).append(s)
    urgency = {"waiting": 0, "working": 1, "background": 1}
    rank = lambda s: 9 if s["handed"] else urgency.get(s["state"], 2)
    names = sorted(groups, key=lambda name: (min(map(rank, groups[name])), min(s["folder"].casefold() for s in groups[name]), name))
    return [s for name in names for s in sorted(groups[name], key=lambda s: (s["handed"], -s["part"], s["key"]))]


def where(s):
    """Složka a větev, kde session pracuje: „a ⎇ master“; mimo git jen název složky (Sessions.cs ReadWhere)."""
    top = next((place.split("|")[0] for place in s["place"].split(";") if place.startswith("/")), "") or s["cwd"]
    if not top:
        return s["folder"]
    folder = Path(top)
    try:
        for at in [folder] + list(folder.parents)[:7]:
            git = at / ".git"
            if git.is_file():   # worktree: soubor s odkazem „gitdir: …“
                git = at / git.read_text(encoding="utf-8").strip().partition("gitdir:")[2].strip()
            if (git / "HEAD").is_file():
                head = (git / "HEAD").read_text(encoding="utf-8").strip()
                branch = head[len("ref: refs/heads/"):] if head.startswith("ref: refs/heads/") else head[:7] + " (bez větve)"
                return at.name + " ⎇ " + branch
    except (OSError, ValueError):
        pass
    return folder.name


# ---- štítky a barvy ----

def state_text(s):
    """Stav slovy na řádku session (Sessions.cs SessionStateText)."""
    if s["state"] == "working":
        return ACTIVITY.get(s["activity"], ACTIVITY["think"])
    if s["state"] == "waiting":
        return "čeká na tebe"
    if s["state"] == "background":
        return "čeká na agenty" if s["brief"] == "agents" else "pomocník běží"
    if s["repeat"]:
        return "pořád čeká"
    if s["fail"]:
        return "došel limit" if s["fail"] == "rate_limit" else "spadla"
    return "ptá se" if s["brief"] == "question" else "hotovo"


def state_tone(s):
    """Jméno barvy (app.css „barva-…“). Jedna barva = jeden stav (Tones.cs StateToneKey)."""
    if s["state"] in ("working", "waiting"):
        return "stav-pracuje" if s["state"] == "working" else "stav-ceka"
    if s["state"] == "background" or s["repeat"]:
        return "pult-tlumene"
    if s["fail"]:
        return "riziko-nebezpeci"
    return "stav-otazka" if s["brief"] == "question" else "stav-hotovo"


def is_permission(ask):
    return ask["key"].startswith("perm")


def waiting_items(sessions, asks):
    """Řádky „čeká na tebe“ v pořadí, v jakém se mají vyřídit (Pult.cs PultItems)."""
    items, attached = [], set()
    for s in sessions.values():
        # Karta povolení i otázka nesou v názvu klíč své session. Povolení má přednost, bez něj session stojí.
        own = [a for a in asks if a["key"].startswith(("perm" + s["key"] + "-", "ask" + s["key"] + "-"))]
        ask = min(own, key=lambda a: (not is_permission(a), a["created"])) if own else None
        if ask:
            attached.add(ask["key"])
            items.append({"key": s["key"], "session": s, "ask": ask, "urgent": True, "since": ask["created"]})
            continue
        done = s["state"] == "idle" and not s["handed"] and s["brief"]
        if s["state"] == "waiting" or s["health"] or done:
            since = s["asked"] if done and s["repeat"] else s["brief_time"] if done else s["changed"]
            items.append({"key": s["key"], "session": s, "ask": None, "urgent": False, "since": since})
    # Otázka, u které se session nenašla, má vlastní řádek.
    items += [{"key": "ask:" + a["key"], "session": None, "ask": a, "urgent": True, "since": a["created"]} for a in asks if a["key"] not in attached]
    return sorted(items, key=lambda i: (urgency(i), i["since"]))


def urgency(item):
    """Skupina v pořadí čekajících: 0 karta povolení nebo otázky, 1 dotaz, volba v terminálu nebo chyba, 2 prosba, kterou už
    člověk zná, 3 hotovo. Dotaz ani pád nesmí zapadnout mezi hotovými. Stejně řadí Pult.cs (PultItems)."""
    s = item["session"]
    if item["urgent"]:
        return 0
    if s["health"] or s["state"] == "waiting":
        return 1
    return 2 if s["repeat"] else 1 if s["brief"] == "question" else 3


def stable(item):
    """Podpis řádku pro Odložit: dokud se nezmění, zůstane odložený řádek schovaný (Pult.cs PultItem.Stable)."""
    s, ask = item["session"], item["ask"]
    if not s:
        return ask["key"]
    if not ask and not s["health"] and s["state"] == "idle" and s["repeat"]:
        return "repeat|" + str(s["asked"])
    return "|".join([s["state"], ask["key"] if ask else "", str(s["brief_time"]), s["prompted"], "" if ask else s["health"]])


def item_label(item):
    """Štítek karty: „ptá se · 14:05“ (Pult.cs PultItemLabel)."""
    s, ask, since = item["session"], item["ask"], clock(item["since"])
    if ask:
        return ("chce povolení · " if is_permission(ask) else "ptá se · ") + since
    if s["asleep"]:
        return "ptá se · zavřená, odpověď ji otevře · " + day_clock(s["asked"] if s["repeat"] else s["brief_time"])
    if s["health"]:
        return ("točí se v kruhu · od " if s["health"] == "loop" else "stojí? · od ") + since
    if s["state"] == "waiting":
        return "čeká v terminálu · od " + since
    told = clock(s["brief_time"])
    if s["fail"]:
        return ("došel limit · " if s["fail"] == "rate_limit" else "spadla · ") + told
    if s["repeat"]:
        return "pořád čeká · od " + clock(s["asked"])
    return {"question": "ptá se · ", "continue-new": "navazuje v nové session · ", "continue": "pokračuje sám · "}.get(s["brief"], "hotovo · ") + told


def item_tone(item):
    ask = item["ask"]
    if ask:
        risky = is_permission(ask) and any(line.startswith("⚠") for line in ask["question"].split("\n")[1:])
        return "riziko-nebezpeci" if risky else "stav-ceka" if is_permission(ask) else "stav-otazka"
    return "riziko-nebezpeci" if item["session"]["health"] else state_tone(item["session"])


# ---- řádky pro stránku (WebPult.cs WebPultWaitingRow, WebPultSessionRow) ----

def waiting_row(item, sessions):
    s, ask = item["session"], item["ask"]
    permission = bool(ask) and is_permission(ask)
    return {"key": item["key"], "name": session_name(s, sessions) if s else ask["folder"], "where": where(s) if s else "",
            "label": item_label(item), "tone": item_tone(item), "kind": ("perm" if permission else "ask") if ask else s["brief"],
            "question": ask["question"] if ask else s["question"], "context": "" if ask else s["brief_context"],
            "options": [o for o in ask["options"] if not (permission and o == "Povolit vždy")] if ask else [],
            "ask": ask["key"] if ask else "", "session": s["key"] if s else "", "state": s["state"] if s else "",
            "shot": bool(ask) and not ask["options"], "mail": False, "mailDraft": None, "badges": {}, "later": False,
            "urgent": item["urgent"], "done": urgency(item) == 3, "since": clock(item["since"])}


def session_row(s, sessions):
    return {"key": s["key"], "name": session_name(s, sessions), "where": where(s), "state": s["state"], "label": state_text(s),
            "tone": state_tone(s), "since": clock(s["changed"]), "context": s["context"], "stepPrice": "", "prompt": shorten(s["prompt"], 400),
            "briefKind": s["brief"], "briefQuestion": s["question"], "briefContext": s["brief_context"],
            "briefTime": clock(s["brief_time"]) if s["brief"] else "", "typing": False, "badges": {}, "folder": s["cwd"],
            "unsaved": s["unsaved"], "overlap": overlap_texts(s, sessions), "actions": []}


def overlap_texts(s, sessions):
    """Překryv souborů slovy (Guide.cs OverlapTexts). Druhá session už v pultu není = značka je stará, neukáže se."""
    return ["„%s“ (větev %s): %s" % (session_name(sessions[row[0]], sessions), row[1], ", ".join(row[3:6]))
            + (" a další %d" % (number(row[2], 0) - 3) if number(row[2], 0) > 3 else "")
            for row in s["overlaps"] if row[0] in sessions]


def quest_row(quest):
    done, stamp, text, ident = quest
    link = re.search(r"https://\S+", text)
    return {"id": ident, "text": text, "stamp": stamp, "key": text, "url": link.group().rstrip(".,);") if link else "", "due": False, "dueTitle": ""}


def page_state(root, now, quests=(), feed=(), started=0, alive=None, limits=(10, 20), busy=lambda s: False,
               away=None):
    """Celý stav pro stránku pultu. away = odložené řádky {klíč: podpis}. Žádné „teď“ uvnitř: stejný stav se pak neposílá znovu jen kvůli času."""
    sessions = read_sessions(root, now, started, alive)
    note_health(sessions, now, limits, busy)
    done = sorted((q for q in quests if q[0] and q[3]), key=lambda q: -q[3])[:LAST_QUESTS]
    waiting = [i for i in waiting_items(sessions, read_asks(root, now)) if (away or {}).get(i["key"]) != stable(i)]
    return {"waiting": [dict(waiting_row(i, sessions), stable=stable(i)) for i in waiting],
            "sessions": [session_row(s, sessions) for s in ordered(sessions)],
            "quests": [quest_row(q) for q in quests if not q[0]], "questsDone": [quest_row(q) for q in done],
            "control": True, "routes": [], "newTask": {}, "settings": {}, "workers": [], "messages": None, "prod": None, "feed": list(feed),
            # Co stránka na Macu neukáže a co má psát jinak (webovy-pult/app.js). Windows tohle pole neposílá a stránka ukáže vše.
            "mac": True}


def as_json(state):
    return json.dumps(state, ensure_ascii=False, separators=(",", ":"))
