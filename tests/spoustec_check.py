"""Kontrola spouštěče konektoru (quest:241): po instalaci je connect.py malý a kód leží v connect_main.py i s překladem.
Spuštění: python3 tests/spoustec_check.py  → SPOUSTEC-OK. Všechno v dočasné složce, příkaz claude je napodobený."""
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent
source = here / "connector" / "connect.py"


def check(ok, what):
    if not ok:
        raise SystemExit("spoustec_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    home, bridge, tools = tmp / "home", tmp / "Gothelper" / "bridge", tmp / "bin"
    for folder in (home / ".claude", bridge, tools):
        folder.mkdir(parents=True)
    (tools / "claude").write_text("#!/bin/sh\nexit 0\n")
    (tools / "claude").chmod(0o755)
    # Nastavení Pythonu z okolí pryč: s PYTHONDONTWRITEBYTECODE=1 Python překlady vůbec neukládá, takže by se „neobnovil“
    # žádný a kontrola by padala, i když je konektor v pořádku (quest:302). Jak překlad dopadne, má určit jen konektor.
    env = {k: v for k, v in os.environ.items() if not k.startswith(("CLAUDE", "GOTHELPER", "TMUX", "PYTHON"))}
    env.update(HOME=str(home), GOTHELPER_BRIDGE_DIR=str(bridge), PATH=str(tools) + os.pathsep + env["PATH"])
    installed = home / ".gothelper"

    def run(script, *args, given=""):
        return subprocess.run([sys.executable, str(script), *args], input=given, capture_output=True, text=True, env=env,
                              cwd=tmp, timeout=60)

    done = run(source, "install", "--global", "--bez-skills")
    check(done.returncode == 0, "instalace selhala: " + done.stderr[-500:])
    launcher, code = installed / "connect.py", installed / "connect_main.py"
    check(launcher.stat().st_size < 1000, "connect.py po instalaci není malý spouštěč")
    check(code.read_bytes() == source.read_bytes(), "connect_main.py se liší od zdroje")
    compiled = list((installed / "__pycache__").glob("connect_main.*.pyc"))
    check(len(compiled) == 1, "instalace kód nepřeložila")
    before = compiled[0].stat().st_mtime_ns
    settings = (home / ".claude" / "settings.json").read_text(encoding="utf-8")
    check(str(launcher) + " hook Stop" in settings and "connect_main" not in settings, "hooky nemíří na spouštěč")

    # Hook dostane vstup a zapíše svitek, stejně jako dřív.
    (bridge / "status.txt").write_text("0\n0\n0\nidle\n0\n")
    given = json.dumps({"session_id": "zkouska", "hook_event_name": "UserPromptSubmit", "prompt": "ahoj", "cwd": str(tmp)})
    os.utime(bridge / "status.txt")
    done = run(launcher, "hook", "UserPromptSubmit", given=given)
    check(done.returncode == 0, "hook spadl: " + done.stderr[-500:])
    sessions = list(bridge.glob("session-*.txt"))
    check(len(sessions) == 1 and sessions[0].read_text(encoding="utf-8").startswith("working"), "hook nezapsal svitek")
    check(compiled[0].stat().st_mtime_ns == before, "hook kód překládal znovu")

    # Návratový kód a chybová hláška projdou (hlídač příkazů a skripty podle nich jednají).
    direct, through = run(source, "worker"), run(launcher, "worker")
    check(direct.returncode != 0 and (through.returncode, through.stderr) == (direct.returncode, direct.stderr),
          "spouštěč změnil návratový kód nebo hlášku")

    # Instalace puštěná z nainstalovaného konektoru nesmí kód přepsat spouštěčem.
    done = run(launcher, "install", "--global", "--bez-skills")
    check(done.returncode == 0 and code.read_bytes() == source.read_bytes() and launcher.stat().st_size < 1000,
          "opakovaná instalace poškodila konektor: " + done.stderr[-300:])

    # Doctor o překladu ví; poškozený nebo chybějící překlad nesmí nic rozbít a sám se obnoví.
    sys.path.insert(0, str(source.parent))
    import connect
    check(connect.translation_state(installed)[0], "doctor nepoznal platný překlad")
    whole = compiled[0].read_bytes()
    for name, damaged in (("useknutý", whole[:5000]), ("prázdný", b""), ("jen hlavička", whole[:16]),
                          ("cizí verze Pythonu", b"\0\0\0\0" + whole[4:]), ("přepsaný", whole[:16] + b"\xff" * 3000), ("chybí", None)):
        compiled[0].unlink() if damaged is None else compiled[0].write_bytes(damaged)
        check(not connect.translation_state(installed)[0], "doctor nepoznal překlad: " + name)
        done = run(launcher, "--help")
        check(done.returncode == 0 and "connect.py" in done.stdout, "konektor nejede, překlad: " + name + ": " + done.stderr[-300:])
        run(launcher, "--help")
        check(connect.translation_state(installed)[0], "překlad se neobnovil: " + name)
    # Bez práva zápisu do složky překladů se jen překládá pokaždé znovu.
    compiled[0].unlink()
    compiled[0].parent.chmod(0o500)
    check(run(launcher, "--help").returncode == 0, "bez zápisu do __pycache__ konektor nejede")
    compiled[0].parent.chmod(0o700)
    check(run(source, "install", "--global", "--bez-skills", "--prepsat").returncode == 0, "opravná instalace selhala")
    check(connect.translation_state(installed)[0], "instalace překlad neobnovila")
    launcher.write_text("# stará verze\n")
    check(not connect.translation_state(installed)[0], "doctor nepoznal cizí connect.py")
    launcher.write_text(connect.LAUNCHER, encoding="utf-8")

    # Stejně dlouhá změna se zachovaným časem souboru (záloha, kopie): rozhoduje obsah.
    text, stamp = code.read_text(encoding="utf-8"), code.stat()
    code.write_text(text.replace('USAGE = ("Použití:', 'USAGE = ("Pouzzití:', 1), encoding="utf-8")
    os.utime(code, ns=(stamp.st_atime_ns, stamp.st_mtime_ns))
    check(code.stat().st_size == stamp.st_size and "Pouzzití" in run(launcher, "--help").stdout, "stejně dlouhá změna kódu se neprojevila")
    code.write_text(text, encoding="utf-8")

    # Nová verze: přepsaný kód se použije hned, ne starý překlad.
    time.sleep(0.01)
    code.write_text(code.read_text(encoding="utf-8").replace('USAGE = ("Použití:', 'USAGE = ("NOVÁ Použití:', 1), encoding="utf-8")
    check("NOVÁ" in run(launcher, "--help").stdout, "po změně kódu běží starý překlad")
print("SPOUSTEC-OK")
