"""Vazby konektoru na operační systém na jednom místě (docs/plan-mac.md, quest:322).

Konektor potřebuje vědět, které procesy běží, kdy začaly, kdo je spustil a kdy nastartoval počítač. Podle toho pozná živou
session od záznamu, který po ní jen zůstal. Linux (i WSL) to říká v souborech /proc, macOS nic takového nemá a ptá se
příkazů `ps` a `sysctl`. Na Linuxu se tu nic nemění; na skutečném Macu to zatím nikdo nevyzkoušel."""
import calendar
import os
from pathlib import Path
import re
import subprocess
import sys
import time

MAC = sys.platform == "darwin"
# Výpis procesů na Macu platí chvilku: hook má na všechno 5 s, tak se ps nepouští pro každou session zvlášť.
SNAPSHOT_SECONDS = 1.0
# Rozdíl, od kterého věříme, že proces začal až po posledním zápisu do záznamu session (hodiny se mohou o kousek posunout).
LATER_SECONDS = 60
_snapshot = (None, {})


def bridge():
    """Složka mostu na Macu. Application Support je tam obvyklé místo pro data programů, jako LOCALAPPDATA ve Windows."""
    return Path.home() / "Library" / "Application Support" / "Gothelper" / "bridge"


def _command(*args):
    """Výstup systémového příkazu. Každý neúspěch je OSError = „nevím“; nikdy FileNotFoundError, to konektor čte jako „proces skončil“."""
    try:
        # Čas ve výpisu nesmí záviset na jazyku ani časovém pásmu, jinak by po cestě do ciziny začaly „jiné“ procesy.
        done = subprocess.run(args, capture_output=True, text=True, errors="replace", timeout=3, stdin=subprocess.DEVNULL,
                              env=dict(os.environ, LC_ALL="C", TZ="UTC"))
    except (OSError, subprocess.SubprocessError) as error:
        raise OSError(args[0] + ": " + str(error)) from None
    if done.returncode:
        raise OSError(args[0] + " skončil kódem " + str(done.returncode))
    return done.stdout


def parse_ps(text):
    """{pid: (rodič, stav, začátek v sekundách, příkaz)} z výpisu `ps -o pid=,ppid=,state=,lstart=,command=`."""
    rows = {}
    for line in text.splitlines():
        part = line.split(None, 8)   # lstart má pět slov: Wed Dec 30 19:05:07 2026
        try:
            began = calendar.timegm(time.strptime(" ".join(part[3:8]), "%a %b %d %H:%M:%S %Y"))
            rows[int(part[0])] = (int(part[1]), part[2], began, part[8] if len(part) > 8 else "")
        except (ValueError, IndexError):
            continue
    return rows


def _mac_process(pid):
    global _snapshot
    taken, rows = _snapshot
    now = time.monotonic()
    # Proces, který ve výpisu není, mohl vzniknout až po něm: před závěrem „neběží“ se ptáme znovu.
    if taken is None or now - taken > SNAPSHOT_SECONDS or (pid not in rows and process_exists(pid)):
        rows = parse_ps(_command("/bin/ps", "-axww", "-o", "pid=,ppid=,state=,lstart=,command="))
        if not rows:
            raise OSError("výpis procesů nejde přečíst")
        _snapshot = (now, rows)
    if pid not in rows or rows[pid][1].startswith("Z"):
        raise ProcessLookupError(pid)
    return rows[pid]


def process_exists(pid):
    """Má číslo procesu právě někdo? Neříká, jestli je to pořád tentýž program (na to je process_identity)."""
    pid = int(pid)
    if not MAC:
        return Path("/proc/" + str(pid)).exists()
    if pid <= 0:
        return False
    try:
        os.kill(pid, 0)   # signál 0 nic neudělá, jen ověří, že proces je
    except (ProcessLookupError, OverflowError):
        return False
    except OSError:
        pass   # cizí proces: existuje, jen na něj nesmíme
    return True


def process_identity(pid):
    """(číslo rodiče, kdy proces začal). Dvojice číslo + začátek patří vždy jen jednomu procesu; samotné číslo systém rozdává znovu.
    Začátek je na Linuxu v tikách od startu počítače, na Macu v sekundách od roku 1970. ProcessLookupError = neběží."""
    if MAC:
        row = _mac_process(int(pid))
        return row[0], row[2]
    # /proc/PID/stat field 22 is the start time in ticks. The command can contain spaces and ')'.
    fields = Path(f"/proc/{pid}/stat").read_bytes().rsplit(b") ", 1)[-1].split()
    if len(fields) < 20:
        raise ValueError("Chybí čas startu procesu.")
    if fields[0] in (b"Z", b"X"):
        raise ProcessLookupError(pid)
    return int(fields[1]), int(fields[19])


def process_words(pid, name):
    """Příkaz ("cmdline") nebo proměnné prostředí ("environ") procesu jako seznam textů; [] = nejde zjistit.
    Na Macu se proměnné cizího procesu nečtou, chybí tedy jen číslo panelu tmuxu."""
    try:
        if MAC:
            return _mac_process(int(pid))[3].split() if name == "cmdline" else []
        return Path("/proc/" + str(pid) + "/" + name).read_bytes().decode("utf-8", "replace").split("\0")
    except OSError:
        return []


def boot_identity():
    """Označení jednoho spuštění počítače (ve WSL jednoho spuštění WSL); po restartu je jiné."""
    if MAC:
        try:
            return _command("/usr/sbin/sysctl", "-n", "kern.bootsessionuuid").strip() or str(int(boot_time()))
        except OSError:
            return str(int(boot_time()))
    return Path("/proc/sys/kernel/random/boot_id").read_text(encoding="ascii").strip()


def boot_time():
    """Kdy počítač nastartoval (sekundy od roku 1970)."""
    if MAC:
        found = re.search(r"\bsec = (\d+)", _command("/usr/sbin/sysctl", "-n", "kern.boottime"))
        if not found:
            raise OSError("čas startu počítače nejde přečíst")
        return float(found.group(1))
    with open("/proc/uptime", encoding="ascii") as handle:
        return time.time() - float(handle.read().split()[0])


def same_process(info, began):
    """Patří záznam session (<účet>/sessions/<pid>.json) procesu, který začal v `began`? True / False / None = nejde porovnat.
    Claude Code píše do záznamu začátek procesu (procStart). Na Linuxu je to totéž číslo jako v /proc. Podobu na Macu neznáme,
    proto neshoda sama nic nedokazuje: False jen tehdy, když proces začal až po posledním zápisu do záznamu."""
    recorded = info.get("procStart")
    if recorded and str(recorded) == str(began):
        return True
    if not MAC:
        return False if recorded else None
    written = [info[name] / 1000 for name in ("startedAt", "updatedAt", "statusUpdatedAt") if isinstance(info.get(name), (int, float))]
    return False if written and began > max(written) + LATER_SECONDS else None


def shape(value):
    """Podoba údaje bez obsahu („Wed Dec 30 19:05“ → „Aaa Aaa 99 99:99“). Tester ji může poslat a neprozradí tím nic o sobě."""
    if value is None:
        return "missing"
    text = re.sub(r"[^\W\d_]", lambda m: "A" if m.group().isupper() else "a", re.sub(r"\d", "9", str(value)))
    return type(value).__name__ + ":" + text[:40]
