# Vestavěný terminál ve velínu

Terminál přímo na stole velínu – jako v PhpStormu nebo VS Code. Session nelétají po ploše jako samostatná okna:
pult dál vybírá, která session je na řadě (ta, která na tebe čeká, nebo na kterou klikneš), a ukáže ji na stole.
Píšeš, šipkuješ, mačkáš Esc a vybíráš volby Clauda přímo v pultu.

Session běží v **tmuxu** ve WSL (program, který drží terminálové session naživu i bez okna). Proto přežije zavření
pultu, restart Abyssy i výpadek vzdálené plochy. Nepřežije restart Windows ani `wsl --shutdown`.

## Zapnutí

V `%LOCALAPPDATA%\Gothelper\velin.txt` (soubor velínu, vznikne zapnutím velínu: Abyssa → Okna → Velín):

```
stul-terminal = vestaveny
```

Od té chvíle:
- **Nový Claude, Navázat, Převzít a nový úkol z pultu** spustí session v tmuxu Abyssy a ta sama přijde na stůl,
  jakmile se ozve. Řídí to řádek `nove-session = tmux` (výchozí); `nove-session = okno` = postaru nové okno Windows Terminalu.
- Platí to i se zavřeným nebo složeným pultem: session počká na svitku a na stole ji uvidíš, až pult otevřeš.
- **Navázat** v tmuxu nečistí staré okno (`/clear`), ale otevře novou session na stůl.
- Když na stole leží session, která na tebe čeká (otázka, povolení) nebo do které právě píšeš, nová session ji
  nepřebije – postava řekne, že je připravená, a na stůl ji dáš klikem na její svitek.
- Session spuštěné postaru (ručně otevřený terminál) jdou na stůl dál jako okno – nic se nerozbije.

Vrácení: `stul-terminal = okno` (nebo řádek smazat).

## Ovládání

| Co | Jak |
|---|---|
| Přepnout session na stole | klik na její svitek vlevo (svitky jsou seznam session) |
| Otevřít session i v okně (druhý monitor) | **Odklopit** v hlavičce Terminál (session na stole) nebo pod rozvinutým svitkem – otevře tutéž session ve Windows Terminalu, obě místa jsou živá zároveň; zavřením okna session neskončí |
| Kopírovat | označit myší a Ctrl+C (s označeným textem kopíruje, bez něj přeruší jako obvykle) nebo Ctrl+Shift+C |
| Posouvat historii | kolečko myši |
| Zkušební terminál bez pultu | nabídka postavy → Vestavěný terminál (zkouška)… |

## Jak to funguje (pro vývojáře)

| Část | Kde | Co dělá |
|---|---|---|
| Kreslení terminálu | `windows/terminal/terminal.html` + xterm.js (terminál z VS Code) ve WebView2 | obraz, klávesy, myš |
| Spojení s procesem | `windows/EmbeddedTerminal.cs` (ConPTY = pseudokonzole Windows) | `wsl.exe -- tmux attach` |
| tmux Abyssy | vlastní server `tmux -L abyssa`, konfigurace `windows/terminal/abyssa-tmux.conf` | uživatelova běžného tmuxu se netýká |
| Párování session ↔ panel | `connect.py` zapíše 13. řádek svitku = `$TMUX_PANE` → `SessionInfo.TmuxPane` | pult ví, co přepnout |
| Přepnutí na stole | `tmux switch-client` na klienta stolu (číslo procesu ve volbě `@abyssa-klient-…`), vždy jeden příkaz naráz + kontrola, že ukazuje správný panel | jeden klient, shoda se svitkem |
| Spuštění session | `Terminals.cs OpenClaudeInTmux` → `tmux new-session -d -P` | panel čeká v `deskPending`, `DeskPullNew` ji dá na stůl |
| Odklopit | `Terminals.cs DetachToWindow` → `wt.exe … tmux attach -t %panel` | druhý klient téže session |

Plán a historie kroků: [plan-vestaveny-terminal.md](plan-vestaveny-terminal.md).
