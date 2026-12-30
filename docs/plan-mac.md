# Malá verze pro macOS (plán, 30. 12. 2026, quest:322)

Rozhodnuto 30. 12. 2026: konektor běží přímo na macOS a pult je stránka v prohlížeči. Postava na ploše nebude. Varování
systému kvůli chybějícímu podpisu nevadí. Aplikace se nepřepisuje a verze pro Windows se nesmí rozbít.

**Stav ověření:** vlastní Mac nemáme. Nic v tomhle plánu není vyzkoušené na Macu, dokud to nepotvrdí tester.
Zelený test na macOS v GitHub Actions znamená jen „kód tam běží“, ne „funguje se skutečným Claude Code“.

## 1. Co bude v první verzi a co ne

| Ano | Ne |
|---|---|
| instalace a odinstalace konektoru (`connect.py install --global`) | postava, svitky, velín, lucerna, skiny |
| pult v prohlížeči na tomtéž Macu: session, stav, kdo čeká, shrnutí odpovědi | snímky obrazovky, ovládání myši a oken, připínání oken |
| odpověď na kartu, povolení jednou, zpráva do session, questy | Slack a pošta, hlídač chyb z produkce, hlas, ranní přehled |
| upozornění prohlížeče, když session čeká | převod session mezi účty, samoaktualizace, workeři a koordinátor |
| | přístup z mobilu (Tailscale), start po přihlášení, náhled terminálu |

Pravý sloupec nejsou zamítnuté věci. Přidají se podle toho, co testerovi bude opravdu chybět.

## 2. Rešerše: jak to dělají podobné nástroje

| Nástroj | Odkud ví o session | Upozornění | Běh na pozadí |
|---|---|---|---|
| [AgentPulse](https://github.com/fanook/agentpulse) (MIT) | hooky v `~/.claude/settings.json`, server jen na 127.0.0.1 | vlastní okénko v liště | volba „Launch at login“ |
| [claudewatch](https://github.com/cfstout/claudewatch) (MIT) | hooky → místní server | terminal-notifier, jinak osascript | launchd (LaunchAgent) |
| [claude-squad](https://github.com/smtg-ai/claude-squad) (AGPL) | session sám spouští v tmuxu, každá má git worktree | – | tmux |
| [cmux](https://github.com/manaflow-ai/cmux) (GPL) | vlastní terminál, sekvence OSC 9/99/777 a hooky | vlastní aplikace | – |
| [návod J. Moronyho](https://www.joshmorony.com/workflows/handoff-claude-code-tmux-status-indicator/) | procesy + text v tmuxu + hooky | terminal-notifier | tmux |

Údaje jsou z popisů autorů, nástroje jsme nezkoušeli. Z projektů s licencí GPL a AGPL se nepřebírá kód.

**Přebíráme:**
- Hooky a místní server na 127.0.0.1. Je to nejběžnější řešení a náš konektor už tak funguje.
- Start po přihlášení přes launchd, ale až v pozdějším kroku.
- `claude agents --json` jako [doporučený zdroj](https://code.claude.com/docs/en/agent-view) místo čtení vnitřních souborů.
  Hodí se jako kontrola v doctorovi.

**Záměrně ne:**
- **Povinný tmux.** Session mimo tmux by nebyly vidět. Bez něj jen nebude náhled terminálu.
- **osascript jako hlavní upozornění.** [Dokumentace](https://code.claude.com/docs/en/hooks-guide) varuje, že bez povolení
  pro Script Editor selže potichu. Pult je stránka, takže upozorní sám prohlížeč. Podmínka: karta s pultem je otevřená.
- **terminal-notifier.** Další instalace navíc; uživatelé hlásí, že na některých Macích mlčí.

Claude Code sám podporuje [macOS 13 a novější](https://code.claude.com/docs/en/setup).

## 3. Vazby konektoru na Windows a WSL

| Vazba v `connector/connect.py` | Na Macu |
|---|---|
| `shared()`: složka mostu přes cmd.exe a wslpath | **nutné:** `~/Library/Application Support/Gothelper/bridge` |
| čas startu a rodič procesu z `/proc/<pid>/stat` (`process_identity`, `process_start`, `own_session_key`) | **nutné:** příkaz `ps` |
| „běží proces?“ přes existenci `/proc/<pid>` (5 míst) | **nutné:** jedna společná funkce |
| kdy počítač nastartoval (`/proc/uptime`, `boot_id`) | **nutné:** `sysctl kern.boottime`; jinak by po restartu zůstaly mrtvé session |
| příkaz a proměnné procesu (`/proc/<pid>/cmdline`, `environ`) při doplnění chybějícího svitku | příkaz přes `ps`; proměnné cizího procesu se nečtou, chybí tedy jen číslo panelu tmuxu |
| doctor: verze aplikace, Abyssa.exe | **vypnout** |
| samohlídání: paměť WSL, zamrzlá aplikace, odpojený disk | **vypnout** |
| `install-app`, nástroje na okna a obrazovku, wslpath u snímků | **vypnout:** nástroje se na Macu Claudovi vůbec nenabídnou |
| pravidlo „sahá do Windows“ v hlídači příkazů | beze změny, jen se nikdy neuplatní |
| hooky, karty, questy, řetězy, přepisy, `flock`, zpráva do session přes socket | beze změny (předpoklad, ověří tester) |

Kód je zapsaný tak, že ho přečte i Python 3.9 (ověřeno rozborem syntaxe). To je důležité, protože starší Python bývá na
Macu z vývojářských nástrojů Applu. Skutečný běh na 3.9 ověří až CI.

**Neznámá:** Claude Code si do seznamu session píše čas startu procesu (`procStart`). Na Linuxu je to číslo z `/proc`,
podobu na macOS neznáme. Když údaj neumíme porovnat, session se bere jako živá, aby z pultu nezmizela běžící práce.
Jediná výjimka: proces začal až po posledním zápisu do záznamu, takže jeho číslo už patří jinému programu.

## 4. Kde poběží server pultu

**Server: Python ze standardní knihovny, příkaz `connect.py pult`.** Nic dalšího se neinstaluje. Každé 3 s přepíše
`status.txt`, podle kterého konektor už dnes pozná, že aplikace běží. Díky tomu karty, povolení i svitky fungují stejnou
cestou jako na Windows a konektor nepotřebuje druhou větev kódu.

**Stránka se nezdvojuje.** Server vydává stejné soubory z `windows/webovy-pult/`. Sekce, které na Macu nejsou, dostanou
prázdná data a stránka je neukáže.

**Skládání stavu** (kdo čeká, pořadí, štítky, barvy) je dnes v C# (`PultItems`, `PultItemLabel`, `SessionStateText`,
`StateToneKey`) a je propletené s okny. Možnosti:

| Možnost | Verdikt |
|---|---|
| Spustit C# část na Macu (.NET 8) | ne: další instalace a vytahování kódu z WPF třídy, tedy zásah do Windows verze |
| Windows hned přepnout na výpočet v Pythonu | ne teď: nejvíc by riskovalo fungující pult |
| **Malý výpočet v Pythonu a společné příklady pro obě strany** | **ano** |

Společné příklady = složka `tests/pult-stav/`: soubory mostu na vstupu a očekávané řádky pultu na výstupu. Stejné příklady
projde test v Pythonu i test v C# (`WebPultCheck`). Když někdo změní pravidlo jen na jedné straně, test spadne. Určité
zdvojení tím zůstává, ale nemůže se potichu rozejít. Přepnout Windows na společný výpočet půjde později.

**Kdo smí dovnitř.** Na Windows pouští ověřený login z Tailscale. Na Macu se pult otevírá místně, proto:
- poslouchá jen na 127.0.0.1 a kontroluje hlavičku `Host` (ochrana proti cizí stránce, která se vydává za místní),
- `connect.py pult` otevře adresu s jednorázovým klíčem a ten se vymění za cookie (podobně jako Jupyter),
- akce mají stejnou ochranu jako dnes (`X-Abyssa-Pult`, `Origin`, `Sec-Fetch-Site`) a povolení chce druhé klepnutí.

## 5. Kroky

1. **Konektor na macOS a čtení stavu session.** Vazby z části 3 na jednom místě (`connector/system.py`), instalace,
   `connect.py stav` vypíše běžící session. Testy a macOS runner v GitHub Actions. Tester už může zkusit instalaci.
   *Napsáno 30. 12. 2026, na macOS zatím neběželo:* `tests/test_system.py` a workflow `connector-macos.yml`. `pilot-report`
   nově vypíše i podobu `procStart` bez hodnoty (`str:Aaa 99`), aby tester mohl neznámý tvar poslat.
2. **Pult jen ke čtení.** Server, `status.txt`, výpočet stavu a společné příklady.
   *Napsáno 30. 12. 2026, na skutečném Macu nevyzkoušeno:* `connector/pult.py` (server), `connector/pult_stav.py` (výpočet),
   testy `tests/test_pult_stav.py` a `tests/webovy_pult_check.py`. Navázání v nové session a převzetí po limitu jsou na Macu
   vypnuté, protože novou session otevírá aplikace pro Windows. Podokno terminálu, změny a nastavení stránka na Macu neukáže.
3. **Akce.** Karty, povolení jednou, zpráva do session, questy, upozornění prohlížeče.
   *Napsáno 30. 12. 2026, na skutečném Macu nevyzkoušeno:* `connector/pult_akce.py`. K tomu Přerušit a Odložit, bez kterého by
   v režimu Po jednom zůstala stát první vyřízená session. Pravidla jsou stejná jako ve `WebPultAkce.cs`. Každá akce se zapíše do
   `webovy-pult-log.tsv` vedle mostu, bez textu zprávy. Upozornění zapíná tlačítko 🔕 v hlavičce. Chodí, jen když je stránka
   otevřená a není vpředu, a neobsahují text otázky. Nový úkol, fotky, terminál a změny stránka na Macu neukáže.
   *Ohlas z macOS 26, Apple silicon, 30. 12. 2026:* instalace, stavy i pult fungují. Opraveno: pult po spuštění neukázal session, která
   už běžela, a kontrola po čisté instalaci založila planý quest o přepisech.
4. **Podle ohlasu testera.** Start po přihlášení, náhled terminálu, mobil přes Tailscale.

Každý krok je samostatný PR. Větev i sloučení jdou do veřejného repa jen se souhlasem.

## 6. Rizika

| Riziko | Co s ním |
|---|---|
| Windows verze se rozbije společnou změnou | na Linuxu a Windows zůstává dnešní cesta, `ps` jen na macOS; před PR běží celá sada testů |
| `ps` je pomalejší než `/proc` a hook má limit 5 s | jeden výpis všech procesů místo dotazu na každý zvlášť |
| Hooky na Macu poběží i bez spuštěného pultu | dnešní chování: bez `status.txt` konektor mlčí a nic neblokuje |
| Claude Code na macOS ukládá něco jinak | doctor to vypíše; tester pošle jeho výstup |
| Tester pošle v záznamu soukromé věci | návod chce jen výstupy bez textů zpráv a cest |
