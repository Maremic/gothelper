**English** · [Čeština](../aktualizace.md)

# Updating Gothelper

Gothelper finds a new version by itself, offers it in a bar at the top of the screen and switches after you click. If the new version does not start, the previous one comes back.

## What you will see

1. A bar, **"Version … is available"**, with the buttons **Update** and **Skip this one**.
2. After you click Update, the new version is prepared in the background. Gothelper switches when no session is working and no card is waiting. If you do not want to wait, click **Switch now**: sessions keep running, just send any unfinished replies on the desk first.
3. Gothelper closes for a moment and starts again. Within a minute the new version must confirm that it is running, and the connector must answer a test question. Otherwise both go back and you are told why. A version that went back is not offered again on its own. The bar at the top also tells you how it went.

Your settings, your quests and any artwork the new version does not contain are never deleted. Claude Code sessions that are already running keep the connector they started with; a new session gets the new one.

## Settings

In the menu of the icon next to the clock: *Settings and tools → Settings → Gothelper updates*. The same menu has **Check now** (the result appears right under it, with a check mark), **Go back to the previous version** and the **Update log**. The settings file is `%LOCALAPPDATA%\Gothelper\aktualizace.txt`; its words are Czech:

| Line | What it does | Default |
|---|---|---|
| `rezim` (mode) | `navrhnout` = show the bar, `provadet` = switch automatically when it is quiet, `vypnuto` = off, do not even look for a new version | `navrhnout` |
| `kontrola_h` | hours between checks for a new version | `24` |
| `klid_min` | for `provadet`: minutes without mouse or keyboard input before switching | `5` |
| `predbezne` | alphas and betas: `auto` = only if you already run one, `ano` = yes, `ne` = no | `auto` |
| `testy` | Git copies only: checks that must pass on GitHub | `check, scan` |

## Where the new version comes from

- **ZIP from GitHub:** from this project's [releases](https://github.com/Maremic/gothelper/releases). The download must carry the author's valid signature, otherwise it is not installed. By default GitHub is asked once a day. The request contains nothing about you, but like any website GitHub sees your IP address. `rezim = vypnuto` turns it off.
- **Paid copy with Abyssa:** the program updates in the same way and your artwork stays. New character art comes with the new ZIP on itch.io.
- **Copy installed by the itch.io app:** the itch.io app updates it; Gothelper downloads nothing itself.
- **Git copy** (`connect.py install-app`): takes the main branch, but only a commit where every check listed in `testy` passed on GitHub and no other check failed. A missing check does not count as passed. If the installed version contains work that is not in the main branch, no update is offered. The program is built on your computer.

## When something goes wrong

- The log is in `%LOCALAPPDATA%\Gothelper\aktualizace\aktualizace.log` (in Czech).
- **The computer went off in the middle of an update:** Gothelper notices on the next start and brings the previous version back.
- **You do not like the new version:** use *Go back to the previous version*, then **Go back** in the bar at the top. The backup stays until the next update.
- **Gothelper does not start at all:** unpack the ZIP over its folder by hand and run `connect.py install`. Your data is stored elsewhere and is not lost.
