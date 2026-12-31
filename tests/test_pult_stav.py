"""Pult v prohlížeči pro Mac (connector/pult.py, pult_stav.py, pult_akce.py; docs/plan-mac.md část 4, quest:322).

Příklady v tests/pult-stav/ jsou společné: tentýž vstup a očekávané řádky ověřuje na Windows WebPultCheck.cs (tests/webovy_pult_check.py).
Zápis: soubory mostu s časem `cas` v sekundách proti „teď“; {ts-300} = ten čas jako číslo, {-300} = jako 14:05, {d-300} = i s datem.
Porovnávají se jen pole, která příklad uvádí, ale vždy počet a pořadí řádků. Zelený běh na macOS neznamená ověření na Macu."""
import http.client
import json
import os
from pathlib import Path
import re
import signal
import socket
import subprocess
import sys
import tempfile
import threading
import time
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "connector"))
import connect as c
import pult
import pult_akce
import pult_stav

PAGES = ROOT / "windows" / "webovy-pult"


def filled(value, now):
    """Doplní do příkladu časy."""
    if isinstance(value, list):
        return [filled(one, now) for one in value]
    if not isinstance(value, str):
        return value

    def moment(match):
        at = now + int(match.group(2))
        return str(at) if match.group(1) == "ts" else pult_stav.day_clock(at) if match.group(1) == "d" else pult_stav.clock(at)
    return re.sub(r"\{(ts|d|)(-?\d+)\}", moment, value)


def put(root, name, text, at):
    (root / name).write_text(text, encoding="utf-8")
    os.utime(root / name, (at, at))


class SharedExamples(unittest.TestCase):
    maxDiff = None

    def test_examples(self):
        examples = sorted((ROOT / "tests" / "pult-stav").glob("*.json"))
        self.assertGreaterEqual(len(examples), 4)
        for path in examples:
            example, now = json.loads(path.read_text(encoding="utf-8")), int(time.time()) // 60 * 60
            with self.subTest(path.name), tempfile.TemporaryDirectory() as temp:
                for name, file in example["soubory"].items():
                    put(Path(temp), name, filled(file["text"], now), now + file["cas"])
                state = pult_stav.page_state(Path(temp), now, busy=lambda s: s["key"] in example["pracuje"])
                for part, rows in (("ceka", state["waiting"]), ("session", state["sessions"])):
                    self.assertEqual([row["key"] for row in rows], [row["key"] for row in example[part]], part)
                    for row, wanted in zip(rows, example[part]):
                        self.assertEqual({name: row[name] for name in wanted}, {name: filled(value, now) for name, value in wanted.items()})


class Bridge(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root, self.now = Path(self.temp.name), time.time()

    def keys(self, **options):
        return {row["key"] for row in pult_stav.page_state(self.root, self.now, **options)["sessions"]}

    def test_dead_sessions_are_hidden(self):
        put(self.root, "session-ziva.txt", "idle\n\nx", self.now - 50000)
        put(self.root, "session-mrtva.txt", "idle\n\nx", self.now - 50000)
        put(self.root, "session-cerstva.txt", "idle\n\nx", self.now - 60)
        self.assertEqual(self.keys(alive=lambda key: key == "ziva"), {"ziva", "cerstva"})
        self.assertEqual(self.keys(started=self.now - 100), {"cerstva"})   # starší než start počítače

    def test_stall_settings_and_transcript(self):
        self.assertEqual(pult_stav.health_limits("# x\nzaseknuti = 5 # pozn.\nprikaz=0\n"), (5, 20))
        self.assertIsNone(pult_stav.health_limits("vypnuto"))
        log = self.root / "prepis.jsonl"
        put(self.root, "session-a.txt", "\n".join(["working", "think", "x", "", "", "", "", "", str(log)]), self.now - 3600)
        waiting = lambda **options: [row["key"] for row in pult_stav.page_state(self.root, self.now, **options)["waiting"]]
        self.assertEqual(waiting(busy=lambda s: True), ["a"])
        self.assertEqual(waiting(busy=lambda s: False), [])
        self.assertEqual(waiting(busy=lambda s: True, limits=None), [])
        put(self.root, "prepis.jsonl", "{}", self.now - 10)   # přepis roste, Claude tedy pracuje
        self.assertEqual(waiting(busy=lambda s: True), [])

    def test_branch(self):
        repo, tree = self.root / "repo", self.root / "strom"
        (repo / ".git" / "worktrees" / "strom").mkdir(parents=True)
        (repo / "src").mkdir()
        tree.mkdir()
        (repo / ".git" / "HEAD").write_text("ref: refs/heads/quest/a\n")
        (repo / ".git" / "worktrees" / "strom" / "HEAD").write_text("0123456789abcdef\n")
        (tree / ".git").write_text("gitdir: " + str(repo / ".git" / "worktrees" / "strom") + "\n")
        self.assertEqual(pult_stav.where({"place": "", "cwd": str(repo / "src"), "folder": "x"}), "repo ⎇ quest/a")
        self.assertEqual(pult_stav.where({"place": str(tree) + "|x|1", "cwd": str(repo), "folder": "x"}), "strom ⎇ 0123456 (bez větve)")

    def test_quests(self):
        quests = [(False, "2026-12-30 10:00", "otevřený https://example.com/a).", 7), (True, "", "hotový", 3), (True, "", "bez čísla", 0)]
        state = pult_stav.page_state(self.root, self.now, quests)
        self.assertEqual([(q["id"], q["url"]) for q in state["quests"]], [(7, "https://example.com/a")])
        self.assertEqual([q["id"] for q in state["questsDone"]], [3])

    def test_status_like_the_windows_app(self):
        pult.write_status(c, self.root, {"sessions": [{"state": "working"}, {"state": "waiting"}]})
        state = c.status(self.root)
        self.assertEqual((state["online"], state["pose"], state["active_agents"]), (True, "working", 1))
        self.assertEqual(len((self.root / "status.txt").read_text().splitlines()), 5)

    def test_put_away_until_something_changes(self):
        put(self.root, "session-a.txt", "waiting\n\nx\n\n1", self.now)
        watcher = pult.Watcher(c, self.root)
        watcher.away_path = self.root / "pult-odlozeno.txt"
        waiting = lambda one=watcher: [row["key"] for row in one.state()["waiting"]]
        self.assertFalse(watcher.put_away("a"))   # na stránce ještě nic není
        self.assertEqual(waiting(), ["a"])
        self.assertTrue(watcher.put_away("a"))
        self.assertEqual(waiting(), [])
        put(self.root, "session-a.txt", "waiting\n\nx\n\n2", self.now)   # nové zadání
        self.assertEqual(waiting(), ["a"])

    def test_features_of_the_windows_app_are_off(self):
        root = self.root / "bridge"
        root.mkdir()
        (self.root / "navazovani.txt").write_text("nova_session = provadet\n", encoding="utf-8")
        (self.root / "prevzeti.txt").write_text("rezim = provadet\n", encoding="utf-8")
        with patch.object(c.system, "MAC", True):
            self.assertEqual((c.continue_settings(root)[2], c.takeover_settings(root)["rezim"]), ("vypnuto", "vypnuto"))
            c.copy_connector(self.root / "cil")
        self.assertEqual({p.name for p in (self.root / "cil" / "webovy-pult").iterdir()}, {p.name for p in PAGES.iterdir()})   # i s překlady (slova-en.txt)
        self.assertEqual((self.root / "cil" / "webovy-pult" / "ikona-192.png").read_bytes(), (PAGES / "ikona-192.png").read_bytes())
        with patch.object(c.system, "MAC", False):
            self.assertEqual((c.continue_settings(root)[2], c.takeover_settings(root)["rezim"]), ("provadet", "provadet"))


class Door(unittest.TestCase):
    """Kdo smí dovnitř: skutečný server na volném portu."""
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.key_path = Path(self.temp.name) / "pult-klic"
        self.server = pult.Server(0, PAGES, self.key_path)
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        self.addCleanup(self.server.stop)

    def get(self, path, method="GET", **headers):
        link = http.client.HTTPConnection("127.0.0.1", self.server.port, timeout=10)
        self.addCleanup(link.close)
        link.request(method, path, headers={name.replace("_", "-"): value for name, value in headers.items()})
        return link.getresponse()

    def sign_in(self):
        answer = self.get("/?klic=" + pult.new_key(self.key_path))
        self.assertEqual((answer.status, answer.headers["Location"]), (303, "/"))
        cookie = answer.headers["Set-Cookie"]
        self.assertIn("HttpOnly; SameSite=Strict", cookie)
        return cookie.split(";")[0]

    def test_key_works_once(self):
        key = pult.new_key(self.key_path)
        self.assertEqual(self.key_path.stat().st_mode & 0o777, 0o600)
        self.assertEqual(self.get("/?klic=spatny").status, 403)
        self.assertEqual(self.get("/?klic=%C5%A1").status, 403)
        self.assertEqual(self.get("/?klic=" + key).status, 303)
        self.assertEqual(self.get("/?klic=" + key).status, 403)
        old = pult.new_key(self.key_path)
        os.utime(self.key_path, (time.time() - pult.KEY_SECONDS - 5,) * 2)
        self.assertEqual(self.get("/?klic=" + old).status, 403)

    def test_only_signed_in(self):
        for path in ("/", "/stav", "/udalosti", "/connect.py", "/../connect.py"):
            self.assertEqual(self.get(path).status, 403, path)
        self.assertEqual(self.get("/", Cookie=self.server.cookie + "=š".encode().decode("latin-1")).status, 403)
        cookie = self.sign_in()
        page = self.get("/", Cookie=cookie)
        self.assertEqual((page.status, page.read()), (200, (PAGES / "index.html").read_bytes()))
        self.assertIn("frame-ancestors 'none'", page.headers["Content-Security-Policy"])
        self.assertEqual(self.get("/../connect.py", Cookie=cookie).status, 404)
        for name in pult.FILES:
            if name != "index.html":
                self.assertEqual(self.get("/" + name).status, 200, name)

    def test_page_in_the_language_of_abyssa(self):
        self.assertEqual(self.get("/slova.txt").read(), (PAGES / "slova.txt").read_bytes())
        self.server.language, self.server.translate = "en", lambda text: "EN " + text
        self.assertEqual(self.get("/slova.txt").read(), (PAGES / "slova-en.txt").read_bytes())
        self.assertEqual(json.loads(self.get("/manifest.webmanifest").read())["lang"], "en")
        self.assertEqual(self.get("/app.js").read(), (PAGES / "app.js").read_bytes())
        self.assertEqual(self.get("/slova-en.txt").status, 403)   # vydávají se jen soubory ze seznamu
        self.assertTrue(self.get("/stav").read().decode().startswith("EN "))

    def test_foreign_host(self):
        cookie = self.sign_in()
        for host in ("example.com", "example.com:" + str(self.server.port), "127.0.0.1", ""):
            self.assertEqual(self.get("/stav", Cookie=cookie, Host=host).status, 403, host)
            self.assertEqual(self.get("/app.js", Host=host).status, 403, host)
        self.assertEqual(self.get("/stav", Cookie=cookie, Host="localhost:" + str(self.server.port)).status, 200)

    def post(self, data, cookie=None, **headers):
        host = "127.0.0.1:" + str(self.server.port)
        own = {"Cookie": cookie or "", "Host": host, "Origin": "http://" + host, "Sec-Fetch-Site": "same-origin", "X-Abyssa-Pult": "1",
               "Content-Type": "application/json"}
        own.update({name.replace("_", "-"): value for name, value in headers.items()})
        link = http.client.HTTPConnection("127.0.0.1", self.server.port, timeout=10)
        self.addCleanup(link.close)
        link.request("POST", "/akce", data if isinstance(data, bytes) else json.dumps(data).encode(),
                     {name: value for name, value in own.items() if value is not None})
        answer = link.getresponse()
        return answer.status, json.loads(answer.read()) if "json" in answer.headers["Content-Type"] else {}

    def test_who_may_act(self):
        root = Path(self.temp.name) / "bridge"
        root.mkdir()
        self.server.actions = pult_akce.Actions(c, root, pult.Watcher(c, root))
        quests, wish = root.parent / "questy.md", {"co": "quest", "text": "koupit mléko"}
        cookie = self.sign_in()
        port = str(self.server.port)
        for name, headers in {"bez cookie": {"Cookie": None}, "cizí adresa": {"Host": "example.com"}, "bez hlavičky": {"X_Abyssa_Pult": None},
                              "formulář": {"Content_Type": "text/plain"}, "cizí stránka": {"Sec_Fetch_Site": "cross-site"},
                              "jiný port": {"Origin": "http://127.0.0.1:1", "Sec_Fetch_Site": "same-site"},
                              "jiné jméno": {"Origin": "http://localhost:" + port}, "null": {"Origin": "null"}}.items():
            self.assertEqual(self.post(wish, **dict({"cookie": cookie}, **headers))[0], 403, name)
        self.assertFalse(quests.exists())
        self.assertEqual(self.post(wish, cookie), (200, {"ok": True, "zprava": "Zapsáno do questů."}))
        self.assertIn("quest:1 · koupit mléko", quests.read_text(encoding="utf-8"))
        self.assertEqual(self.post(b"[1]", cookie)[0], 400)
        self.assertEqual(self.post(b"\xff", cookie)[0], 400)
        self.assertEqual(self.post(b"x" * 20000, cookie)[0], 413)
        self.assertEqual(self.post({"co": "\ud800", "klic": 5}, cookie)[0], 409)   # neznámá akce, a nečitelný znak nesmí shodit záznam
        log = (root.parent / "webovy-pult-log.tsv").read_text(encoding="utf-8")
        self.assertTrue("akce quest" in log and "odmítnuto: Požadavek přišel z cizí stránky" in log)
        self.assertNotIn("mléko", log)
        codes = [self.post({"co": "quest-hotovo", "klic": "99"}, cookie)[0] for _ in range(pult_akce.PER_MINUTE)]
        self.assertEqual((codes[0], codes[-1], codes.count(409)), (409, 429, pult_akce.PER_MINUTE - 5))

    def test_live_changes(self):
        cookie = self.sign_in()
        self.server.publish('{"a":1}')
        self.assertEqual(self.get("/stav", Cookie=cookie).read(), b'{"a":1}')
        stream = self.get("/udalosti", Cookie=cookie)
        self.assertEqual((stream.readline(), stream.readline()), (b'data: {"a":1}\n', b"\n"))
        self.server.publish('{"a":2}')
        self.assertEqual(stream.readline(), b'data: {"a":2}\n')

    def test_listens_only_here(self):
        self.assertEqual(self.server.server_address[0], "127.0.0.1")


class Acts(unittest.TestCase):
    """Co se smí a co se opravdu stane. Pravidla odpovídají WebPultCheck.cs."""
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name) / "bridge"
        self.root.mkdir()
        self.acts = pult_akce.Actions(c, self.root, pult.Watcher(c, self.root))
        self.sent = []
        faked = patch.object(c, "deliver", lambda *args: self.sent.append(args))
        faked.start()
        self.addCleanup(faked.stop)

    def do(self, what, key="", text="", **more):
        return self.acts.run(dict({"co": what, "klic": key, "text": text}, **more))

    def card(self, key, *options, seconds=60):
        put(self.root, "ask-" + key + ".txt", "\n".join([str(int(time.time() + seconds)), "x", str(len(options)), *options, "Co s tím?"]), time.time())
        return self.root / ("answer-" + key + ".txt")

    def test_rules(self):
        perm = ["Povolit", "Povolit vždy", "Zamítnout"]
        refused = lambda *args: pult_akce.answer_refusal(*args) is not None
        self.assertTrue(refused(perm, True, "option", "Povolit", False))
        self.assertFalse(refused(perm, True, "option", "Povolit", True))
        self.assertTrue(refused(perm, True, "option", "Povolit vždy", True))
        self.assertFalse(refused(perm, True, "option", "Zamítnout", False))
        self.assertTrue(refused(perm, True, "option", "Smazat vše", True))
        self.assertFalse(refused(perm, True, "text", "dělej to jinak", False))
        self.assertTrue(refused(perm, True, "text", "  ", False))
        self.assertTrue(refused(perm, True, "text", "x" * 4001, False))
        self.assertFalse(refused(["Povolit", "Zamítnout"], False, "option", "Povolit", False))   # obyčejná otázka: jedno klepnutí
        for kind in ("terminal", "shot", "declined", ""):
            self.assertTrue(refused(perm, True, kind, "", True), kind)
        self.assertIsNone(pult_akce.message_refusal("ahoj"))
        for text in ("  ", "!rm -rf ~", " /clear", "x" * 4001):
            self.assertIsNotNone(pult_akce.message_refusal(text), text[:9])

    def test_answer(self):
        file = self.card("perma-1", "Povolit", "Zamítnout")
        self.assertFalse(self.do("odpoved", "perma-1", "Povolit", druh="option")[0])
        self.assertFalse(self.do("odpoved", "perma-1", "Povolit", druh="option", potvrzeno="true")[0])   # jen skutečné true
        self.assertFalse(file.exists())
        self.assertTrue(self.do("odpoved", "perma-1", "Povolit", druh="option", potvrzeno=True)[0])
        self.assertEqual(file.read_text(encoding="utf-8"), "option\nPovolit")
        self.assertFalse(self.do("odpoved", "perma-1", "Zamítnout", druh="option")[0])   # druhá odpověď první nepřepíše
        self.assertEqual(pult_stav.read_asks(self.root, time.time()), [])
        file = self.card("abc", "Ano", "Ne")
        self.assertTrue(self.do("odpoved", "abc", " jinak\na takhle ", druh="text")[0])
        self.assertEqual(file.read_text(encoding="utf-8"), "text\njinak\na takhle")
        self.assertFalse(self.do("odpoved", "../abc", "Ano", druh="option")[0])
        self.card("stara", "Ano", "Ne", seconds=-5)
        self.assertFalse(self.do("odpoved", "stara", "Ano", druh="option")[0])

    def test_permission_hook_gets_the_answer(self):
        """Celá cesta: hook Claude Code čeká na kartu, pult odpoví a hook povolení vypíše."""
        pult.write_status(c, self.root, {"sessions": []})
        env = dict(os.environ, HOME=self.temp.name, GOTHELPER_BRIDGE_DIR=str(self.root), PYTHONUTF8="1")
        env.pop("GOTHELPER_QUIET", None)
        hook = subprocess.Popen([sys.executable, str(ROOT / "connector" / "connect.py"), "hook", "PermissionRequest"], env=env, text=True,
                                encoding="utf-8", stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        try:
            hook.stdin.write(json.dumps({"session_id": "s1", "tool_name": "Bash", "tool_input": {"command": "ls"}, "cwd": self.temp.name}))
            hook.stdin.close()
            hook.stdin, until, asks = None, time.time() + 15, []
            while not asks and time.time() < until:
                time.sleep(0.05)
                asks = pult_stav.read_asks(self.root, time.time())
            self.assertEqual(asks[0]["options"], ["Povolit", "Zamítnout"])
            self.assertTrue(self.do("odpoved", asks[0]["key"], "Povolit", druh="option", potvrzeno=True)[0])
            out, errors = hook.communicate(timeout=15)
        finally:
            hook.kill()
        self.assertEqual(json.loads(out)["hookSpecificOutput"]["decision"], {"behavior": "allow"}, errors)

    def test_message_and_interrupt(self):
        put(self.root, "session-a.txt", "idle\n\nprojekt", time.time())
        put(self.root, "session-b.txt", "working\n\nprojekt", time.time())
        put(self.root, "session-c.txt", "waiting\n\nprojekt", time.time())
        self.assertEqual(self.do("zprava", "a", " ahoj "), (True, "Odesláno do „projekt“."))
        self.assertIn("až dokončí", self.do("zprava", "b", "ahoj")[1])
        for key, text in (("c", "ahoj"), ("neni", "ahoj"), ("a", "!ls")):
            self.assertFalse(self.do("zprava", key, text)[0], key)
        self.assertFalse(self.do("prerusit", "a")[0])
        self.assertTrue(self.do("prerusit", "b")[0])
        self.assertEqual(self.sent, [("a", "ahoj"), ("b", "ahoj"), ("b", pult_akce.STOP, "now")])
        with patch.object(c, "deliver", side_effect=c.Unclear("není jasné, jestli zpráva došla")):
            self.assertEqual(self.do("zprava", "a", "ahoj"), (False, "není jasné, jestli zpráva došla"))

    def test_quests(self):
        path = self.root.parent / "questy.md"
        path.write_bytes("- [ ] 2026-12-30 10:00 · quest:1 · první [ ] x\r\n- [ ] quest:12 · druhý\r\n".encode())
        self.assertTrue(self.do("quest-hotovo", "1")[0])
        self.assertEqual(path.read_bytes().decode(), "- [x] 2026-12-30 10:00 · quest:1 · první [ ] x\r\n- [ ] quest:12 · druhý\r\n")
        self.assertFalse(self.do("quest-hotovo", "1")[0])
        self.assertTrue(self.do("quest-vratit", "1")[0])
        self.assertFalse(self.do("quest-hotovo", "")[0])
        self.assertTrue(self.do("quest", text="dva\nřádky")[0])
        self.assertIn("quest:13 · dva řádky", path.read_text(encoding="utf-8"))
        self.assertFalse(self.do("quest", text=" \n ")[0])
        self.assertFalse(self.do("quest", text="x" * 1001)[0])


class Command(unittest.TestCase):
    """Celý příkaz `connect.py pult` v prázdné domovské složce."""
    def test_run_second_page_and_stop(self):
        with tempfile.TemporaryDirectory() as temp:
            home, root = Path(temp).resolve(), Path(temp).resolve() / "gothelper" / "bridge"
            root.mkdir(parents=True)
            with socket.socket() as free:
                free.bind(("127.0.0.1", 0))
                port = str(free.getsockname()[1])
            env = dict(os.environ, HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root), PYTHONUTF8="1")
            command = [sys.executable, str(ROOT / "connector" / "connect.py"), "pult", "--port", port, "--bez-prohlizece"]
            put(root, "session-a.txt", "waiting\n\nprojekt\n\n\n\n\n\n\nZkouška", time.time())
            put(root, "done-1.txt", "done", time.time())
            put(root.parent, "questy.md", "- [ ] 2026-12-30 10:00 · quest:1 · koupit mléko\n", time.time())
            # Session, která běžela dřív než pult, a most o ní neví. Její proces tu hraje tenhle test.
            live = {"pid": os.getpid(), "sessionId": "0f0e0d0c-1111-4222-8333-444455556666", "cwd": str(home), "status": "idle", "name": "Běžela dřív",
                    "kind": "interactive", "entrypoint": "cli", "startedAt": int(time.time() * 1000)}
            if not c.system.MAC:
                live["procStart"] = c.process_identity(os.getpid())[1]
            (home / ".claude" / "sessions").mkdir(parents=True)
            put(home / ".claude" / "sessions", str(os.getpid()) + ".json", json.dumps(live), time.time())
            for name in ("CLAUDE_CONFIG_DIR", "GOTHELPER_QUIET"):
                env.pop(name, None)
            running = subprocess.Popen(command, env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, encoding="utf-8")
            try:
                first = running.stdout.readline().split()[-1]
                self.assertTrue(first.startswith("http://127.0.0.1:" + port + "/?klic="), first)
                again = subprocess.run(command, env=env, capture_output=True, text=True, encoding="utf-8", timeout=30)
                self.assertEqual(again.returncode, 0, again.stderr)
                second = again.stdout.split()[1]
                self.assertNotEqual(first, second)
                link = http.client.HTTPConnection("127.0.0.1", int(port), timeout=10)
                link.request("GET", second.partition(port)[2])
                answer = link.getresponse()
                answer.read()
                cookie = answer.headers["Set-Cookie"].split(";")[0]
                link.request("GET", "/stav", headers={"Cookie": cookie})   # napoprvé: stránka nesmí začít prázdná
                state = json.loads(link.getresponse().read())
                self.assertIn("Běžela dřív", [row["name"] for row in state.get("sessions", [])])
                self.assertEqual((state["waiting"][0]["name"], state["quests"][0]["text"]), ("Zkouška", "koupit mléko"))
                self.assertFalse((root / "done-1.txt").exists())
                self.assertTrue(c.status(root)["online"])
                link.request("POST", "/akce", json.dumps({"co": "quest-hotovo", "klic": "1"}),
                             {"Cookie": cookie, "X-Abyssa-Pult": "1", "Content-Type": "application/json"})
                self.assertTrue(json.loads(link.getresponse().read())["ok"])
                self.assertIn("- [x]", (root.parent / "questy.md").read_text(encoding="utf-8"))
            finally:
                running.send_signal(signal.SIGTERM)
                out, errors = running.communicate(timeout=20)
            self.assertEqual((running.returncode, errors), (0, ""), out)
            self.assertFalse((root / "status.txt").exists())
            self.assertFalse((home / ".gothelper" / "pult-klic").exists())


if __name__ == "__main__":
    unittest.main()
