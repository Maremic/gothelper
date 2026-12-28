"""Samohlídání: Abyssa si sama všimne, že zamrzla, spadla, že počítači dochází paměť, že hotová předávka nemá nástupce
nebo že opakovaně selhává konektor (quest:237, 26. 12. 2026).

Proč: 26. 12. 2026 ve 3:21 Windows ukončily zamrzlou Abyssu, dvě hotové předávky práce se neotevřely a nikdo se to
nedozvěděl. Hlídač proto běží tady v konektoru, mimo okno Abyssy: kdyby byl v ní, zamrzl by s ní.

Jak: hooky Claude Code (session něco dělá) nejvýš jednou za `kontrola_min` pustí na pozadí `connect.py samohlidani`. Ten
 1. přečte z Prohlížeče událostí Windows zamrznutí a pády Abyssa.exe od minulé kontroly,
 2. změří paměť WSL (linuxové části počítače, ve které běží session) a podívá se, jestli ji jádro někomu neodmítlo dát,
 3. najde předávky, na které nikdo nenavázal, a jednou zkusí novou session otevřít znovu (viz lost_handoffs),
 4. spočítá, kolikrát hooky konektoru spadly nebo nestihly svůj časový limit (zapisuje je watched); pády kvůli odpojenému
    disku Windows ohlásí zvlášť,
 5. nález zapíše do záznamu a do questu. Na každý druh nálezu je jen jeden otevřený quest, opakování v něm zvedne počet.
Kromě toho jednoho otevření nic neopravuje, nerestartuje ani neukončuje. Když nic neběží, nekontroluje se; události Windows ale počkají a najdou se
při příští práci.

Proč ne hotová služba (Sentry, Windows Error Reporting): hlášení by odcházela ven z počítače a do questů by se nedostala.
Zdrojem jsou stejné události Windows, ze kterých tyhle služby vycházejí. Příčinu zamrznutí z nich poznat nejde.

Nastavení: %LOCALAPPDATA%\\Gothelper\\samohlidani.txt, záznam: ~/.gothelper/samohlidani/zaznam.jsonl."""
import base64
import contextlib
import errno
import json
import os
import re
import shutil
import subprocess
import sys
import threading
import time
import traceback
from pathlib import Path

SETTINGS = """# Abyssa hlídá sama sebe: zamrznutí a pády Abyssy, docházející paměť WSL, předávky bez nástupce, chyby konektoru.
# Změny platí do pár minut.
# rezim = vypnuto | navrhnout (nález jde do záznamu a karta se zeptá, jestli z něj udělat quest) | provadet (quest zapíše sama)
# Kromě zápisu dělá jedinou věc, a jen v režimu provadet: předávku, na kterou nikdo nenavázal, zkusí jednou otevřít znovu.
# Nic nerestartuje ani neukončuje.
rezim = provadet
# Jak často nejvýš kontrolovat (minuty); kontroluje se, jen když nějaká session pracuje.
kontrola_min = 10
# Paměť dochází, když je volno méně než tolik MB…
volno_mb = 1000
# … nebo když je odkládací prostor (swap) plný aspoň z tolika procent.
swap_procent = 95
# Za kolik minut bez nové session je hotová předávka ztracená.
predavka_min = 5
# Kolikrát za 24 hodin musí stejná část konektoru selhat, aby se z toho stal nález.
konektor_opakovani = 3
"""
NUMBERS = {"kontrola_min": 10, "volno_mb": 1000, "swap_procent": 95, "predavka_min": 5, "konektor_opakovani": 3}
REOPEN_MINUTES = 30   # starší předávka se sama neotvírá, mezitím ses mohl rozhodnout jinak (stejně Sessions.cs SuccessorMinutes)
SLOW_SECONDS = 4      # hook má od Claude Code 5 s; tady se zapíše, kde zrovna stojí, než ho Claude Code ukončí
MODES = ("vypnuto", "navrhnout", "provadet")
PREFIX = "Abyssa (samohlídání): "
# Začátek questu pro každý druh nálezu; podle něj se pozná už otevřený quest, proto ho neměnit bez převodu starých.
KINDS = {"zamrzla": PREFIX + "zamrzla", "spadla": PREFIX + "spadla", "pamet": PREFIX + "WSL dochází paměť",
         "predavka": PREFIX + "předávka bez nástupce", "konektor": PREFIX + "konektor opakovaně selhává",
         "disk": PREFIX + "WSL ztratilo disk Windows"}
# Odpojený disk Windows (/mnt/c) shodí naráz všechny hooky. Není to vada konektoru, proto má vlastní druh nálezu (quest:246).
DISK_GONE = (errno.EIO, errno.ENODEV, errno.ENOTCONN, errno.ESHUTDOWN)
WRITE, SKIP = "Zapsat quest", "Nezapisovat"

# Události: 1002 = zamrzla a byla ukončena, 1001 AppHangTransient = zamrzla a zase se rozběhla, 1000 = pád,
# 1026 = pád s výjimkou .NET (má v textu její název). Čte se podle čísel polí, ne podle textu, ten je v jazyce Windows.
# „Žádná událost“ hlásí Get-WinEvent jako chybu; každá jiná chyba musí skript shodit, jinak by hlídač tiše nic neviděl.
EVENTS = r"""
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=New-Object Text.UTF8Encoding $false
$do=[DateTime]::UtcNow
$od=if('@OD@'){[DateTime]::Parse('@OD@',[Globalization.CultureInfo]::InvariantCulture,'RoundtripKind')}else{$do}
try{$e=@(Get-WinEvent -FilterHashtable @{LogName='Application';Id=1000,1001,1002,1026;StartTime=$od.ToLocalTime();EndTime=$do.ToLocalTime()})}
catch{if($_.FullyQualifiedErrorId -notmatch 'NoMatchingEventsFound'){[Console]::Error.WriteLine($_.Exception.Message);exit 3};$e=@()}
foreach($u in $e){
 $p=@($u.Properties|%{(([string]$_.Value) -replace '\s+',' ')})
 $druh='';$detail=''
 if($u.TimeCreated.ToUniversalTime() -le $od){continue}
 if($u.Id -eq 1002 -and $p[0] -eq 'Abyssa.exe'){$druh='ukoncena'}
 elseif($u.Id -eq 1001 -and $p[2] -eq 'AppHangTransient' -and $p[5] -eq 'Abyssa.exe'){$druh='prechodne'}
 elseif($u.Id -eq 1000 -and $p[0] -eq 'Abyssa.exe'){$druh='pad';$detail=$p[3]+' '+$p[6]}
 elseif($u.Id -eq 1026 -and $p[0] -match '\bAbyssa\.exe\b'){$druh='vyjimka';$detail=$p[0].Substring(0,[Math]::Min(1500,$p[0].Length))}
 if($druh){[Console]::Out.WriteLine($druh+"`t"+$u.TimeCreated.ToString('yyyy-MM-dd HH:mm:ss')+"`t"+$detail)}
}
[Console]::Out.WriteLine("@do`t"+$do.ToString('o'))
"""


def folder():
    return Path.home() / ".gothelper" / "samohlidani"


def settings(root):
    path = root.parent / "samohlidani.txt"
    found = dict(NUMBERS, rezim="provadet")
    try:
        if not path.exists():
            path.write_text(SETTINGS, encoding="utf-8")
        lines = path.read_text(encoding="utf-8-sig").splitlines()
    except (OSError, UnicodeDecodeError):
        return dict(found, rezim="vypnuto")   # nastavení nejde přečíst: nedělat nic, mohlo být vypnuto
    for raw in lines:
        name, _, value = (part.strip().lower() for part in raw.split("#")[0].partition("="))
        if name == "rezim":
            value = value.replace("á", "a").replace("ě", "e")
            found["rezim"] = value if value in MODES else "vypnuto"
        elif name in NUMBERS and value.isdigit() and int(value) > 0:
            found[name] = int(value)
    return found


# ---- Kdy kontrolovat ----

def due(now=None):
    """Je čas na další kontrolu? Volá se z každého hooku, proto jen jedno čtení času souboru: ten je čas příští kontroly."""
    now = now or time.time()
    try:
        planned = (folder() / "dalsi").stat().st_mtime
    except OSError:
        return True
    return now >= planned or planned > now + 86400   # posunuté hodiny nesmí hlídání zastavit


def plan(minutes, now=None):
    folder().mkdir(parents=True, exist_ok=True)
    mark = folder() / "dalsi"
    mark.touch()
    when = (now or time.time()) + minutes * 60
    os.utime(mark, (when, when))


# ---- Co se stalo ----

def windows_events(since):
    """(události [(druh, čas, podrobnost)], čas konce kontroly). since = konec minulé kontroly, "" = začít od teď.
    RuntimeError, když se Windows nepodařilo zeptat; konec se pak neposune a příště se čte znovu od stejného místa."""
    shell = shutil.which("powershell.exe") or "/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe"
    if not Path(shell).exists():
        return [], since   # Linux bez Windows: tahle část nemá co hlídat
    script = EVENTS.replace("@OD@", since if re.fullmatch(r"[\dT:.\-]+Z", since) else "")
    try:
        run = subprocess.run([shell, "-NoProfile", "-NonInteractive", "-EncodedCommand",
                              base64.b64encode(script.encode("utf-16-le")).decode()],
                             capture_output=True, timeout=60, stdin=subprocess.DEVNULL)
    except (OSError, subprocess.SubprocessError) as error:
        raise RuntimeError("události Windows nejdou přečíst: " + type(error).__name__)
    rows = [line.split("\t") for line in run.stdout.decode("utf-8", "replace").splitlines()]
    end = next((row[1] for row in rows if row[0] == "@do" and len(row) == 2), "")
    if run.returncode or not end:
        raise RuntimeError("události Windows nejdou přečíst: " + " ".join(run.stderr.decode("utf-8", "replace").split())[:200])
    return [tuple(row) for row in rows if len(row) == 3], end


def stamp(text):
    return time.mktime(time.strptime(text, "%Y-%m-%d %H:%M:%S"))


def incidents(events):
    """Události → nálezy [{druh, cas, popis}]. Jeden pád zapíší Windows dvakrát (1026 s výjimkou a 1000), počítá se jednou."""
    found = []
    for kind, when, detail in sorted(events, key=lambda e: (e[1], e[0] != "vyjimka")):
        if kind in ("ukoncena", "prechodne"):
            found.append({"druh": "zamrzla", "cas": when,
                          "popis": "Windows ji ukončily" if kind == "ukoncena" else "pak se zase rozběhla"})
            continue
        if kind == "vyjimka":
            name = re.search(r"[\w.]*Exception\b", detail)
            detail = name.group(0) if name else "výjimka .NET"
        near = next((f for f in found if f["druh"] == "spadla" and abs(stamp(f["cas"]) - stamp(when)) <= 30), None)
        if near is None:
            found.append({"druh": "spadla", "cas": when, "popis": detail})
    return found


def before(root, when, mask):
    """Co se dělo v posledních 5 minutách před nálezem: poslední řádek ze záznamů Abyssy (*.log). Souvislost, ne důkaz příčiny."""
    moment, last = stamp(when), None
    for path in root.parent.glob("*.log"):
        try:
            with open(path, "rb") as handle:
                handle.seek(max(0, path.stat().st_size - 100_000))
                lines = handle.read().decode("utf-8", "replace").splitlines()
        except OSError:
            continue
        for line in lines:
            part = line.lstrip("\ufeff").split("\t")
            try:
                at = stamp(part[0])
            except (ValueError, OverflowError):
                continue
            if moment - 300 <= at <= moment and (last is None or at >= last[0]):
                last = (at, path.stem + " " + part[0][11:16] + " " + " ".join(part[1:3]))
    return mask(last[1])[:90] if last else ""


# ---- Paměť ----

def memory():
    """{volno, celkem, swap (% plného), boot} v MB; {} mimo Linux."""
    try:
        rows = dict(re.findall(r"^(\w+):\s+(\d+)", Path("/proc/meminfo").read_text(), flags=re.M))
        total = int(rows["SwapTotal"])
        return {"volno": int(rows["MemAvailable"]) // 1024, "celkem": int(rows["MemTotal"]) // 1024,
                "swap": round(100 * (total - int(rows["SwapFree"])) / total) if total else 0,
                "boot": Path("/proc/sys/kernel/random/boot_id").read_text().strip()}
    except (OSError, KeyError, ValueError):
        return {}


def refusals(after):
    """(kolikrát jádro od `after` odmítlo paměť nebo kvůli ní ukončilo program, čas posledního řádku). Čas = sekundy od startu WSL."""
    try:
        text = subprocess.run(["dmesg"], capture_output=True, text=True, errors="replace", timeout=20).stdout
    except (OSError, subprocess.SubprocessError):
        return 0, after
    count, last = 0, after
    for match in re.finditer(r"^\[\s*(\d+\.\d+)\](.*)$", text, flags=re.M):
        at = float(match.group(1))
        if at > after and re.search(r"page allocation failure|Out of memory: Killed", match.group(2)):
            count += 1
        last = max(last, at)
    return count, last


def eaters():
    """Tři programy, které berou nejvíc paměti, sečtené podle jména („claude 6,1 GB (14×)“)."""
    used = {}
    for path in Path("/proc").glob("[0-9]*/status"):
        try:
            text = path.read_text(errors="replace")
        except OSError:
            continue
        name, size = re.search(r"^Name:\s+(.+)$", text, flags=re.M), re.search(r"^VmRSS:\s+(\d+)", text, flags=re.M)
        if name and size:
            total, count = used.get(name.group(1), (0, 0))
            used[name.group(1)] = (total + int(size.group(1)), count + 1)
    top = sorted(used.items(), key=lambda item: -item[1][0])[:3]
    return ", ".join("%s %s GB (%d×)" % (name, ("%.1f" % (total / 1048576)).replace(".", ","), count)
                     for name, (total, count) in top)


def memory_finding(now_memory, state, options, when):
    """Nález, když paměť nově dochází nebo ji jádro odmítlo. Dokud nedostatek trvá, hlásí se jednou, ne při každé kontrole."""
    if not now_memory:
        return None
    if state.get("boot") != now_memory["boot"]:   # WSL od minula restartovalo, čas v dmesg běží od nuly
        state.update(boot=now_memory["boot"], jadro=0.0, nizka=False)
    count, state["jadro"] = refusals(state["jadro"])
    low = now_memory["volno"] < options["volno_mb"] or now_memory["swap"] >= options["swap_procent"]
    fresh = low and not state["nizka"]
    state["nizka"] = low
    if not fresh and not count:
        return None
    return {"druh": "pamet", "cas": when, "popis": "volno %d z %d MB, swap plný z %d %%" % (
        now_memory["volno"], now_memory["celkem"], now_memory["swap"])
        + (", jádro %d× odmítlo paměť" % count if count else "") + "; nejvíc berou " + eaters()}


# ---- Předávky bez nástupce ----

def read_log(path, size=200_000):
    """Řádky konce záznamu rozdělené na sloupce; [] když chybí."""
    try:
        with open(path, "rb") as handle:
            handle.seek(max(0, path.stat().st_size - size))
            return [line.lstrip("\ufeff").split("\t") for line in handle.read().decode("utf-8", "replace").splitlines()]
    except OSError:
        return []


def lost_handoffs(root, state, options, tools, now=None):
    """Session napsala předávku a měla po ní začít nová, ale nezačala (26. 12. 2026 takhle zůstala ležet práce na webu).
    Poprvé, dokud je předávka čerstvá, požádá Abyssu o otevření znovu; teprve když to nepomůže, je to nález.
    Dvě session na tutéž práci z toho nevzniknou: otevření jde přes stejnou pojistku jako tlačítko Navázat (claim_successor).

    state = {předávka: "znovu" / "hlaseno"}; tools["predavka"](klíč, kdy, soubor) řekne, jak na tom předávka je."""
    now, asked = now or time.time(), {}
    for row in read_log(root.parent / "navazovani.log"):
        if len(row) < 4:
            continue
        if row[1] == "predat-hotovo" or (row[1] == "nova-session" and row[3] == "provadet"):
            asked[row[2]] = row
        elif row[1] in ("druhy-nastupce", "dvojity-start", "nova-session-zrusena"):
            asked.pop(row[2], None)   # nástupce existuje, nebo o něm uživatel rozhodl na kartě
    found, seen = [], set()
    for key, row in asked.items():
        try:
            age = (now - stamp(row[0])) / 60
        except (ValueError, OverflowError):
            continue
        if not options["predavka_min"] <= age <= 1440:
            continue
        mark = key + " " + row[0]
        seen.add(mark)
        if state.get(mark) == "hlaseno":
            continue
        how, name = tools["predavka"](root, key, stamp(row[0]), row[-1])
        if how == "vyrizeno":
            continue
        if how == "lze" and age <= REOPEN_MINUTES:
            if state.get(mark) != "znovu" and options["rezim"] == "provadet":
                if tools["otevrit"](root, key):
                    state[mark] = "znovu"
                    log({"druh": "predavka-znovu", "cas": row[0], "popis": name + ": " + row[-1]})
                continue
        elif age <= REOPEN_MINUTES:
            continue   # session ještě pracuje, otevření už čeká, nebo je okno zavřené a obnova ho může vrátit
        state[mark] = "hlaseno"
        found.append({"druh": "predavka", "cas": row[0], "popis": "„" + name + "“, předávka " + row[-1]
                      + (" (druhé otevření nepomohlo)" if how == "lze" and age <= REOPEN_MINUTES else "")})
    for mark in set(state) - seen:
        del state[mark]
    return found


# ---- Chyby konektoru ----

def running_seconds():
    """Jak dlouho už tenhle proces běží (i s překladem connect.py, ten je při plném počítači znát). 0 = nejde zjistit."""
    try:
        began = int(Path("/proc/self/stat").read_text().rpartition(")")[2].split()[19]) / os.sysconf("SC_CLK_TCK")
        return max(0.0, float(Path("/proc/uptime").read_text().split()[0]) - began)
    except (OSError, ValueError, IndexError):
        return 0.0


def place(stack):
    """Kde v konektoru to bylo: „git_text ř. 2161 ← session_text“. Jen názvy funkcí, nikdy text chyby – mohl by v něm být obsah práce."""
    ours = [frame for frame in stack if Path(frame.filename).parent == Path(__file__).parent
            and frame.name not in ("<module>", "watched")]
    if not ours:
        return "mimo konektor"
    return ours[-1].name + " ř. " + str(ours[-1].lineno) + (" ← " + ours[-2].name if len(ours) > 1 else "")


def note(row):
    """Řádek do ~/.gothelper/samohlidani/konektor.jsonl. Chyba zápisu nesmí shodit hook."""
    try:
        folder().mkdir(parents=True, exist_ok=True)
        with open(folder() / "konektor.jsonl", "a", encoding="utf-8") as handle:
            handle.write(json.dumps(dict(row, t=round(time.time(), 1)), ensure_ascii=False) + "\n")
    except OSError:
        pass


@contextlib.contextmanager
def watched(where, swallow=()):
    """Obal kolem hooku: zapíše jeho pád a to, že nestíhá limit. Dřív obojí zmizelo beze stopy – od 14. do 26. 12. 2026 limit
    vypršel 137×, z toho 104× u odeslané zprávy, a pult o té zprávě nevěděl.
    swallow = chyby, které hook odjakživa polyká, aby nerušil session; polknou se dál, jen už po nich zůstane řádek.
    Limit hlídá vedlejší vlákno, protože hlavní může zrovna stát na disku nebo na gitu."""
    main = threading.main_thread().ident

    def slow():
        frame = sys._current_frames().get(main)
        note({"kde": where, "druh": "limit", "misto": place(traceback.extract_stack(frame)) if frame else "",
              "start": started, "zatez": round(os.getloadavg()[0], 1) if hasattr(os, "getloadavg") else None})
    started = round(running_seconds(), 1)
    timer = threading.Timer(max(0.1, SLOW_SECONDS - started), slow)
    timer.daemon = True
    timer.start()
    try:
        yield
    except Exception as error:
        gone = isinstance(error, OSError) and error.errno in DISK_GONE
        note({"kde": where, "druh": "disk" if gone else "chyba", "misto": type(error).__name__ + " " + place(traceback.extract_tb(error.__traceback__))})
        if not isinstance(error, tuple(swallow)):
            raise
    finally:
        timer.cancel()


def connector_findings(state, options, now=None):
    """Selhala stejná část konektoru za 24 hodin aspoň konektor_opakovani×? Hlásí se nejvýš jednou za 24 hodin, s počtem."""
    now, path, groups, outage = now or time.time(), folder() / "konektor.jsonl", {}, []
    try:
        lines = path.read_text(encoding="utf-8").splitlines()
    except (OSError, UnicodeDecodeError):
        return []
    if len(lines) > 2000:   # ať soubor neroste věčně; řádek připsaný přesně v tu chvíli se může ztratit, na počtu nesejde
        temp = path.with_suffix(".tmp")
        temp.write_text("\n".join(lines[-1000:]) + "\n", encoding="utf-8")
        os.replace(temp, path)
    for line in lines:
        try:
            row = json.loads(line)
            if row["druh"] == "disk":   # všechny hooky dohromady a jen to, co ještě nebylo ohlášené
                if max(now - 86400, state.get("disk", 0)) < row["t"] < now + 60:
                    outage.append(row["t"])
            elif now - 86400 < row["t"] < now + 60:
                groups.setdefault((row["kde"], row["druh"]), []).append(row)
        except (ValueError, KeyError, TypeError):
            continue
    found = []
    if len(outage) >= options["konektor_opakovani"]:
        state["disk"] = max(outage)   # další hlášení až z novějších pádů
        first, last = (time.localtime(t) for t in (min(outage), max(outage)))
        found.append({"druh": "disk", "cas": time.strftime("%Y-%m-%d %H:%M:%S", last),
                      "popis": "od %s do %s selhalo %d hooků, pult mezitím o práci session nevěděl" % (
                          time.strftime("%H:%M:%S", first), time.strftime("%H:%M:%S", last), len(outage))})
    for (where, kind), rows in sorted(groups.items()):
        mark = where + " " + kind
        if len(rows) < options["konektor_opakovani"] or now - state.get(mark, 0) < 86400:
            continue
        state[mark] = now
        spots = [row.get("misto") or "?" for row in rows]
        found.append({"druh": "konektor", "cas": time.strftime("%Y-%m-%d %H:%M:%S", time.localtime(rows[-1]["t"])),
                      "popis": "%s %s %d× za 24 h, nejčastěji %s" % (
                          where, "nestihl limit" if kind == "limit" else "spadl", len(rows), max(spots, key=spots.count))})
    return found


# ---- Zápis ----

def load():
    try:
        state = json.loads((folder() / "stav.json").read_text(encoding="utf-8"))
        return state if isinstance(state, dict) else {}
    except (OSError, ValueError):
        return {}


def save(state):
    folder().mkdir(parents=True, exist_ok=True)
    temp = folder() / "stav.json.tmp"
    temp.write_text(json.dumps(state, ensure_ascii=False, indent=1), encoding="utf-8")
    os.replace(temp, folder() / "stav.json")


def log(row):
    folder().mkdir(parents=True, exist_ok=True)
    with open(folder() / "zaznam.jsonl", "a", encoding="utf-8") as handle:
        handle.write(json.dumps(dict(row, zapsano=time.strftime("%Y-%m-%d %H:%M:%S")), ensure_ascii=False) + "\n")


def day(when):
    """„2026-12-26 03:21:01“ → „26. 12. 2026 3:21“."""
    t = time.strptime(when, "%Y-%m-%d %H:%M:%S")
    return "%d. %d. %d %d:%02d" % (t.tm_mday, t.tm_mon, t.tm_year, t.tm_hour, t.tm_min)


def quest_text(kind, count, since, last):
    text = KINDS[kind] + (" %d× od %s, naposledy" % (count, day(since)) if count > 1 else "") + " " + day(last["cas"])
    text += " – " + last["popis"]
    if last.get("predtim"):
        text += ". Chvíli předtím: " + last["predtim"]
    return text[:290]


def write_quests(root, found, state, tools):
    """Jeden otevřený quest na druh. Odškrtnutý quest se nevrací: nový nález po něm založí nový a počítá od jedné."""
    opened = {ident for done, _, _, ident in tools["quests"](root) if not done}
    for kind in KINDS:
        mine = [f for f in found if f["druh"] == kind]
        if not mine:
            continue
        known = state.setdefault("questy", {}).get(kind) or {}
        if known.get("quest") not in opened:
            known = {"pocet": 0, "od": mine[0]["cas"]}
        known["pocet"] += len(mine)
        known["quest"] = tools["zapis"](root, quest_text(kind, known["pocet"], known["od"], mine[-1]), KINDS[kind])
        state["questy"][kind] = known
        log({"druh": "quest", "nalez": kind, "quest": known["quest"], "pocet": known["pocet"]})


@contextlib.contextmanager
def alone():
    """Jen jedna kontrola najednou. Druhá se nezdrží čekáním, prostě skončí (yield False)."""
    try:
        import fcntl
    except ImportError:          # Windows bez WSL: zámek tu není, souběh hlídá jen plán příští kontroly
        yield True
        return
    folder().mkdir(parents=True, exist_ok=True)
    with open(folder() / "zamek", "w") as handle:
        try:
            fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            yield False
            return
        yield True


def run(root, tools, force=False):
    """Jedna kontrola, vrací nálezy. tools (z connect.py): quests, zapis (quest podle začátku textu), karta, mask,
    predavka (jak je na tom předávka), otevrit (požádat Abyssu o novou session).
    force = ručně z příkazové řádky, nečeká se na plán; vypnuto platí i tak."""
    with alone() as mine:
        if not mine or not (force or due()):
            return []
        options = settings(root)
        plan(options["kontrola_min"])
        if options["rezim"] == "vypnuto":
            # Po zapnutí se začne od té chvíle, ne od poslední kontroly před vypnutím.
            state = load()
            if state.pop("do", None):
                save(state)
            return []
        state, found = load(), []
        try:
            events, state["do"] = windows_events(state.get("do", ""))
            found = incidents(events)
            state["selhalo"] = 0
        except RuntimeError as error:
            state["selhalo"] = state.get("selhalo", 0) + 1
            if state["selhalo"] == 1:   # trvající potíž do záznamu jednou, ne každých pár minut
                log({"druh": "chyba", "popis": tools["mask"](str(error))})
        for finding in found:
            finding["predtim"] = before(root, finding["cas"], tools["mask"])
        when = time.strftime("%Y-%m-%d %H:%M:%S")
        shortage = memory_finding(memory(), state.setdefault("pamet", {}), options, when)
        found += [shortage] if shortage else []
        for finding in (lost_handoffs(root, state.setdefault("predavky", {}), options, tools)
                        + connector_findings(state.setdefault("konektor", {}), options)):
            finding["popis"] = tools["mask"](finding["popis"])
            found.append(finding)
        for finding in found:
            log(finding)
        state["naposledy"] = when
        if options["rezim"] == "provadet":
            write_quests(root, found, state, tools)
        save(state)
    if options["rezim"] == "navrhnout" and found:
        propose(root, found, tools)
    return found


def propose(root, found, tools):
    """Režim navrhnout: karta u Abyssy, quest až po souhlasu. Čeká se mimo zámek, další kontroly běží dál."""
    listing = "; ".join(quest_text(f["druh"], 1, f["cas"], f)[len(PREFIX):] for f in found[-3:])
    if tools["karta"](root, "Samohlídání našlo: " + listing + ". Zapsat do questů?", 30, [WRITE, SKIP]) != WRITE:
        return
    with alone() as mine:
        state = load() if mine else {}   # běží-li zrovna kontrola, počty se neuloží, quest ano
        write_quests(root, found, state, tools)
        if mine:
            save(state)


def health(root):
    """Řádek pro doctora: (v pořádku?, text)."""
    options, state = settings(root), load()
    if options["rezim"] == "vypnuto":
        return None, "samohlídání je vypnuté (samohlidani.txt)"
    if not state.get("naposledy"):
        return None, "samohlídání ještě neproběhlo"
    failed = state.get("selhalo", 0)
    return failed < 3, "samohlídání: naposledy " + day(state["naposledy"]) + ", režim " + options["rezim"] + (
        ", události Windows se nepodařilo přečíst %d× po sobě" % failed if failed else "")
