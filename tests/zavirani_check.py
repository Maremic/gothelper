"""Kontrola pravidel zavírání session (connector/connect.py: close_settings, close_verdict, close_candidates), bez Abyssy
a bez sítě (gh se nevolá: kontrolovat_pr = ne). Spuštění: python3 tests/zavirani_check.py  → ZAVIRANI-OK.

Proč (rozhodnutí 10. 12. 2026): Abyssa má sama zavírat session, které už nejsou potřeba – ale nikdy ne tu, která pracuje,
čeká na uživatelovo rozhodnutí nebo nemá zapsaný stav."""
import contextlib
import importlib.util
import io
import os
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("zavirani_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt"
    for folder in (root, home, work):
        folder.mkdir(parents=True)
    os.environ["HOME"] = str(home)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)
    settings = connect.close_settings(root)
    check((root.parent / "zavirani.txt").exists(), "výchozí zavirani.txt nevznikl")
    check(settings["rezim"] == "navrhnout", "výchozí režim není navrhnout: " + settings["rezim"])
    (root.parent / "zavirani.txt").write_text(connect.CLOSE_DEFAULT.replace("kontrolovat_pr = ano", "kontrolovat_pr = ne"), encoding="utf-8")
    settings = connect.close_settings(root)
    check(settings["kontrolovat_pr"] == "ne", "nastavení se nenačetlo")

    def session(key, state="idle", brief=None, unsaved=None, handed=False, chain=None):
        lines = [state, "", "projekt", "zadání", str(int(time.time())), str(work), "id-" + key, "Ubuntu", "", "Název " + key, str(work) + "|vetev", ""]
        (root / ("session-" + key + ".txt")).write_text("\n".join(lines), encoding="utf-8")
        if brief:
            (root / ("brief-" + key + ".txt")).write_text(brief, encoding="utf-8")
        if unsaved:
            (root / ("unsaved-" + key + ".txt")).write_text(str(len(unsaved)) + "\n" + "\n".join(unsaved), encoding="utf-8")
        if handed:
            (root / ("handed-" + key + ".txt")).write_text("handed", encoding="utf-8")
        if chain:
            ident, part = chain
            folder = connect.CHAINS / ident
            folder.mkdir(parents=True, exist_ok=True)
            (folder / "kontext.md").write_text("# kontext", encoding="utf-8")
            (root / ("retez-" + key + ".txt")).write_text(ident + "\n" + str(part) + "\n" + str(folder), encoding="utf-8")
            with open(folder / "dily.tsv", "a", encoding="utf-8") as rows:
                rows.write(str(part) + "\t" + key[:8] + "\t2026-12-10 10:00\t\n")
        return connect.close_verdict(root, key, settings)

    def verdict(expected, result, what):
        check(result[0] == expected, what + ": čekal jsem " + expected + ", je " + repr(result))

    verdict("nechat", session("a1", state="working"), "pracující")
    verdict("nechat", session("a2", state="waiting"), "čeká na povolení")
    verdict("zavrit", session("a3", brief="done\n\nHotovo."), "hotovo")
    verdict("nechat", session("a4", brief="done\n\n", unsaved=["push: origin vetev"]), "hotovo bez zápisu stavu")
    verdict("nechat", session("a5", brief="agents\n\n"), "čeká na agenty")
    verdict("nechat", session("a6", brief="continue\n\n"), "pokračuje sama")
    verdict("nechat", session("a7", brief="question\nSouhlasíš s pushem?\n"), "čeká na tebe")
    verdict("nechat", session("a8", brief="repeat:1765360000|ai\nSouhlasíš s pushem?\n"), "opakovaná prosba")
    verdict("nejiste", session("a9", brief="continue-new\n\n"), "navazuje, ale nová session nevznikla")

    def successor(ident, part, key, when=0):
        """Nástupce se ozval: jeho řádek v dily.tsv (when = posun času v sekundách)."""
        with open(connect.CHAINS / ident / "dily.tsv", "a", encoding="utf-8") as rows:
            rows.write(str(part) + "\t" + key + "\t" + time.strftime("%Y-%m-%d %H:%M", time.localtime(time.time() + when)) + "\t\n")

    # Předávka napsaná, ale nástupce se neotevřel (nikdo neklikl Navázat / Claude se nespustil) → nikdy nezavírat.
    session("b1", brief="continue-new\n\n", chain=("retez-n", 1))
    (connect.CHAINS / "retez-n" / "predavka-1.md").write_text("předávka", encoding="utf-8")
    verdict("nejiste", connect.close_verdict(root, "b1", settings), "předávka bez nové session")
    (root / "handed-b1.txt").write_text("handed", encoding="utf-8")
    verdict("nejiste", connect.close_verdict(root, "b1", settings), "nová session se spouštěla, ale neozvala")
    successor("retez-n", 2, "stary", -3600)
    verdict("nejiste", connect.close_verdict(root, "b1", settings), "ozval se jen nástupce dřívějšího předání")
    successor("retez-n", 2, "novy")
    verdict("zavrit", connect.close_verdict(root, "b1", settings), "navázala v nové session")
    (root / "child-b1-1.txt").write_text("working", encoding="utf-8")
    verdict("nechat", connect.close_verdict(root, "b1", settings), "běží pomocník")
    (root / "child-b1-1.txt").unlink()
    workers = root / "workers-b1.txt"
    workers.write_text("\t".join(["w-x", "bg1", "", "/tmp/x", "0", "", "běží", "", ""]) + "\n", encoding="utf-8")
    verdict("nejiste", connect.close_verdict(root, "b1", settings), "nedokončený worker")
    workers.write_text("\t".join(["w-x", "bg1", "", "/tmp/x", "0", "", "hotovo", "", ""]) + "\n", encoding="utf-8")
    verdict("zavrit", connect.close_verdict(root, "b1", settings), "dokončený worker")
    # Nezapsaný krok: předávka novější než on ho obsahuje (zavřít), krok udělaný až po předávce ne (nechat).
    handover, pending = connect.CHAINS / "retez-n" / "predavka-1.md", root / "unsaved-b1.txt"
    pending.write_text("1\ncommit: abc", encoding="utf-8")
    now = time.time()
    os.utime(pending, (now - 60, now - 60))
    os.utime(handover, (now, now))
    verdict("zavrit", connect.close_verdict(root, "b1", settings), "předávka novější než nezapsaný krok")
    os.utime(pending, (now + 60, now + 60))
    verdict("nechat", connect.close_verdict(root, "b1", settings), "krok až po předávce")
    os.utime(pending, (now - 60, now - 60))
    (root / "handed-b1.txt").rename(root / "handed-b1.bak")
    (root / "brief-b1.txt").write_text("done\n\n", encoding="utf-8")
    verdict("nechat", connect.close_verdict(root, "b1", settings), "předávka bez předání nestačí")
    (root / "handed-b1.bak").rename(root / "handed-b1.txt")
    (root / "brief-b1.txt").write_text("continue-new\n\n", encoding="utf-8")
    pending.unlink()
    # Po předání jsi do ní napsal (značka handed- zmizela) a ona znovu ohlásila navázání: nástupce dál platí.
    (root / "handed-b1.txt").rename(root / "handed-b1.bak")
    verdict("zavrit", connect.close_verdict(root, "b1", settings), "navázaná, do které jsi ještě napsal")
    (root / "handed-b1.bak").rename(root / "handed-b1.txt")

    def alone(key):
        """Poslední sloupec výpisu: smí ji Abyssa zavřít sama?"""
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            connect.close_candidates(root)
        return next(row for row in out.getvalue().splitlines() if row.startswith(key + "\t")).split("\t")[7]

    # Hotová, u které jsi klikl na Předat: zavře se sama. Napíšeš-li do ní potom, už jen návrh.
    session("c1", brief="done\n\n", handed=True, chain=("retez-q", 1))
    check(alone("c1") == "ne", "hotová bez nástupce se zavře sama")
    successor("retez-q", 2, "novy-q")
    check(alone("c1") == "ano", "hotová a předaná se sama nezavře")
    (root / "handed-c1.txt").unlink()
    check(alone("c1") == "ne", "hotová, do které jsi po předání psal, se zavře sama")
    # Společný název řetězu a předchůdce pro svitky (windows/Chains.cs); starší záznam se doplní při kontrole.
    connect.join_chain(root, "c2" * 16, "retez-n", 7, after="novy")
    folder = connect.CHAINS / "retez-s"
    folder.mkdir(parents=True)
    (folder / "dily.tsv").write_text("1\tprvni\t2026-12-26 03:34\tAgenti v Abysse, díl 2\n", encoding="utf-8")
    connect.join_chain(root, "c3" * 16, "retez-s", 2, after="prvni")
    lines = (root / ("retez-" + "c3" * 16 + ".txt")).read_text(encoding="utf-8").split("\n")
    check(lines[1] == "2" and lines[3:] == ["prvni", "Agenti v Abysse"], "řádky pro svitky: " + repr(lines))
    session("c4", brief="done\n\n", chain=("retez-s", 3))
    alone("c4")
    check((root / "retez-c4.txt").read_text(encoding="utf-8").split("\n")[4] == "Agenti v Abysse", "starší záznam řetězu se nedoplnil")
    check(connect.chain_of(root, "c4")[:2] == ("retez-s", 3), "doplněný záznam řetězu nejde přečíst")
    # Převzít na jiném účtu: nástupce je týž díl pod jiným klíčem.
    session("b8", brief="continue-new\n\n", handed=True, chain=("retez-p", 3))
    verdict("nejiste", connect.close_verdict(root, "b8", settings), "vlastní řádek není nástupce")
    successor("retez-p", 3, "prevzata")
    verdict("zavrit", connect.close_verdict(root, "b8", settings), "převzatá na jiném účtu")
    # Bez řetězu nejde nástupce ověřit: nabídnout ano, samo ne (kontrola posledního sloupce níž).
    verdict("zavrit", session("b9", brief="continue-new\n\n", handed=True), "navázala bez řetězu")
    # Dvě kopie téhož dílu: díl 1 čeká na otázku, řetěz už má díl 2 → stará kopie jde zavřít.
    session("b2", brief="done\n\n", chain=("retez-x", 2))
    verdict("zavrit", session("b3", brief="question\nMám pokračovat?\n", chain=("retez-x", 1)), "starší díl řetězu")
    verdict("zavrit", session("b4", brief="question\nMám pokračovat?\n", handed=True), "otázku převzala nová session")
    verdict("nejiste", session("b5", brief="question\nPodívej se do ~/.gothelper/retezy/retez-y/vystup.md\n", chain=("retez-y", 1)),
            "výstup jen ve složce řetězu")
    verdict("nejiste", session("b6"), "bez řádku Stav")
    (connect.CHAINS / "retez-z").mkdir(parents=True)
    session("b7", brief="done\n\n", chain=("retez-z", 1))
    (connect.CHAINS / "retez-z" / "kontext.md").unlink()
    verdict("nechat", connect.close_verdict(root, "b7", settings), "řetěz bez kontext.md")

    # Čekající na tebe (quest:244): po cekajici_h hodinách ji Abyssa uspí. Vyzkoušet každou podmínku zvlášť.
    sid, waiting_key = "77777777-7777-7777-7777-777777777777", "e1" * 16
    transcript = tmp / "prepis.jsonl"
    transcript.write_text("{}\n", encoding="utf-8")
    does = dict(settings, rezim="provadet", cekajici_h="12")

    def waiting(expected, what, hours=13, how=does, brief="question\nSmím nasadit?\n", sid=sid, pane="%3", path=str(transcript)):
        target = root / ("session-" + waiting_key + ".txt")
        target.write_text("\n".join(["idle", "", "projekt", "zadání", "0", str(work), sid, "Ubuntu", path, "Čeká", "", "", pane]), encoding="utf-8")
        os.utime(target, (time.time() - hours * 3600,) * 2)
        (root / ("brief-" + waiting_key + ".txt")).write_text(brief, encoding="utf-8")
        result = connect.close_verdict(root, waiting_key, how)
        verdict(expected, result, what)
        check(result[1].startswith(connect.SLEEP_REASON) == (expected == "zavrit"), what + ": důvod " + result[1])

    waiting("zavrit", "čeká 13 h")
    waiting("zavrit", "opakovaná prosba 13 h", brief="repeat:1765360000|ai\nSmím nasadit?\n")
    waiting("nechat", "čeká 11 h", hours=11)
    waiting("nechat", "0 = nikdy", hours=500, how=dict(does, cekajici_h="0"))
    waiting("nechat", "rozbité číslo", how=dict(does, cekajici_h="nevím"))
    waiting("nechat", "režim navrhnout", how=dict(does, rezim="navrhnout"))
    waiting("nechat", "bez panelu vestavěného terminálu", pane="")
    waiting("nechat", "bez id", sid="")
    waiting("nechat", "bez přepisu", path=str(tmp / "chybi.jsonl"))
    waiting("nechat", "stojí na limitu", brief="question\n" + connect.FAILURE_TEXT["rate_limit"] + "\n")
    extra = root / ("ask-ask" + waiting_key + "-12345678.txt")
    extra.write_text("otevřená karta", encoding="utf-8")
    waiting("nechat", "otevřená karta")
    extra.unlink()
    extra = root / ("unsaved-" + waiting_key + ".txt")
    extra.write_text("1\ncommit: abc", encoding="utf-8")
    waiting("nechat", "nezapsaný stav")
    extra.unlink()
    extra = root / ("workers-" + waiting_key + ".txt")
    extra.write_text("\t".join(["w-x", "bg1", "", "/tmp/x", "0", "", "běží", "", ""]) + "\n", encoding="utf-8")
    verdict("nejiste", connect.close_verdict(root, waiting_key, does), "čekající s workerem")
    extra.unlink()
    extra = root / ("retez-" + waiting_key + ".txt")
    extra.write_text("retez-u\n1\n" + str(connect.CHAINS / "retez-u"), encoding="utf-8")
    (connect.CHAINS / "retez-u").mkdir(parents=True)
    (connect.CHAINS / "retez-u" / "kontext.md").write_text("# kontext", encoding="utf-8")
    waiting("nejiste", "výstup jen ve složce řetězu", brief="question\nPodívej se do ~/.gothelper/retezy/retez-u/x.md\n")
    waiting("zavrit", "v řetězu se zapsaným kontextem")
    extra.unlink()
    mark = root / ("spi-" + waiting_key + ".txt")
    mark.write_text("uspana", encoding="utf-8")
    waiting("nechat", "už uspaná")
    for leftover in root.glob("*" + waiting_key + "*"):
        leftover.unlink()

    out = io.StringIO()
    with contextlib.redirect_stdout(out):
        connect.close_candidates(root)
    rows = out.getvalue().splitlines()
    check(rows[0].startswith("@nastaveni\trezim=navrhnout"), "chybí řádek nastavení: " + rows[0])
    check(any(row.startswith("a3\tzavrit\t0\thotovo\tNázev a3\t") and row.endswith("\tid-a3\tne\tne") for row in rows), "řádek a3: " + "\n".join(rows))
    # Navázaná (poslední odpověď = předání, nová session vznikla) → poslední sloupec ano; Abyssa ji zavře sama (navazane).
    check(any(row.startswith("b1\tzavrit\t") and row.endswith("\tano\tne") for row in rows), "řádek b1 není navázaná: " + "\n".join(rows))
    # Otázka převzatá novou session není „čistě navázaná“: po předání ještě odpovídala → jen návrh.
    check(any(row.startswith("b4\tzavrit\t") and row.endswith("\tne\tne") for row in rows), "řádek b4 je navázaná: " + "\n".join(rows))
    check(any(row.startswith("b9\tzavrit\t") and row.endswith("\tne\tne") for row in rows), "řádek b9 se zavře sám: " + "\n".join(rows))
    check("navazane=provadet" in rows[0] and "navazane_klid_min=2" in rows[0], "chybí nastavení navázaných: " + rows[0])
    # Shrnutí od Haiku nesmí přepsat výslovné „Stav: navazuji v nové session“ (quest:239), otázku jen připíše na druhý řádek.
    import json
    import subprocess
    sources = home / ".gothelper" / "brief-src"
    sources.mkdir(parents=True, exist_ok=True)
    (root.parent / "pult-haiku").write_text("haiku", encoding="utf-8")
    real_run = subprocess.run

    def humanized(key, kind, question, asked="", answer="x", stated=""):
        """Co z karty session udělá odpověď Haiku. answer = odpověď Clauda, stated = otázka, kterou karta měla před shrnutím."""
        given = kind + "\n" + stated + "\npůvodní text"
        (root / ("brief-" + key + ".txt")).write_text(given, encoding="utf-8")
        (sources / (key + ".json")).write_text(json.dumps({"brief": given, "prompt": "", "answer": answer, "asked": asked,
                                                           "asked_at": int(time.time()) if asked else 0}), encoding="utf-8")
        reply = "OTÁZKA: " + question + "\nSHRNUTÍ: Shrnutí od Haiku." + ("\nSTEJNÁ: ano" if asked else "")
        connect.subprocess.run = lambda *args, **kw: subprocess.CompletedProcess(args, 0, reply, "")
        try:
            connect.humanize(root, key)
        finally:
            connect.subprocess.run = real_run
        return (root / ("brief-" + key + ".txt")).read_text(encoding="utf-8").split("\n")

    for question, asked in (("-", ""), ("Souhlasíš s pushem?", ""), ("Souhlasíš s pushem?", "Souhlasíš s pushem?")):
        written = humanized("b1", "continue-new", question, asked)
        check(written == ["continue-new|ai", "" if question == "-" else question, "Shrnutí od Haiku."], "Haiku přepsal předání: " + repr(written))
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            connect.close_candidates(root)
        check(any(row.startswith("b1\tzavrit\t") and row.endswith("\tano\tne") for row in out.getvalue().splitlines()),
              "předaná se shrnutím od Haiku se sama nezavře: " + out.getvalue())
    check(humanized("a9", "continue-new", "Souhlasíš?")[0] == "continue-new|ai", "Haiku přepsal předání bez nástupce")
    verdict("nejiste", connect.close_verdict(root, "a9", settings), "předání bez nástupce i po shrnutí od Haiku")
    check(humanized("a5", "agents", "-")[0] == "agents|ai", "z čekání na agenty udělal Haiku hotovo")
    check(humanized("a6", "continue", "Souhlasíš?")[0] == "question|ai", "otázka od Haiku se ztratila")
    check(humanized("a3", "done", "-")[0] == "done|ai", "hotovo se změnilo")
    # Session, která nic nechce, nesmí svítit jako otázka (quest:335): Haiku místo pomlčky napsal celou větu a karta visela
    # v „Čeká na tebe“ i přes „Stav: hotovo“. Uložená prosba (asked) by se navíc připomínala Claudovi.
    asked_file = connect.ASKED_DIR / "a3.txt"

    def silent(question, kind="done", expected="done|ai", **kw):
        asked_file.unlink(missing_ok=True)
        written = humanized("a3", kind, question, **kw)
        check(written == [expected, "", "Shrnutí od Haiku."] and not asked_file.exists(),
              "z „" + question + "“ (" + kind + ") je otázka: " + repr(written) + ", uloženo: " + str(asked_file.exists()))

    finished = "Opraveno.\n\nStav: hotovo"
    for question in ("Nic, na co bys musel odpovědět.", "Mám to nasadit?", "Potvrď prosím nasazení."):
        silent(question, answer=finished)
    silent("Mám to nasadit?", answer="Fixed.\n\nStatus: done")
    for question in ("Nic, na co bys musel odpovědět.", "Nic", "„Nic.“", "Žádná otázka.", "Nemusíš nic dělat.", "Claude od tebe nic nepotřebuje.", "NIC – vše je hotové"):
        silent(question)
        silent(question, kind="question")   # řečnický otazník na konci odpovědi bez řádku „Stav:“
        silent(question, kind="agents", expected="agents|ai")
        silent(question, kind="continue-new", expected="continue-new|ai")
    # Protipříklady: skutečná prosba zůstane, i když v ní je „nic“.
    for question in ("Nic jsem neposlal, mám to poslat?", "Nic, na co bys musel odpovědět, jen potvrď push.", "Nic nehoří, ale potřebuje souhlas se sloučením.",
                     "Nemáš nic proti sloučení?", "Není potřeba nic?", "Nemusíš nic dělat, jen restartuj Abyssu.", "Máš rozhodnout, co udělat."):
        asked_file.unlink(missing_ok=True)
        written = humanized("a3", "done", question)
        check(written[:2] == ["question|ai", question] and asked_file.exists(), "skutečná otázka se ztratila: " + repr(written))
    # Claude výslovně čeká a Haiku otázku nenašel: platí Claudova, jinak by čekající session vypadala hotově.
    waits = "Větev je připravená.\n\nStav: čekám na tebe – souhlas s pushem"
    for question in ("-", "Nic, na co bys musel odpovědět."):
        for kind in ("question", "repeat:1765360000"):
            written = humanized("a3", kind, question, answer=waits, stated="souhlas s pushem")
            check(written == [kind + "|ai", "souhlas s pushem", "Shrnutí od Haiku."], "výslovné čekání zmizelo: " + repr(written))
    # Starší soubor bez „navazane“: volba se připíše jednou, zbytek zůstane; vypnutá se nepřepíše.
    path = root.parent / "zavirani.txt"
    path.write_text("# moje poznámka\nrezim = navrhnout\nklid_min = 45\n", encoding="utf-8")
    connect.close_settings(root)
    upgraded = path.read_text(encoding="utf-8")
    check(upgraded.startswith("# moje poznámka\nrezim = navrhnout\nklid_min = 45\n") and "navazane = provadet" in upgraded, "volba se nepřipsala: " + upgraded)
    path.write_text(upgraded.replace("navazane = provadet", "navazane = navrhnout"), encoding="utf-8")
    check(connect.close_settings(root)["navazane"] == "navrhnout" and path.read_text(encoding="utf-8").count("navazane =") == 1, "vypnutá volba se přepsala")
    check(connect.close_settings(root)["navazane_klid_s"] == "10" and path.read_text(encoding="utf-8").count("navazane_klid_s =") == 1, "vteřiny se nepřipsaly jednou")
    path.write_text("navazane = provadet\nnavazane_klid_min = 2\n", encoding="utf-8")
    connect.close_settings(root)
    connect.close_settings(root)
    check(path.read_text(encoding="utf-8").count("navazane_klid_s =") == 1, "vteřiny se do staršího souboru nepřipsaly jednou")
    text = path.read_text(encoding="utf-8")
    check(text.count("cekajici_h = 12") == 1 and "navazane_klid_min = 2" in text, "hodiny čekání se do staršího souboru nepřipsaly jednou: " + text)
    path.write_text(text.replace("cekajici_h = 12", "cekajici_h = 0"), encoding="utf-8")
    check(connect.close_settings(root)["cekajici_h"] == "0", "vypnuté uspávání se přepsalo")
    path.write_text("rezim = vypnuto\n", encoding="utf-8")
    out = io.StringIO()
    with contextlib.redirect_stdout(out):
        connect.close_candidates(root)
    check(len(out.getvalue().splitlines()) == 1, "vypnuto má vypsat jen nastavení")
print("ZAVIRANI-OK")
