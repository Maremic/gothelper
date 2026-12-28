**English** · [Čeština](../komunikace.md)

# The Messages window

New messages from Slack (direct messages, groups, channels), Gmail and any IMAP mailbox in one place. Each message has three actions:
**Open** (Otevřít) goes straight to the channel or thread. **Suggest** (Navrhnout) has Claude draft a reply and sends nothing.
**Send…** (Odeslat…) asks twice: it first shows what will go where, and sends only after "Yes, send" (Ano, odeslat).

Some labels in this window are still in Czech, so this guide gives them in brackets.

Open it from the desk (the "✉ Komunikace" button with the number of new messages) or from the menu, *Messages – new messages (Slack, Gmail)…*. In the control room the button can hang in the middle under the terminal (default), in the right column under the route, or in the left one above the scrolls: right-click the button → Place in the control room, or set the line `komunikace = pult | vpravo | vlevo` in `velin.txt` by hand.

## New e-mail (Gmail and IMAP mailboxes)

Besides replies you can write a **new e-mail** (a new thread, any recipient) from any mailbox that is turned on and signed in (`gmail:<name>`, `imap:<name>`). The mode must be `mode = send`. No new sign-in is needed; the existing `gmail.send` permission is enough.

- **From the window:** the **New e-mail…** (Nový mail…) button opens a form: mailbox, To, Cc (optional), Subject, text. Separate addresses with commas, for example `Jane New <jane@example.com>, peter@example.com`. **Send…** shows the whole e-mail. It is sent only after "Yes, send".
- **Drafted by Claude:** a session can only *propose* an e-mail with the `mail_new` tool; it cannot send it. Gothelper shows a card with the mailbox, recipients, subject and full text. The options are **Send** (Odeslat) and **Reject** (Zamítnout). With **Write my own…** you tell Claude in your own words what to change, and nothing is sent. After "Send", Gothelper sends the e-mail, not the session, and Claude learns whether it went out. The card is valid for 30 minutes, then it disappears and nothing is sent.

## Mail for sessions: search, read, reply

A Claude session works with all enabled mailboxes (Gmail and IMAP) at once, for example a personal and a work one. The claude.ai connector can handle only one account. This uses the existing sign-in of the Messages window; no new sign-in or permissions are needed.

- `mail_search` searches with the same syntax as Gmail (`from:`, `subject:`, `newer_than:7d`, `in:sent`…) and returns message IDs. The `account` parameter selects a mailbox: `gmail:work`, `work`, the account's e-mail address or its sending address (an alias from Gmail's "Send mail as").
- `mail_read` reads a whole thread (text, attachments by name only, a link to Gmail). It marks nothing as read.
- `mail_new` with `reply_to` (a message ID) replies in an existing thread. The subject becomes "Re: …" and the thread headers come from Gmail. If `source` is an alias, the e-mail goes out from that address (verified in Gmail before sending). The card also shows From and what is being replied to. It is still sent only after you click Send.

This needs `mode = read` (search, read) or `send` (also reply). The log records only the action (`mail-search`, `mail-read`, `reply-mail`), the mailbox and a count, never the query, addresses or text. No drafts are created in Gmail: that would need the `gmail.compose` permission and a new sign-in for the mailboxes. The card serves as the draft; you can reject it or send it back for changes.

Safeguards: an address that does not look like an e-mail address stops the whole request. At most 20 recipients. Sending is not retried after an error. The log records only the action (`new-mail`), the mailbox and the number of characters, never addresses, the subject or the text.

## How it works

| Part | Where | What it does |
|---|---|---|
| Sources | `connector/messages.py` (`SlackSource`, `GmailSource`, `ImapSource`) | download messages directly through the service's API or IMAP, without AI |
| Download | every `interval` minutes Gothelper runs `connect.py messages fetch` | writes the result to `messages.json` in the bridge folder |
| Window | `windows/Messages.cs` | reads `messages.json` and draws the cards |
| Suggestion | `connect.py messages draft <id>` | sends the thread to Claude without tools (model `draft.model`) |
| Sending | `connect.py messages send <id>` | only in `send` mode, only with confirmation, and only for a message that is in the list |
| New e-mail | `connect.py messages new-mail <id>` | mailboxes only, only in `send` mode, only with confirmation; Gothelper runs it after your click |

Where a reply goes is always taken from the downloaded message, never from the window's request, so another channel cannot be slipped in.

Why direct API access and not the claude.ai connectors: those work only inside a Claude session and belong to one account. Regular downloads through a session would cost tokens and be slow, and sending would depend on the model following instructions exactly. Direct API access uses no tokens, is fast and sends exactly the given text. Claude is used only to suggest a reply.

## Settings: `komunikace.txt` in `%LOCALAPPDATA%\Gothelper\`

The file is created when you first open the window. The default is **off**. Open it from the window with the "Settings" (Nastavení) button.

- `mode = off | read | send`: off / read only / read and reply (you confirm each one on a card)
- `sources = slack, gmail, imap:<name>`: enabled sources
- `interval = 3`: minutes between downloads
- `limit = 60`: how many messages the window keeps
- `slack.scope = dm | all`: only direct and group messages, or also channels you are a member of
- `slack.channels = 40`: how many channels are read in one round (Slack limits); the rest come in the next round
- `gmail.query = is:unread in:inbox`: what counts as new in Gmail (ordinary Gmail search)
- several Gmail mailboxes: in `sources`, write `gmail:<name>` for each instead of `gmail` (for example `sources = slack, gmail:personal, gmail:work`) and sign in to each separately. Give a mailbox its own search with `gmail.<name>.query`, for example `gmail.work.query = label:work is:unread`; without it, `gmail.query` applies. A reply always goes out from the mailbox the message came to.
- `imap.query` and `imap.<name>.query`: the same for IMAP mailboxes (default `is:unread in:inbox`), with the same syntax as Gmail
- `draft.model = haiku`: the model for suggested replies

The action log is `komunikace-log.tsv` (time, action, source, channel ID, count). It contains no message text or names. Hidden messages are in `komunikace-skryto.txt`.

## Signing in (once, in a WSL terminal)

You enter tokens in the terminal, where they are not displayed, and they are saved to `~/.gothelper/secrets/<source>.json` with 600 permissions. Never type them into a chat with Claude or into your profile.

### Slack

1. At https://api.slack.com/apps choose **Create New App → From scratch** and pick your workspace.
2. Open **OAuth & Permissions → User Token Scopes** and add: `channels:history groups:history im:history mpim:history channels:read groups:read im:read mpim:read users:read chat:write`.
3. Choose **Install to Workspace**. If the workspace requires app approval, an administrator approves it.
4. Run `python3 ~/.gothelper/connect.py messages login slack` and paste the **User OAuth Token** (`xoxp-…`).

Messages are sent under your name, just as if you had written them in the app.

### Gmail

1. Create a project in Google Cloud Console and enable the **Gmail API**.
2. On the **OAuth consent screen**, choose *Internal* (Google Workspace), or *External* and add yourself as a test user.
3. In **Credentials → Create credentials → OAuth client ID**, choose **Desktop app**.
4. Run `python3 ~/.gothelper/connect.py messages login gmail` and enter the Client ID and Client secret. Open the printed address and allow access. It asks only for reading (`gmail.readonly`) and sending (`gmail.send`), not for deleting or editing.
5. Another mailbox: `python3 ~/.gothelper/connect.py messages login gmail:<name>` (the same Client ID and secret; choose the other account in the browser). With *External*, add every mailbox as a test user.
6. An *External* app in *Testing* gives a sign-in that lasts only 7 days. To avoid signing in every week, switch **OAuth consent screen → Publishing status** to *In production*. Google does not verify an app for your own use; it only shows a "Google hasn't verified this app" warning when you sign in → *Advanced* → *Go to …*.

### Another mailbox (IMAP): your own domain, web hosting…

Works with any mail that has IMAP and SMTP and signs in with a name and password.

1. Run `python3 ~/.gothelper/connect.py messages login imap:<name>` (choose the name, for example `imap:web`; lower-case letters without accents).
2. Enter the address and password. The servers are offered as `mail.<domain>`; press Enter to accept or type others. SMTP uses port 465; otherwise enter 587. The password is not displayed as you type.
3. The sign-in is tested right away (reading and sending; nothing is sent). If it fails, nothing is saved and you see the reason.
4. Add the source to `komunikace.txt`: `sources = gmail, imap:web`.

Good to know:

- Gothelper changes nothing in the mailbox and marks nothing as read. The only write is a copy of a sent e-mail in Sent.
- Search uses Gmail's syntax (`from:`, `to:`, `subject:`, `is:unread`, `in:sent`, `newer_than:7d`, `after:2026/12/01`, `has:attachment`, `-` = except). `OR` and brackets do not work with IMAP, and Gothelper says so. Trash, spam and drafts are searched only with `in:`.
- A reply from the window goes to the address shown on the card. If the e-mail has Reply-To filled in (contact forms), it is that one.
- **Open** goes to Roundcube webmail if the sign-in finds it on the same server. Otherwise there is no link.
- You can send only from the mailbox's own address, not from aliases.
- If an e-mail is sent but the copy in Sent is not saved, the log shows `sent-copy-error`. Do not send the e-mail again.
- To revoke access, delete `~/.gothelper/secrets/imap-<name>.json` and the source in `komunikace.txt`. The password is readable in that file (600 permissions, only for you), so use a password for the mailbox that you use nowhere else.

## Known limitations

- Slack: replies inside threads appear only if they were also sent to the channel. Slack's public API has no overview of unread threads. Direct and group messages arrive in full.
- Slack: a message disappears once you read it in Slack or hide it here. Replying from the window hides it automatically.
- Gmail and IMAP: a reply from the window goes only to the sender of the last downloaded message (no "reply all").

## Adding a channel (Teams…)

In `messages.py`, add a class with the methods `fetch(state)`, `thread(reply)`, `send(reply, text)` and `login()` that returns messages through `item(...)`, and register it in `SOURCES`. The window shows it automatically.
