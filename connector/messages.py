"""Messages window on the desk ("Komunikace"): new messages from several channels in one place.

What it does for the user: instead of checking Slack, e-mail and later Teams one by one, the desk shows the new messages
in one list. Each one has a link straight into its channel or thread, a "suggest a reply" button (Claude writes a draft,
nothing is sent) and "send", which only works after the user confirmed the exact text on the card.

How it works (no AI involved in fetching):
  * Each channel is a *source* (a small class below: SlackSource, GmailSource, ImapSource; Teams later). A source knows how to fetch
    new messages, fetch one thread for a draft and send a reply. All of them return the same normalised item, so the desk
    does not care where a message came from.
  * The app on Windows runs `connect.py messages fetch` every few minutes; the result lands in the bridge folder as
    messages.json and the desk draws it.
  * Settings (on/off, which sources, interval, filters) are a plain text file next to the bridge: komunikace.txt.
    Default is OFF. Modes: off / read (only show) / send (show and allow confirmed replies).
  * Tokens never go to the chat, the desk or the user profile. `connect.py messages login <source>` asks for them in the
    terminal (hidden input) and keeps them in ~/.gothelper/secrets/<source>.json, readable only by the user (chmod 600),
    the same way gh or gcloud keep their credentials.
  * New e-mail (Gmail and IMAP mailboxes, quest:182): besides replies, the user can write a new mail to anyone - from the window
    (button "Nový mail") or as a proposal from a Claude session (MCP tool mcp__gothelper__mail_new). Either way the user sees
    the mailbox, To, Cc, subject and the exact text and clicks "Odeslat"; only then Abyssa runs `messages new-mail`.
    A session can only propose: the send runs from Abyssa after the click, never from the session's tool.
  * Every fetch, draft and send is logged to komunikace-log.tsv (time, action, source, conversation id, count) - never the
    message text or names, they are private.

Why our own API access and not the claude.ai connectors: connectors exist only inside a Claude session and belong to one
account; polling through a session would cost tokens every few minutes, be slow, and a send would depend on a model
following instructions. Direct API calls are free, fast and exact; Claude is used only for the reply draft.
Standard libraries only (urllib, imaplib, smtplib), so the connector stays a single copy step.
"""
import base64
import contextlib
import email
import email.headerregistry
import email.policy
import email.utils
import getpass
import hashlib
import html
# http.server under its own name: the module-level helper http() below would shadow the package "http"
import http.client as http_client
import http.server as http_server
import imaplib
import json
import os
import re
import secrets
import shutil
import smtplib
import ssl
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import zlib
from email.message import EmailMessage
from pathlib import Path

SETTINGS_FILE = "komunikace.txt"
LOG_FILE = "komunikace-log.tsv"
OUTPUT_FILE = "messages.json"
SECRETS = Path.home() / ".gothelper" / "secrets"
SETTINGS_DEFAULT = """# Messages window on the desk (Komunikace). Changes apply at the next fetch.
# mode = off | read | send   (read = only show new messages; send = also allow replies, each one confirmed on its card)
mode = off
# sources = which channels to read, comma separated (slack, gmail, imap). Log in once: python3 ~/.gothelper/connect.py messages login slack
# More Gmail accounts: gmail:<name> per account (sources = slack, gmail:osobni, gmail:firma), each logged in once with
# messages login gmail:<name>; its own search as gmail.<name>.query (without it gmail.query applies)
# Any other mailbox (own domain, hosting): imap:<name>, logged in once with messages login imap:<name> (address and password);
# its own search as imap.<name>.query, otherwise imap.query; written the same way as in Gmail
sources = slack, gmail
# minutes between fetches
interval = 3
# how many messages to keep in the window
limit = 60
# slack.scope = dm (direct and group messages) | all (also channels you are a member of)
slack.scope = all
# at most this many channels are read per fetch (Slack rate limits); the rest wait for the next round
slack.channels = 40
# gmail.query = Gmail search for what counts as new
gmail.query = is:unread in:inbox
imap.query = is:unread in:inbox
# draft.model = model for the reply draft (haiku is cheap and fast; sonnet writes better)
draft.model = haiku
"""
DRAFT_SYSTEM = ("You write a short reply draft for the user to a message thread. Write in the language of the thread, match its "
                "tone (informal chat vs. e-mail), do not invent facts, promises or dates; where something is unknown, leave a "
                "[placeholder]. Output only the reply text, no greeting line unless the thread uses one, no explanation.")
HTTP_TIMEOUT = 20


# ---- settings, secrets, log ----

def settings(root):
    """komunikace.txt next to the bridge → dict. Missing file = written with defaults (mode off)."""
    path = root.parent / SETTINGS_FILE
    if not path.exists():
        try:
            path.write_text(SETTINGS_DEFAULT, encoding="utf-8")
        except OSError:
            pass
    values = {}
    for line in SETTINGS_DEFAULT.splitlines() + (path.read_text(encoding="utf-8-sig").splitlines() if path.exists() else []):
        line = line.split("#", 1)[0].strip()
        name, sep, value = line.partition("=")
        if sep:
            values[name.strip().lower()] = value.strip()
    values["mode"] = values.get("mode", "off").lower() if values.get("mode", "").lower() in ("read", "send") else "off"
    values["sources"] = [s.strip().lower() for s in values.get("sources", "").split(",") if valid_source(s.strip().lower())]
    return values


def valid_source(spec):
    """"gmail" or "gmail:<account>": one source type can be read from several accounts (personal and company mailbox).
    The account name only picks the login (secrets/gmail-<account>.json) and the search (gmail.<account>.query)."""
    base, sep, account = spec.partition(":")
    if base not in SOURCES:
        return False
    return not sep or (getattr(SOURCES[base], "ACCOUNTS", False) and re.fullmatch(r"[a-z0-9_-]{1,20}", account) is not None)


def open_source(spec, values):
    """Source object for a sources entry, e.g. "slack" or "gmail:osobni"."""
    if not valid_source(spec):
        raise SourceError("unknown source " + spec)
    base, _, account = spec.partition(":")
    return SOURCES[base](values, account) if account else SOURCES[base](values)


def number(values, name, default, low, high):
    try:
        return max(low, min(high, int(values.get(name, default))))
    except ValueError:
        return default


def secret(name):
    try:
        return json.loads((SECRETS / (name + ".json")).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None


def save_secret(name, data):
    SECRETS.mkdir(parents=True, exist_ok=True)
    os.chmod(SECRETS, 0o700)
    path = SECRETS / (name + ".json")
    temp = path.with_name(path.name + ".tmp")
    fd = os.open(temp, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600)
    with os.fdopen(fd, "w", encoding="utf-8") as out:
        json.dump(data, out)
    os.replace(temp, path)


def log(root, action, source="", conversation="", count=""):
    """One line per action. Deliberately without message text, names or subjects (they are private)."""
    try:
        with open(root.parent / LOG_FILE, "a", encoding="utf-8") as out:
            out.write("\t".join([time.strftime("%Y-%m-%d %H:%M:%S"), action, source, conversation, str(count)]) + "\n")
    except OSError:
        pass


def atomic(path, text):
    temp = path.with_name(path.name + "." + secrets.token_hex(4) + ".tmp")
    try:
        temp.write_text(text, encoding="utf-8")
        os.replace(temp, path)
    finally:
        if temp.exists():
            temp.unlink()


def http(method, url, token=None, form=None, body=None, headers=None, sends=False):
    """sends = požadavek něco odesílá (mail, zpráva): když nepřijde odpověď, je výsledek nejasný (UnclearError), ne chyba."""
    data, head = None, dict(headers or {})
    if token:
        head["Authorization"] = "Bearer " + token
    if form is not None:
        data = urllib.parse.urlencode(form).encode()
        head["Content-Type"] = "application/x-www-form-urlencoded"
    elif body is not None:
        data = json.dumps(body).encode()
        head["Content-Type"] = "application/json; charset=utf-8"
    request = urllib.request.Request(url, data=data, method=method, headers=head)
    try:
        with urllib.request.urlopen(request, timeout=HTTP_TIMEOUT) as response:
            return json.loads(response.read().decode("utf-8") or "{}")
    except urllib.error.HTTPError as err:
        detail = err.read().decode("utf-8", "replace")[:300]
        kind = UnclearError if sends and err.code >= 500 else SourceError
        raise kind("HTTP " + str(err.code) + " " + " ".join(detail.split())) from None
    except urllib.error.URLError as err:   # nespojilo se nebo neodešel celý požadavek: určitě se nic nestalo
        raise SourceError(" ".join(str(err).split())[:300]) from None
    except (OSError, ValueError, http_client.HTTPException) as err:   # požadavek odešel, odpověď nepřišla nebo je rozbitá
        raise (UnclearError if sends else SourceError)(" ".join(str(err).split())[:300]) from None


class SourceError(Exception):
    pass


# Když odeslání nepotvrdí server, zpráva už možná odešla. Podle téhle věty to pozná i connect.py (mail_new). (quest:261)
UNCLEAR = "výsledek není jasný, zpráva možná odešla; neposílej ji znovu, nejdřív to ověř"


class UnclearError(SourceError):
    def __init__(self, detail):
        super().__init__(UNCLEAR + " (" + detail + ")")


def item(source, ident, **fields):
    """The normalised message every source returns. reply = what the source needs to answer (never shown, never edited
    by the desk: a send request only names the item id, the target is taken from here)."""
    base = {"id": source + ":" + ident, "source": source, "account": "", "kind": "", "conversation": "", "from": "",
            "subject": "", "text": "", "time": 0, "count": 1, "link": "", "link_app": "", "reply": {}}
    base.update(fields)
    base["text"] = " ".join(str(base["text"]).split())[:600]
    return base


# ---- Slack: user token of the user's own Slack app (xoxp-…) ----

class SlackSource:
    """Reads what the user sees: direct messages, group messages and (scope = all) channels they are a member of.
    "New" = after the user's own read mark (last_read), so what they already read in Slack does not show here.
    Needs a Slack app installed to the workspace with user scopes: channels:history groups:history im:history
    mpim:history channels:read groups:read im:read mpim:read users:read chat:write (setup: docs/komunikace.md)."""
    name = "slack"
    API = "https://slack.com/api/"

    def __init__(self, values):
        self.values = values
        self.creds = secret(self.name) or {}
        if not self.creds.get("token"):
            raise SourceError("not logged in: python3 ~/.gothelper/connect.py messages login slack")
        self.token = self.creds["token"]
        self.users = {}

    def call(self, method, **params):
        data = http("POST", self.API + method, self.token, form=params, sends=method == "chat.postMessage")
        if not data.get("ok"):
            raise SourceError(method + ": " + str(data.get("error") or "failed"))
        return data

    def user(self, ident):
        if ident and ident not in self.users:
            try:
                profile = self.call("users.info", user=ident)["user"]
                self.users[ident] = profile.get("profile", {}).get("display_name") or profile.get("real_name") or profile.get("name") or ident
            except SourceError:
                self.users[ident] = ident
        return self.users.get(ident, "")

    def conversations(self):
        types = "im,mpim" if self.values.get("slack.scope") == "dm" else "im,mpim,private_channel,public_channel"
        found, cursor = [], ""
        while True:
            page = self.call("users.conversations", types=types, exclude_archived="true", limit="200", cursor=cursor)
            found += page.get("channels") or []
            cursor = (page.get("response_metadata") or {}).get("next_cursor") or ""
            if not cursor:
                return found

    def links(self, channel, ts):
        team, url = self.creds.get("team_id", ""), self.creds.get("url", "").rstrip("/")
        web = url + "/archives/" + channel + "/p" + ts.replace(".", "") if url else ""
        app = "slack://channel?team=" + team + "&id=" + channel + ("&message=" + ts if ts else "") if team else ""
        return web, app

    def fetch(self, state):
        """Rotates through conversations: DMs every time, channels a slice per round (state keeps the position)."""
        chats = self.conversations()
        direct = [c for c in chats if c.get("is_im") or c.get("is_mpim")]
        rooms = [c for c in chats if not (c.get("is_im") or c.get("is_mpim"))]
        budget = number(self.values, "slack.channels", 40, 1, 400)
        start = int(state.get("slack_offset", 0)) % max(1, len(rooms)) if rooms else 0
        picked = (rooms[start:] + rooms[:start])[:max(0, budget - len(direct))]
        state["slack_offset"] = start + len(picked)
        items = []
        for chat in direct + picked:
            info = self.call("conversations.info", channel=chat["id"]).get("channel") or {}
            last_read = info.get("last_read") or "0"
            history = self.call("conversations.history", channel=chat["id"], oldest=last_read, limit="15").get("messages") or []
            history = [m for m in history if m.get("type") == "message" and m.get("user") != self.creds.get("user_id")
                       and m.get("subtype") not in ("channel_join", "channel_leave", "bot_add")]
            if not history:
                continue
            newest = history[0]
            if chat.get("is_im"):
                kind, where = "dm", self.user(chat.get("user"))
            elif chat.get("is_mpim"):
                kind, where = "group", ", ".join(re.sub(r"^mpdm-|-\d+$", "", chat.get("name") or "").split("--")) or "group"
            else:
                kind, where = "channel", "#" + (chat.get("name") or chat["id"])
            ts = newest.get("thread_ts") or newest["ts"]
            web, app = self.links(chat["id"], newest["ts"])
            if newest.get("thread_ts") and web:
                web += "?thread_ts=" + newest["thread_ts"] + "&cid=" + chat["id"]
            items.append(item(self.name, chat["id"] + ":" + newest["ts"], account=self.creds.get("team", ""), kind=kind,
                              conversation=where, **{"from": self.user(newest.get("user")) or newest.get("username", "")},
                              text=newest.get("text", ""), time=float(newest["ts"]), count=len(history), link=web, link_app=app,
                              reply={"channel": chat["id"], "thread_ts": ts if newest.get("thread_ts") or kind == "channel" else ""}))
        return items

    def thread(self, reply):
        if reply.get("thread_ts"):
            messages = self.call("conversations.replies", channel=reply["channel"], ts=reply["thread_ts"], limit="20").get("messages") or []
        else:
            messages = list(reversed(self.call("conversations.history", channel=reply["channel"], limit="12").get("messages") or []))
        return [(self.user(m.get("user")) or "?", m.get("text", "")) for m in messages]

    def send(self, reply, text):
        params = {"channel": reply["channel"], "text": text}
        if reply.get("thread_ts"):
            params["thread_ts"] = reply["thread_ts"]
        return self.call("chat.postMessage", **params).get("ts", "")

    @classmethod
    def login(cls):
        print("Slack: paste the User OAuth Token of your Slack app (starts xoxp-). It is not shown and goes only to "
              + str(SECRETS / "slack.json") + ".")
        token = getpass.getpass("Token: ").strip()
        who = http("POST", cls.API + "auth.test", token, form={})
        if not who.get("ok"):
            raise SystemExit("Slack refused the token: " + str(who.get("error")))
        save_secret("slack", {"token": token, "team": who.get("team", ""), "team_id": who.get("team_id", ""),
                              "url": who.get("url", ""), "user_id": who.get("user_id", "")})
        print("Logged in to Slack workspace " + who.get("team", "") + ".")


# ---- Gmail: OAuth of the user's own Google client (Desktop app) ----

class GmailSource:
    """New mail = Gmail search (gmail.query, default unread in inbox). Reply goes into the same thread (In-Reply-To,
    References, threadId), so it shows as a normal reply; send_new starts a new thread (quest:182). Scopes: gmail.readonly + gmail.send (no delete, no modify)."""
    name = "gmail"
    ACCOUNTS = True
    API = "https://gmail.googleapis.com/gmail/v1/users/me/"
    SCOPES = "https://www.googleapis.com/auth/gmail.readonly https://www.googleapis.com/auth/gmail.send"

    def __init__(self, values, account=""):
        """account = "" for the single default mailbox (secrets/gmail.json), or a name such as "osobni" for one of
        several mailboxes: messages carry source "gmail:osobni", so a reply always leaves from the account it came to."""
        self.values = values
        self.account = account
        self.name = "gmail:" + account if account else "gmail"
        self.creds = secret(self.secret_name(account)) or {}
        if not self.creds.get("refresh_token"):
            raise SourceError("not logged in: python3 ~/.gothelper/connect.py messages login " + self.name)
        self.token = self.access()

    @staticmethod
    def secret_name(account):
        return "gmail-" + account if account else "gmail"

    def access(self):
        if self.creds.get("access_token") and self.creds.get("expires", 0) > time.time() + 60:
            return self.creds["access_token"]
        data = http("POST", "https://oauth2.googleapis.com/token", form={
            "client_id": self.creds["client_id"], "client_secret": self.creds["client_secret"],
            "refresh_token": self.creds["refresh_token"], "grant_type": "refresh_token"})
        self.creds.update(access_token=data["access_token"], expires=time.time() + int(data.get("expires_in", 3600)))
        save_secret(self.secret_name(self.account), self.creds)
        return self.creds["access_token"]

    def get(self, path, **params):
        return http("GET", self.API + path + ("?" + urllib.parse.urlencode(params, doseq=True) if params else ""), self.token)

    def link(self, thread):
        """Tlačítko Otevřít: vlákno v Gmailu ve správné schránce. Účet se volí ?authuser=<e-mail> (Gmail ho bere
        i podle adresy, nezávisle na pořadí přihlášených účtů). Dřív /mail/u/<e-mail zakódovaný %40>/ – na to Gmail
        hlásil „Temporary Error“ (15. 12. 2026)."""
        account = self.creds.get("email", "")
        query = "?authuser=" + urllib.parse.quote(account, safe="@") if account else ""
        return "https://mail.google.com/mail/" + query + "#all/" + thread

    def fetch(self, state):
        query = (self.account and self.values.get("gmail." + self.account + ".query")) or self.values.get("gmail.query") or "is:unread in:inbox"
        found = self.get("messages", q=query, maxResults="25").get("messages") or []
        threads = {}
        for ref in found:
            if ref["threadId"] in threads:
                threads[ref["threadId"]]["count"] += 1
                continue
            message = self.get("messages/" + ref["id"], format="metadata", metadataHeaders=["From", "Subject", "Message-ID", "References"])
            head = {h["name"].lower(): h["value"] for h in (message.get("payload") or {}).get("headers") or []}
            sender = email.utils.parseaddr(head.get("from", ""))
            threads[ref["threadId"]] = item(self.name, ref["threadId"], account=self.creds.get("email", ""), kind="email",
                                            conversation=sender[1], **{"from": sender[0] or sender[1]}, subject=head.get("subject", ""),
                                            text=message.get("snippet", ""), time=int(message.get("internalDate", "0")) / 1000,
                                            link=self.link(ref["threadId"]),
                                            reply={"thread": ref["threadId"], "to": head.get("from", ""), "subject": head.get("subject", ""),
                                                   "message_id": head.get("message-id", ""), "references": head.get("references", "")})
        return list(threads.values())

    def thread(self, reply):
        data = self.get("threads/" + reply["thread"], format="metadata", metadataHeaders=["From"])
        out = []
        for message in data.get("messages") or []:
            head = {h["name"].lower(): h["value"] for h in (message.get("payload") or {}).get("headers") or []}
            out.append((email.utils.parseaddr(head.get("from", ""))[0] or "?", message.get("snippet", "")))
        return out[-12:]

    def search(self, query, limit):
        out = []
        for ref in self.get("messages", q=query, maxResults=str(limit)).get("messages") or []:
            message = self.get("messages/" + ref["id"], format="metadata", metadataHeaders=["From", "To", "Subject", "Date"])
            head = headers(message)
            out.append({"id": ref["id"], "thread": ref["threadId"], "from": head.get("from", ""), "to": head.get("to", ""),
                        "subject": head.get("subject", ""), "date": head.get("date", ""),
                        "unread": "UNREAD" in (message.get("labelIds") or []), "snippet": message.get("snippet", "")})
        return out

    def read(self, ident):
        """(odkaz, zprávy vlákna od nejnovější)."""
        thread = self.get("messages/" + ident, format="minimal").get("threadId")
        data = self.get("threads/" + thread, format="full")

        def entries():
            for message in reversed(data.get("messages") or []):
                head = headers(message)
                text, files = body(message.get("payload"))
                yield dict({n: head.get(n, "") for n in ("from", "to", "cc", "subject", "date")}, id=message.get("id", ""), files=files, text=text)
        return self.link(thread), entries()

    def reply_context(self, ident):
        message = self.get("messages/" + ident, format="metadata", metadataHeaders=["From", "Subject", "Message-ID", "References"])
        head = headers(message)
        return {"thread": message.get("threadId", ""), "message_id": head.get("message-id", ""),
                "references": head.get("references", ""), "subject": head.get("subject", ""), "from": head.get("from", "")}

    def aliases(self):
        """Adresy, za které schránka smí posílat (Gmail → Nastavení → Účty → Odeslat jako): přihlášený účet
        a ověřené aliasy, např. obchod@gmail.example posílá jako info@firma.example. Stačí oprávnění gmail.readonly."""
        found = self.get("settings/sendAs").get("sendAs") or []
        return [a["sendAsEmail"].lower() for a in found if a.get("sendAsEmail") and a.get("verificationStatus") in (None, "accepted")]

    def send_new(self, to, cc, subject, text, sender="", reply=None):
        """Nový mail (nové vlákno): bez threadId a bez In-Reply-To/References, takže Gmail založí samostatnou konverzaci.
        reply = reply_context(): odpověď do existujícího vlákna (threadId + In-Reply-To/References), jinak nové vlákno.
        sender = odesílací adresa schránky (alias); prázdná = výchozí adresa schránky. Stačí stávající oprávnění gmail.send."""
        message = EmailMessage()
        if sender:
            if sender.lower() not in self.aliases():
                raise SourceError("mailbox cannot send as " + sender)
            message["From"] = sender
        message["To"] = ", ".join(to)
        if cc:
            message["Cc"] = ", ".join(cc)
        message["Subject"] = subject
        payload = {}
        if reply:
            if reply.get("message_id"):
                message["In-Reply-To"] = reply["message_id"]
                message["References"] = (reply.get("references", "") + " " + reply["message_id"]).strip()
            payload["threadId"] = reply["thread"]
        message.set_content(text)
        payload["raw"] = base64.urlsafe_b64encode(message.as_bytes()).decode()
        return http("POST", self.API + "messages/send", self.token, body=payload, sends=True).get("id", "")

    def send(self, reply, text):
        message = EmailMessage()
        message["To"] = reply["to"]
        subject = reply.get("subject", "")
        message["Subject"] = subject if subject.lower().startswith("re:") else "Re: " + subject
        if reply.get("message_id"):
            message["In-Reply-To"] = reply["message_id"]
            message["References"] = (reply.get("references", "") + " " + reply["message_id"]).strip()
        message.set_content(text)
        raw = base64.urlsafe_b64encode(message.as_bytes()).decode()
        return http("POST", self.API + "messages/send", self.token, body={"raw": raw, "threadId": reply["thread"]}, sends=True).get("id", "")

    @classmethod
    def login(cls, account=""):
        """Installed-app OAuth with PKCE on a loopback port (Google's standard for desktop apps). WSL2 forwards
        localhost, so the browser on Windows reaches it."""
        print("Gmail: client ID and secret of your Google OAuth client (type Desktop app). Neither is shown; both go only to "
              + str(SECRETS / (cls.secret_name(account) + ".json")) + ".")
        client_id = getpass.getpass("Client ID: ").strip()
        client_secret = getpass.getpass("Client secret: ").strip()
        verifier = secrets.token_urlsafe(48)
        challenge = base64.urlsafe_b64encode(hashlib.sha256(verifier.encode()).digest()).decode().rstrip("=")
        state, got = secrets.token_urlsafe(16), {}

        class Back(http_server.BaseHTTPRequestHandler):
            def do_GET(self):
                query = dict(urllib.parse.parse_qsl(urllib.parse.urlparse(self.path).query))
                if query.get("state") == state:
                    got.update(query)
                self.send_response(200)
                self.send_header("Content-Type", "text/plain; charset=utf-8")
                self.end_headers()
                self.wfile.write("Hotovo, okno můžeš zavřít. / Done, you can close this tab.".encode())

            def log_message(self, *args):
                pass

        server = http_server.HTTPServer(("127.0.0.1", 0), Back)
        redirect = "http://127.0.0.1:" + str(server.server_port)
        print("\nOpen this address in the browser and allow access:\n" + "https://accounts.google.com/o/oauth2/v2/auth?" + urllib.parse.urlencode({
            "client_id": client_id, "redirect_uri": redirect, "response_type": "code", "scope": cls.SCOPES, "access_type": "offline",
            "prompt": "consent", "state": state, "code_challenge": challenge, "code_challenge_method": "S256"}) + "\n")
        server.timeout = 300
        while not got:
            server.handle_request()
        if "code" not in got:
            raise SystemExit("Google did not allow access: " + got.get("error", "?"))
        data = http("POST", "https://oauth2.googleapis.com/token", form={
            "client_id": client_id, "client_secret": client_secret, "code": got["code"], "code_verifier": verifier,
            "redirect_uri": redirect, "grant_type": "authorization_code"})
        profile = http("GET", cls.API + "profile", data["access_token"])
        save_secret(cls.secret_name(account), {"client_id": client_id, "client_secret": client_secret, "refresh_token": data["refresh_token"],
                              "access_token": data["access_token"], "expires": time.time() + int(data.get("expires_in", 3600)),
                              "email": profile.get("emailAddress", "")})
        print("Logged in to Gmail " + profile.get("emailAddress", "") + (" as gmail:" + account if account else "") + ".")


# ---- IMAP + SMTP: any ordinary mailbox (own domain, hosting, Seznam…), user name and password ----

# Hledání se píše stejně jako v Gmailu, aby session i komunikace.txt měly jeden zápis pro všechny schránky. Co IMAP neumí
# (OR, závorky), se odmítne chybou – tiché vynechání podmínky by vrátilo něco jiného, než na co se uživatel ptal.
QUERY_TOKEN = re.compile(r'(-?)(?:([a-z_0-9]+):)?(?:"([^"]*)"|(\S+))', re.I)
IMAP_FLAGS = {"unread": "UNSEEN", "read": "SEEN", "starred": "FLAGGED"}
IMAP_FIELDS = {"from": "FROM", "to": "TO", "cc": "CC", "bcc": "BCC", "subject": "SUBJECT"}
MONTHS = ("Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec")
# Kde server neoznačí složky sám (RFC 6154), poznají se podle obvyklého jména.
IMAP_SPECIAL = {"sent": ("sent", "sent items", "sent messages", "odeslané", "odeslaná pošta"),
                "drafts": ("drafts", "koncepty", "rozepsané"), "trash": ("trash", "deleted items", "deleted messages", "koš"),
                "junk": ("junk", "spam", "junk e-mail", "nevyžádaná pošta")}


def imap_date(when):
    return "%d-%s-%d" % (when.tm_mday, MONTHS[when.tm_mon - 1], when.tm_year)   # vždy anglicky, bez ohledu na jazyk systému


def imap_quote(text):
    if any(ord(ch) < 32 for ch in text):
        raise SourceError("bad character in search")
    return '"' + text.replace("\\", "\\\\").replace('"', '\\"') + '"'


def imap_query(query):
    """Zápis Gmailu → (složka, podmínky IMAP). Složka: "inbox", "sent"…, jméno složky, nebo "" = všechny kromě koše a spamu.
    Podmínka = (příkaz, text): text je jen u hledání s diakritikou, to se serveru posílá zvlášť v UTF-8."""
    folder, out = "", []

    def text_term(prefix, value):
        if value.isascii():
            out.append((prefix + " " + imap_quote(value), None))
        else:
            imap_quote(value)
            out.append((prefix, value))

    for minus, key, quoted, word in QUERY_TOKEN.findall(query or ""):
        key, value, no = key.lower(), quoted or word, "NOT " if minus else ""
        if not key and not quoted and (value == "OR" or value[:1] in "({" or value[-1:] in ")}"):
            raise SourceError("this mailbox (IMAP) cannot search with OR or brackets; search separately")
        if not value:
            continue
        if not key:
            text_term(no + "TEXT", value)
        elif key in IMAP_FIELDS:
            text_term(no + IMAP_FIELDS[key], value)
        elif key == "is" and value.lower() in IMAP_FLAGS:
            out.append((no + IMAP_FLAGS[value.lower()], None))
        elif key in ("in", "label") and not minus:
            folder = "" if value.lower() in ("anywhere", "all") else {"spam": "junk"}.get(value.lower(), value)
        elif key in ("newer_than", "older_than") and re.fullmatch(r"\d{1,4}[dmy]", value.lower()):
            days = int(value[:-1]) * {"d": 1, "m": 30, "y": 365}[value[-1].lower()]
            day = imap_date(time.localtime(time.time() - days * 86400))
            out.append((no + ("SINCE " if key == "newer_than" else "BEFORE ") + day, None))
        elif key in ("after", "before") and re.fullmatch(r"\d{4}[/-]\d{1,2}[/-]\d{1,2}", value):
            try:
                day = imap_date(time.strptime(value.replace("/", "-"), "%Y-%m-%d"))
            except ValueError:
                raise SourceError("bad date " + value) from None
            out.append((no + ("SINCE " if key == "after" else "BEFORE ") + day, None))
        elif key == "has" and value.lower() == "attachment":
            out.append((no + 'HEADER Content-Type "multipart/mixed"', None))   # IMAP přílohy nezná; tohle je nejbližší znak
        else:
            raise SourceError("this mailbox (IMAP) does not know " + key + ":" + value + "; use from: to: cc: subject: is:unread "
                              "in: newer_than: older_than: after: before: has:attachment")
    return folder, out


def folder_name(raw):
    """Jméno složky ze serveru je v „modified UTF-7“ (Odeslan&AOE-) → čitelně."""
    def part(match):
        code = match.group(1)
        if not code:
            return "&"
        try:
            return base64.b64decode(code.replace(",", "/") + "=" * (-len(code) % 4)).decode("utf-16-be")
        except ValueError:
            return match.group(0)
    return re.sub(r"&([^-]*)-", part, raw)


def mail_header(message, name):
    """Hlavička čitelně a na jednom řádku; rozbitá hlavička (běžné u spamu) nesmí shodit celé stahování."""
    try:
        return " ".join(str(message.get(name) or "").split())
    except Exception:   # parser e-mailů v Pythonu na vadných hlavičkách hází různé výjimky
        return ""


def mail_time(message):
    try:
        return email.utils.parsedate_to_datetime(mail_header(message, "Date")).timestamp()
    except (TypeError, ValueError, OverflowError, AttributeError):
        return 0


def mail_text(message):
    """(text, názvy příloh) z celé zprávy – totéž co body() u Gmailu."""
    plain, html_parts, files = [], [], []
    for part in message.walk():
        try:
            name = part.get_filename()
            mime = part.get_content_type()
            if name:
                files.append(" ".join(str(name).split()))
            elif mime in ("text/plain", "text/html"):
                data = part.get_payload(decode=True) or b""
                try:
                    text = data.decode(part.get_content_charset() or "utf-8", "replace")
                except LookupError:   # neznámé kódování
                    text = data.decode("utf-8", "replace")
                (plain if mime == "text/plain" else html_parts).append(text)
        except Exception:   # jedna vadná část nezakryje zbytek zprávy
            continue
    return readable(plain, html_parts), files


class ImapSource:
    """Ordinary mailbox: reads over IMAP, sends over SMTP. For what the user sees it behaves like GmailSource (same search,
    threads, replies). It never changes the mailbox: folders are opened read-only and bodies fetched with PEEK, so nothing
    is marked as read; the only write is a copy of a sent mail in the Sent folder. Both connections are encrypted and check
    the server certificate.

    Message id = 24 hex digits: checksum of the folder name, UIDVALIDITY and UID. When the server renumbers a folder, an old
    id stops matching instead of pointing to a different message."""
    name = "imap"
    ACCOUNTS = True
    PREVIEW = 30000     # bytes of a message for the preview in the window (attachments are not downloaded)

    def __init__(self, values, account=""):
        self.values = values
        self.name = "imap:" + account if account else "imap"
        self.account = account
        self.creds = secret(self.secret_name(account)) or {}
        if not self.creds.get("password"):
            raise SourceError("not logged in: python3 ~/.gothelper/connect.py messages login " + self.name)
        self.warning = ""   # mail odešel, ale něco kolem se nepovedlo (kopie v Odeslaných); jde do záznamu

    @staticmethod
    def secret_name(account):
        return "imap-" + account if account else "imap"

    # -- spojení --

    @contextlib.contextmanager
    def connection(self):
        """Přihlášené spojení na jednu akci. Heslo jde přes AUTHENTICATE PLAIN v UTF-8 (LOGIN by neuměl diakritiku)."""
        conn = None
        try:
            conn = imaplib.IMAP4_SSL(self.creds["imap_host"], int(self.creds.get("imap_port", 993)),
                                     ssl_context=ssl.create_default_context(), timeout=HTTP_TIMEOUT)
            if "AUTH=PLAIN" in conn.capabilities:
                conn.authenticate("PLAIN", lambda _: self.plain())
            else:
                conn.login(self.creds["user"], self.creds["password"])
            yield conn
        except (imaplib.IMAP4.error, OSError, UnicodeError) as err:
            raise SourceError("IMAP: " + " ".join(str(err).split())[:250]) from None
        finally:
            if conn is not None:
                try:
                    conn.logout()
                except (imaplib.IMAP4.error, OSError):
                    pass

    def plain(self):
        return ("\0" + self.creds["user"] + "\0" + self.creds["password"]).encode("utf-8")

    @staticmethod
    def ok(answer):
        status, data = answer
        if status != "OK":
            raise SourceError("IMAP: " + " ".join(str(data).split())[:250])
        return data

    def folders(self, conn):
        """[(jméno na serveru, čitelné jméno, druh)]; druh = inbox / sent / drafts / trash / junk / ""."""
        out = []
        for line in self.ok(conn.list()):
            tail = None
            if isinstance(line, tuple):         # jméno poslané jako literál
                line, tail = line[0], line[1].decode("ascii", "replace")
            if not line:
                continue
            match = re.match(r'\((.*?)\) (?:"((?:[^"\\]|\\.)*)"|NIL) (.*)$', line.decode("ascii", "replace"))
            if not match or "\\noselect" in match.group(1).lower() or "\\nonexistent" in match.group(1).lower():
                continue
            raw = tail if tail is not None else match.group(3)
            if tail is None and raw.startswith('"'):
                raw = re.sub(r"\\(.)", r"\1", raw[1:-1])
            shown, flags = folder_name(raw), match.group(1).lower()
            last = (shown.rsplit(match.group(2), 1)[-1] if match.group(2) else shown).lower()
            kind = "inbox" if raw.upper() == "INBOX" else next((k for k in IMAP_SPECIAL if "\\" + k in flags), "")
            out.append([raw, shown, kind, last])
        for kind, names in IMAP_SPECIAL.items():
            if not any(f[2] == kind for f in out):
                for f in out:
                    if not f[2] and f[3] in names:
                        f[2] = kind
                        break
        return [tuple(f[:3]) for f in out]

    def pick(self, folders, wanted):
        if not wanted:
            return [f for f in folders if f[2] not in ("trash", "junk", "drafts")]
        wanted = wanted.lower()
        found = [f for f in folders if f[2] == wanted] or [f for f in folders if f[1].lower() == wanted]
        if not found:
            raise SourceError("no folder " + wanted + "; folders: " + ", ".join(f[1] for f in folders)[:200])
        return found

    def open(self, conn, folder):
        """Otevře složku jen ke čtení, vrátí začátek ID jejích zpráv."""
        self.ok(conn.select(imap_quote(folder), readonly=True))
        validity = (conn.response("UIDVALIDITY")[1] or [None])[0]
        return "%08x%08x" % (zlib.crc32(folder.encode()), int(validity or 0))

    def uids(self, conn, terms):
        """UID zpráv, které splní všechny podmínky. Text s diakritikou jde jako literál v UTF-8 (imaplib umí jeden na příkaz),
        proto má každý takový svůj dotaz a výsledky se protnou."""
        ascii_terms = [t for t, value in terms if value is None]
        found = None
        for term, value in ([(" ".join(ascii_terms) or "ALL", None)] if ascii_terms or not terms else []) + [t for t in terms if t[1] is not None]:
            if value is None:
                data = self.ok(conn.uid("SEARCH", term))
            else:
                conn.literal = value.encode("utf-8")
                data = self.ok(conn.uid("SEARCH", "CHARSET", "UTF-8", term))
            hits = {int(n) for n in b" ".join(d for d in data if d).split()}
            found = hits if found is None else found & hits
        return sorted(found or ())

    def load(self, conn, prefix, uids, what):
        """[(id, zpráva, přečtená?)]; what = část zprávy bez označení za přečtenou (BODY.PEEK…)."""
        if not uids:
            return []
        out = []
        data = self.ok(conn.uid("FETCH", ",".join(str(u) for u in uids), "(UID FLAGS " + what + ")"))
        for at, part in enumerate(data):
            if not isinstance(part, tuple):
                continue
            tail = data[at + 1] if at + 1 < len(data) and isinstance(data[at + 1], bytes) else b""
            info = part[0] + b" " + tail        # server smí UID a FLAGS poslat před tělem i za ním
            uid = re.search(rb"UID (\d+)", info)
            if uid:
                out.append((prefix + "%08x" % int(uid.group(1)), email.message_from_bytes(part[1], policy=email.policy.default),
                            b"\\seen" in info.lower()))
        return out

    HEADERS = "BODY.PEEK[HEADER.FIELDS (FROM TO CC REPLY-TO SUBJECT DATE MESSAGE-ID REFERENCES IN-REPLY-TO)]"

    def find(self, conn, ident):
        """ID → (složky, složka, začátek ID, UID). Neplatné nebo přečíslované ID = chyba."""
        folders = self.folders(conn)
        for raw, _, _ in folders:
            if ident[:8] == "%08x" % zlib.crc32(raw.encode()):
                prefix = self.open(conn, raw)
                if ident[:16] == prefix and len(ident) == 24:
                    return folders, raw, prefix, int(ident[16:], 16)
        raise SourceError("message not found, search again")

    @staticmethod
    def root(message):
        """Message-ID první zprávy vlákna (podle References / In-Reply-To), jinak vlastní."""
        ids = re.findall(r"<[^<>\s]+>", mail_header(message, "References") or mail_header(message, "In-Reply-To"))
        return ids[0] if ids else mail_header(message, "Message-ID")

    def conversation(self, conn, ident):
        """ID všech zpráv vlákna od nejstarší: IMAP vlákna nezná, tak se hledají zprávy se stejným začátkem (References)
        ve složce zprávy, v doručené a odeslané poště."""
        folders, home, prefix, uid = self.find(conn, ident)
        own = self.load(conn, prefix, [uid], self.HEADERS)
        if not own:
            raise SourceError("message not found, search again")
        root, found = self.root(own[0][1]), {ident: (mail_time(own[0][1]), home, uid)}
        if root and root.isascii():
            term = "OR HEADER Message-ID " + imap_quote(root) + " OR HEADER References " + imap_quote(root) + " HEADER In-Reply-To " + imap_quote(root)
            for raw in dict.fromkeys([home] + [f[0] for f in folders if f[2] in ("inbox", "sent")]):
                prefix = self.open(conn, raw)
                for key, message, _ in self.load(conn, prefix, self.uids(conn, [(term, None)])[-50:], self.HEADERS):
                    found.setdefault(key, (mail_time(message), raw, int(key[16:], 16)))
        return [(key, raw, uid) for key, (_, raw, uid) in sorted(found.items(), key=lambda f: f[1][0])]

    # -- co volá zbytek Komunikace (stejné jako u Gmailu) --

    def link(self, folder="INBOX", uid=0):
        """Tlačítko Otevřít: zpráva v Roundcube, pokud ho přihlášení na serveru našlo; jinak bez odkazu."""
        base = self.creds.get("webmail", "")
        if not base:
            return ""
        return base + "/?" + urllib.parse.urlencode(dict({"_task": "mail", "_mbox": folder}, **({"_uid": uid, "_action": "show"} if uid else {})))

    def fetch(self, state):
        query = (self.account and self.values.get("imap." + self.account + ".query")) or self.values.get("imap.query") or "is:unread in:inbox"
        threads = {}
        with self.connection() as conn:
            for raw, _, _ in self.pick(self.folders(conn), imap_query(query)[0]):
                prefix = self.open(conn, raw)
                for ident, message, _ in reversed(self.load(conn, prefix, self.uids(conn, imap_query(query)[1])[-25:],
                                                            "BODY.PEEK[]<0." + str(self.PREVIEW) + ">")):
                    root = self.root(message) or ident
                    if root in threads:
                        threads[root]["count"] += 1
                        continue
                    # Reply-To: kontaktní formuláře posílají z adresy webu a zákazníka uvádějí tady. Okno ukazuje právě tuhle
                    # adresu (conversation), takže uživatel při potvrzení vidí, komu odpověď opravdu odejde.
                    sender = email.utils.parseaddr(mail_header(message, "From"))
                    to = email.utils.parseaddr(mail_header(message, "Reply-To"))[1] or sender[1]
                    threads[root] = item(self.name, ident, account=self.creds.get("email", ""), kind="email", conversation=to,
                                         **{"from": sender[0] or sender[1]}, subject=mail_header(message, "Subject"),
                                         text=mail_text(message)[0], time=mail_time(message), link=self.link(raw, int(ident[16:], 16)),
                                         reply={"thread": ident, "to": to, "subject": mail_header(message, "Subject"),
                                                "message_id": mail_header(message, "Message-ID"),
                                                "references": mail_header(message, "References") or mail_header(message, "In-Reply-To")})
        return list(threads.values())

    def messages(self, conn, ident, what, newest):
        """Zprávy vlákna od nejnovější, po jedné (volající může přestat, když má dost)."""
        for key, raw, uid in reversed(self.conversation(conn, ident)[-newest:]):
            for _, message, _ in self.load(conn, self.open(conn, raw), [uid], what):
                yield key, message

    def thread(self, reply):
        with self.connection() as conn:
            found = [(email.utils.parseaddr(mail_header(m, "From"))[0] or "?", mail_text(m)[0])
                     for _, m in self.messages(conn, reply["thread"], "BODY.PEEK[]<0." + str(self.PREVIEW) + ">", 12)]
        return found[::-1]

    def search(self, query, limit):
        folder, terms = imap_query(query)
        out = []
        with self.connection() as conn:
            for raw, _, _ in self.pick(self.folders(conn), folder):
                prefix = self.open(conn, raw)
                for ident, message, seen in self.load(conn, prefix, self.uids(conn, terms)[-limit:], "BODY.PEEK[]<0." + str(self.PREVIEW) + ">"):
                    out.append((mail_time(message), {
                        "id": ident, "thread": ident, "from": mail_header(message, "From"), "to": mail_header(message, "To"),
                        "subject": mail_header(message, "Subject"), "date": mail_header(message, "Date"), "unread": not seen,
                        "snippet": " ".join(mail_text(message)[0].split())[:200]}))
        return [entry for _, entry in sorted(out, key=lambda m: m[0], reverse=True)[:limit]]

    def read(self, ident):
        """(odkaz, zprávy vlákna od nejnovější)."""
        def entries():
            with self.connection() as conn:
                for key, message in self.messages(conn, ident, "BODY.PEEK[]", 50):
                    text, files = mail_text(message)
                    yield dict({n: mail_header(message, n) for n in ("from", "to", "cc", "subject", "date")}, id=key, files=files, text=text)
        with self.connection() as conn:
            _, raw, _, uid = self.find(conn, ident)
        return self.link(raw, uid), entries()

    def reply_context(self, ident):
        with self.connection() as conn:
            _, _, prefix, uid = self.find(conn, ident)
            found = self.load(conn, prefix, [uid], self.HEADERS)
        if not found:
            raise SourceError("message not found, search again")
        message = found[0][1]
        return {"thread": ident, "message_id": mail_header(message, "Message-ID"),
                "references": mail_header(message, "References") or mail_header(message, "In-Reply-To"),
                "subject": mail_header(message, "Subject"), "from": mail_header(message, "From")}

    def aliases(self):
        return [self.creds.get("email", "").lower()]

    def smtp(self):
        """Přihlášené SMTP: port 465 šifruje od začátku, jiný (587) přes povinné STARTTLS."""
        host, port, context = self.creds["smtp_host"], int(self.creds.get("smtp_port", 465)), ssl.create_default_context()
        if port == 465:
            conn = smtplib.SMTP_SSL(host, port, timeout=HTTP_TIMEOUT, context=context)
        else:
            conn = smtplib.SMTP(host, port, timeout=HTTP_TIMEOUT)
        try:
            if port != 465:
                conn.starttls(context=context)
            conn.ehlo()
            code, text = conn.docmd("AUTH", "PLAIN " + base64.b64encode(self.plain()).decode())
            if code != 235:
                raise SourceError("SMTP login: " + str(code) + " " + text.decode("utf-8", "replace")[:200])
        except BaseException:
            conn.close()
            raise
        return conn

    def send_new(self, to, cc, subject, text, sender="", reply=None):
        address = self.creds["email"]
        if sender and sender.lower() not in self.aliases():
            raise SourceError("mailbox cannot send as " + sender)
        message = EmailMessage()
        message["From"] = email.headerregistry.Address(self.creds.get("name", ""), addr_spec=address)
        message["To"] = ", ".join(to)
        if cc:
            message["Cc"] = ", ".join(cc)
        message["Subject"] = subject
        message["Date"] = email.utils.localtime()
        message["Message-ID"] = email.utils.make_msgid(domain=address.rpartition("@")[2])   # jinak by prozradilo jméno počítače
        if reply and reply.get("message_id"):
            message["In-Reply-To"] = reply["message_id"]
            message["References"] = (reply.get("references", "") + " " + reply["message_id"]).strip()
        message.set_content(text)
        try:
            conn = self.smtp()
            try:
                refused = conn.send_message(message)
            except (smtplib.SMTPServerDisconnected, OSError) as err:
                # Odmítnutí serverem (ostatní SMTPException) = neodešlo. Spadlé spojení nebo vypršený čas = nevíme.
                if isinstance(err, smtplib.SMTPException) and not isinstance(err, smtplib.SMTPServerDisconnected):
                    raise
                raise UnclearError("SMTP: " + " ".join(str(err).split())[:150] + "; kopie v odeslaných chybí i u odeslaného, "
                                   "ověř to u příjemce") from None
            finally:
                conn.close()
        except (smtplib.SMTPException, OSError, UnicodeError) as err:
            raise SourceError("SMTP: " + " ".join(str(err).split())[:250]) from None
        # Od téhle chvíle je mail venku. Nepovedená kopie proto není chyba odeslání – jinak by ho uživatel poslal podruhé.
        try:
            with self.connection() as conn:
                sent = next((f[0] for f in self.folders(conn) if f[2] == "sent"), None)
                if sent is None:
                    raise SourceError("no Sent folder")
                self.ok(conn.append(imap_quote(sent), "(\\Seen)", None, message.as_bytes(policy=email.policy.SMTP)))
        except SourceError as err:
            self.warning = str(err)
        if refused:
            raise SourceError("server odmítl adresy " + ", ".join(refused) + "; ostatním mail ODEŠEL, neposílej jim ho znovu")
        return message["Message-ID"]

    def send(self, reply, text):
        subject = reply.get("subject", "")
        return self.send_new([reply["to"]], [], subject if subject.lower().startswith("re:") else "Re: " + subject, text, reply=reply)

    @classmethod
    def login(cls, account=""):
        """Zeptá se na adresu a heslo, vyzkouší čtení i odesílání (nic nepošle) a teprve pak přihlášení uloží."""
        def ask(label, default):
            return input(label + (" [" + default + "]" if default else "") + ": ").strip() or default
        path = SECRETS / (cls.secret_name(account) + ".json")
        print("Mailbox over IMAP/SMTP. The password is not shown and goes only to " + str(path) + ". Enter = value in brackets.")
        address = ask("E-mail", "")
        if not ADDRESS.fullmatch(address):
            raise SystemExit("That is not an e-mail address.")
        host = ask("IMAP server", "mail." + address.rpartition("@")[2])
        data = {"email": address, "user": ask("User name", address), "name": ask("Your name shown to recipients (optional)", ""),
                "imap_host": host, "imap_port": 993, "smtp_host": ask("SMTP server", host), "smtp_port": int(ask("SMTP port (465 or 587)", "465")),
                "password": getpass.getpass("Password: ")}
        box = cls.__new__(cls)
        box.values, box.account, box.creds, box.warning = {}, account, data, ""
        try:
            with box.connection() as conn:
                folders = box.folders(conn)
            box.smtp().close()
        except (SourceError, smtplib.SMTPException, OSError) as err:
            raise SystemExit("Not saved, login failed: " + " ".join(str(err).split())[:300])
        data["webmail"] = cls.roundcube(host)
        save_secret(cls.secret_name(account), data)
        print("Logged in to " + address + " as " + ("imap:" + account if account else "imap") + ": reading and sending work, "
              + str(len(folders)) + " folders" + ("" if any(f[2] == "sent" for f in folders) else ", NO Sent folder (copies will not be kept)")
              + (", Open button leads to " + data["webmail"] if data["webmail"] else ", no Roundcube found (no Open link)") + ".")

    @staticmethod
    def roundcube(host):
        """Běží na stejném serveru Roundcube? Pozná se podle jeho cookie; heslo se nikam neposílá."""
        try:
            with urllib.request.urlopen("https://" + host + "/", timeout=HTTP_TIMEOUT) as page:
                if "roundcube" in " ".join(page.headers.get_all("Set-Cookie") or []).lower():
                    return "https://" + host
        except (OSError, ValueError):
            pass
        return ""


# New channel (Teams, …) = one class with fetch/thread/send/login and a line here.
SOURCES = {"slack": SlackSource, "gmail": GmailSource, "imap": ImapSource}
MAIL = ("gmail", "imap")      # zdroje, které umí nový mail, hledání a čtení vláken


def is_mail(source):
    return source.partition(":")[0] in MAIL


# ---- commands (connect.py messages …) ----

def fetch(root):
    """All enabled sources → messages.json in the bridge: {"updated", "mode", "sources": [{name, ok, error}], "items"}.
    One broken source does not hide the others; its error is shown in the window."""
    values = settings(root)
    output = {"updated": time.time(), "mode": values["mode"], "sources": [], "items": []}
    if values["mode"] == "off":
        atomic(root / OUTPUT_FILE, json.dumps(output, ensure_ascii=False))
        return output
    state_path = root.parent / "komunikace-stav.json"
    try:
        state = json.loads(state_path.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        state = {}
    for name in values["sources"]:
        try:
            found = open_source(name, values).fetch(state)
            output["items"] += found
            output["sources"].append({"name": name, "ok": True, "error": "", "count": len(found)})
            log(root, "fetch", name, "", len(found))
        except (SourceError, KeyError) as err:
            output["sources"].append({"name": name, "ok": False, "error": str(err), "count": 0})
            log(root, "fetch-error", name, "", "")
    output["items"].sort(key=lambda i: i["time"], reverse=True)
    output["items"] = output["items"][:number(values, "limit", 60, 1, 500)]
    atomic(state_path, json.dumps(state))
    atomic(root / OUTPUT_FILE, json.dumps(output, ensure_ascii=False))
    return output


def log_warning(root, box):
    """Mail odešel, ale kopie v Odeslaných se nepovedla: jen řádek do záznamu, ne chyba (viz ImapSource.send_new)."""
    if getattr(box, "warning", ""):
        log(root, "sent-copy-error", box.name, "", "")


def find(root, ident):
    try:
        for entry in json.loads((root / OUTPUT_FILE).read_text(encoding="utf-8")).get("items") or []:
            if entry.get("id") == ident:
                return entry
    except (OSError, ValueError):
        pass
    return None


def request(root, ident, prefix):
    """Requests from the desk: <prefix>-<id>.json in the bridge, read once and deleted."""
    if not re.fullmatch(r"[0-9a-f]{6,32}", ident):
        raise SystemExit("bad id")
    path = root / (prefix + "-" + ident + ".json")
    try:
        return json.loads(path.read_text(encoding="utf-8-sig"))
    finally:
        path.unlink(missing_ok=True)


def answer(root, ident, prefix, status, text=""):
    atomic(root / (prefix + "-" + ident + ".out.json"), json.dumps({"status": status, "text": text}, ensure_ascii=False))


def draft(root, ident, env=None):
    """Draft request {"item": id, "hint": "what the user wants to say"} → draft-<id>.out.json {"status", "text"}.
    The thread goes to Claude without any tools; nothing is sent."""
    try:
        ask = request(root, ident, "draft")
        entry = find(root, ask.get("item", ""))
        if not entry:
            return answer(root, ident, "draft", "error", "message is no longer in the list")
        values = settings(root)
        if values["mode"] == "off":
            return answer(root, ident, "draft", "error", "messages are off")
        lines = open_source(entry["source"], values).thread(entry["reply"])
        thread = "\n".join(who + ": " + " ".join(text.split())[:800] for who, text in lines)
        prompt = ("Channel: " + entry["source"] + " " + entry["kind"] + " " + entry["conversation"]
                  + ("\nSubject: " + entry["subject"] if entry["subject"] else "") + "\n\nThread (oldest first):\n" + thread
                  + ("\n\nWhat the user wants to say: " + ask["hint"] if ask.get("hint") else ""))
        cli = shutil.which("claude") or str(Path.home() / ".local" / "bin" / "claude")
        result = subprocess.run([cli, "-p", "--model", values.get("draft.model") or "haiku", "--tools", "", "--no-session-persistence",
                                 "--strict-mcp-config", "--setting-sources", "project", "--system-prompt", DRAFT_SYSTEM, "--", prompt],
                                capture_output=True, text=True, timeout=120, cwd=str(Path.home() / ".gothelper"), env=env)
        if result.returncode or not result.stdout.strip():
            raise SourceError((result.stderr or "empty answer").strip()[-300:])
        log(root, "draft", entry["source"], entry["reply"].get("channel") or entry["reply"].get("thread", ""), "")
        answer(root, ident, "draft", "ok", result.stdout.strip())
    except (SourceError, KeyError, OSError, ValueError, subprocess.SubprocessError) as err:
        answer(root, ident, "draft", "error", " ".join(str(err).split())[:300])


def send(root, ident):
    """Send request {"item": id, "text": exact text, "confirmed": true} → send-msg-<id>.out.json.
    Sent only in mode send, only to an item that is in the current list (target taken from the item, never from the
    request) and only when the card confirmed it. No retry: a failed send is reported, the user decides."""
    try:
        ask = request(root, ident, "send-msg")
        values = settings(root)
        entry = find(root, ask.get("item", ""))
        text = str(ask.get("text") or "").strip()
        if values["mode"] != "send":
            return answer(root, ident, "send-msg", "error", "sending is off (komunikace.txt: mode = send)")
        if ask.get("confirmed") is not True or not text:
            return answer(root, ident, "send-msg", "error", "not confirmed")
        if not entry:
            return answer(root, ident, "send-msg", "error", "message is no longer in the list")
        box = open_source(entry["source"], values)
        box.send(entry["reply"], text)
        log_warning(root, box)
        log(root, "send", entry["source"], entry["reply"].get("channel") or entry["reply"].get("thread", ""), len(text))
        answer(root, ident, "send-msg", "ok")
    except (SourceError, KeyError, OSError, ValueError) as err:
        log(root, "send-error", "", "", "")
        answer(root, ident, "send-msg", "error", " ".join(str(err).split())[:300])


# ---- nový mail (quest:182) ----

MAX_RECIPIENTS = 20
MAX_MAIL_TEXT = 20000
ADDRESS = re.compile(r"[^@\s<>,;:\"()\[\]\\]+@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+")


def addresses(value, required):
    """'Jana <j@firma.cz>, k@x.cz' (nebo seznam) → seznam čistých adres. Rozbitá, prázdná nebo podezřelá adresa
    (zalomení řádku = pokus vložit další hlavičku) celou žádost odmítne – raději nic, než mail někomu jinému."""
    parts = value if isinstance(value, list) else str(value or "").split(",")
    parts = [str(p).strip() for p in parts if str(p).strip()]
    if required and not parts:
        raise SourceError("missing recipient")
    out = []
    for part in parts:
        if any(ch in part for ch in "\r\n\0"):
            raise SourceError("bad address")
        name, addr = email.utils.parseaddr(part)
        if not ADDRESS.fullmatch(addr or ""):
            raise SourceError("bad address")
        # Jméno zůstane čitelné i s diakritikou (na kartě ho uživatel kontroluje); kódování hlavičky udělá EmailMessage.
        name = re.sub(r'["\\]', "", name).strip()
        if not name:
            out.append(addr)
        else:
            out.append(('"' + name + '"' if re.search(r"[(),.:;<>@\[\]]", name) else name) + " <" + addr + ">")
    if len(out) > MAX_RECIPIENTS:
        raise SourceError("too many recipients (max " + str(MAX_RECIPIENTS) + ")")
    return out


def new_mail_check(values, ask):
    """Společná kontrola nového mailu (okno, návrh ze session, odeslání): režim send, zdroj gmail / gmail:<účet> / imap:<účet>
    zapnutý v komunikace.txt, platné adresy, předmět a text. Vrací vyčištěná pole; chyba = SourceError."""
    if values["mode"] != "send":
        raise SourceError("sending is off (komunikace.txt: mode = send)")
    source = str(ask.get("source") or "").strip().lower()
    if not is_mail(source) or not valid_source(source):
        raise SourceError("new mail only from gmail:<account> or imap:<account>")
    if source not in values["sources"]:
        raise SourceError(source + " is not in sources (komunikace.txt)")
    subject = " ".join(str(ask.get("subject") or "").split())
    text = str(ask.get("text") or "").strip()
    if not subject:
        raise SourceError("missing subject")
    if not text:
        raise SourceError("empty text")
    if len(subject) > 300 or len(text) > MAX_MAIL_TEXT:
        raise SourceError("subject or text too long")
    mail = {"source": source, "to": addresses(ask.get("to"), True), "cc": addresses(ask.get("cc"), False),
            "subject": subject, "text": text}
    # Nepovinné (17. 12. 2026): from = odesílací adresa (alias schránky, ověří se při odeslání proti Gmailu),
    # reply_to = ID zprávy, do jejíhož vlákna mail odejde jako odpověď (hlavičky vlákna se berou z Gmailu).
    sender = str(ask.get("from") or "").strip()
    if sender:
        if not ADDRESS.fullmatch(sender):
            raise SourceError("bad from address")
        mail["from"] = sender.lower()
    reply_to = str(ask.get("reply_to") or "").strip()
    if reply_to:
        if not MESSAGE_ID.fullmatch(reply_to):
            raise SourceError("bad reply_to message id")
        mail["reply_to"] = reply_to
    return mail


def proposal_extras(root, mail):
    """from/reply_to návrhu ze session, když je Abyssa do žádosti nepředala (Asks.cs posílá jen source, to, cc, subject,
    text): najde se karta mail-<klíč>.json, kterou zapsal konektor sám, se shodným obsahem. Díky tomu odpověď do vlákna
    a alias fungují i se starší Abyssou a pole nejde podstrčit zvenku – soubor píše jen konektor."""
    keys = ("source", "to", "cc", "subject", "text")
    for path in root.glob("mail-*.json"):
        try:
            proposal = json.loads(path.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            continue
        if isinstance(proposal, dict) and all(proposal.get(k) == mail.get(k) for k in keys):
            return {k: proposal[k] for k in ("from", "reply_to") if proposal.get(k)}
    return {}


def new_mail(root, ident):
    """Žádost Abyssy new-mail-<id>.json {"source", "to", "cc", "subject", "text", "confirmed": true} → new-mail-<id>.out.json.
    Abyssa ji zapíše až po kliknutí „Odeslat“ na kartě, kde uživatel viděl schránku, adresáty, předmět i celý text.
    Odejde jen v režimu send, jen s confirmed, jen ze zapnuté a přihlášené schránky. Bez opakování: chyba se jen ohlásí.
    Do záznamu jde akce, zdroj a počet znaků – nikdy adresy, předmět ani text."""
    try:
        ask = request(root, ident, "new-mail")
        values = settings(root)
        if values["mode"] != "send":
            return answer(root, ident, "new-mail", "error", "sending is off (komunikace.txt: mode = send)")
        if ask.get("confirmed") is not True:
            return answer(root, ident, "new-mail", "error", "not confirmed")
        mail = new_mail_check(values, ask)
        if "from" not in mail and "reply_to" not in mail:
            mail.update(proposal_extras(root, mail))
        reply = reply_context(values, mail["source"], mail["reply_to"]) if mail.get("reply_to") else None
        box = open_source(mail["source"], values)
        box.send_new(mail["to"], mail["cc"], mail["subject"], mail["text"], sender=mail.get("from", ""), reply=reply)
        log_warning(root, box)
        log(root, "reply-mail" if reply else "new-mail", mail["source"], "", len(mail["text"]))
        answer(root, ident, "new-mail", "ok")
    except (SourceError, KeyError, OSError, ValueError, TypeError) as err:
        log(root, "new-mail-error", "", "", "")
        answer(root, ident, "new-mail", "error", " ".join(str(err).split())[:300])


# ---- pošta pro session: hledání, čtení, odpověď do vlákna (mcp__gothelper__mail_search / _read, 17. 12. 2026) ----
# Proč vlastní kód, a ne hotový Gmail MCP: oficiální Gmail MCP od Googlu (preview 2026) umí jen jeden účet a nemá
# odesílání; komunitní servery s víc účty (workspace-mcp, mcp-google-workspace) by chtěly vlastní přihlášení každé
# schránky a jejich „send“ by obešel kartu s potvrzením. Tady stačí stávající přihlášení Komunikace
# (secrets/gmail-<účet>.json, gmail.readonly + gmail.send) a odeslání dál jen přes kartu (mcp__gothelper__mail_new).

MAX_SEARCH = 25
MAX_BODY = 12000        # znaků z jedné zprávy (dlouhé newslettery by zahltily kontext session)
MAX_THREAD = 40000      # znaků z celého vlákna
MESSAGE_ID = re.compile(r"[0-9a-fA-F]{6,32}")


def mailbox(values, account):
    """Která schránka: "gmail:firma", "imap:web", "firma", e-mail přihlášeného účtu nebo jeho odesílací adresa (alias z Gmailu
    „Odeslat jako“, např. firemní adresa na doméně vedená pod gmailovým účtem). Vrací (zdroj, adresa odesílatele nebo "")."""
    if values["mode"] == "off":
        raise SourceError("Komunikace is off (komunikace.txt: mode = read or send)")
    boxes = [s for s in values["sources"] if is_mail(s)]
    if not boxes:
        raise SourceError("no mailbox (gmail, imap) in sources (komunikace.txt)")
    wanted = str(account or "").strip().lower()
    if not wanted:
        if len(boxes) == 1:
            return boxes[0], ""
        raise SourceError("several mailboxes, choose account: " + ", ".join(boxes))
    if "@" not in wanted:
        found = [s for s in boxes if wanted in (s, s.partition(":")[2])]
        if len(found) == 1:
            return found[0], ""
        raise SourceError(("several mailboxes are called " if found else "unknown mailbox ") + wanted + "; enabled: " + ", ".join(boxes))
    for source in boxes:
        if (secret(SOURCES[source.partition(":")[0]].secret_name(source.partition(":")[2])) or {}).get("email", "").lower() == wanted:
            return source, ""
    for source in boxes:
        try:
            if wanted in open_source(source, values).aliases():
                return source, wanted
        except SourceError:
            continue
    raise SourceError("no logged-in mailbox sends as " + wanted + "; enabled: " + ", ".join(boxes))


def headers(message):
    return {h["name"].lower(): h["value"] for h in (message.get("payload") or {}).get("headers") or []}


def body(payload):
    """Text zprávy: text/plain, jinak text/html bez značek. Přílohy jen jménem (stáhnout je session nemůže)."""
    plain, html_parts, files = [], [], []

    def walk(part):
        mime = part.get("mimeType", "")
        if part.get("filename"):
            files.append(part["filename"])
        elif mime == "text/plain" and (part.get("body") or {}).get("data"):
            plain.append(base64.urlsafe_b64decode(part["body"]["data"] + "==").decode("utf-8", "replace"))
        elif mime == "text/html" and (part.get("body") or {}).get("data"):
            html_parts.append(base64.urlsafe_b64decode(part["body"]["data"] + "==").decode("utf-8", "replace"))
        for sub in part.get("parts") or []:
            walk(sub)
    walk(payload or {})
    return readable(plain, html_parts), files


def readable(plain, html_parts):
    """Čitelný text zprávy z jejích částí (společné pro Gmail a IMAP)."""
    text = "\n".join(plain)
    if not text.strip() and html_parts:
        text = re.sub(r"(?is)<(script|style).*?</\1>", "", "\n".join(html_parts))
        text = re.sub(r"(?i)<br\s*/?>|</p>|</div>|</tr>", "\n", text)
        text = html.unescape(re.sub(r"<[^>]+>", "", text)).replace("\xa0", " ")
    text = re.sub(r"\n{3,}", "\n\n", re.sub(r"[ \t]+\n", "\n", text)).strip()
    if len(text) > MAX_BODY:
        text = text[:MAX_BODY] + "\n[… zkráceno, celé ve schránce]"
    return text


def search(root, values, account, query, limit):
    """Hledání zápisem Gmailu (např. from:novak newer_than:30d), u IMAP přeloženým (imap_query). Vrací řádky s ID zprávy
    pro mcp__gothelper__mail_read. Nic neoznačí jako přečtené. Do záznamu jde počet, ne dotaz."""
    source, _ = mailbox(values, account)
    box = open_source(source, values)
    out = box.search(str(query or ""), max(1, min(MAX_SEARCH, int(limit or 10))))
    log(root, "mail-search", source, "", len(out))
    return source, box.creds.get("email", ""), out


def read(root, values, account, ident):
    """Celé vlákno, ve kterém je zpráva ident (ID z mcp__gothelper__mail_search), od nejstarší zprávy."""
    if not MESSAGE_ID.fullmatch(str(ident or "")):
        raise SourceError("bad message id")
    source, _ = mailbox(values, account)
    box = open_source(source, values)
    link, thread = box.read(ident)
    out, total = [], 0
    with contextlib.closing(thread):        # IMAP stahuje po jedné zprávě; při zkrácení se spojení hned zavře
        for entry in thread:                # od nejnovější, ať se při zkrácení ztratí nejstarší
            total += len(entry["text"])
            if out and total > MAX_THREAD:
                out.append({"id": "", "from": "", "to": "", "cc": "", "subject": "", "date": "", "files": [],
                            "text": "[starší zprávy vlákna vynechány, jsou ve schránce]"})
                break
            out.append(entry)
    log(root, "mail-read", source, "", len(out))
    return source, box.creds.get("email", ""), link, list(reversed(out))


def reply_context(values, source, ident):
    """Odpověď do existujícího vlákna: hlavičky zprávy, na kterou se odpovídá (thread, Message-ID, References,
    předmět, odesílatel). Bere se vždy ze schránky podle ID, ne ze žádosti, takže vlákno nejde podstrčit."""
    if not MESSAGE_ID.fullmatch(str(ident or "")):
        raise SourceError("bad reply_to message id")
    if not is_mail(source) or source not in values["sources"]:
        raise SourceError(source + " is not a mailbox in sources (komunikace.txt)")
    return open_source(source, values).reply_context(ident)


def login(name):
    if not valid_source(name):
        raise SystemExit("unknown source; known: " + ", ".join(SOURCES) + " (gmail:<name>, imap:<name> for more mailboxes)")
    if not sys.stdin.isatty():
        raise SystemExit("run it in a terminal (the token is typed in, never passed as an argument)")
    base, _, account = name.partition(":")
    SOURCES[base].login(account) if account else SOURCES[base].login()


def main(root, args, env=None):
    if args[:1] == ["fetch"]:
        fetch(root)
    elif args[:1] == ["draft"] and len(args) == 2:
        draft(root, args[1], env)
    elif args[:1] == ["send"] and len(args) == 2:
        send(root, args[1])
    elif args[:1] == ["new-mail"] and len(args) == 2:
        new_mail(root, args[1])
    elif args[:1] == ["login"] and len(args) == 2:
        login(args[1])
    else:
        raise SystemExit("connect.py messages fetch | draft <id> | send <id> | new-mail <id> | login <" + "|".join(SOURCES) + ">")
