#!/usr/bin/env python3
"""Webový pult (windows/webovy-pult): každá karta stavu má barvu z téže sady „barva-…“, i pomocníci na pozadí.
Karta bez ní dostane výchozí zelený proužek, tedy „hotovo“, i když pracuje nebo má potíž."""
import pathlib
import re

web = pathlib.Path(__file__).resolve().parents[1] / "windows"
js = (web / "webovy-pult/app.js").read_text(encoding="utf-8")
css = (web / "webovy-pult/app.css").read_text(encoding="utf-8")
server = (web / "WebPultAkce.cs").read_text(encoding="utf-8-sig")

found = re.search(r"const barvaPomocnika = \{(.*?)\};", js)
assert found, "pomocníci nemají převod stavu na barvu"
colours = dict(re.findall(r'"?(\w*)"?: "([\w-]+)"', found.group(1)))
block = server[server.index('{"tone",label.StartsWith("chce")'):server.index('{"result",Shorten(result,300)}')]
tones = set(re.findall(r'\?\s*"(\w+)"', block))
assert tones == {"otazka", "riziko", "hotovo", "pracuje"}, "server posílá jiné stavy pomocníků: %s" % tones
assert not tones - set(colours), "stav bez barvy: %s" % (tones - set(colours))
for name in colours.values():
    assert ".barva-" + name in css, "app.css nezná barva-" + name
assert '"karta pomocnik barva-" + (barvaPomocnika[w.tone] ||' in js, "karta pomocníka nemá barvu stavu"
assert [t for t, c in colours.items() if c == "stav-hotovo"] == ["hotovo"], "zelená smí být jen hotovo"
print("webovy_pult_barvy_check: OK")
