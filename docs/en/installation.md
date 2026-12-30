**English** · [Čeština](../instalace.md)

# Installation and use

A desktop helper for working with **Claude Code** on Windows. It watches what all your sessions are doing and lets you steer them from one place, without switching between terminals. The product is called Gothelper; Abyssa is its default character, and some file names still carry her name.

- **The desk**: an overview of running sessions (working / waiting for you / done), replies to any session without switching windows, and a *New task* field that suggests where the task belongs (a new session, a running session, a subagent, a note).
- **Question and permission cards**: when Claude needs a decision or your consent, a card appears next to the character. You don't have to watch the terminal.
- **Coordinator** (`/koordinator`, `/rozhod`): splits a larger task among background workers, each in its own Git worktree.
- **Quests**: quick notes and reminders (Win+Alt+Q). Claude sees them at the start of a session.
- A loop guard, a daily overview, window layouts, two Claude accounts, character skins and other small things in the menu.

> Status: early alpha, changing quickly. Some features rely on unofficial parts of Claude Code (see [What Gothelper relies on](#what-gothelper-relies-on)), so an update of Claude Code can break something.

## What you need
- Windows 10 or 11 (.NET Framework 4.8 is already part of Windows)
- [Claude Code](https://docs.claude.com/en/docs/claude-code) on Windows or in WSL
- Python 3.8+, in the same place where Claude Code runs

## Installation
1. Download the latest `Gothelper-vX.Y.zip` from this repository's **Releases** page (the public build with free skins; the official build with Abyssa is sold separately [on itch.io](https://mortician.itch.io/gothelper)) and unpack it, for example into `C:\Programs\Abyssa`.
2. Verify the source and the checksum as described in [Start here](../../START-HERE.md). Run `windows\Abyssa.exe`. The build is not code-signed. If a warning appears on a managed computer, ask your administrator.
3. The **welcome questions** open: the language, what you want to be called (Claude sees this name in messages sent from the desk), the character, the colour, and a short introduction with a *Connect Claude Code* button and a list of everything you can connect or turn on (GitHub, calendar, e-mail, browser, Slack, desktop control, the desk on your phone, voice, more accounts, coordinator). Nothing turns on by itself. Every step can be skipped. If you changed the character or the colour, the app restarts once at the end. Open them again in the menu → *Settings and tools → Settings → Welcome questions…*
4. In the *First setup and connections* window (the *Connect Claude Code* button opens it; later: right-click the icon in the notification area → *Settings and tools → Settings → First setup and connections…*), turn on the **Local connector for Claude Code**.
5. In a terminal inside **your project**, run the command below. Adjust the path to where you unpacked the ZIP:
   ```bash
   # WSL
   python3 /mnt/c/Programs/Abyssa/connector/connect.py install
   # Windows
   py -3 C:\Programs\Abyssa\connector\connect.py install
   ```
   For a first try, add `--bez-skills` ("without skills"). Otherwise even a local installation adds shared commands and backs up any differing original SKILL.md files to `~/.gothelper/skill-backups`. The connector itself, in `~/.gothelper`, is shared. With `--global` the connector is attached to all projects at once; without it, only to the current project.
6. Open a new Claude Code session. `/mcp` must list `gothelper` and `/hooks` must show entries with `.gothelper/connect.py`.
7. Check: `python3 ~/.gothelper/connect.py doctor` should end with "Všechno sedí" ("Everything fits"; its output is in Czech for now).

Details about the connector, quests and two accounts are in [the connector guide](connector.md).

### Language
Pick it in the first step of the welcome questions (Windows decides which one is preselected). Change it later in the menu → *Settings and tools → Settings → Jazyk / Language*. A translation is a plain text file, `windows/lang/<code>.txt` (each line is "Czech text<TAB>translation"; described in `windows/Lang.cs`). For a new language, copy `en.txt`, change the first line (`# Deutsch`) and the translations. Anything missing stays in Czech.

### Update
Gothelper finds and offers a new version by itself, see [Updating](updates.md). By hand: download the new ZIP, quit Gothelper from its menu, unpack it over its folder and run `connect.py install` again. The connector and `Abyssa.exe` must be the same version. Settings and quests stay in `%LOCALAPPDATA%\Gothelper`.

### Uninstall
1. In the project folder, run `python3 ~/.gothelper/connect.py uninstall` (add `--global` if you installed with `--global`). It removes only Gothelper's hooks, status line and MCP entry, and leaves your other settings alone.
2. Quit Gothelper and delete its folder. Backups of the original commands are in `~/.gothelper/skill-backups`.
3. Delete the shared files in `~/.gothelper` and `%LOCALAPPDATA%\Gothelper` only after backing them up and checking that no other project uses them. They also contain your quests and the database, if you use one.

## What Gothelper reads, writes and sends
- In WSL you can turn on [SQLite storage](../sqlite-koordinator.md) (Czech). It also stores the tasks of waiting workers and their results, and can pass saved project notes into Claude's context. Leave it off for a first try.
- Desktop control is optional. Full control also allows actions in background windows. See [Start here](../../START-HERE.md).
- **Claude Code hooks** (an official interface) report what the sessions are doing. The connector writes their state to `%LOCALAPPDATA%\Gothelper\bridge`.
- **New task on the desk** (splitting text into tasks) and the optional **reply summaries** (turned on by a file named `pult-haiku`) call `claude` with a small model. This uses your credits.
- The **[morning overview](../ranni-prehled.md)** (Czech) is off until you turn it on. It reads session scrolls, quests, local Git and the list of your GitHub pull requests. Once a week it downloads the public news sources from its settings and sends them to Claude together with open quests that contain one of the words from the settings. This uses your credits.
- **Updates**: once a day it asks GitHub whether there is a new version. The request contains nothing about you. Turn it off in the menu, see [Updating](updates.md).
- **Team on the network** is off until you turn it on. It then sends colleagues on the local network numbers only (session count, % of limits), nothing from your code or tasks.
- **Handoff guard**: after a commit, push or pull request without any written context (memory, handoff), Claude gets one reminder to write it down. To turn it off, put the line `režim = vypnuto` in `%LOCALAPPDATA%\Gothelper\predavka.txt` (or `ukázat` to only show 📝 on the desk).
- A screenshot for Claude (`screenshot`) is taken only with your consent on a card.
- Gothelper does not read your Claude credentials. It reads the access key for the mailbox between sessions (see below) only from your home folder and uses it only on your computer.

## What Gothelper relies on
Official: hooks, the MCP server, skills and command-line switches of Claude Code.
**Unofficial** (Anthropic does not document these parts and may change them at any time):
- the list of running sessions `~/.claude*/sessions/<pid>.json` (the desk, live sessions),
- the mailbox between sessions (`messagingSocketPath` + `peerToken`): replying from the desk without switching windows,
- conversation transcripts `~/.claude*/projects/*/*.jsonl` (live terminal on the desk, daily overview),
- `claude agents --json --all` (the coordinator's workers).

The connector checks this by itself after every Claude Code update: the first new session starts a check in the background, and if something does not fit, it writes a quest. A file named `%LOCALAPPDATA%\Gothelper\doctor-off` turns this off. Run it by hand at any time with `python3 ~/.gothelper/connect.py doctor`. Last verified with Claude Code 2.1.337 (2026-12-07).

**Claims check:** `python3 ~/.gothelper/connect.py tvrzeni` goes through the transcripts of the last 7 days (or `tvrzeni 30`, `tvrzeni <session ID>`) and lists places where Claude wrote "tests passed" or "I changed X" and the transcript contradicts it or shows no trace of it. It only reads and uses no tokens. It prefers missing something to accusing wrongly, so an empty list is not proof that the tests ran.

**Memory check:** the doctor also watches Claude Code's memory: notes not linked from `MEMORY.md` (or from a `MEMORY-*.md` file it links to), dead links in the index and dates that have passed. For a detailed list, run `python3 ~/.gothelper/connect.py pamet [PROJECT]`. It only reads, repairs nothing and uses no tokens. Dates are estimated from the text, so some may be missed.

## Development
- `windows/` is the C# (WPF) source. Build it by double-clicking `windows\Spustit.cmd`, which uses the compiler built into Windows. Add every new `.cs` file to `Spustit.cmd`.
- `connector/connect.py` is the connector for Claude Code: MCP server and hooks, using only the Python standard library.
- `skins/<skin>/` holds the character's poses. The slots are described in `windows/ANIMACE.md` (Czech), the origin and licences of the images in [ASSETS.md](../../ASSETS.md).
- `tests/` includes a smoke test of the overlay. It runs in GitHub Actions on a clean Windows; on a machine with running sessions it can fail because of the live state.
- Release: `git tag v0.1 && git push origin v0.1` starts the `release.yml` workflow, which builds the exe and prepares a draft release with the ZIP. Signing publishes it: `python3 tools/podepsat_vydani.py podepsat v0.1 <key>`.
