"""Čtení status.txt ve chvíli, kdy ho Abyssa přepisuje (quest:246). Spuštění: python3 tests/status_check.py → STATUS-OK.
Z WSL soubor při přepsání na pár desítek ms zmizí; konektor kvůli tomu nesmí spadnout ani Abyssu považovat za vypnutou."""
import importlib.util
import tempfile
import threading
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
c = importlib.util.module_from_spec(spec)
spec.loader.exec_module(c)


def check(ok, what):
    if not ok:
        raise SystemExit("status_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    root = Path(tmp)
    path = root / "status.txt"
    write = lambda: path.write_text("1\n2\n3\nworking\n4\n", encoding="utf-8")
    write()
    check(c.status(root)["online"] and c.status(root)["active_agents"] == 4, "běžící Abyssa")
    path.unlink()
    threading.Timer(0.08, write).start()
    check(c.status(root)["online"], "soubor na 80 ms zmizel a Abyssa vypadá vypnutá")

    path.write_text("", encoding="utf-8")   # zastižený rozepsaný (prázdný)
    threading.Timer(0.08, write).start()
    check(c.status(root)["online"], "rozepsaný soubor")

    # zmizí až mezi zjištěním času a čtením
    real, calls = Path.read_text, []
    def read(self, *a, **k):
        calls.append(1)
        if len(calls) == 1:
            raise FileNotFoundError(2, "zmizel")
        return real(self, *a, **k)
    Path.read_text = read
    try:
        check(c.status(root)["online"] and len(calls) == 2, "zmizení těsně před čtením")
    finally:
        Path.read_text = real

    path.unlink()
    start = time.monotonic()
    check(not c.status(root)["online"], "Abyssa neběží")
    first = time.monotonic() - start
    start = time.monotonic()
    for _ in range(20):
        c.status(root)
    check(first < 1 and time.monotonic() - start < 0.2, "vypnutá Abyssa zdržuje hook opakovaně")
    write()
    check(c.status(root)["online"], "znovu spuštěná Abyssa se pozná hned")
print("STATUS-OK")
