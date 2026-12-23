"""Jeden nástupce na session (connector/connect.py: claim_successor, running_successor, handoff_in_session, similar_quests).
Spuštění: python3 tests/nastupce_check.py  → NASTUPCE-OK. Běží v dočasné složce (vlastní HOME, most a falešný claude).

Proč (quest:231, 23. 12. 2026): Předat, mcp__gothelper__continue a převzetí po limitu otevíraly každý svého nástupce – dvě session pak
dělaly totéž. Teď smí naráz vzniknout jen jeden, další později jen se souhlasem na kartě."""
import importlib.util
import json
import os
import subprocess
import sys
import tempfile
import threading
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("nastupce_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, work, bin_dir = tmp / "Gothelper" / "most", tmp / "home", tmp / "projekt", tmp / "bin"
    for folder in (root, home, work, bin_dir):
        folder.mkdir(parents=True)
    os.environ["HOME"] = str(home)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    sys.argv = ["connect.py"]
    spec.loader.exec_module(connect)
    seen = tmp / "spusteno.txt"
    fake = bin_dir / "claude"     # zapíše se a chvíli běží, jako skutečný Claude
    fake.write_text("#!" + sys.executable + "\nimport sys, time\nopen(" + repr(str(seen)) + ", 'a').write(sys.argv[1].replace('\\n', ' ') + '\\n')\n"
                    "time.sleep(30)\n", encoding="utf-8")
    fake.chmod(0o755)
    env = dict(os.environ, GOTHELPER_BRIDGE_DIR=str(root), PATH=str(bin_dir) + os.pathsep + os.environ["PATH"])

    def session(key, title="Práce"):
        (root / ("session-" + key + ".txt")).write_text("\n".join(
            ["idle", "", "projekt", "zadání", "", str(work), "sid-" + key[:4], "Ubuntu", "", title]), encoding="utf-8")

    def launch(key):
        return subprocess.Popen([sys.executable, "-I", str(here / "connector" / "connect.py"), "start", key], env=env, cwd=str(work),
                                stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)

    def launched():
        return seen.read_text(encoding="utf-8").splitlines() if seen.exists() else []

    old, new, third = "a" * 32, "b" * 32, "c" * 32
    session(old)

    # 1) Dvě cesty naráz: Claude se spustí jen jednou, druhé okno skončí samo.
    runs = [launch(old), launch(old)]
    try:
        until = time.time() + 20
        while time.time() < until and not (launched() and any(p.poll() is not None for p in runs)):
            time.sleep(0.1)
        check(len(launched()) == 1, "měl se spustit právě jeden nástupce: " + str(launched()))
        check([p.poll() for p in runs].count(None) == 1, "druhé okno mělo skončit samo: " + str([p.poll() for p in runs]))
        check("dvojity-start" in (root.parent / "navazovani.log").read_text(encoding="utf-8"), "záznam dvojity-start")

        # 2) Předat ve chvíli, kdy se nástupce právě otevřel: nic nepíše, session neobtěžuje.
        connect.deliver = lambda *a, **k: check(False, "Předat nemělo session psát")
        connect.handoff(root, old)
        check(not (root / ("handoff-" + old + ".txt")).exists(), "zrušené Předat nemá nechat značku")

        # 3) Později: nástupce se ohlásil a běží → rozhoduje karta; „nechat“ nic neotevře, „druhá větev“ dostane nové číslo dílu.
        mark = connect.CHAIN_MARK.search(launched()[0])
        check(mark and mark.group(2) == "2" and mark.group(3) == old[:8], "značka řetězu: " + str(launched()))
        session(new, "Nástupce")
        connect.chain_adopt(root, new, {"prompt": mark.group(0)})
        claim = connect.SUCCESSORS / (old + ".txt")
        pid, began, _ = claim.read_text(encoding="utf-8").split()
        claim.write_text(pid + " " + began + " " + str(time.time() - 3600), encoding="utf-8")
        asked = []

        def card(answer):
            return lambda _root, question, _minutes, options, _label: asked.append((question, options)) or answer

        check(not connect.claim_successor(root, old, card(connect.SUCCESSOR_KEEP)), "„nechat“ nesmí otevřít")
        check("díl 2 „Nástupce“" in asked[0][0] and len(asked[0][1]) == 2, "otázka na kartě: " + str(asked))
        check(connect.taken_over(root, old), "stará session má zůstat předaná")
        check(not connect.claim_successor(root, old, card("")), "bez odpovědi se neotvírá")
        # Claude ve staré session chce navázat znovu, i když do ní nikdo nepsal.
        connect.own_session_key = lambda: old
        text, _ = connect.continue_new(root, {"handoff": "Cíl: znovu totéž. " * 5}, {"online": True})
        check("už navázala" in text and not (root / ("continue-" + old + ".txt")).exists(), "continue u předané session: " + text)
        check(connect.claim_successor(root, old, card(connect.SUCCESSOR_BRANCH)), "schválená větev se má otevřít")
    finally:
        for p in runs:
            p.kill()
            p.wait()

    # 4) Nástupce skončil, ale pokračuje až jeho nástupce (díl 3) → pořád otázka; druhá větev bude díl 4, ne znovu 2.
    connect.join_chain(root, third, mark.group(1), 3, after=new[:8])
    session(third, "Vnuk")
    (root / ("session-" + new + ".txt")).unlink()
    (connect.SUCCESSORS / (old + ".txt")).unlink()
    check("díl 3" in connect.running_successor(root, old), "pokračování nástupce: " + connect.running_successor(root, old))
    check(connect.CHAIN_MARK.search(connect.continuation_prompt(root, old)).group(2) == "4", "číslo dílu má být v řetězu jedinečné")
    # Jiná větev téhož řetězu není nástupce; a když už nikdo neběží, naváže se bez ptaní.
    check(connect.running_successor(root, third) == "", "vnuk nemá nástupce")
    # Druhá větev s vyšším číslem (díl 4 po „old“) nedělá z vnuka překonanou kopii: zavírání ho nesmí nabídnout k zavření.
    connect.join_chain(root, "e" * 32, mark.group(1), 4, after=old[:8])
    check(connect.chain_heirs(connect.chain_of(root, third), third) == [], "cizí větev není pokračování")
    (root / ("brief-" + third + ".txt")).write_text("question\nMám to nasadit?\n", encoding="utf-8")
    verdict = connect.close_verdict(root, third, connect.close_settings(root))
    check(verdict[0] == "nechat", "čekající hlavní větev se nesmí zavřít: " + str(verdict))
    (root / ("session-" + third + ".txt")).unlink()
    check(connect.claim_successor(root, old, lambda *a: check(False, "nemá se ptát")), "nikdo neběží → otevřít")

    # 5) Nástupce si předávku vezme dřív, než si jí čekající Předat všimne → konec bez placené kopie.
    fifth = "d" * 32
    session(fifth)
    forks = []
    connect.subprocess.run = lambda *a, **k: forks.append(a) or (_ for _ in ()).throw(OSError("kopie"))

    def answer_and_take(_key, _text):
        def later():
            connect.own_session_key = lambda: fifth
            connect.continue_new(root, {"handoff": "Cíl: test. " * 10}, {"online": True})
            (root / ("handoff-" + fifth + ".txt")).unlink()
        threading.Timer(0.3, later).start()

    connect.deliver = answer_and_take
    began_at = time.time()
    connect.handoff(root, fifth)
    check(not forks and time.time() - began_at < 10, "po převzetí předávky se nemá čekat ani psát kopie")

    # 6) Značku „předáno“ zruší jen uživatel: ne výzva z Předat, ne hlášení o doběhlé úloze.
    ask = connect.pult_prefix() + connect.texts(root)["predat-session.txt"]
    check(connect.handoff_request(root, {"prompt": ask}), "výzva z Předat je strojová")
    check(not connect.handoff_request(root, {"prompt": connect.pult_prefix() + "pokračuj tady"}), "text z pultu je uživatelův")
    check(connect.machine_prompt({"prompt": "<task-notification> <task-id>x</task-id>"}), "hlášení o úloze je strojové")
    check(not connect.machine_prompt({"prompt": "pokračuj tady"}), "uživatelův text není strojový")

    # 7) Questy: podobný otevřený se nezapíše podruhé, upřesnění a jiná věc ano; hlášení kontroly drží jeden quest.
    first = connect.add_quest(root, "Pult: tlačítko u návrhu session nereaguje na klik, zjistit proč a opravit")
    same = "Tlačítko u návrhu session v pultu na klik nereaguje – opravit"
    check([q[3] for q in connect.similar_quests(root, same)] == [first], "podobný quest: " + str(connect.similar_quests(root, same)))
    check(not connect.similar_quests(root, "quest:" + str(first) + " upřesnění: " + same), "upřesnění má projít")
    check(not connect.similar_quests(root, "Večer nastavit itch.io pro Abyssu"), "jiná věc má projít")
    call = {"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "quest_add", "arguments": {"text": same}}}
    before = len(connect.quests(root))
    check("quest:" + str(first) in json.dumps(connect.dispatch(call, root), ensure_ascii=False), "nástroj má vrátit podobný quest")
    check(len(connect.quests(root)) == before, "podobný quest se nemá zapsat")
    call["params"]["arguments"]["new"] = True
    connect.dispatch(call, root)
    check(len(connect.quests(root)) == before + 1, "new=true má zapsat")
    one = connect.doctor_quest(root, connect.DOCTOR_QUEST + "2.1.1 nesedí A")
    check(connect.doctor_quest(root, connect.DOCTOR_QUEST + "2.1.2 nesedí B") == one, "kontrola má přepsat svůj quest")
    check([q[2] for q in connect.quests(root) if q[3] == one] == [connect.DOCTOR_QUEST + "2.1.2 nesedí B (Claude)"], "znění questu kontroly")
    connect.quest_done(root, "quest:" + str(one))
    check(connect.doctor_quest(root, connect.DOCTOR_QUEST + "2.1.3 nesedí C") != one, "odškrtnutý quest se nepřepisuje")
print("NASTUPCE-OK")
