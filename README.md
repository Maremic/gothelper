**English** · [Čeština](README.cs.md)

<div align="center">

<img src="wallpapers/kostlivec/dual.jpg" alt="Hřbetník the skeleton — free Gothelper wallpaper" width="100%">

# Gothelper

**Your desktop is haunted. Make it productive.**

A gothic desktop companion and command center for Claude Code on Windows. Abyssa, its default character, comes with the official build.

![Windows](https://img.shields.io/badge/Platform-Windows-33483c)
![Status](https://img.shields.io/badge/Status-Early%20Alpha-795d36)

</div>

## What it is

Gothelper puts an animated familiar on your Windows desktop and gives you one place to watch and steer your Claude Code sessions. **Gothelper** is the product; **Abyssa** is its default character (skin) in the official build. Other characters with their own names, and a character-free technical mode, are available as skins (see [Free vs. official build](#free-vs-official-build)). Some file names still carry the default character's name (`Abyssa.exe`); the MCP tools live under the `gothelper` server (`mcp__gothelper__ask`, `mcp__gothelper__quest_add`, …). The desktop companion itself does not need an AI model; the optional Claude Code connector turns it into a developer workspace.

## What it does

- **The desk (control panel):** every running session with its state (working, waiting for you, done), replies without switching windows, permission requests and questions answered from one panel, a built-in terminal ([docs/vestaveny-terminal.md](docs/vestaveny-terminal.md), Czech).
- **Coordinating several sessions:** background workers in separate Git worktrees, continuing work in a new session, a review queue of finished results, several Claude accounts, plan limits and taking a session over on another of your accounts after a limit.
- **Setup guide:** finds Claude Code in Windows, WSL and Docker, gives you the installation command and confirms that the connection works.
- **Messages:** new Slack messages and mail from Gmail or any IMAP mailbox in one window; Claude can draft a reply, nothing is sent until you confirm it ([docs/komunikace.md](docs/komunikace.md), Czech).
- **Desk on your phone:** an optional web panel over your own Tailscale network, off by default ([docs/webovy-pult.md](docs/webovy-pult.md), Czech).
- **Command guard:** review and revoke "Always allow" permission rules, detect stalled sessions and repeated failures.
- **Watchtower:** group errors from Laravel logs, local or over SSH, without spending AI credits.
- **Desktop helpers:** quests and reminders in a plain Markdown file, window and region captures with your approval, window layouts, desktop tidying with undo, focus sessions.
- **Desktop control for Claude:** optional and off by default; reading windows, clicking and typing, with an emergency stop shortcut.
- **Academy:** short lessons about the change you are working on, on request; saving them needs the optional SQLite storage (Czech for now).
- **Skins and wallpapers:** several animated characters and matching wallpapers for one or two monitors.

## What it looks like

<img src="https://raw.githubusercontent.com/Maremic/gothelper/main/docs/img/panel.png" alt="The desk with sample sessions: one wants permission, one asks a question, one is done, and three background helpers" width="560">

The desk with sample data: who is waiting for you, what they ask, and the answer field right there.

## Companions

The picture below is a project wallpaper; the application itself is in the [screenshot above](#what-it-looks-like).

| Hřbetník — Skeleton (free) |
|:---:|
| ![Hřbetník](wallpapers/kostlivec/single.jpg) |

The official build adds **Abyssa** (the default character), **Rubrica** (necromancer), **Palimpsesta** (witch), **Grimoár** (wizard) and **Žaltář** (knight), each with matching wallpapers.

## Free vs. official build

The source code is free (Apache-2.0) and anyone can build a fully working Gothelper from it. The artwork is split:

| | Free build (from source, or the public ZIP) | Official build (paid, a few euros on itch.io) |
|---|---|---|
| Code and every feature | ✔ | ✔ |
| Skins | Hřbetník (skeleton), technical mode without a character | the free skins + Abyssa, Rubrica, Palimpsesta, Grimoár, Žaltář |
| Wallpapers | skeleton | all characters |
| App icon | neutral lantern | Abyssa |
| Artwork licence | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | free part CC BY 4.0, premium part [Gothelper Premium Art License](LICENSE-ART.md) |

Without the premium artwork the app starts with the first available skin (the skeleton) and does not offer Abyssa in the menu. Texts that mention Abyssa stay: she exists in the official build. Buying the official build supports development; the premium artwork is not in this repository and must not be redistributed.

For maintainers: the premium artwork lives outside the repository in a folder named by `GOTHELPER_PREMIUM_DIR` (same paths as in the repository). `python3 tools/premium_art.py install` copies it into a working copy (Git ignores it), `python3 tools/package_abyssa.py <version> --premium` builds the official ZIP, plain `python3 tools/package_abyssa.py <version>` the public one.

## Requirements

- Windows 10 or 11. .NET Framework 4 ships with Windows; no SDK is needed.
- For the Claude Code integration: the [Claude Code](https://docs.claude.com/en/docs/claude-code) CLI, in WSL or native Windows, and Python 3.8+ where Claude Code runs.
- WSL is the primary setup; some features (the built-in terminal uses tmux) rely on it.

## Installation

1. Get the application: download a ZIP from [Releases](https://github.com/Maremic/gothelper/releases) and unpack it into `C:\Programs`, or build from source by cloning the repository on Windows (`git clone https://github.com/Maremic/gothelper.git`) and running `windows\Spustit.cmd` (it compiles `windows\Abyssa.exe` and starts it). Builds are not code-signed.
2. Enter your name; the setup guide then opens (also in the tray menu: *Tools → First setup and connections…*). Turn on the local connector for Claude Code there.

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

More detail, including privacy notes, unofficial parts of Claude Code the project relies on, and uninstalling: [START-HERE.md](START-HERE.md), [docs/instalace.md](docs/instalace.md) (the latter Czech for now) and [connector/README.md](connector/README.md). With skills installed, `/gothelper-nastaveni` in Claude Code runs a guided setup ([docs/prvni-nastaveni.md](docs/prvni-nastaveni.md)).

## On the horizon

Ideas under consideration (not finished features): visual verification after desktop actions, a map of what you have learned, reusable workflows and shareable skin packages.

## Project status

**Early alpha / developer preview.** Features are evolving and some are experimental. Part of the integration depends on unofficial behaviour of Claude Code, so an update of Claude Code can break it. The application is in English or Czech, following Windows. Most of the documentation, Academy and the instructions Claude receives are still in Czech. Known limitations: [START-HERE.md](START-HERE.md#known-limitations-of-the-alpha).

## Repository layout

- `windows/` — the WPF application (C#, one file per feature) and its default artwork.
- `connector/` — the Claude Code connector: MCP server, hooks and coordinator skills.
- `skins/`, `wallpapers/` — free characters and wallpapers (premium ones are not in the repository).
- `tests/` — standalone checks for the modules and the connector.
- `docs/` — design notes and guides (mostly Czech).

## Contributing and security

Source and issues: [github.com/Maremic/gothelper](https://github.com/Maremic/gothelper). See [CONTRIBUTING.md](CONTRIBUTING.md). To report a vulnerability, follow [SECURITY.md](SECURITY.md).

## Licence

Source code: [Apache License 2.0](LICENSE). The project's own artwork in this repository (free skins, decorations, icon, wallpapers) is licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/); credit "Gothelper contributors (Maremic)" with a link to https://github.com/Maremic/gothelper. Abyssa and the premium skins are shipped only in the official build under the [Gothelper Premium Art License](LICENSE-ART.md). "Gothelper" and "Abyssa" are used as names of the project and its character; see [LICENSE-ART.md](LICENSE-ART.md). Third-party works and their licences are listed in [NOTICE](NOTICE); the origin of the images is described in [ASSETS.md](ASSETS.md) and [windows/ART-CREDITS.txt](windows/ART-CREDITS.txt).

## Support

If Gothelper saves you time, you can support it at [buymeacoffee.com/abyssa](https://buymeacoffee.com/abyssa).
