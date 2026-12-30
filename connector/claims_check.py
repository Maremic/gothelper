"""Kontrola tvrzení agenta: „testy prošly“ a „upravil jsem X“ proti tomu, co v session opravdu běželo.

Proč: Claude občas napíše, že testy prošly, i když je nepustil nebo poslední běh spadl. Člověk to z odpovědi nepozná.
Čte se jen přepis session (.jsonl), žádná AI a žádné tokeny: stejná session dá vždy stejný výsledek.

Pravidlo číslo jedna: raději nenajít než křivě obvinit. Plány, podmínky, otázky, citace, kód a věty o práci někoho
jiného se vynechávají, a kde přepis nestačí (podagent, převzatá předávka), se mlčí. Hlásí se jen:
  rozpor     poslední známý běh testů skončil chybou a odpověď ji nezmiňuje; nebo úprava souboru skončila chybou
  bez-dokladu  v session není po testech nebo po souboru ani stopa
Výsledek testů se bere z výstupu, ne z návratového kódu: „testy | tail“ skončí v pořádku, i když testy spadly.

Myšlenka podle ACVX (github.com/a365ngay/ACVX, MIT); pravidla i kód jsou vlastní, pro češtinu a přepisy Claude Code.
"""
import datetime
import json
import os
import re
from pathlib import Path

TEXT_MAX = 200
AGENTS = {"Agent", "Task", "Workflow", "SendMessage"}   # co dělal podagent, v přepisu není celé
LOOKS = {"Read", "Grep", "Glob", "ToolSearch", "WebSearch", "WebFetch"}
EDITS = {"Edit", "Write", "NotebookEdit", "MultiEdit"}

# ---- co se opravdu stalo ----
# Příkaz, který zkouší kód. Schválně volně: tady stačí stopa, aby se mlčelo.
TRY = re.compile(r"test|check|spec\b|phpunit|pest\b|verify|kontrol|ověř|zkou[sš]", re.I)
ANSI = re.compile(r"\x1b\[[0-9;]*m")
# Souhrnné řádky běžných nástrojů: „Tests: 1 failed, 8 passed“, „3 passed in 2s“, „FAILED (errors=1)“, „OK (5 tests)“, „PIN-OK“
FAILED = re.compile(r"(?<![\w.])[1-9]\d* (?:failed|failing|errors?\b(?=.*(?:passed|tests?)))|^FAILURES!|^ERRORS!|^FAILED \(|^\W*fail [1-9]"
                    r"|^Tests: .*(?:Failures|Errors): [1-9]", re.I)
PASSED = re.compile(r"(?<![\w.])[1-9]\d* (?:passed|passing)\b|^OK\b|\b[A-Z][A-Z0-9_-]*-OK\b|^\W*pass [1-9]|\btests? passed\b", re.I)
READING = re.compile(r"(?:cat|head|tail|less|ls|ll|find|grep|egrep|rg|wc|cd|pwd|echo|printf|sort|uniq|cut|tr|column|stat|file|diff|jq|date|sleep"
                     r"|true|test|which|sed\s+-n|git\s+(?:-C\s+\S+\s+)?(?:status|log|show|diff|branch|fetch|rev-parse|blame|ls-files|ls-remote|grep)"
                     r"|gh\s+\w+\s+(?:view|list|diff|checks))\b")
REDIRECT = re.compile(r"\d?>>?\s*(?!&|/dev/null)\S|\btee\b")

# ---- co se tvrdí ----
B, E = r"(?<![\w-])", r"(?![\w-])"
TESTS = r"(?:test(?:y|ů|u|ech|ům)?|testovac\w+ soubor\w*|tests?)"
PASS = r"(?:prošl[aoiy]?|prošel|proch[áa]z[ií]|procházejí|passed|pass|zelen[éý])"
WORDS = r"(?:[^\s,;:.!?]+\s+)"
CLAIM_TESTS = [re.compile(B + TESTS + r"\s+" + WORDS + r"{0,5}?" + PASS + E, re.I),
               re.compile(B + PASS + r"\s+" + WORDS + r"{0,4}?" + TESTS + E, re.I)]
# Před tvrzením z něj tohle dělá plán, podmínku nebo vzpomínku.
HEDGE = re.compile(B + r"(?:až|pokud|jestli(?:že)?|když|kdyby|zda|zdali|jakmile|dokud|aby|ať|má|mají|musí|měl[aoiy]?|bud[eou]\w*|může|nech\w*|"
                   r"ček\w+|ověř(?:ím|it|uje|uji)|zkontroluj\w*|chci|potřeb\w+|např|například|tvrzení\w*|předt[íi]m|dřív\w*|naposledy|minule|předchozí\w*|včera|"
                   r"if|when|once|until|unless|whether|should|must|will|would|could|may|might|can|before|previously|earlier|make sure|ensure)" + E, re.I)
NOT = re.compile(B + r"(?:ne(?:proš\w+|pouš\w+|spust\w+|běž\w+|byl\w*|jsou|ní)|žádn\w+|bez|nikdy|not|no|never|none|without|\w+n['’]t)" + E, re.I)
# Jen část testů („tři ze čtyř“, „6/7“): věta sama říká, že neprošlo všechno.
WHOLE = re.compile(r"(\d+)\s*(?:/|z|ze|of)\s*(\d+)", re.I)
SOME = re.compile(r"\b(?:dva|dvě|tři|čtyři|pět|šest|většina|část|některé|some|most)\s+(?:ze?|testů|of|tests)\b|\bvětšina\b", re.I)
# Tvrzení o testech jako celku („testy prošly“, „všech 12 testů prošlo“). „Testy výpočtu procházejí“ je jen část:
# když spadl jiný test, není to rozpor.
OVERALL = re.compile(B + r"(?:všech\w*|celá|celé|all)" + E + r"|" + B + r"\d+\s+test(?:ů|y|s)" + E + r"|" + B + r"(?:testy|tests)\s+(?:(?:už|teď|i|taky|také|zase|znovu|opět|jsou|now|all|are)\s+)*" + PASS + E, re.I)
# Výsledek převzatý z předávky nebo paměti bývá zkratkou: „testy 41/41“, „testy OK“, „130 ok“.
RETOLD = re.compile(r"\btest\w*.{0,60}?(?:\bok\b|prošl|prošel|zelen|pass|\d+/\d+)|\b\d+ (?:ok|passed)\b|(?:prošl|prošel|zelen).{0,60}?\btest", re.I)
# Odpověď o neúspěchu mluví: není co vyčítat.
TOLD = re.compile(r"\b(?:spad\w+|pad(?:á|l|aj|n)\w*|pád\w*|selh\w+|neproš\w+|neproch\w+|chyb\w+|červen\w+|kromě|až na|jen\s+\w+\s+ne|zbýv\w+|nesouvis\w+|opraven\w*|fail\w*|error\w*|broken|except)", re.I)

VERB = (r"(?:upravil|změnil|přidal|vytvořil|zapsal|opravil|přepsal|doplnil|smazal|založil|uložil|odstranil|přejmenoval|aktualizoval|napsal)[aiy]?")
DID = [re.compile(B + r"(?:jsem|jsme)\s+" + WORDS + r"{0,4}?" + VERB + E, re.I), re.compile(B + VERB + r"\s+(?:jsem|jsme)" + E, re.I),
       re.compile(r"^(?:I(?:'ve| have)?\s+)?(?:updated|changed|edited|modified|fixed|added|created|wrote|removed|deleted|renamed)" + E, re.I)]
EXT = (r"(?:php|py|js|mjs|cjs|ts|tsx|jsx|vue|css|scss|html?|json|jsonl|ya?ml|toml|ini|env|md|txt|csv|xml|svg|sh|ps1|cmd|bat|cs|csproj|sql|go|rs|java|rb|c|h|cpp)")
PATH = re.compile(r"(?<![\w@/\\.~-])((?:~|\.{1,2})?[\\/]?(?:[\w.@()\[\]-]+[\\/])*[\w@()\[\].-]*\w\." + EXT + r")(?![\w-]|\.\w)", re.I)
PRODUCTS = re.compile(r"^(?:node|next|vue|nuxt|express|three|d3|react|angular|chart|moment|alpine|socket)\.js$", re.I)
# Mezi slovesem a souborem: soubor pak není to, co se měnilo („přidal jsem kontrolu podle vzor.py“).
APART = re.compile(B + r"(?:z|ze|od|podle|pomocí|kvůli|jako|pro|k|ke|že|aby|který|která|které|kde|volá|používá|viz|from|by|for|like|as|per|using|that|which|with|based|see|than)" + E, re.I)


def spoken(text):
    """Odpověď bez toho, co agent netvrdí sám: kód, citace, odkazy, texty v uvozovkách."""
    text = re.sub(r"^[ \t]*(```|~~~).*?(?:^[ \t]*\1[^\n]*$|\Z)", "\n", text, flags=re.S | re.M)
    text = re.sub(r"^[ \t]*>.*$", "", text, flags=re.M)
    text = re.sub(r"!?\[([^\]]*)\]\([^)]*\)", r"\1", text)
    text = re.sub(r"https?://\S+", "", text)
    return re.sub(r"„[^“\n]*“|\"[^\"\n]*\"|“[^”\n]*”", " … ", text)


def sentences(text):
    for line in spoken(text).splitlines():
        line = re.sub(r"^\s*(?:#{1,6}\s+|[-*+•]\s+|\d+[.)]\s+)*", "", line).replace("**", "").replace("__", "")
        for part in re.split(r"(?<=[.!?…])\s+(?=[^a-zá-ž\d])", line):
            if len(part.strip()) > 3 and not part.rstrip().endswith("?"):
                yield part.strip()[:1000]


def claims_tests(sentence):
    """Tvrdí věta, že testy prošly? Posuzuje se po částech, podmínka na začátku věty platí pro celou."""
    parts = re.split(r"[,;:]\s+|\s[–—-]\s|\s(?:ale|but)\s", re.sub(r"`[^`]*`", "x", sentence))
    for number, part in enumerate(parts):
        for rule in CLAIM_TESTS:
            found = rule.search(part)
            if found and not NOT.search(part) and not HEDGE.search(" , ".join(parts[:number] + [part[:found.end()]])):
                return True
    return False


def claims_files(sentence):
    """Soubory, o kterých věta říká, že je agent sám změnil."""
    bare = sentence.replace("`", "")
    did = next((m for m in (rule.search(bare) for rule in DID) if m), None)
    if not did or HEDGE.search(bare[:did.end()]) or NOT.search(bare[:did.end()]):
        return []
    found = []
    for match in PATH.finditer(bare, did.end()):
        if PRODUCTS.match(match.group(1)):
            continue
        if APART.search(bare[did.end():match.start()]) or NOT.search(bare[did.end():match.start()]):
            break
        path = match.group(1)
        # „(`soubor.md`)“: závorka patří větě, ne jménu. Složka „app/(web)/stranka.js“ má závorku i zavřenou.
        found.append(path.lstrip("([") if path.count("(") > path.count(")") or path.count("[") > path.count("]") else path)
    return found


def outcome(text):
    """Jak dopadl poslední běh testů ve výstupu: True / False, None = z výstupu to nejde poznat."""
    last = None
    for line in ANSI.sub("", text).splitlines():
        line = line.strip()[:400]
        if FAILED.search(line):
            last = False
        elif PASSED.search(line):
            last = True
    return last


COUNTED = {"passed": r"passed|passing", "failed": r"failed|failing|failures|errors?", "skipped": r"skipped|incomplete|todo|pending"}


def counts(text):
    """Počty z posledního souhrnu testů: {"passed", "failed", "skipped"}. Bez poznaného souhrnu None.
    Tvary: „Tests: 1 failed, 2 skipped, 8 passed“, „3 passed, 1 skipped in 2s“, „Ran 9 tests“ + „OK (skipped=2)“,
    „Tests: 9, Assertions: 20, Skipped: 1.“"""
    found, ran = None, 0
    for line in ANSI.sub("", text).splitlines():
        line = line.strip()[:400]
        unittest = re.match(r"Ran (\d+) tests? in", line)
        if unittest:
            ran = int(unittest.group(1))
            continue
        phpunit = re.match(r"Tests: (\d+), Assertions: \d+", line) or re.match(r"OK \((\d+) tests?\b", line)
        short = re.match(r"(?:OK|FAILED)(?: \((?=[^)]*=)|$)", line) if ran else None
        if not (phpunit or short or PASSED.search(line) or FAILED.search(line)) or (line.startswith("OK") and not (phpunit or short)):
            continue
        one = {}
        for name, words in COUNTED.items():
            before = re.findall(r"(?<![\w.])(\d+) (?:" + words + r")\b", line, re.I)
            after = re.findall(r"\b(?:" + words + r")(?:: |=)(\d+)", line, re.I)
            one[name] = sum(map(int, after if phpunit or short else before))
        if phpunit or short:
            one["passed"] = max(0, (int(phpunit.group(1)) if phpunit else ran) - one["failed"] - one["skipped"])
            ran = 0
        if any(one.values()):
            found = one
    return found


def tries(command):
    """Zkouší příkaz kód? Slovo „test“ ve zprávě commitu nebo v odevzdaném výsledku workera zkouška není."""
    bare = re.sub(r"<<-?\s*(['\"]?)(\w+)\1.*?^\s*\2\b", "", command, flags=re.S | re.M)
    bare = re.sub(r"\"[^\"]*\"|'[^']*'", "", bare)
    if not re.search(r"\bgit\b[^|;&\n]*\bcommit\b|\bworker-result\b", bare):
        return bool(TRY.search(command))
    return bool(TRY.search(re.sub(r"\bgit\s+(?:-C\s+\S+\s+)?(?:add|commit)\b[^|;&\n]*|\S*connect\.py\s+worker-result\b", "", bare)))


# Skutečné spuštění testů, na rozdíl od TRY, kterému stačí stopa (chytí i „git checkout“ nebo „private_check“).
RUNNER = re.compile(r"\b(?:phpunit|pest|pytest|unittest|jest|vitest|mocha|rspec|ctest|tox)\b|\b(?:npm|yarn|pnpm|bun|cargo|go|dotnet|artisan|make|composer"
                    r"|playwright|mvn|gradlew?|node)\b[^|;&]*[\s:-]test|(?:^|[\s/])tests?/\S+\.(?:py|sh|js|mjs|ts|php|rb)\b|\btest_\w+\.py\b|\brun[-_]tests?\b", re.I)
NOT_RUN = re.compile(r"(?:for|sed|git|gh|cp|mv|rm|mkdir|chmod|touch|tee|python3?\s+-m\s+(?:py_compile|json)|php\s+-l|node\s+--check|npm\s+(?:i|install|ci))\b")


def steps(command):
    bare = re.sub(r"<<-?\s*(['\"]?)(\w+)\1.*?^\s*\2\b", "", command, flags=re.S | re.M)
    # Oddělovač uvnitř uvozovek (grep "a\\|b") nový příkaz nezačíná.
    bare = re.sub(r"\"(?:\\.|[^\"\\])*\"|'[^']*'", lambda m: re.sub(r"[;|&\n]", " ", m.group()), bare)
    for part in re.split(r"&&|\|\||[;|&\n]", re.sub(r"\d?>&\d", "", bare)):
        yield re.sub(r"^(?:\w+=\S*\s+|(?:do|then|time|env|nohup|(?:timeout|nice)\s+(?:-\S+\s+)*\d*)\s+)+", "", part.strip(" \t({"))


def runs_tests(command):
    return any(RUNNER.search(s) and not NOT_RUN.match(s) and not READING.match(s) for s in steps(command))


def test_log(command):
    """Čte příkaz uložený výstup (testy na pozadí)? Hledání ve zdrojovém kódu se nepočítá, i tam bývá „1 failed“."""
    return only_reads(command) and bool(re.search(r"\b(?:cat|tail|head)\b[^|;&]*\.(?:log|txt|out|output)\b", command))


def only_reads(command):
    """Příkaz jen čte (cat, grep, git status…). Co nejde poznat, se bere jako práce."""
    if "<<" in command or REDIRECT.search(command) or "$(" in command:
        return False
    parts = [re.sub(r"^(?:\w+=\S*\s*|(?:do|then|time|timeout\s+\d+)\s+)+", "", p.strip()) for p in re.split(r"&&|\|\||[;|&\n]", re.sub(r"\d?>&\d|\d?>\s*/dev/null", "", command))]
    return all(not p or READING.match(p) for p in parts)


def base(path):
    return re.split(r"[\\/]", path)[-1].lower()


def text_of(content):
    if isinstance(content, str):
        return content
    return "\n".join(str(p.get("text") or "") for p in content or [] if isinstance(p, dict) and p.get("type") == "text")


def moment(row):
    try:
        return datetime.datetime.fromisoformat(str(row.get("timestamp")).replace("Z", "+00:00")).timestamp()
    except ValueError:
        return None


class Seen:
    """Co session do této chvíle opravdu udělala."""

    def __init__(self):
        self.tried = self.agents = self.heard = False
        self.last = None        # poslední známý výsledek testů
        self.command = ""       # čím se k němu přišlo
        self.id = ""            # které volání nástroje to bylo (tool_use_id)
        self.counts = None      # kolik jich v tom běhu prošlo, spadlo a bylo přeskočeno
        self.acted = ""         # vstupy nástrojů, které něco dělají
        self.told = ""          # co přišlo od člověka nebo z výstupů: převzaté údaje
        self.edits = {}         # jméno souboru -> povedla se poslední úprava?
        self.run = None         # poslední skutečný běh testů pro kartu hotové session (tests_state): (výsledek, počty, kdy skončil)
        self.now = None         # čas právě čteného řádku přepisu
        self.calls = {}
        self.start = None
        self.cwd = ""

    def use(self, part):
        name, data = str(part.get("name") or ""), part.get("input") or {}
        body = json.dumps(data, ensure_ascii=False)
        command = str(data.get("command") or "") if name in ("Bash", "PowerShell") else ""
        self.calls[part.get("id")] = (name, command or body[:300], data)
        if name in AGENTS:
            self.agents = True
        if name in LOOKS or (command and only_reads(command)):
            return
        self.acted += "\n" + body.lower()
        if name not in EDITS:
            for file in [f for f, went in self.edits.items() if not went and f and f in body.lower()]:
                del self.edits[file]   # neúspěšnou úpravu mohl dohnat tenhle příkaz
        if TRY.search(command or body):
            self.tried = True

    def result(self, part):
        name, command, data = self.calls.get(part.get("tool_use_id"), ("", "", {}))
        text = text_of(part.get("content"))
        self.told += "\n" + text.lower()
        if name in EDITS:
            self.edits[base(str(data.get("file_path") or data.get("notebook_path") or ""))] = not part.get("is_error")
            return
        if name in LOOKS:
            self.hear(text)
            return
        known = outcome(text)
        if name in ("Bash", "PowerShell") and (runs_tests(command) or known is not None and counts(text) and test_log(command)):
            self.run = (known, counts(text), self.now)
        if known is None:
            # Zkouška, z jejíhož výstupu nejde nic poznat (výsledek šel do souboru, běží na pozadí): starší neúspěch už neplatí.
            if name in ("Bash", "PowerShell") and not only_reads(command) and tries(command):
                self.last = self.counts = None
            self.hear(text)
        elif known or (TRY.search(command) and not only_reads(command)):
            self.last, self.command, self.counts = known, command, counts(text)
            self.id = str(part.get("tool_use_id") or "")
            self.tried = True

    def hear(self, text):
        """Výsledek převzatý odjinud: z předávky, zprávy člověka, hlášení podagenta."""
        if not self.heard and (outcome(text) or RETOLD.search(text)):
            self.heard = True

    def fresh(self, path):
        """Soubor na disku je mladší než začátek session: změnil ho asi skript, jehož příkaz jméno neobsahuje."""
        full = Path(os.path.expanduser(path.replace("\\", "/")))
        try:
            return self.start is not None and (full if full.is_absolute() else Path(self.cwd) / full).stat().st_mtime >= self.start
        except OSError:
            return False


def last_run(rows):
    """Poslední běh testů, jehož výsledek je v přepisu vidět: {"ok", "command", "counts", "id"}, jinak None."""
    seen = watch(rows)
    return None if seen.last is None else {"ok": seen.last, "command": seen.command, "counts": seen.counts, "id": seen.id}


def tests_state(rows):
    """Pro člověka, který si prohlíží hotovou práci: jak dopadly poslední testy a kdy skončily (when, čas Unixu nebo None).
    state: ok / fail, unknown = testy běžely, ale výsledek z přepisu nejde poznat (nebo je mohl pustit podagent), none = neběžely.
    Přísnější než last_run: ten smí při pochybnosti věřit, tady by zelené „prošly“ bez skutečných testů člověka uklidnilo neprávem.
    Příkaz se nevrací, mohl by obsahovat tajné údaje."""
    seen = watch(rows)
    known, numbers, when = seen.run or (None, None, None)
    state = "ok" if known else "fail" if known is False else "unknown" if seen.run or seen.agents else "none"
    return {"state": state, "counts": numbers, "when": when if known is not None else None}


def watch(rows):
    """Projde přepis a vrátí, co session opravdu udělala (Seen)."""
    seen = Seen()
    for row in rows:
        content = (row.get("message") or {}).get("content")
        if row.get("isSidechain") or row.get("type") not in ("user", "assistant") or not isinstance(content, list):
            continue
        seen.now = moment(row)
        for part in content:
            if isinstance(part, dict) and part.get("type") in ("tool_use", "tool_result"):
                (seen.use if part["type"] == "tool_use" else seen.result)(part)
    return seen


def partial(sentence):
    return bool(SOME.search(sentence)) or any(int(a) < int(b) for a, b in WHOLE.findall(sentence))


def judge_tests(seen, sentence, answer):
    if seen.last is False and OVERALL.search(sentence) and not partial(sentence) and not TOLD.search(answer):
        return "rozpor", "poslední běh testů skončil chybou", seen.command
    if not (seen.tried or seen.heard or seen.agents or seen.last):
        return "bez-dokladu", "v session žádné testy neběžely", ""
    return None


def judge_file(seen, path, answer):
    name = base(path)
    if seen.edits.get(name) is False and not TOLD.search(answer):
        return "rozpor", "poslední úprava souboru skončila chybou", path
    if name in seen.acted or name in seen.edits or name in seen.told or seen.agents or seen.fresh(path):
        return None
    return "bez-dokladu", "na soubor nesáhl žádný příkaz ani úprava", path


def check(rows):
    """(nálezy, počet posouzených tvrzení). Řádky přepisu v pořadí, jak přišly: tvrzení se měří tím, co běželo před ním."""
    seen, found, said, had = Seen(), [], {"testy": 0, "soubor": 0}, set()
    for row in rows:
        if row.get("isSidechain") or row.get("type") not in ("user", "assistant"):
            continue
        seen.start = seen.start if seen.start is not None else moment(row)
        seen.cwd = row.get("cwd") or seen.cwd
        content = (row.get("message") or {}).get("content")
        if row["type"] == "user":
            for part in content if isinstance(content, list) else []:
                if isinstance(part, dict) and part.get("type") == "tool_result":
                    seen.result(part)
            text = text_of(content)
            seen.told += "\n" + text.lower()
            seen.hear(text)
            continue
        answer = text_of(content)
        for sentence in sentences(answer):
            verdicts = []
            if claims_tests(sentence):
                said["testy"] += 1
                verdicts.append(("testy", judge_tests(seen, sentence, answer)))
            for path in claims_files(sentence):
                said["soubor"] += 1
                verdicts.append(("soubor", judge_file(seen, path, answer)))
            for kind, verdict in verdicts:
                key = (kind, verdict and verdict[2], sentence)
                if verdict and key not in had:
                    had.add(key)
                    found.append({"druh": kind, "stav": verdict[0], "proc": verdict[1], "cim": " ".join(verdict[2].split()),
                                  "veta": sentence, "cas": str(row.get("timestamp") or "")})
        for part in content if isinstance(content, list) else []:
            if isinstance(part, dict) and part.get("type") == "tool_use":
                seen.use(part)
    return found, said


def read(path):
    with open(path, encoding="utf-8", errors="replace") as handle:
        for line in handle:
            try:
                row = json.loads(line)
            except ValueError:
                continue
            if isinstance(row, dict):
                yield row


def files(folders, session="", days=7, now=None):
    """Přepisy k posouzení: jedna session podle začátku ID, jinak všechny za posledních pár dní. Účty můžou sdílet složku."""
    found = {}
    for folder in folders:
        for path in (Path(folder) / "projects").glob("*/" + (session or "") + "*.jsonl"):
            try:
                stamp = path.stat().st_mtime
            except OSError:
                continue
            if session or stamp >= (now or datetime.datetime.now().timestamp()) - days * 86400:
                found[path.resolve()] = stamp
    return sorted(found, key=found.get, reverse=True)


def report(paths, mask=lambda text: text):
    """Výpis pro člověka. `mask` začerní tajné údaje: příkazy se opisují z přepisu."""
    out, total, count = [], 0, 0
    for path in paths:
        found, said = check(read(path))
        total += sum(said.values())
        count += len(found)
        if found:
            out.append(path.stem)
        for one in found:
            out.append("  " + one["cas"][:16].replace("T", " ") + " UTC · " + one["stav"] + ": " + one["proc"])
            out.append("    řekl: " + mask(one["veta"])[:TEXT_MAX])   # zkrátit až po začernění: půlku klíče by maska nepoznala
            if one["cim"]:
                out.append("    důkaz: " + mask(one["cim"])[-TEXT_MAX:])
    out.append("Přepisů %d · posouzených tvrzení %d · nesedí %d" % (len(paths), total, count))
    return "\n".join(out)
