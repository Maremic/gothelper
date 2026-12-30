**English** · [Čeština](../webovy-pult.md)

# The desk on your phone (web panel)

The desk as a web page: who is waiting for you, all sessions, quests and, in the `ovladat` (control) mode, replies too. **The page itself is in Czech for now**; this guide gives the Czech labels in brackets.
Plan and reasons: [plan-webovy-pult.md](../plan-webovy-pult.md) (Czech). Code: `windows/WebPult.cs` (server, state), `windows/WebPultAkce.cs` (actions), the page `windows/webovy-pult/`, the test `tests/WebPultCheck.cs`.

## How it works
- Gothelper listens only on `127.0.0.1:47390`, so nobody can reach it from outside.
- **Tailscale Serve** publishes it only to your private Tailscale network: `tailscale serve --bg 127.0.0.1:47390` → `https://<computer>.<tailnet>.ts.net/`. Turn it off with `tailscale serve --https=443 off`.
- Tailscale adds a verified login to every request (the `Tailscale-User-Login` header); the panel lets in only logins from the list. There is no password or token.

## Settings: `%LOCALAPPDATA%\Gothelper\webovy-pult.txt`
Created automatically; changes apply at once, without a restart.
- `rezim=vypnuto` (off) | `cist` (only look) | `ovladat` (also reply)
- `port=47390`
- `loginy=name@example.com`: who is allowed in (a refused page shows which login to add)
- `chyby=cist` (default, read) | `vypnuto` (off) | `oznacovat` (mark): production errors on the web; `oznacovat` works only with `rezim=ovladat`
- `spojeni`, `pocitace`, `nazev`, `barva`, `prava`: several computers in one desk (read only), see [vice-pocitacu.md](../vice-pocitacu.md) (Czech)

## What you can do from the phone (rezim=ovladat)
- **Answer a card** from Claude (options, "Write my own…").
- **Allow a tool once**: the first tap on Allow (Povolit) asks whether you really want to allow it once; a second tap within 5 s allows it. The command is shown above the buttons. Writing your own text means don't allow, and tell Claude what to do instead.
- **Write to a session**, also from the expanded list of all sessions. It works like the desk without a window; a working session picks the message up after it finishes its turn.
- **Interrupt** a working session (with confirmation).
- **Quests** as on the PC scroll: add, tick off ✓, **open** a link (https only). A quest with a due reminder is at the top (⏰, the section expands by itself) with Done (Vyřízeno) and In 10 min (Za 10 min), like the reminder card on the PC. The last 15 **finished** quests (Hotové) can be restored (Vrátit).
- **📷 Photo** (Fotka) next to the message, new task and answer fields: the phone shrinks it (JPEG, 1600 px at most), it is saved on the PC in the screenshots folder (`mobil-*.jpg`, deleted after 7 days) and its path is inserted into the field, so Claude can open the picture. JPEG/PNG up to 6 MB only.
- **⚙ Desk settings**: a plain-language summary by Haiku (the same `pult-haiku` file as the checkbox on the PC).
- **Labels** as on the desk: project seal, Claude account, 📝 for unwritten context (in an expanded session also the folder and a button telling it to write its context down). **Show changes**: what the session changed in the repository (like the Changes window on the PC, at most 300 diff lines per file).
- **Snooze** (Odložit) and **Later** (Na později) on rows waiting for you, as on the desk (Later writes a quest).
- **Scroll actions** in an expanded session, the same list as the scroll on the desktop: End (with confirmation), tidy the scroll away, New task (`/clear`), Take over, Continue, Hand over. Actions that are not possible right now are not shown. Note: for a session in a Windows Terminal window, End, New task and Continue in the same window type into the window on the PC. With the screen locked this fails and a message says so; sessions in the control room's built-in terminal work even then.
- Tap a session to expand its task, a summary of the last reply and its context.
- **New task**: like the New task field on the desk. Claude splits the text, and the recommended option confirms itself after 8 s (a new session). The task card has the same options as on the PC (new session, send a subagent, only write it down, discard, hand over to a session…), and you can edit the task and the answers to follow-up questions; Stop (Zastavit) stops the countdown. The card also has **priority**, **folder** (running and recently used ones, or type another path), **account** (a signed-out one cannot be selected; you are warned when an account has reached its limit, and an account with spare capacity offers **New session on …**) and **as coordinator**. Under the New task field: **as coordinator** (with a folder, or "from the task"), **account** and a switch for the task guide (it applies to the PC too, being the same setting).
- **Background helpers** (the coordinator's workers): each coordinator's helpers with their state (working / done / stalled for N min / wants permission…), model and the beginning of the result. The section expands by itself when a helper asks something or stalls. A coordinator shows its progress, such as "2/4 finished" (helpers still waiting in a chain count too); a working helper shows how long ago its last step was, from 2 minutes up. **Terminal** and **Changes** work as for a session; **Stop** (Zastavit) takes two taps (`claude stop`; the worktree with the work stays).
- **When Claude wants to see something**: **capture a window** (the one you last worked in on the PC) or the **whole screen** (the monitor with the mouse; the desk hides for a moment). The picture is taken on the PC and passed to Claude. Selecting a region is possible only on the PC.
- **Type into the terminal** (a session in the control room's built-in terminal or in a Windows Terminal window; the latter takes the keyboard on the PC for a moment and does not work with the screen locked): the keys Esc ↑ ↓ Tab ⌫ ⏎ (also for options in terminal dialogs) and a field whose text is pasted and sent with Enter, like typing on the PC, including `!command`.
- **Terminal** on a card and in an expanded session, refreshed every 2 s and collapsible; it works in the `cist` mode too. It shows the closest thing to live: a session in the built-in terminal (tmux) = the screen including colours; a session in a Windows Terminal window with its tab in front = the text of the window; otherwise an extract from the transcript (the last 40 messages).
- **✉ Messages** (when turned on in `komunikace.txt`): the same Slack messages and mail as the [Messages window](messages.md) on the PC, with open (a link in the phone's browser), hide and download now. With `mode = send` also **suggest** (Navrhnout: Claude writes a draft and sends nothing; it takes the text in the field as an instruction) and **send** (Odeslat…): the first tap shows where it goes and the exact text, and only "Yes, send" (Ano, odeslat) sends it. A draft started on the PC is visible on the phone. The result appears among the notices. **New e-mail…** (Nový mail…; Gmail and IMAP, `send` mode): mailbox, To, Cc, Subject, text; it shows the whole e-mail and sends only after "Yes, send". **An e-mail proposed by a session** is shown in full on its card and goes out after a second tap.
- **⚠ Production errors** (when the watcher runs, `chyby-prod.txt`): the same errors as on the PC scroll plus those marked in the last 7 days: label, place in the code, how many times, how many in the last 10 minutes, first and last time, state. The section expands by itself when an error is added to the scroll. The error's fingerprint and full record are not sent to the web, because they can contain customer data (analysis is only on the PC). With `chyby=oznacovat` you can also mark an error: watch, later, being fixed (a link), fixed (the fix's revision + confirmation), ignore (confirmation). It is logged in `hlaseni.log` as "web (login)". The numbers in the heading say how many errors are on the scroll now and how many more, already marked or reported, are greyed out below for the last 7 days. The watcher's line under the heading says how many different errors it has known since it started (the log is not deleted, so the number only grows).
- **The character** in the header is a live picture from the PC desktop (every 2 s, only while the page is open); it turns grey when the connection drops.

## The desk on the phone's home screen (PWA)

Open the panel in Chrome on the phone (`https://<computer>.<tailnet>.ts.net/`), menu ⋮ → **Add to Home screen** / **Install app**. It then opens from its icon (a crescent moon) in full screen, without the address bar.
When the PC does not respond (turned off, no network, Gothelper not running), the panel still opens and says at the top that the PC is unavailable and how old the last data is; it retries every 10 s. Only the shell of the page (`sw.js`) is stored on the phone, never the state, terminal or messages. To remove it, long-press the icon → Uninstall.

## What works only on the PC (on purpose)
"Always allow" (it writes permanent rules), `!…` and `/…` commands, selecting a region of the screen (dragged with the mouse), and showing or detaching a session (they open a window on the PC).

## Security and logging
- Actions are accepted only as POST with the header `X-Abyssa-Pult: 1` and JSON; `Sec-Fetch-Site` and `Origin` are checked, so another page in the browser cannot send anything. At most 30 actions per minute.
- `webovy-pult-log.tsv` (next to the settings): when, who, what, which session, result, **without message text**.

## When something does not work
- "Pult se otevírá jen přes Tailscale" (the panel opens only through Tailscale): you are opening `127.0.0.1` directly; use the `…ts.net` address.
- "Login … nemá přístup" (the login has no access): add it to `loginy=`.
- The page says the connection to the PC was interrupted (Spojení s PC přerušeno): the PC is asleep, Gothelper is not running or Serve is off (`tailscale serve status`).
