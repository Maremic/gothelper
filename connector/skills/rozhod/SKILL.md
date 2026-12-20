---
name: rozhod
description: Koordinátor – rozdělí úkol a rozešle části do jiných otevřených session Claude Code na tomto počítači (ListAgents + SendMessage), počká na jejich závěry a shrne je. Použij, když uživatel napíše /rozhod, „rozhoď to“, „pošli to ostatním session“ nebo chce řídit víc terminálů z jednoho.
---

# /rozhod – jeden terminál rozdává práci ostatním

Uživatel má na ploše 4–5 terminálů s Claude Code a nechce mezi nimi lítat. Tahle session je **koordinátor**: rozdělí úkol,
po schválení pošle části do jiných otevřených session a do svého kontextu bere jen jejich závěry.
Nativní mechanismus Claude Code: `ListAgents` (kdo běží) + `SendMessage` (zpráva do jiné session, `notify_when_idle`
= upozornění, až dodělá). Žádné psaní do oken, žádný vlastní orchestrátor.

Zadání od uživatele: $ARGUMENTS

## 1. Kdo je k dispozici
- Zavolej `ListAgents`. Bereš jen řádky ze **stejného počítače** se stavem **idle**. Session, která pracuje, nerušíš:
  zpráva by jí vpadla doprostřed práce. Nabídni ji až po dokončení.
- `ListAgents` vidí jen sessions **tvého účtu**. Sessions na ostatních účtech ukáže `mcp__gothelper__sessions`; zprávu jim pošli přes
  `mcp__gothelper__session_send` (upozornění na dokončení nemá, proto si v úkolu řekni o závěr stejným nástrojem) a kontext si přečti
  přes `mcp__gothelper__session_read`. Session, která čeká na limit, nevybírej. Které účty jsou vidět, určuje uživatel; neobcházej to.
- Kontext k session (čím se zabývá): Abyssa má soubory `session-*.txt` ve složce z `~/.gothelper/bridge-path.txt`
  (ř. 1 stav, ř. 6 složka, ř. 10 název session). Jen čti, pro výběr vhodné session (stejné téma = navazuje na svůj kontext).

## 2. Rozdělení – nejdřív návrh, pak schválení
- Rozděl úkol jen na **nezávislé** části (žádná nečeká na výsledek jiné). Co rozdělit nejde, nech na jedné session nebo na sobě.
- Dvě session ve stejném git repu = každá **vlastní worktree a větev** (`git worktree add ../wt-<téma> -b <větev>`),
  nikdy dvě session v jedné pracovní složce.
- Ukaž návrh textem, stručně, jeden řádek na session:
  `<jméno session> → <úkol jednou větou> · <složka/větev> · hotovo, když: <kritérium>`.
  Ptej se obyčejným textem, ne widgetem. **Bez uživatelova „ano“ nic neposílej.**

## 3. Odeslání
Pro každou schválenou část `SendMessage` s `notify_when_idle: true`. Zpráva musí stát sama o sobě (příjemce nevidí
tuhle konverzaci a `@soubor` se u něj nepřiloží):

```
Úkol od koordinátora (/rozhod, session <moje jméno>): <úkol jednou větou>
Cíl: …
Kde: <složka> · vlastní worktree/větev <…> (založ, pokud není)
Podklady: <cesty k souborům, čísla úkolů, co už víme a co jsme vyloučili>
Hotovo, když: …
Hranice: nic nepushuj ani neslučuj, na produkci nezapisuj, nemaž cizí práci; co potřebuje uživatelovo rozhodnutí, zeptej se jeho v terminálu.
Na konci pošli přes SendMessage koordinátorovi (<moje jméno>) závěr: 3–5 vět, větev/commit, co čeká na uživatele.
```

- Nikdy nepožaduj po jiné session nic, co bylo v této session zamítnuto nebo co by zdejší povolení zablokovala
  (obcházení povolení). Takovou věc vrať uživateli.
- Přijde `[Cross-session delivery notice]`, že session zprávu drží (jiný režim povolení) → řekni uživateli, ať ji v tom
  terminálu schválí.

## 4. Záznam rozdělení
Hned po odeslání zapiš (a průběžně přepisuj) `~/.gothelper/rozhod/<RRRR-MM-DD>-<moje jméno>.md`:
řádek na session `- [ ] <jméno> · <úkol> · odesláno HH:MM · stav`. Po závěru `- [x] … · <závěr jednou větou>`.
Slouží uživateli i další session, která naváže (předávka), a později pultu Abyssy.

## 5. Čekání a závěry
- Nepolluj `ListAgents` ani neposílej „už to máš?“. Ozve se sama: přijde závěr (`cross-session-message`) nebo `[Cross-session idle notice]`.
- Idle notice bez závěru = session skončila, ale nenapsala. Jednou se zeptej na závěr, víc ne.
- uživateli piš krátce: kdo dodělal, co vyšlo, co čeká na něj. Práci session znovu nečti ani neopakuj, pokud o to nepožádá.
- Když dorazí otázka od session, odpověz z toho, co víš; rozhodnutí, která patří uživateli, mu předej.
- Na konci: souhrn všech částí + co zbývá (sloučit větve, proklik, nasazení) – nic z toho nedělej bez uživatele.
