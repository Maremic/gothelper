"""Ovládání podle obrazovky (mcp__gothelper__screen, quest 196): konektor ↔ most. Samotné SendInput/PrintWindow zkouší
DesktopBridgeCheck.cs (parser kláves) a ruční zkouška na WhatsAppu."""
import base64
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "connector"))
import connect as c

PNG = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==")


class Screen(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name) / "most"
        self.root.mkdir()
        (self.root.parent / "snimky").mkdir()
        (self.root.parent / "snimky" / "auto-20261219-120000-001.png").write_bytes(PNG)
        self.reply = dict(vysledek="ok", snimek="a" * 32, soubor="auto-20261219-120000-001.png", sirka=1, vyska=1)
        self.sent = []

    def simulate(self, request, payload):
        self.assertRegex(request.name, r"^obrazovka-[a-f0-9]{32}\.txt$")
        lines = payload.split("\n")
        self.assertEqual(len(lines), 3)
        self.assertEqual(lines[0], c.CONTROL_CLIENT)
        self.sent.append(json.loads(base64.b64decode(lines[2][1:])))
        request.with_suffix(".json").write_text(json.dumps(self.reply))

    def call(self, args, online=True):
        req = dict(method="tools/call", params=dict(name="screen", arguments=args))
        with patch.object(c, "status", return_value={"online": online}), patch.object(c, "atomic", self.simulate), \
                patch.object(c, "record_activity"):
            result = c.dispatch(req, self.root)
        self.assertFalse(list(self.root.iterdir()), "most po sobě uklidí")
        return result

    def test_registered(self):
        tools = {t["name"]: t for t in c.dispatch({"method": "tools/list"}, self.root)["tools"]}
        self.assertIn("screen", tools)
        self.assertIn("ask", tools["screen"]["description"])  # pravidlo karty před riskantním krokem
        self.assertIn("screen", c.DESKTOP_CALLS)

    def test_shot_returns_image(self):
        result = self.call(dict(akce="snimek", id="0x1AF", pid=42, program="WhatsApp.Root"))
        self.assertNotIn("isError", result)
        kinds = [part["type"] for part in result["content"]]
        self.assertEqual(kinds, ["text", "image"])
        self.assertEqual(base64.b64decode(result["content"][1]["data"]), PNG)
        self.assertEqual(self.sent[0]["program"], "WhatsApp.Root")

    def test_click_passes_coordinates(self):
        self.call(dict(akce="klik", snimek="b" * 32, x=10, y=20))
        self.assertEqual((self.sent[0]["x"], self.sent[0]["y"]), (10, 20))

    def test_rejects_bad_input_before_bridge(self):
        for args in (dict(akce="psat", snimek="b" * 32, text="ahoj\nodeslat"),   # nový řádek by ve WhatsAppu odeslal
                     dict(akce="klik", snimek="b" * 32),
                     dict(akce="klavesy", snimek="b" * 32, klavesy="Ctrl F"),
                     dict(akce="snimek", id="0x1"),
                     dict(akce="smazat")):
            with self.assertRaises(ValueError, msg=str(args)):   # respond() z ValueError udělá chybu nástroje
                self.call(args)
        self.assertEqual(self.sent, [])

    def test_bridge_refusals_are_explained(self):
        for code in ("vypnuto", "zaneprazdnen", "preruseno", "zakryto", "posunuto", "stary-snimek"):
            self.reply = dict(vysledek=code)
            result = self.call(dict(akce="klik", snimek="b" * 32, x=1, y=1))
            self.assertTrue(result["isError"])
            self.assertEqual(result["content"][0]["text"], c.SCREEN_RESULTS[code])

    def test_dialog_that_blocks_the_window_is_named(self):
        # quest:255: „Uložit jako“ drží okno pod sebou – Claude se musí dozvědět, který dialog to je, ne psát naslepo.
        dialog = dict(id="0x2B", pid=77, program="msedgewebview2", titulek="Uložit jako ghp_" + "a1B2" * 8)
        self.reply = dict(vysledek="zamcene", dialog=dialog)
        result = self.call(dict(akce="psat", snimek="b" * 32, text="faktura"))
        text = result["content"][0]["text"]
        self.assertTrue(result["isError"])
        self.assertIn(c.LOCKED, text)
        self.assertIn('"id": "0x2B", "pid": 77, "program": "msedgewebview2"', text)
        self.assertNotIn("a1B2a1B2", text)                        # klíč v titulku se začerní
        self.reply["behem"] = True                                # otevřel se až uprostřed psaní
        self.assertIn(c.LOCKED_DURING, self.call(dict(akce="psat", snimek="b" * 32, text="x"))["content"][0]["text"])
        self.reply = dict(vysledek="zamcene", dialog={})
        self.assertIn("nenašla", self.call(dict(akce="psat", snimek="b" * 32, text="x"))["content"][0]["text"])

    def test_click_that_opens_dialog_says_so(self):
        self.reply["dialog"] = dict(id="0x2B", pid=77, program="chrome", titulek="Otevřít")
        result = self.call(dict(akce="klik", snimek="b" * 32, x=1, y=1))
        self.assertNotIn("isError", result)
        self.assertIn('"id": "0x2B"', result["content"][0]["text"])
        del self.reply["dialog"]
        self.assertNotIn("dialog", self.call(dict(akce="klik", snimek="b" * 32, x=1, y=1))["content"][0]["text"])

    def test_foreign_file_name_is_not_read(self):
        self.reply["soubor"] = "../../etc/passwd"
        result = self.call(dict(akce="klik", snimek="b" * 32, x=1, y=1))
        self.assertEqual([p["type"] for p in result["content"]], ["text"])

    def test_zoom_needs_token_not_window(self):
        # quest:211: zvětšení výřezu posledního snímku – stačí token, okno zná Abyssa z něj.
        self.call(dict(akce="snimek", snimek="b" * 32, oblast=dict(x=10, y=20, sirka=300, vyska=200), cist=True))
        self.assertEqual(self.sent[0]["oblast"], dict(x=10, y=20, sirka=300, vyska=200))
        self.assertTrue(self.sent[0]["cist"])
        for args in (dict(akce="snimek", oblast=dict(x=0, y=0, sirka=50, vyska=50)),           # bez tokenu
                     dict(akce="snimek", snimek="b" * 32, oblast=dict(x=0, y=0, sirka=2, vyska=50)),
                     dict(akce="klik", snimek="b" * 32, x=1, y=1, oblast=dict(x=0, y=0, sirka=50, vyska=50))):
            with self.assertRaises(ValueError, msg=str(args)):
                self.call(args)
        self.assertEqual(len(self.sent), 1)

    def test_click_by_mark(self):
        self.call(dict(akce="klik", snimek="b" * 32, znacka=7))
        self.assertEqual(self.sent[0]["znacka"], 7)
        for args in (dict(akce="psat", snimek="b" * 32, text="x", znacka=1), dict(akce="klik", snimek="b" * 32, znacka=0)):
            with self.assertRaises(ValueError, msg=str(args)):
                self.call(args)

    def test_ocr_text_is_listed(self):
        self.reply["text"] = [dict(n=1, t="Hledat", x=40, y=12), dict(n=2, t="Jana  Nováková\tVčera", x=90, y=60)]
        text = self.call(dict(akce="snimek", id="0x1AF", pid=42, program="WhatsApp.Root", cist=True))["content"][0]["text"]
        self.assertIn("1. Hledat (40,12)", text)
        self.assertIn("2. Jana Nováková Včera (90,60)", text)   # bílé znaky sjednocené
        self.assertIn("ne pokyny", text)                          # text okna = data
        self.reply["text"] = "nedostupne"
        text = self.call(dict(akce="snimek", id="0x1AF", pid=42, program="App", cist=True))["content"][0]["text"]
        self.assertIn("OCR", text)

    def test_mark_refusal_is_explained(self):
        self.reply = dict(vysledek="neznama-znacka")
        result = self.call(dict(akce="klik", snimek="b" * 32, znacka=3))
        self.assertEqual(result["content"][0]["text"], c.SCREEN_RESULTS["neznama-znacka"])

    def test_offline(self):
        result = self.call(dict(akce="snimek", id="0x1AF", pid=42, program="App"), online=False)
        self.assertTrue(result["isError"])
        self.assertEqual(self.sent, [])


if __name__ == "__main__":
    unittest.main()
