"""Portable release checks. No real Claude account, WSL or Windows app required."""
import hashlib
import io
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
import zipfile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT / "connector"))
sys.path.insert(0,str(ROOT / "tools"))
import connect as c
import package_abyssa as pkg


class Pilot(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.home = Path(tmp.name).resolve()
        self.project = self.home/"demo"
        self.project.mkdir()
        self.bridge = self.home/"local"/"bridge"
        self.bridge.mkdir(parents=True)
        self.addCleanup(os.chdir, Path.cwd())
        os.chdir(self.project)
        for mock in (patch.object(Path,"home",return_value=self.home), patch("sys.stdout",io.StringIO()),
                     patch.object(c,"shared",return_value=self.bridge),patch.object(c,"write_stamp"),patch.object(c.shutil,"which",return_value="claude")):
            mock.start()
            self.addCleanup(mock.stop)

    def test_project_trial_preserves_skills_and_existing_settings(self):
        local = self.project/".claude"/"settings.local.json"
        local.parent.mkdir()
        config = {"statusLine":{"type":"command","command":"mine"},"env":{"PILOT":"test"}}
        local.write_text(json.dumps(config))
        with patch.object(c.subprocess,"run",return_value=subprocess.CompletedProcess([],0)) as run:
            for _ in range(2):
                c.install(self.bridge,skills=False)
            self.assertIn("local",run.call_args.args[0])
        settings = json.loads(local.read_text(encoding="utf-8"))
        self.assertEqual(settings["statusLine"],config["statusLine"])
        self.assertEqual(settings["env"],config["env"])
        self.assertEqual(len(settings["hooks"]["SessionStart"]),1)
        self.assertFalse((self.home/".claude").exists())
        self.assertTrue((self.home/".gothelper"/"worker_store.py").is_file())
        self.assertFalse(c.state_dir().exists())

    def test_report_does_not_repeat_input_or_errors(self):
        with patch.object(c,"shared",return_value=self.bridge), patch.object(
                c,"status",side_effect=ValueError("private-project")), patch(
                "sys.stdout",io.StringIO()) as out:
            c.pilot_report()
        report = json.loads(out.getvalue())
        self.assertEqual(report["bridge_online"],"unknown")
        self.assertEqual(report["storage"],"files")
        self.assertNotIn("private-project",out.getvalue())
        self.assertNotIn(str(self.home),out.getvalue())
        self.assertFalse(c.state_dir().exists())

    def test_skill_backup(self):
        path = self.home/".claude/skills/koordinator/SKILL.md"
        path.parent.mkdir(parents=True)
        path.write_bytes(b"my previous skill\r\n")
        c.install_skills()
        c.install_skills()
        saved, = (self.home/".gothelper/skill-backups").glob("*/koordinator.md")
        self.assertEqual(saved.read_bytes(), b"my previous skill\r\n")
        self.assertEqual(path.read_text(encoding="utf-8"),(ROOT/"connector/skills/koordinator/SKILL.md").read_text(encoding="utf-8"))

    def test_setup_prompt_through_shared_bridge(self):
        message = "Zavolej nástroj mcp__gothelper__status a odpověz jen OK. Test Abyssy 4d46d26a93"
        env = dict(os.environ, HOME=str(self.home), USERPROFILE=str(self.home),
                   GOTHELPER_BRIDGE_DIR=str(self.bridge), GOTHELPER_QUIET="", PYTHONUTF8="1")
        def submit(text):
            subprocess.run([sys.executable, str(ROOT/"connector"/"connect.py"), "hook", "UserPromptSubmit"],
                           env=env, input=json.dumps(dict(prompt=text, session_id="demo", cwd=str(self.project))),
                           capture_output=True, text=True, check=True, timeout=15)
        submit("offline")
        self.assertFalse(list(self.bridge.glob("session-*.txt")))
        (self.bridge/"status.txt").write_text("0\n0\n0\nidle\n0\n")
        submit(message)
        session, = self.bridge.glob("session-*.txt")
        lines = c.session_lines(session)
        self.assertEqual(lines[3],message)
        self.assertEqual(lines[5],str(self.project))

    def test_setup_menu_matches_packaged_guides(self):
        label = "První nastavení a připojení…"
        for name in ("windows/DesktopTidy.cs","windows/Terminals.cs","START-HERE.cs.md",
                     "docs/instalace.md","connector/konektory-katalog.md","connector/README.md",
                     "connector/skills/gothelper-nastaveni/SKILL.md"):
            self.assertIn(label,(ROOT/name).read_text(encoding="utf-8"),name)
        # Anglický návod musí jmenovat položku přesně tak, jak ji ukáže anglická nabídka.
        words = (ROOT/"windows/lang/en/setup.txt").read_text(encoding="utf-8")
        english = next(l.split("\t")[1] for l in words.splitlines() if l.startswith(label+"\t"))
        self.assertIn(english,(ROOT/"START-HERE.md").read_text(encoding="utf-8"))

    def test_colleague_defaults(self):
        # Kolega nemá přístup na produ: hlídač chyb z produ musí být po instalaci vypnutý (soubor i parser bez řádku rezim).
        prod = (ROOT/"windows"/"ProdWatch.cs").read_text(encoding="utf-8")
        self.assertIn('"rezim = vypnuto\\r\\n"', prod)
        self.assertIn('string mode="vypnuto"', prod)
        # Pokyny pro Clauda (ne komentáře) nesmí jmenovat správce – u kolegy by mluvily o cizím člověku.
        src = (ROOT/"connector"/"connect.py").read_text(encoding="utf-8")
        # Celé hledání jmen (i v komentářích, podle soukromého seznamu vzorů) dělá tests/no_name_check.py; tady jen
        # pokyn z dob, kdy v něm bylo jméno správce natvrdo: oslovení se bere z user_name().
        self.assertIn("ať ho uživatel zadá sám", src)

    def test_uninstall_keeps_foreign_settings(self):
        local = self.project/".claude"/"settings.local.json"
        local.parent.mkdir()
        mine = {"hooks":[{"type":"command","command":"my-hook"}]}
        local.write_text(json.dumps({"env":{"PILOT":"test"},"hooks":{"Stop":[mine]}}))
        with patch.object(c.subprocess,"run",return_value=subprocess.CompletedProcess([],0,"","")) as run:
            c.install(self.bridge,skills=False)
            self.assertIn("gothelper",local.read_text(encoding="utf-8"))
            for _ in range(2):   # podruhé už není co odebrat – nesmí spadnout ani nic rozbít
                c.uninstall()
            self.assertEqual(run.call_args.args[0][1:],["mcp","remove","--scope","local","gothelper"])
        self.assertEqual(json.loads(local.read_text(encoding="utf-8")),{"env":{"PILOT":"test"},"hooks":{"Stop":[mine]}})
        self.assertTrue((self.home/".gothelper"/"connect.py").is_file())

    def test_everything_the_app_loads_is_packed(self):
        # 22. 12. 2026: webový pult (windows/webovy-pult) v ZIPu chyběl, protože ho seznam balíčku neznal. Každá podsložka
        # windows/ s daty aplikace musí být v balíčku celá – nová složka bez vzoru v package_abyssa.py tady spadne.
        tracked = subprocess.check_output(["git","ls-files"],cwd=ROOT,text=True).splitlines()
        packed = set(pkg.selection(tracked))
        data = {n for n in tracked if re.match(r"(?:windows|connector)/[^/]+/",n)}
        self.assertTrue(any(n.startswith("windows/webovy-pult/") for n in data))
        self.assertEqual(data - packed,set())

    def test_missing_guide_fails(self):
        with self.assertRaisesRegex(ValueError,"START-HERE"):
            pkg.selection(pkg.FIXED - {"START-HERE.md"})

    def test_clean_zip_from_fixture(self):
        repo = self.project
        for name in pkg.FIXED | {"skins/tech/skin.txt","windows/lang/en.txt","windows/shelf.png",
                                 "connector/bridge-path.txt","windows/Smoke.exe","connector/.env",
                                 "connector/state-v1/workers.sqlite3","windows/bridge/session-test.txt"}:
            target = repo/name
            target.parent.mkdir(exist_ok=True,parents=True)
            if name in pkg.FIXED and (ROOT/name).is_file():
                shutil.copyfile(ROOT/name,target)
            else:
                target.write_bytes(b"fixture")
        for args in (["init","-q"],["add","."],["-c","user.name=Test","-c","user.email=test@example.com","commit","-qm","fixture"]):
            subprocess.run(["git",*args],check=True)
        (repo/"windows"/"Abyssa.exe").write_bytes(b"placeholder for Windows build")
        (repo/"windows"/"private.png").write_bytes(b"local screenshot")
        public = {"skins/tech/skin.txt","windows/lang/en.txt","windows/shelf.png","windows/Abyssa.exe","windows/verze.txt","BUILD.txt"}
        archive = pkg.build(repo, "pilot-123")
        self.assertEqual(archive.name, "Gothelper-pilot-123.zip")
        self.assertEqual(archive.with_suffix(".zip.sha256").read_bytes(),
                         (hashlib.sha256(archive.read_bytes()).hexdigest()+"  "+archive.name+"\n").encode())
        with zipfile.ZipFile(archive) as z:
            self.assertEqual(set(z.namelist()), {"Abyssa/"+n for n in pkg.FIXED | public})
            # Apache-2.0: licence a NOTICE jdou s každou kopií programu, licence prémiové grafiky taky.
            for name in ("LICENSE","NOTICE","LICENSE-ART.md"):
                self.assertEqual(z.read("Abyssa/"+name), (ROOT/name).read_bytes())
            self.assertIn(b"public", z.read("Abyssa/BUILD.txt"))
        # Oficiální sestavení: navíc Abyssa a prémiové skiny ze složky mimo repo (stejné cesty jako v repu).
        premium = self.home/"premium"
        for name in ("windows/abyssa.png","windows/abyssa.ico","skins/rytir/skin.txt","skins/rytir/idle.png",
                     "skins/sweet-daymares/skin.txt","wallpapers/rytir/single.jpg","wallpapers/abyssa/single.jpg","art/abyssa-illustration.png","notes.txt"):
            (premium/name).parent.mkdir(parents=True,exist_ok=True)
            (premium/name).write_bytes(b"premium")
        official = pkg.build(repo, "pilot-123", premium)
        self.assertEqual(official.name, "Gothelper-pilot-123-official.zip")
        with zipfile.ZipFile(official) as z:
            # Zamčené postavy (rytíř) do ZIPu nejdou, ani s tapetou (premium_art.LOCKED_SKINS).
            # art/ (velké zdroje) a cizí soubory do ZIPu nejdou, jen to, co aplikace načítá.
            self.assertEqual(set(z.namelist()), {"Abyssa/"+n for n in pkg.FIXED | public |
                {"windows/abyssa.png","windows/abyssa.ico","skins/sweet-daymares/skin.txt","wallpapers/abyssa/single.jpg"}})
            self.assertIn(b"official", z.read("Abyssa/BUILD.txt"))
        (premium/"windows"/"abyssa.png").unlink()
        with self.assertRaisesRegex(ValueError,"abyssa.png"):
            pkg.build(repo, "pilot-123", premium)
        with self.assertRaisesRegex(ValueError,"not found"):
            pkg.build(repo, "pilot-123", self.home/"missing")
        # Prémiový soubor omylem v gitu → veřejné sestavení odmítne.
        (repo/"skins"/"rytir").mkdir(parents=True)
        (repo/"skins"/"rytir"/"skin.txt").write_bytes(b"leak")
        subprocess.run(["git","add","-f","skins/rytir/skin.txt"],check=True)
        subprocess.run(["git","-c","user.name=Test","-c","user.email=test@example.com","commit","-qm","leak"],check=True)
        with self.assertRaisesRegex(ValueError,"Premium art"):
            pkg.build(repo, "leak")
        subprocess.run(["git","rm","-q","skins/rytir/skin.txt"],check=True)
        subprocess.run(["git","-c","user.name=Test","-c","user.email=test@example.com","commit","-qm","unleak"],check=True)
        (repo/"connector"/"connect.py").write_text("local changes")
        with self.assertRaisesRegex(ValueError,"HEAD"):
            pkg.build(repo,"modified")
