**English** · [Čeština](../vestaveny-terminal.md)

# Built-in terminal in the control room

A terminal right on the desk, as in PhpStorm or VS Code. Sessions don't fly around the desktop as separate windows: the desk still picks whose turn it is (the session waiting for you, or the one you click) and shows it. You type, use the arrow keys, press Esc and choose Claude's options directly on the desk.

The session runs in **tmux** in WSL (a program that keeps terminal sessions alive even without a window). It therefore survives closing the desk, restarting Gothelper and a dropped remote desktop connection. It does not survive a Windows restart or `wsl --shutdown`.

## Turning it on

New users start with the control room and the terminal in the desk already on (if the monitor is wide enough) and with the character hidden in the corner. Existing settings are kept.

Menu → **Settings and tools → Windows → Session terminals**:

| Option | What it does |
|---|---|
| **right in the desk** | new sessions run in the terminal on the desk; also turns on the control room if it is off |
| **windows around, the desk pulls them in** | a new session gets its own Windows Terminal window; click its scroll to bring it to the desk, and it then returns to its place |
| **Open all in windows** | every session from the desk also opens in its own window, arranged side by side |
| **Return opened windows to the desk** | closes those windows; the sessions keep running in the desk |

The option applies to sessions opened from then on and leaves running ones where they are. It is written to the control room settings, so you can do the same by hand.

### By hand in velin.txt

In `%LOCALAPPDATA%\Gothelper\velin.txt` (the control room file, created when you first turn on Settings and tools → Windows → Control room; turning it off keeps the settings):

```
stul-terminal = vestaveny
```

From then on:
- **New Claude, Continue, Take over and a new task from the desk** start the session in Gothelper's tmux, and it comes to the desk by itself as soon as it responds, unless that would take away work in progress (see below). This is controlled by the line `nove-session = tmux` (default); `nove-session = okno` opens a new Windows Terminal window as before.
- This also applies when the desk is closed or folded: the session waits on its scroll and you see it when you open the desk.
- **Continue** in tmux does not clear the old window (`/clear`) but opens a new session on the desk.
- When the desk shows a session that is waiting for you (a question, a permission) or that you are working in, a new session does not replace it. The character says it is ready, and you put it on the desk by clicking its scroll. "Working in" means you have unsent text in it, or you typed or scrolled in it within the last minute (`klid-stolu = 60`, in seconds). For the same time after you send a message, the desk does not jump to another waiting session.
- A session that continues by itself (a handoff, a takeover after a limit) may replace only its own predecessor on the desk and never takes the keyboard. In the "windows around" mode, its window opens behind the one you are working in.
- The desk belongs to the session that is waiting for you. A finished one neither takes it nor holds it. A session that came by itself, or that you brought by clicking a scroll or a row, stays while it works and for one more quiet minute after it finishes (`klid-stolu`); hovering over the terminal or typing in it keeps it longer. When nothing is waiting, the desk empties.
- Sessions started the old way (a terminal opened by hand) still come to the desk as windows.

To go back, choose "windows around", or set `nove-session = okno` by hand. `stul-terminal = okno` restores the older behaviour of the whole desk.

## Controls

| What | How |
|---|---|
| Switch the session on the desk | click its scroll on the left (the scrolls are the list of sessions) |
| Also open the session in a window (second monitor) | the detach button (**Odklopit**) in the Terminal header or under an expanded scroll opens the same session in Windows Terminal; both places are live at once, and closing the window does not end the session |
| Read the full session name | the bar above the terminal: the full name (long ones wrap), state and folder; turn it off in velin.txt with `nazev-nad-terminalem = ne` |
| Copy | select with the mouse and press Ctrl+C (with a selection it copies, without one it interrupts as usual) or Ctrl+Shift+C |
| Scroll through history | mouse wheel |
| Trial terminal without the desk | menu → Settings and tools → Tools → Built-in terminal (trial)… |

## How it works (for developers)

| Part | Where | What it does |
|---|---|---|
| Drawing the terminal | `windows/terminal/terminal.html` + xterm.js (the terminal from VS Code) in WebView2 | picture, keys, mouse |
| Connection to the process | `windows/EmbeddedTerminal.cs` (ConPTY, the Windows pseudoconsole) | `wsl.exe -- tmux attach` |
| Gothelper's tmux | its own server `tmux -L abyssa`, configuration `windows/terminal/abyssa-tmux.conf` | does not touch your usual tmux |
| Matching session ↔ pane | `connect.py` writes line 13 of the scroll = `$TMUX_PANE` → `SessionInfo.TmuxPane` | the desk knows what to switch to |
| Switching on the desk | `tmux switch-client` on the desk's client (process number in the option `@abyssa-klient-…`), always one command at a time, plus a check that it shows the right pane | one client, matching the scroll |
| Starting a session | `Terminals.cs OpenClaudeInTmux` → `tmux new-session -d -P` | the pane waits in `deskPending`, `DeskPullNew` puts it on the desk |
| Mode and opening all in windows | `TerminalMode.cs` | rewrites lines in velin.txt; opened windows = tmux clients that are not the desk |
| Detach | `Terminals.cs DetachToWindow` → `wt.exe … tmux attach -t %pane` | a second client of the same session |

Plan and history of the steps: [plan-vestaveny-terminal.md](../plan-vestaveny-terminal.md) (Czech).
