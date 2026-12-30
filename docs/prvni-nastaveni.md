[English](en/first-setup.md) · **Čeština**

# První nastavení Abyssy: prostředí a konektory

Abyssu máš nainstalovanou (README, oddíl Instalace) a chceš, aby ti Claude opravdu pomáhal: četl poštu, díval se do kalendáře,
otevíral pull requesty nebo kontroloval web. K tomu potřebuje **konektory** (doplňky, kterými sáhne do jiných služeb). Je jich
hodně a každý se zapojuje jinak. Proto to s tebou projde Claude sám.

## Nejdřív připoj Claude Code

Pravým tlačítkem na ikonu u hodin otevři **Nastavení a nástroje → Nastavení → První nastavení a připojení…**. Průvodce funguje i bez nainstalovaných příkazů pro Clauda. Zapni místní konektor a nech Abyssu běžet. Instalaci spusť tam, kde máš příkaz `claude`, ve složce projektu. Otevři v ní novou relaci a pošli přesně zprávu z průvodce. **Stav připojení** ukáže každý krok zvlášť: Claude, Python, místní konektor, projekt a hook, odpověď Clauda a nástroje Abyssy (MCP). Co se neověřilo, zůstane označené. Ověření patří prostředí a projektu, po změně prostředí ho udělej znovu. Když se něco nepotvrdí, zkontroluj v Claudovi `/hooks` a `/mcp`.

### Najít Clauda v počítači

Tlačítko spustí kontrolu na pozadí. Projde Windows, distribuce WSL (může je spustit) a prvních 20 běžících místních kontejnerů na připojení. V každém prostředí opravdu spustí `claude --version`, zjistí verzi Pythonu a jestli je výchozí účet přihlášený. E-mail ani jiné údaje o účtu nezobrazí. Používej u důvěryhodných prostředí. Kontrola může skončit po 25 sekundách. Nepřihlašuje tě ke službám ani neinstaluje konektor.

Kliknutím na výsledek zobrazíš postup pro vybrané prostředí. Docker může běžet i uvnitř WSL. Pokud kontejner nemá `sh`, používá jiného uživatele nebo máš vlastní cestu k Dockeru, použij ruční výběr. Nalezení Clauda samo nepotvrzuje spojení s Abyssou.

Pod výsledky je, co kde chybí: rozbitý odkaz, Claude, který nejde spustit, chybějící nebo starý Python, nepřihlášený účet. Když `claude` funguje jen v ručně otevřeném terminálu (často u nvm, které se nastavuje v `.bashrc`), Abyssa nabídne příkaz, který na něj založí odkaz v `~/.local/bin`. Stejně můžeš ukázat na Clauda nainstalovaného kdekoli jinde: `ln -s /cesta/k/claude ~/.local/bin/claude`.

- **WSL** používá pro Nového Clauda Windows Terminal a Bash. U složky na ploše má přednost distribuce zvolená ve výsledcích. Tlačítkem **Vrátit automatický výběr WSL** vrátíš výběr podle historie, bez ní se zkusí výchozí distribuce. Jinou vyber přes Linux v Průzkumníku. Ověř příkaz `bash -lc 'command -v claude'` ve stejné distribuci.
- **Windows** vyžaduje ruční spuštění přes PowerShell.
- **Docker** zvol, pokud je Claude až uvnitř kontejneru. Používej jen důvěryhodný kontejner, protože získá přístup ke zprávám a požadavkům místního konektoru. Propoj pouze složku `connector` z balíčku do `/abyssa/connector` pro čtení a `%LOCALAPPDATA%\Gothelper\bridge` do `/abyssa/data/bridge` pro čtení a zápis. V kontejneru nastav `GOTHELPER_BRIDGE_DIR=/abyssa/data/bridge` pro instalaci i běh. Ověř, že se v připojené složce obnovuje `status.txt`. Použij stejného uživatele s trvalým domovským adresářem a zapisovatelným `/abyssa/data`. Novou session spusť ručně uvnitř kontejneru. Předávání oken, čtení přepisů a funkce vyžadující WSL tu nejsou zaručené.

Po testu lze zapnout postupné nabídky. První přijde nejdřív za 20 minut, až Claude nebude pracovat a bude vidět aktivita relace. Jednotlivé služby můžeš otevřít i hned z rozbalovací nabídky. Abyssa připraví zadání pro Clauda. Přihlášení a souhlas zůstávají na tobě. Uložené pořadí nabídek neříká, jestli je služba propojená. Vypnutí nabídek neruší existující připojení.

## Volitelný průvodce uvnitř Clauda

Při instalaci s `--bez-skills` jsou následující kroky dostupné jen tehdy, pokud už máš příkaz nainstalovaný. Pro jeho přidání spusť stejnou instalaci bez tohoto přepínače. Změní i sdílené příkazy v `~/.claude/skills`.

1. Otevři novou session Claude Code ve svém projektu.
2. Napiš `/gothelper-nastaveni`.
3. Odpovídej na otázky. Zabere to 15–30 minut podle toho, kolik konektorů budeš chtít. Kdykoli můžeš přestat.
   Příště napiš `/gothelper-nastaveni` znovu a Claude naváže tam, kde jste skončili.

## Co se bude dít
1. **Kontrola instalace.** Claude spustí `connect.py doctor` a když něco nesedí, poradí.
2. **Tvoje prostředí.** Zeptá se, co děláš, kde spouštíš Claude Code, na jakých projektech pracuješ, jestli máš jeden
   nebo dva účty Claude, jak chceš pracovat a jaké nástroje používáš každý den.
3. **Konektory.** Podle toho ti navrhne, které se hodí, a vybereš si. U každého řekne, k čemu dostane přístup.
   Kroky s přihlášením uděláš ty (Claude ti napíše, kde kliknout), on pak ověří jedním čtením, že konektor funguje.
4. **Pravidla pro Clauda.** Ukáže výchozí pravidla Abyssy a zeptá se, jestli v nich chceš něco změnit.
5. **Shrnutí.** Co je zapojené, co jsi odložil a kde všechno najdeš.

Před každým zápisem ti Claude ukáže, co uloží. **Hesla ani klíče po tobě nechce a nezapisuje je.**

## Kde jsou tvoje data
Všechno osobní je ve tvém počítači, ve složce Abyssy (`%LOCALAPPDATA%\Gothelper`), ne v repu Abyssy:

| Soubor | Co v něm je |
|---|---|
| `profil\prostredi.md` | tvoje prostředí; sekci „Shrnutí pro Clauda“ dostane každá session na začátku |
| `profil\konektory.md` | které konektory máš, pod jakým účtem a kdy se naposledy ověřily |
| `profil\zalohy\` | posledních 10 verzí obou souborů, každá změna jde vrátit |
| `pravidla-claude.md` | pravidla pro Clauda (Abyssa → Nastavení a nástroje → Claude → Pravidla pro Clauda) |

Soubory jsou obyčejný text, upravit je můžeš i v Notepadu. Ve složce Abyssy (`%LOCALAPPDATA%\Gothelper`):
- **Vypnutí** výtahu z profilu: vytvoř soubor `profil-claude-off`.
- **Smazání** profilu: smaž složku `profil`.

Seznam všech konektorů, které Abyssa zná, i s postupem zapojení je v [connector/konektory-katalog.md](../connector/konektory-katalog.md).
Ten je společný pro všechny. Když v něm něco chybí nebo už neplatí, oprav ho tam.

## Pro správce Abyssy: co je kostra a co profil
- **Kostra** (repo, stejná pro všechny): katalog konektorů, průvodce `connector/skills/gothelper-nastaveni/SKILL.md`,
  výchozí pravidla, nástroj `profile` v `connect.py`.
- **Profil** (jen u člověka): `%LOCALAPPDATA%\Gothelper\profil\`. Nikdy se nekopíruje mezi lidmi ani do repa.
- Průvodce záměrně nepředpokládá nic o prostředí. Když ho upravuješ, nepiš do něj příklady z vlastního nastavení.
- Kontrola: `python3 tests/profile_check.py` (vypíše `PROFILE-OK`).
