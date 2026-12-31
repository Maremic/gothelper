"""Pult v prohlížeči bez aplikace pro Windows: příkaz `connect.py pult` (docs/plan-mac.md část 4, quest:322).

Co dělá: každou chvíli přečte most (soubory, které píšou hooky), spočítá stav (pult_stav.py) a pošle ho stránce z windows/webovy-pult.
Každé 3 s přepíše status.txt; podle něj konektor pozná, že pult běží, a začne svitky a karty zapisovat, stejně jako u aplikace.

Kdo smí dovnitř: server poslouchá jen na 127.0.0.1, takže se k němu nedostane nikdo ze sítě. Zbývá cizí webová stránka otevřená ve
stejném prohlížeči. Proto se kontroluje hlavička Host (stránka, která se jen vydává za místní adresu, neprojde) a stav dostane jen
prohlížeč s cookie. Tu získá výměnou za jednorázový klíč z adresy, kterou příkaz otevře. Podobně to dělá Jupyter.
Akce (odpověď, zpráva, quest) navíc musí nést hlavičku naší stránky a je jich nejvýš 30 za minutu; co smí, říká pult_akce.py."""
import contextlib
import hmac
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import re
import secrets
import signal
import socketserver
import sqlite3
import sys
import threading
import time
from urllib.parse import parse_qs, urlsplit
import webbrowser

import pult_akce
import pult_stav

PORT = 47390               # stejný jako u webového pultu na Windows (WebPult.cs)
STATUS_SECONDS = 3         # konektor bere pult jako vypnutý po 12 s ticha
CLEANUP_SECONDS = 1800     # jak často uklidit svitky session, které skončily bez rozloučení
RESTORE_SECONDS = 15       # jak často hledat běžící session, o kterých most neví (začaly, když pult neběžel)
KEY_SECONDS = 600          # jak dlouho platí jednorázový klíč z adresy
MAX_STREAMS = 8
FILES = {"index.html": "text/html; charset=utf-8", "app.js": "text/javascript; charset=utf-8", "app.css": "text/css; charset=utf-8",
         "sw.js": "text/javascript; charset=utf-8", "manifest.webmanifest": "application/manifest+json; charset=utf-8",
         "ikona-192.png": "image/png", "ikona-512.png": "image/png", "slova.txt": "text/plain; charset=utf-8"}
HEADERS = {"Content-Security-Policy": "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self'; "
                                      "manifest-src 'self'; worker-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'",
           "X-Content-Type-Options": "nosniff", "Referrer-Policy": "no-referrer", "Cache-Control": "no-store",
           "Cross-Origin-Resource-Policy": "same-origin"}
CLOSED = "Sem se vstupuje adresou, kterou otevře příkaz: python3 ~/.gothelper/connect.py pult"


def page_folder(base):
    """Soubory stránky: vedle nainstalovaného konektoru, jinak v repozitáři."""
    return next((folder for folder in (base / "webovy-pult", base.parent / "windows" / "webovy-pult") if (folder / "index.html").is_file()), None)


def page_file(folder, name, language):
    """Soubor stránky v jazyce Abyssy: slova.txt → slova-en.txt, manifest.webmanifest → manifest-en.webmanifest; bez překladu základní
    český. Stejně WebPult.cs WebPultPageFile."""
    other = folder / (Path(name).stem + "-" + language + Path(name).suffix)
    return other if other.is_file() else folder / name


def page_sources(folder):
    """Všechny soubory stránky i s překlady; tohle se instaluje vedle konektoru."""
    return [path for path in sorted(folder.iterdir()) if path.name in FILES or re.sub(r"-[a-z_]{2,12}(?=\.)", "", path.name) in FILES]


# ---- jednorázový klíč ----

def new_key(path):
    """Založí klíč do souboru, který přečte jen tenhle uživatel. Druhé spuštění příkazu tak předá nový klíč už běžícímu serveru."""
    path.unlink(missing_ok=True)
    key = secrets.token_urlsafe(32)
    with os.fdopen(os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600), "w") as handle:
        handle.write(key)
    return key


def take_key(path, offered):
    """True jen jednou: správný klíč se hned smaže."""
    try:
        if time.time() - path.stat().st_mtime > KEY_SECONDS or not hmac.compare_digest(path.read_bytes(), offered.encode()):
            return False
        path.unlink()
        return True
    except OSError:
        return False


# ---- server ----

class Server(ThreadingHTTPServer):
    daemon_threads = True

    def __init__(self, port, pages, key_path, language="cs", translate=str):
        self.pages, self.key_path, self.actions = pages, key_path, None   # actions = pult_akce.Actions, doplní run()
        self.language, self.translate = language, translate   # connect.py language() a t(): jen pro odmítnutí, hlášky akcí překládá stránka
        self.token, self.key_lock = secrets.token_urlsafe(32), threading.Lock()
        self.news, self.state, self.version, self.streams, self.closing = threading.Condition(), "{}", 0, 0, False
        super().__init__(("127.0.0.1", port), Handler)
        self.port = self.server_address[1]
        self.cookie = "abyssa-pult-" + str(self.port)   # cookie platí pro všechny porty stejné adresy, proto číslo ve jméně

    def server_bind(self):
        # HTTPServer by se tu ptal na jméno počítače, což na Macu umí trvat i desítky sekund. Nepotřebujeme ho.
        socketserver.TCPServer.server_bind(self)
        self.server_name, self.server_port = self.server_address[:2]

    def handle_error(self, request, client_address):
        if not isinstance(sys.exc_info()[1], OSError):   # zavřená stránka uprostřed odpovědi je běžná věc
            super().handle_error(request, client_address)

    def publish(self, state):
        with self.news:
            if state != self.state:
                self.state, self.version = state, self.version + 1
                self.news.notify_all()

    def stop(self):
        with self.news:
            self.closing = True
            self.news.notify_all()
        self.shutdown()
        self.server_close()


class Handler(BaseHTTPRequestHandler):
    timeout = 60

    def log_message(self, *args):
        pass   # adresa obsahuje klíč, do terminálu nepatří

    def reply(self, code, kind, body, **extra):
        data = body if isinstance(body, bytes) else body.encode("utf-8")
        self.send_response(code)
        for name, value in dict(HEADERS, **{"Content-Type": kind, "Content-Length": str(len(data))}, **extra).items():
            self.send_header(name, value)
        self.end_headers()
        self.wfile.write(data)

    def text(self, code, body):
        self.reply(code, "text/plain; charset=utf-8", body)

    def known_host(self):
        return self.headers.get("Host") in ("127.0.0.1:" + str(self.server.port), "localhost:" + str(self.server.port))

    def signed_in(self):
        for part in (self.headers.get("Cookie") or "").split(";"):
            name, _, value = part.strip().partition("=")
            if name == self.server.cookie and hmac.compare_digest(value.encode(), self.server.token.encode()):
                return True
        return False

    def do_POST(self):
        if not self.known_host() or not self.signed_in():
            return self.text(403, self.server.translate(CLOSED))
        size = self.headers.get("Content-Length") or ""
        size = int(size) if size.isdigit() and len(size) < 10 else 0
        body = self.rfile.read(min(size, pult_akce.MAX_BODY + 1))   # přečíst i odmítnuté, jinak prohlížeč místo důvodu vidí spadlé spojení
        code, good, said = self.act(body)
        self.reply(code, "application/json; charset=utf-8", json.dumps({"ok": good, "zprava": said}))

    def act(self, body):
        """Akce ze stránky → (kód HTTP, povedlo se, hláška). Stejné pořadí kontrol jako WebPult.cs HandleAction."""
        actions = self.server.actions
        if self.path != "/akce" or not actions:
            return 404, False, "Tahle akce tu není."
        forged = pult_akce.forgery(self.headers)
        if forged:
            actions.log("akce", "odmítnuto: " + forged)
            return 403, False, forged
        if not actions.allowed():
            return 429, False, "Moc akcí za minutu – chvilku počkej."
        if len(body) > pult_akce.MAX_BODY:
            return 413, False, "Moc dlouhé."
        try:
            data = json.loads(body.decode("utf-8"))
        except (ValueError, RecursionError):
            data = None
        if not isinstance(data, dict):
            return 400, False, "Nečitelná akce."
        good, said = actions.run(data)
        return 200 if good else 409, good, said

    def do_GET(self):
        if not self.known_host():
            return self.text(403, "Cizí adresa.")
        url = urlsplit(self.path)
        name = url.path.lstrip("/")
        if url.path == "/" and "klic" in parse_qs(url.query):
            with self.server.key_lock:
                good = take_key(self.server.key_path, parse_qs(url.query)["klic"][0])
            if good:   # klíč zmizí z adresy i z historie, dál platí cookie
                cookie = self.server.cookie + "=" + self.server.token + "; HttpOnly; SameSite=Strict; Path=/"
                return self.reply(303, "text/plain; charset=utf-8", "", Location="/", **{"Set-Cookie": cookie})
            if self.signed_in():   # stará adresa otevřená podruhé
                return self.reply(303, "text/plain; charset=utf-8", "", Location="/")
            return self.text(403, self.server.translate("Klíč už byl použitý nebo vypršel.") + " " + self.server.translate(CLOSED))
        if name in FILES and name != "index.html":
            return self.file(name)   # kód stránky a ikony nejsou tajné a prohlížeč si pro část z nich chodí bez cookie
        if not self.signed_in():
            return self.text(403, self.server.translate(CLOSED))
        if url.path == "/":
            return self.file("index.html")
        if url.path == "/stav":
            return self.reply(200, "application/json; charset=utf-8", self.server.state)
        if url.path == "/udalosti":
            return self.stream()
        self.text(404, "Není.")

    def file(self, name):
        try:
            data = page_file(self.server.pages, name, self.server.language).read_bytes()
        except OSError:
            return self.text(500, "Chybí soubor stránky " + name + ".")
        self.reply(200, FILES[name], data)

    def stream(self):
        """Živé změny (Server-Sent Events): stav hned a pak po každé změně; po 20 s klidu prázdná zpráva, ať je poznat zavřená stránka."""
        server = self.server
        with server.news:
            full = server.streams >= MAX_STREAMS
            server.streams += not full
        if full:
            return self.text(503, "Moc otevřených stránek.")
        try:
            self.send_response(200)
            for name, value in dict(HEADERS, **{"Content-Type": "text/event-stream; charset=utf-8"}).items():
                self.send_header(name, value)
            self.end_headers()
            seen = None
            while True:
                with server.news:
                    if seen == server.version:
                        server.news.wait(20)
                    if server.closing:
                        return
                    text = ": ping\n\n" if seen == server.version else "data: " + server.state + "\n\n"
                    seen = server.version
                self.wfile.write(text.encode("utf-8"))
                self.wfile.flush()
        finally:
            with server.news:
                server.streams -= 1


# ---- smyčka: čtení mostu a status.txt ----

class Watcher:
    """Čte most a drží, co se má pamatovat mezi koly. c = modul connect.py."""
    def __init__(self, c, root):
        self.c, self.root, self.feed, self.known, self.cleaned, self.restored = c, root, [], {}, 0, 0
        self.away_path, self.away_lock, self.shown = root.parent / "pult-odlozeno.txt", threading.Lock(), {}
        self.away = dict(line.split("\t") for line in pult_stav.lines_of(self.away_path) if line.count("\t") == 1)
        try:
            self.booted = c.system.boot_time() - 5
        except (OSError, ValueError):
            self.booted = 0

    def claude(self, key):
        """Záznam běžícího Clauda té session, nebo None. Ptá se nejvýš jednou za půl minuty, na Macu to znamená příkaz ps."""
        asked, info = self.known.get(key, (0, None))
        if time.time() - asked > 30:
            found = self.c.session_entry(key)
            info = found[0] if found else None
            self.known[key] = (time.time(), info)
        return info

    def busy(self, s):
        info = self.claude(s["key"])
        return bool(info) and info.get("status", "busy") == "busy"   # starší Claude Code stav nepíše: radši hlídat

    def cleanup(self):
        """Smaže svitky mrtvých session a zprávy pro aplikaci, které by se tu jen hromadily (na Windows je maže ona)."""
        for path in self.root.glob("done-*.txt"):
            path.unlink(missing_ok=True)
        for path in self.root.glob("note-*.txt"):
            text = " ".join(" ".join(pult_stav.lines_of(path)).split())[:200]
            path.unlink(missing_ok=True)
            if text:
                self.feed = [time.strftime("%H:%M:%S") + " · " + text] + self.feed[:19]
        if time.time() - self.cleaned > CLEANUP_SECONDS:
            self.cleaned = time.time()
            self.c.forget_dead_sessions(self.root)
        # Bez pultu hooky svitky nepíšou. Session, která už běžela, by se proto ukázala až po své další činnosti (ohlas z Macu 30. 12. 2026:
        # tři minuty „0 session“). Napoprvé se doplní hned, pak po minutě: Claude, který zrovna končí, ještě chvíli běží.
        if time.time() - self.restored > RESTORE_SECONDS:
            first, self.restored = not self.restored, time.time()
            self.c.restore_live_scrolls(self.root, **({"wait": 0} if first else {}))

    def state(self):
        limits = pult_stav.health_limits("\n".join(pult_stav.lines_of(self.root.parent / "hlidac.txt")))
        with self.away_lock:
            away = dict(self.away)
        state = pult_stav.page_state(self.root, time.time(), self.c.quests(self.root), self.feed, self.booted,
                                     lambda key: self.claude(key) is not None, limits, self.busy, away)
        self.shown = {row["key"]: row["stable"] for row in state["waiting"]}
        return state

    def put_away(self, key):
        """Odložit: řádek se schová, dokud se jeho podpis nezmění. Přežije i restart pultu. False = řádek na stránce není."""
        mark = self.shown.get(key)
        if mark is None:
            return False
        with self.away_lock:
            self.away.pop(key, None)
            self.away[key] = mark
            self.away = dict(list(self.away.items())[-200:])   # starší jsou dávno skončené session
            self.c.atomic(self.away_path, "\n".join(name + "\t" + mark for name, mark in self.away.items()) + "\n")
        return True


def write_status(c, root, state):
    """status.txt jako z aplikace (ClaudeBridge.cs): pracovní a připnutá okna, nečinnost, póza, kolik session pracuje."""
    states = [row["state"] for row in state["sessions"]]
    running = states.count("working")
    pose = "working" if running else "waiting" if "waiting" in states else "available"
    c.atomic(root / "status.txt", "\n".join(["0", "0", "0", pose, str(running)]))


def run(c, root, args):
    """`connect.py pult [--port N] [--bez-prohlizece]`: spustí pult, nebo jen otevře stránku, když už běží. Skončí Ctrl+C."""
    if os.name == "nt" or not c.system.MAC and not os.environ.get("GOTHELPER_BRIDGE_DIR"):
        sys.exit(c.t("Příkaz pult je pro Mac. Na Windows je pult součást Abyssy (webovy-pult.txt)."))
    import fcntl
    port, browser = PORT, "--bez-prohlizece" not in args
    rest = [arg for arg in args if arg != "--bez-prohlizece"]
    if rest:
        if len(rest) != 2 or rest[0] != "--port" or not rest[1].isdigit() or not 1024 < int(rest[1]) < 65536:
            sys.exit(c.t("Použití: connect.py pult [--port 1025–65535] [--bez-prohlizece]"))
        port = int(rest[1])
    pages = page_folder(c.BASE)
    if not pages:
        sys.exit(c.t("Chybí soubory stránky (webovy-pult). Spusť znovu connect.py install --global z repozitáře."))
    home = Path.home() / ".gothelper"
    home.mkdir(parents=True, exist_ok=True)
    key_path = home / "pult-klic"

    def show(at):
        address = "http://127.0.0.1:" + str(at) + "/?klic=" + new_key(key_path)
        print(c.t("Pult: {0}\nAdresa platí jednou a 10 minut. Novou dá stejný příkaz.", address), flush=True)
        if browser:
            webbrowser.open(address)

    with open(home / "pult.lock", "a+", encoding="ascii") as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:   # pult už běží: jen další stránka
            lock.seek(0)
            running = lock.read().strip()
            if not running:
                sys.exit(c.t("Pult se zrovna spouští, zkus to za chvilku."))
            return show(running)
        try:
            server = Server(port, pages, key_path, c.language(), c.t)
        except OSError as error:
            sys.exit(c.t("Port {0} nejde otevřít ({1}). Zkus: connect.py pult --port {2}", port, error.strerror or error, port + 1))
        lock.seek(0)
        lock.truncate()
        lock.write(str(server.port))
        lock.flush()
        stopping = threading.Event()
        for name in (signal.SIGINT, signal.SIGTERM, signal.SIGHUP):
            signal.signal(name, lambda *_: stopping.set())
        root.mkdir(parents=True, exist_ok=True)
        watcher, told, wrote, shown = Watcher(c, root), "", 0, False
        server.actions = pult_akce.Actions(c, root, watcher)
        threading.Thread(target=server.serve_forever, daemon=True).start()
        try:
            write_status(c, root, {"sessions": []})   # nejdřív ohlásit, že pult běží: úklid svitků se na to ptá
            while not stopping.is_set():
                try:
                    watcher.cleanup()
                    state = watcher.state()
                    server.publish(pult_stav.as_json(state))
                    if time.time() - wrote >= STATUS_SECONDS:
                        write_status(c, root, state)
                        wrote = time.time()
                    told = ""
                except (OSError, ValueError, KeyError, TypeError, IndexError, sqlite3.Error) as error:
                    # Jeden vadný soubor nesmí pult shodit; stejná potíž se vypíše jednou.
                    if told != repr(error):
                        told = repr(error)
                        print("Stav nejde přečíst: " + told, file=sys.stderr, flush=True)
                if not shown:   # stránka se otevře, až je co ukázat; dřív první vteřiny hlásila prázdný pult
                    shown = True
                    show(server.port)
                stopping.wait(1)
        finally:
            for path in (root / "status.txt", key_path):
                with contextlib.suppress(OSError):
                    path.unlink(missing_ok=True)
            lock.seek(0)
            lock.truncate()
            server.stop()
    print(c.t("Pult skončil."))
