"""Vazby konektoru na systém (connector/system.py) a konektor na macOS (docs/plan-mac.md, quest:322).

Skutečná část běží na každém systému, v GitHub Actions i na macOS. Simulovaná část podstrčí výpisy příkazů, jaké dává macOS,
takže chybu v rozboru chytí i Linux. Ani zelený běh na macOS neznamená, že to funguje se skutečným Claude Code."""
import io
import json
import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "connector"))
import connect as c
import system

SESSION = "00000000-0000-4000-8000-0000000003aa"
PS = """    1     0 Ss   Tue Dec 29 08:00:01 2026 /sbin/launchd
  501     1 S    Wed Dec 30 09:05:07 2026 /Applications/My App.app/Contents/MacOS/My App --flag
  777   501 Z    Wed Dec  3 09:05:07 2026 (claude)
"""


def macos(ps=PS):
    """Podstrčí odpovědi příkazů macOS a vyprázdní zapamatovaný výpis."""
    def command(name, *args):
        if name.endswith("ps"):
            return ps
        return {"kern.bootsessionuuid": "ABCD-1\n", "kern.boottime": "{ sec = 1798531200, usec = 5 } Tue Dec 29 08:00:00 2026\n"}[args[-1]]
    return patch.multiple(system, MAC=True, _command=command, _snapshot=(None, {}), process_exists=lambda pid: int(pid) in (1, 501, 777))


class RealSystem(unittest.TestCase):
    def test_own_process(self):
        parent, began = system.process_identity(os.getpid())
        self.assertEqual(parent, os.getppid())
        self.assertEqual(began, system.process_identity(os.getpid())[1])
        self.assertTrue(system.process_exists(os.getpid()))
        self.assertTrue(any("python" in word.lower() or "test" in word for word in system.process_words(os.getpid(), "cmdline")))

    def test_new_and_finished_process(self):
        system.process_identity(os.getpid())   # výpis je starší než potomek, přesto se musí najít
        child = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(60)"])
        try:
            self.assertEqual(system.process_identity(child.pid)[0], os.getpid())
        finally:
            child.send_signal(signal.SIGKILL)
            child.wait()
        self.assertFalse(system.process_exists(child.pid))
        time.sleep(system.SNAPSHOT_SECONDS + 0.1)
        with self.assertRaises((ProcessLookupError, FileNotFoundError)):
            system.process_identity(child.pid)

    def test_boot(self):
        self.assertTrue(system.boot_identity())
        self.assertEqual(system.boot_identity(), system.boot_identity())
        self.assertLess(system.boot_time(), time.time())
        self.assertGreater(system.boot_time(), time.time() - 5 * 365 * 86400)


class MacOutput(unittest.TestCase):
    def test_process_list(self):
        with macos():
            self.assertEqual(system.process_identity(501), (1, 1798621507))
            self.assertEqual(system.process_words(501, "cmdline")[-1], "--flag")
            self.assertEqual(system.process_words(501, "environ"), [])
            for gone in (777, 4242):   # skončený proces, který rodič ještě neuklidil, a číslo, které nikdo nemá
                with self.assertRaises(ProcessLookupError):
                    system.process_identity(gone)
            self.assertEqual((system.boot_identity(), system.boot_time()), ("ABCD-1", 1798531200.0))

    def test_failing_command_is_not_a_dead_process(self):
        with patch.object(system, "MAC", True), patch.object(system, "_snapshot", (None, {})), \
                patch.object(system.subprocess, "run", side_effect=FileNotFoundError("ps")):
            with self.assertRaises(OSError) as caught:
                system.process_identity(os.getpid())
            self.assertNotIsInstance(caught.exception, (FileNotFoundError, ProcessLookupError))
            self.assertTrue(c.entry_alive({"pid": os.getpid(), "procStart": "cokoli"}))

    def test_unknown_start_format_keeps_the_session(self):
        began = 1798621507
        with macos():
            self.assertTrue(system.same_process({"procStart": str(began)}, began))
            self.assertIsNone(system.same_process({"procStart": "Wed Dec 30 10:05:07 2026", "updatedAt": (began + 9) * 1000}, began))
            self.assertIsNone(system.same_process({}, began))
            self.assertIs(system.same_process({"procStart": "x", "updatedAt": (began - 3600) * 1000}, began), False)
            self.assertTrue(c.entry_alive({"pid": 501, "procStart": "neznámý tvar", "updatedAt": (began + 9) * 1000}))
            self.assertFalse(c.entry_alive({"pid": 501, "updatedAt": (began - 3600) * 1000}))   # číslo už má jiný program
            self.assertFalse(c.entry_alive({"pid": 777}))
            self.assertFalse(c.entry_alive({"pid": 4242}))

    def test_other_systems_compare_exactly(self):
        with patch.object(system, "MAC", False):
            self.assertIs(system.same_process({"procStart": "5"}, 5), True)
            self.assertIs(system.same_process({"procStart": "5"}, 6), False)
            self.assertIsNone(system.same_process({}, 6))

    def test_shape_hides_the_value(self):
        self.assertEqual(system.shape("Wed Dec 30 19:05"), "str:Aaa Aaa 99 99:99")
        self.assertEqual(system.shape(123456), "int:999999")
        self.assertEqual(system.shape(None), "missing")

    def test_bridge_and_tools(self):
        with patch.dict(os.environ), patch.object(system, "MAC", True), patch.object(c, "BASE", Path("/neni")):
            os.environ.pop("GOTHELPER_BRIDGE_DIR", None)
            self.assertEqual(c.shared(), Path.home() / "Library" / "Application Support" / "Gothelper" / "bridge")
            names = {tool["name"] for tool in c.offered_tools()}
            self.assertEqual(names, c.MAC_TOOLS)
            self.assertFalse(names & {"windows", "screen", "screenshot", "click", "file"})
        with patch.object(system, "MAC", False):
            self.assertIn("screen", {tool["name"] for tool in c.offered_tools()})


class Installed(unittest.TestCase):
    """Celá cesta v prázdné domovské složce s náhradním příkazem claude: instalace, hook, výpis session, odinstalace."""
    def test_install_hook_list_uninstall(self):
        with tempfile.TemporaryDirectory() as temp:
            home, tools = Path(temp).resolve() / "home", Path(temp) / "bin"
            home.mkdir()
            tools.mkdir()
            (tools / "claude").write_text("#!/bin/sh\nexit 0\n")
            (tools / "claude").chmod(0o755)
            env = dict(os.environ, HOME=str(home), PATH=str(tools) + ":/usr/bin:/bin", PYTHONUTF8="1")
            for name in ("GOTHELPER_BRIDGE_DIR", "CLAUDE_CONFIG_DIR", "TMUX", "TMUX_PANE", "GOTHELPER_START"):
                env.pop(name, None)
            if not system.MAC:
                env["GOTHELPER_BRIDGE_DIR"] = str(home / "most")

            def run(script, *args, text=""):
                done = subprocess.run([sys.executable, str(script), *args], env=env, cwd=home, input=text, capture_output=True, text=True, encoding="utf-8", timeout=60)
                self.assertEqual(done.returncode, 0, done.stderr)
                return done.stdout

            run(ROOT / "connector" / "connect.py", "install", "--global")
            installed = home / ".gothelper" / "connect.py"
            self.assertTrue((home / ".gothelper" / "system.py").is_file())
            self.assertIn("SessionStart", json.loads((home / ".claude" / "settings.json").read_text(encoding="utf-8"))["hooks"])
            self.assertIn("neběží", run(installed, "stav"))
            sessions = home / ".claude" / "sessions"
            sessions.mkdir()
            began = system.process_identity(os.getpid())[1]
            card = {"pid": os.getpid(), "sessionId": SESSION, "procStart": str(began), "status": "waiting", "name": "Zkouška",
                    "cwd": str(home), "kind": "interactive", "entrypoint": "cli", "startedAt": int(time.time() * 1000)}
            (sessions / (str(os.getpid()) + ".json")).write_text(json.dumps(card), encoding="utf-8")
            self.assertRegex(run(installed, "stav"), "čeká na tebe · Zkouška")
            report = json.loads(run(installed, "pilot-report"))
            self.assertEqual((report["running_sessions"], report["process_list"], report["boot_time"]), (1, True, True))
            self.assertNotIn("Zkouška", json.dumps(report, ensure_ascii=False))
            began = time.monotonic()
            hook = json.dumps({"session_id": SESSION, "cwd": str(home), "source": "startup", "prompt": "ahoj"})
            for event in ("SessionStart", "UserPromptSubmit", "Stop", "SessionEnd"):
                run(installed, "hook", event, text=hook)
            self.assertLess(time.monotonic() - began, 20)   # každý hook má v Claude Code limit 5 s
            run(installed, "uninstall", "--global")
            self.assertNotIn("connect.py", (home / ".claude" / "settings.json").read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
