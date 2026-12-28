"""Kontrola okna Komunikace (connector/messages.py) bez sítě a bez Abyssy: falešné zdroje a falešné Slack API.
Spuštění: python3 tests/messages_check.py  → MESSAGES-OK. Nic mimo dočasnou složku nemění."""
import importlib.util
import json
import os
import stat
import sys
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("messages", here / "connector" / "messages.py")
messages = importlib.util.module_from_spec(spec)
spec.loader.exec_module(messages)


def check(ok, what):
    if not ok:
        raise SystemExit("messages_check: " + what)


sent = []


class FakeSource:
    name = "fake"

    def __init__(self, values):
        pass

    def fetch(self, state):
        state["rounds"] = state.get("rounds", 0) + 1
        return [messages.item("fake", "C1:1", kind="dm", conversation="Jana", text="ahoj  \n  jak to jde", time=2,
                              reply={"channel": "C1", "thread_ts": ""}),
                messages.item("fake", "C2:1", kind="channel", conversation="#it", text="starší", time=1, reply={"channel": "C2"})]

    def thread(self, reply):
        return [("Jana", "ahoj")]

    def send(self, reply, text):
        sent.append((reply["channel"], text))


class BrokenSource(FakeSource):
    def fetch(self, state):
        raise messages.SourceError("not logged in")


messages.SOURCES.update(fake=FakeSource, broken=BrokenSource)

with tempfile.TemporaryDirectory() as tmp:
    root = Path(tmp) / "bridge"
    root.mkdir()
    messages.SECRETS = Path(tmp) / "secrets"

    # 1. Bez nastavení: soubor se založí s výchozím vypnuto a nic se nestahuje.
    out = messages.fetch(root)
    check((root.parent / "komunikace.txt").exists(), "nastavení se nezaložilo")
    check(out["mode"] == "off" and out["items"] == [], "výchozí má být vypnuto")

    # 2. Čtení: dva zdroje, jeden rozbitý – druhý se ukáže, chyba u zdroje; řazení od nejnovější.
    (root.parent / "komunikace.txt").write_text("mode = read\nsources = fake, broken, neznamy\n", encoding="utf-8")
    out = messages.fetch(root)
    data = json.loads((root / "messages.json").read_text(encoding="utf-8"))
    check([s["name"] for s in data["sources"]] == ["fake", "broken"], "neznámý zdroj se měl ignorovat")
    check(data["sources"][1]["ok"] is False and "not logged in" in data["sources"][1]["error"], "chyba zdroje chybí")
    check([i["id"] for i in data["items"]] == ["fake:C1:1", "fake:C2:1"], "špatné pořadí / id")
    check(data["items"][0]["text"] == "ahoj jak to jde", "text se neznormalizoval")
    check(json.loads((root.parent / "komunikace-stav.json").read_text())["rounds"] == 1, "stav zdroje se neuložil")

    def ask(prefix, ident, body):
        (root / (prefix + "-" + ident + ".json")).write_text(json.dumps(body), encoding="utf-8")

    def result(prefix, ident):
        return json.loads((root / (prefix + "-" + ident + ".out.json")).read_text(encoding="utf-8"))

    # 3. Odeslání v režimu read se odmítne.
    ask("send-msg", "aaaaaa01", {"item": "fake:C1:1", "text": "díky", "confirmed": True})
    messages.send(root, "aaaaaa01")
    check(result("send-msg", "aaaaaa01")["status"] == "error" and not sent, "v režimu read se nesmí odesílat")
    check(not (root / "send-msg-aaaaaa01.json").exists(), "žádost se nesmazala")

    (root.parent / "komunikace.txt").write_text("mode = send\nsources = fake\n", encoding="utf-8")
    # 4. Bez potvrzení nic.
    ask("send-msg", "aaaaaa02", {"item": "fake:C1:1", "text": "díky"})
    messages.send(root, "aaaaaa02")
    check(result("send-msg", "aaaaaa02")["text"] == "not confirmed" and not sent, "bez potvrzení se nesmí odesílat")
    # 5. Zpráva, která v seznamu není (cizí cíl), se odmítne; cíl nejde podstrčit v žádosti.
    ask("send-msg", "aaaaaa03", {"item": "fake:CX:9", "text": "x", "confirmed": True, "reply": {"channel": "CX"}})
    messages.send(root, "aaaaaa03")
    check(result("send-msg", "aaaaaa03")["status"] == "error" and not sent, "neznámá zpráva se nesmí odeslat")
    ask("send-msg", "aaaaaa04", {"item": "fake:C1:1", "text": "  díky, mrknu  ", "confirmed": True, "reply": {"channel": "CX"}})
    messages.send(root, "aaaaaa04")
    check(result("send-msg", "aaaaaa04")["status"] == "ok", "potvrzené odeslání selhalo")
    check(sent == [("C1", "díky, mrknu")], "odeslalo se jinam nebo jiný text: " + repr(sent))
    # 6. Špatné id žádosti (cesta mimo most) se nepřijme.
    try:
        messages.send(root, "../x")
        check(False, "špatné id prošlo")
    except SystemExit as err:
        check(str(err) == "bad id", "špatné id: " + str(err))

    # 7. Záznam bez textu zpráv a jmen.
    logged = (root.parent / "komunikace-log.tsv").read_text(encoding="utf-8")
    check("send\tfake\tC1\t11" in logged and "fetch-error\tbroken" in logged, "záznam chybí: " + logged)
    check("díky" not in logged and "Jana" not in logged and "ahoj" not in logged, "záznam obsahuje text nebo jméno")

    # 8. Tajemství jen pro vlastníka.
    messages.save_secret("fake", {"token": "x"})
    check(stat.S_IMODE(os.stat(messages.SECRETS / "fake.json").st_mode) == 0o600, "token není 600")
    check(stat.S_IMODE(os.stat(messages.SECRETS).st_mode) == 0o700, "složka tajemství není 700")
    check(messages.secret("fake") == {"token": "x"}, "token se nenačetl")

    # 9. Slack: nové = po last_read, vlastní zprávy a připojení do kanálu se nepočítají, DM vždy, kanály po dávkách,
    #    odkaz rovnou na vlákno, odpověď do vlákna.
    messages.save_secret("slack", {"token": "xoxp-test", "team": "T", "team_id": "T1", "url": "https://ws.slack.com/", "user_id": "UME"})
    calls = []

    def fake_http(method, url, token=None, form=None, body=None, headers=None, sends=False):
        name = url.rsplit("/", 1)[1]
        calls.append((name, dict(form or {})))
        if name == "users.conversations":
            return {"ok": True, "channels": [{"id": "D1", "is_im": True, "user": "U1"}, {"id": "C1", "name": "it"}, {"id": "C2", "name": "obchod"}]}
        if name == "conversations.info":
            return {"ok": True, "channel": {"last_read": "100.0"}}
        if name == "conversations.history":
            if form["channel"] == "D1":
                return {"ok": True, "messages": [{"type": "message", "user": "U1", "text": "ahoj", "ts": "105.5"},
                                                 {"type": "message", "user": "UME", "text": "moje", "ts": "104.0"}]}
            if form["channel"] == "C1":
                return {"ok": True, "messages": [{"type": "message", "user": "U2", "text": "ve vlákně", "ts": "110.1", "thread_ts": "101.0"},
                                                 {"type": "message", "subtype": "channel_join", "user": "U3", "ts": "109.0"}]}
            return {"ok": True, "messages": []}
        if name == "users.info":
            return {"ok": True, "user": {"profile": {"display_name": {"U1": "Jana", "U2": "Petr"}[form["user"]]}}}
        if name == "chat.postMessage":
            return {"ok": True, "ts": "200.0"}
        raise AssertionError(name)

    messages.http = fake_http
    values = messages.settings(root)
    values["slack.channels"] = "2"
    source = messages.SlackSource(values)
    state = {}
    found = source.fetch(state)
    check([c[1]["channel"] for c in calls if c[0] == "conversations.history"] == ["D1", "C1"], "dávka kanálů: " + repr(calls))
    check(all(c[1].get("oldest") == "100.0" for c in calls if c[0] == "conversations.history"), "nové mají být po last_read")
    dm, thread = found
    check(dm["kind"] == "dm" and dm["conversation"] == "Jana" and dm["count"] == 1, "DM: " + repr(dm))
    check(dm["link_app"] == "slack://channel?team=T1&id=D1&message=105.5", "odkaz do aplikace: " + dm["link_app"])
    check(thread["link"] == "https://ws.slack.com/archives/C1/p1101?thread_ts=101.0&cid=C1", "odkaz na vlákno: " + thread["link"])
    check(thread["reply"] == {"channel": "C1", "thread_ts": "101.0"} and thread["count"] == 1, "odpověď do vlákna: " + repr(thread))
    calls.clear()
    source.fetch(state)
    check([c[1]["channel"] for c in calls if c[0] == "conversations.history"] == ["D1", "C2"], "další kolo má vzít další kanál")
    source.send(thread["reply"], "ok")
    check(calls[-1] == ("chat.postMessage", {"channel": "C1", "text": "ok", "thread_ts": "101.0"}), "odeslání: " + repr(calls[-1]))

    # 10. Gmail: odpověď do stejného vlákna s hlavičkami odpovědi.
    messages.save_secret("gmail", {"client_id": "c", "client_secret": "s", "refresh_token": "r", "access_token": "a",
                                   "expires": 9e12, "email": "ja@example.com"})
    posted = []
    messages.http = lambda method, url, token=None, form=None, body=None, headers=None, sends=False: posted.append(body) or {"id": "m2"}
    gmail = messages.GmailSource(values)
    gmail.send({"thread": "t1", "to": "Jana <j@example.com>", "subject": "Faktura", "message_id": "<a@x>", "references": ""}, "Díky.")
    raw = __import__("base64").urlsafe_b64decode(posted[0]["raw"]).decode()
    check(posted[0]["threadId"] == "t1" and "Subject: Re: Faktura" in raw and "In-Reply-To: <a@x>" in raw, "gmail odpověď: " + raw)
    check(gmail.link("t1") == "https://mail.google.com/mail/?authuser=ja@example.com#all/t1", "gmail odkaz")

    # 11. Víc Gmailů: gmail:<účet> má vlastní přihlášení a vlastní hledání, zpráva nese zdroj, ze kterého odpoví.
    messages.save_secret("gmail-firma", {"client_id": "c", "client_secret": "s", "refresh_token": "r", "access_token": "a",
                                         "expires": 9e12, "email": "firma@example.com"})
    check(messages.valid_source("gmail:firma") and not messages.valid_source("slack:x") and not messages.valid_source("gmail:A b"),
          "platné zdroje gmail:<účet>")
    asked = []
    def fake_http(method, url, token=None, form=None, body=None, headers=None, sends=False):
        asked.append(url)
        if "/messages?" in url:
            return {"messages": [{"id": "m1", "threadId": "t9"}]}
        return {"payload": {"headers": [{"name": "From", "value": "Eva <e@example.com>"}, {"name": "Subject", "value": "Ahoj"}]},
                "snippet": "text", "internalDate": "1000"}
    messages.http = fake_http
    firma = messages.open_source("gmail:firma", dict(values, **{"gmail.firma.query": "label:prace is:unread"}))
    found = firma.fetch({})
    check(found[0]["source"] == "gmail:firma" and found[0]["account"] == "firma@example.com", "zdroj účtu: " + repr(found[0]))
    check("label%3Aprace" in asked[0], "hledání účtu: " + asked[0])
    try:
        messages.open_source("gmail:osobni", values)
        check(False, "nepřihlášený účet má hlásit chybu")
    except messages.SourceError as err:
        check("login gmail:osobni" in str(err), "nápověda k přihlášení: " + str(err))

    # 12. Nový mail (quest:182): jen v režimu send, jen s confirmed, jen ze zapnuté schránky Gmail, platné adresy,
    #     nové vlákno (bez threadId a In-Reply-To), v záznamu jen akce + zdroj + počet znaků.
    posted.clear()
    messages.http = lambda method, url, token=None, form=None, body=None, headers=None, sends=False: posted.append((url, body)) or {"id": "n1"}
    (root.parent / "komunikace-log.tsv").unlink()
    new = {"source": "gmail:firma", "to": "Jana Nová <jana@example.com>, petr@example.com", "cc": "eva@example.com",
           "subject": "Nabídka knih", "text": "Dobrý den,\nposílám nabídku.", "confirmed": True}
    (root.parent / "komunikace.txt").write_text("mode = read\nsources = gmail:firma\n", encoding="utf-8")
    ask("new-mail", "bbbbbb01", new)
    messages.new_mail(root, "bbbbbb01")
    check(result("new-mail", "bbbbbb01")["status"] == "error" and not posted, "nový mail v režimu read nesmí odejít")
    (root.parent / "komunikace.txt").write_text("mode = send\nsources = gmail:firma, slack\n", encoding="utf-8")
    ask("new-mail", "bbbbbb02", dict(new, confirmed=None))
    messages.new_mail(root, "bbbbbb02")
    check(result("new-mail", "bbbbbb02")["text"] == "not confirmed" and not posted, "nový mail bez potvrzení nesmí odejít")
    for n, bad in enumerate([{"to": "jana"}, {"to": ""}, {"to": "a@b.cz\r\nBcc: x@y.cz"}, {"cc": "eva@"}, {"source": "gmail:osobni"},
                             {"source": "slack"}, {"subject": " "}, {"text": ""}, {"to": ",".join("a%d@x.cz" % i for i in range(21))}]):
        ident = "bbbbbc%02d" % n
        ask("new-mail", ident, dict(new, **bad))
        messages.new_mail(root, ident)
        check(result("new-mail", ident)["status"] == "error" and not posted, "špatný nový mail prošel: " + repr(bad))
    ask("new-mail", "bbbbbb03", new)
    messages.new_mail(root, "bbbbbb03")
    check(result("new-mail", "bbbbbb03")["status"] == "ok" and len(posted) == 1, "potvrzený nový mail neodešel: " + repr(posted))
    url, body = posted[0]
    raw = __import__("base64").urlsafe_b64decode(body["raw"]).decode()
    check(url.endswith("/messages/send") and "threadId" not in body, "nový mail má být nové vlákno: " + repr(body.keys()))
    check("In-Reply-To" not in raw and "References" not in raw, "nový mail nesmí mít hlavičky odpovědi: " + raw)
    check("jana@example.com" in raw and "petr@example.com" in raw and "Cc: eva@example.com" in raw, "adresáti: " + raw)
    import email.policy
    parsed = __import__("email").message_from_bytes(raw.encode("utf-8"), policy=email.policy.default)
    check(parsed["Subject"] == "Nabídka knih" and parsed["To"] == "Jana Nová <jana@example.com>, petr@example.com"
          and "posílám nabídku" in parsed.get_content(), "předmět / adresáti / text: " + raw)
    logged = (root.parent / "komunikace-log.tsv").read_text(encoding="utf-8")
    check("new-mail\tgmail:firma\t\t27" in logged and "new-mail-error" in logged, "záznam nového mailu: " + logged)
    check(not any(w in logged for w in ("jana", "petr", "eva", "example", "Nabídka", "nabídku", "Jana")),
          "záznam obsahuje adresu, předmět nebo text: " + logged)

print("MESSAGES-OK")
