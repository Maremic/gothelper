#!/usr/bin/env python3
"""Stránka pultu anglicky (windows/webovy-pult/slova-en.txt): každý text stránky a každá hláška serveru má překlad, v češtině se nic nemění.
Chybějící řádek slovníku stránka tiše ukáže česky, proto ho má najít test. Kontroluje se skutečný kód T() a P() z app.js, potřebuje node."""
import json
import pathlib
import re
import shutil
import subprocess
import sys

root = pathlib.Path(__file__).resolve().parents[1]
web = root / "windows" / "webovy-pult"
sys.path.insert(0, str(root / "connector"))
import pult  # noqa: E402

DIACRITICS = re.compile("[áčďéěíňóřšťúůýžÁČĎÉĚÍŇÓŘŠŤÚŮÝŽ„]")
js = (web / "app.js").read_text(encoding="utf-8")
code = "\n".join(line for line in js.split("\n") if not line.lstrip().startswith("//"))
rows = [line.split("\t") for line in (web / "slova-en.txt").read_text(encoding="utf-8").splitlines() if line and line[0] != "#"]
assert all(len(row) == 2 and row[1] for row in rows), [row for row in rows if len(row) != 2]
words = dict(rows)
assert len(words) == len(rows), "klíč dvakrát: %s" % sorted({k for k, _ in rows if [r[0] for r in rows].count(k) > 1})
for key, value in rows:
    assert set(re.findall(r"\{\d\}", key)) == set(re.findall(r"\{\d\}", value)), "proměnné: " + key
    assert not DIACRITICS.search(value), "v překladu zbyla čeština: " + value

# 1) Texty stránky: každý český řetězec v app.js jde přes T() a má překlad; totéž pevné texty index.html.
literals = {m.replace('\\"', '"') for m in re.findall(r'"((?:[^"\\\n]|\\.)*)"', code)}
# Text, který se s T() jen porovnává nebo hledá ve stavu (Povolit, Odeslat), je ve slovníku také.
missing = sorted(text for text in literals if DIACRITICS.search(text) and text not in words and "(.*)" not in text)
assert not missing, "app.js bez překladu: %s" % missing
for text in ("Zastavit", "Zahodit", "Poslat", "Zadat", "Zapsat", "Navrhnout", "Vyfotit okno", "Nefotit", "Jen zapsat", "Ignorovat", "Po jednom", "Za 10 min"):
    assert text in words and re.search(r'T\([^)]*"%s"|\["\w+", "%s"\]' % (text, text), code), "nejde přes T(): " + text
page = re.sub(r"<script.*?</script>", "", (web / "index.html").read_text(encoding="utf-8"), flags=re.S)
for text in filter(None, (part.strip() for part in re.findall(r">([^<]+)<", page))):
    assert text in words, "index.html bez překladu: " + text

# 2) Hlášky serverů: celé texty z kódu a k tomu věty skládané z proměnných.
said = set()
for name, encoding in (("windows/WebPult.cs", "utf-8-sig"), ("windows/WebPultAkce.cs", "utf-8-sig")):
    source = "\n".join(line for line in (root / name).read_text(encoding=encoding).splitlines() if not line.lstrip().startswith("//"))
    said |= set(re.findall(r'return "(?:ok|chyba)\\t([^"]+)";', source))
    said |= set(re.findall(r'answer\(\d+,(?:true|false),"([^"]+)"', source))
    for block in re.findall(r"internal static string WebPult(?:Forgery|\w*Refusal)\(.*?\n    \}", source, flags=re.S):
        if "WebPultRefusal(" not in block:   # ta se překládá na serveru, stránka se vůbec neotevře
            said |= {text for text in re.findall(r'(?:return |[?:])"([^"]{12,})"(?=[;:])', block)}
    # i věty uvnitř podmínek: "ok\\t"+(a?"Zahozeno.":"Předáno.")
    said |= {text for text in re.findall(r'(?<!T\()"([A-ZÁ-Ž„](?:[^"\\\n]|\\.)*[.…])"(?![+,)])', source) if DIACRITICS.search(text) and "WebPult.cs" not in name}
for name in ("pult_akce.py", "pult.py"):
    source = (root / "connector" / name).read_text(encoding="utf-8")
    said |= set(re.findall(r'(?:Refused\(|(?:True|False), |return )"([^"]*[a-zěščřžýáíéů][.)…])"', source))
assert len(said) > 70, "hlášky v kódu nenašel: %d" % len(said)
said |= {"Quest #12 odškrtnut.", "Quest #12 vrácen mezi otevřené.", "Quest #12 už je hotový nebo není.", "Odesílám do „Web · díl 2“…", "Předáno: Povolit",
         "Odesláno do „Web“. Vezme to, až dokončí, na čem pracuje.", "Klávesa Up → okno „Web · díl 2“.", "Klávesa Up → „Web“.", "Predat: „Web“ – průběh v hláškách.",
         "Zastavuji pomocníka w-api (jeho worktree s prací zůstává).", "QueryException v Order.php:212: řeší se #14.", "Příkazy „!…“ se odsud nespouštějí, napiš je do terminálu.",
         "Požadavek přišel z cizí stránky (cross-site).", "Návrh odpovědi hotový (prodej).", "Mail odeslán (Dotaz).",
         # štítky (pult_stav.py, PultWorkers.cs, ProdWatch.cs, ProdErrors.cs)
         "ptá se · zavřená, odpověď ji otevře · 31. 12. 09:10", "navazuje v nové session · 14:05", "stojí? · od 14:05", "pracuje · čte · krok před 3 min",
         "stojí 12 min", "chce povolení (karta níž)", "hotovo · 14:05", "14× za 10 min", "vrátila se po opravě abc1234", "řeší se #14", "Sleduji web · 5 různých chyb od začátku sledování",
         "web ⎇ 0123456 (bez větve)", "„Web“ (větev main): a.py, b.py, c.py a další 2", "Odeslat do Slack · obecne (@x)", "nový, mimo git", "předáno → díl 3", "díl 2"}
stav = (root / "connector" / "pult_stav.py").read_text(encoding="utf-8")
said |= set(re.findall(r'"([^"]+)"', re.search(r"ACTIVITY = \{.*?\}", stav, re.S).group())) - {"think", "read", "write", "run", "push", "web", "agent", "tool", "waiting"}

node = shutil.which("node")
if not node:
    raise SystemExit("webovy_pult_jazyk_check: slovník OK, překlad hlášek přeskočen (chybí node)")
helpers = js[js.index("const slova = new Map()"):js.index("function prelozStranku()")]
script = """const mistni = true; const fs = require("fs"); const [slovnik, texty] = JSON.parse(fs.readFileSync(0, "utf8"));
global.fetch = async () => ({ ok: true, text: async () => slovnik });
""" + helpers + """nactiSlova().then(() => console.log(JSON.stringify({ p: texty.map(P), feed: jenText("14:05:01 · Odesílám do „A · díl 2“…"), jmeno: jmeno("hotovo · díl 2"),
  t: T("poprvé {0} · naposledy {1}", "12-30", "$& {0}") })));"""


def translate(dictionary, texts):
    done = subprocess.run([node, "-e", script], input=json.dumps([dictionary, texts]), capture_output=True, encoding="utf-8", timeout=30)
    assert done.returncode == 0, done.stderr
    return json.loads(done.stdout)


texts = sorted(said)
english = translate(pult.page_file(web, "slova.txt", "en").read_text(encoding="utf-8"), texts)
left = [(cs, en) for cs, en in zip(texts, english["p"]) if DIACRITICS.search(en.replace("Web · díl 2", "")) or cs == en]
assert not left, "hlášky bez překladu: %s" % left
found = dict(zip(texts, english["p"]))
assert found["Odesílám do „Web · díl 2“…"] == "Sending to “Web · díl 2”…", "název session se nepřekládá"
assert found["pracuje · čte · krok před 3 min"] == "working · reading · last step 3 min ago"
assert found["Sleduji web · 5 různých chyb od začátku sledování"] == "Watching web · 5 different errors since watching began"
assert english["feed"] == "14:05:01 · Sending to “A · díl 2”…" and english["jmeno"] == "hotovo · part 2", english
assert english["t"] == "first 12-30 · last $& {0}", english["t"]
czech = translate(pult.page_file(web, "slova.txt", "cs").read_text(encoding="utf-8"), texts)
assert czech["p"] == texts and czech["t"] == "poprvé 12-30 · naposledy $& {0}", "česky se nesmí nic změnit"
assert pult.page_file(web, "slova.txt", "de").name == "slova.txt" and pult.page_file(web, "app.js", "en").name == "app.js"
manifests = [json.loads(pult.page_file(web, "manifest.webmanifest", code).read_text(encoding="utf-8")) for code in ("cs", "en")]
assert [m.pop("lang") for m in manifests] == ["cs", "en"]
for text in ("name", "short_name", "description"):
    assert manifests[0].pop(text) != manifests[1].pop(text)
assert manifests[0] == manifests[1], "manifesty se smí lišit jen texty"
print("webovy_pult_jazyk_check: OK (%d textů, %d hlášek)" % (len(rows), len(texts)))
