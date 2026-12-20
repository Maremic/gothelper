# Atlas · plán „měření práce session“ (OPS-04, DATA-01, OPS-02, DATA-03)

Rozbor 10. 12. 2026, bez nového kódu. Navazuje na roadmapu S1 (doctor), S5 (OpenTelemetry), S6 (učení z chování),
Observatory a Chronicle.

## 1. Co dnes měříme a odkud

| Co | Kde | Zdroj dat | Poznámka |
|---|---|---|---|
| Stav session (pracuje / čeká / hotovo) + činnost (čte, píše, spouští…) | `connector/connect.py` `hook()` ř. 239–372, `activity()` ř. 40 | hooky Claude Code → most `session-<klíč>.txt` | jen **aktuální** stav, nic se neukládá do historie |
| Zaseknutí „⏳ stojí“ | `windows/Health.cs` ř. 59–90 | mtime svitku a hlavního přepisu `.jsonl`, `sessions/<pid>.json` (status busy) | **pevné prahy** 10 min / 20 min při příkazu (`hlidac.txt`) |
| Smyčka „🔁“ | `connect.py` `note_failure`/`loop_warning` ř. 415–495 | PostToolUse(Failure) | počty v okně 20 min, funguje |
| Limity 5 h / týden, kontext % | `connect.py` `statusline()` ř. 3350 | JSON stavového řádku | jen poslední hodnota (`limits*.txt`, `context-*.txt`) |
| Přehled dne (commity, push, PR, kontext) | `note_milestone` ř. 578, `day_backfill` ř. 615, `windows/DayOverview.cs` | hook PostToolUse; zpětně přepisy | jen milníky, **žádné časy ani tokeny** |
| Kandidáti na zavření | `close_candidates` ř. 4087 | mtime svitku = „minut v klidu“ | |
| Workeři koordinátora | `list_workers`/`wait_workers` ř. 2425–2507, `windows/PultWorkers.cs` | `claude agents --json`, poslední odpověď z přepisu | stav, ne délka |
| Doctor při nečinnosti (PR #105, větev `doctor-necinnost`) | `windows/Doctor.cs` `DoctorWhenIdle` | `GetLastInputInfo` = nečinnost **uživatele** u počítače | **s detekcí zaseknutí session nesouvisí** (spouští kontrolu instalace po 20 min bez myši/klávesnice) |

`ClaudeActivity.cs` je jen póza Abyssy podle slova činnosti, nic neměří. Odkud „~3 min“: pravidlo v `pravidla-claude.md`
(koordinátor má ručně kontrolovat workery, stojí-li > 3 min) a `necinnost_min = 3` u automatiky zavírání (opět nečinnost
uživatele, `SessionClose.cs:132`). Žádný kód dnes nehlídá session statisticky.

**Historická data, která už leží na disku a nikdo je nečte** (ověřeno nad 402 přepisy, Claude Code 2.1.337):
`system/turn_duration` (`durationMs`, `messageCount` za každý tah), `cost-state` (`totalCostUSD`, `totalAPIDuration`,
`totalToolDuration`, tokeny po modelech), `timestamp` u každé zprávy, `usage` u odpovědí, `away_summary`, `queue-operation`,
`isSidechain`, přepisy pomocníků `projects/<proj>/<session>/subagents/agent-*.jsonl`. Celkem 1,2 GB, 483 souborů.

### Naměřeno (402 přepisů, mezery mezi zápisy uvnitř tahu, bez pomocníků)

- mezera q50 = 1,7 s · q90 = 8 s · q99 = 74 s · q99,9 = 427 s; > 3 min: 414 z 104 708, > 10 min: 62
- po nástroji Bash: q95 = 37 s, q99 = 210 s, max 38 min; Read q99 = 28 s; Edit q99 = 41 s
- délka tahu: q25 = 20 s, q50 = 63 s, q75 = 217 s, q90 = 517 s (2 729 tahů); Bash na pozadí 297×

Závěr: pevných 10 min bez kroku je až za q99,9 → hlídač hlásí pozdě; u Bash je naopak 20 min rozumné.
Rozptyl je silně pravostranný („těžký ocas“) – na zaseknutí sedí **kvantil podle druhu kroku**, ne průměr.

## 2. Chyby a slabiny (ověřeno v kódu)

1. ~~**Neviditelná práce = nečinnost.**~~ *Ověřeno 10. 12. (K1): neplatí.* Hooky běží i uvnitř pomocníků (v přepisech
   `subagents/agent-*.jsonl` je `PreToolUse` s `sessionId` rodiče), takže každý krok pomocníka obnoví svitek. Zbývá jen
   pomocník, který dlouho přemýšlí bez nástroje – stejně jako hlavní session, řeší až K4.
2. **Slovo činnosti zastará.** `activity()` (connect.py:42–43) mění slovo jen v PreToolUse; po doběhnutí Bash zůstává „run“ a
   dlouhé přemýšlení modelu se měří 20min prahem místo 10min (`Health.cs:79`).
3. **Čekání na povolení se míchá s prací.** V přepisu není začátek čekání na povolení (max mezera po Write 4 757 s = uživatel
   neodpověděl); stav `waiting` žije jen v mostu a nikam se neukládá → z přepisu nelze oddělit „čekal na uživatele“ od „pracoval“.
4. **Žádná historie stavů.** Hooky jen přepisují svitek (`atomic`); bez logu událostí nejde spočítat délky, přerušení ani čekání.
5. **Neoficiální formát.** Všechny statistiky by stály na nedokumentovaném `.jsonl` (doctor ho jen kontroluje, `doctor_transcript`
   ř. 3775); `turn_duration`/`cost-state` můžou kdykoli zmizet.
6. `day_backfill` (ř. 615) čte celé přepisy řádek po řádku v Pythonu; s 1,2 GB roste – kandidát na DuckDB.

Body 1–3 zapsány do questů Abyssy.

## 3. Návrh

### Zdroje dat (pořadí spolehlivosti)

1. **Hooky → vlastní log událostí** (oficiální, dokumentované payloady): konektor u každé události, kterou už zpracovává, připíše
   řádek do `~/.gothelper/udalosti/<den>.jsonl` (čas, session, událost, nástroj, tool_use_id, agent_id, stav). Jediný zdroj, kde je
   **čekání na povolení** (Notification permission_prompt) a **Esc/přerušení** (UserPromptSubmit během working, Stop bez odpovědi).
2. **OpenTelemetry Claude Code (S5)**, ověřeno v dokumentaci code.claude.com/docs/en/monitoring-usage: `CLAUDE_CODE_ENABLE_TELEMETRY=1`,
   exportér `otlp` s `http/json`, nastavitelné v `~/.claude/settings.json` → `env` (v projektovém settings se ignoruje). Události
   `tool_result` (duration_ms), `api_request` (duration_ms, tokeny, cost), `tool_decision`, `api_error`, `user_prompt` se `session.id`
   a `prompt.id`; metrika `active_time.total` dělí `user` / `cli`. Potřebuje lokálního příjemce: **malý OTLP/HTTP-JSON přijímač
   v konektoru** (stdlib `http.server`, zápis do jsonl) místo OpenTelemetry Collectoru (zbytečně velká binárka a další služba).
   Prompty se neposílají (`OTEL_LOG_USER_PROMPTS` výchozí vypnuto) a nic neopouští počítač (endpoint localhost).
3. **Přepis `.jsonl`** jen na zpětné naplnění historie (backfill) a na to, co OTel nemá (`turn_duration`, pomocníci). Hlídaný doctorem.

### Úložiště: DuckDB (ne SQLite)

- DuckDB 2.0.1 LTS, MIT, wheel 16 MB (Windows) / 25 MB (Linux), Python ≥ 3.11 (WSL má 3.12). Čte JSON/NDJSON přímo přes glob,
  má okenní funkce (LAG, ROW_NUMBER) a `quantile_cont`/`approx_quantile` – sessionizace i kvantily v jednom SQL, bez ETL.
- Proč ne SQLite (je k dispozici zdarma, 3.45): zápisy jsou jen přípisy do jsonl, analýza je čistě dávková nad sloupci (OLAP) →
  DuckDB je řádově rychlejší a čte surové soubory bez importu. SQLite by dávalo smysl jen pro souběžné drobné zápisy, ty nemáme.
- Kde běží: **jen ve WSL** (konektor), Abyssa dostane hotová čísla souborem v mostu (stejně jako dnes `limits.txt`). Do C# žádnou
  závislost netaháme. Instalace: `pip install --user duckdb` (nebo venv konektoru); bez DuckDB funkce mlčí, nic nepadá.
- Databáze jako odvozený cache (`~/.gothelper/analytika.duckdb`), zdrojem pravdy zůstávají jsonl → jde kdykoli smazat a přepočítat.

### Sessionizace (OPS-04)

Interval = úsek mezi dvěma událostmi téže session (LAG přes `ts`), klasifikovaný podle stavu na začátku:
`práce-model`, `práce-nástroj` (PreToolUse→PostToolUse), `práce-pomocník` (SubagentStart→Stop, i když hlavní přepis stojí),
`práce-pozadí` (Bash run_in_background / Monitor do dokončení), `čeká-povolení`, `čeká-zadání` (Stop→další UserPromptSubmit),
`přerušeno` (Esc, StopFailure). **Pravidlo atlasu: nepozorovaný úsek není nečinnost** – úsek bez událostí, ale s běžícím
pomocníkem/úlohou na pozadí, je práce; úsek, kde nevíme, je `neznámo`, ne `nečinnost`. Úkol = od UserPromptSubmit do Stop
s „Stav: hotovo“ (vč. kol „navazuji“ a řetězu session přes `retez-*.txt`).

### Zaseknutí (OPS-02) – kvantil místo EWMA, EWMA na trend

Naměřený rozptyl je těžký ocas: zaseknutí je **jedna dlouhá mezera**, ne posun průměru, a EWMA nad intervaly by ji odhalila
pozdě a s planými poplachy. Proto:
- **alarm** = aktuální mezera > kvantil q99,5 mezer pro daný druh kroku (model / Bash / Read… / pomocník), spočítaný z historie
  (DuckDB, přepočet 1× denně do `hlidac-prahy.txt`); zatím jen pro working session bez běžícího pomocníka a úlohy na pozadí.
  Dle dnešních dat ~2–4 min u modelu, ~4 min u Bash krátkých, s fallbackem na dnešních 10/20 min, dokud historie není.
- **EWMA/CUSUM** na pomalé trendy, kde dává smysl: rostoucí délka tahu, chybovost nástrojů, tokeny na tah v session
  (zhoršující se session = kandidát na navázání v nové) – vstup pro S6 a Observatory.
- Validace (z katalogu): podíl planých poplachů na historii (cíl < 1 za den), zpoždění detekce proti dnešku.

### Odhad trvání úkolu (DATA-03)

Nejdřív **empirické kvantily** (q50/q80/q90) délky úkolu podle projektu a druhu (z prvních slov zadání / skillu), zobrazené
v pultu jako „obvykle 4–15 min“. Až bude > ~300 úkolů, `statsmodels` QuantReg (0.15, BSD-3) s příznaky: projekt, délka zadání,
worker/ne, model. LightGBM zatím ne (málo dat, velká závislost). Validace: časové rozdělení, pokrytí intervalu (q10–q90 má
pokrýt ~80 %), MAE.

## 4. Kroky (každý samostatně nasaditelný)

| # | Krok | Měřitelný přínos | Co odpadne / nahradí |
|---|---|---|---|
| K1 | Slovo činnosti po PostToolUse vrátit na „think“ (hotovo, větev `health-pomocnici`); chyba 1 se ukázala jako planá | přemýšlení po příkazu se hlídá 10min prahem, ne 20min | oprava chyby 2, bez nových závislostí |
| K2 | Log událostí z hooků (`udalosti/<den>.jsonl`, úklid po N dnech, vypínač v nastavení) | data o čekání na povolení a přerušení, která dnes nikde nejsou | základ pro K3–K6; přehled dne může brát odsud |
| K3 | DuckDB + `connect.py analytika` (backfill z přepisů + log): délky tahů, tokeny, čekání na uživatele, přerušení po dnech/projektech | čísla pro S6 („kolik času session čekaly na tebe“), odpověď na otázku za sekundy | `day_backfill` přejde na SQL (rychlost) |
| K4 | Prahy zaseknutí z kvantilů (denní přepočet do `hlidac-prahy.txt`, Health je čte, hlidac.txt zůstává jako strop/vypínač) | detekce za ~3 min místo 10 min při < 1 planém poplachu/den (ověřit na historii) | pevné 10/20 min a ruční „~3 min“ v pravidlech koordinátora |
| K5 | Odhad trvání úkolu v pultu (kvantily q50–q90) | uživatel ví, kdy se vrátit; pokrytí intervalu měřené | — |
| K6 | OTel přijímač v konektoru (S5), opt-in přes `env` v `~/.claude/settings.json` obou účtů; analytika bere OTel přednostně | méně závislosti na neoficiálním `.jsonl`, přesné `duration_ms` nástrojů a API | čtení `cost-state`/`usage` z přepisu |
| K7 | EWMA/CUSUM trendy (délka tahu, chybovost, tokeny/tah) → rady S6 / Observatory | včasné „session se zhoršuje, navaž v nové“ | — |

Pořadí: K1 (hned, malé) → K2 → K3 → K4 → K5; K6 nezávisle po K2; K7 po K3.

## 5. Rizika

- Formát přepisu se mění bez ohlášení → backfill jen jako doplněk, doctor hlídá klíče (`turn_duration`, `cost-state`).
- OTel: nové procesy/porty, dvě session na dvou účtech → oba účty zvlášť nastavit; přijímač musí být lehký a tichý při výpadku
  (Claude Code se na export nečeká, ale ověřit, že nehlásí chyby do terminálu).
- Soukromí: log událostí bez obsahu promptů a výstupů (jen druh, nástroj, časy); vše zůstává lokálně.
- Málo dat pro odhady → nejdřív jen kvantily, model až po ~300 úkolech; odhad vždy s rozptylem, ne jedno číslo.
- Kvantilové prahy se učí i ze zaseknutí v historii → oříznout nejdelší mezery (kde uživatel session přerušil) před výpočtem.

## Stav K3 (14. 12. 2026)
- Sběr: místní `otelcol-contrib` (systemd --user `otelcol.service`, `~/.config/otelcol/config.yaml`, rotace 50 MB / 30 dní)
  místo přijímače v konektoru; prompty a odpovědi přicházejí začerněné (`<REDACTED>`). Konfigurace a služba v `tools/otelcol/`
  (návod README.md), doctor hlídá službu, env účtů a přírůstek dat (`doctor_telemetry`).
- Čtení: `connect.py analytika [RRRR-MM-DD]` → `prehled/<datum>-otel.json` + výpis: cena po session, cache, čekání na povolení
  (délka hooku PermissionRequest), chyby nástrojů a API, režie hooků. Stdlib, 40 MB/den za ~0,5 s; DuckDB až pro historii (K4).
  Test `tests/otel_analytika_check.py` → OTEL-OK.
- Přehled dne v Abysse: sekce „Telemetrie“ z `prehled/<datum>-otel.txt`; „Načíst z historie“ ji přepočítá.
- Zbývá: backfill z přepisů pro dny před 14. 12.
