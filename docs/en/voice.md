**English** · [Čeština](../hlas.md)

# Voice in the desk

Off by default. Turn it on in the desk under ⚙ by ticking **Voice**; it applies right away.
The setting is stored in `%LOCALAPPDATA%\Gothelper\hlas.txt`: `rezim=vypnuto` (off) or `rezim=na-stisk` (on press).

- **🔊 on a card** reads who is asking, what they ask and the options. Press again, press Esc or start typing to stop. It reads
  on this computer, with a Windows voice or the downloaded female one. Commands, paths, addresses and long codes are left out; for a permission it only tells you to
  look at the screen.
- **🎤 by a box** starts Windows voice typing (the same as Win+H). Abyssa does not record and never gets the audio. Speech is
  turned into text **by Microsoft on its servers**; this needs internet, and Windows may ask for your consent.
- **After dictating, only a click on Send sends.** Voice typing understands a "press Enter" command, so without this safeguard
  you could approve something by voice. For 2 minutes after 🎤, Enter in the desk does not send, and neither Enter nor Space
  presses a button. Dictated text stays guarded until it is sent or deleted.

Limits: if you start Win+H yourself, without 🎤, Abyssa does not know about it and the safeguard does not apply. It does not
apply in the terminal either.

## Female voice
⚙ → Voice → **Download a female voice** (138 MB, about 170 MB on disk, 64-bit Windows only). The voice is machine-generated, runs on
this computer and sends no text anywhere. Once downloaded, you can pick a voice (woman 1–5, man 1–5 or the Windows one) and its quality,
play a **Sample** or delete it.

- After a longer pause it starts speaking in about 3 s, otherwise within a second. It takes about 350 MB of memory while reading and
  gives it back after 5 minutes of silence.
- If it does not start or answer, a Windows voice reads the question.
- **Pronunciation** opens `vyslovnost.txt`: one `written = spoken` per line. It applies to the Windows voice too.
- Settings in `hlas.txt`: `hlas=F5` (F1–F5, M1–M5, `windows`), `kvalita=rychla` (faster) or `lepsi` (better).
- The Supertonic 3 model is under the Open RAIL-M licence (**Licence** button); Attachment A lists what it must not be used for.

No Windows voice installed: Windows Settings → Time & language → Speech → Add voices.

Code: `windows/Hlas.cs`, `windows/HlasMluvci.cs`, test `tests/hlas_check.py`, reasons and next steps [plan-hlas.md](../plan-hlas.md) (Czech).
