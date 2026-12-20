"""Integration with a local fixture. No user site or account needed."""
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import os
from pathlib import Path
import sys
import tempfile
import threading
import unittest
from unittest.mock import patch

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"connector"))
import mirror
import connect


class Page(BaseHTTPRequestHandler):
    def log_message(self,*args):
        pass

    def do_GET(self):
        self.send_response(200)
        self.send_header("Content-Type","text/html; charset=utf-8")
        self.end_headers()
        self.wfile.write(self.server.page.encode())


class MirrorTest(unittest.TestCase):
    def test_validation(self):
        for url in ["file:///tmp/x","http://localhost.bad/","http://localhost@evil.test/", "http://127.0.0.1:99999"]:
            with self.assertRaises(ValueError):
                mirror.origin(url)
        with self.assertRaises(ValueError):
            mirror.scenario(dict(url="http://localhost", steps=[dict(action="eval",selector="x")]))
        self.assertIn("mirror", [x["name"] for x in connect.TOOLS])

    @unittest.skipUnless(os.environ.get("MIRROR_TEST"),"set MIRROR_TEST=1 with Playwright, Pillow and Chromium")
    def test_browser(self):
        from playwright.sync_api import sync_playwright
        exe = os.environ.get("MIRROR_TEST_CHROMIUM")
        server=ThreadingHTTPServer(("127.0.0.1",0),Page)
        self.addCleanup(server.server_close)
        self.addCleanup(server.shutdown)
        threading.Thread(target=server.serve_forever,daemon=True).start()
        url="http://127.0.0.1:"+str(server.server_port)
        server.page="""<meta name=viewport content="width=device-width, initial-scale=1">
        <style>body{background:#121721;color:white}main{width:600px}</style>
        <main><input id=cmd onkeydown="if(event.key==='Enter'&&this.value==='help')document.querySelector('button').hidden=false">
        <button hidden onclick="document.querySelector('h1').hidden=false">Archiv</button><h1 hidden>Čtení</h1></main>
        <script>console.error("fixture")</script>"""
        steps=[dict(action=a,selector=s) for a,s in [("help","#cmd"),("click","button"),("visible","h1")]]
        with tempfile.TemporaryDirectory() as tmp:
            home=Path(tmp)
            before=mirror.run(dict(url=url,steps=steps),home,exe)
            self.assertGreater(before["checks"]["mobile"]["overflow"],0,before)
            self.assertFalse(before["checks"]["desktop"]["failed"])
            self.assertTrue((Path(before["folder"])/"mobile.zip").is_file())
            args={"baseline":before["baseline"]}
            with self.assertRaises(ValueError):
                mirror.run(dict(args,url=url),home,exe)
            server.page=server.page.replace("width:600px","max-width:600px").replace('console.error("fixture")','').replace("#121721","#254237")
            after=mirror.run(args,home,exe)
            for view in mirror.VIEWS:
                self.assertFalse(after["checks"][view]["needs_review"])
                self.assertGreater(after["checks"][view]["changed_percent"],0)
            with sync_playwright() as pw:
                browser=pw.chromium.launch(executable_path=exe)
                page=browser.new_page()
                page.goto(Path(after["report"]).as_uri())
                self.assertEqual(page.locator("section").count(),2)
                page.locator("button").first.click()
                self.assertTrue(page.locator(".diff").first.is_visible())
                self.assertTrue(page.evaluate("Array.from(document.images).every(i=>i.naturalWidth>0)"))
                browser.close()
            if not exe:
                with patch.dict(os.environ, {"HOME":tmp, "PLAYWRIGHT_BROWSERS_PATH":os.environ.get("PLAYWRIGHT_BROWSERS_PATH",str(Path.home()/".cache"/"ms-playwright"))}):
                    result=connect.dispatch({"method":"tools/call","params":{"name":"mirror","arguments":{"url":url}}},home)
                    self.assertEqual([x["type"] for x in result["content"]], ["text","image","image"])
            server.page=server.page.replace("<h1 hidden>","<h2 hidden>").replace("querySelector('h1')","querySelector('h2')")
            failed=mirror.run(args,home,exe)
            self.assertIn("krok 3",failed["feedback"])
            self.assertTrue(Path(failed["checks"]["desktop"]["trace"]).is_file())


if __name__=="__main__":
    unittest.main()
