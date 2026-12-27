"""Read-only desktop bridge D3. Windows UIA itself is exercised by OverlaySmoke.cs."""
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "connector"))
import connect as c


class Inspection(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.args = dict(id="0x1AF", pid=42, program="App")
        self.request = dict(method="tools/call", params=dict(name="window_inspect", arguments=self.args))
        self.node = dict(index=0, rodic=-1, typ="Window", povoleno=True, mimoObraz=False)
        self.reply = dict(vysledek="ok", prvky=[self.node], omezeno=False)

    def simulate(self, request, payload):
        self.assertRegex(request.name, r"^prvky-[a-f0-9]{32}\.txt$")
        self.assertEqual(payload.splitlines()[1:4], ["0x1AF", "42", "App"])
        request.write_text(payload)
        request.with_suffix(".json").write_text(json.dumps(self.reply))

    def call(self):
        with patch.object(c, "status", return_value={"online": True}), patch.object(c, "atomic", self.simulate):
            result = c.dispatch(self.request, self.root)
        self.assertFalse(list(self.root.iterdir()))
        return result

    def test_registered_read_only(self):
        names = [t["name"] for t in c.dispatch({"method": "tools/list"}, self.root)["tools"]]
        self.assertEqual(names.count("window_inspect"), 1)
        self.assertIn("window_activate", names)

    def test_labels_only_for_allowed_roles(self):
        self.node.update(nazev="private", value="private")
        self.reply["prvky"].extend([dict(self.node, index=1, rodic=0, typ="Edit"),
                                   dict(self.node, index=2, rodic=0, typ="Button", nazev="Uložit")])
        self.reply["omezeno"] = True
        result = self.call()
        self.assertFalse(result.get("isError"))
        text = result["content"][0]["text"]
        self.assertNotIn("private", text)
        self.assertEqual(json.loads(text)["prvky"][2]["nazev"], "Uložit")
        self.assertTrue(json.loads(text)["omezeno"])

    def test_rejections_do_not_echo_response(self):
        for reason in ("neexistuje", "vypnuto", "obsazeno", "nedostupne", "unknown"):
            self.reply.update(vysledek=reason, debug="private")
            result = self.call()
            self.assertTrue(result["isError"])
            self.assertNotIn("private", str(result))

    def test_bad_identity(self):
        for invalid in [dict(pid=True), dict(pid=0), dict(pid="42"), dict(id="0x0"), dict(id="-1"),
                        dict(program="app\nother"), dict(program=""), dict(extra="x")]:
            with self.assertRaises(ValueError):
                c.inspect_window(self.root, dict(self.args, **invalid), {"online": True})
        self.assertFalse(list(self.root.iterdir()))

    def test_bad_response(self):
        for nodes in [[], [dict(self.node, rodic=0)], [self.node]*181, [None]]:
            self.reply["prvky"] = nodes
            self.assertTrue(self.call()["isError"])

    def test_sparse_indexes_and_parents(self):
        # Abyssa vynechává obálky a větve mimo obraz: indexy rostou s mezerami, rodic = některý dřívější vypsaný index.
        self.reply["prvky"].extend([dict(self.node, index=5, rodic=0, typ="ToolBar"),
                                   dict(self.node, index=9, rodic=5, typ="Button", nazev="Zpět"),
                                   dict(self.node, index=40, rodic=0, typ="Document")])
        result = self.call()
        self.assertFalse(result.get("isError"))
        self.assertEqual([n["index"] for n in json.loads(result["content"][0]["text"])["prvky"]], [0, 5, 9, 40])
        for bad in ([dict(self.node, index=5, rodic=7, typ="Button")],          # rodic není vypsaný
                    [dict(self.node, index=0, rodic=0, typ="Button")],          # index neroste
                    [dict(self.node, index=c.CONTROL_MAX_INDEX + 1, rodic=0, typ="Button")]):
            self.reply["prvky"] = [self.node] + bad
            self.assertTrue(self.call()["isError"])

    def test_name_filter_line(self):
        sent = []
        def simulate(request, payload):
            sent.append(payload.splitlines())
            self.simulate(request, payload)
        self.args["nazev"] = " Přehrát "
        with patch.object(c, "status", return_value={"online": True}), patch.object(c, "atomic", simulate):
            result = c.dispatch(self.request, self.root)
        self.assertFalse(result.get("isError"))
        self.assertEqual(len(sent[0]), 6)
        self.assertEqual(c.base64.b64decode(sent[0][5][1:]).decode(), "Přehrát")
        for bad in ("x" * 61, "a\nb", 5):
            with self.assertRaises(ValueError):
                c.inspect_window(self.root, dict(self.args, nazev=bad), {"online": True})

    def test_submit_registered(self):
        tools = {t["name"]: t for t in c.dispatch({"method": "tools/list"}, self.root)["tools"]}
        self.assertEqual(set(tools["submit"]["inputSchema"]["properties"]), {"snimek", "index"})
        self.assertIn("nazev", tools["window_inspect"]["inputSchema"]["properties"])

    def test_offline(self):
        self.assertTrue(c.inspect_window(self.root, self.args, {"online": False})[1])
        self.assertFalse(list(self.root.iterdir()))

    def test_expired_request_removed(self):
        with patch.object(c.time, "monotonic", side_effect=[0, 11]):
            self.assertTrue(c.inspect_window(self.root, self.args, {"online": True})[1])
        self.assertFalse(list(self.root.iterdir()))


    def test_action_and_single_use(self):
        token = "b"*32
        self.reply["snimek"] = token
        self.assertIn(token, self.call()["content"][0]["text"])
        args = dict(snimek=token, index=0, text="Žluťoučký")
        def respond(path, payload):
            if path.name.startswith("prvky-"):
                self.reply["snimek"] = "c"*32
                return self.simulate(path, payload)
            self.assertTrue(path.name.startswith("akceui-"))
            client, ticket, index, op, value = payload.splitlines()
            self.assertEqual((client, ticket, index, op), (c.CONTROL_CLIENT, token, "0", "type"))
            self.assertEqual(c.base64.b64decode(value[1:]).decode(), args["text"])
            path.write_text(payload)
            path.with_suffix(".json").write_text('{"vysledek":"ok"}')
        with patch.object(c, "atomic", side_effect=respond) as write:
            result = c.control_action(self.root, "type", args, {"online": True})
            self.assertFalse(result[1])
            self.assertIn("c"*32, result[0])
            self.assertTrue(c.control_action(self.root, "type", args, {"online": True})[1])
            self.assertEqual(write.call_count, 2)
        self.assertFalse(list(self.root.iterdir()))

    def test_scroll_steps(self):
        """quest:253: víc kroků jedním voláním; jeden krok se posílá postaru, ať mu rozumí i starší Abyssa."""
        tool = {t["name"]: t for t in c.TOOLS}["scroll"]["inputSchema"]
        self.assertEqual(tool["required"], ["snimek", "index", "direction"])
        self.assertEqual(tool["properties"]["kroky"]["maximum"], 10)
        sent = []
        def respond(path, payload):
            if path.name.startswith("prvky-"):
                return self.simulate(path, payload)
            sent.append(c.base64.b64decode(payload.splitlines()[4][1:]).decode())
            path.with_suffix(".json").write_text('{"vysledek":"ok"}')
        for extra in ({}, {"kroky": 1}, {"kroky": 7}):
            self.reply["snimek"] = "e"*32
            self.call()
            args = dict(snimek="e"*32, index=0, direction="down", **extra)
            with patch.object(c, "atomic", side_effect=respond):
                self.assertFalse(c.control_action(self.root, "scroll", args, {"online": True})[1])
        self.assertEqual(sent, ["down", "down", "down 7"])
        for bad in (0, 11, "3", True, 2.0):
            with self.assertRaises(ValueError):
                c.control_action(self.root, "scroll", dict(args, kroky=bad), {"online": True})
        with self.assertRaises(ValueError):   # kroky patří jen k posunu
            c.control_action(self.root, "click", dict(snimek="e"*32, index=0, kroky=2), {"online": True})

    def test_action_validation(self):
        for tool, extra in [("click", {"x": 1}), ("type", {"text": "a\nb"}), ("scroll", {"direction": "bad"}),
                            ("key", {"shortcut": ""}), ("click", {"index": True})]:
            args = {"snimek": "a"*32, "index": 1, **extra}
            with self.assertRaises(ValueError):
                c.control_action(self.root, tool, args, {"online": True})
        self.assertFalse(list(self.root.iterdir()))

    def test_no_ticket_or_stale(self):
        self.call()
        args = {"snimek": "d"*32, "index": 0}
        self.assertTrue(c.control_action(self.root, "click", args, {"online": True})[1])
        self.reply["snimek"] = args["snimek"]
        self.call()
        def stale(path, payload):
            path.with_suffix(".json").write_text('{"vysledek":"stale"}')
        with patch.object(c, "atomic", side_effect=stale):
            result = c.control_action(self.root, "click", args, {"online": True})
        self.assertTrue(result[1])
        self.assertIn("stale", result[0])
        self.assertFalse(c.CONTROL_TICKET)

    def test_wait_visible(self):
        self.reply["prvky"].append(dict(self.node, index=1, rodic=0, typ="Button", nazev="OK", zkratka="Alt+O"))
        self.request["params"].update(name="wait_for", arguments=dict(self.args, typ="Button", nazev="OK"))
        self.assertIn("Alt+O", self.call()["content"][0]["text"])

    def test_wait_sends_name_filter(self):
        """D5 (quest 144): nazev jde Abysse jako filtr čtení, ať velká stránka stihne čas."""
        sent = []
        original = self.simulate
        self.simulate = lambda request, payload: (sent.append(payload), original(request, payload))
        self.reply["prvky"].append(dict(self.node, index=1, rodic=0, typ="Button", nazev="Pozastavit (k)"))
        self.request["params"].update(name="wait_for",
                                      arguments=dict(self.args, typ="Button", nazev="Pozastavit (k)", limit=3))
        self.assertFalse(self.call().get("isError"))
        self.assertEqual(sent[0].splitlines()[5], "b" + c.base64.b64encode("Pozastavit (k)".encode()).decode())

    def test_wait_limit(self):
        for bad in (0, 31, "5", 2.5):
            with self.assertRaises(ValueError):
                c.wait_control(self.root, dict(self.args, typ="Button", limit=bad), {"online": True})
        with patch.object(c, "status", return_value={"online": True}), patch.object(c, "atomic", self.simulate), \
                patch.object(c.time, "sleep"):
            msg, failed = c.wait_control(self.root, dict(self.args, typ="Button", nazev="Nic", limit=1), {"online": True})
        self.assertTrue(failed)
        self.assertIn("1 s", msg)

    def test_unknown_action_does_not_retry(self):
        self.reply["snimek"] = "f"*32
        self.call()
        with patch.object(c.time, "monotonic", side_effect=[0, 11]):
            msg, failed = c.control_action(self.root, "click", dict(index=1, snimek="f"*32), {"online": True})
        self.assertTrue(failed)
        self.assertIn("neopakuj", msg)
        self.assertFalse(list(self.root.iterdir()))
        self.assertFalse(c.CONTROL_TICKET)


if __name__ == "__main__":
    unittest.main()
