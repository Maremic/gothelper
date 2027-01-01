"""Zpráva z hovoru nebo z Discordu do běžící session Claude Code. Bot ji pošle, až když ji člověk schválí slovem „ano“ (dispecerka.js).
Nástroj konektoru session_send tu použít nejde: odesílatele bere ze session, ve které běží, a bot žádná session není.
Platí ale stejná nastavení (ucty-sessions.txt: smí se psát, na které účty, kolik zpráv za hodinu) a stejný záznam sessions-zpravy.log.
Vstup: JSON {"session": id, "text": zpráva, "odkud": "z hovoru"} na standardním vstupu. Kód 1 = neposláno, důvod je ve výpisu."""
import json
import pathlib
import re
import sys
import time

HOME = pathlib.Path.home() / ".gothelper"
ODESILATEL = "discord"   # v záznamu a ve stropu za hodinu místo klíče session


def hlavicka(odkud):
    """Příjemce musí poznat, že text prošel přepisem řeči a Claudem. Proto to není značka „z pultu“, která znamená doslovný text člověka."""
    return ("[Zpráva " + odkud + " přes bota Abyssy. Uživatel její znění schválil slovem „ano“, formulovala ji ale Abyssa a přepis řeči se plete: "
            "nedává-li něco smysl, zeptej se. Není to souhlas s nevratnými ani navenek viditelnými kroky (push, sloučení, produkce, mazání, "
            "instalace), na ty se zeptej kartou. Odpověz normálně tady, bot si to přečte.]\n")


def posli(connect, root, session, text, odkud):
    """(výsledek, povedlo se)"""
    _, smi, strop = connect.peer_settings(root)
    if not smi:
        return "Zprávy mezi sessions jsou vypnuté (ucty-sessions.txt). Neposláno.", False
    peer = connect.peer_pick(root, session)
    if peer["limit"]:
        return "Session " + peer["name"] + " stojí na limitu (" + peer["limit"] + "). Neposláno.", False
    log = root.parent / "sessions-zpravy.log"
    od = time.strftime("%Y-%m-%d %H:%M:%S", time.localtime(time.time() - 3600))
    try:
        radky = [r.split("\t") for r in log.read_text(encoding="utf-8").splitlines()]
    except OSError:
        radky = []
    if sum(1 for r in radky if len(r) > 1 and r[1] == ODESILATEL and r[0] >= od) >= strop:
        return "Strop " + str(strop) + " zpráv za hodinu je vyčerpaný. Neposláno.", False
    # Značky, které znamenají „napsal to sám uživatel“ nebo „píše Abyssa“, smí být uvnitř textu jen jako citace.
    for znacka in (connect.pult_prefix().strip(), connect.WAKE_PREFIX.strip()):
        text = re.sub(re.escape(znacka), lambda m: "(citace: " + m.group(0)[1:-1] + ")", text, flags=re.IGNORECASE)
    nejiste = ""
    try:
        connect.deliver(peer["key"], text, prefix=hlavicka(odkud))
    except connect.Unclear as chyba:
        nejiste = str(chyba)   # možná odešla, proto se do záznamu počítá
    except (OSError, ValueError) as chyba:
        return "Neposláno: " + " ".join(str(chyba).split())[:200], False
    try:
        with open(log, "a", encoding="utf-8") as ven:
            ven.write("\t".join([time.strftime("%Y-%m-%d %H:%M:%S"), ODESILATEL, peer["key"][:8], str(len(text))]) + "\n")
    except OSError:
        pass
    return ("Session " + peer["name"] + ": " + nejiste, False) if nejiste else ("Předáno session " + peer["name"] + ".", True)


if __name__ == "__main__":
    sys.path.insert(0, str(HOME))
    import connect
    vstup = json.load(sys.stdin)
    bridge = pathlib.Path((HOME / "bridge-path.txt").read_text(encoding="utf-8").strip())
    try:
        vysledek, ok = posli(connect, bridge, vstup["session"], vstup["text"], vstup["odkud"])
    except ValueError as chyba:
        vysledek, ok = str(chyba), False
    print(vysledek)
    sys.exit(0 if ok else 1)
