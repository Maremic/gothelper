"""K5. Python owns SQLite. Windows consumes a disposable workers-*.txt projection."""
from contextlib import closing, contextmanager
import hashlib
import json
from pathlib import Path
import re
import shutil
import sqlite3
import tempfile

SCHEMA = """
PRAGMA user_version=2;
CREATE TABLE config(bridge TEXT NOT NULL);
CREATE TABLE worker(
 coordinator TEXT, name TEXT, agent TEXT, session TEXT, cwd TEXT,
 started TEXT, dependencies TEXT, state TEXT, reason TEXT, position INTEGER,
 session_key TEXT, prompt TEXT, model TEXT NOT NULL DEFAULT '', PRIMARY KEY(coordinator,name));
CREATE INDEX session_lookup ON worker(session_key);
CREATE TABLE result(coordinator TEXT,name TEXT,session TEXT,payload TEXT NOT NULL,
 PRIMARY KEY(coordinator,name,session));
CREATE TABLE claim(id TEXT PRIMARY KEY, step TEXT, owner TEXT, title TEXT, branch TEXT, stamp TEXT, state TEXT);
CREATE TABLE launch(coordinator TEXT, name TEXT, stamp TEXT DEFAULT CURRENT_TIMESTAMP,
 PRIMARY KEY(coordinator,name));
CREATE TABLE history(id INTEGER PRIMARY KEY, coordinator TEXT, name TEXT, session TEXT,
 state TEXT, stamp TEXT DEFAULT CURRENT_TIMESTAMP);
"""


def key(session):
    return hashlib.sha256(session.encode()).hexdigest()[:32] if session else None


def rows(db, coord):
    return [list(r) for r in db.execute(
        "SELECT name,agent,session,cwd,started,dependencies,state,reason,model FROM worker WHERE coordinator=? ORDER BY position",
        (coord,))]


def claims(db):
    return [list(r) for r in db.execute("SELECT step,owner,title,branch,stamp,state FROM claim ORDER BY rowid")]


def save_claims(db, items):
    db.execute("DELETE FROM claim")
    db.executemany("INSERT INTO claim VALUES (?,?,?,?,?,?,?)", [(r[0].casefold(), *r) for r in items])


def save(db, coord, items, prompts=None):
    if not re.fullmatch("[a-zA-Z0-9_-]+", coord):
        raise ValueError("Neplatný klíč koordinátora")
    if not db.in_transaction:
        db.execute("BEGIN IMMEDIATE")
    prior = {n:(sid,state,prompt) for n,sid,state,prompt in db.execute(
        "SELECT name,session,state,prompt FROM worker WHERE coordinator=?", (coord,))}
    db.execute("DELETE FROM worker WHERE coordinator=?", (coord,))
    for position, row in enumerate(items):
        # 9. sloupec = model workera (connect.py worker_model); starší řádek ho mít nemusí.
        row, model = row[:8], row[8] if len(row)>8 else ""
        name, _, sid, _, _, _, state, _ = row
        old_sid, old_state, old_prompt = prior.get(name, (None,None,None))
        prompt = (prompts or {}).get(name, old_prompt) if state=="čeká" else None
        if state=="čeká" and not (prompt or "").strip():
            raise ValueError("Chybí zadání pro " + name)
        db.execute("INSERT INTO worker VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?)",
                   (coord, *row, position, key(sid), prompt, model))
        if (old_sid,old_state)!=(sid,state):
            db.execute("INSERT INTO history(coordinator,name,session,state) VALUES (?,?,?,?)",
                       (coord,name,sid,state))
        if state!="čeká":
            db.execute("DELETE FROM launch WHERE coordinator=? AND name=?", (coord,name))


def upgrade(db):
    """v1 → v2: sloupec model. Bez něj se volba Sonnet/Opus u čekajícího workera ztratila a nešel přepnout na Opus (quest:164)."""
    db.execute("BEGIN IMMEDIATE")
    if db.execute("PRAGMA user_version").fetchone()==(1,):   # mezitím to mohl udělat jiný proces
        db.execute("ALTER TABLE worker ADD COLUMN model TEXT NOT NULL DEFAULT ''")
        db.execute("PRAGMA user_version=2")
    db.commit()


class Store:
    def __init__(self, directory, root):
        self.path = directory / "workers.sqlite3"
        self.root = root.resolve()

    @contextmanager
    def open(self, timeout=5):
        # mode=rw prevents silent re-creation when the active database is missing.
        with closing(sqlite3.connect(self.path.as_uri()+"?mode=rw", uri=True, timeout=timeout)) as db:
            with db:
                if db.execute("PRAGMA user_version").fetchone()==(1,):
                    upgrade(db)
                if db.execute("PRAGMA user_version").fetchone()!=(2,) or db.execute(
                        "SELECT bridge FROM config").fetchone()!=(str(self.root),):
                    raise RuntimeError("Nesouhlasí verze SQLite nebo složka mostu.")
                yield db

    def lookup(self, session_key):
        with self.open() as db:
            return [(r[0],list(r[1:])) for r in db.execute(
                "SELECT coordinator,name,agent,session,cwd,started,dependencies,state,reason,model FROM worker WHERE session_key=?",
                (session_key,))]

    def reserve(self, coord, name):
        # Commit before the external launch. A crash here must never spawn a second worker on retry.
        with self.open() as db:
            if not db.execute("INSERT OR IGNORE INTO launch(coordinator,name) VALUES (?,?)", (coord,name)).rowcount:
                raise RuntimeError("Nejasný předchozí start. Zkontroluj claude agents, automaticky neopakuji.")
            item = db.execute("SELECT prompt FROM worker WHERE coordinator=? AND name=? AND state='čeká'",
                              (coord,name)).fetchone()
            if not item or not item[0]:
                raise RuntimeError("Chybí čekající úkol.")
            return item[0]

    def move(self, old, new):
        """Workery koordinátora `old` přepíše na jeho nástupce (connect.py coordinator_adopt); výsledky ukládá volající."""
        with self.open() as db:
            db.execute("BEGIN IMMEDIATE")
            for table in ("worker", "launch", "history"):
                db.execute("UPDATE " + table + " SET coordinator=? WHERE coordinator=?", (new, old))
            db.execute("DELETE FROM result WHERE coordinator=?", (old,))

    def result(self, coord, row, payload=None):
        identity = (coord,row[0],row[2])
        with self.open() as db:
            if payload is not None:
                db.execute("INSERT OR REPLACE INTO result VALUES (?,?,?,?)", (*identity,payload))
            else:
                found = db.execute("SELECT payload FROM result WHERE coordinator=? AND name=? AND session=?",identity).fetchone()
                return found[0] if found else None


def migrate(directory, root, claims_path, brief_path, result_path):
    """Offline, one-way import. Publish the entire directory only after a successful transaction."""
    if directory.exists():
        raise ValueError("Databáze už existuje.")
    if not root.is_dir():
        raise ValueError("Složka mostu není dostupná.")
    directory.parent.mkdir(parents=True, exist_ok=True)
    temp = Path(tempfile.mkdtemp(dir=directory.parent, prefix=".import-"))
    try:
        with closing(sqlite3.connect(temp/"workers.sqlite3")) as db, db:
            db.executescript(SCHEMA)
            db.execute("INSERT INTO config VALUES (?)",(str(root.resolve()),))
            if claims_path.exists():
                entries = [s.split("\t") for s in claims_path.read_text(encoding="utf-8-sig").splitlines() if s]
                if any(len(r)!=6 for r in entries):
                    raise ValueError("Poškozené zabrane.tsv")
                save_claims(db,entries)
            for path in root.glob("workers-*.txt"):
                coord = path.stem[len("workers-"):]
                items, prompts = [], {}
                for line in path.read_text(encoding="utf-8-sig").splitlines():
                    if not line:
                        continue
                    fields = line.split("\t")
                    if not 5<=len(fields)<=9 or not re.fullmatch("[a-z0-9-]+",fields[0]):
                        raise ValueError("Poškozený registr " + path.name)
                    row = fields + [""]*(9-len(fields))
                    items.append(row)
                    if row[6]=="čeká":
                        prompts[row[0]]=brief_path(root,coord,row[0]).read_text(encoding="utf-8-sig")
                    file = result_path(root,coord,row)
                    if row[2] and file.exists():
                        raw = file.read_text(encoding="utf-8")
                        record = json.loads(raw)
                        if not isinstance(record,dict) or any(record.get(k)!=v for k,v in (
                                ("coordinator",coord),("task",row[0]),("session",row[2]),("project",row[3]))):
                            raise ValueError("Výsledek nepatří workerovi " + row[0])
                        db.execute("INSERT INTO result VALUES (?,?,?,?)",(coord,row[0],row[2],raw))
                save(db,coord,items,prompts)
            if db.execute("PRAGMA integrity_check").fetchone()!=("ok",):
                raise ValueError("Chyba integrity SQLite")
        temp.rename(directory)
    finally:
        if temp.exists():
            shutil.rmtree(temp)


# Additive tables for existing K5 databases. Keep worker operations independent of telemetry.
JOURNAL = """
CREATE TABLE IF NOT EXISTS activity(
 id INTEGER PRIMARY KEY, account TEXT NOT NULL, project TEXT NOT NULL, session TEXT NOT NULL,
 stamp REAL NOT NULL, kind TEXT NOT NULL, action TEXT NOT NULL, detail TEXT NOT NULL);
CREATE INDEX IF NOT EXISTS recent_activity ON activity(account,project,kind,id);
CREATE INDEX IF NOT EXISTS expiry ON activity(stamp);
CREATE TABLE IF NOT EXISTS knowledge(
 id INTEGER PRIMARY KEY AUTOINCREMENT, account TEXT NOT NULL, project TEXT NOT NULL,
 kind TEXT NOT NULL, body TEXT NOT NULL, source TEXT NOT NULL, state TEXT NOT NULL,
 due REAL, reminded REAL, updated REAL NOT NULL, mistakes INTEGER NOT NULL DEFAULT 0,
 UNIQUE(account,project,kind,body));
"""


@contextmanager
def journal(store):
    with store.open(timeout=0.25) as db:
        if not db.execute("SELECT 1 FROM sqlite_master WHERE type='table' AND name='knowledge'").fetchone():
            db.executescript("BEGIN IMMEDIATE;" + JOURNAL + "COMMIT;")
        yield db


def record(store, scope, session, stamp, kind, action, detail, days):
    with journal(store) as db:
        db.execute("INSERT INTO activity(account,project,session,stamp,kind,action,detail) VALUES(?,?,?,?,?,?,?)",
                   (*scope, session, stamp, kind, action, detail))
        db.execute("DELETE FROM activity WHERE stamp < ?", (stamp - days * 86400,))


def recent(store, scope, kind, session=None):
    with journal(store) as db:
        db.row_factory = sqlite3.Row
        if kind == "sessions":
            rows = db.execute("""
                SELECT session,datetime(stamp,'unixepoch') AS utc,action,detail FROM activity
                WHERE id IN (SELECT max(id) FROM activity WHERE account=? AND project=? AND kind='hook'
                             GROUP BY session) ORDER BY id DESC LIMIT 50""", scope)
        else:
            rows = db.execute("""
                SELECT session,datetime(stamp,'unixepoch') AS utc,action,detail FROM activity
                WHERE account=? AND project=? AND kind=? AND (? IS NULL OR session=?)
                ORDER BY id DESC LIMIT 100""", (*scope,kind,session,session))
        return [dict(row) for row in rows]


def remember(store, scope, kind, body, source, now):
    with journal(store) as db:
        db.execute("""INSERT INTO knowledge(account,project,kind,body,source,state,updated)
                      VALUES(?,?,?,?,?,?,?) ON CONFLICT(account,project,kind,body) DO NOTHING""",
                   (*scope, kind, body, source, "nové" if kind=="tip" else "uloženo", now))
        return db.execute("SELECT id FROM knowledge WHERE account=? AND project=? AND kind=? AND body=?",
                          (*scope,kind,body)).fetchone()[0]


def knowledge(store, scope, kind, due=None, limit=100):
    with journal(store) as db:
        db.row_factory = sqlite3.Row
        rows = db.execute("""SELECT id,body,source,state,datetime(due,'unixepoch') AS due_utc,mistakes,
                             datetime(updated,'unixepoch') AS updated_utc FROM knowledge
                             WHERE account=? AND project=? AND kind=? AND (? IS NULL OR due<=?)
                             ORDER BY mistakes DESC, updated DESC, id DESC LIMIT ?""",
                          (*scope,kind,due,due,limit))
        return [dict(row) for row in rows]


def feedback(store, scope, kind, ident, action, now, days=1):
    where = " WHERE account=? AND project=? AND kind=? AND id=?"
    params = (*scope,kind,ident)
    with journal(store) as db:
        if action=="delete":
            changed = db.execute("DELETE FROM knowledge" + where, params)
        elif kind=="tip" and action in ("know","save","later","miss") and 1<=days<=365:
            state = {"know":"znám","save":"uloženo","later":"připomenout","miss":"procvičit"}[action]
            due = now + days*86400 if action in ("later","miss") else None
            changed = db.execute("UPDATE knowledge SET state=?,due=?,updated=?,mistakes=mistakes+?" + where,
                                 (state,due,now,int(action=="miss"),*params))
        else:
            raise ValueError("Neplatná volba nebo počet dnů (1–365).")
        if changed.rowcount!=1:
            raise ValueError("Položka v tomto účtu a projektu neexistuje.")


def reminder(store, scope, now):
    """Claim at most one scheduled tip daily per account/project, even during concurrent starts."""
    with journal(store) as db:
        db.execute("BEGIN IMMEDIATE")
        row = db.execute("""SELECT id,body FROM knowledge WHERE account=? AND project=? AND kind='tip'
                            AND due<=? AND NOT EXISTS (
                               SELECT 1 FROM knowledge WHERE account=? AND project=? AND reminded>?)
                            ORDER BY due,id LIMIT 1""", (*scope,now,*scope,now-86400)).fetchone()
        if row:
            db.execute("UPDATE knowledge SET reminded=? WHERE id=?", (now,row[0]))
            return row


@contextmanager
def live_db(store):
    """Short-lived recovery data, separate from the historical event journal."""
    with store.open(timeout=0.25) as db:
        db.execute("""CREATE TABLE IF NOT EXISTS live_session(
            distro TEXT NOT NULL, account TEXT NOT NULL, session_key TEXT NOT NULL,
            boot TEXT NOT NULL, pid INTEGER NOT NULL, ticks INTEGER NOT NULL,
            stamp REAL NOT NULL, scroll TEXT NOT NULL,
            PRIMARY KEY(distro,account,session_key))""")
        db.row_factory = sqlite3.Row
        yield db


def save_live(store, scope, identity, stamp, scroll):
    with live_db(store) as db:
        db.execute("INSERT OR REPLACE INTO live_session VALUES(?,?,?,?,?,?,?,?)",
                   (*scope, *identity, stamp, scroll))


def forget_live(store, scope):
    with live_db(store) as db:
        db.execute("DELETE FROM live_session WHERE distro=? AND account=? AND session_key=?", scope)


def live_rows(store, distro, account=None, prefix=""):
    with live_db(store) as db:
        return list(db.execute("""SELECT * FROM live_session WHERE distro=?
            AND (? IS NULL OR account=?) AND substr(session_key,1,?)=?""",
            (distro,account,account,len(prefix),prefix)))
