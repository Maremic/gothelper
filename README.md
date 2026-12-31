**English** · [Čeština](README.cs.md)

<div align="center">

<img src="docs/img/banner.png" alt="Gothelper – Abyssa, the witch of the deep, resting by an underwater window" width="100%">

# Gothelper

**Your desktop is haunted. Make it productive.**

A coordinator for parallel Claude Code sessions on Windows, wearing the face of a gothic desktop companion. Abyssa, its default character, comes with the official build.

![Windows](https://img.shields.io/badge/Platform-Windows-33483c)
![Status](https://img.shields.io/badge/Status-Early%20Alpha-795d36)

</div>

## What it is

Gothelper puts an animated familiar on your Windows desktop and gives you one place to watch and steer your Claude Code sessions. **Gothelper** is the product; **Abyssa** is its default character (skin) in the official build. Other characters with their own names, and a character-free technical mode, are available as skins (see [Free vs. official build](#free-vs-official-build)). Some file names still carry the default character's name (`Abyssa.exe`); the MCP tools live under the `gothelper` server (`mcp__gothelper__ask`, `mcp__gothelper__quest_add`, …). The desktop companion itself does not need an AI model; the optional Claude Code connector turns it into a developer workspace.

<img src="https://raw.githubusercontent.com/Maremic/gothelper/main/docs/img/control-room.png" alt="The control room with sample data: session scrolls and who is waiting on the left, the terminal in the middle, a new task and background helpers on the right" width="100%">

The control room: the desk across the whole monitor, with sample data. On the left the scrolls of all sessions and who is waiting for you, in the middle the terminal of the selected one, on the right a new task and the background helpers.

## Coordinating sessions

Starting five Claude Code sessions is easy. The trouble comes after: two of them fix the same bug, one waits an hour for a yes, another runs out of context, and a restart takes them all down. Gothelper looks after what happens *between* sessions.

- **Sessions know about each other.** A session that creates a branch, commits or opens a pull request with a task number claims that task, and another session that picks it up is told who has it. Claude also gets a warning before editing a file that a live session is changing in another worktree. Claims are advisory and expire.
- **Workers with dependencies.** `/koordinator` splits a task, shows you the plan and, after your yes, starts each part as a background session in its own Git worktree. A part can wait for another to finish, for its commit to be checked, or for several verified commits to be merged into a fresh worktree. On a merge conflict the next worker does not start.
- **"Done" is a claim, not proof.** Workers can hand in a result with the commit, the test command and its outcome. The coordinator checks it before dependent work continues. A targeted test run counts as "partly passed"; only the full suite counts as verified, and skipped tests are listed.
- **Work outlives the context window.** A session writes a handoff and a fresh one carries on. The whole chain shares a folder with its goal, decisions and remaining steps. If you let it, a session that is running out of context while waiting for you hands over by itself, and the new one asks you the same question.
- **Work outlives a restart.** After a crash or reboot, Gothelper offers to reopen the sessions that were running. When you continue an interrupted session in a new one, it gets a list of steps with no recorded result, so it checks them first instead of running them again.
- **You decide, once.** Questions and permission requests from every session arrive as cards in one place. Each answer ends with a status line, so the desk knows who is done, who carries on and who needs you.
- **Limits in view.** Weekly pace against your plan limit, an optional saving mode, and a suggested model for each worker.

It is a set of hooks, a local MCP server and plain files next to your existing Claude Code; there is no hosted service of ours in between. Coordination details: [docs/en/connector.md](docs/en/connector.md).

## What it does

This describes v0.6.2-alpha. The `main` branch may already be ahead of the latest [release](https://github.com/Maremic/gothelper/releases).

- **The desk (control panel):** every running session with its state (working, waiting for you, done), replies without switching windows, permission requests and questions answered from one panel, a built-in terminal ([docs/en/built-in-terminal.md](docs/en/built-in-terminal.md)). A strip at the top shows the one thing that needs you most, and working sessions glow. One colour means one state everywhere: yellow waits for you, green is done, orange is trouble. The desk opens when Gothelper starts (you can turn that off).
- **Coordination:** everything [above](#coordinating-sessions), plus messages between sessions, several Claude accounts and continuing a session on another of your accounts. An hourglass shows that a handover is under way and how long it has taken; agents and workers that stand still for 20 minutes report themselves.
- **Review:** a queue of finished results and a read-only view of what a session changed in the repository since it started. Experimental: a second, read-only Claude session can check finished work and must quote the code for each finding (uses your plan limit).
- **Claims check:** `connect.py tvrzeni` compares what a session said ("tests passed", "I edited X") with what actually ran. Fixed rules, no AI, no tokens.
- **Morning overview:** what is waiting, what is stuck, due dates and unmerged branches. The scheduled run is off by default. Once a week it can also show corrections you keep repeating to different sessions, and a short pick from forums and repositories; both are off by default and use tokens.
- **Tidying up:** suggests closing sessions that have nothing left to do; optionally it closes them itself, and a question left unanswered stays on the desk.
- **Self-check:** notices when Abyssa freezes or crashes, or when WSL runs low on memory, and writes it down as a quest. `connect.py doctor` also looks for lost notes and dead links in Claude's memory.
- **Updates:** tells you when a newer version is out and what it brings. After you confirm, it downloads the release, checks its signature and swaps the application and the connector when your sessions are quiet (or right away, if you say so). If the new version does not start, the old one comes back; you can also go back yourself. Works from v0.6.0-alpha on, older copies need one manual download ([docs/en/updates.md](docs/en/updates.md)).
- **First start:** a short questionnaire: language, your name, a character, its colour with a live preview, and where to find help. Every step can be skipped and you can open it again from the menu.
- **Setup guide:** finds Claude Code in Windows, WSL and Docker, gives you the installation command and confirms that the connection works.
- **Messages:** new Slack messages and mail from Gmail or any IMAP mailbox in one window; Claude can draft a reply, nothing is sent until you confirm it ([docs/en/messages.md](docs/en/messages.md)).
- **Desk on your phone:** an optional web panel over your own Tailscale network, off by default ([docs/en/web-panel.md](docs/en/web-panel.md)).
- **Command guard:** review and revoke "Always allow" permission rules, choose commands that must always ask, detect stalled sessions and repeated failures. With [gitleaks](https://github.com/gitleaks/gitleaks) installed, a commit or push by Claude that contains a secret stops and asks you.
- **Mirror:** optional before-and-after check of a local web page: Claude records it, makes the change and replays the same steps to compare (needs Playwright; [docs/en/connector.md](docs/en/connector.md)).
- **Watchtower:** group errors from Laravel logs, local or over SSH, without spending AI credits.
- **Desktop helpers:** quests and reminders in a plain Markdown file, window and region captures with your approval, window layouts, desktop tidying with undo, focus sessions.
- **Desktop control for Claude:** optional and off by default; reading windows, clicking, typing and handling Open and Save dialogs, with an emergency stop shortcut. A small repeatable benchmark measures accuracy, time and cost ([docs/en/desktop-benchmark.md](docs/en/desktop-benchmark.md)).
- **Academy:** short lessons about the change you are working on, on request; saving them needs the optional SQLite storage (Czech for now).
- **Skins and wallpapers:** an animated character with matching wallpapers for one or two monitors; Abyssa comes with the [official build](#free-vs-official-build).

## What it looks like

<img src="https://raw.githubusercontent.com/Maremic/gothelper/main/docs/img/panel.png" alt="The desk with sample sessions: one wants permission, one asks a question, one is done, and three background helpers" width="560">

The desk as a narrow window, with sample data: who is waiting for you, what they ask, and the answer field right there. The [picture at the top](#what-it-is) shows it across the whole monitor. *Help* in the menu, or “?” in the desk's title bar, explains what the scrolls and labels mean.

## Companions

The picture below is a project wallpaper; the application itself is in the [screenshot above](#what-it-looks-like).

| Hřbetník — Skeleton (free) |
|:---:|
| ![Hřbetník](wallpapers/kostlivec/single.jpg) |

The official build adds **Abyssa** (the default character) with her own wallpapers. You can switch between Abyssa and Hřbetník at any time.

## Free vs. official build

The source code is free (Apache-2.0) and anyone can build a fully working Gothelper from it. The artwork is split:

| | Free build (from source, or the public ZIP) | Official build (paid, [on itch.io](https://mortician.itch.io/gothelper)) |
|---|---|---|
| Code and every feature | ✔ | ✔ |
| Skins | Hřbetník (skeleton), technical mode without a character | the free skins + Abyssa |
| Wallpapers | skeleton | skeleton and Abyssa |
| App icon | neutral lantern | Abyssa |
| Artwork licence | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | free part CC BY 4.0, premium part [Gothelper Premium Art License](LICENSE-ART.md) |

Without the premium artwork the app starts with the first available skin (the skeleton) and does not offer Abyssa in the menu. Texts that mention Abyssa stay: she exists in the official build. The official build is sold [on itch.io](https://mortician.itch.io/gothelper) and buying it supports development. The free build has every feature; the premium artwork is not in this repository and must not be redistributed.

For maintainers: the premium artwork lives outside the repository in a folder named by `GOTHELPER_PREMIUM_DIR` (same paths as in the repository). `python3 tools/premium_art.py install` copies it into a working copy (Git ignores it), `python3 tools/package_abyssa.py <version> --premium` builds the official ZIP, plain `python3 tools/package_abyssa.py <version>` the public one.

## Requirements

- Windows 10 or 11. .NET Framework 4 ships with Windows; no SDK is needed.
- For the Claude Code integration: the [Claude Code](https://docs.claude.com/en/docs/claude-code) CLI, in WSL or native Windows, and Python 3.8+ where Claude Code runs.
- WSL is the primary setup; some features (the built-in terminal uses tmux) rely on it.

## Installation

1. Get the application: download a ZIP from [Releases](https://github.com/Maremic/gothelper/releases) and unpack it into `C:\Programs`, or build from source by cloning the repository on Windows (`git clone https://github.com/Maremic/gothelper.git`) and running `windows\Spustit.cmd` (it compiles `windows\Abyssa.exe` and starts it). Builds are not code-signed.
2. Enter your name; the setup guide then opens (also in the tray menu: *Settings and tools → Settings → First setup and connections…*). Turn on the local connector for Claude Code there.

   <img src="https://raw.githubusercontent.com/Maremic/gothelper/main/docs/img/first-setup.png" alt="The setup guide with the installation command and a test message" width="420">
3. In a terminal inside **your project**, paste the command from the guide. It looks like this:

   ```bash
   # WSL
   python3 /mnt/c/Programs/Abyssa/connector/connect.py install --bez-skills
   # Windows
   py -3 C:\Programs\Abyssa\connector\connect.py install --bez-skills
   ```

   `--bez-skills` leaves your shared Claude skills untouched; omit it to add the coordinator and setup skills.
4. Start a new Claude Code session and paste the test message from the guide. `/mcp` should list `gothelper` and `/hooks` should show entries with `connect.py`.
5. Check the setup with `python3 ~/.gothelper/connect.py doctor`. To disconnect a project, run `python3 ~/.gothelper/connect.py uninstall` in its folder.

More detail, including privacy notes, unofficial parts of Claude Code the project relies on, and uninstalling: [START-HERE.md](START-HERE.md), [docs/en/installation.md](docs/en/installation.md) and [docs/en/connector.md](docs/en/connector.md). With skills installed, `/gothelper-nastaveni` in Claude Code runs a guided setup ([docs/en/first-setup.md](docs/en/first-setup.md)).

## On the horizon

Ideas under consideration (not finished features): visual verification after desktop actions, a map of what you have learned, reusable workflows and shareable skin packages.

## Project status

**Early alpha / developer preview.** Features are evolving and some are experimental. Part of the integration depends on unofficial behaviour of Claude Code, so an update of Claude Code can break it. The application is in English or Czech, following Windows. The user guides are in English too; the design notes, Academy and most of the instructions Claude receives are still in Czech. Known limitations: [START-HERE.md](START-HERE.md#known-limitations-of-the-alpha).

## Repository layout

- `windows/` — the WPF application (C#, one file per feature) and its default artwork.
- `connector/` — the Claude Code connector: MCP server, hooks and coordinator skills.
- `skins/`, `wallpapers/` — free characters and wallpapers (premium ones are not in the repository).
- `tests/` — standalone checks for the modules and the connector.
- `docs/en/` — user guides in English; `docs/` — Czech originals and design notes (mostly Czech).

## Contributing and security

Source and issues: [github.com/Maremic/gothelper](https://github.com/Maremic/gothelper). See [CONTRIBUTING.md](CONTRIBUTING.md). To report a vulnerability, follow [SECURITY.md](SECURITY.md).

## Licence

Source code: [Apache License 2.0](LICENSE). The project's own artwork in this repository (free skins, decorations, icon, wallpapers) is licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/); credit "Gothelper contributors (Maremic)" with a link to https://github.com/Maremic/gothelper. Abyssa and the premium skins are shipped only in the official build under the [Gothelper Premium Art License](LICENSE-ART.md); the README banner (`docs/img/banner.png`) shows Abyssa and falls under the same licence, not CC BY 4.0. "Gothelper" and "Abyssa" are used as names of the project and its character; see [LICENSE-ART.md](LICENSE-ART.md). Third-party works and their licences are listed in [NOTICE](NOTICE); the origin of the images is described in [ASSETS.md](ASSETS.md) and [windows/ART-CREDITS.txt](windows/ART-CREDITS.txt).

## Support

If Gothelper saves you time, you can support it at [buymeacoffee.com/abyssa](https://buymeacoffee.com/abyssa).
