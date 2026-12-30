"""Pult v prohlížeči pro Mac (connector/pult.py, connector/pult_stav.py; docs/plan-mac.md část 4, quest:322).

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

    def test_read_only_status(self):
        pult.write_status(c, self.root, {"sessions": [{"state": "working"}, {"state": "waiting"}]})
        state = c.status(self.root)
        self.assertEqual((state["online"], state["read_only"], state["pose"], state["active_agents"]), (True, True, "working", 1))
        text, failed = c.ask(self.root, {"question": "Sloučit to?", "options": ["Ano", "Ne"]}, state, 1)
        self.assertTrue(failed and "terminálu" in text)   # nečeká čtvrt hodiny na odpověď, kterou nemá kdo dát
        self.assertEqual(list(self.root.glob("ask-*")), [])
        (self.root / "status.txt").write_text("0\n0\n0\navailable\n0")   # takhle píše aplikace pro Windows
        self.assertNotIn("read_only", c.status(self.root))

    def test_features_of_the_windows_app_are_off(self):
        root = self.root / "bridge"
        root.mkdir()
        (self.root / "navazovani.txt").write_text("nova_session = provadet\n", encoding="utf-8")
        (self.root / "prevzeti.txt").write_text("rezim = provadet\n", encoding="utf-8")
        with patch.object(c.system, "MAC", True):
            self.assertEqual((c.continue_settings(root)[2], c.takeover_settings(root)["rezim"]), ("vypnuto", "vypnuto"))
            c.copy_connector(self.root / "cil")
        self.assertEqual({p.name for p in (self.root / "cil" / "webovy-pult").iterdir()}, set(pult.FILES))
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

    def test_foreign_host(self):
        cookie = self.sign_in()
        for host in ("example.com", "example.com:" + str(self.server.port), "127.0.0.1", ""):
            self.assertEqual(self.get("/stav", Cookie=cookie, Host=host).status, 403, host)
            self.assertEqual(self.get("/app.js", Host=host).status, 403, host)
        self.assertEqual(self.get("/stav", Cookie=cookie, Host="localhost:" + str(self.server.port)).status, 200)

    def test_read_only(self):
        self.assertEqual(self.get("/akce", "POST").status, 403)
        answer = self.get("/akce", "POST", Cookie=self.sign_in())
        self.assertEqual((answer.status, json.loads(answer.read())["ok"]), (403, False))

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
                cookie, state, until = answer.headers["Set-Cookie"].split(";")[0], {}, time.time() + 15
                while not state.get("waiting") and time.time() < until:
                    link.request("GET", "/stav", headers={"Cookie": cookie})
                    state = json.loads(link.getresponse().read())
                    time.sleep(0.1)
                self.assertEqual((state["waiting"][0]["name"], state["quests"][0]["text"]), ("Zkouška", "koupit mléko"))
                self.assertFalse((root / "done-1.txt").exists())
                self.assertTrue(c.status(root)["read_only"])
            finally:
                running.send_signal(signal.SIGTERM)
                out, errors = running.communicate(timeout=20)
            self.assertEqual((running.returncode, errors), (0, ""), out)
            self.assertFalse((root / "status.txt").exists())
            self.assertFalse((home / ".gothelper" / "pult-klic").exists())


if __name__ == "__main__":
    unittest.main()
