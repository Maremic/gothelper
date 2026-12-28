# Katalog konektorů pro Clauda

Tohle je společná část Abyssy, stejná pro všechny. Říká, **jaké konektory existují, k čemu jsou, jak se zapojí a jak ověřit,
že fungují**. Co máš zapojené ty sám, se sem nepíše. To patří do osobního profilu (`%LOCALAPPDATA%\Gothelper\profil\konektory.md`),
který s tebou vyplní průvodce `/gothelper-nastaveni`.

**Konektor** (odborně MCP server, Model Context Protocol) je doplněk, kterým Claude sáhne do jiné služby: přečte poštu,
podívá se do kalendáře, otevře stránku v prohlížeči. Bez konektoru Claude vidí jen soubory a příkazy na tvém počítači.

Když chceš do katalogu přidat konektor, který se hodí všem, uprav tenhle soubor v repu Abyssy. Konektor, který používáš
jen ty (firemní systém, vlastní skript), zapiš do svého profilu.

## Jak číst každou položku
- **K čemu**: co tím Claude zvládne, na příkladu.
- **Zapojení**: kroky, které uděláš ty (přihlášení, souhlas) a které udělá Claude (příkaz).
- **Ověření**: jedno bezpečné zkušební volání, které nic nemění.
- **Pozor**: k čemu konektor dostane přístup a co může udělat tvým jménem.

## Obecná pravidla
- **Každý konektor dostane jen tolik přístupu, kolik potřebuješ.** Když stačí čtení, nedávej zápis.
- **Hesla a klíče nikdy do chatu ani do profilu.** Přihlášení proběhne v prohlížeči nebo v `/mcp`. Klíč, který je potřeba ručně,
  patří do správce hesel nebo do proměnné prostředí. Do profilu se zapíše jen, *kde* je uložený.
- **Každý účet Claude má svoje konektory.** Máš-li v Abysse dva účty (`~/.claude` a třeba `~/.claude-firma`), zapojuješ
  konektory claude.ai na každém zvlášť. Místní MCP servery v rozsahu `user` jsou jen v tom účtu, ve kterém je přidáš.
- **Kontrola kdykoli:** v Claude Code napiš `/mcp`. Uvidíš seznam konektorů a stav každého (připojeno, chce přihlášení, chyba).
- **Firemní účet:** správce organizace může konektory povolit nebo zakázat. Když nějaký nejde zapnout, zeptej se jeho, ne Clauda.

---

## 1. Základ

### Abyssa (gothelper)
- **K čemu:** Claude vidí questy, posílá karty s otázkami, předává soubory do Stažených, navazuje v nové session. Bez něj
  Abyssa nevidí, co session dělají.
- **Zapojení:** v Abysse menu → *Nastavení a nástroje → Nastavení → První nastavení a připojení…* → zapnout **Místní konektor pro Claude Code**. Pak v terminálu projektu
  `python3 <složka Abyssy>/connector/connect.py install` (pro všechny projekty najednou přidej `--global`). Nová session Claude Code.
- **Ověření:** `python3 ~/.gothelper/connect.py doctor` skončí „Všechno sedí“; v `/mcp` je `gothelper`.
- **Pozor:** běží jen na tvém počítači, nic neposílá ven (výjimky popisuje README, oddíl „Co Abyssa čte, zapisuje a posílá“).

### GitHub (příkaz `gh`)
- **K čemu:** Claude otevře pull request, přečte komentáře z review, podívá se, proč spadly testy na GitHubu.
- **Zapojení:** nainstalovat GitHub CLI (cli.github.com), pak ty sám v terminálu `gh auth login` (přihlášení v prohlížeči).
- **Ověření:** `gh auth status`.
- **Pozor:** Claude pak může pushovat a komentovat tvým jménem. Pravidla Abyssy chtějí u pushe a sloučení tvůj souhlas.

---

## 2. Konektory z claude.ai (přes tvůj účet Claude)
Zapínají se jednou na webu a Claude Code je převezme sám, když jsi v něm přihlášený stejným účtem.

**Zapojení (stejné pro všechny v tabulce):**
1. Na claude.ai otevři *Nastavení → Konektory* (claude.ai/settings/connectors) a u služby klikni na *Připojit*.
2. Přihlas se do služby a potvrď, k čemu smí Claude přistupovat.
3. V Claude Code napiš `/mcp`. Služba je tam jako `claude.ai <název>`. Hlásí-li „needs authentication“, vyber ji a dej *Authenticate*.

**Ověření:** požádej Clauda o jedno čtení, např. „vypiš názvy tří posledních e-mailů“ nebo „co mám zítra v kalendáři“.

| Konektor | K čemu, příklad | Pozor |
|---|---|---|
| Gmail | najít e-mail, shrnout vlákno, připravit koncept odpovědi | čte celou poštu |
| Google Kalendář | co mám zítra, najít volný termín | může zakládat a měnit události |
| Google Disk, Dokumenty, Tabulky, Prezentace | najít a přečíst dokument, upravit tabulku | přístup k souborům na Disku |
| Slack | najít, co se řešilo v kanálu, shrnout vlákno | může psát zprávy tvým jménem |
| Notion | najít a upravit stránku | |
| Atlassian (Jira, Confluence) | úkoly a dokumentace týmu | |
| Linear, Asana, monday.com | úkoly a projekty | |
| HubSpot | zákazníci a obchody | osobní údaje zákazníků |
| Intercom | návody a konverzace se zákazníky | osobní údaje zákazníků |
| Figma, Canva | návrhy a grafika | |
| Box | firemní soubory | |

Nabídka konektorů na claude.ai se mění. Platí, co vidíš v *Nastavení → Konektory*, tabulka je jen pro orientaci.

---

## 3. Místní MCP servery (běží na tvém počítači)
Přidávají se příkazem `claude mcp add`. **Rozsah** (`--scope`) říká, kde konektor platí:
- `local` (výchozí): jen v aktuální složce a jen pro tebe,
- `user`: ve všech tvých projektech,
- `project`: zapíše se do `.mcp.json` v repu a dostanou ho všichni, kdo repo používají. Jen po domluvě s týmem.

**Ověření:** `/mcp` v nové session (server musí být „connected“) a jedno zkušební volání.
**Odpojení:** `claude mcp remove <název> --scope <rozsah>`.

### Prohlížeč (Playwright)
- **K čemu:** Claude otevře stránku, klikne, vyplní formulář, udělá snímek. Hodí se na kontrolu webu, na kterém pracuješ.
- **Zapojení:** potřebuje Node.js. `claude mcp add --scope user playwright -- npx @playwright/mcp@latest`
- **Ověření:** „otevři example.com a řekni mi nadpis stránky“.
- **Pozor:** prohlížeč je oddělený od tvého, nepřihlášený. Do stránek s tvým účtem se nepřihlašuj přes chat.

### Google Analytics (oficiální server Googlu)
- **K čemu:** návštěvnost, zdroje, konverze. Například „kolik lidí přišlo minulý týden z reklam“.
- **Zapojení:** podle README projektu `googleanalytics/google-analytics-mcp` na GitHubu. Potřebuje Python (`pipx`) a přihlášení
  `gcloud auth application-default login` s právem jen ke čtení Analytics.
- **Ověření:** „vypiš moje účty a property v Analytics“.
- **Pozor:** jen čtení. Přihlášení zůstane v `gcloud`, ne v profilu.

### Firemní nebo vlastní server
- Když má tvoje firma vlastní MCP server nebo nástroj (interní systém, databáze), postup dodá ten, kdo ho spravuje.
- Do profilu ho zapiš jako vlastní položku se stejnými řádky (k čemu, zapojení, ověření, pozor). Sem jen pokud ho používají všichni.
- U serveru, který sahá na ostrá data (produkce), si v profilu poznač, co Claude smí bez ptaní a co ne.

---

## 4. Prohlížeč s tvým přihlášením a plocha

### Claude in Chrome
- **K čemu:** Claude pracuje ve tvém skutečném Chromu, kde jsi přihlášený (administrace, tabulky, nástroje bez konektoru).
- **Zapojení:** rozšíření Claude in Chrome z Chrome Web Store, přihlásit se stejným účtem. V Claude Code pak `/chrome`.
- **Ověření:** „podívej se, jaké mám otevřené záložky“.
- **Pozor:** jedná tvým jménem ve všem, kde jsi přihlášený. Nech si u každé akce mimo čtení říct, co udělá.

### Snímek plochy (Abyssa)
- **K čemu:** Claude se podívá, co vidíš na obrazovce (chybová hláška v jiném programu).
- **Zapojení:** nic, je součástí konektoru Abyssy (`mcp__gothelper__screenshot`). Každý snímek povolíš na kartě.
- **Pozor:** na snímku je všechno, co je zrovna na obrazovce.
