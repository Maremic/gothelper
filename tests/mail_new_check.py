"""Nový mail ze session (mcp__gothelper__mail_new, quest:182): nástroj mail NIKDY neodešle sám. Ověří údaje, založí kartu
(ask-<klíč>.txt) a vedle ní mail-<klíč>.json pro Abyssu a čeká na odpověď. Tady hrajeme Abyssu: přečteme kartu
a návrh, odpovíme. Žádná síť, nic mimo dočasnou složku. Spuštění: python3 tests/mail_new_check.py → MAIL-NEW-OK."""
import importlib.util
import json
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
import messages  # noqa: E402  (stejný modul, který si nástroj naimportuje)

sent = []
messages.http = lambda *a, **k: sent.append(a) or {}   # kdyby cokoli zkusilo síť, test to uvidí
connect.own_session_key = lambda: "b" * 32


def run(root, args, reply):
    """Pustí nástroj; reply(card, mail) vrátí (druh, text) odpovědi karty, nebo None = nikdo neodpoví."""
    seen = {}

    def abyssa():
        for _ in range(200):
            cards = list(root.glob("ask-*.txt"))
            if cards:
                key = cards[0].stem[4:]
                seen["card"] = cards[0].read_text(encoding="utf-8")
                mail = root / ("mail-" + key + ".json")
                seen["mail"] = json.loads(mail.read_text(encoding="utf-8")) if mail.exists() else None
                answer = reply(seen["card"], seen["mail"])
                if answer:
                    # Jako Abyssa: dočasný soubor a přejmenování, ať konektor nečte půlku zápisu.
                    temp = root / ("answer-" + key + ".tmp")
                    temp.write_text(answer[0] + "\n" + answer[1], encoding="utf-8")
                    temp.replace(root / ("answer-" + key + ".txt"))
                return
            time.sleep(0.02)

    thread = threading.Thread(target=abyssa)
    thread.start()
    result = connect.mail_new(root, args, {"online": True}, 1)
    thread.join()
    return result, seen


with tempfile.TemporaryDirectory() as tmp:
    root = Path(tmp) / "bridge"
    root.mkdir()
    settings = root.parent / "komunikace.txt"
    mail = {"source": "gmail:firma", "to": "Jana Nová <jana@example.com>", "cc": "petr@example.com", "subject": "Nabídka",
            "text": "Dobrý den,\nposílám nabídku."}

    # 1. Režim read: nic se nenavrhne ani neodešle, chyba hned (bez karty).
    settings.write_text("mode = read\nsources = gmail:firma\n", encoding="utf-8")
    (text, failed), seen = run(root, mail, lambda c, m: None)
    assert failed and "mode = send" in text and not seen, text

    # 2. Zdroj, který není zapnutý, a Slack se odmítnou.
    settings.write_text("mode = send\nsources = gmail:firma, slack\n", encoding="utf-8")
    for source in ("gmail:osobni", "slack"):
        (text, failed), seen = run(root, dict(mail, source=source), lambda c, m: None)
        assert failed and not seen, (source, text)

    # 3. Rozbitá adresa nebo podstrčená hlavička → odmítnuto bez karty.
    for bad in ("jana", "jana@", "a@b.cz\nBcc: x@y.cz", ""):
        (text, failed), seen = run(root, dict(mail, to=bad), lambda c, m: None)
        assert failed and not seen, (bad, text)

    # 4. Karta ukáže schránku, adresáty, předmět i celý text; volby Odeslat / Zamítnout; návrh vedle karty.
    (text, failed), seen = run(root, mail, lambda c, m: ("option", "Zamítnout"))
    card = seen["card"].split("\n")
    assert card[2:5] == ["2", "Odeslat", "Zamítnout"], card
    for part in ("Schránka: gmail:firma", "Komu: Jana Nová <jana@example.com>", "Kopie: petr@example.com",
                 "Předmět: Nabídka", "posílám nabídku."):
        assert part in seen["card"], part
    assert seen["mail"] == {"source": "gmail:firma", "to": ["Jana Nová <jana@example.com>"], "cc": ["petr@example.com"],
                            "subject": "Nabídka", "text": "Dobrý den,\nposílám nabídku."}, seen["mail"]
    assert not failed and "zamítl" in text, text
    assert not list(root.glob("*")), "karta a návrh se po odpovědi mají smazat: " + repr(list(root.glob("*")))

    # 5. Odeslat: odesílá Abyssa (ne nástroj); nástroj jen přečte výsledek z odpovědi.
    (text, failed), _ = run(root, mail, lambda c, m: ("option", "Odeslat – odesláno"))
    assert not failed and text == "Mail odeslán (gmail:firma).", text
    (text, failed), _ = run(root, mail, lambda c, m: ("option", "Odeslat – chyba: HTTP 403"))
    assert failed and "HTTP 403" in text, text
    (text, failed), _ = run(root, mail, lambda c, m: ("text", "Oslov ji Jani"))
    assert not failed and "Nic se neodeslalo" in text and "Oslov ji Jani" in text, text

    # 6. Holé „Odeslat“ v odpovědi (např. odpověď zapsaná mimo Abyssu) NENÍ odeslání: nástroj to tak nehlásí.
    (text, failed), _ = run(root, mail, lambda c, m: ("option", "Odeslat"))
    assert "Nic se neodeslalo" in text, text

    # 7. Abyssa neběží → chyba hned.
    text, failed = connect.mail_new(root, mail, {"online": False}, 1)
    assert failed and "neběží" in text, text

    assert not sent, "nástroj nesmí sahat na síť: " + repr(sent)
    assert not (root.parent / "komunikace-log.tsv").exists() or "jana" not in (root.parent / "komunikace-log.tsv").read_text()

print("MAIL-NEW-OK")
