"""Nejasný výsledek zápisu navenek se neopakuje (quest:261). Spuštění: python3 tests/nejasny_vysledek_check.py → NEJASNY-OK.
Bez Clauda, bez sítě a bez pošty, v dočasné složce.

Proč: když po zprávě, mailu nebo spuštění workera nepřijde potvrzení, věc už možná proběhla. Druhý pokus by ji udělal dvakrát.
Co se určitě neprovedlo (nespojilo se, server odmítl), se naopak musí ohlásit jako obyčejná chyba, aby šlo zkusit znovu."""
import hashlib
import importlib.util
import io
import json
import os
import smtplib
import socket
import subprocess
import sys
import tempfile
import time
import urllib.error
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("nejasny_vysledek_check: " + str(what))


def raised(kind, call, *args, **kw):
    """Chyba, kterou volání vyhodilo; jiný druh nebo žádná chyba = test spadne."""
    try:
        got = call(*args, **kw)
    except Exception as err:
        check(type(err) is kind, "čekal jsem %s, přišlo %s: %s" % (kind.__name__, type(err).__name__, err))
        return str(err)
    check(False, "chyba nenastala, vrátilo se " + repr(got))


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    home, root, repo = tmp / "home", tmp / "Gothelper" / "most", tmp / "repo"
    root.mkdir(parents=True)
    repo.mkdir()
    account = home / ".claude"
    (account / "projects" / "p").mkdir(parents=True)
    os.environ.update(HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    os.environ.pop("CLAUDE_CONFIG_DIR", None)
    sys.path.insert(0, str(here / "connector"))
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)
    import messages
    connect.time.sleep = lambda seconds: None
    connect.claude_cli = lambda: "claude"
    real_run = subprocess.run

    # 1. Spuštění workera: Claude Code neodpověděl včas.
    calls = []

    def slow(args, **kw):
        if args[0] != "claude":
            return real_run(args, **kw)
        calls.append(args)
        raise subprocess.TimeoutExpired(args, 90)
    subprocess.run = slow
    fresh = lambda: time.time() * 1000 + 5
    agent = lambda started: {"name": "w-a", "sessionId": "s1", "state": "running", "startedAt": started}
    connect.agents_by_id = lambda: {"aaaaaa": agent(fresh())}
    check(connect.launch_worker("w-a", repo, "Úkol", model="opus")[0] == "aaaaaa", "běžící worker se nepoznal")
    connect.agents_by_id = lambda: {"aaaaaa": agent(1000)}
    check("Nespouštěj ho znovu" in raised(connect.Unclear, connect.launch_worker, "w-a", repo, "Úkol", model="opus"),
          "starý worker stejného jména se vydával za nového")
    connect.agents_by_id = lambda: {"aaaaaa": agent(fresh()), "bbbbbb": agent(fresh())}
    raised(connect.Unclear, connect.launch_worker, "w-a", repo, "Úkol", model="opus")
    check(len(calls) == 3, "claude --bg se volal opakovaně: " + str(len(calls)))

    # 2. Registrace workera: nejasný start se zapíše, takže stejné jméno podruhé neprojde.
    connect.own_session_key = lambda: "c" * 32
    connect.trust_problem = lambda place: ""
    connect.worker_room = lambda *_: ("vypnuto", None, "")
    connect.agents_by_id = lambda: {}
    real_run(["git", "init", "-q", str(repo)], check=True)
    for expected in ("není jasné", "už u tohoto koordinátora je"):
        sys.stdin = io.StringIO("Úkol")
        try:
            connect.spawn_worker(root, "w-b", str(repo), model="opus")
            check(False, "nejasný start prošel jako běžící")
        except SystemExit as err:
            check(expected in str(err), "hláška: " + str(err))
    check(len(calls) == 4, "druhé zadání stejného workera ho pustilo znovu")
    row = connect.worker_lines(root, "c" * 32)[0]
    check(row[6] == "selhalo" and "možná běží" in row[7], "zápis workera: " + str(row))

    # 3. Probuzení po limitu: nejasné spuštění se po téže obnově nezkouší znovu.
    ident, reset, now = "dddddddd-1111", time.time() - 600, time.time()
    job = account / "jobs" / ident[:8]
    job.mkdir(parents=True)
    (job / "state.json").write_text(json.dumps({"state": "blocked", "sessionId": ident, "name": "w-c", "cwd": str(repo)}))
    (account / "projects" / "p" / (ident + ".jsonl")).write_text(json.dumps(
        {"type": "assistant", "error": "rate_limit", "quotaLimits": {"resetsAt": reset}, "message": {"content": []}}) + "\n")
    (root.parent / "probuzeni.txt").write_text("rezim = provadet\n", encoding="utf-8")
    first = connect.wake_after_limit(root, now=now)
    check([r[0] for r in first] == ["chyba"] and "není jasné" in first[0][2], "první pokus: " + str(first))
    check(connect.wake_after_limit(root, now=now + 300) == [] and len(calls) == 5, "nejasné probuzení se zopakovalo")
    subprocess.run = real_run

    # 4. Zpráva jiné session: nespojeno = určitě neodešlo, spadlé spojení po připojení = nejasné.
    class Sock:
        fail = ""

        def __init__(self, *a): pass
        def __enter__(self): return self
        def __exit__(self, *a): return False
        def settimeout(self, value): pass

        def connect(self, path):
            if Sock.fail == "connect":
                raise ConnectionRefusedError("refused")

        def sendall(self, data):
            if Sock.fail == "send":
                raise TimeoutError("timed out")
    real_socket, socket.socket = socket.socket, Sock
    connect.session_socket = lambda key: ("/x", "t")
    peer = {"key": "e" * 32, "name": "druhá", "limit": ""}
    connect.peer_settings = lambda root: ("vse", True, 30)
    connect.peer_pick = lambda root, wanted: peer
    connect.session_entry = lambda key=None, pid=None: ({"sessionId": "moje-id", "name": "moje"}, account)
    connect.peer_account = lambda root, folder: "ucet"
    log = root.parent / "sessions-zpravy.log"
    send = lambda: connect.peer_send(root, {"session": "druhá", "text": "Ahoj session"})
    Sock.fail = "connect"
    text, failed = send()
    check(failed and text.startswith("Neposláno") and not log.exists(), "nespojeno: " + text)
    Sock.fail = "send"
    text, failed = send()
    check(failed and "není jasné" in text and "session_read" in text, "spadlé spojení: " + text)
    check(len(log.read_text(encoding="utf-8").splitlines()) == 1, "nejasná zpráva chybí v záznamu")
    Sock.fail = ""
    check(send()[1] is False, "běžná zpráva neprošla")
    socket.socket = real_socket

    # 5. Pošta přes HTTP (Gmail, Slack).
    def http_with(error, **kw):
        def fail(*a, **k):
            raise error
        real, messages.urllib.request.urlopen = messages.urllib.request.urlopen, fail
        try:
            return messages.http("POST", "https://example.invalid/send", "t", body={}, **kw)
        finally:
            messages.urllib.request.urlopen = real
    server = lambda code: urllib.error.HTTPError("u", code, "x", {}, io.BytesIO(b"detail"))
    for error in (TimeoutError("timed out"), ConnectionResetError("reset"), messages.http_client.IncompleteRead(b""), server(502)):
        check(messages.UNCLEAR in raised(messages.UnclearError, http_with, error, sends=True), "chybí věta UNCLEAR")
    for error in (urllib.error.URLError("no route"), server(400)):
        raised(messages.SourceError, http_with, error, sends=True)
    raised(messages.SourceError, http_with, TimeoutError("timed out"))   # čtení nic neodesílá

    # 6. Pošta přes SMTP: odmítnutí serverem je jisté, spadlé spojení ne.
    box = messages.ImapSource.__new__(messages.ImapSource)
    box.values, box.account, box.creds, box.warning = {}, "a", {"email": "a@example.com"}, ""

    class Server:
        def __init__(self, error): self.error = error
        def close(self): pass

        def send_message(self, message):
            raise self.error
    for error, kind in ((TimeoutError("timed out"), messages.UnclearError), (smtplib.SMTPServerDisconnected("lost"), messages.UnclearError),
                        (smtplib.SMTPDataError(554, b"spam"), messages.SourceError)):
        box.smtp = lambda error=error: Server(error)
        raised(kind, box.send_new, ["b@example.com"], [], "Předmět", "Text")

    def no_login():
        raise TimeoutError("timed out")
    box.smtp = no_login
    raised(messages.SourceError, box.send_new, ["b@example.com"], [], "Předmět", "Text")

    # 7. Co se dozví session, která mail navrhla.
    mail = {"source": "gmail:a", "to": ["b@example.com"], "cc": [], "subject": "P", "text": "T"}
    messages.settings = lambda root: {}
    messages.new_mail_check = lambda values, args: mail
    for error, words in ((messages.UNCLEAR + " (x)", "není jasné, jestli mail odešel"), ("konektor neodpověděl", "není jasné, jestli mail odešel"),
                         ("HTTP 400 bad", "ale selhalo")):
        connect.ask = lambda *a, error=error, **k: ("Uživatel zvolil: Odeslat – chyba: " + error, False)
        text, failed = connect.mail_new(root, {"source": "gmail:a"}, {"online": True}, 1)
        check(failed and words in text, "mail_new: " + text)
print("NEJASNY-OK")
