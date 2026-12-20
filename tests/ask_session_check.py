"""Otázka mcp__gothelper__ask nese klíč své session („ask<klíč session>-…“), aby ji pult ukázal v řádku session i s terminálem
(windows/Pult.cs AskOfSession). Bez klíče session (nenašel se) zůstane starý tvar – samostatný řádek v pultu."""
import importlib.util
import tempfile
import threading
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
spec.loader.exec_module(connect)


def card_key(own):
    """Pustí ask() s podstrčeným klíčem session, počká na soubor karty, odpoví a vrátí klíč karty."""
    connect.own_session_key = lambda: own
    with tempfile.TemporaryDirectory() as folder:
        root = Path(folder)
        found = []

        def answer():
            for _ in range(100):
                cards = list(root.glob("ask-*.txt"))
                if cards:
                    key = cards[0].stem[4:]
                    found.append(key)
                    # Jako Abyssa (Asks.cs): zapsat do dočasného souboru a přejmenovat, ať konektor nečte půlku zápisu.
                    temp = root / ("answer-" + key + ".tmp")
                    temp.write_text("option\nAno", encoding="utf-8")
                    temp.replace(root / ("answer-" + key + ".txt"))
                    return
                time.sleep(0.05)

        thread = threading.Thread(target=answer)
        thread.start()
        text, _ = connect.ask(root, {"question": "Platí to?", "options": ["Ano", "Ne"], "timeout_minutes": 1},
                              {"online": True}, 1)
        thread.join()
        assert text == "Uživatel zvolil: Ano", text
        return found[0]


key = card_key("a" * 32)
assert key.startswith("ask" + "a" * 32 + "-"), key
key = card_key(None)
assert len(key) == 32 and not key.startswith("ask"), key
print("ASK-SESSION-OK")
