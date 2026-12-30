#!/usr/bin/env python3
"""Výměna programu za novou verzi a návrat zpátky (quest:291, windows/Vymena.cs) na opravdových Windows. Jinde se přeskočí.

Místo Abyssy běží malé programy AbyssaZk<číslo>.exe: dobrý se ohlásí, vadný hned skončí, němý mlčí. Vlastní jméno procesu
i signálu, takže se skutečné Abyssy nedotkne. Hlídá hlavně: po chybě je všechno jako předtím a placená grafika výměnu vždy přežije."""
import hashlib
import json
import os
import pathlib
import shutil
import struct
import subprocess
import sys
import tempfile
import time
import zipfile

root = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "tools"))
import podepsat_vydani  # noqa: E402
CSC = pathlib.Path("/mnt/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe")
PS = "/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe"
if not CSC.exists() or not pathlib.Path(PS).exists():
    raise SystemExit("přeskočeno: bez Windows")
# Číslo běhu ve jméně: procesy a signály jsou ve Windows společné. Se stejným jménem si dvě kontroly naráz (víc pracovních kopií
# repa) programy navzájem počítaly a zavíraly a obě spadly (quest:302).
NAME = "AbyssaZk%d" % os.getpid()
FAKE = """using System;using System.IO;using System.Threading;
class P { static int Main() { %s
 string d=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","..","akt"));
 var e=new EventWaitHandle(false,EventResetMode.ManualReset,"Gothelper.@NAME@.Quit");
 for(int i=0;i<200;i++) { if(!SILENT && File.Exists(d+"\\\\ceka.txt")) try { File.WriteAllText(d+"\\\\bezi.txt",File.ReadAllText(d+"\\\\ceka.txt")); } catch(IOException) {}
  if(e.WaitOne(200)) return 0; } return 0; }
 const bool SILENT=%s;const string V="%s"; }""".replace("@NAME@", NAME)
temp = subprocess.run([PS, "-NoProfile", "-Command", "[IO.Path]::GetTempPath()"], capture_output=True, text=True).stdout.strip()
base = pathlib.Path(tempfile.mkdtemp(prefix="vymena-", dir=subprocess.check_output(["wslpath", temp], text=True).strip()))


def win(path):
    return subprocess.check_output(["wslpath", "-w", str(path)], text=True).strip()


def csc(out, *sources, target="exe"):
    done = subprocess.run([str(CSC), "/nologo", "/codepage:65001", "/target:" + target, "/out:" + win(out), "/r:System.Web.Extensions.dll",
                           "/r:System.IO.Compression.dll", "/r:System.Drawing.dll", *[win(s) for s in sources]], capture_output=True)
    assert done.returncode == 0, done.stdout.decode("cp852", "replace")


def tool(*args, code=0):
    if args[0] == "vymenit":   # přes Start-Process: jinak spuštěný program zdědí rouru WSL a čeká se až na její konec
        line = "$p=Start-Process '%s' -ArgumentList 'vymenit','\"%s\"' -WindowStyle Hidden -PassThru;$null=$p.Handle;$p.WaitForExit();exit $p.ExitCode" % (win(base / "tool.exe"), args[1])
        done = subprocess.run([PS, "-NoProfile", "-Command", line], capture_output=True, timeout=120)
        assert done.returncode == code, (args, done.returncode, (base / "akt" / "aktualizace.log").read_text(encoding="utf-8"))
        return ""
    done = subprocess.run([str(base / "tool.exe"), *map(str, args)], capture_output=True, timeout=120)
    assert done.returncode == code, (args, done.returncode, done.stdout.decode("utf-8", "replace"), done.stderr.decode("utf-8", "replace"))
    return done.stdout.decode("utf-8").strip()


def tree(folder):
    return {p.relative_to(folder).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest() for p in folder.rglob("*") if p.is_file()}


def running():
    out = subprocess.run([PS, "-NoProfile", "-Command", "@(Get-Process %s -ErrorAction SilentlyContinue).Count" % NAME], capture_output=True, text=True).stdout
    return int(out)   # prázdná odpověď = PowerShell nenaběhl; to není „nic neběží“


def stop():
    subprocess.run([PS, "-NoProfile", "-Command", "Stop-Process -Name %s -Force -ErrorAction SilentlyContinue" % NAME], capture_output=True)
    time.sleep(.5)


def scene(kind, extra=""):
    """Čerstvá instalace se starým programem (běží) a připravená nová verze daného druhu."""
    stop()
    for name in ("app", "akt"):
        shutil.rmtree(base / name, ignore_errors=True)
    app, akt = base / "app", base / "akt"
    for folder in (app / "windows", app / "skins" / "rytir", akt / "nova" / "windows", akt / "nova" / "skins" / "kostlivec"):
        folder.mkdir(parents=True)
    shutil.copy(base / "stara.exe", app / "windows" / (NAME + ".exe"))
    (app / "windows" / "abyssa.png").write_text("placená grafika")
    (app / "skins" / "rytir" / "idle.png").write_text("placený skin")
    (app / "windows" / "en.txt").write_text("stary text")
    (app / "verze.json").write_text("stara")
    shutil.copy(base / (kind + ".exe"), akt / "nova" / "windows" / (NAME + ".exe"))
    (akt / "nova" / "windows" / "en.txt").write_text("novy text")
    (akt / "nova" / "verze.json").write_text("nova")
    (akt / "nova" / "skins" / "kostlivec" / "novy.png").write_text("nový volný skin")
    plan(app, akt, "vymenit", extra)
    before = tree(app)
    subprocess.Popen([str(app / "windows" / (NAME + ".exe"))], cwd=app, stdout=subprocess.DEVNULL)
    time.sleep(1)
    assert running() == 1
    return app, akt, before


def plan(app, akt, action, extra=""):
    (akt / "plan.txt").write_text("akce=%s\nverze=v2\naplikace=%s\nprogram=%s.exe\nsignal=Gothelper.%s.Quit\nzkouska_s=6\npokusy=4\n%s"
                                  % (action, win(app), NAME, NAME, extra), encoding="utf-8")


def ico(path, color):
    image = struct.pack("<IiiHHIIiiII", 40, 32, 64, 1, 32, 0, 0, 0, 0, 0, 0) + bytes((*color[::-1], 255)) * 1024 + b"\0" * 128
    path.write_bytes(struct.pack("<HHH", 0, 1, 1) + struct.pack("<BBBBHHII", 32, 32, 0, 0, 1, 32, len(image), 22) + image)


try:
    csc(base / "tool.exe", root / "windows" / "Vymena.cs", root / "tests" / "VymenaCheck.cs")
    for name, first, silent in (("stara", "", "false"), ("dobra", "", "false"), ("vadna", "if(V.Length>0) return 5;", "false"), ("nema", "", "true")):
        (base / (name + ".cs")).write_text(FAKE % (first, silent, name), encoding="utf-8")
        csc(base / (name + ".exe"), base / (name + ".cs"), target="winexe")   # bez konzole, jinak by WSL čekalo na její zavření

    # 1. povedená výměna: nové soubory, běží nová, placená grafika zůstala
    app, akt, before = scene("dobra")
    tool("vymenit", win(akt / "plan.txt"))
    after = tree(app)
    assert (app / "verze.json").read_text() == "nova" and (app / "windows" / "en.txt").read_text() == "novy text"
    assert (app / "windows" / (NAME + ".exe")).read_bytes() == (base / "dobra.exe").read_bytes() and running() == 1
    for paid in ("windows/abyssa.png", "skins/rytir/idle.png"):
        assert after[paid] == before[paid], paid
    assert "jak=hotovo" in (akt / "vysledek.txt").read_text(encoding="utf-8") and not (akt / "nova").exists()
    # 2. ruční návrat: přesně původní stav, i nově přibylý soubor zmizí
    plan(app, akt, "vratit")
    tool("vymenit", win(akt / "plan.txt"), code=1)
    assert tree(app) == before and running() == 1
    assert "v2" in (akt / "vynechane.txt").read_text()

    # 3. nová verze hned spadne / mlčí → zpátky stará a běží
    for kind, why in (("vadna", "hned skončila"), ("nema", "neohlásila")):
        app, akt, before = scene(kind)
        tool("vymenit", win(akt / "plan.txt"), code=1)
        result = (akt / "vysledek.txt").read_text(encoding="utf-8")
        assert "jak=vraceno" in result and why in result, result
        assert tree(app) == before and running() == 1, kind

    # 4. konektor se nepovede (neexistující Linux) → vrací se i aplikace
    app, akt, before = scene("dobra", "wsl=neni-takovy-linux\n")
    tool("vymenit", win(akt / "plan.txt"), code=1)
    assert tree(app) == before and running() == 1

    # 4b. konektor ve Windows (napodobený): po zkoušce se vymění, při chybě i na přání se vrací s číslem verze
    if shutil.which("py.exe") or shutil.which("python.exe"):
        said = base / "konektor.txt"
        fake = "import sys\nopen(%r,'a').write(sys.argv[1]+' '+' '.join(sys.argv[2:])+'|')\nsys.exit(%d)\n"
        home = base / "doma.py"
        home.write_text(fake % (win(said), 0))
        for code in (0, 1):
            said.unlink(missing_ok=True)
            app, akt, before = scene("dobra", "konektor_windows=%s\n" % win(home))
            (akt / "nova" / "connector").mkdir()
            (akt / "nova" / "connector" / "connect.py").write_text(fake % (win(said), code))
            tool("vymenit", win(akt / "plan.txt"), code=code)
            if not code:
                assert said.read_text() == "konektor-aktualizovat |", said.read_text()
                plan(app, akt, "vratit", "konektor_windows=%s\n" % win(home))
                tool("vymenit", win(akt / "plan.txt"), code=1)
            assert said.read_text() == "konektor-aktualizovat |konektor-vratit v2|", said.read_text()
            assert tree(app) == before and running() == 1
    else:
        print("vymena_check: konektor ve Windows přeskočen, není tu Python pro Windows")

    # 5. zamčený soubor (drží ho jiný program) → výměna se vzdá a vrátí, co stihla
    app, akt, before = scene("dobra")
    lock = subprocess.Popen([PS, "-NoProfile", "-Command", "$f=[IO.File]::Open('%s','Open','Read','Read');'ready';Start-Sleep 15" % win(app / "windows" / "en.txt")],
                            stdout=subprocess.PIPE, text=True)
    assert lock.stdout.readline().strip() == "ready"
    tool("vymenit", win(akt / "plan.txt"), code=1)
    assert "nejde přepsat" in (akt / "vysledek.txt").read_text(encoding="utf-8")
    lock.wait()
    assert tree(app) == before and running() == 1

    # 6. výpadek proudu uprostřed kopírování: Abyssa to po startu pozná a návrat dokončí
    app, akt, before = scene("dobra")
    stop()
    (akt / "zaloha" / "windows").mkdir(parents=True)
    shutil.copy(app / "windows" / "en.txt", akt / "zaloha" / "windows" / "en.txt")
    (app / "windows" / "en.txt").write_text("novy text")
    (akt / "denik.txt").write_text("faze=kopie\nverze=v2\nZ\twindows\\en.txt\n")
    assert tool("prerusena", win(akt)) == "True"
    plan(app, akt, "vratit")
    tool("vymenit", win(akt / "plan.txt"), code=1)
    assert tree(app) == before and tool("prerusena", win(akt)) == "False"
    stop()

    # 7. pořadí verzí a výběr vydání
    order = ["v0.5.0-alpha", "v0.5.0-alpha.9", "v0.5.0-alpha.10", "v0.5.0-beta", "v0.5.0", "v0.5.1-alpha", "v0.10.0"]
    for i, a in enumerate(order):
        for j, b in enumerate(order):
            assert int(tool("porovnej", a, b)) == (i > j) - (i < j), (a, b)

    def release(tag, sig=True, draft=False, host="https://github.com/Maremic/gothelper"):
        names = ["Gothelper-%s.zip" % tag, "Gothelper-%s.zip.sha256" % tag] + (["Gothelper-%s.zip.sig" % tag] if sig else [])
        return {"tag_name": tag, "draft": draft, "prerelease": "-" in tag,
                "assets": [{"name": n, "browser_download_url": host + "/releases/download/" + tag + "/" + n} for n in names]}
    listing = base / "releases.json"

    def pick(mine, pre, *releases):
        listing.write_text(json.dumps(releases))
        return tool("vyber", win(listing), mine, pre)
    good = release("v0.6.0-alpha")
    assert pick("v0.5.0-alpha", "ano", release("v0.5.5-alpha"), good, release("v0.4.0")) == "v0.6.0-alpha"
    assert pick("v0.5.0", "ne", good) == "-" and pick("v0.6.0-alpha", "ano", good) == "-"
    assert pick("v0.5.0-alpha", "ano", release("v0.7.0", sig=False), release("v0.8.0", draft=True), release("v0.9.0", host="https://example.com/x")) == "-"

    # 8. podpis: pravý projde; cizí klíč, změněný ZIP a vadný otisk ne
    archive = base / "Gothelper-v2.zip"

    def pack(label="v0.6.0-alpha", extra=None):
        with zipfile.ZipFile(archive, "w") as z:
            z.writestr("Abyssa/BUILD.txt", label + "\n" + "a" * 40 + "\npublic\n")
            z.writestr("Abyssa/windows/verze.txt", "x")
            z.writestr("Abyssa/windows/Abyssa.exe", "exe")
            z.writestr("Abyssa/connector/connect.py", "py")
            if extra:
                z.writestr(extra, "zlo")
    pack()

    def ssl(*args):
        return subprocess.run(["openssl", *map(str, args)], check=True, capture_output=True).stdout

    def key(name):   # veřejná polovina přes tools/podepsat_vydani.py: tak se dostane i do programu
        ssl("genrsa", "-out", base / name, "3072")
        (base / (name + ".xml")).write_text(podepsat_vydani.public_xml(base / name)[1])
    key("nas.pem"), key("cizi.pem")
    sums, sig = base / "zip.sha256", base / "zip.sig"
    sums.write_text(hashlib.sha256(archive.read_bytes()).hexdigest() + "  " + archive.name + "\n")
    ssl("dgst", "-sha256", "-sign", base / "nas.pem", "-out", sig, archive)
    verify = lambda name: tool("over", win(archive), win(sums), win(sig), win(base / (name + ".xml")))
    assert verify("nas.pem") == "ok" and "podpis" in verify("cizi.pem")
    # 9. rozbalení: označení placené kopie zůstane; jiná verze uvnitř a cesta ven neprojdou
    nova = base / "rozbaleno"
    assert tool("rozbal", win(archive), win(nova), "v0.6.0-alpha", "official") == "ok"
    assert (nova / "BUILD.txt").read_text().splitlines()[2] == "official" and "official" in (nova / "windows" / "verze.txt").read_text()
    assert json.loads((nova / "verze.json").read_text())["branch"] == "v0.6.0-alpha"
    assert "jinou verzi" in tool("rozbal", win(archive), win(nova), "v0.7.0", "public")
    pack(extra="Abyssa/../../zlo.txt")
    assert "cesta" in tool("rozbal", win(archive), win(nova), "v0.6.0-alpha", "public") and not (base.parent / "zlo.txt").exists()
    assert "sha256" in verify("nas.pem")
    sums.write_text(hashlib.sha256(archive.read_bytes()).hexdigest())
    assert "podpis" in verify("nas.pem")   # útočník umí přepsat ZIP i otisk, podpis ne

    # 10. ikona placené kopie
    ico(base / "cervena.ico", (200, 10, 20))
    shutil.copy(base / "stara.exe", base / "ikona.exe")
    assert tool("ikona", win(base / "ikona.exe"), win(base / "cervena.ico")) == "200,10,20"
    print("vymena_check: OK")
finally:
    stop()
    shutil.rmtree(base, ignore_errors=True)
