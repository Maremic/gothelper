"""Podpis vydání (tools/podepsat_vydani.py): skutečné openssl, GitHub (gh) napodobený. Nic se nikam neposílá."""
import contextlib
import hashlib
import io
from pathlib import Path
import json
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
import zipfile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import podepsat_vydani as tool  # noqa: E402

TAG, COMMIT = "v0.6.0-alpha", "ab" * 20
PASS = ("-passin", "pass:zkouska")


@unittest.skipUnless(shutil.which("openssl"), "chybí openssl")
class Sign(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temp.cleanup)
        cls.key = Path(cls.temp.name) / "klic.pem"
        with contextlib.redirect_stdout(io.StringIO()):
            tool.new_key(cls.key, ("-pass", "pass:zkouska"))
        cls.xml = tool.public_xml(cls.key, PASS)[1]

    def setUp(self):
        self.github = {"draft": True, "status": "behind", "build": [TAG, COMMIT, "public"], "damaged": False}
        self.calls = []
        self.uploaded = None
        real = tool.run

        def run(*args, **more):
            if args[0] != "gh":
                return real(*args, stderr=subprocess.DEVNULL, **more)
            args = [str(a) for a in args]
            self.calls.append(" ".join(args[1:3]))
            if args[1:3] == ["release", "view"]:
                return json.dumps({"isDraft": self.github["draft"], "assets": []}).encode()
            if args[1] == "api":
                return (COMMIT if "/commits/" in args[2] else self.github["status"]).encode()
            if args[1:3] == ["release", "download"]:
                archive = Path(args[args.index("-D") + 1]) / ("Gothelper-" + TAG + ".zip")
                with zipfile.ZipFile(archive, "w") as z:
                    z.writestr("Abyssa/BUILD.txt", "\n".join(self.github["build"]) + "\n")
                digest = hashlib.sha256(archive.read_bytes()).hexdigest()
                Path(str(archive) + ".sha256").write_text(("0" * 64 if self.github["damaged"] else digest) + "  " + archive.name + "\n")
            if args[1:3] == ["release", "upload"]:
                self.uploaded = Path(args[-2]).name
            return b""

        for mock in (patch.object(tool, "run", run), patch.object(tool, "known_keys", lambda: [self.xml])):
            mock.start()
            self.addCleanup(mock.stop)

    def sign(self, answer="ano", tag=TAG):
        with contextlib.redirect_stdout(io.StringIO()):
            tool.sign(tag, self.key, lambda text: answer, PASS)

    def refused(self, text, **more):
        with self.assertRaisesRegex(SystemExit, text):
            self.sign(**more)
        self.assertIsNone(self.uploaded)
        self.assertNotIn("release edit", self.calls)

    def test_key_is_private_and_never_overwritten(self):
        self.assertIn("ENCRYPTED", self.key.read_text())
        if sys.platform != "win32":
            self.assertEqual(self.key.stat().st_mode & 0o077, 0)
        with self.assertRaisesRegex(SystemExit, "existuje"):
            tool.new_key(self.key)
        with self.assertRaisesRegex(SystemExit, "repozitáře"):
            tool.new_key(ROOT / "tools" / "klic.pem")

    def test_draft_is_signed_then_published(self):
        self.sign()
        self.assertEqual(self.uploaded, "Gothelper-" + TAG + ".zip.sig")
        self.assertEqual(self.calls[-2:], ["release upload", "release edit"])

    def test_published_release_only_gets_signature(self):
        self.github["draft"] = False
        self.sign()
        self.assertNotIn("release edit", self.calls)

    def test_refuses_anything_suspicious(self):
        self.refused("Nic se nenahrálo", answer="ne")
        self.refused("tvar", tag="main")
        for change, text in (({"damaged": True}, "sha256"), ({"build": [TAG, "cd" * 20, "public"]}, "BUILD"),
                             ({"build": ["v0.5.0", COMMIT, "public"]}, "BUILD"), ({"build": [TAG, COMMIT, "official"]}, "BUILD"),
                             ({"status": "ahead"}, "hlavní větvi"), ({"status": "diverged"}, "hlavní větvi")):
            with self.subTest(change=change), patch.dict(self.github, change):
                self.refused(text)
        with patch.object(tool, "known_keys", lambda: ["<RSAKeyValue>jiný</RSAKeyValue>"]):
            self.refused("updateKeys")


if __name__ == "__main__":
    unittest.main()
