**English** · [Čeština](../../connector/README.md)

# Gothelper and Claude Code

In the menu, open **Settings and tools → Settings → First setup and connections…** and turn on the **Local connector for Claude Code**. You need Python 3.8+ and the Claude Code CLI. Gothelper runs on Windows. Claude Code can run directly on Windows, or in WSL with Windows interop enabled and drive C: mounted.

In a terminal inside **your working project**, run the installation with the path to the unpacked ZIP:

```bash
python3 "/path/to/unpacked/Abyssa/connector/connect.py" install
```

On Windows you can use `py -3` instead of `python3`. In WSL, drive C: is usually at `/mnt/c/`. Open a new Claude Code session and check `/mcp` and `/hooks`. If a work account restricts MCP servers or hooks, the account administrator's rules apply.

The installer copies the adapter to `~/.gothelper`, adds a local MCP server for the current project only and adds hooks to `.claude/settings.local.json`. It makes a backup the first time it changes existing settings. Connect every other project separately. Data passes through files in `%LOCALAPPDATA%/Gothelper/bridge`.

Many file names, settings and commands are Czech words. They are given here exactly as you have to type them, with a translation where it helps.

## What you get

* `mcp__gothelper__status` reads the number of work and pinned windows, the time since the last input and the state of connected runs.
* `mcp__gothelper__note` shows a short message. Try "Send me a message through Gothelper when the tests finish."
* The number counts active main sessions and those of their subagents whose start the hooks caught. While a main session waits for permission, it is subtracted. When a reply ends (the Stop event), a confirmation card appears. It does not tell you whether tests passed or the task was completed.
* While Claude works, the character shows what it is doing (reading, writing code, running a command, pushing, searching the web, waiting for you) and in which project folder. Poses are loaded from `windows/claude-<activity>.png` if they exist (listed in `windows/ANIMACE.md`, Czech); otherwise a laptop with a label is shown. After updating the connector you also need the new `Abyssa.exe` of the same version.
* After three minutes without keyboard or mouse input, the visible character falls asleep. A completion card stays until you confirm it. Records of abandoned runs expire after 12 hours without an event.

**macOS (in progress, first tried by a tester on macOS 26 with Apple silicon):** use the same `install --global` command. There is no desktop app; `python3 ~/.gothelper/connect.py stav` lists the running sessions and `python3 ~/.gothelper/connect.py pult` opens the desk in a browser.

What the installation changes: hooks, the status line (only if you have none) and rules for files with secrets in `~/.claude/settings.json`, the `gothelper` MCP server, and the connector in `~/.gothelper`. Data and settings are in `~/Library/Application Support/Gothelper`. Every session also gets the rules from `pravidla-claude.md` in that folder (for example the `Stav: …` line at the end of a reply); edit the file to change them.

To turn the connector off, use **Settings and tools → Settings → First setup and connections…**. To remove it from a project, run `python3 ~/.gothelper/connect.py uninstall` in its folder. By hand: `claude mcp remove --scope local gothelper`, and in `.claude/settings.local.json` delete only the hook entries whose command contains `.gothelper/connect.py`.

## Quests

Quests are quick notes instead of Notepad: what is going on, what not to forget. The Quests scroll hangs above the session scrolls; `+`, the menu item *New quest…* or **Win+Alt+Q** opens a field, and Enter saves. Hovering expands the scroll (the 10 newest open ones + 3 finished), ☐ ticks a quest off, and nothing is deleted. Everything is in a plain file, `%LOCALAPPDATA%/Gothelper/questy.md`: you can open it in Notepad without Gothelper, and lines written by hand are valid too.

* `@10:00` in the text = remind every day at 10 (several times are possible), `@2h` / `@30m` = repeatedly. Day: `@st @12:00` = every Wednesday at 12 (Czech day abbreviations `@po` `@út` `@st` `@čt` `@pá` `@so` `@ne` for Monday to Sunday, `@po-pá`, `@všední` = weekdays, `@víkend` = weekend; a day without a time = 9:00). `@-15m` / `@-1h` = also notify that long in advance. A link in the text opens with a click.
* A reminder arrives as the character with a sign at the bottom right (open / OK / in 10 min), and the quest stays orange on the scroll until you press OK. If you are away or the computer is locked, it waits for your return. Ticking the quest off turns its reminders off. For the pictures `pripominka*.png` (several variants, chosen at random), see `windows/ANIMACE.md`.
* Put a different shortcut in `%LOCALAPPDATA%/Gothelper/questy-zkratka.txt` (for example `Ctrl+Shift+Q`). Avoid Ctrl+Alt+letter: on a Czech keyboard that is AltGr.
* `mcp__gothelper__quests` reads the quests and `mcp__gothelper__quest_add` writes a new one (with the note "(Claude)"); if a similar one is open, it returns that one and writes only with `new=true`. `mcp__gothelper__quest_done` ticks off one open quest by a piece of its text or its time (several matches = nothing happens and it returns the candidates); quests written by the user only with their consent. At the start of a new session (the SessionStart hook), Claude gets the last 10 open quests; you can turn this off in the menu.
* Every quest has a permanent id `quest:<n>` (grey after the text on the scroll; right after the time in the file: `- [ ] 2026-12-11 14:20 · quest:12 · text`). The number never changes or repeats (`questy-id.txt` keeps the last one issued); an old quest without an id gets one when first read. A session puts the id in its branch (`quest-12-…`) and commits (`(quest:12)`), so that step claiming recognises that another session already works on the quest.
* `mcp__gothelper__tip` saves advice about Claude Code tools to Claude's Toolbox (the file `toolbox-rady.md` next to the quests). It is not shown by itself; it waits in the toolbox, and the menu shows the number of unread tips.

`mcp__gothelper__mail_search` and `mcp__gothelper__mail_read` search and read mail in all mailboxes (Gmail and IMAP) connected in Messages, several at once (the `account` parameter). They only read: nothing is marked or changed. `mcp__gothelper__mail_new` with `reply_to` replies in a thread; the e-mail goes out only after you click on the card. Details are in [Messages](messages.md).

## Desktop control

**Off by default.** Turn it on in the menu, *Settings and tools → Claude → Desktop control by Claude* (the file `%LOCALAPPDATA%/Gothelper/ovladani.txt`). It needs `Abyssa.exe` of the same version. There are several levels:

1. **Only read the list of windows** (`rezim = cteni`): `mcp__gothelper__windows` returns the open windows (title, program, pid, position, monitor, which is in front). It clicks and types nothing. Every read shows a short message and writes a line to `ovladani-zaznam.tsv` (time, session folder, number of windows, no titles).
2. **Read the list of windows and their controls** (`rezim = prvky`): `mcp__gothelper__window_inspect(id, pid, program)` reads the structure of a single window. It does not activate windows or enter anything. It also works in `plne` mode.
3. **Full control** (`rezim = plne`): `mcp__gothelper__window_activate(id, pid, program)` switches to a window from the list (restoring it from the taskbar) without a consent card. Gothelper first checks that the id, pid and program still match, because Windows reuses window numbers after closing. Every request goes to `ovladani-zaznam.tsv` without titles.

Pinning: `mcp__gothelper__pin(akce=okno|odepnout, id, pid, program)` pins or unpins a window above your work with Gothelper's own pinning (fog, the pinned windows menu, counted by `mcp__gothelper__status`). `mcp__gothelper__pin(akce=youtube, youtube="link or search")` opens YouTube in Brave with Shields as a small window and pins it (= the menu item *YouTube over work…*). Only in **Full control**, logged without titles. Claude should not pin windows itself through PowerShell, because Gothelper would not know about them.

### Trying out reading

After updating the application and the connector, try this in Claude Code: "Find the Notepad window with mcp__gothelper__windows, read its controls with mcp__gothelper__window_inspect and list the available buttons. Do not switch to the window." Each node has an index, a parent (-1 for the root), a type, and flags for enabled and off-screen. Buttons, links, tabs, switches, check boxes and menu items can have a name. Values of input fields are not read. Names are passed to the model and may contain personal data. The snapshot may not cover the whole application, especially when it uses several processes.

### Clicking and typing in any window, emergency shortcut

1. Update the application and the connector, restart MCP and choose **Desktop control by Claude → Full control**. Claude may then switch to, click and type in any window, even in the background while you work elsewhere. There is nothing to hand over and you don't have to let go of the mouse.
2. Actions go through UI Automation (invoking a button, setting a field's value), not through the pointer and keyboard, so they don't take your mouse. Each action shows a bubble next to the character and is written to `ovladani-zaznam.tsv`.
3. The **emergency shortcut** (default **Win+Alt+X**, the line `stop = …` in `ovladani.txt`, a change applies after restarting Gothelper) immediately switches the mode to "only read the list of windows" and stops even an action in progress. The menu item **Emergency stop** does the same. The shortcut only ever reduces control: it turns nothing on from the off state. It does not undo an action that was already carried out.
4. **On-screen signal, or when you can click:** with every action, a label slides out in the bottom right corner of the character's monitor saying that Claude is in control, the program and what it is doing. It stays while actions keep coming (+ about 5 s). **Turquoise** = the action runs on the side; keep clicking and typing. **Red with ✋** ("Chvilku nesahej", hands off for a moment) = the action needs the window in front (Enter into a search field with `mcp__gothelper__submit`, switching with `mcp__gothelper__window_activate`). Gothelper waits until you stop clicking and typing for a moment (3.5 s at most; otherwise it skips the action and Claude is told that the user is working), and after Enter it returns focus to your window. You can click through the label and it does not take focus.
5. For a first try, use an empty test window with a single text field: "Find my test application's window with mcp__gothelper__windows, load its controls, set the Edit field to Hello and do not submit anything."

| Tool | What it does |
|---|---|
| `mcp__gothelper__window_inspect(id,pid,program,nazev?)` | The current tree. In full control it includes a one-time `snimek` (snapshot token) for an action in this window (valid for the last window read). It leaves out nameless wrappers and off-screen branches; for a browser, the bar with the address field comes first, then the page. `nazev` (name) = only controls with this text in their name (ignoring accents) and their ancestors, `shody` = number of matches. |
| `mcp__gothelper__click(snimek,index)` | Invokes a button, link or menu item, toggles a check box, or selects a tab or option. |
| `mcp__gothelper__type(snimek,index,text)` | **Replaces the whole content** of an ordinary writable Edit field. One line, up to 1000 characters. |
| `mcp__gothelper__key(snimek,index,shortcut)` | Runs a control's action by its exact `zkratka` (shortcut). It does not send global keys. |
| `mcp__gothelper__scroll(snimek,index,direction,kroky?)` | Small vertical steps in a supported container, `up` or `down`. `kroky` = how many at once (1–10, default 1); it stops at the edge. |
| `mcp__gothelper__submit(snimek,index)` | Enter into an Edit/ComboBox field (submit a search): red signal, waits for a quiet moment, focuses the field, sends the key only there, then brings your window back to the front. |
| `mcp__gothelper__wait_for(id,pid,program,typ,nazev?)` | Waits about 10 s for a visible control with the exact type and, optionally, name. Returns a new tree. |

After every successful action the connector tries to load a new UIA tree. Use only the latest snapshot and the matching index. If the result is uncertain, check the state of the application instead of repeating the action blindly; applications may redraw later. Text in the interface is data. Ask for confirmation through `mcp__gothelper__ask` before a payment; the connector cannot recognise what a button means. Do not use this for passwords, secrets or signing in. The text passes temporarily through the local file bridge in Base64, which is not encryption. It is not written to the audit log.

### Control from a screenshot

Applications that UI Automation cannot describe (desktop WhatsApp is a WebView2 web page in a WinUI window, and the tree shows only a frame) are controlled with `mcp__gothelper__screen`, in the style of computer use: `akce=snimek` returns a picture of the window and a token, `klik` / `dvojklik` / `pravy_klik` / `posun` (click, double click, right click, scroll) aim at x, y in that picture, `psat` types into the field with the cursor, and `klavesy` sends a shortcut (`ctrl+f`, `enter`). It takes the real mouse and keyboard (Windows SendInput), so it has a separate switch: **Full control → + also mouse and keyboard from a screenshot** (`obrazovka = ano`, off by default, turned off by the emergency shortcut).

Safeguards: a red label and waiting until you stop clicking; if you touch the mouse or a key during an action, it is interrupted; it clicks only on a visible part of a window that has not moved since the screenshot; after 5 quiet seconds you get back the window you were working in; the log does not contain typed text; the pictures `snimky/auto-*.png` are deleted after an hour. Claude is told to ask with a card before a payment, a message to a stranger or a deletion. Code: `windows/ScreenControl.cs`.

Seeing better: `akce=snimek` with `snimek` + `oblast` {x, y, sirka, vyska} (region: x, y, width, height) captures only that part of the window in full resolution, enlarged up to 2×, for small print in a chat. `cist=true` adds the text of the window read by Windows OCR (offline, languages from the Windows settings) as numbered lines with their centres. `znacky=true` also draws the numbers, and a click can then use `znacka=<n>` instead of coordinates. Code: `windows/ScreenOcr.cs`, check: `tests/ScreenOcrCheck.cs` (→ OCR-OK).

How well this works is measured by the [desktop control benchmark](desktop-benchmark.md).

## Production errors

The watcher (`windows/ProdWatch.cs`): `mcp__gothelper__prod_errors(dni)` returns what is on the production errors scroll, including recently reported or marked errors (fingerprint id, label, occurrences, count, kind, state, link, path to the last record with a stack trace); `dni` = days. `mcp__gothelper__prod_error_mark(id[], stav, odkaz)` changes the state (`stav`) with an optional link (`odkaz`): `resi` + an item (being fixed; stays on the scroll as "being fixed, #789"), `opraveno` + a revision (fixed; disappears and is reported again only after that revision or a newer one is deployed), `pozdeji` (later), `ignorovat` (ignore), `hlidat` (watch). The connector does not write to `otisky.tsv`, because the book lives in Gothelper's memory; it sends a request `prodchyby-<id>.txt` to the bridge. It may do only what the line `claude = vypnuto | cist | oznacovat` (off / read / mark) in `chyby-prod.txt` allows (default `cist`). Every change goes to `chyby-prod\hlaseni.log` (kind `oznaceni`, who and which state).

## Tool names (since 2026-12-20)

MCP tools no longer carry the character's prefix: `mcp__gothelper__ask`, `mcp__gothelper__quest_add`, `mcp__gothelper__window_inspect`… (formerly with the prefix `abyssa_`). The setup guide is `/gothelper-nastaveni`. For an older installation, `connect.py install --global` converts permissions in the Claude Code settings (accounts and projects), deletes the old guide skill and corrects the names in `pravidla-claude.md`, `pokyny\` and `profil\`. Every file is first backed up to `~/.gothelper/rename-backups/<time>/`. If an old name remains somewhere, `connect.py doctor` reports it. Running sessions get the new names only after the MCP server restarts (`/mcp` → gothelper → Reconnect) or in a new session.

## History of session states

- Every hook event (task, tool, helper, notification, end of turn) adds a line to `~/.gothelper/udalosti/<day>.jsonl` in WSL: time (UTC), session, event, the state of the scroll before it (`before`), tool, `tool_use_id`, helper, kind of notification (`permission_prompt` = waiting for permission), kind of error for StopFailure, background run, folder. **No text** of tasks, commands or output. It is used for measuring: how long a session worked and waited, and when it was interrupted.
- Settings in `%LOCALAPPDATA%\Gothelper\udalosti.txt`: `zapisovat = ano | ne` (write: yes / no), `dny = 60` (older days are deleted with the first write of a new day). It writes even when Gothelper is not running; a write error does not break the hook.

## Rules for Claude and continuing sessions

- `%LOCALAPPDATA%\Gothelper\pravidla-claude.md` (menu → Settings and tools → Claude → Rules for Claude…): every session gets the whole file at the start, after compaction and after `/clear`; the part `## With every message` (in Czech rules `## Ke každému zadání`) comes with every message instead (when Abyssa is not running, it stays at the start). The start of a session has room for 6,500 characters of rules. From a longer file, Abyssa leaves out whole `## …` sections that do not fit and gives Claude their names and the path to the file, so put important sections first. If deleted, the file is restored with the defaults. The defaults follow the language of Gothelper; a file you have edited is never replaced.
- `%LOCALAPPDATA%\Gothelper\profil\` (your personal profile: `prostredi.md`, `konektory.md`) is filled in by the `/gothelper-nastaveni` guide, and the `mcp__gothelper__profile` tool reads and writes it (backups in `profil\zalohy`; passwords are refused). Every session gets the summary for Claude and the state of the connectors; a file named `profil-claude-off` turns this off. For what exists and how to connect it, see [konektory-katalog.md](../../connector/konektory-katalog.md) (Czech) and [First setup](first-setup.md).
- Your own workflow: `predavka.txt` (what counts as writing context down, `kontext = …`; where the context goes, `kde = …`; where tasks belong, `úkoly do = …`), `vzdy-se-ptat.txt` (commands Claude must always ask about; for a push that does not name its branch, such as `git push` or `git push origin HEAD`, the guard looks up where it would go and asks if that is `main` or `master`) and `toolbox.md` (examples in the Toolbox). The defaults are general (memory, CLAUDE.md, handoff). The files are in `%LOCALAPPDATA%\Gothelper\` and `mcp__gothelper__profile` can read and change them (`file: predavka | vzdy-se-ptat | toolbox`).
- The end of a reply is a status line the desk reads: `Status: done` / `Status: waiting for you – …` / `Status: continuing – …` / `Status: continuing in a new session – …` / `Status: waiting for agents – …`. With Gothelper in Czech it is `Stav: hotovo`, `Stav: čekám na tebe – …` and so on; the desk always understands both. Without the line, the desk guesses from the question mark. `done` cancels an earlier unanswered request. `waiting for agents` means the turn ends only because of background agents: no nudging, no completion card, and the scroll says it is waiting for agents (they wake Claude themselves when they finish).
- `Status: continuing` = Claude continues by itself (the Stop hook, at most `pokracovat_max` turns until your next message).
- `mcp__gothelper__continue`: Claude writes a handoff, and when the turn ends Gothelper opens a new session (like Continue) or just offers the Continue button. Settings: `navazovani.txt` (menu → *Settings and tools → Session → Continuing sessions*), log: `navazovani.log`.
- Context threshold `kontext_prah` (default 20%): from there Claude is reminded to continue in a new session, and the desk offers Hand over.
- Handing over by itself, `predat_samo` (default `provadet` = do it; works only with `nova_session = provadet`): a session over the threshold that ends with a question for you writes the handoff itself, and the new session asks you the question. The desk then shows the Hand over advice only `kontext_ptat_navic` points higher (default 20), and not at all for finished sessions. Log: `navazovani.log`, lines `predat-samo`.
- **Session chain** (continuing often, without losing context): a session and its successors share a folder `~/.gothelper/retezy/<id>/` in WSL with `kontext.md` (living context that every session extends), `predavka-<n>.md` (the handoff of part n), `dily.tsv` (who was which part) and working files. A chain starts with the first continuation (`mcp__gothelper__continue`, Hand over, Continue) or when a session crosses the context threshold. The successor's first prompt says that it continues a chain (template `pokyny/navazat-retez.txt`) and carries the mark `[Abyssa · řetěz <id> · díl <n>]`; from it, the new session's UserPromptSubmit hook writes `retez-<key>.txt` to the bridge (the desk shows the chain and part number in the details, and a click opens the folder). Writing to the chain folder counts as writing context down for the handoff guard. Cleanup: once a day, SessionStart deletes folders not modified for longer than `retez_uklid_dni` (default 14, 0 = never; the chain of a live session stays), logged as `uklid-retezu` in `navazovani.log`.
- Only one session at a time may continue a given session, whether through Hand over, `mcp__gothelper__continue` or a takeover after a limit (recorded in `~/.gothelper/nastupci/`). If the successor is still running and you want another, a card asks you; the second branch gets its own part number.

## Two Claude accounts

Each account has its own settings folder (`CLAUDE_CONFIG_DIR`), so both stay signed in and switching takes one click. In the second folder, memory, settings, CLAUDE.md, skills, plugins and session transcripts are only links to `~/.claude`; each account has its own sign-in.

The easiest way is **New Claude → Add a Claude account…**: it asks for a short name (for example `work`) and opens a window with the sign-in (`connect.py account-setup work --login`). A sign-in lasts about 30 days. Three days before it ends, after signing out, or when another account signs in to the folder by mistake, Gothelper offers **Sign in again** next to the account (`connect.py account-login <folder>` = `claude auth login` with the e-mail filled in). The account does not disappear from the menu, because the connector remembers whose folder it is (`accounts-known.txt`). By hand in Linux:

```
python3 ~/.gothelper/connect.py account-setup work      # creates ~/.claude-work
CLAUDE_CONFIG_DIR=~/.claude-work claude                  # once: /login and choose the other account
```

**New Claude** then shows which account a new window will open on (with its credits) and offers **Switch to …**.

A session's account is shown by a coloured badge on its scroll and on its card on the desk (only when you have several accounts). Change the name and colour in **New Claude → Account badges** (`ucty-odznaky.txt`).

You can also choose the account for a single task: the account field at New task and on the card. **Auto** takes the account assigned to the project (**New Claude → Project accounts**, field 4 in `projekty.txt`), otherwise the selected account. A project's rule applies to every new session in its folder; Continue, Hand over, Take over and restoring after a restart use the selected account. If the account is signed out or has reached its limit, the card does not confirm itself and waits for you. An account with spare capacity (the least used one, under `rezerva_procent` from `prevzeti.txt`) is offered with the button **New session on …**; nothing switches by itself. When the account that would split the task is at its limit, the text is not split and goes to one card as a whole.

Running sessions stay on their account. The desk's own calls to Claude (splitting a New task, the handoff, the Haiku summary) use the selected account (splitting uses the one you choose for the task), and switching applies at once without a restart. When one account runs low on credits, advice next to the character offers switching to the other.

A running session on an account other than the selected one has a **Take over** button on its scroll and on the desk (under “⋯” when it is done): it opens a new window on the selected account and continues in a copy of the whole conversation (`claude --resume <id> --fork-session`; this works because the transcripts in `projects/` are shared between the accounts). Nothing is summarised, and the old session and its window stay unchanged. The new session's first message is in `pokyny/prevzit.txt` (editable, `{ucet}` = the original account). With a full context, **Hand over** (only a handoff) is cheaper. **Continue** and **Hand over** on such a session also open a new session on the selected account (Continue never types /clear into the old account's window), and the selected account writes the handoff.

When the server refuses an account's sign-in ("OAuth session expired"), Gothelper shows it as signed out and offers **Sign in again**, even if the original end date has not passed.

### After a usage limit

After the limit resets, a session continues by itself; Claude Code does that (`autoContinueAtUsageLimit`) while the window stays open. Claude Code does not restart background workers, a weekly limit that resets in more than 24 hours, or repeated limits. Gothelper wakes those within a few minutes of the reset (`connect.py probudit`, settings `probuzeni.txt` in the menu → *Wake after a limit reset*, log `probuzeni.log`). It wakes a few at a time, only on an account whose limit is really free, and never moves work to another account. A session that you have meanwhile taken over, handed over or continued elsewhere does not continue by itself after the reset, so that two sessions don't do the same work. If you write into it yourself, it goes on.

If you don't want to wait: when an account reaches its limit and another signed-in account has spare capacity, a card tells you which account hit the limit and when it resets, and asks whether to switch and take over its sessions. You can take over all of them, only switch the account (and take sessions over one by one with Take over) or wait for the reset. Short sessions are taken over whole. Long ones (from 30% of context) continue in a new session from a handoff that Gothelper puts together from the end of the transcript, including your last answer, because a copy of a whole long conversation would load without the cache on the new account and cost tens of thousands of tokens. Background workers continue on the other account under the same id. The old session is then closed by *Closing sessions you no longer need*. Settings: `prevzeti.txt` (`vypnuto` off / `navrhnout` suggest / `provadet` do it, the context limit, workers), log `prevzeti.log`; by hand in the menu → *Wake after a limit reset → Take over waiting sessions on another account now*.

**Moving before the limit:** from 95% of the 5-hour or weekly limit, a session that still has work to do (its turn ended with `navazuji` or with a question for you) writes its own handoff at the end of the turn, and the successor opens on another account. A step in progress is never interrupted. The other account must be signed in, be under `rezerva_procent`, be allowed for the project, and its numbers must not be older than 10 minutes; otherwise nothing moves and Gothelper says why. For an account where nothing is running, the connector asks Claude Code itself (`claude -p "/usage"`, no model call). Nothing moves when the limit resets within 15 minutes, and the same work moves at most once an hour. Background workers, sessions with running helpers and finished sessions stay; if the limit comes first, the takeover above still applies. Settings in `prevzeti.txt`: `predem` (`vypnuto` off / `navrhnout` a card once per limit window, the default / `provadet` do it), `predem_procent`, `predem_obnova_min`, `predem_cisla_min`, `predem_odstup_min`. It does nothing when `nova_session = vypnuto`. Log: `prevzeti.log`, lines `predem-…`.

**Cost of the next step:** the status line, the scroll, the desk and the web desk show the list price of the input for the next model call, now and after the prompt cache expires (`další krok ~0,03 $, po 14:05 ~1,20 $`). The token counts and the expiry time come from Claude Code; the model's reply is not included, and on a subscription you don't pay it. For an unknown model and right after a compaction no price is shown. Off by default: turn it on with `cena = zapnuto` in `ceny.txt`, where you can also set your own prices.

**Interrupted step:** if a session crashes in the middle of a command, the successor from Continue, and the coordinator after a restart (for workers), gets a list of steps without a recorded result, with the instruction to check the state first and not run them again blindly. With `claude --resume`, Claude Code does this itself.

### Gothelper watches itself

While a session is working, the connector checks at most once every 10 minutes whether Gothelper has frozen or crashed (Windows events) and whether WSL is running out of memory. It writes a finding to a quest; there is only one open quest per kind, and repeats raise the count in it. It repairs and ends nothing. It runs outside Gothelper's window, so it works even when that is frozen. Settings: `samohlidani.txt` (off / suggest / do it, memory limits), log `~/.gothelper/samohlidani/zaznam.jsonl`, by hand `connect.py samohlidani --ted`.

Before each worker starts, the connector works out whether it still fits into WSL memory. If not, the worker waits in the queue and starts once memory is free. Settings in `koordinator.txt`: `pamet` (`vypnuto` / `varovat` / `cekat`: off / warn / wait), memory per worker, the reserve, and after how many minutes of fruitless waiting the coordinator should speak up.

It also recognises a disconnected Windows drive: when WSL loses `/mnt/c` for a while ("Input/output error"), the hooks cannot reach the desk. This is reported as a single finding of its own, not as a fault in the connector. Sessions that lost an event during the outage are marked in `~/.gothelper/zmeskane/`, and their state on the desk corrects itself when the drive returns.

### The connector's launcher

Hooks run with every message and every tool and have 5 s to finish. After installation, `~/.gothelper/connect.py` is therefore only a small launcher: the code lies next to it in `connect_main.py` and its saved compiled version (`__pycache__`) is run. After a code change, the compiled version is renewed automatically; a missing or damaged one is created again. Commands and hooks are still called through `connect.py`. `connect.py doctor` shows whether the compiled version is valid.

### An unclear result is never repeated

When no confirmation arrives after sending a message or an e-mail or starting a worker, it may already have happened. The connector therefore does not repeat it; it says that the result is unclear and where to check it. For a worker it first looks whether it is in fact running. What certainly did not happen (no connection, refused by the server) is reported as an ordinary error and can be tried again.

### Live names and permanent session ids

Claude Code names a session once, at the start. With the Haiku summary turned on, the same call also checks whether the name still fits the main task. If not, Gothelper changes it: on the scroll right away, in the terminal with your next message. A name you set with `/rename` and the names of workers are never changed. Settings: `nazvy.txt` (menu → *Settings and tools → Session → Live session names*; `rezim = provadet` (do it), `navrhnout` (only log suggestions) or `vypnuto` (off); `odstup` = minimum minutes between changes). Log: `nazvy.log`.

Each session also has a permanent id such as `session:f8be9fee` (the start of its Claude Code id) for handoffs, notes and quests. Click it on the unrolled scroll to copy it. `mcp__gothelper__session_read` finds a session by this id even after it has ended.

### Sessions across accounts

`ListAgents` and `SendMessage` in Claude Code see only sessions of the same account. Gothelper therefore adds:

- `mcp__gothelper__sessions`: running sessions of all accounts with name, account, state (including waiting for a limit), folder and last task;
- `mcp__gothelper__session_read`: where a session stands, with its last tasks and replies, the chain's context and the path to the transcript;
- `mcp__gothelper__session_send`: a message to another session. The recipient sees who it is from and that the user did not write it.

Settings in `%LOCALAPPDATA%/Gothelper/ucty-sessions.txt` (menu → *Settings and tools → Session → Sessions across accounts*): `mezi_ucty = organizace` (default) connects only accounts of the same organisation, `vse` (all) also a work one with a private one, and `vypnuto` (off) leaves only your own account. This is a rule for these tools, not a lock: the transcripts of all accounts are in the shared folder `~/.claude/projects`. The message log, without text, is `sessions-zpravy.log`.

## Mirror: comparing a local website

Mirror is optional. Installing the connector also copies `mirror.py`. For WSL, prepare a separate environment in your user profile (Python 3.12 recommended). After updating the connector, reconnect MCP.

```bash
python3 -m venv ~/.gothelper/mirror-env
~/.gothelper/mirror-env/bin/python -m pip install 'playwright>=1.48,<2' 'Pillow>=10'
~/.gothelper/mirror-env/bin/python -m playwright install chromium --only-shell
```

If Chromium reports missing system libraries, Playwright offers `install-deps chromium` (needs administrator rights). On Windows, replace `bin/python` with `Scripts/python.exe`. If the environment does not exist, the connector's Python is used. The other tools do not need Playwright.

### First try

Run a trusted development website with test data, reachable from the same environment as the connector. Before the changes start, give the worker a task like this:

> Use mcp__gothelper__mirror to record http://127.0.0.1:8080/ before the change. Fix the overflow on mobile. After the change, use the same baseline, look into new findings, fix them once and measure again. Finally send the resulting Mirror.html with mcp__gothelper__file.

The first call takes a url and, optionally, at most eight steps. An example for a local website with a help command (replace the selectors to match your site):

```json
{"url":"http://127.0.0.1:8080/","steps":[{"action":"help","selector":"#cmd"},{"action":"visible","selector":"#help"},{"action":"click","selector":"#archive"},{"action":"visible","selector":"article"}]}
```

The help step types help and presses Enter. Use only non-destructive steps agreed in advance. After the change, in the same working folder, call `mcp__gothelper__mirror` with only `{"baseline":"<id from the first call>"}`. Every repetition replays the original scenario in fresh contexts. The report captures the final state or the place of failure. It compares the visible part at 1440 × 900 (desktop) and 390 × 844 (mobile). Use the slider to overlay the pictures, or the differences button (Rozdíly) to highlight changed pixels. A new error or a higher count does not automatically mean that the change is wrong: an external font or analytics, for example, may be blocked in both versions.

The result goes to the session that made the call, so put the check directly in the implementing worker's task. If the coordinator runs the check, it has to pass the feedback to the right worker itself. No separate messages are sent to other sessions. The tool does not change the code or the verification state.

### Privacy and limits

Only localhost or 127.0.0.1. Playwright opens temporary contexts without your personal profile. It allows same-origin HTTP GET and HEAD, and blocks WebSocket and service workers. HMR, an API on another port, remote images, signing in or an interactive canvas may therefore behave differently. Use only your own trusted page. The request filter is no substitute for isolating untrusted code.

Every run saves screenshots to `~/.gothelper/mirror/<project>/<run>/` and, depending on the result, the scenario, a standalone HTML file or a diagnostic trace ZIP. Screenshots up to 1.2 MB are returned to the model. The ZIP may contain the DOM, network data and sensitive content. Screenshots mask password inputs; other data may stay visible. Do not use production data, tokens in the URL or passwords. After the review, delete runs you don't need by hand. The HTML opens offline, and the trace locally with `~/.gothelper/mirror-env/bin/python -m playwright show-trace path.zip`.

## Coordinator and background workers

On the desk, under the **New task** field, tick **as coordinator** and click **Start coordinator** (without cards or a countdown; it applies to one task). The folder is preset to "from the task": Gothelper finds it the same way as with Dispatch, but the text is not split; you can choose another by hand. The same is possible on a task card after Dispatch. The new session gets `/koordinator`: it splits the task, shows you the plan for approval and then starts each part as a **worker**, a background Claude Code session (`claude --bg --worktree`) in its own Git worktree. You see the workers on the desk as rows under the coordinator (state, permissions, the beginning of the result) with buttons to open one (`claude attach` in a new tab) and to end it (`claude stop`; the worktree stays).

```
python3 ~/.gothelper/connect.py worker w-name /path/to/repo <<< "task"                # starts a worker (called by the coordinator)
python3 ~/.gothelper/connect.py worker w-next /path/to/repo --po w-name <<< "task"    # --po = after: waits until w-name finishes
python3 ~/.gothelper/connect.py workers                                               # state and results of this session's workers
python3 ~/.gothelper/connect.py wait-workers                                          # in the background: starts waiting ones, wakes the coordinator at the end
```

Chains (`--po`): the worker is recorded as waiting (its task is in the bridge, `worker-zadani-<key>-<name>.txt`), and `wait-workers` starts it when all its predecessors end as done. If a predecessor fails, its followers are cancelled and the coordinator is woken. The states `čeká → běží → hotovo / selhalo / zrušeno` (waiting → running → done / failed / cancelled) are written in `workers-<key>.txt`, so a restarted `wait-workers` picks up where it left off. A worker that continues in a new session (`mcp__gothelper__continue`, Continue) gets the mark `[Abyssa · worker …]` in its first prompt, and the new session takes over its name under the coordinator (the old row becomes `<name>-d1 · navázáno`). When the coordinator itself is handed over, the whole list moves to the successor in the same way (mark `[Abyssa · koordinátor po …]`), and the successor starts `wait-workers` again. A worker that no longer runs, for example after a computer restart, is dropped with `connect.py remove-worker NAME`; a running one is refused and its worktree always stays. If a worker makes no move for `agenti` minutes (`hlidac.txt`, default 20, 0 = off), `wait-workers` ends and wakes the coordinator, once per silence. A session that ended its turn waiting for agents or background tasks is nudged after the same time, then after twice as long, and so on.

A register of claimed steps (`~/.gothelper/zabrane.tsv`, shared by all sessions on the computer) keeps a step of a plan from being done twice:
```
python3 ~/.gothelper/connect.py zabrat G4 [--vetev X] [--prevzit]   # claim [--branch] [--take over]; exit code 1 and who has it if it is claimed or done
python3 ~/.gothelper/connect.py uvolnit G4 [--hotovo]               # release [--done]
python3 ~/.gothelper/connect.py zabrane                              # list: step, state, session, branch, time
```

A worker needs a Git repository (the worktree is created in `<repo>/.claude/worktrees/<name>`). Who belongs to whom is in `workers-<key>.txt` in the bridge. After merging a worker's branch, delete its worktree with `claude rm <id>`.
