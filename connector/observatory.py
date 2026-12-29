"""Local aggregates. Never export session IDs, prompts, tool arguments or paths."""
from collections import Counter
import hashlib
import math
import time


def offer(store, scope, session, now):
    """Eligible only for a completed turn with a known start. Reserve the daily card atomically."""
    with store.open(timeout=0.15) as db:
        if not db.execute("SELECT 1 FROM sqlite_master WHERE name='activity'").fetchone():
            return False
        db.execute("""CREATE INDEX IF NOT EXISTS academy_turn
                      ON activity(account,project,session,kind,id)""")
        query = " FROM activity WHERE account=? AND project=? AND session=? AND kind='hook'"
        key = (*scope,session)
        last = db.execute("SELECT id,action,stamp"+query+" ORDER BY id DESC LIMIT 1",key).fetchone()
        if not last or last[1]!="Stop" or not 0<=now-last[2]<=30:
            return False
        start = db.execute("SELECT max(id)"+query+" AND action='UserPromptSubmit' AND stamp>=?",
                           (*key,now-3600)).fetchone()[0]
        if start is None:
            return False
        failures = db.execute("SELECT detail"+query+""" AND id>? AND id<? AND action='PostToolUseFailure'
                            AND detail!='' GROUP BY detail HAVING count(*)>=3 LIMIT 1""",
                              (*key,start,last[0])).fetchone()
        if not failures:
            return False
        db.execute("""CREATE TABLE IF NOT EXISTS academy_offer(account TEXT, project TEXT, stamp REAL,
                      PRIMARY KEY(account,project))""")
        return db.execute("""INSERT INTO academy_offer VALUES(?,?,?)
                          ON CONFLICT(account,project) DO UPDATE SET stamp=excluded.stamp
                          WHERE academy_offer.stamp<=?""",(*scope,now,now-86400)).rowcount==1


def number(value):
    try:
        n = float(value)
        return n if math.isfinite(n) and n>=0 else 0
    except (ValueError,TypeError,OverflowError):
        return 0


def day_bounds(day):
    y,m,d = time.strptime(day,"%Y-%m-%d")[:3]
    return tuple(time.mktime((y,m,day_no,0,0,0,0,0,-1)) for day_no in (d,d+1))


def snapshot(store, scope, day, records):
    """Match full hashed IDs only. OTel lacks scope, so exclude ambiguous sessions."""
    start, end = day_bounds(day)
    with store.open(timeout=0.5) as db:
        if not db.execute("SELECT 1 FROM sqlite_master WHERE name='activity'").fetchone():
            return {"day":day,"status":"no_activity"}
        rows = db.execute("""SELECT account,project,session,action FROM activity
                             WHERE kind='hook' AND stamp>=? AND stamp<? AND session!=''""",(start,end))
        local, foreign, counts = set(), set(), Counter()
        for account, project, key, action in rows:
            if (account,project)==scope:
                local.add(key)
                counts[action]+=1
            else:
                foreign.add(key)
    matched = set()
    eligible = local - foreign
    calls = failures = requests = 0
    cost = wait = 0.0
    if eligible:
        for name, attrs in records:
            sid = attrs.get("session.id")
            if not isinstance(sid,str) or not sid:
                continue
            key = hashlib.sha256(sid.encode()).hexdigest()[:32]
            if key not in eligible:
                continue
            if name=="claude_code.api_request":
                requests+=1
                cost+=number(attrs.get("cost_usd"))
            elif name=="claude_code.tool_result":
                calls+=1
                failures+=int(str(attrs.get("success")).lower()=="false")
            elif name=="claude_code.hook_execution_complete" and attrs.get("hook_event")=="PermissionRequest":
                wait+=number(attrs.get("total_duration_ms"))/1000
            else:
                continue
            matched.add(key)
    hints = []
    if counts["PostToolUseFailure"]>=3 or failures>=3:
        hints.append("tool_failures")
    if wait>=300:
        hints.append("permission_wait")
    if requests>=20 and counts["UserPromptSubmit"]>=5:
        hints.append("task_breakdown")
    return {"day":day,"sessions":len(local),"prompts":counts["UserPromptSubmit"],
            "hook_failures":counts["PostToolUseFailure"],"otel_sessions":len(matched),
            "otel":dict(api_requests=requests,estimated_usd=round(cost,4),tool_calls=calls,
                        tool_failures=failures,permission_wait_seconds=round(wait,1)) if matched else None,
            "suggestions":hints}


def test_level(record):
    """Co testy workera opravdu dokládají: (úroveň, důvody). Úrovně: failed, not_run, partial, full.

    full = celá sada, nic nespadlo ani nebylo přeskočeno. Všechno ostatní, co prošlo, je partial: cílené testy, build,
    lint, i starší výsledek bez údaje o rozsahu. `seen` je poslední běh testů z přepisu workera (claims_check.last_run).
    „Nevíme“ není zelená: celá sada bez dohledatelného běhu nebo bez známého obsahu, na kterém běžela, je také partial."""
    if record["tests"]!="passed":
        return record["tests"], []
    counts = record.get("counts") or {}
    seen = record.get("seen") or {}
    why = []
    if record.get("scope")!="full":
        why.append("scope_partial" if record.get("scope")=="partial" else "scope_missing")
    if max(counts.get("skipped") or 0,(seen.get("counts") or {}).get("skipped") or 0):
        why.append("skipped")
    if seen.get("ok") is False:
        why.append("transcript_failed")
    if seen.get("same") is False:
        why.append("tested_other")
    if not why:   # jinak má člověk konkrétnější důvod
        if seen.get("ok") is not True:
            why.append("run_unseen")
        elif seen.get("same") is not True:
            why.append("content_unknown")
    return ("partial" if why else "full"), why


def level_text(record):
    """Totéž pro člověka, jedna věta bez volných textů workera."""
    level, why = test_level(record)
    counts = record.get("counts") or {}
    skipped = max(counts.get("skipped") or 0,((record.get("seen") or {}).get("counts") or {}).get("skipped") or 0)
    text = {"failed":"testy selhaly","not_run":"testy nespuštěny","partial":"prošlo částečně","full":"prošla celá sada"}[level]
    reasons = {"scope_partial":"jen cílené testy","scope_missing":"rozsah neuveden",
               "skipped":"přeskočeno " + str(skipped),"transcript_failed":"⚠ poslední běh v přepisu workera spadl",
               "tested_other":"⚠ testy běžely na jiném obsahu, než je v commitu",
               "run_unseen":"běh testů není v přepisu workera vidět","content_unknown":"nejde ověřit, na jakém obsahu testy běžely"}
    numbers = [str(counts[k]) + " " + word for k,word in (("passed","prošlo"),("failed","spadlo")) if counts.get(k)]
    details = numbers + [reasons[w] for w in why]
    return text + (" (" + ", ".join(details) + ")" if details else "")


def review_queue(rows, read, head):
    """Classify evidence without executing commands supplied by workers."""
    items = []
    for row in rows:
        name, state = row[0], row[6]
        if state not in ("hotovo","selhalo","zrušeno"):
            continue
        issues = []
        record = read(row) if state=="hotovo" else None
        if state!="hotovo":
            issues.append("failed" if state=="selhalo" else "cancelled")
        elif not record:
            issues.append("missing_result")
        else:
            if record["questions"]:
                issues.append("questions")
            if record["tests"]!="passed":
                issues.append("tests_"+record["tests"])
            if not record["evidence"].strip():
                issues.append("missing_evidence")
            if head(row[3])!=record["commit"]:
                issues.append("head_or_worktree_changed")
        if not issues and record["status"]=="verified":
            continue
        blocked = [r[0] for r in rows if r[6]=="čeká" and name in r[5].split(",")]
        level, why = test_level(record) if record else (None,[])
        items.append({"task":name,"commit":record["commit"] if record else None,"tests":level,"tests_why":why,
                      "action":"repair" if issues else "review","issues":issues,"waiting":blocked})
    return sorted(items,key=lambda i:(-len(i["waiting"]),i["action"],i["task"]))
