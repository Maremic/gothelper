"""Schránka IMAP/SMTP v Komunikaci: stažení nových, hledání, čtení vlákna, odpověď, přihlášení. Bez internetu: na 127.0.0.1
běží malý falešný IMAP server (skutečný protokol, aby se ověřila i práce s imaplib) a SMTP hraje náhradní třída.
Hlavní pojistky: nic se neoznačí jako přečtené, heslo se neobjeví ve výstupu ani v záznamu, nepovedená kopie v Odeslaných
není chyba odeslání. Spuštění: python3 tests/mail_imap_check.py → MAIL-IMAP-OK."""
import base64
import builtins
import email
import email.policy
import imaplib
import importlib.util
import json
import re
import socketserver
import sys
import tempfile
import threading
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(here / "connector"))
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
spec.loader.exec_module(connect)
import messages  # noqa: E402

SECRET = "tajné-" + "heslo"
USER = "office@firm.example"


def mail(sender, subject, text, ident, extra="", day=20, kind="text/plain"):
    subject = email.header.Header(subject, "utf-8").encode()
    return ("From: " + sender + "\r\nTo: " + USER + "\r\nSubject: " + subject + "\r\nDate: Sun, " + str(day) + " Dec 2026 10:00:00 +0100\r\n"
            "Message-ID: " + ident + "\r\n" + extra + "Content-Type: " + kind + "; charset=utf-8\r\nContent-Transfer-Encoding: 8bit\r\n\r\n"
            + text + "\r\n").encode()


with_file = ("From: Jana <jana@example.com>\r\nTo: " + USER + "\r\nSubject: Re: Dotaz\r\nDate: Tue, 22 Dec 2026 10:00:00 +0100\r\n"
             "Message-ID: <m3@example.com>\r\nReferences: <m1@example.com> <m2@firm.example>\r\nMIME-Version: 1.0\r\n"
             "Content-Type: multipart/mixed; boundary=XX\r\n\r\n--XX\r\nContent-Type: text/html; charset=utf-8\r\n\r\n"
             "<p>Díky,&nbsp;<b>posílám</b></p><style>x{}</style>\r\n--XX\r\nContent-Type: application/pdf\r\n"
             "Content-Disposition: attachment; filename=faktura.pdf\r\n\r\nPDF\r\n--XX--\r\n").encode()
BOX = {   # složka → {uid: [zpráva, přečtená]}
    "INBOX": {5: [mail("Jana <jana@example.com>", "Dotaz", "Dobrý den, kde je objednávka?", "<m1@example.com>"), True],
              7: [with_file, False],
              9: [mail("Web <web@firm.example>", "Formulář – poptávka", "Mám zájem o příšerně žluťoučký web", "<f1@firm.example>",
                       "Reply-To: zakaznik@example.com\r\n", 21), False]},
    "Odeslan&AOE-": {3: [mail("Firma <" + USER + ">", "Re: Dotaz", "Je na cestě.", "<m2@firm.example>",
                              "In-Reply-To: <m1@example.com>\r\nReferences: <m1@example.com>\r\n", 21), True]},
    "Trash": {1: [mail("Spam <s@example.com>", "Smazané", "nic", "<t1@example.com>"), True]},
}
FLAGS = {"INBOX": "", "Odeslan&AOE-": "\\Sent", "Trash": "\\Trash"}
commands, appended = [], []
state = {"append": True, "validity": 77}


class Server(socketserver.StreamRequestHandler):
    def reply(self, data):
        self.wfile.write(data if isinstance(data, bytes) else data.encode())
        self.wfile.flush()

    def matches(self, raw, seen, query, literal):
        """Jen podmínky, které test používá."""
        message = email.message_from_bytes(raw, policy=email.policy.default)
        whole = raw.decode() + str(message["Subject"])
        if query.startswith("OR HEADER Message-ID"):
            root = re.search(r'"(<[^"]+>)"', query).group(1)
            return root in (str(message["Message-ID"]) + str(message["References"]) + str(message["In-Reply-To"]))
        good = True
        for part in re.findall(r'NOT \S+|UNSEEN|ALL|FROM "[^"]*"|SUBJECT$|TEXT$|SINCE \S+', query):
            if part == "UNSEEN":
                good &= not seen
            elif part.startswith("FROM"):
                good &= part[6:-1].lower() in str(message["From"]).lower()
            elif part == "SUBJECT":
                good &= literal.lower() in str(message["Subject"]).lower()
            elif part == "TEXT":
                good &= literal.lower() in whole.lower()
        return good

    def handle(self):
        folder = None
        self.reply("* OK [CAPABILITY IMAP4rev1 AUTH=PLAIN] ready\r\n")
        while True:
            line = self.rfile.readline().decode()
            if not line:
                return
            literal, size = "", re.search(r"\{(\d+)\}\r\n$", line)
            if size:
                self.reply("+ go\r\n")
                literal = self.rfile.read(int(size.group(1)))
                self.rfile.readline()
                line = line[:size.start()]
            tag, _, rest = line.strip().partition(" ")
            commands.append(rest)
            name = rest.split(" ")[0].upper()
            if name == "CAPABILITY":
                self.reply("* CAPABILITY IMAP4rev1 AUTH=PLAIN\r\n")
            elif name == "AUTHENTICATE":
                self.reply("+ \r\n")
                if base64.b64decode(self.rfile.readline()).decode() != "\0" + USER + "\0" + SECRET:
                    self.reply(tag + " NO [AUTHENTICATIONFAILED] Authentication failed.\r\n")
                    continue
            elif name == "LIST":
                for f in BOX:
                    self.reply('* LIST (' + FLAGS[f] + ') "." ' + f + "\r\n")
                self.reply('* LIST (\\Noselect) "." archiv\r\n')
            elif name == "EXAMINE":
                folder = rest.split(" ", 1)[1].strip('"')
                self.reply("* " + str(len(BOX[folder])) + " EXISTS\r\n* OK [UIDVALIDITY " + str(state["validity"]) + "] ok\r\n")
            elif rest.startswith("UID SEARCH"):
                text = literal.decode() if literal else ""
                hits = [str(u) for u, (raw, seen) in BOX[folder].items() if self.matches(raw, seen, rest[11:], text)]
                self.reply("* SEARCH " + " ".join(hits) + "\r\n")
            elif rest.startswith("UID FETCH"):
                assert "BODY[" not in rest and "RFC822" not in rest, "čtení by označilo zprávu jako přečtenou: " + rest
                for u in rest.split(" ")[2].split(","):
                    if int(u) not in BOX[folder]:
                        continue
                    raw, seen = BOX[folder][int(u)]
                    if "HEADER.FIELDS" in rest:
                        raw = raw.split(b"\r\n\r\n")[0] + b"\r\n\r\n"
                    # UID schválně až za tělem: server to smí a parser to musí poznat
                    self.reply(b"* 1 FETCH (BODY[] {" + str(len(raw)).encode() + b"}\r\n" + raw + b" UID " + u.encode()
                               + b" FLAGS (" + (b"\\Seen" if seen else b"") + b"))\r\n")
            elif name == "APPEND":
                if not state["append"]:
                    self.reply(tag + " NO quota\r\n")
                    continue
                appended.append((rest, literal))
            elif name == "LOGOUT":
                self.reply("* BYE\r\n" + tag + " OK\r\n")
                return
            elif name in ("SELECT", "STORE", "EXPUNGE", "UID"):
                raise AssertionError("zápis do schránky: " + rest)
            self.reply(tag + " OK done\r\n")


class Smtp:
    sent, logins, refuse = [], [], {}

    def __init__(self, host, port, timeout=None, context=None):
        assert context is not None and context.check_hostname

    def ehlo(self):
        pass

    def docmd(self, name, value):
        Smtp.logins.append(base64.b64decode(value.split()[1]).decode())
        return (235, b"ok") if Smtp.logins[-1].endswith("\0" + SECRET) else (535, b"bad credentials")

    def send_message(self, message):
        Smtp.sent.append(message)
        return Smtp.refuse

    def close(self):
        pass


class Threads(socketserver.ThreadingTCPServer):
    daemon_threads = True


server = Threads(("127.0.0.1", 0), Server)
threading.Thread(target=server.serve_forever, daemon=True).start()
plain_imap = imaplib.IMAP4


def fake_ssl(host, port, ssl_context=None, timeout=None):
    assert ssl_context is not None and ssl_context.check_hostname, "certifikát se musí ověřovat"
    return plain_imap("127.0.0.1", server.server_address[1], timeout)


messages.imaplib.IMAP4_SSL = fake_ssl
messages.smtplib.SMTP_SSL = Smtp
messages.SECRETS = Path(tempfile.mkdtemp())
messages.ImapSource.roundcube = staticmethod(lambda host: "https://" + host)


def fails(call, part):
    try:
        call()
    except messages.SourceError as err:
        assert part in str(err), str(err)
        assert SECRET not in str(err)
        return
    raise AssertionError("nic neselhalo, čekalo se: " + part)


# Překlad hledání: co IMAP neumí, je chyba, ne tiše vynechaná podmínka.
assert messages.imap_query("is:unread in:inbox") == ("inbox", [("UNSEEN", None)])
assert messages.imap_query('from:jana -subject:"nová faktura" after:2026/12/01') == (
    "", [('FROM "jana"', None), ("NOT SUBJECT", "nová faktura"), ("SINCE 1-Dec-2026", None)])
assert messages.imap_query('a"b')[1][0][0] == 'TEXT "a\\"b"'
for bad in ("a OR b", "(a b)", "size:5m", "after:2026/13/40", "is:important"):
    fails(lambda: messages.imap_query(bad), "")
assert messages.folder_name("Odeslan&AOE- A&-B") == "Odeslaná A&B"

# Přihlášení: špatné heslo se neuloží; dobré uloží soubor jen pro uživatele.
answers = {"E-mail": USER, "Your name": "Firma Žluť"}
builtins.input = lambda label: next((v for k, v in answers.items() if label.startswith(k)), "")
messages.getpass.getpass = lambda label: "jiné"
try:
    messages.ImapSource.login("web")
    raise AssertionError("špatné heslo prošlo")
except SystemExit as err:
    assert "Not saved" in str(err) and "jiné" not in str(err), err
assert not list(messages.SECRETS.glob("*"))
messages.getpass.getpass = lambda label: SECRET
messages.ImapSource.login("web")
stored = messages.SECRETS / "imap-web.json"
assert stored.stat().st_mode & 0o777 == 0o600
assert json.loads(stored.read_text())["imap_host"] == "mail.firm.example" and not Smtp.sent

with tempfile.TemporaryDirectory() as tmp:
    root = Path(tmp) / "bridge"
    root.mkdir()
    config = root.parent / "komunikace.txt"
    config.write_text("mode = send\nsources = imap:web\n", encoding="utf-8")
    values = messages.settings(root)
    assert values["sources"] == ["imap:web"]

    # Stažení: jen nepřečtené z doručené; formulář se odpovídá na Reply-To a okno tu adresu ukazuje.
    out = messages.fetch(root)
    assert out["sources"][0]["ok"], out["sources"]
    items = {i["subject"]: i for i in out["items"]}
    assert set(items) == {"Re: Dotaz", "Formulář – poptávka"}, items
    form = items["Formulář – poptávka"]
    assert form["conversation"] == form["reply"]["to"] == "zakaznik@example.com" and form["from"] == "Web"
    assert form["link"] == "https://mail.firm.example/?_task=mail&_mbox=INBOX&_uid=9&_action=show", form["link"]
    assert items["Re: Dotaz"]["text"] == "Díky, posílám" and form["time"] > 1.7e9

    # Schránka jménem i adresou; hledání s diakritikou, víc podmínek naráz, koš se neprohledává.
    assert messages.mailbox(values, "web") == messages.mailbox(values, USER.upper()) == ("imap:web", "")
    text, failed = connect.mail_look(root, "mail_search", {"query": "žluťoučký from:web příšerně"})
    assert not failed and "1 zpráv" in text and "● id " in text and "Formulář – poptávka" in text, text
    text, failed = connect.mail_look(root, "mail_search", {"account": "web", "query": "newer_than:3000d"})
    assert "4 zpráv" in text and "Smazané" not in text, text
    assert text.index("22 Dec") < text.index("20 Dec")
    text, failed = connect.mail_look(root, "mail_search", {"query": "in:sent"})
    assert "1 zpráv" in text and "Firma" in text, text
    text, failed = connect.mail_look(root, "mail_search", {"query": "a OR b"})
    assert failed and "OR" in text

    # Vlákno přes doručenou i odeslanou poštu, od nejstarší, přílohy jménem.
    ident = items["Re: Dotaz"]["reply"]["thread"]
    text, failed = connect.mail_look(root, "mail_read", {"id": ident})
    assert not failed, text
    assert text.index("kde je objednávka") < text.index("Je na cestě") < text.index("Díky, posílám"), text
    assert "Přílohy: faktura.pdf" in text and "<b>" not in text and "Formulář" not in text
    assert [t for _, t in messages.open_source("imap:web", values).thread({"thread": ident})][1] == "Je na cestě."
    for bad in ("0" * 24, ident[:-1], ident[:16] + "000000ff"):
        text, failed = connect.mail_look(root, "mail_read", {"id": bad})
        assert failed and "not found" in text, text
    state["validity"] = 78      # server složku přečísloval → staré ID nesmí ukázat jinou zprávu
    text, failed = connect.mail_look(root, "mail_read", {"id": ident})
    assert failed and "not found" in text, text
    state["validity"] = 77

    # Odpověď z okna: hlavičky vlákna, kopie do Odeslaných.
    def send(ident, prefix, request, call):
        (root / (prefix + "-" + ident + ".json")).write_text(json.dumps(dict(request, confirmed=True)), encoding="utf-8")
        call(root, ident)
        return json.loads((root / (prefix + "-" + ident + ".out.json")).read_text(encoding="utf-8"))

    result = send("a1a1a1", "send-msg", {"item": items["Re: Dotaz"]["id"], "text": "Děkujeme."}, messages.send)
    assert result["status"] == "ok", result
    sent = Smtp.sent[-1]
    assert sent["To"] == "jana@example.com" and sent["Subject"] == "Re: Dotaz" and sent["In-Reply-To"] == "<m3@example.com>"
    assert sent["References"] == "<m1@example.com> <m2@firm.example> <m3@example.com>" and str(sent["From"]) == "Firma Žluť <" + USER + ">"
    assert sent["Message-ID"].endswith("@firm.example>") and sent["Date"]
    assert len(appended) == 1 and "Odeslan&AOE-" in appended[0][0] and b"Subject: Re: Dotaz" in appended[0][1]

    # Nový mail a odpověď do vlákna podle ID (návrh ze session); cizí adresa odesílatele ne.
    new = {"source": "imap:web", "to": "Jana Nová <jana@example.com>", "cc": "petr@example.com", "subject": "Nabídka", "text": "Dobrý den"}
    assert send("b1b1b1", "new-mail", new, messages.new_mail)["status"] == "ok"
    assert Smtp.sent[-1]["Cc"] == "petr@example.com" and Smtp.sent[-1]["In-Reply-To"] is None
    assert send("b2b2b2", "new-mail", dict(new, reply_to=ident), messages.new_mail)["status"] == "ok"
    assert Smtp.sent[-1]["In-Reply-To"] == "<m3@example.com>"
    count = len(Smtp.sent)
    assert send("b3b3b3", "new-mail", dict(new, **{"from": "boss@firm.example"}), messages.new_mail)["status"] == "error"
    assert len(Smtp.sent) == count

    # Kopie se neuložila: mail odešel, takže „ok“ a řádek v záznamu. Odmítnutá adresa: chyba řekne, že ostatním odešel.
    state["append"] = False
    assert send("c1c1c1", "new-mail", new, messages.new_mail)["status"] == "ok"
    Smtp.refuse = {"petr@example.com": (550, b"no")}
    result = send("c2c2c2", "new-mail", new, messages.new_mail)
    assert result["status"] == "error" and "petr@example.com" in result["text"] and "ODEŠEL" in result["text"], result

    # Režim read nic nepošle; špatné heslo = čitelná chyba zdroje.
    count = len(Smtp.sent)
    config.write_text("mode = read\nsources = imap:web\n", encoding="utf-8")
    assert send("d1d1d1", "new-mail", new, messages.new_mail)["status"] == "error" and len(Smtp.sent) == count
    stored.write_text(json.dumps(dict(json.loads(stored.read_text()), password="jiné")))
    out = messages.fetch(root)
    assert not out["sources"][0]["ok"] and "Authentication failed" in out["sources"][0]["error"], out

    log = (root.parent / "komunikace-log.tsv").read_text(encoding="utf-8")
    assert "sent-copy-error\timap:web" in log and "mail-search\timap:web" in log
    for private in (SECRET, "jana", "Nabídka", "žluťoučký"):
        assert private not in log, private

assert not any(SECRET in c for c in commands)
server.shutdown()
print("MAIL-IMAP-OK")
