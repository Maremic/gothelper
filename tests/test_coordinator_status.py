"""Run with python3 tests/test_coordinator_status.py. No Claude or network."""
import hashlib
import io
import json
import os
import subprocess
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "connector"))
import connect as c

REAL_CONCLUSION = c.worker_conclusion
REAL_LAUNCH = c.launch_worker
# Ať test nezávisí na tom, kolik paměti má počítač zrovna volné (hlídání paměti zkouší pamet_workeru_check.py).
c.worker_room = lambda *_: ("vypnuto", None, "")


class WorkerStatus(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.session = "session-a"
        self.key = hashlib.sha256(self.session.encode()).hexdigest()[:32]
        self.scroll = self.root / ("session-" + self.key + ".txt")
        self.brief = self.root / ("brief-" + self.key + ".txt")
        self.scroll.write_text("idle")
        self.brief.write_text("question|123\nPokračovat?")
        self.rows = [["aa", "id", self.session, ".", "1", "", "běží", "", ""],
                     ["bb", "", "", ".", "2", "aa", "čeká", "", ""]]
        for obj, attr, result in [(Path, "home", self.root),
                                  (c, "launch_worker", ("next", {"sessionId": "b"})),
                                  (c, "worker_conclusion", "Stav: čekám na tebe – Pokračovat?")]:
            p = patch.object(obj, attr, return_value=result)
            p.start()
            self.addCleanup(p.stop)
        self.save()
        c.worker_brief_path(self.root, "coord", "bb").write_text("test")

    def save(self):
        c.write_worker_lines(self.root, "coord", self.rows)

    def poll(self, state):
        agents = {"other": {"state": "done"}}
        if state is not None:
            agents["id"] = {"state": state}
        return c.schedule_workers(self.root, "coord", agents)[0]

    def waiting(self, state):
        self.assertEqual([r[6] for r in self.poll(state)], ["běží", "čeká"])
        c.launch_worker.assert_not_called()

    def test_idle_question(self):
        self.waiting("blocked")

    def test_partial_list_then_recovery(self):
        self.waiting(None)
        self.brief.write_text("done")
        self.assertEqual(self.poll("done")[1][6], "běží")
        self.poll("done")
        c.launch_worker.assert_called_once()

    def test_missing_scroll(self):
        self.scroll.unlink()
        self.waiting("blocked")

    def test_continuation_lost(self):
        self.rows[0][1] = ""
        self.save()
        self.scroll.unlink()
        self.waiting(None)

    def test_continuation_question_then_answer(self):
        self.rows[0][1] = ""
        self.save()
        self.waiting(None)
        self.brief.write_text("done")
        c.worker_conclusion.return_value = "Ověřeno.\nStav: hotovo"
        self.assertEqual(self.poll(None)[1][6], "běží")

    def test_blocked_needs_explicit_finish(self):
        self.brief.write_text("done")
        c.worker_conclusion.return_value = "Připravuji změny."
        self.waiting("blocked")
        c.worker_conclusion.return_value = "Stav: hotovo"
        self.assertEqual(self.poll("blocked")[1][6], "běží")

    def test_waiting_for_agents(self):
        self.brief.write_text("agents")
        self.waiting("blocked")

    def test_lost_then_restart(self):
        with patch.object(c, "own_session_key", return_value="coord"), patch.object(
                c, "agents_by_id", side_effect=[{}, {}, {}]) as listing, patch.object(
                c.time, "sleep"), patch.object(c, "wake_log"), patch("builtins.print") as output:
            c.wait_workers(self.root)
            self.assertEqual(listing.call_count, 3)
            self.assertIn("aa", output.call_args[0][0])
        c.launch_worker.assert_not_called()
        self.assertEqual(c.worker_lines(self.root, "coord"), self.rows)
        self.brief.write_text("done")
        self.poll("done")
        self.poll("done")
        c.launch_worker.assert_called_once()

    def test_real_transcript(self):
        transcript = self.root / ".claude/projects/example/session-a.jsonl"
        transcript.parent.mkdir(parents=True)
        transcript.write_text('{"type":"assistant","message":{"content":[{"type":"text","text":"Stav: hotovo"}]}}\n')
        self.brief.write_text("done")
        with patch.object(c, "worker_conclusion", REAL_CONCLUSION):
            self.assertEqual(self.poll("blocked")[1][6], "běží")

    def test_failure_cancels(self):
        self.assertEqual([r[6] for r in self.poll("failed")], ["selhalo", "zrušeno"])
        c.launch_worker.assert_not_called()


class WorkerResults(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        home = Path(tmp.name)
        self.root = home / "bridge"
        self.repo = home / "repo"
        self.repo.mkdir()
        self.addCleanup(os.chdir, Path.cwd())
        os.chdir(self.repo)
        self.git("init", "-q")
        self.git("commit", "--allow-empty", "-qm", "base")
        self.sha = self.git("rev-parse", "HEAD")
        self.key = hashlib.sha256(b"session-a").hexdigest()[:32]
        self.row = ["aa", "id", "session-a", str(self.repo), "1", "", "běží", ""]
        for obj, attr, result in [(Path, "home", home), (c, "trust_problem", ""),
                                  (c, "launch_worker", ("next", {"sessionId": "b"})),
                                  (c, "own_session_key", "coord"), (c, "agents_by_id", {"id": {"state": "done"}})]:
            p = patch.object(obj, attr, return_value=result)
            p.start()
            self.addCleanup(p.stop)
        c.write_worker_lines(self.root, "coord", [self.row])
        with patch("sys.stdin", io.StringIO("Následník")), patch("builtins.print"):
            c.spawn_worker(self.root, "bb", str(self.repo), ["aa"], verify=True)

    def git(self, *args):
        return subprocess.check_output(["git", "-c", "user.name=Test", "-c", "user.email=t@example.org",
                                        *args], cwd=self.repo, text=True).strip()

    def submit(self, **fields):
        data = dict(summary="Oprava", evidence="pytest 4/4", tests="passed")
        data.update(fields)
        with patch.object(c, "own_session_key", return_value=self.key), patch("builtins.print"), \
                patch("sys.stdin", io.StringIO(json.dumps(data))):
            c.submit_result(self.root)

    def poll(self):
        return c.schedule_workers(self.root, "coord", c.agents_by_id())[0][1][6]

    def verify(self):
        with patch("builtins.print"):
            c.verify_result(self.root, "aa", self.sha)

    def test_submit_from_own_worktree_while_registry_has_main_checkout(self):
        # Těsně po startu hlásí Claude Code hlavní checkout; worker ale běží ve .claude/worktrees/<jméno> (quest:199).
        (self.repo / ".git" / "info" / "exclude").write_text(".claude/\n", encoding="utf-8")
        tree = self.repo / ".claude" / "worktrees" / "aa"
        self.git("worktree", "add", "-q", "-b", "aa", str(tree))
        other = self.repo / ".claude" / "worktrees" / "cizi"
        self.git("worktree", "add", "-q", "-b", "cizi", str(other))
        os.chdir(other)
        with self.assertRaises(SystemExit):   # cizí worktree pořád ne
            self.submit()
        os.chdir(tree)
        self.submit()
        row = c.worker_lines(self.root, "coord")[0]
        self.assertEqual(row[3], str(tree))
        self.assertEqual(c.read_result(self.root, "coord", row)["project"], str(tree))

    def test_poll_corrects_place_from_agent(self):
        tree = self.repo / ".claude" / "worktrees" / "aa"
        (tree / "src").mkdir(parents=True)
        (self.repo / "src").mkdir()
        self.assertEqual(c.worker_tree(["aa", "", "", str(self.repo / "src")], str(tree)), str(tree / "src"))
        self.assertIsNone(c.worker_tree(["aa", "", "", str(tree)], str(tree)))
        self.assertIsNone(c.worker_tree(["aa", "", "", str(self.root)], str(tree)))
        c.schedule_workers(self.root, "coord", {"id": {"state": "working", "cwd": str(tree)}})
        self.assertEqual(c.worker_lines(self.root, "coord")[0][3], str(tree))

    def test_review_queue_no_execution_or_approval(self):
        self.submit(evidence="private test output")
        self.poll()
        item, = c.review_workers(self.root)
        self.assertEqual(item["waiting"],["bb"])
        self.assertEqual(item["action"],"review")
        self.assertNotIn("private",str(item))
        self.assertEqual(self.poll(),"čeká")
        self.verify()
        self.assertEqual(c.review_workers(self.root),[])
        (self.repo/"uncommitted").write_text("x")
        self.assertIn("head_or_worktree_changed",c.review_workers(self.root)[0]["issues"])

    def test_review_queue_failed(self):
        self.submit(tests="failed",questions=["private question"])
        self.poll()
        item, = c.review_workers(self.root)
        self.assertEqual(item["issues"],["questions","tests_failed"])
        self.assertNotIn("private",str(item))

    def test_review_status_is_session_specific(self):
        self.assertEqual(c.review_status(self.root, "unknown"), "")
        self.assertIn("Bez strukturovaného", c.review_status(self.root, self.key))
        self.submit(summary="soukromý text", evidence="metadata\n@file\tfake")
        self.poll()
        note = c.review_status(self.root, self.key)
        self.assertIn("Odevzdáno", note)
        self.assertNotIn("soukromý", note)
        self.assertNotIn("@file", note)
        self.verify()
        self.assertIn("Přijato", c.review_status(self.root, self.key))
        (self.repo / "later").write_text("new")
        self.assertIn("nelze potvrdit", c.review_status(self.root, self.key))

    def transcript(self, output):
        """Přepis workera s jedním během testů."""
        path = self.root / "transcript.jsonl"
        rows = [{"type": "assistant", "message": {"content": [{"type": "tool_use", "id": "t", "name": "Bash", "input": {"command": "pytest"}}]}},
                {"type": "user", "message": {"content": [{"type": "tool_result", "tool_use_id": "t", "content": output}]}}]
        path.write_text("\n".join(map(json.dumps, rows)))
        (self.root / ("session-" + self.key + ".txt")).write_text("\n".join([""] * 8 + [str(path)] + [""] * 4))

    def level(self, **fields):
        self.row[6] = "běží"
        c.write_worker_lines(self.root, "coord", [self.row, c.worker_lines(self.root, "coord")[1]])
        self.submit(**fields)
        return c.observatory_module().test_level(c.read_result(self.root, "coord", self.row))

    def test_partial_and_full_suite(self):
        whole = dict(scope="full", counts=dict(passed=9, failed=0, skipped=0))
        self.assertEqual(self.level(), ("partial", ["scope_missing"]))
        self.assertEqual(self.level(scope="partial", counts=dict(passed=4)), ("partial", ["scope_partial"]))
        self.assertEqual(self.level(scope="full", counts=dict(passed=9, skipped=2)), ("partial", ["skipped"]))
        self.assertIn("přeskočeno 2", c.review_status(self.root, self.key))
        self.assertEqual(self.level(**whole), ("partial", ["run_unseen"]))   # jen tvrzení workera, běh v přepisu není
        self.assertIn("není v přepisu", c.review_status(self.root, self.key))
        self.transcript("3 passed, 1 skipped in 2s")
        self.assertEqual(self.level(**whole), ("partial", ["skipped"]))
        self.transcript("1 failed, 8 passed in 2s")
        self.assertEqual(self.level(**whole), ("partial", ["transcript_failed"]))
        self.assertEqual(self.level(tests="failed", scope="full"), ("failed", []))

    def ran(self, command="pytest"):
        """Hook po doběhnutém příkazu workera."""
        with patch.object(c, "worker_of", return_value=("coord", "aa")):
            c.note_test_run(self.root, self.key, {"tool_name": "Bash", "tool_use_id": "t", "tool_input": {"command": command}})

    def test_tests_ran_on_submitted_commit(self):
        whole = dict(scope="full", counts=dict(passed=9, failed=0, skipped=0))
        self.transcript("9 passed in 2s")
        self.assertEqual(self.level(**whole), ("partial", ["content_unknown"]))   # hook běh neviděl: nevíme, tedy ne zelená
        self.assertIn("nejde ověřit", c.review_status(self.root, self.key))
        (self.repo / "sub").mkdir()
        (self.repo / "sub/a.py").write_text("1")
        objects = self.git("count-objects")
        self.ran()
        self.assertEqual((self.git("count-objects"), self.git("status", "--porcelain")), (objects, "?? sub/"))   # repo beze změny
        self.git("add", "-A")
        self.git("commit", "-qm", "test, pak commit")
        self.assertEqual(self.level(**whole), ("full", []))
        self.ran("git status")                                     # čtení doklad nepřepíše
        (self.repo / "sub/a.py").write_text("2")
        self.git("commit", "-qam", "úprava po testech")
        self.assertEqual(self.level(**whole), ("partial", ["tested_other"]))
        self.assertIn("jiném obsahu", c.review_status(self.root, self.key))
        self.ran()
        self.assertEqual(self.level(**whole), ("full", []))
        (self.root / ("testrun-" + self.key + ".txt")).write_text("jine-volani\nabc")
        self.assertEqual(self.level(**whole), ("partial", ["content_unknown"]))

    def test_only_full_suite_is_called_verified(self):
        self.transcript("9 passed in 2s")
        self.ran()
        for fields, word in ((dict(scope="partial"), "Přijato"), (dict(scope="full", counts=dict(passed=9, skipped=0)), "Ověřeno")):
            self.level(**fields)
            c.write_worker_lines(self.root, "coord", [self.row[:6] + ["hotovo", ""], c.worker_lines(self.root, "coord")[1]])
            self.verify()
            self.assertTrue(c.review_status(self.root, self.key).startswith(word))
        self.assertEqual(self.poll(), "běží")   # následník se dozví, co testy předchůdce dokládají
        self.assertIn("Testy předchůdců: aa – prošla celá sada (9 prošlo)", c.launch_worker.call_args.args[2])

    def test_wrong_scope_or_counts(self):
        for fields in (dict(scope="all"), dict(scope="full"), dict(scope="full", counts=dict(passed=3)), dict(counts=dict(passed=True)),
                       dict(counts=dict(passed=-1)), dict(counts=[1]), dict(counts=dict(passed=3, failed=1))):
            with self.assertRaises(SystemExit):
                self.submit(**fields)
        self.assertIsNone(c.read_result(self.root, "coord", self.row))

    def test_review_failed_tests_and_questions(self):
        self.submit(tests="failed", questions=["Co dál?"])
        note = c.review_status(self.root, self.key)
        self.assertIn("selhaly", note)
        self.assertIn("otázky: 1", note)

    def test_submit_verify_resume_once(self):
        self.submit(status="verified", commit="fake", artifacts=["log.txt"])
        self.assertEqual(self.poll(), "čeká")
        record = c.read_result(self.root, "coord", self.row)
        self.assertEqual((record["status"], record["commit"]), ("submitted", self.sha))
        self.verify()
        self.assertEqual(self.poll(), "běží")
        self.poll()
        c.launch_worker.assert_called_once()
        self.assertIn(self.sha, c.launch_worker.call_args.args[2])

    def test_failed_or_unrun_tests_and_questions(self):
        for fields in (dict(tests="failed"), dict(tests="not_run"), dict(questions=["Co dál?"])):
            self.row[6] = "běží"
            c.write_worker_lines(self.root, "coord", [self.row, c.worker_lines(self.root, "coord")[1]])
            self.submit(**fields)
            self.assertEqual(self.poll(), "čeká")
            with self.assertRaises(SystemExit):
                self.verify()
        c.launch_worker.assert_not_called()

    def test_changed_after_review(self):
        self.submit()
        self.poll()
        self.verify()
        dirty = self.repo / "new"
        dirty.write_text("changed")
        self.assertEqual(self.poll(), "čeká")
        dirty.unlink()
        self.git("commit", "--allow-empty", "-qm", "new")
        self.assertEqual(self.poll(), "čeká")

    def test_wait_returns_for_review(self):
        with patch.object(c.time, "sleep", side_effect=AssertionError), patch("builtins.print") as output:
            c.wait_workers(self.root)
        self.assertIn("verify-worker", str(output.call_args_list))
        c.launch_worker.assert_not_called()

    def test_corrupt_and_wrong_session(self):
        self.submit()
        other = self.row.copy()
        other[2] = "different"
        self.assertIsNone(c.read_result(self.root, "coord", other))
        c.result_path(self.root, "coord", self.row).write_text("{")
        self.assertEqual(self.poll(), "čeká")
        with self.assertRaises(SystemExit):
            self.verify()

    def test_unrelated_or_late_submission(self):
        with patch.object(c, "own_session_key", return_value="unknown"), self.assertRaises(SystemExit):
            c.submit_result(self.root)
        self.poll()
        with self.assertRaises(SystemExit):
            self.submit()


    def integration(self, conflict=False, nested=False, overlap=False):
        (self.repo / "shared").write_text("base\n")
        (self.repo / "src").mkdir()
        (self.repo / "src/index").write_text("base\n")
        self.git("add", ".")
        self.git("commit", "-qm", "setup")
        base = self.git("rev-parse", "HEAD")
        rows = []
        for name in ("left", "right"):
            folder = self.repo.parent / name
            self.git("worktree", "add", "-qb", name, str(folder), base)
            (folder / ("shared" if conflict or overlap else name)).write_text(("same" if overlap else name) + "\n")
            self.git("-C", str(folder), "add", ".")
            self.git("-C", str(folder), "commit", "-qm", name)
            sha = self.git("-C", str(folder), "rev-parse", "HEAD")
            row = [name, name, name, str(folder), "1", "", "hotovo", ""]
            rows.append(row)
            result = dict(version=1, task=name, coordinator="coord", session=name, project=str(folder),
                          status="verified", commit=sha, summary=name, evidence="ok", tests="passed", questions=[])
            c.atomic(c.result_path(self.root, "coord", row), json.dumps(result))
        c.write_worker_lines(self.root, "coord", rows)
        with patch("sys.stdin", io.StringIO("Test")), patch("builtins.print"):
            c.spawn_worker(self.root, "check", str(self.repo / "src" if nested else self.repo),
                           ["left", "right"], integrate=True)
        return rows

    def test_integration_real_git(self):
        rows = self.integration(nested=True)
        self.git("commit", "--allow-empty", "-qm", "later")
        original = self.git("rev-parse", "HEAD")
        (self.repo / "shared").write_text("my edits")
        self.assertEqual(self.poll_integration()[6], "běží")
        args, kwargs = c.launch_worker.call_args
        self.assertTrue(kwargs["prepared"])
        folder = args[1]
        self.assertEqual(folder.name, "src")
        for r in rows:
            self.assertEqual((folder.parent / r[0]).read_text(), r[0] + "\n")
            sha = c.read_result(self.root, "coord", r)["commit"]
            self.git("-C", str(folder), "merge-base", "--is-ancestor", sha, "HEAD")
        self.assertNotIn(original, self.git("-C", str(folder), "rev-list", "HEAD").splitlines())
        self.assertEqual(self.git("rev-parse", "HEAD"), original)
        self.assertEqual((self.repo / "shared").read_text(), "my edits")
        self.assertEqual(self.git("status", "--porcelain"), "M shared")
        self.poll_integration()
        c.launch_worker.assert_called_once()

    def poll_integration(self):
        return c.schedule_workers(self.root, "coord", {})[0][-1]

    def test_integration_conflict(self):
        self.integration(conflict=True)
        before = self.git("worktree", "list", "--porcelain")
        row = self.poll_integration()
        self.assertEqual(row[6], "selhalo")
        self.assertIn("shared", row[7])
        self.assertEqual(self.git("worktree", "list", "--porcelain"), before)
        self.assertEqual(self.git("status", "--porcelain"), "")
        c.launch_worker.assert_not_called()

    def test_integration_needs_every_review(self):
        rows = self.integration()
        c.result_path(self.root, "coord", rows[1]).unlink()
        self.assertEqual(self.poll_integration()[6], "čeká")
        c.launch_worker.assert_not_called()

    def test_clean_overlap_and_ignored_worktrees(self):
        (self.repo / ".git/info/exclude").write_text(".claude/worktrees/\n")
        self.integration(overlap=True)
        row = self.poll_integration()
        self.assertEqual(row[6], "běží")
        self.assertIn("shared", row[7])
        folder = c.launch_worker.call_args.args[1]
        self.assertEqual(folder.parent, self.repo / ".claude/worktrees")
        self.assertEqual((folder / "shared").read_text(), "same\n")
        self.assertEqual(self.git("status", "--porcelain"), "")

    def test_other_repository_even_with_same_commits(self):
        rows = self.integration()
        other = self.repo.parent / "other"
        self.git("clone", "-q", str(self.repo.parent / "right"), str(other))
        result = c.read_result(self.root, "coord", rows[1])
        result["project"] = rows[1][3] = str(other)
        c.atomic(c.result_path(self.root, "coord", rows[1]), json.dumps(result))
        c.write_worker_lines(self.root, "coord", rows + [c.worker_lines(self.root, "coord")[-1]])
        row = self.poll_integration()
        self.assertEqual(row[6], "selhalo")
        self.assertIn("Jiné Git repo", row[7])
        c.launch_worker.assert_not_called()

    def test_integration_uses_prepared_cwd(self):
        cli = subprocess.CompletedProcess([], 0, stdout="backgrounded · abcdef", stderr="")
        with patch.object(c.subprocess, "run", return_value=cli) as run, patch.object(
                c, "agents_by_id", return_value={"abcdef": {"sessionId": "s", "state": "running"}}):
            REAL_LAUNCH("check", self.repo, "Task", prepared=True)
            self.assertNotIn("--worktree", run.call_args.args[0])
            self.assertEqual(run.call_args.kwargs["cwd"], str(self.repo))
            REAL_LAUNCH("check", self.repo, "Task")
            self.assertIn("--worktree", run.call_args.args[0])


if __name__ == "__main__":
    unittest.main()
