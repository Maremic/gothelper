# Atlas: Guardian, koordinátor jako graf (DAG), izolace procesů

Rozbor 10. 12. 2026 (worker w-atlas-guard, větev `atlas-plan-guard`). Kód se neměnil. Atlas: AG-04 (plánování závislostí),
AG-06 (izolace prostředků), AG-02 (odolné workflow), AG-03 (trasování). Roadmapa: Guardian v backlogu.

## 1. Co máme dnes

| Oblast | Kde | Co umí |
|---|---|---|
| „Vždy se ptát“ | `connector/connect.py:711-767`, soubor `vzdy-se-ptat.txt` | PreToolUse hook vrátí `ask` u 7 regexů (force push, reset --hard, clean -f, stash, rm -rf, flush cache, DROP/TRUNCATE). Jen pro Bash. |
| Karta povolení | `connect.py:817-1033` (`RISKS`, `step_effects`, `permission`), `windows/Permissions.cs`, `Asks.cs` | PermissionRequest hook → karta v pultu (Povolit / Povolit vždy / Zamítnout / připsat text), lidský popis rizik, log `povoleni-zaznam.tsv`. |
| Hlídač smyček | `connect.py:367-497` | Opakované selhání téhož příkazu → varování Claudovi a 🔁 v pultu. |
| Srážka session | `connect.py:1319` (`collision_warning`) | Varuje, když dvě session píšou do téže pracovní kopie. |
| Workeři | `connect.py:2355-2520`, skill `koordinator`, `windows/PultWorkers.cs` | `worker` = `claude --bg --worktree <jméno>`; `workers` = výpis; `wait-workers` = čekání na pozadí (poll 20 s, limit 8 h) a probuzení koordinátora. Seznam bez závislostí (`workers-<klíč>.txt`: jméno, id, session, složka, čas). |
| Zavírání session | `windows/SessionClose.cs`, `connect.py:3974-4120` | Verdikt zavřít/nechat/nejisté, zavírá `/exit` do okna; workery zastaví `claude stop` (pult). |
| Instalace | `connect.py:3395` (`install`), `3605` (`install_app`), otisk `verze.json` | Kopie konektoru do `~/.gothelper`, zdrojáků do `%LOCALAPPDATA%\Gothelper\app`, otisk commitu/větve. |

Procesy (změřeno 10. 12. 2026 15:40, `ps`, WSL s 16 GB): 6 interaktivních `claude` po ~300–350 MB, daemon `claude --bg`
(rodič = session koordinátora, `--origin transient`), 8 procesů `bg-spare` (workeři + zásoba) ~1,9 GB, 9× `playwright-mcp`
~1 GB (každá session si pouští vlastní). Volných 0,3 GB, „available“ 6,6 GB. Všechny procesy jsou v cgroup `/init.scope`
(WSL je spouští mimo systemd uživatele), systemd 255 běží (`/etc/wsl.conf systemd=true`), cgroup v2 s řadiči cpu/memory/pids
delegovanými do `user@1001.service`.

## 2. Chyby a slabiny (ověřeno)

1. **Hlídač jde obejít heredocem.** `ask_guard` (`connect.py:756`) kontroluje příkaz po `strip_heredocs` (`:850`), takže
   `bash <<'EOF'\nrm -rf x\nEOF` neprojde žádným vzorem. Vyzkoušeno v Pythonu nad `ASK_DEFAULT`. Heredoc je data jen pro
   `cat`/`tee`. Když ho čte `bash`, `sh`, `python` nebo `ssh`, jsou to příkazy.
2. **Díry ve vzorech:** nezachytí `git push origin +main` (vynucení přes `+`), `rm --recursive --force`, `find … -delete`,
   `git checkout -- .`, `git restore .`, `git branch -D`, `git worktree remove --force` (vše ověřeno, vrací prázdno).
3. **Hlídač platí jen se zapnutou Abyssou.** `hook()` skončí na `connect.py:312`, když most není online, a `ask_guard`
   (`:354`) se nezavolá. Bezpečnostní pravidlo tak závisí na tom, jestli běží okno na Windows.
4. **Hlídač při chybě propustí příkaz (fail-open).** Než se `ask_guard` zavolá, proběhnou `note_failure`, `note_milestone`,
   `write_target`, `git_place` a `collision_warning` (git s timeoutem 2 s). Výjimku spolkne `:4169` a celý hook má
   `timeout: 5` (`:3418`). Pomalý git nebo jakákoli chyba = žádné „vždy se ptát“.
5. **Kontroluje jen Bash** (`:756`). Write/Edit do `.env`, `~/.ssh`, `settings.json` ani MCP nástroje (Slack, Gmail, gh) se
   neposuzují. Čtení tajemství (`cat .env`, `Read ~/.ssh/id_*`) a jejich výpis do kontextu nekontroluje nic.
6. **Únik tajemství:** v repu není pre-commit sken (gitleaks ani nic podobného). Hook Claudovi nic neřekne, když výstup příkazu
   obsahuje token.
7. **Instalace z cizí větve přepíše sestavu (nález z questu).** `install` (`:3408`) i `install_app` (`:3638`) zapíšou nový
   kód a otisk bez porovnání se starým otiskem. Nekontrolují, jestli je starý commit předkem nového
   (`git merge-base --is-ancestor`), takže se tiše ztratí funkce z jiné větve. Otisk přitom `commit` i `repo` má.
8. **Koordinátor je seznam.** Závislosti nejde zapsat. Skill (`koordinator/SKILL.md`, krok 1) proto dovoluje jen nezávislé
   části a „B až po A“ musí koordinátor hlídat ručně v další konverzaci. `wait-workers` čeká na **všechny**, takže hotový A
   nespustí B dřív.
9. **Kolize jmen worktree:** jedinečnost jména se hlídá jen u jednoho koordinátora (`:2397`). Dva koordinátoři ve stejném repu
   s `w-testy` dostanou stejné `--worktree w-testy` (`:2405`). Zda Claude Code worktree znovu použije, nebo spadne, jsem
   neověřil (risk: dva workeři v jedné složce).
10. **„Hotový“ = zmizel ze seznamu.** `worker_finished` (`:2471`) bere `state None` jako hotovo. Worker, kterého daemon
    ukončil po hodině nečinnosti nebo který spadl, se tak počítá jako úspěšně dokončený.
11. **Úklid dětí:** `claude stop` a `/exit` ukončí session. Na nic jiného se nespoléháme a nic neměříme: playwright-mcp nebo
    dev server spuštěný na pozadí může zůstat viset. Daemon je dítětem session koordinátora.

## 3. Návrh

### Guardian = vrstvy, ne jeden regex
Pořadí podle poměru přínosu a ceny:

1. **Nativní pravidla Claude Code nejdřív** (standard místo našeho kódu): `permissions.deny` / `ask` v `~/.claude/settings.json`
   pro čtení `.env*`, `~/.ssh/**` a `**/*.pem` a pro nejhorší Bash vzory. Platí bez Abyssy i bez hooku. Náš `vzdy-se-ptat.txt`
   zůstane jako uživatelsky editovatelná vrstva navíc (lidské popisy a karta).
2. **Opravit hook Guardianu:** `ask_guard` zavolat **první** v PreToolUse (před gitem a mostem), nezávisle na `status()`
   online. Rozbalit heredoc, když ho čte interpret (`bash|sh|zsh|python3?|ssh … <<`). Doplnit vzory z bodu 2.2 a rozšířit
   kontrolu na Write/Edit citlivých cest. Při výjimce v guardu vrátit `ask` (fail-closed). V ostatních částech hooku nechat
   fail-open.
3. **Tajemství:** **Betterleaks**, nástupce gitleaks. Gitleaks v8.30.1 (MIT) je podle README „feature complete“ a autor
   přechází na Betterleaks. Pokud Betterleaks ještě není zralý, gitleaks 8.x (MIT): `gitleaks git` / `dir` / `stdin`,
   `.gitleaks.toml`, baseline (`--baseline-path`), `.gitleaksignore`. Tři místa:
   a) pre-commit (framework `pre-commit`, id `gitleaks`) v gothelp a ~/a;
   b) PreToolUse na `git commit` / `git push`: `gitleaks git --staged`, při nálezu `ask` s popisem na kartě;
   c) PostToolUse na výstup Bash: `gitleaks stdin`, při nálezu varování Claudovi („výstup obsahoval tajemství, neopakuj ho,
   nevkládej ho do souborů ani zpráv“) a 🔑 v pultu.
   TruffleHog (AGPL-3.0, ověřuje živé klíče u poskytovatele) jen ruční audit, ne hook (licence a síťové volání).
   detect-secrets (Apache-2.0, baseline) je záloha, pokud Go binárka nepůjde.
4. **Nativní sandbox Claude Code pro Bash** (bubblewrap, Linux/WSL2): povolený zápis jen do worktree, síť na allowlist.
   Nejdřív pro workery, protože ti běží bez dozoru. Podrobnosti v části 5 (dokumentace).

### Koordinátor jako DAG (AG-04)
- **Formát:** volitelný parametr `--po A,B` u `connect.py worker` a v souboru `workers-<klíč>.txt` šestý sloupec `po`.
  Worker se závislostmi se nespustí hned. Zapíše se jako `čeká` se zadáním uloženým v mostě (`worker-zadani-<klíč>-<jméno>.txt`).
- **Kdo spouští další krok:** `wait-workers` (už běží na pozadí). Při každém kole spustí workery, jejichž předchůdci jsou
  `done`, a skončí, až nic neběží a nic nečeká. Koordinátor se probudí jen jednou na konci nebo při selhání předchůdce
  (následníci → `zrušeno`, výpis důvodu). Topologické řazení a detekce cyklu pomocí `graphlib.TopologicalSorter`
  (standardní knihovna Pythonu 3.9+, bez závislostí).
- **Proč ne workflow engine** (Temporal, Prefect, Airflow, LangGraph): 3–6 workerů, stav v souborech, jeden uživatel.
  Engine by přidal server a databázi a nahradil by jen ~60 řádků. Podle AG-02 převzít jen princip: stav kroku zapisovat
  idempotentně (`čeká → běží → hotovo/selhalo/zrušeno`), aby restart `wait-workers` navázal a nespouštěl znovu.
- **Výsledek předchůdce:** následník dostane do zadání závěr a větev předchůdce (`last_answer` už existuje). Worktree
  následníka se založí z větve předchůdce, ne z main.
- **Pult:** `PultWorkers.cs` doplní stav `čeká na A` a odsazení. Kritická cesta a odhad doby až s questem DuckDB analytiky.
- **„Hotovo“ přesněji** (oprava 2.10): rozlišit `done` a „zmizel“. Zmizelý = podívat se do přepisu na poslední řádek „Stav:“.

### Izolace (AG-06) – Job Objects ne, cgroups ano
- **Procesy agentů běží ve WSL VM**, ne ve Windows. Job Object na `wsl.exe` omezí jen klienta wsl.exe, ne linuxové procesy
  `claude` a jejich děti. Celou VM omezí jen `.wslconfig` (`memory=`, `processors=`). Job Objects mají smysl jen pro
  procesy, které Abyssa pouští na Windows (`Spustit.cmd`, `wt.exe`, `notepad`), a tam riziko není.
- **cgroups v2 přes systemd ve WSL:** `systemd-run --user --scope --unit=claude-<jméno> -p MemoryHigh=… -p MemoryMax=…
  -p CPUWeight=… -p TasksMax=… claude …`. Zavření session = `systemctl --user stop claude-<jméno>.scope` zabije **všechny
  děti** (playwright-mcp, dev servery). Měření: `systemctl --user status` / `systemd-cgtop`, data pro DuckDB quest.
- **Háček:** workery spouští daemon Claude Code (`bg-spare`, `bg-pty-host`), ne my. Obalit jde jen celý daemon (jeden
  scope pro všechny workery), nebo interaktivní session z Abyssy (`wsl.exe … systemd-run --user --scope … claude`).
  Per-worker limity znamenají buď spouštět workery bez daemonu (`claude -p` v našem scope, ale ztratíme `attach` a pult),
  nebo počkat, až daemon dostane nastavení.
- **Největší skutečná zátěž dnes** není utíkající agent. Jsou to stálé procesy: 9× playwright-mcp ~1 GB. Levná výhra je
  nespouštět Playwright MCP v každé session (zapnout ho jen v projektech, které ho potřebují, nebo sdílet jeden přes HTTP
  transport).

## 4. Kroky (malé, každý zvlášť nasaditelný)

| # | Krok | Přínos | Co odpadne / nahradí |
|---|---|---|---|
| G1 ✅ | Guard v PreToolUse první, bez závislosti na mostě, při chybě `ask`; heredoc pro interprety; doplnit vzory 2.2 + testy | zavře ověřené díry 2.1–2.4 | nic, oprava |
| G2 ✅ | `permissions.deny/ask` v uživatelském settings (čtení `.env`, `.ssh`, klíčů; force push) přes `install --global` | platí i bez Abyssy a hooku | část regexů ve `vzdy-se-ptat.txt` (zůstane jen jako lidská vrstva) |
| G3 ✅ | Varování při instalaci: starý otisk `commit` není předkem nového → vypsat chybějící commity a vyžadovat `--prepsat` | konec tichého přepisu sestavy (quest) | nic |
| G4 | gitleaks/Betterleaks: pre-commit v gothelp a ~/a (baseline), Abyssa doctor hlídá, že je nainstalovaný | tajemství se nedostanou do gitu | – |
| G5 | Sken výstupu Bash (`gitleaks stdin` v PostToolUse) + sken `git commit/push` v PreToolUse | Claude nezopakuje token do souboru nebo zprávy | – |
| D1 ✅ | `worker --po A,B`, stav `čeká` a spouštění v `wait-workers` (`graphlib`), zrušení následníků při selhání | řetězy kroků bez ručního hlídání koordinátorem, méně probouzení (tokeny) | pravidlo „jen nezávislé části“ ve skillu |
| D2 | Následník dostane závěr a větev předchůdce; přesnější „hotovo“ (2.10); jedinečné jméno worktree napříč koordinátory (2.9) | méně ručního přeposílání, žádné falešné „hotovo“ | – |
| D3 | Pult: stav „čeká na A“, odsazení stromu | přehled | – |
| I1 ✅ | Playwright MCP jen kde je potřeba (projektové `.mcp.json`) nebo jeden sdílený | ~1 GB RAM hned | – |
| I2 | Daemon a interaktivní session z Abyssy ve `systemd-run --user --scope` (MemoryHigh, TasksMax); zavření = stop scope | úklid dětí, měřitelná spotřeba | Job Objects z AG-06 (pro WSL nepoužitelné) |
| I3 | Sandbox Claude Code pro workery (zápis jen worktree, síť allowlist) | worker bez dozoru nesáhne mimo svou složku | část pravidel ve WORKER_RULES (dnes jen prosba v textu) |

**G1 hotovo (10. 12. 2026, větev `atlas-plan-guard`):** samostatný hook `connect.py guard` (PreToolUse, matcher `Bash`,
`"onFailure": "block"` na úrovni matcheru, timeout 10 s), běží i bez Abyssy, rozbitý vstup nebo výjimka = `ask`. Heredoc se
kontroluje, když ho čte interpret (bash, sh, python, ssh, mysql…). Nové vzory: push `+větev` a `--delete`/`:větev`,
`checkout/restore .`, `branch -D`, `worktree remove --force`, `rm` s `-r`/`--recursive` a `-f`/`--force` v libovolném pořadí,
`find -delete`. Starý `vzdy-se-ptat.txt` se doplní (značka `# vzory verze 2`), vlastní úpravy zůstanou. Doctor hlásí
chybějící hlídač. Test `tests/guard_check.py`. Platí až po `connect.py install --global` (zápis do settings.json).

**Push do hlavní větve (30. 12. 2026, quest:329):** nový výchozí vzor pro `main`/`master` (vzory verze 4). Push bez názvu větve
(`git push`, `git push origin HEAD`, `--all`) hlídač doplní o větev, do které opravdu půjde (`push_targets`), a posoudí ho podle
týchž vzorů; když větev nezjistí, zeptá se. Nevidí do skriptů, aliasů a příkazů spuštěných přes ssh na jiném stroji.

**G3 hotovo (10. 12. 2026):** `install` i `install-app` před zápisem porovnají starý otisk `verze.json` s HEAD. Když starý
commit není předkem nového (nebo ho repozitář nezná), vypíšou commity, které by se ztratily, a skončí; vědomě přepsat jde
s `--prepsat`. Nanečisto na skutečné instalaci 10. 12.: větev `atlas-plan-guard` by ztratila 7 commitů combo instalace
(#112, #115, #116). Test v `tests/doctor_check.py`.

**D1 hotovo (10. 12. 2026, větev `atlas-dag` nad `atlas-plan-guard`):** `connect.py worker <jméno> <repo> --po A,B`
zapíše workera jako `čeká` (zadání v mostě), předchůdce musí být zapsaný dřív (kruh z příkazové řádky nevznikne).
`workers-<klíč>.txt` má 8 sloupců (navíc `po`, `stav`, `proč`; starý 5sloupcový řádek = běží). `wait-workers` v každém
kole pod zámkem (flock v `~/.gothelper`, ne v mostě na /mnt/c) zapíše doběhlé jako hotovo/selhalo (failed/stopped =
selhalo), přes `graphlib.TopologicalSorter` seřadí čekající, zruší následníky selhaných (přenese se po celém řetězu),
kruh z ručně upraveného souboru zruší a spustí připravené. Skončí, až nic neběží ani nečeká, nebo hned po zrušení.
Čekající přebíjí vypínač probouzení (bez `wait-workers` by se nespustili). Test `tests/dag_check.py`. Zbývá do D2: worktree
následníka z větve předchůdce a závěr předchůdce v zadání; „hotovo“ = i blocked na konci tahu (otázka), což může
následníka spustit předčasně – opraví přesnější „hotovo“ v D2. Pult čekající zatím nevidí (řádky bez sessionId přeskočí) – D3.

**I1 hotovo jinou session (10. 12. 2026 20:01):** jedna sdílená služba `~/.config/systemd/user/playwright-mcp.service`
(HTTP 127.0.0.1:8931, `--isolated`, MemoryHigh 1500M), oba účty mají `playwright = http://127.0.0.1:8931/mcp`. Session
spuštěné dřív si vlastní kopii drží do svého konce (ve 20:35 ještě ~30 procesů, ~640 MB).

**G2 hotovo (10. 12. 2026):** `install --global` doplní do `permissions.ask` pravidla `Read(…)` a `Edit(…)` pro `.env`
(bez `.env.example`), `~/.ssh/**`, `*.pem/key/p12/pfx`, `.credentials.json` účtů a `~/.config/gh/hosts.yml`. Je to `ask`, ne
`deny`, protože u webového projektu je občas potřeba `.env` vědomě přečíst. Výpis přes terminál (`cat .env`, `scp …/.env`) chytá
hlídač novým vzorem „výpis tajemství“ (vzory verze 3). Doctor hlásí chybějící pravidla. Abyssa `bypassPermissions`
nepoužívá, otázka z části 5 tak odpadá.

Doporučené pořadí: G1 → G3 → I1 → G2 → D1 → G4 → I2 → D2 → G5 → I3 → D3.

## 5. Ověřeno v dokumentaci Claude Code (code.claude.com/docs: hooks, permissions, sandboxing; 10. 12. 2026)
- PreToolUse `ask` platí i v auto mode (klasifikátor to nerozhoduje). Pravidla `deny`/`ask` v settings se vyhodnotí vždy,
  `allow` z hooku je nepřebije. Mezi hooky vítězí deny > ask > allow. Chování v `bypassPermissions` není v dokumentaci jisté,
  musí se vyzkoušet.
- Timeout nebo nenulový exit (kromě 2) **propustí** volání (fail-open). Exit 2 blokuje. Zapnout fail-closed jde přes
  `"onFailure": "block"` (Claude Code ≥ 2.1.295, máme 2.1.337). G1 tím zjednoduší: guard bude samostatný hook s `onFailure: block`.
- PostToolUse `updatedToolOutput` nahradí výstup dřív, než ho model uvidí. G5 tak může tajemství **začernit**, ne jen
  varovat. Pozor: telemetrie má původní výstup.
- Sandbox (`"sandbox": {"enabled": true, "failIfUnavailable": true}`, `filesystem.allowWrite/denyRead`,
  `network.allowedDomains`) funguje na WSL2 a potřebuje `bubblewrap` a `socat`. Paměť ani CPU neomezuje. Zda platí i pro
  `claude --bg`, dokumentace neříká, musí se vyzkoušet (I3).
- Pravidla Bash porovnávají jen text (`git -C . push` projde mimo `Bash(git push *)`). Proto G2 + sandbox, ne jen G2.
  `Read(//**/.env)` blokuje čtení i zápis.
- Daemon `--bg` nemá oficiální nastavení limitů ani zásoby procesů. Nečinné workery končí asi po hodině (`claude daemon --help`).

## 6. Rizika
- Přísnější guard víc obtěžuje kartami. Proto lidské popisy a režim `ptát / vypnuto` zůstávají a log ukáže četnost.
- Fail-closed guard při chybě hooku zastaví i nevinný příkaz. Týká se jen příkazů, které už vzor zachytil.
- Sken výstupu stojí čas u každého Bash (~desítky ms u gitleaks stdin). Bude potřeba měřit a případně omezit na výstupy
  s podezřelými znaky.
- DAG prodlužuje dobu běhu `wait-workers`. Je potřeba limit a jasný stav v pultu, jinak „visí“.
- `systemd-run` ve WSL bez systemd (jiný uživatel nebo distro) neprojde. Nutný fallback na dnešní spuštění a hlášku doctora.
- Sandbox může rozbít nástroje, které potřebují síť nebo zápis mimo worktree (npm, composer cache), a vyžádá allowlist.
