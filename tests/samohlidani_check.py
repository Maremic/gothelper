"""Kontrola samohlídání (connector/samohlidani.py) bez Abyssy a bez Windows: události a paměť jsou podstrčené.
Spuštění: python3 tests/samohlidani_check.py  → SAMOHLIDANI-OK. Nic mimo dočasnou složku nemění.
S volbou --windows navíc opravdu přečte události tohoto počítače (jen čtení)."""
import importlib.util
import json
import os
import sys
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("samohlidani_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root = tmp / "Gothelper" / "bridge"
    root.mkdir(parents=True)
    os.environ.update(HOME=str(tmp / "home"), GOTHELPER_BRIDGE_DIR=str(root))
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    c = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(c)
    s = c.samohlidani_module()
    real_events = s.windows_events

    calm = {"volno": 6000, "celkem": 16000, "swap": 1, "boot": "a"}
    now_memory, events, broken, kernel = dict(calm), [], [], [0]
    asked = []

    def fake_events(since):
        if broken:
            raise RuntimeError("nejde to")
        out, events[:] = list(events), []
        return out, "2026-12-26T02:00:00.0Z"

    s.windows_events, s.memory = fake_events, lambda: dict(now_memory)
    s.refusals = lambda after: (kernel.pop() if kernel else 0, after)
    c.takeover_card = lambda root, question, minutes, options, label: asked.append(question) or answer
    c.status = lambda root: {"online": True}
    answer = s.WRITE
    config = root.parent / "samohlidani.txt"
    opened = lambda: [(text, ident) for done, _, text, ident in c.quests(root) if not done]
    records = lambda: [json.loads(line) for line in (s.folder() / "zaznam.jsonl").read_text(encoding="utf-8").splitlines()]
    hang, crash = ("ukoncena", "2026-12-26 03:21:01", ""), ("pad", "2026-12-26 03:30:05", "KERNELBASE.dll e0434352")

    # 1. klid: nic nezapíše, založí nastavení a naplánuje příští kontrolu
    check(s.due() and c.self_watch(root) == [] and not opened(), "klid nemá nic najít")
    check(config.exists() and not s.due() and s.due(time.time() + 601), "plán příští kontroly podle kontrola_min")
    events.append(hang)
    check(c.self_watch(root) == [] and events, "před termínem se nekontroluje")

    # 2. zamrznutí: quest s časem a s tím, co se dělo chvíli předtím; starší řádky záznamu ne
    (root.parent / "navazovani.log").write_text("2026-12-26 02:00:00\tstare\tx\n2026-12-26 03:20:06\tnova-session\t5bcfe714\n", encoding="utf-8")
    check(len(c.self_watch(root, True)) == 1, "zamrznutí se má najít")
    first = opened()
    check(len(first) == 1 and "zamrzla 26. 12. 2026 3:21" in first[0][0] and "navazovani 03:20 nova-session" in first[0][0], str(first))

    # 3. opakování: tentýž quest, jen vyšší počet
    events += [("prechodne", "2026-12-27 10:00:00", ""), ("ukoncena", "2026-12-27 11:00:00", "")]
    c.self_watch(root, True)
    check(len(opened()) == 1 and opened()[0][1] == first[0][1] and "3× od 26. 12. 2026 3:21, naposledy 27. 12. 2026 11:00" in opened()[0][0], str(opened()))

    # 4. po odškrtnutí nový nález založí nový quest a počítá od jedné
    c.quest_done(root, "quest:" + str(first[0][1]))
    events.append(("ukoncena", "2026-12-28 09:00:00", ""))
    c.self_watch(root, True)
    check(len(opened()) == 1 and opened()[0][1] != first[0][1] and "×" not in opened()[0][0], "nový quest po odškrtnutí: " + str(opened()))

    # 5. jeden pád = dvě události Windows (výjimka a pád) → jeden nález s názvem výjimky; jiný druh má vlastní quest
    events += [crash, ("vyjimka", "2026-12-26 03:30:04", "Aplikace: Abyssa.exe Informace: System.InvalidOperationException v Abyssa.Main()")]
    found = c.self_watch(root, True)
    check(len(found) == 1 and found[0]["popis"] == "System.InvalidOperationException" and len(opened()) == 2, str(found))

    # 6. paměť: hlásí se začátek nedostatku, ne každá kontrola; po zotavení znovu; odmítnutí jádra vždy
    now_memory.update(volno=300, swap=100)
    check([f["druh"] for f in c.self_watch(root, True)] == ["pamet"] and not c.self_watch(root, True), "nedostatek paměti jen jednou")
    now_memory.update(calm)
    check(not c.self_watch(root, True), "zotavení není nález")
    kernel.append(2)
    check("jádro 2× odmítlo paměť" in c.self_watch(root, True)[0]["popis"], "odmítnutí jádra")
    check(sum(text.startswith(s.KINDS["pamet"]) for text, _ in opened()) == 1, "paměť má jeden quest")
    check(all(len(text) <= 300 for text, _ in opened()), "délka questu")

    # 7. nečitelné události: záznam jednou, konec kontroly se neposune, doctor varuje od třetího selhání
    broken.append(1)
    for _ in range(3):
        c.self_watch(root, True)
    check(sum(r["druh"] == "chyba" for r in records()) == 1 and s.health(root)[0] is False, "trvající chyba čtení")
    check(s.load()["do"].startswith("2026-12-26T02"), "konec kontroly se při chybě nesmí ztratit")
    broken.clear()
    c.self_watch(root, True)
    check(s.health(root)[0] is True, "po nápravě je doctor v pořádku")

    # 8. navrhnout: bez souhlasu jen záznam, se souhlasem quest
    config.write_text("rezim = navrhnout\nkontrola_min = 5\n", encoding="utf-8")
    before, answer = opened(), s.SKIP
    events.append(("ukoncena", "2026-12-29 09:00:00", ""))
    c.self_watch(root, True)
    check(len(asked) == 1 and opened() == before, "odmítnutá karta nesmí psát quest")
    answer = s.WRITE
    events.append(("ukoncena", "2026-12-30 09:00:00", ""))
    c.self_watch(root, True)
    check(len(asked) == 2 and any("30. 12. 2026 9:00" in text for text, _ in opened()), "povolená karta zapíše quest")

    # 9. vypnuto a překlep v režimu: nekontroluje se ani ručně, staré události se po zapnutí nehlásí
    for mode in ("vypnuto", "provest"):
        config.write_text("rezim = " + mode + "\n", encoding="utf-8")
        events[:] = [hang]
        check(c.self_watch(root, True) == [] and events and "do" not in s.load(), "režim " + mode)

    # 10. předávka bez nástupce
    config.write_text("rezim = provadet\n", encoding="utf-8")
    events[:] = []
    history = root.parent / "navazovani.log"
    old, chain = "a1b2c3d4" + "0" * 24, tmp / "home" / ".gothelper" / "retezy" / "20261226-0314-zkouska-a1b2c3"
    chain.mkdir(parents=True)
    (chain / "dily.tsv").write_text("1\ta1b2c3d4\t2026-12-26 03:14\tZkouška\n", encoding="utf-8")
    session, wish = root / ("session-" + old + ".txt"), root / ("continue-" + old + ".txt")

    def handed(minutes, kind="nova-session", mode="provadet", state="idle", prompt=60):
        """Předávka napsaná před `minutes` minutami, poslední zpráva uživatele `prompt` minut před ní."""
        at = time.time() - minutes * 60
        history.write_text("\t".join([time.strftime("%Y-%m-%d %H:%M:%S", time.localtime(at)), kind, old[:8], mode,
                                      str(chain / "predavka-1.md")]) + "\n", encoding="utf-8")
        session.write_text("\n".join([state, "think", "x", "zadání", str(int(at - prompt * 60)), "/x", "id", "", "", "Zkouška předání"]),
                           encoding="utf-8")
        (root / ("handoff-" + old + ".txt")).write_text("ready\n" + str(chain / "predavka-1.md"), encoding="utf-8")
        wish.unlink(missing_ok=True)
        found = [f for f in c.self_watch(root, True) if f["druh"] == "predavka"]
        return len(found), wish.exists()

    check(handed(2) == (0, False), "čerstvá předávka: ještě čekat")
    check(handed(8, state="working") == (0, False), "session ještě pracuje")
    check(handed(8, mode="navrhnout") == (0, False), "nabídnuté navázání není slib")
    check(handed(8, prompt=-3) == (0, False), "uživatel v session pokračuje sám")
    check(handed(8) == (0, True), "poprvé otevřít znovu, bez nálezu")
    check(not [f for f in c.self_watch(root, True) if f["druh"] == "predavka"], "otevření čeká na Abyssu")
    wish.unlink()   # Abyssa si ho vzala, ale nástupce nikde
    found = [f for f in c.self_watch(root, True) if f["druh"] == "predavka"]
    check(len(found) == 1 and "Zkouška předání" in found[0]["popis"] and not wish.exists(), "podruhé už jen nález: " + str(found))
    check(not [f for f in c.self_watch(root, True) if f["druh"] == "predavka"], "stejná předávka se hlásí jednou")
    check(handed(40, "predat-hotovo", "session") == (1, False), "stará předávka se neotvírá, jen hlásí")
    c.status = lambda root: {"online": False}
    check(handed(9) == (0, False), "Abyssa neběží: nic nezapisovat, najde si to po startu")
    c.status = lambda root: {"online": True}
    c.SUCCESSORS.mkdir(parents=True, exist_ok=True)
    claim = c.SUCCESSORS / (old + ".txt")
    claim.write_text("1 - " + str(time.time()), encoding="utf-8")
    check(handed(40) == (0, False), "nástupce se otevřel (nastupci)")
    claim.unlink()
    (chain / "dily.tsv").write_text("1\ta1b2c3d4\t-\tZkouška\n2\tffff0000\t-\t\ta1b2c3d4\n", encoding="utf-8")
    check(handed(41) == (0, False), "nástupce je v řetězu")
    (chain / "dily.tsv").write_text("1\ta1b2c3d4\t-\tZkouška\n", encoding="utf-8")
    session.unlink()
    config.write_text("rezim = navrhnout\n", encoding="utf-8")
    answer = s.SKIP
    check(handed(10) == (1, False), "navrhnout: neotvírat, jen navrhnout quest")
    config.write_text("rezim = provadet\n", encoding="utf-8")
    history.unlink()

    # 11. konektor: polknutá i nepolknutá chyba a nestíhaný limit nechají řádek bez textu chyby
    errors = lambda: [f for f in c.self_watch(root, True) if f["druh"] == "konektor"]
    for _ in range(2):
        with s.watched("hook Stop", (ValueError,)):
            int("tajny obsah")
    check(not errors(), "dvě chyby ještě nejsou opakování")
    try:
        with s.watched("hook Stop", (ValueError,)):
            raise TypeError("tajny obsah")
        check(False, "neznámá chyba musí projít ven")
    except TypeError:
        pass
    found = errors()
    check(len(found) == 1 and "hook Stop spadl 3× za 24 h" in found[0]["popis"], str(found))
    check("tajny" not in (s.folder() / "konektor.jsonl").read_text(encoding="utf-8"), "text chyby do záznamu nepatří")
    check(not errors(), "stejná potíž nejvýš jednou za den")
    # odpojený disk Windows: všechny hooky dohromady jako jeden nález „disk“, ne jako vada konektoru; podruhé se nehlásí
    outages = lambda: [f for f in c.self_watch(root, True) if f["druh"] in ("disk", "konektor")]
    for event in ("Stop", "PreToolUse", "PostToolUse"):
        with s.watched("hook " + event, (OSError,)):
            raise OSError(5, "Input/output error")
    found = outages()
    check(len(found) == 1 and found[0]["druh"] == "disk" and "selhalo 3 hooků" in found[0]["popis"], str(found))
    check(not outages(), "stejný výpadek disku se hlásí jen jednou")
    s.SLOW_SECONDS = 0
    for _ in range(3):
        with s.watched("hook Stop", ()):
            time.sleep(0.4)
    found = errors()
    check(len(found) == 1 and "nestihl limit 3×" in found[0]["popis"], str(found))
    s.SLOW_SECONDS = 60
    with s.watched("hook Stop", ()):
        pass
    check(not errors(), "hook, který stihl limit, se nezapisuje")
    with c.hook_watch("Stop", ValueError):
        raise ValueError   # z pracovní kopie se jen polkne
    check(all(len(text) <= 300 for text, _ in opened()), "délka questu")

    # 12. z pracovní kopie repa ani z testů se nic na pozadí nespouští
    popen = c.subprocess.Popen
    c.subprocess.Popen = lambda *a, **k: check(False, "test nesmí spustit kontrolu na pozadí")
    c.self_watch_spawn()
    c.subprocess.Popen = popen

    # 13. nedopsané dočasné soubory v mostě: staré pryč, čerstvé a cizí zůstanou (quest:213)
    old, fresh, foreign = root / ("limits.txt." + "a" * 32 + ".tmp"), root / ("limits.txt." + "b" * 32 + ".tmp"), root / "neco.tmp"
    for path in (old, fresh, foreign):
        path.write_text("", encoding="utf-8")
    for path in (old, foreign):
        os.utime(path, (time.time() - 7200,) * 2)
    check(c.sweep_temp(root) == 1 and not old.exists() and fresh.exists() and foreign.exists(), "úklid dočasných souborů")

    if "--windows" in sys.argv:
        rows, end = real_events("2026-12-20T00:00:00.0Z")
        check(end.endswith("Z") and real_events("")[0] == [] and real_events(end)[0] == [], "čtení skutečných událostí")
        print(*rows, sep="\n")
print("SAMOHLIDANI-OK")
