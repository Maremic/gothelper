"""Převzetí sessions na jiný účet po limitu (connector/connect.py limit_takeover, quest:212), bez Abyssy a bez Clauda.
Spuštění: python3 tests/prevzeti_check.py  → PREVZETI-OK. Běží v dočasné složce (vlastní HOME a most).

Proč (rozhodnutí 21. 12. 2026): když účet narazí na limit, Abyssa nabídne přepnout na druhý účet s rezervou a převzít zaseknuté
session – krátké celé, dlouhé z předávky (i s krátkou odpovědí „ano“ těsně před limitem)."""
import hashlib
import importlib.util
import json
import os
import subprocess
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("prevzeti_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    home, root = tmp / "home", tmp / "Gothelper" / "most"
    root.mkdir(parents=True)
    os.environ.update(HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    os.environ.pop("CLAUDE_CONFIG_DIR", None)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)
    main, firma = home / ".claude", home / ".claude-firma"
    for folder in (main, firma):
        (folder / "sessions").mkdir(parents=True)
        (folder / "projects" / "p").mkdir(parents=True)
        (folder / ".claude.json").write_text(json.dumps({"oauthAccount": {"emailAddress": folder.name + "@example.org"}}))
    (firma / connect.ACCOUNT_MARK).write_text("firma\n")
    now = time.time()
    RESET = now + 3600
    process = subprocess.Popen(["sleep", "60"])
    asked = []

    def answer(choice):
        def ask(root_, question, minutes):
            asked.append(question)
            return choice
        return ask

    def key_of(ident):
        return hashlib.sha256(ident.encode()).hexdigest()[:32]

    def session(ident, rows, context=None, account=main):
        (account / "sessions" / (ident + ".json")).write_text(json.dumps(
            {"pid": process.pid, "sessionId": ident, "name": "s-" + ident[:4], "status": "idle"}))
        path = account / "projects" / "p" / (ident + ".jsonl")
        path.write_text("".join(json.dumps(r) + "\n" for r in rows))
        key = key_of(ident)
        lines = ["idle", "", "p", "", "", str(tmp), ident, "Ubuntu", str(path), "Titul " + ident[:4], "", str(account), ""]
        (root / ("session-" + key + ".txt")).write_text("\n".join(lines))
        if context is not None:
            (root / ("context-" + key + ".txt")).write_text(str(context))
        return key

    limit = {"type": "assistant", "error": "rate_limit", "quotaLimits": {"resetsAt": RESET},
             "message": {"content": [{"type": "text", "text": "You've hit your limit"}]}}
    asked_q = {"type": "assistant", "message": {"content": [{"type": "text", "text": "Mám sloučit PR #7 do main? " * 3}]}}
    yes = {"type": "user", "message": {"content": "ano"}}

    def usage(folder, five, week):
        (root / ("limits-" + connect.account_slug(folder) + ".txt")).write_text(
            "\n".join([str(five), str(int(RESET)), str(week), str(int(RESET + 86400)), str(folder)]) + "\n")

    try:
        short = session("aaaa1111-0000", [{"type": "user", "message": {"content": "Oprav hlídač chyb na produkci"}}, limit], 10)
        long_ = session("bbbb2222-0000", [{"type": "user", "message": {"content": "Připrav PR s opravou vratek"}}, asked_q, yes, limit], 55)
        usage(main, 100, 40)
        usage(firma, 20, 30)

        # 1. Vypnuto: nic. Druhý účet bez rezervy: nic se nepřepíná, jen záznam.
        (root.parent / "prevzeti.txt").write_text("rezim = vypnuto\n", encoding="utf-8")
        check(connect.limit_takeover(root, ask=answer(connect.TAKEOVER_ALL)) == [], "vypnuto, a přesto něco dělá")
        (root.parent / "prevzeti.txt").write_text("rezim = navrhnout\n", encoding="utf-8")
        usage(firma, 95, 30)
        check([r[0] for r in connect.limit_takeover(root, ask=answer(connect.TAKEOVER_ALL))] == ["bez-rezervy"], "účet bez rezervy použit")
        check(not (root / "ucet.txt").exists(), "přepnuto na účet bez rezervy")
        (root.parent / "prevzeti.log").unlink()

        # 2. Počkat na obnovu: nic se nepřepne a podruhé se tatáž nabídka neukáže.
        usage(firma, 20, 30)
        check([r[0] for r in connect.limit_takeover(root, ask=answer(connect.TAKEOVER_WAIT))] == ["ceka"], "Počkat nevyšlo")
        check("firma@example.org" in asked[-1] or ".claude-firma" in asked[-1], "karta nejmenuje cílový účet: " + asked[-1])
        check(not (root / "ucet.txt").exists(), "Počkat, a přesto přepnuto")
        count = len(asked)
        check(connect.limit_takeover(root, ask=answer(connect.TAKEOVER_ALL)) == [] and len(asked) == count, "nabídka se opakovala")
        (root.parent / "prevzeti.log").unlink()

        # 3. Převzít všechny: přepne nová okna, krátkou převezme celou, dlouhou z předávky s odpovědí „ano“ a otázkou.
        rows = connect.limit_takeover(root, ask=answer(connect.TAKEOVER_ALL))
        check(rows and rows[0][0] == "prepnuto", "nepřepnuto: " + str(rows))
        check(Path((root / "ucet.txt").read_text()) == firma, "ucet.txt neukazuje na druhý účet")
        check((root / ("prevzeti-" + short + ".txt")).read_text() == "prevzit", "krátká session se nepřebírá celá")
        check((root / ("prevzeti-" + long_ + ".txt")).read_text() == "navazat", "dlouhá session nejde přes předávku")
        marker = (root / ("handoff-" + long_ + ".txt")).read_text().split("\n")
        check(marker[0] == "ready", "předávka není připravená")
        text = Path(marker[1]).read_text(encoding="utf-8")
        check("ano" in text and "neodpověděla" in text, "v předávce chybí poslední odpověď „ano“: " + text)
        check("sloučit PR #7" in text, "v předávce chybí, kde session skončila")
        check(connect.limit_taken(root, short) and connect.limit_taken(root, long_), "záznam převzetí chybí")

        # 4. Další session narazí na limit po kartě: při „Převzít všechny“ se převezme bez další karty, jednou.
        later = session("cccc3333-0000", [{"type": "user", "message": {"content": "Napiš testy k převzetí"}}, limit], 5)
        count = len(asked)
        rows = connect.limit_takeover(root, ask=answer(connect.TAKEOVER_WAIT))
        check(len(asked) == count and [r[2] for r in rows if r[0] == "prevzata"] == ["prevzit"], "pozdější session nepřevzata: " + str(rows))
        check((root / ("prevzeti-" + later + ".txt")).exists(), "pozdější session bez požadavku pro Abyssu")
        check(len([r for r in rows if r[0] == "prevzata"]) == 1, "už předané session se předávaly znovu: " + str(rows))

        # 5. Převzatou (značka handed-) už nenabízet; Zavírání ji smí zavřít samo.
        for key in (short, long_, later):
            (root / ("handed-" + key + ".txt")).write_text("handed")
        check(connect.stuck_on_limit(root, now) == {}, "převzatá session pořád hlášena jako zaseknutá")

        # 6. Hook: StopFailure rate_limit spustí kontrolu, zpráva převzetí je strojová (nesmaže otázku ani značku).
        check(connect.machine_prompt({"prompt": connect.TAKEOVER_PREFIX + "pokračuj"}), "zpráva převzetí workera není strojová")
        check("takeover_spawn()" in (here / "connector" / "connect.py").read_text(encoding="utf-8"), "hook převzetí nespouští")
    finally:
        process.kill()
print("PREVZETI-OK")
