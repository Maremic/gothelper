"""Akce z pultu v prohlížeči na Macu (docs/plan-mac.md krok 3, quest:322): odpověď na kartu, zpráva session, přerušení, odložení, questy.

Pravidla jsou stejná jako na Windows (windows/WebPultAkce.cs): povolení jen jednou a až po druhém klepnutí, „Povolit vždy“ ne,
„!příkaz“ a „/příkaz“ jen v terminálu. Změníš-li pravidlo, změň obě strany; stejné případy hlídá tests/test_pult_stav.py a WebPultCheck.cs.
Nic se tu nedělá podruhé: karta dostane soubor answer-<klíč>.txt, na který čeká connect.py, a zpráva jde do schránky session (deliver).
Každá akce se zapíše do webovy-pult-log.tsv vedle mostu: kdy, co, ke které session a výsledek, bez textu zprávy."""
import collections
import contextlib
import threading
import time

import pult_stav

PER_MINUTE = 30       # stejný strop jako WebPult.cs MaxActsPerMinute
MAX_BODY = 16384
STOP = "Zastav, co právě děláš, a počkej na můj další pokyn. Odpověz jen krátce, kde jsi skončil."   # PultQuiet.cs TryInterruptQuiet


class Refused(Exception):
    """Akce se neprovedla; text je důvod pro uživatele."""


# ---- pravidla (čisté funkce, None = smí) ----

def forgery(headers):
    """Poslala požadavek naše stránka? Cizí stránka takovou hlavičku bez svolení serveru (CORS) přidat nemůže, zbytek je pojistka."""
    if headers.get("X-Abyssa-Pult") != "1":
        return "Chybí hlavička X-Abyssa-Pult – akce posílá jen stránka pultu."
    if not (headers.get("Content-Type") or "").lower().startswith("application/json"):
        return "Akce se posílají jako JSON."
    if headers.get("Sec-Fetch-Site") not in (None, "", "same-origin"):
        return "Požadavek přišel z cizí stránky."
    if headers.get("Origin") not in (None, "", "http://" + (headers.get("Host") or "")):
        return "Požadavek přišel z cizí adresy."
    return None


def answer_refusal(options, permission, kind, text, confirmed):
    if kind == "option" and options:
        if text not in options:
            return "Taková volba na kartě není (karta se mezitím změnila?)."
        if permission and text == "Povolit vždy":
            return "„Povolit vždy“ zapisuje pravidlo natrvalo – to jen v terminálu. Tady Povolit (jednou)."
        if permission and text == "Povolit" and not confirmed:
            return "Povolení potvrď druhým klepnutím."
        return None
    if kind == "text" and options:
        return "Prázdná odpověď." if not text.strip() else "Odpověď je moc dlouhá (nejvýš 4000 znaků)." if len(text.strip()) > 4000 else None
    return "Neznámý druh odpovědi."


def message_refusal(text):
    text = text.strip()
    if not text:
        return "Prázdná zpráva."
    if len(text) > 4000:
        return "Zpráva je moc dlouhá (nejvýš 4000 znaků)."
    if text[0] in "!/":
        return "Příkazy „" + text[0] + "…“ se odsud nespouštějí, napiš je do terminálu."
    return None


# ---- provedení ----

class Actions:
    """c = modul connect.py, watcher = smyčka pultu (pult.py), od které se bere, co je právě na stránce."""
    def __init__(self, c, root, watcher):
        self.c, self.root, self.watcher = c, root, watcher
        self.lock, self.recent = threading.Lock(), collections.deque()

    def allowed(self):
        """Strop akcí za minutu: ani chyba ve stránce tak nezahltí session zprávami."""
        with self.lock:
            now = time.monotonic()
            while self.recent and now - self.recent[0] > 60:
                self.recent.popleft()
            if len(self.recent) >= PER_MINUTE:
                return False
            self.recent.append(now)
            return True

    def log(self, what, result):
        line = "\t".join([time.strftime("%Y-%m-%dT%H:%M:%S"), "prohlížeč"] + [" ".join(part.split())[:300] for part in (what, result)])
        with contextlib.suppress(OSError), open(self.root.parent / "webovy-pult-log.tsv", "a", encoding="utf-8", errors="replace") as handle:
            handle.write(line + "\n")

    def run(self, data):
        """Jedna akce → (povedlo se, hláška pro stránku)."""
        field = {name: value if isinstance(value, str) else "" for name, value in data.items()}
        what, key, text = (field.get(name, "") for name in ("co", "klic", "text"))
        does = {"odpoved": lambda: self.answer(key, field.get("druh", ""), text, data.get("potvrzeno") is True),
                "zprava": lambda: self.message(key, text), "prerusit": lambda: self.interrupt(key), "odlozit": lambda: self.put_away(key),
                "quest": lambda: self.quest(text), "quest-hotovo": lambda: self.quest_mark(key, True),
                "quest-vratit": lambda: self.quest_mark(key, False)}.get(what)
        try:
            if not does:
                raise Refused("Tahle akce tu není.")
            with self.lock:   # dvě klepnutí naráz (dvě otevřené stránky) se vyřídí po sobě, druhé už kartu nenajde
                good, said = True, does()
        except (Refused, OSError, ValueError) as error:   # ValueError = důvod z deliver(), i „není jasné, jestli zpráva došla“
            good, said = False, " ".join(str(error).split())[:300]
        self.log("akce " + what[:40], key[:80] + " · " + ("ok" if good else "chyba: " + said))
        return good, said

    def session(self, key):
        """(session, její název na stránce)"""
        sessions = pult_stav.read_sessions(self.root, time.time(), self.watcher.booted, lambda one: self.watcher.claude(one) is not None)
        if key not in sessions:
            raise Refused("Session už neběží.")
        return sessions[key], pult_stav.session_name(sessions[key], sessions)

    def answer(self, key, kind, text, confirmed):
        ask = next((a for a in pult_stav.read_asks(self.root, time.time()) if a["key"] == key), None)
        if not ask:
            raise Refused("Karta už neplatí (vyřízená jinde nebo vypršela).")
        why = answer_refusal(ask["options"], pult_stav.is_permission(ask), kind, text, confirmed)
        if why:
            raise Refused(why)
        self.c.atomic(self.root / ("answer-" + key + ".txt"), kind + "\n" + text.strip())
        return "Odpověď předána." if kind == "text" else "Předáno: " + text

    def message(self, key, text):
        why = message_refusal(text)
        if why:
            raise Refused(why)
        session, name = self.session(key)
        if session["state"] not in ("idle", "working"):
            raise Refused("Session čeká na volbu v terminálu nebo na pomocníky, zprávu teď neposílám.")
        self.c.deliver(key, text.strip())
        return "Odesláno do „" + name + "“." + (" Vezme to, až dokončí, na čem pracuje." if session["state"] == "working" else "")

    def interrupt(self, key):
        session, name = self.session(key)
        if session["state"] != "working":
            raise Refused("Session nepracuje – není co přerušit.")
        self.c.deliver(key, STOP, "now")
        return "Přerušuji „" + name + "“. Pak jí napiš, co dál."

    def put_away(self, key):
        if not self.watcher.put_away(key):
            raise Refused("Řádek už na pultu není.")
        return "Odloženo, dokud se v session něco nezmění."

    def quest(self, text):
        text = " ".join(text.split())
        if not 1 <= len(text) <= 1000:
            raise Refused("Quest musí mít 1–1000 znaků.")
        if not self.c.number_quests(self.root, text):
            raise Refused("Questy nejdou zapsat.")
        return "Zapsáno do questů."

    def quest_mark(self, key, done):
        """Přepne zaškrtnutí jednoho questu podle čísla; zbytek řádku i konce řádků zůstanou (Quests.cs ToggleQuest)."""
        c, path = self.c, self.c.quest_file(self.root)
        with c.workers_lock("questy"):
            try:
                lines = path.read_bytes().decode("utf-8-sig").split("\n")
            except (OSError, UnicodeDecodeError):
                raise Refused("Questy nejdou přečíst.") from None
            for at, line in enumerate(lines):
                match = c.QUEST_LINE.match(line.strip())
                numbered = c.QUEST_ID.match(match.group(3).strip()) if match else None
                if numbered and numbered.group(1) == key and (match.group(1) != " ") != done:
                    box = line.index("[")
                    lines[at] = line[:box + 1] + ("x" if done else " ") + line[box + 2:]
                    c.atomic(path, "\n".join(lines))
                    return "Quest #" + key + (" odškrtnut." if done else " vrácen mezi otevřené.")
        raise Refused("Quest #" + key[:10] + (" už je hotový nebo není." if done else " už je otevřený nebo není."))
