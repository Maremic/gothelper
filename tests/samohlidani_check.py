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

    # 10. z pracovní kopie repa ani z testů se nic na pozadí nespouští
    popen = c.subprocess.Popen
    c.subprocess.Popen = lambda *a, **k: check(False, "test nesmí spustit kontrolu na pozadí")
    c.self_watch_spawn()
    c.subprocess.Popen = popen

    if "--windows" in sys.argv:
        rows, end = real_events("2026-12-20T00:00:00.0Z")
        check(end.endswith("Z") and real_events("")[0] == [] and real_events(end)[0] == [], "čtení skutečných událostí")
        print(*rows, sep="\n")
print("SAMOHLIDANI-OK")
