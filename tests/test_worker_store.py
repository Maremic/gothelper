"""SQLite migration and scheduler tests, isolated from the real bridge and user profile."""
from concurrent.futures import ThreadPoolExecutor
from contextlib import redirect_stdout
import io
import os
from pathlib import Path
import sqlite3
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"connector"))
import connect as c
import worker_store as ws

# Ať test nezávisí na tom, kolik paměti má počítač zrovna volné (hlídání paměti zkouší pamet_workeru_check.py).
c.worker_room = lambda *_: ("vypnuto", None, "")


@unittest.skipUnless(os.name=="posix", "Worker scheduler requires flock")
class Storage(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.home = Path(tmp.name)
        mock_home = patch.object(Path,"home",return_value=self.home)
        mock_home.start()
        self.addCleanup(mock_home.stop)
        self.root = self.home/"bridge"
        self.root.mkdir()
        self.coord = "abcd"*8
        self.rows = [["aa","first","session-one","repo","1","","běží","",""],
                     ["bb","","","repo","2","aa","čeká","",""]]
        self.projection = self.root/("workers-"+self.coord+".txt")
        self.prompt = c.worker_brief_path(self.root,self.coord,"bb")
        c.write_worker_lines(self.root,self.coord,self.rows,{"bb":"otestuj"})
        c.claim_row(self.root,"K5","abcd1234","feature","Kontrola")

    def command(self,name):
        with redirect_stdout(io.StringIO()) as out:
            c.db_command(self.root,name)
        return out.getvalue()

    def test_import_legacy_discard_files_and_restore_projection(self):
        self.projection.write_text("\t".join(self.rows[0][:5])+"\n",encoding="utf-8")
        self.command("db-init")
        self.projection.unlink()
        self.assertEqual(c.worker_of(self.root,ws.key("session-one")),(self.coord,"aa"))
        self.command("db-refresh")
        self.assertEqual(self.projection.read_text().splitlines()[0].split("\t"),self.rows[0][:5]+[""]*(c.WORKER_COLUMNS-5))
        with self.assertRaises(ValueError):
            self.command("db-init")

    def test_model_survives_import_and_save(self):
        self.rows[1][8]="sonnet"
        c.write_worker_lines(self.root,self.coord,self.rows,{"bb":"otestuj"})
        self.command("db-init")
        self.assertEqual(c.worker_lines(self.root,self.coord),self.rows)
        with patch.object(c,"launch_worker",return_value=("second",{"sessionId":"two"})) as run:
            c.schedule_workers(self.root,self.coord,{"first":{"state":"done"}})
        self.assertEqual(run.call_args.kwargs["model"],"sonnet")
        self.assertEqual(c.worker_lines(self.root,self.coord)[1][8],"sonnet")
        self.assertEqual(next(c.worker_matches(self.root,ws.key("two")))[1][8],"sonnet")

    def test_upgrade_v1_keeps_data(self):
        self.command("db-init")
        with sqlite3.connect(c.state_dir()/"workers.sqlite3") as db:   # databáze, jakou založila starší verze
            db.execute("ALTER TABLE worker DROP COLUMN model")
            db.execute("PRAGMA user_version=1")
        db.close()
        with ThreadPoolExecutor(4) as pool:
            for lines in pool.map(lambda _: c.worker_lines(self.root,self.coord),range(4)):
                self.assertEqual(lines,self.rows)
        self.rows[1][8]="opus"
        c.write_worker_lines(self.root,self.coord,self.rows)
        self.assertEqual(c.worker_lines(self.root,self.coord),self.rows)

    def test_missing_prompt_aborts_import(self):
        self.prompt.unlink()
        with self.assertRaises(FileNotFoundError):
            self.command("db-init")
        self.assertFalse(c.state_dir().exists())
        self.assertEqual(c.worker_lines(self.root,self.coord),self.rows)

    def test_concurrent_launch_once(self):
        self.command("db-init")
        self.prompt.unlink()
        self.projection.unlink()
        def poll(_):
            return c.schedule_workers(self.root,self.coord,{"first":{"state":"done"}})
        with patch.object(c,"launch_worker",return_value=("second",{"sessionId":"two"})) as run:
            with ThreadPoolExecutor(2) as pool:
                list(pool.map(poll,range(2)))
            run.assert_called_once()
            self.assertIn("otestuj",run.call_args.args[2])
        self.assertEqual(c.worker_lines(self.root,self.coord)[1][1],"second")
        with c.worker_db(self.root).open() as db:
            self.assertEqual(db.execute("SELECT COUNT(*) FROM history").fetchone()[0],4)
            self.assertEqual(db.execute("SELECT COUNT(*) FROM launch").fetchone()[0],0)

    def test_crash_after_launch_before_save(self):
        self.command("db-init")
        with patch.object(c,"launch_worker",return_value=("second",{})) as run:
            with patch.object(c,"write_worker_lines",side_effect=OSError("crash")),self.assertRaises(OSError):
                c.schedule_workers(self.root,self.coord,{"first":{"state":"done"}})
            with self.assertRaises(ValueError):
                self.command("db-export")
            rows,_,_=c.schedule_workers(self.root,self.coord,{"first":{"state":"done"}})
            run.assert_called_once()
            self.assertEqual(rows[1][6],"selhalo")
            self.assertIn("Nejasný",rows[1][7])

    def test_results_and_export(self):
        row=self.rows[0]
        record=dict(version=1,coordinator=self.coord,task="aa",session=row[2],project=row[3],
                    tests="passed",status="submitted",commit="a"*40,summary="OK",evidence="ok",questions=[])
        c.save_result(self.root,self.coord,row,record)
        self.command("db-init")
        c.result_path(self.root,self.coord,row).unlink()
        self.assertEqual(c.read_result(self.root,self.coord,row),record)
        record["status"]="verified"
        c.save_result(self.root,self.coord,row,record)
        self.assertFalse(c.result_path(self.root,self.coord,row).exists())
        exported=Path(self.command("db-export").splitlines()[-1])
        self.assertEqual((exported/"bridge"/self.prompt.name).read_text(),"otestuj")
        self.assertEqual((exported/"zabrane.tsv").read_bytes(),c.claims_path().read_bytes())
        c.state_dir().rename(self.home/"backup")
        self.assertEqual(c.read_result(exported/"bridge",self.coord,row),record)

    def test_projection_failure_and_rollback(self):
        self.command("db-init")
        with patch.object(c,"project_workers",side_effect=PermissionError),patch("sys.stderr",io.StringIO()):
            c.write_worker_lines(self.root,self.coord,self.rows,{"bb":"nové"})
        with self.assertRaises(sqlite3.IntegrityError):
            c.write_worker_lines(self.root,self.coord,[self.rows[0]]*2)
        with c.worker_db(self.root).open() as db:
            self.assertEqual(db.execute("SELECT prompt FROM worker WHERE name='bb'").fetchone(),("nové",))
        self.assertEqual(self.prompt.read_text(),"otestuj")

    def test_two_processes_claim_one_step(self):
        self.command("db-init")
        c.claims_path().unlink()
        env=dict(os.environ, HOME=str(self.home), USERPROFILE=str(self.home), GOTHELPER_BRIDGE_DIR=str(self.root))
        code="import connect as c,sys; print(c.claim_row(c.shared(),'K6',sys.argv[1],'','') is None)"
        processes=[subprocess.Popen([sys.executable,"-c",code,key],cwd=c.BASE,env=env,stdout=subprocess.PIPE,text=True)
                   for key in ["12345678","87654321"]]
        self.assertEqual(sorted(p.communicate(timeout=10)[0].strip() for p in processes),["False","True"])
        self.assertEqual(len(c.read_claims(self.root)),2)
        self.assertFalse(c.claims_path().exists())

    def test_wrong_bridge_or_missing_db_never_reads_stale_file(self):
        self.command("db-init")
        with self.assertRaises(RuntimeError):
            c.worker_lines(self.home,self.coord)
        c.worker_db(self.root).path.unlink()
        with self.assertRaises(sqlite3.OperationalError):
            c.worker_lines(self.root,self.coord)


if __name__=="__main__":
    unittest.main()
