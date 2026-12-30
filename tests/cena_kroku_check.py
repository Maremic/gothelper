#!/usr/bin/env python3
"""Cena dalšího kroku session (connector/connect.py step_price, quest:306), bez Abyssy a bez Clauda.
Spuštění: python3 tests/cena_kroku_check.py  → CENA-OK.

Proč: dlouhá session po hodině stání načítá celý rozhovor znovu a krok pak stojí i 40× víc. Číslo má být podle ceníku,
a když ho nejde spočítat (neznámý model, po kompaktaci), nesmí se ukázat žádné – ani staré."""
import contextlib
import hashlib
import importlib.util
import io
import json
import os
import sys
import tempfile
import time
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("cena_kroku_check: " + str(what))


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    home, root = tmp / "home", tmp / "Gothelper" / "most"
    home.mkdir(parents=True), root.mkdir(parents=True)
    os.environ.update(HOME=str(home), GOTHELPER_BRIDGE_DIR=str(root))
    for name in ("CLAUDE_CONFIG_DIR", "GOTHELPER_QUIET"):
        os.environ.pop(name, None)
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)
    now = int(time.time())
    price, context = (root / (kind + hashlib.sha256(b"s1").hexdigest()[:32] + ".txt") for kind in ("cena-", "context-"))
    settings = root.parent / "ceny.txt"

    def line(model="claude-opus-5-6", tokens=150000, usage=True, fast=False, **cache):
        data = {"session_id": "s1", "model": {"id": model}, "fast_mode": fast,
                "context_window": {"used_percentage": 15, "total_input_tokens": tokens,
                                   "current_usage": {"input_tokens": tokens} if usage else None},
                "prompt_cache": dict({"warm": True, "ttl": "1h", "expires_at": now + 3000, "recache_tokens_if_cold": tokens}, **cache)}
        out, sys.stdin = io.StringIO(), io.StringIO(json.dumps(data))
        try:
            with contextlib.redirect_stdout(out):
                connect.statusline(root)
        finally:
            sys.stdin = sys.__stdin__
        return out.getvalue()

    def saved():
        warm, cold, expires = price.read_text(encoding="utf-8").split()
        return round(float(warm), 6), round(float(cold), 6), int(expires)

    check("krok" not in line() and not price.exists(), "výchozí stav je vypnuto")
    text = settings.read_text(encoding="utf-8").replace("\ncena = vypnuto", "\ncena = zapnuto")
    settings.write_text(text, encoding="utf-8")
    shown = line()
    check(saved() == (0.03, 1.2, now + 3000), "Opus 5.6, 150 tis. tokenů: " + str(saved()))
    check("krok ~0,03 $" in shown and "~1,20 $" in shown and "kontext 15 %" in shown, shown)
    check(context.read_text() == "15\n", "soubor s procentem zůstává jen číslo: " + repr(context.read_text()))
    shown = line(warm=False, expires_at=now - 5)
    check("krok ~1,20 $" in shown and "0,03" not in shown, "vychladlá cache = jen plná cena: " + shown)
    line(ttl="5m")
    check(saved()[1] == 0.75, "zápis pětiminutové cache je levnější")
    line(fast=True)
    check(saved()[:2] == (0.06, 2.4), "fast režim dvojnásobek: " + str(saved()))
    line("claude-haiku-5-5", 100000)
    check(saved()[:2] == (0.001, 0.02), "Haiku do 100 tis.: " + str(saved()))
    line("claude-haiku-5-5", 200000)
    check(saved()[:2] == (0.01, 0.2), "Haiku nad 100 tis.: " + str(saved()))
    line("claude-opus-5-6[1m]")
    check(saved()[0] == 0.03, "přípona okna nemění cenu")

    for what, args in (("neznámý model", {"model": "claude-neznamy-9"}), ("po kompaktaci", {"usage": False}),
                       ("neznámá velikost po kompaktaci", {"recache_tokens_if_cold": None}),
                       ("cache se nehlásí", {"warm": False, "ttl": None, "expires_at": None})):
        line()
        shown = line(**args)
        check(not price.exists() and "krok" not in shown and "kontext 15 %" in shown, what + ": " + shown)

    settings.write_text(text + "\nclaude-neznamy-9 = 1 / 2 / 3 / 0,5\nclaude-opus-5-6 = 8 / 10 / 16 / 0.4\nclaude-sonnet-5-6 = nesmysl\n", encoding="utf-8")
    line("claude-neznamy-9", 1000000)
    check(saved()[:2] == (0.5, 3.0), "vlastní cena modelu: " + str(saved()))
    line()
    check(saved()[:2] == (0.06, 2.4), "vlastní cena přebije vestavěnou")
    line("claude-sonnet-5-6")
    check(saved()[:2] == (0.015, 0.6), "rozbitý řádek = vestavěná cena: " + str(saved()))
    settings.write_text(text.replace("\ncena = zapnuto", "\ncena = vypnuto"), encoding="utf-8")
    check("krok" not in line() and not price.exists(), "vypínač")
    settings.write_text(text, encoding="utf-8")

    line()
    connect.drop_leftovers(root, price.stem[len("cena-"):])
    check(not price.exists(), "cena skončené session se uklidí")
    os.environ["GOTHELPER_QUIET"] = "1"
    line()
    check(not price.exists(), "tichá session nic nezapisuje")
print("CENA-OK")
