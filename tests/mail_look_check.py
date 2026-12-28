"""Pošta pro session (17. 12. 2026): mcp__gothelper__mail_search / mcp__gothelper__mail_read (jen čtení) a mcp__gothelper__mail_new s reply_to
a aliasem. Bez sítě: Gmail API hraje falešné http(). Ověřuje, že hledání a čtení nic neposílá, že odpověď do vlákna
bere hlavičky z Gmailu, že alias jde jako From jen ověřený, a že záznam neobsahuje dotaz, adresy ani text.
Spuštění: python3 tests/mail_look_check.py → MAIL-LOOK-OK."""
import base64
import importlib.util
import json
import sys
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(here / "connector"))
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
spec.loader.exec_module(connect)
import messages  # noqa: E402

calls = []


def b64(text):
    return base64.urlsafe_b64encode(text.encode()).decode()


def fake_http(method, url, token=None, form=None, body=None, headers=None, sends=False):
    calls.append((method, url, body))
    path = url.split("/users/me/", 1)[-1].split("?")[0]
    if path == "settings/sendAs":
        if token == "TOKEN-OSOBNI":
            return {"sendAs": [{"sendAsEmail": "me@example.com"}]}
        return {"sendAs": [{"sendAsEmail": "box@example.com"}, {"sendAsEmail": "office@firm.example", "verificationStatus": "accepted"},
                           {"sendAsEmail": "pending@firm.example", "verificationStatus": "pending"}]}
    if path == "messages":
        return {"messages": [{"id": "aa11bb22", "threadId": "th0001"}]}
    if path == "messages/aa11bb22":
        return {"id": "aa11bb22", "threadId": "th0001", "labelIds": ["UNREAD"], "snippet": "Dobrý den",
                "payload": {"headers": [{"name": "From", "value": "Jana <jana@example.com>"}, {"name": "Subject", "value": "Dotaz"},
                                        {"name": "Message-ID", "value": "<m1@example.com>"}, {"name": "References", "value": "<m0@example.com>"},
                                        {"name": "Date", "value": "Thu, 17 Dec 2026"}]}}
    if path == "threads/th0001":
        return {"messages": [
            {"id": "aa11bb22", "payload": {"headers": [{"name": "From", "value": "Jana <jana@example.com>"}], "mimeType": "multipart/mixed",
                                           "parts": [{"mimeType": "text/plain", "body": {"data": b64("Dobrý den,\nkde je objednávka?")}},
                                                     {"mimeType": "application/pdf", "filename": "faktura.pdf", "body": {}}]}},
            {"id": "cc33dd44", "payload": {"headers": [{"name": "From", "value": "Firma <office@firm.example>"}], "mimeType": "text/html",
                                           "body": {"data": b64("<p>Odpověď&nbsp;<b>firmy</b></p><style>x{}</style>")}}}]}
    if path == "messages/send":
        return {"id": "sent1"}
    raise AssertionError("unexpected call " + url)


messages.http = fake_http
connect.own_session_key = lambda: "c" * 32
secrets_dir = Path(tempfile.mkdtemp())
messages.SECRETS = secrets_dir
(secrets_dir / "gmail-firma.json").write_text(json.dumps({"refresh_token": "r", "access_token": "TOKEN-SECRET", "expires": 9e12,
                                                          "client_id": "i", "client_secret": "s", "email": "box@example.com"}))
(secrets_dir / "gmail-osobni.json").write_text(json.dumps({"refresh_token": "r", "access_token": "TOKEN-OSOBNI", "expires": 9e12,
                                                           "client_id": "i", "client_secret": "s", "email": "me@example.com"}))

with tempfile.TemporaryDirectory() as tmp:
    root = Path(tmp) / "bridge"
    root.mkdir()
    (root.parent / "komunikace.txt").write_text("mode = read\nsources = gmail:osobni, gmail:firma\n", encoding="utf-8")
    values = messages.settings(root)

    # Výběr schránky: jméno, e-mail účtu, alias; bez účtu u dvou schránek chyba; neověřený alias ne.
    assert messages.mailbox(values, "firma") == ("gmail:firma", "")
    assert messages.mailbox(values, "ME@example.com") == ("gmail:osobni", "")
    assert messages.mailbox(values, "office@firm.example") == ("gmail:firma", "office@firm.example")
    for bad in ("", "pending@firm.example", "nic"):
        try:
            messages.mailbox(values, bad)
            raise AssertionError("mailbox accepted " + bad)
        except messages.SourceError:
            pass

    # Hledání a čtení: jen GET, výsledek s ID, přílohy jménem, HTML bez značek, token nikde ve výstupu.
    calls.clear()
    text, failed = connect.mail_look(root, "mail_search", {"account": "firma", "query": "from:jana tajne-heslo"})
    assert not failed and "id aa11bb22" in text and "● " in text and "Předmět: Dotaz" in text, text
    text, failed = connect.mail_look(root, "mail_read", {"account": "firma", "id": "aa11bb22"})
    assert not failed and "kde je objednávka?" in text and "Přílohy: faktura.pdf" in text and "Odpověď firmy" in text, text
    assert "<b>" not in text and "x{}" not in text and "TOKEN-SECRET" not in text
    assert text.index("kde je objednávka") < text.index("Odpověď firmy")      # od nejstarší
    assert all(c[0] == "GET" for c in calls), calls
    text, failed = connect.mail_look(root, "mail_read", {"account": "firma", "id": "../x"})
    assert failed and "bad message id" in text
    log = (root.parent / "komunikace-log.tsv").read_text(encoding="utf-8")
    assert "mail-search\tgmail:firma" in log and "tajne-heslo" not in log and "jana" not in log

    # Režim off: nic se nečte.
    (root.parent / "komunikace.txt").write_text("mode = off\nsources = gmail:firma\n", encoding="utf-8")
    text, failed = connect.mail_look(root, "mail_search", {"query": "x"})
    assert failed and "off" in text

    # Odpověď do vlákna z aliasu: karta ukáže Od + na co se odpovídá, mail-<klíč>.json nese from/reply_to,
    # předmět se doplní „Re: …“. Abyssa (stará i nová) pošle jen source/to/cc/subject/text – zbytek si konektor
    # najde ve vlastním návrhu (proposal_extras) a pošle s threadId, In-Reply-To a From.
    (root.parent / "komunikace.txt").write_text("mode = send\nsources = gmail:osobni, gmail:firma\n", encoding="utf-8")
    import threading
    import time
    seen = {}

    def abyssa():
        for _ in range(300):
            cards = list(root.glob("ask-*.txt"))
            if cards:
                key = cards[0].stem[4:]
                seen["card"] = cards[0].read_text(encoding="utf-8")
                proposal = json.loads((root / ("mail-" + key + ".json")).read_text(encoding="utf-8"))
                seen["proposal"] = proposal
                request = {k: proposal[k] for k in ("source", "to", "cc", "subject", "text")}
                request["confirmed"] = True
                (root / "new-mail-a1a1a1.json").write_text(json.dumps(request), encoding="utf-8")
                messages.new_mail(root, "a1a1a1")
                seen["out"] = json.loads((root / "new-mail-a1a1a1.out.json").read_text(encoding="utf-8"))
                temp = root / ("answer-" + key + ".tmp")
                temp.write_text("option\nOdeslat – odesláno", encoding="utf-8")
                temp.replace(root / ("answer-" + key + ".txt"))
                return
            time.sleep(0.02)

    def gothelper_safe():
        try:
            abyssa()
        except BaseException as err:   # chyba v „Abysse“ = test spadne hned, ne po 30 min čekání karty
            seen["error"] = repr(err)
            for card in root.glob("ask-*.txt"):
                key = card.stem[4:]
                (root / ("answer-" + key + ".txt")).write_text("option\nZamítnout", encoding="utf-8")

    calls.clear()
    worker = threading.Thread(target=gothelper_safe)
    worker.start()
    result = connect.mail_new(root, {"source": "office@firm.example", "to": "jana@example.com", "reply_to": "aa11bb22",
                                     "text": "Dobrý den,\nobjednávka je na cestě."}, {"online": True}, 1)
    worker.join()
    assert "error" not in seen, seen.get("error")
    assert "Od: office@firm.example" in seen["card"] and "Odpověď na: Jana <jana@example.com> – „Dotaz“" in seen["card"], seen["card"]
    assert "Předmět: Re: Dotaz" in seen["card"]
    assert seen["proposal"]["source"] == "gmail:firma" and seen["proposal"]["reply_to"] == "aa11bb22"
    assert seen["out"]["status"] == "ok", seen["out"]
    sent = [c for c in calls if c[1].endswith("messages/send")]
    assert len(sent) == 1 and sent[0][2]["threadId"] == "th0001"
    raw = base64.urlsafe_b64decode(sent[0][2]["raw"]).decode()
    assert "From: office@firm.example" in raw and "In-Reply-To: <m1@example.com>" in raw and "References: <m0@example.com> <m1@example.com>" in raw
    assert result[0].startswith("Mail odeslán (gmail:firma, od office@firm.example, do vlákna)"), result

    # Neověřený alias se neodešle ani při podstrčené žádosti.
    calls.clear()
    (root / "new-mail-b2b2b2.json").write_text(json.dumps({"source": "gmail:firma", "to": "jana@example.com", "subject": "x", "text": "y",
                                                       "from": "pending@firm.example", "confirmed": True}), encoding="utf-8")
    messages.new_mail(root, "b2b2b2")
    assert json.loads((root / "new-mail-b2b2b2.out.json").read_text())["status"] == "error"
    assert not [c for c in calls if c[1].endswith("messages/send")]

print("MAIL-LOOK-OK")
