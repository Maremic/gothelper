**English** · [Čeština](../hlas.md)

# Voice in the desk

Off by default. Turn it on in the desk under ⚙ by ticking **Voice**; it applies right away.
The setting is stored in `%LOCALAPPDATA%\Gothelper\hlas.txt`: `rezim=vypnuto` (off) or `rezim=na-stisk` (on press).

- **🔊 on a card** reads who is asking, what they ask and the options. Press again, press Esc or start typing to stop. It uses a
  Windows voice on this computer. Commands, paths, addresses and long codes are left out; for a permission it only tells you to
  look at the screen.
- **🎤 by a box** starts Windows voice typing (the same as Win+H). Abyssa does not record and never gets the audio. Speech is
  turned into text **by Microsoft on its servers**; this needs internet, and Windows may ask for your consent.
- **After dictating, only a click on Send sends.** Voice typing understands a "press Enter" command, so without this safeguard
  you could approve something by voice. For 2 minutes after 🎤, Enter in the desk does not send, and neither Enter nor Space
  presses a button. Dictated text stays guarded until it is sent or deleted.

Limits: if you start Win+H yourself, without 🎤, Abyssa does not know about it and the safeguard does not apply. It does not
apply in the terminal either.

No voice installed: Windows Settings → Time & language → Speech → Add voices.

Code: `windows/Hlas.cs`, test `tests/hlas_check.py`, reasons and next steps [plan-hlas.md](../plan-hlas.md) (Czech).
