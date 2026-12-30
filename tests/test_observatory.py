"""Private pilot: no real telemetry, account or model calls."""
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing, redirect_stderr, redirect_stdout
import io
import json
import os
from pathlib import Path
import sqlite3
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"connector"))
import connect as c
import observatory as o
import worker_store as ws


@unittest.skipUnless(os.name=="posix","K5 requires WSL")
class Observatory(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        home = Path(tmp.name)
        self.root = home/"bridge"
        self.root.mkdir()
        self.otel = home/"otel"
        self.otel.mkdir()
        for mock in (patch.object(Path,"home",return_value=home),
                     patch.dict(os.environ,CLAUDE_CONFIG_DIR=str(home/"test"),GOTHELPER_OTEL_DIR=str(self.otel))):
            mock.start()
            self.addCleanup(mock.stop)
        self.scope = c.journal_scope()
        self.sid = "private-session"
        self.key = ws.key(self.sid)
        with redirect_stdout(io.StringIO()):
            c.db_command(self.root,"db-init")
        self.store = c.worker_db(self.root)
        self.now = time.time()
        self.day = time.strftime("%Y-%m-%d",time.localtime(self.now))

    def event(self,action,detail="",scope=None,key=None):
        ws.record(self.store,scope or self.scope,key or self.key,self.now,"hook",action,detail,60)

    def turn(self):
        self.event("UserPromptSubmit")
        for _ in range(3):
            self.event("PostToolUseFailure","private-tool")
        self.event("Stop")

    def test_once_under_concurrency(self):
        # Hook čeká na zamčenou databázi jen 0,15 s a pak nabídku vynechá (test_locked_database_skips_offer). Na vytíženém
        # disku to nestačí a místo výsledku přijde „database is locked“. Tady jde jen o to, že kartu dostane právě jeden ze
        # dvou souběžných, proto se na zámek počká, dokud první neskončí (quest:307).
        self.turn()
        whole = self.store.open
        with patch.object(self.store,"open",lambda timeout=None: whole(timeout=30)), ThreadPoolExecutor(2) as pool:
            outcomes = list(pool.map(lambda _: o.offer(self.store,self.scope,self.key,self.now),range(2)))
        self.assertEqual(sum(outcomes),1)
        self.assertFalse(o.offer(self.store,self.scope,self.key,self.now+86401))

    def test_locked_database_skips_offer(self):
        # Databázi drží jiná session: hook nesmí spadnout ani čekat, jen kartu tentokrát nenabídne. Po uvolnění ji nabídne.
        self.turn()
        o.offer(self.store,("jiny-ucet",self.scope[1]),self.key,self.now)   # index a tabulky založit předem, ať se čeká jen na zápis
        (self.root.parent/"academy-auto").touch()
        card = self.root/("academy-"+self.key+".txt")
        with closing(sqlite3.connect(self.store.path)) as other, redirect_stderr(io.StringIO()):
            other.execute("BEGIN IMMEDIATE")
            c.after_turn_offer(self.root,self.key,{"cwd":str(Path.cwd())})
            self.assertFalse(card.exists())
            other.rollback()
        c.after_turn_offer(self.root,self.key,{"cwd":str(Path.cwd())})
        self.assertTrue(card.exists())

    def test_turn_and_tool_boundaries(self):
        self.turn()
        self.event("UserPromptSubmit")
        for name in ("A","A","B"):
            self.event("PostToolUseFailure",name)
        self.event("Stop")
        self.assertFalse(o.offer(self.store,self.scope,self.key,self.now))
        self.event("PostToolUseFailure","A")
        self.assertFalse(o.offer(self.store,self.scope,self.key,self.now))

    def test_flag_disabled_then_enabled(self):
        self.turn()
        file = self.root/("academy-"+self.key+".txt")
        def notify():
            c.after_turn_offer(self.root,self.key,{"cwd":str(Path.cwd())})
        notify()
        self.assertFalse(file.exists())
        (self.root.parent/"academy-auto").touch()
        off = self.root.parent/"profil-claude-off"
        off.touch()
        notify()
        self.assertFalse(file.exists())
        off.unlink()
        with patch.object(c,"otel_records",side_effect=AssertionError("read telemetry in hook")):
            notify()
        self.assertEqual(file.read_text(),"tool_failures")

    def test_worker_excluded(self):
        self.turn()
        (self.root.parent/"academy-auto").touch()
        c.write_worker_lines(self.root,"coord",[["aa","id",self.sid,"repo","0","","běží",""]])
        c.after_turn_offer(self.root,self.key,{"cwd":str(Path.cwd())})
        self.assertFalse(list(self.root.glob("academy-*")))

    def test_project_boundary_and_no_content(self):
        self.turn()
        other = ("other-profile",self.scope[1])
        self.event("Stop",scope=other,key=ws.key("other-session"))
        def records():
            for sid in ("other-session",self.sid):
                yield "claude_code.api_request", {"session.id":sid,"cost_usd":"1.75","text":"private-output"}
                yield "claude_code.tool_result", {"session.id":sid,"success":False,"tool_name":"private-tool"}
                yield "claude_code.hook_execution_complete", {"session.id":sid,"hook_event":"PermissionRequest","total_duration_ms":310000}
        result=o.snapshot(self.store,self.scope,self.day,records())
        self.assertEqual(result["otel"]["estimated_usd"],1.75)
        self.assertEqual(result["otel"]["tool_failures"],1)
        self.assertEqual(result["suggestions"],["tool_failures","permission_wait"])
        self.assertNotIn("private",json.dumps(result))
        self.assertNotIn(self.key,json.dumps(result))
        self.event("Stop",scope=other)
        self.assertIsNone(o.snapshot(self.store,self.scope,self.day,records())["otel"])

    def test_missing_otel_and_opt_out(self):
        self.turn()
        response = c.dispatch({"method":"tools/call","params":{"name":"academy",
                              "arguments":{"action":"suggest"}}}, self.root)
        self.assertIsNone(json.loads(response["content"][0]["text"])["otel"])
        (self.root.parent/"udalosti.txt").write_text("zapisovat = ne")
        with self.assertRaises(ValueError):
            c.project_observatory(self.root)

    def test_real_jsonl(self):
        self.turn()
        item={"timeUnixNano":str(int(self.now*1e9)),"body":{"stringValue":"claude_code.api_request"},
              "attributes":[{"key":"session.id","value":{"stringValue":self.sid}},
                            {"key":"cost_usd","value":{"doubleValue":0.4}}]}
        (self.otel/"logs.jsonl").write_text('broken\nnull\n{"resourceLogs":[null]}\n'+json.dumps({"resourceLogs":[
            {"scopeLogs":[{"logRecords":[item]}]}]})+"\n")
        result=c.project_observatory(self.root,self.day)
        self.assertEqual(result["otel_sessions"],1)
        self.assertEqual(result["otel"]["estimated_usd"],0.4)
