"""Integration with Claude hooks, MCP and the original K5 database."""
from contextlib import redirect_stdout
import io
import json
import os
from pathlib import Path
import sqlite3
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"connector"))
import connect as c
import worker_store as ws


@unittest.skipUnless(os.name=="posix", "WSL")
class Journal(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        home = Path(tmp.name)
        self.root = home/"bridge"
        self.root.mkdir()
        for mock in (patch.object(Path,"home",return_value=home),
                     patch.object(c,"EVENTS_DIR",home/"events"),
                     patch.dict(os.environ, {"CLAUDE_CONFIG_DIR":str(home/"profile"),"GOTHELPER_QUIET":""})):
            mock.start()
            self.addCleanup(mock.stop)
        with redirect_stdout(io.StringIO()):
            c.db_command(self.root,"db-init")
        self.store = c.worker_db(self.root)
        self.scope = c.journal_scope()

    def cli(self, *args, body=""):
        with patch("sys.stdin",io.StringIO(body)), redirect_stdout(io.StringIO()) as out:
            c.journal_command(self.root,args)
        return out.getvalue().strip()

    def start(self, source="startup"):
        data = {"session_id":"abc","cwd":str(Path.cwd()),"source":source}
        with patch.object(c,"forget_dead_sessions"), patch.object(c,"note_accounts"), \
             patch.object(c,"doctor_auto_spawn"), patch.object(c,"chain_cleanup"), \
             patch.object(c,"status",return_value={"online":False}), patch.object(c,"quests",return_value=[]), \
             patch.object(c,"claude_rules",return_value=("","")),patch.object(c,"profile_context",return_value=""), \
             patch("sys.stdin",io.StringIO(json.dumps(data))), redirect_stdout(io.StringIO()) as out:
            c.session_start(self.root)
        return json.loads(out.getvalue() or "{}")

    def test_activity_survives_without_bridge_and_filters_payload(self):
        data = {"session_id":"abc","prompt":"PRIVATE","tool_input":{"text":"PRIVATE"},"tool_name":"Read"}
        c.log_event(self.root,"PreToolUse",data,"working")
        c.log_event(self.root,"SessionEnd",{"session_id":"abc"},"idle")
        history = self.cli("db-history",ws.key("abc"))
        self.assertNotIn("PRIVATE",history)
        self.assertEqual([r["action"] for r in json.loads(history)],["SessionEnd","PreToolUse"])
        self.assertEqual(len(json.loads(self.cli("db-sessions"))),1)
        self.assertFalse(any(self.root.iterdir()))

    def test_opt_out_and_expiry(self):
        ws.record(self.store,self.scope,"a",1,"hook","Stop","",1)
        ws.record(self.store,self.scope,"b",90000,"hook","Stop","",1)
        (self.root.parent/"udalosti.txt").write_text("zapisovat = ne")
        c.log_event(self.root,"Stop",{"session_id":"xyz"},"")
        c.record_activity(self.root,"desktop","windows","ok")
        self.assertEqual([r["session"] for r in json.loads(self.cli("db-sessions"))],["b"])
        self.assertEqual(json.loads(self.cli("db-desktop")),[])

    def test_memory_isolation_and_clear(self):
        ident = self.cli("db-memory","add",body="Používáme WSL")
        self.assertIn("Používáme WSL",str(self.start()))
        self.assertNotIn("Používáme WSL",str(self.start("clear")))
        self.assertFalse(c.study_context(self.root,self.root))
        with patch.dict(os.environ,{"CLAUDE_CONFIG_DIR":str(self.root/"another")}):
            self.assertEqual(json.loads(self.cli("db-memory")),[])
            with self.assertRaises(ValueError):
                self.cli("db-memory","delete",ident)
        (self.root.parent/"profil-claude-off").touch()
        self.assertNotIn("Používáme WSL",str(self.start()))
        self.cli("db-memory","delete",ident)
        with self.assertRaises(ValueError):
            self.cli("db-memory","add",body="token=abcdefghi")

    def test_tip_feedback_and_reminder(self):
        c.add_tip(self.root,"Vyzkoušej git worktree","docs")
        tip, = json.loads(self.cli("db-academy"))
        ident = str(tip["id"])
        with patch.object(c.time,"time",return_value=100):
            self.cli("db-academy","miss",ident,"2")
            self.assertEqual(json.loads(self.cli("db-academy","due")),[])
        c.add_tip(self.root,"Vyzkoušej git worktree","docs")
        due, = json.loads(self.cli("db-academy","due"))
        self.assertEqual(due["mistakes"],1)
        self.assertIn("git worktree",self.start()["systemMessage"])
        self.assertNotIn("systemMessage",self.start())
        self.cli("db-academy","know",ident)
        self.assertEqual(json.loads(self.cli("db-academy","due")),[])

    def test_desktop_outcome_only(self):
        req = {"method":"tools/call","params":{"name":"windows","arguments":{"text":"PRIVATE"}}}
        with patch.object(c,"own_session_key",return_value="abc"),patch.object(
                c,"dispatch_request",side_effect=[{"content":["PRIVATE"]},{"isError":True},None,ValueError("PRIVATE")]):
            for _ in range(3):
                c.dispatch(req,self.root)
            with self.assertRaises(ValueError):
                c.dispatch(req,self.root)
        self.assertFalse((self.root.parent/"udalosti.txt").exists())
        log = self.cli("db-desktop")
        self.assertNotIn("PRIVATE",log)
        self.assertEqual([r["detail"] for r in json.loads(log)],["error","cancelled","error","ok"])

    def test_locked_database_does_not_repeat_action(self):
        with self.store.open() as db, patch.object(c,"dispatch_request",return_value={}) as run, \
             patch.object(c,"own_session_key",return_value="abc"), patch("sys.stderr",io.StringIO()):
            db.execute("BEGIN EXCLUSIVE")
            self.assertEqual(c.dispatch({"method":"tools/call","params":{"name":"window_activate"}},self.root),{})
            run.assert_called_once()

    def test_backup_contains_both_schemas(self):
        self.cli("db-memory","add",body="projekt")
        backup = Path(self.cli("db-backup"))
        with ws.Store(backup.parent,self.root).open() as db:
            self.assertEqual(db.execute("SELECT body FROM knowledge").fetchone(),("projekt",))
            self.assertEqual(ws.claims(db),[])


if __name__=="__main__":
    unittest.main()
