**English** · [Čeština](../prvni-nastaveni.md)

# First setup: your environment and connectors

You have Gothelper installed ([Installation](installation.md)) and want Claude to really help you: read mail, look at your calendar, open pull requests or check a website. For that it needs **connectors**, add-ons that let it reach other services. There are many of them and each is set up differently, so Claude goes through it with you.

## Connect Claude Code first

Right-click the icon next to the clock and open **Settings and tools → Settings → First setup and connections…**. The guide works even without the commands for Claude installed. Turn on the local connector and leave Gothelper running. Run the installation where you have the `claude` command, in the project folder. Open a new session there and send exactly the message from the guide. **Connection status** shows each step separately: Claude, Python, the local connector, the project and hook, Claude's reply and the tools (MCP). Whatever has not been checked stays marked. The result belongs to one environment and project, so repeat the check after switching environments. If something is not confirmed, check `/hooks` and `/mcp` in Claude.

### Find Claude on this computer

The button starts a check in the background. It goes through Windows, your WSL distributions (it may start them) and the first 20 running local containers per connection. In each one it actually runs `claude --version`, checks the Python version and whether the default account is signed in. It does not show your email or any other account details. Use it with environments you trust. The check may stop after 25 seconds. It does not sign you in anywhere and does not install the connector.

Click a result to see the steps for that environment. Docker can also run inside WSL. If the container has no `sh`, uses another user, or you have a custom path to Docker, choose manually. Finding Claude does not by itself confirm that the connection works.

Below the results you see what is missing: a broken link, a Claude that does not start, missing or old Python, an account that is not signed in. If `claude` works only in a terminal you open yourself (common with nvm, which is set up in `.bashrc`), Gothelper offers a command that links it into `~/.local/bin`. You can point to a Claude installed anywhere else the same way: `ln -s /path/to/claude ~/.local/bin/claude`.

- **WSL** uses Windows Terminal and Bash for New Claude. For a folder on the desktop, the distribution chosen in the results takes precedence. **Go back to choosing WSL automatically** restores the choice based on history; without history, the default distribution is tried. Pick another one through Linux in File Explorer. Check `bash -lc 'command -v claude'` in the same distribution.
- **Windows** has to be started manually through PowerShell.
- **Docker**: choose it if Claude is only inside a container. Use only a container you trust, because it gets access to the messages and requests of the local connector. Mount only the `connector` folder from the package to `/abyssa/connector` read-only, and `%LOCALAPPDATA%\Gothelper\bridge` to `/abyssa/data/bridge` for reading and writing. In the container, set `GOTHELPER_BRIDGE_DIR=/abyssa/data/bridge` for both installation and running. Check that `status.txt` in the mounted folder keeps updating. Use the same user, with a persistent home directory and a writable `/abyssa/data`. Start the new session manually inside the container. Handing over windows, reading transcripts and features that need WSL are not guaranteed here.

After the test you can turn on gradual suggestions. The first comes after 20 minutes at the earliest, when Claude is not working and session activity is visible. You can also open the individual services right away from the drop-down menu. Gothelper prepares the task for Claude; signing in and giving consent stay with you. The saved order of suggestions does not say whether a service is connected. Turning suggestions off does not cancel existing connections.

## Optional guide inside Claude

If you installed with `--bez-skills`, the following steps work only if you already have the command. To add it, run the same installation without that switch. This also changes the shared commands in `~/.claude/skills`. The guide speaks the language Gothelper was set to when you installed; after changing the language, run the installation again.

1. Open a new Claude Code session in your project.
2. Type `/gothelper-nastaveni`.
3. Answer the questions. It takes 15–30 minutes, depending on how many connectors you want. You can stop at any time. Next time, type `/gothelper-nastaveni` again and Claude continues where you left off.

## What will happen
1. **Installation check.** Claude runs `connect.py doctor` and advises you if something does not fit.
2. **Your environment.** It asks what you do, where you run Claude Code, which projects you work on, whether you have one or two Claude accounts, how you like to work and which tools you use every day.
3. **Connectors.** Based on that, it suggests which ones are useful and you choose. For each one it says what it will have access to. You do the sign-in steps (Claude tells you where to click), then it verifies with a single read that the connector works.
4. **Rules for Claude.** It shows the default rules and asks whether you want to change anything.
5. **Summary.** What is connected, what you postponed and where to find everything.

Before every write, Claude shows you what it will save. **It does not ask for passwords or keys and does not write them down.**

## Where your data is
Everything personal stays on your computer in `%LOCALAPPDATA%\Gothelper`, not in the Gothelper repository:

| File | What it contains |
|---|---|
| `profil\prostredi.md` | your environment; every session gets its "Summary for Claude" section at the start (in a Czech profile "Shrnutí pro Clauda") |
| `profil\konektory.md` | which connectors you have, under which account, and when they were last verified |
| `profil\zalohy\` | the last 10 versions of both files, so every change can be undone |
| `pravidla-claude.md` | rules for Claude (menu → Settings and tools → Claude → Rules for Claude…) |

The files are plain text and you can edit them in Notepad. In `%LOCALAPPDATA%\Gothelper`:
- **Turn off** the profile summary: create a file named `profil-claude-off`.
- **Delete** the profile: delete the `profil` folder.

The list of all connectors Gothelper knows, with setup steps, is in [connector/konektory-katalog.en.md](../../connector/konektory-katalog.en.md). It is shared by everyone. If something is missing or no longer true, correct it there and in the Czech `konektory-katalog.md`.

## For maintainers: skeleton and profile
- **Skeleton** (the repository, the same for everyone): the connector catalogue, the guide `connector/skills/gothelper-nastaveni/SKILL.md` (Czech) and `SKILL.en.md` (English), the default rules and the `profile` tool in `connect.py`.
- **Profile** (only on a person's computer): `%LOCALAPPDATA%\Gothelper\profil\`. Never copied between people or into the repository.
- The guide deliberately assumes nothing about the environment. When you edit it, do not add examples from your own setup.
- Check: `python3 tests/profile_check.py` (prints `PROFILE-OK`) and `python3 tests/pruvodce_jazyk_check.py`, which compares the two languages.
