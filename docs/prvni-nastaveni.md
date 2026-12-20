# První nastavení Abyssy: prostředí a konektory

Abyssu máš nainstalovanou (README, oddíl Instalace) a chceš, aby ti Claude opravdu pomáhal: četl poštu, díval se do kalendáře,
otevíral pull requesty nebo kontroloval web. K tomu potřebuje **konektory** (doplňky, kterými sáhne do jiných služeb). Je jich
hodně a každý se zapojuje jinak. Proto to s tebou projde Claude sám.

## Jak to spustit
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
| `pravidla-claude.md` | pravidla pro Clauda (Abyssa → Pravidla pro Clauda) |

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
