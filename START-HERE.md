**English** · [Čeština](START-HERE.cs.md)

# Start here

Gothelper shows which of your Claude Code sessions are working and which are waiting for you. This is an **early alpha**: expect rough edges, and try it in a test folder first. The application is not code-signed, so Windows SmartScreen may warn you.

You need Windows 10 or 11. For the Claude Code part you also need the Claude Code CLI and Python 3.8+, both in the same place (WSL or Windows). WSL with tmux is the best-tested setup.

## 1. Start the character

1. Download `Gothelper-<version>.zip` and the matching `.sha256` file from [Releases](https://github.com/Maremic/gothelper/releases).
2. Check the download in PowerShell and compare the result with the first value in the `.sha256` file:

   ```powershell
   Get-FileHash -Algorithm SHA256 -Path .\Gothelper-<version>.zip
   ```

3. Unpack the ZIP into `C:\Programs`, so that you get `C:\Programs\Abyssa\windows\Abyssa.exe`, and run that file. If you unpack elsewhere, adjust the paths below.
4. Pick a language (Windows decides which one is preselected) and enter the name Gothelper should call you. Change the language later from the icon next to the clock: *Settings and tools → Settings → Jazyk / Language*. The same menu has a technical look without a character.

You can stop here if you do not use Claude Code.

## 2. Connect Claude Code

1. After you enter your name, the setup guide opens. You can reopen it any time from the menu: *Settings and tools → Settings → First setup and connections…*. Click **Find Claude on this computer** or choose where you run Claude Code, and tick the local connector. Leave desktop control and team sharing off.
2. Open a terminal in an **empty test folder** and paste the installation command from the guide. It looks like this:

   ```bash
   # WSL
   python3 /mnt/c/Programs/Abyssa/connector/connect.py install --bez-skills
   # Windows
   py -3 C:\Programs\Abyssa\connector\connect.py install --bez-skills
   ```

   This adds an MCP server, hooks and possibly a status line for this folder only. `--bez-skills` ("without skills") leaves your shared Claude skills alone.
3. Start a new Claude Code session in that folder. `/mcp` should list `gothelper`, `/hooks` should show entries with `connect.py`.
4. Paste the test message from the guide into the session. The guide shows step by step what has been confirmed (project and hook, Claude's reply, the tools), and the session appears on the desk. **Try a first task** then prepares a task on the desk that only reads the project. Send a second short message straight from the desk and check that it arrives.
5. If something does not work, run `python3 ~/.gothelper/connect.py doctor` (its output is in Czech for now).

Good to know:

- *Help* in the menu, or “?” in the desk's title bar, explains the scrolls, the labels and how to work with Abyssa.
- Claude receives your project context, including quests and notes you allow, and uses your plan or credits.
- The desk keeps its state in plain files. SQLite storage is optional and experimental; leave it off for a first try.
- Add the coordinator and the guided setup later by repeating the installation without `--bez-skills`. Existing skills with the same name are backed up to `~/.gothelper/skill-backups`.

## 3. Update

Gothelper offers a new version on a card, switches after you click and goes back if something fails ([details and settings](docs/en/updates.md)). For this it asks GitHub once a day whether there is a new release; you can turn that off.

By hand: quit Gothelper from its menu, unpack the new ZIP over its folder and run `connect.py install` again. The application and the connector must be the same version. Settings and quests stay in `%LOCALAPPDATA%\Gothelper`.

## 4. Uninstall

Closing the window does not remove the hooks. In the folder where you installed the connector run:

```bash
# WSL
python3 ~/.gothelper/connect.py uninstall
# Windows
py -3 "$HOME\.gothelper\connect.py" uninstall
```

Add `--global` if you installed it with `--global`. The command removes only Gothelper's own hooks, status line and MCP entry. Then quit Gothelper and delete its folder. Your data stays in `~/.gothelper` and `%LOCALAPPDATA%\Gothelper` until you delete it yourself; quests are stored there too.

## Known limitations of the alpha

- User guides are in English ([installation and use](docs/en/installation.md)), but the design notes, the guided setup and the instructions Claude receives are in Czech. Some less common texts in the application are too.
- Part of the integration relies on unofficial behaviour of Claude Code, so an update of Claude Code can break it.
- The built-in terminal, background workers and the web panel need WSL.
- The program is not code-signed for Windows, so SmartScreen may warn you.

## Feedback

[Open an issue](https://github.com/Maremic/gothelper/issues) with the version from `BUILD.txt`, Windows or WSL, the step, what you expected and what happened. `python3 ~/.gothelper/connect.py pilot-report` prints a short local summary and sends nothing. Leave out session transcripts, personal paths, source code, keys and screenshots with private content. Report security problems privately, see [SECURITY.md](https://github.com/Maremic/gothelper/blob/main/SECURITY.md).
