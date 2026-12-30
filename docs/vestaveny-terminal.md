[English](en/built-in-terminal.md) · **Čeština**

# Vestavěný terminál ve velínu

Terminál přímo na stole velínu – jako v PhpStormu nebo VS Code. Session nelétají po ploše jako samostatná okna:
pult dál vybírá, která session je na řadě (ta, která na tebe čeká, nebo na kterou klikneš), a ukáže ji na stole.
Píšeš, šipkuješ, mačkáš Esc a vybíráš volby Clauda přímo v pultu.

Session běží v **tmuxu** ve WSL (program, který drží terminálové session naživu i bez okna). Proto přežije zavření
pultu, restart Abyssy i výpadek vzdálené plochy. Nepřežije restart Windows ani `wsl --shutdown`.

## Zapnutí

Nový člověk má velín s terminálem v pultu rovnou zapnutý (na monitoru, kam se vejdou sloupce) a Abyssu schovanou v rohu.
Kdo ji už používal, tomu zůstane jeho nastavení.

Nabídka Abyssy → **Nastavení a nástroje → Okna → Terminály session**:

| Volba | Co dělá |
|---|---|
| **rovnou v pultu** | nové session běží v terminálu na stole; zapne i velín, když je vypnutý |
| **okna kolem, pult si je tahá na stůl** | nová session dostane vlastní okno Windows Terminalu; na stůl přijde klikem na svitek a pak se vrátí na své místo |
| **Odklopit všechny do oken** | každá session z pultu se otevře i ve vlastním okně, okna se rozestaví vedle sebe |
| **Vrátit odklopená okna do pultu** | zavře odklopená okna, session běží dál v pultu |

Volba platí pro příště otevřené session, běžící nechá, kde jsou. Zapisuje se do nastavení velínu, takže totéž jde i ručně.

### Ručně ve velin.txt

V `%LOCALAPPDATA%\Gothelper\velin.txt` (soubor velínu, vznikne prvním zapnutím velínu: Abyssa → Nastavení a nástroje → Okna → Velín; vypnutí nastavení nechá):

```
stul-terminal = vestaveny
```

Od té chvíle:
- **Nový Claude, Navázat, Převzít a nový úkol z pultu** spustí session v tmuxu Abyssy a ta sama přijde na stůl,
  jakmile se ozve – pokud ti tím nevezme rozdělanou práci (viz níž). Řídí to řádek `nove-session = tmux` (výchozí); `nove-session = okno` = postaru nové okno Windows Terminalu.
- Platí to i se zavřeným nebo složeným pultem: session počká na svitku a na stole ji uvidíš, až pult otevřeš.
- **Navázat** v tmuxu nečistí staré okno (`/clear`), ale otevře novou session na stůl.
- Když na stole leží session, která na tebe čeká (otázka, povolení) nebo ve které pracuješ, nová session ji
  nepřebije – postava řekne, že je připravená, a na stůl ji dáš klikem na její svitek. „Pracuješ“ = máš v ní rozepsaný
  text, nebo jsi v ní psal či posouval v poslední minutě (`klid-stolu = 60`, vteřiny). Stejně dlouho stůl po odeslání
  zprávy nepřeskočí na jinou čekající session.
- Session, která naváže sama (předávka, převzetí po limitu), smí na stole vystřídat jen svou předchůdkyni a nikdy si
  nevezme klávesnici. V režimu „okna kolem“ se její okno otevře za tím, ve kterém pracuješ.
- Stůl patří session, která na tebe čeká (otázka, povolení). Hotová si ho sama nevezme ani nedrží. Session, která přišla
  sama nebo kterou vytáhl klik na svitek či řádek, zůstane, dokud pracuje, a po doběhnutí ještě minutu klidu
  (`klid-stolu` ve velin.txt); myš nad terminálem nebo psaní v něm ji drží dál. Když nic nečeká, stůl se vyprázdní.
- Session spuštěné postaru (ručně otevřený terminál) jdou na stůl dál jako okno – nic se nerozbije.

Vrácení: volba „okna kolem“, nebo ručně `nove-session = okno`. Starší chování celého stolu vrátí `stul-terminal = okno`.

## Ovládání

| Co | Jak |
|---|---|
| Přepnout session na stole | klik na její svitek vlevo (svitky jsou seznam session) |
| Otevřít session i v okně (druhý monitor) | **Odklopit** v hlavičce Terminál (session na stole) nebo pod rozvinutým svitkem – otevře tutéž session ve Windows Terminalu, obě místa jsou živá zároveň; zavřením okna session neskončí |
| Přečíst celý název session | lišta nad terminálem: celý název (dlouhý se zalomí), stav a složka; vypnutí ve velin.txt `nazev-nad-terminalem = ne` |
| Kopírovat | označit myší a Ctrl+C (s označeným textem kopíruje, bez něj přeruší jako obvykle) nebo Ctrl+Shift+C |
| Posouvat historii | kolečko myši |
| Zkušební terminál bez pultu | nabídka → Nastavení a nástroje → Nástroje → Vestavěný terminál (zkouška)… |

## Jak to funguje (pro vývojáře)

| Část | Kde | Co dělá |
|---|---|---|
| Kreslení terminálu | `windows/terminal/terminal.html` + xterm.js (terminál z VS Code) ve WebView2 | obraz, klávesy, myš |
| Spojení s procesem | `windows/EmbeddedTerminal.cs` (ConPTY = pseudokonzole Windows) | `wsl.exe -- tmux attach` |
| tmux Abyssy | vlastní server `tmux -L abyssa`, konfigurace `windows/terminal/abyssa-tmux.conf` | uživatelova běžného tmuxu se netýká |
| Párování session ↔ panel | `connect.py` zapíše 13. řádek svitku = `$TMUX_PANE` → `SessionInfo.TmuxPane` | pult ví, co přepnout |
| Přepnutí na stole | `tmux switch-client` na klienta stolu (číslo procesu ve volbě `@abyssa-klient-…`), vždy jeden příkaz naráz + kontrola, že ukazuje správný panel | jeden klient, shoda se svitkem |
| Spuštění session | `Terminals.cs OpenClaudeInTmux` → `tmux new-session -d -P` | panel čeká v `deskPending`, `DeskPullNew` ji dá na stůl |
| Volba a hromadné odklopení | `TerminalMode.cs` | přepíše řádky ve velin.txt; odklopená okna = klienti tmuxu, kteří nejsou stůl |
| Odklopit | `Terminals.cs DetachToWindow` → `wt.exe … tmux attach -t %panel` | druhý klient téže session |

Plán a historie kroků: [plan-vestaveny-terminal.md](plan-vestaveny-terminal.md).
