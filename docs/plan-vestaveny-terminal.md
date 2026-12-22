# Vestavěný terminál ve velínu (plán, 15. 12. 2026)

Uživatel 15. 12. 2026: „pokud zachováme koncept servírování, ale přidáme k tomu tyhle vylepšení, bylo by to super“
(inspirace: terminál v PhpStormu a VS Code, Termix – terminály nelítají po ploše, jsou na jednom místě).

## Co zůstává (servírování)
Pult dál vybírá aktuální session (ta, která na tebe čeká / na kterou klikneš) a velín ji servíruje na stůl
(VelinDesk.cs). Hlášky, karty, svitky, trasa – beze změny. Mění se jen to, **co leží na stole**.

## Co přibude
Na stole místo přesunutého okna Windows Terminalu **opravdový terminál uvnitř pultu**:
- žádná samostatná okna (ani složená na liště), nic se neodklápí ani nepřekrývá,
- psaní, šipky, Esc, výběr voleb Clauda, posouvání myší, kopírování – přímo v pultu,
- session přežije zavření pultu, okna i výpadek vzdálené plochy (běží v tmuxu ve WSL),
- tlačítko „Odklopit“ otevře tutéž session i ve Windows Terminalu (obě místa živě zároveň).

## Jak (standardní skladba, stejně jako VS Code / Termix)
| Část | Standard | Co nahrazuje |
|---|---|---|
| Kreslení terminálu | xterm.js (MIT, terminál VS Code) ve WebView2 (už v Abysse kvůli přehrávači, Media.cs) | přesouvání cizího okna na stůl |
| Spojení s procesem | ConPTY (pseudokonzole Windows, totéž používá Windows Terminal) → `wsl.exe -- tmux attach` | – |
| Trvalost session | tmux, vlastní server `-L abyssa` a vlastní konfigurace (nesahá na uživatelův tmux) | – |
| Přepnutí session na stole | `tmux switch-client -t <session>` (jeden klient, okamžité) | přesun okna + složení předchozího |

Párování session ↔ tmux: hooky connect.py běží uvnitř procesu Claude Code, takže vidí `$TMUX` a `$TMUX_PANE`;
most je zapíše k session (SessionInfo), pult pak ví, kterou tmux session na stůl přepnout. Bez ručního párování.

Konfigurace tmuxu pro Claude Code: `mouse on`, `extended-keys on` (Shift+Enter), `focus-events on`,
`allow-passthrough on`, `default-terminal tmux-256color`, `history-limit 50000`, stavový řádek tmuxu vypnutý
(stav ukazuje pult).

## Nastavení (velin.txt, nic natvrdo)
- `stul-terminal = vestaveny | okno` – co leží na stole (výchozí okno = dnešní chování, dokud se vestavěný neosvědčí;
  `stul` zůstává výška stolu v procentech),
- `nove-session = tmux | okno` – kde „Nový Claude“ / „Navázat“ spouští session,
- stávající `stul` (výška), `ostatni` (jen pro session mimo tmux).

Session spuštěné postaru (mimo tmux) dál jdou cestou Okno / Obraz / Text / Přepis – nic se nerozbije.

## Kroky
1. **K1 – terminál v okně:** ConPTY + xterm.js ve WebView2, samostatné zkušební okno připojené na tmux session.
   Ověřit: barvy, diakritika, Shift+Enter, Esc, myš, kopírování, změna velikosti, výkon při rychlém výpisu.
2. **K2 – na stůl:** terminál ve stole velínu, přepínání aktuální session přes switch-client; session mimo tmux → dnešní Okno.
   Hotovo i párování: connect.py zapisuje 13. řádek svitku = `$TMUX_PANE` (jen na serveru `-L abyssa`), Abyssa ho čte
   jako SessionInfo.TmuxPane. Klient stolu si při připojení zapíše číslo svého procesu do volby `@abyssa-klient-…` (cíl switch-client).
3. **K3 – spouštění v tmuxu:** Nový Claude / Navázat / Převzít / nová session z pultu startují `tmux new-session -d -P` (velin.txt `nove-session = tmux`, výchozí od 15. 12.; jen se `stul-terminal = vestaveny`, jinak okno; Navázat pak nečistí staré okno /clear, ale spustí novou session na stůl; postaru `nove-session = okno`), pult je sám vytáhne na stůl;
   (párování `$TMUX_PANE` už je z K2).
4. **K4 – Odklopit (hotovo 15. 12.):** tlačítko Odklopit pod svitkem otevře tutéž session i ve Windows Terminalu
   (`tmux attach -t %panel`, druhý klient). Režim pro jeden monitor a postranní seznam se nedělají (rozhodnutí 15. 12.):
   velín s vestavěným terminálem už jeden monitor pokrývá (stůl uvnitř, zkratka pultu ho vrátí dopředu) a seznam
   session dělají svitky (klik = na stůl).
5. **K5 – dokumentace (hotovo 15. 12.):** návod [vestaveny-terminal.md](vestaveny-terminal.md). Výchozí `stul-terminal`
   zůstává `okno`, dokud se nerozhodne, jestli vestavěný dostanou i kolegové (potřebují tmux ve WSL a WebView2).

## Pasti
- Kompilace přes csc z .NET Framework (C# 5): žádné `$""`, `?.`, `=>` u členů. WebView2 jen přes reflexi/`dynamic` (Media.cs).
- xterm.js offline: přibalit do repa (MIT, licence do ART-CREDITS / THIRD-PARTY) nebo stáhnout s ověřeným otiskem jako WebView2.
- `wsl --shutdown` / restart Windows tmux ukončí – trvalost je jen přes zavření oken, ne přes restart.
- WSLInterop výpadek (paměť feedback_wsl_interop) neovlivní: wsl.exe spouští Abyssa z Windows.
