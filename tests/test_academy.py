"""Dynamic Academy, using only local fixtures and an isolated K5 database."""
import io
import json
import os
from pathlib import Path
import sys
import tempfile
import unittest
from contextlib import redirect_stdout
from unittest.mock import patch

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"connector"))
import academy
import connect as c


@unittest.skipUnless(os.name=="posix","K5 uses WSL")
class Academy(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        home = Path(tmp.name)
        self.root = home/"bridge"
        self.root.mkdir()
        self.project = home/"demo"
        self.project.mkdir()
        self.addCleanup(os.chdir,Path.cwd())
        os.chdir(self.project)
        for mock in (patch.object(Path,"home",return_value=home),
                     patch.dict(os.environ,CLAUDE_CONFIG_DIR=str(home/"profile"))):
            mock.start()
            self.addCleanup(mock.stop)
        self.target = "composer:vendor/demo"
        self.lock("v1.0")
        self.base = dict(target=self.target,topic="loading",version="v1.0",title="Loading",
                         lesson="My old explanation",question="How?",source="https://docs.example.org/1")
        self.scope = c.journal_scope()

    def lock(self,version):
        (self.project/"composer.lock").write_text(json.dumps({"packages-dev":[
            {"name":"vendor/demo","version":version}]}))

    def enable(self):
        with redirect_stdout(io.StringIO()):
            c.db_command(self.root,"db-init")
        self.store = c.worker_db(self.root)

    def call(self,action,error=False,**args):
        reply = c.dispatch({"method":"tools/call","params":{"name":"academy",
                            "arguments":dict(args,action=action)}},self.root)
        self.assertEqual(bool(reply.get("isError")),error,reply)
        if not error:
            return json.loads(reply["content"][0]["text"])

    def test_read_only_without_sqlite(self):
        self.assertEqual(self.call("inspect",target=self.target)["version"],"v1.0")
        self.call("save",error=True,**self.base)
        self.assertFalse(c.state_dir().exists())
        self.call("inspect",error=True,target="../../.env")
        self.assertIsNone(self.call("inspect",target="npm:missing")["version"])

    def test_node_and_cli(self):
        lock = self.project/"package-lock.json"
        for data in [{"packages":{"node_modules/@a/b":{"version":"1.0.1"}}},
                     {"dependencies":{"@a/b":{"version":"1.0.1"}}}]:
            lock.write_text(json.dumps(data))
            self.assertEqual(self.call("inspect",target="npm:@a/b")["version"],"1.0.1")
        lock.write_text("invalid")
        self.assertIsNone(self.call("inspect",target="npm:@a/b")["version"])
        with patch.object(c,"academy_version",return_value="2.1.0") as version:
            self.assertEqual(self.call("inspect",target="claude-code")["version"],"2.1.0")
            version.assert_called_once()

    def test_version_change_and_refresh(self):
        self.enable()
        self.assertEqual(self.call("save",**self.base)["revision"],1)
        self.call("feedback",target=self.target,topic="loading",revision=1,choice="miss")
        self.assertEqual(self.call("save",**self.base)["revision"],1)
        self.assertEqual(self.call("list")[0]["state"],"miss")
        self.lock("v2.0")
        row, = self.call("list",target=self.target)
        self.assertEqual(row["status"],"version_changed")
        self.assertNotIn("lesson",row)
        self.call("save",error=True,**self.base)
        self.call("feedback",error=True,target=self.target,topic="loading",revision=1,choice="know")
        updated = dict(self.base,version="v2.0",lesson="New explanation")
        self.assertEqual(self.call("save",**updated)["revision"],2)
        row, = self.call("list",target=self.target)
        self.assertEqual((row["lesson"],row["mistakes"],row["state"]),("New explanation",1,"new"))
        self.call("feedback",error=True,target=self.target,topic="loading",revision=1,choice="know")

    def test_stale_expiry_and_missing_source(self):
        self.enable()
        with patch.object(academy.time,"time",return_value=100):
            self.call("save",**self.base)
        row, = self.call("list",target=self.target)
        self.assertEqual(row["status"],"recheck")
        self.assertNotIn("question",row)
        (self.project/"composer.lock").unlink()
        self.assertEqual(self.call("list")[0]["status"],"unknown")
        self.call("save",error=True,**self.base)

    def test_grimoire_separates_old_versions(self):
        self.enable()
        self.call("save",**self.base)
        self.call("feedback",target=self.target,topic="loading",revision=1,choice="know")
        self.assertEqual(self.call("progress")["by_target"][self.target]["know"],1)
        self.lock("v2.0")
        counts = self.call("progress")["by_target"][self.target]
        self.assertEqual((counts["know"],counts["recheck"]),(0,1))

    def test_scope_and_notice(self):
        self.enable()
        self.call("save",**self.base)
        with patch.dict(os.environ,CLAUDE_CONFIG_DIR="/other"):
            self.assertEqual(self.call("list"),[])
        os.chdir(self.root)
        self.assertEqual(self.call("list"),[])
        self.lock("v1.1")
        now=academy.time.time()
        self.assertIn("ověření",academy.notice(self.store,self.scope,now))
        self.assertIsNone(academy.notice(self.store,self.scope,now+1))

    def test_explicit_repetition(self):
        self.enable()
        self.call("save",**self.base)
        self.call("feedback",target=self.target,topic="loading",revision=1,choice="later")
        now=academy.time.time()
        self.assertIsNone(academy.notice(self.store,self.scope,now))
        self.assertIn("procvičení",academy.notice(self.store,self.scope,now+86401))

    def test_bad_sources_and_private_input(self):
        self.enable()
        for source in ("http://example.org","https://u:pw@example.org","https://example.org/?token=foo",""):
            self.call("save",error=True,**dict(self.base,source=source))
        self.call("save",error=True,**dict(self.base,lesson="token=12345678"))
        self.assertEqual(self.call("list"),[])
