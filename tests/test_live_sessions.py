"""Recovery on Linux with real /proc metadata and a temporary Claude registry."""
from contextlib import redirect_stdout
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "connector"))
import connect as c
import worker_store as ws


@unittest.skipUnless(sys.platform.startswith("linux"), "Linux /proc")
class Recovery(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        home = Path(tmp.name)
        self.root = home / "bridge"
        self.root.mkdir()
        self.account = home / ".claude"
        self.registry = self.account / "sessions"
        self.registry.mkdir(parents=True)
        for mock in (patch.object(Path, "home", return_value=home),
                     patch.dict(os.environ, HOME=str(home), WSL_DISTRO_NAME="test",
                                CLAUDE_CONFIG_DIR=str(self.account), GOTHELPER_QUIET="")):
            mock.start()
            self.addCleanup(mock.stop)
        self.session = "live-abc"
        self.key = ws.key(self.session)
        self.path = self.root / ("session-" + self.key + ".txt")
        self.entry = self.registry / (str(os.getpid()) + ".json")
        self.register(self.session)
        self.scroll = "\n".join(["working","read","repo","PRIVATE","1","/repo",self.session,
                                 "test","","PRIVATE TITLE","",str(self.account)])
        with redirect_stdout(io.StringIO()):
            c.db_command(self.root, "db-init")
        self.store = c.worker_db(self.root)
        # This process is the actual parent of the hook.
        code = "import connect,sys; from pathlib import Path; connect.publish_session(Path(sys.argv[1]),sys.stdin.read())"
        subprocess.run([sys.executable,"-c",code,str(self.path)],cwd=c.BASE,
                       input=self.scroll,text=True,check=True)
        self.assertEqual(len(self.rows()), 1)

    def register(self, session):
        self.entry.write_text(json.dumps(dict(pid=os.getpid(), sessionId=session)))

    def rows(self):
        return ws.live_rows(self.store,"test")

    def refresh(self):
        with redirect_stdout(io.StringIO()):
            c.db_command(self.root,"db-refresh")

    def test_refresh_preserves_lease_and_excludes_prompt(self):
        row, = self.rows()
        self.assertNotIn("PRIVATE",row["scroll"])
        self.path.unlink()
        self.assertTrue(c.claim_alive(self.root,self.key[:8]))
        self.refresh()
        self.assertAlmostEqual(self.path.stat().st_mtime,row["stamp"],places=4)
        self.assertEqual(c.session_lines(self.path)[6],self.session)
        self.assertNotIn("PRIVATE",self.path.read_text())
        self.path.write_text("newer")
        self.refresh()
        self.assertEqual(self.path.read_text(),"newer")

    def test_reused_pid_and_reboot(self):
        self.path.unlink()
        with patch.object(c,"process_identity",return_value=(0,-1)):
            self.assertFalse(c.claim_alive(self.root,self.key[:8]))
            self.refresh()
        self.assertFalse(self.path.exists())
        self.assertFalse(self.rows())

    def test_boot_change_removes_owned_projection(self):
        with patch.object(c,"boot_identity",return_value="another"):
            self.refresh()
        self.assertFalse(self.path.exists())
        self.assertFalse(self.rows())

    def test_clear_same_pid(self):
        self.register("another-session")
        self.assertFalse(c.claim_alive(self.root,self.key[:8]))
        self.refresh()
        self.assertFalse(self.path.exists())
        self.assertFalse(c.claim_alive(self.root,self.key[:8]))

    def test_missing_registry_and_foreign_profile(self):
        self.path.unlink()
        self.entry.unlink()
        self.refresh()
        self.assertFalse(self.path.exists())
        self.register(self.session)
        for env in (dict(CLAUDE_CONFIG_DIR="/other"),dict(WSL_DISTRO_NAME="other")):
            with patch.dict(os.environ,env):
                self.refresh()
                self.assertFalse(self.path.exists())
        self.refresh()
        self.assertTrue(self.path.exists())

    def test_end_and_opt_out(self):
        c.retire_session(self.root,self.path)
        self.refresh()
        self.assertFalse(self.path.exists())
        self.assertFalse(self.rows())

    def test_disabled_logging(self):
        self.path.unlink()
        (self.root.parent/"udalosti.txt").write_text("zapisovat = ne")
        self.refresh()
        self.assertFalse(self.path.exists())
        self.assertFalse(self.rows())

    def test_sweep_online_only(self):
        self.path.unlink()
        with patch.object(c,"status",return_value={"online":False}):
            c.forget_closed_sessions(self.root)
        self.assertFalse(self.path.exists())
        with patch.object(c,"status",return_value={"online":True}),patch.object(c.time,"time",return_value=time.time()+32):
            c.forget_closed_sessions(self.root)
        self.assertTrue(self.path.exists())

    def test_expired_lease(self):
        self.path.unlink()
        with self.store.open() as db:
            db.execute("UPDATE live_session SET stamp=?", (time.time()-40*86400,))
        self.assertFalse(c.claim_alive(self.root,self.key[:8]))
        self.refresh()
        self.assertFalse(c.claim_alive(self.root,self.key[:8]))

    # --- Opravy po revizi #144 (14. 12. 2026) ---

    def test_resumed_session_keeps_scroll(self):
        # `claude --continue` po pádu: tatáž session, nový proces. Svitek nesmí zmizet, zastaralý řádek ano.
        child = subprocess.Popen(["sleep","30"])
        self.addCleanup(child.kill)
        (self.registry/(str(child.pid)+".json")).write_text(json.dumps(dict(
            pid=child.pid, sessionId=self.session, procStart=str(c.process_identity(child.pid)[1]))))
        with patch.object(c,"process_identity",side_effect=lambda pid:(0,-1) if pid==os.getpid() else (0,int(
                Path(f"/proc/{pid}/stat").read_bytes().rsplit(b") ",1)[-1].split()[19]))):
            self.refresh()
        self.assertTrue(self.path.exists())
        self.assertFalse(self.rows())

    def test_entry_without_start_time(self):
        # Starší záznam bez procStart: číslo procesu mohl dostat cizí program, ten nesmí platit za živou session.
        other = subprocess.Popen(["sleep","30"])
        claude = subprocess.Popen(["claude","-c","read x"],executable="/bin/sh",stdin=subprocess.PIPE)
        ended = subprocess.Popen(["true"])
        for child in (other,claude):
            self.addCleanup(child.wait)
            self.addCleanup(child.kill)
        ended.wait()
        self.assertFalse(c.entry_alive(dict(pid=other.pid)))
        self.assertTrue(c.entry_alive(dict(pid=claude.pid)))
        self.assertFalse(c.entry_alive(dict(pid=ended.pid)))
        start = str(c.process_identity(other.pid)[1])
        self.assertTrue(c.entry_alive(dict(pid=other.pid,procStart=start)))   # čas startu sedí, na jménu nezáleží
        with patch.object(c,"process_words",return_value=["node","/x/@anthropic-ai/claude-code/cli.js"]):
            self.assertTrue(c.entry_alive(dict(pid=other.pid)))
        with patch.object(c,"process_words",return_value=[]):   # příkaz nejde přečíst: nevíme, tedy živá
            self.assertTrue(c.entry_alive(dict(pid=other.pid)))

    def test_crash_drops_leftovers(self):
        (self.root/("brief-"+self.key+".txt")).write_text("x")
        (self.root/("continue-"+self.key+".txt")).write_text("x")
        with patch.object(c,"process_identity",return_value=(0,-1)):
            self.refresh()
        self.assertFalse(self.path.exists())
        self.assertFalse((self.root/("brief-"+self.key+".txt")).exists())
        self.assertFalse((self.root/("continue-"+self.key+".txt")).exists())

    def test_pult_drop_is_not_restored(self):
        # Pult smazal svitek zavřeného okna a nechal značku gone-: obnova ho nevrátí, nový zápis session značku zruší.
        self.path.unlink()
        (self.root/("gone-"+self.key+".txt")).write_text("gone")
        self.refresh()
        self.assertFalse(self.path.exists())
        self.assertFalse(self.rows())
        c.publish_session(self.path,self.scroll)
        self.assertFalse((self.root/("gone-"+self.key+".txt")).exists())

    def test_claim_uses_fresher_scroll(self):
        with self.store.open() as db:
            db.execute("UPDATE live_session SET stamp=?", (time.time()-40*86400,))
        os.utime(self.path)
        self.assertTrue(c.claim_alive(self.root,self.key[:8]))

    def test_hook_survives_locked_db(self):
        with patch.object(c,"worker_of",side_effect=c.sqlite3.OperationalError("locked")):
            self.assertFalse(c.handoff_reminder(self.root,self.key,{}))
