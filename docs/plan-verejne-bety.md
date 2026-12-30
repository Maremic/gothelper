# Gothelper – z veřejné alfy k betě

Veřejná alfa už běží. Cílem bety je, aby nový uživatel našel Claude Code, připojil správný projekt, poznal stav existující session a bezpečně zadal první úkol.

Výchozí revize [25057ff](https://github.com/Maremic/gothelper/commit/25057ff125dceb7bffeb125fb116ec3392c4f6ba) z kontroly 30. 12. 2026. Poslední nalezený tag byl `v0.6.1-alpha`. GitHub při kontrole nevrátil otevřené ani uzavřené issues. GH-01 až GH-15 jsou místní označení úkolů v tomto plánu. Verze, termíny a hranice úspěšnosti jsou návrhy.

**Začít GH-01.** Na dvou distribucích se stejnou cestou založit regresní test pro menu a pult. Potom sjednotit výběr cíle, potvrzení startu a teprve na ně navázat průvodce.

## Co už funguje podle kódu

| Oblast | Doložený stav | Zbývá ověřit |
|---|---|---|
| První spuštění | [Dotazník](../windows/Dotaznik.cs#L84-L120) má čtyři kroky. Na konci lze připojit Claude Code nebo dokončit bez něj. [Změna vzhledu](../windows/Dotaznik.cs#L223-L238) umí pokračovat po restartu. | Obě větve na čistém profilu |
| Návrat do nastavení | [Nastavení a nástroje → Nastavení → První nastavení a připojení](../windows/DesktopTidy.cs#L209) a [Nápověda](../windows/Help.cs#L104). Vzhled slouží k úpravě postavy. | Sjednocení všech návodů |
| Detekce | [ClaudeDiscovery](../windows/Profile.cs#L283-L369) kontroluje Windows PATH, WSL přes Bash a běžící kontejnery ve Windows i WSL. | Funkční CLI, přihlášení a spolehlivost v reálném prostředí |
| Propojení | [Průvodce](../windows/Profile.cs#L188-L272) sestaví příkaz a rozpozná unikátní testovací zprávu. Ta dokládá příjem hooku. MCP se kontroluje zvlášť. | Správný cíl a zpětná zpráva |
| Existující session | [Obnova svitků](../connector/connect.py#L928-L978) využívá registr, linuxové procesy a aktivní most. Chybějící svitek doplňuje nejdřív po minutě od zjištění absence. | Obnova svitku sama nezajišťuje ovládání terminálu ani dodatečné načtení hooků |
| Nový Claude | [Menu](../windows/Terminals.cs#L179-L225) kontroluje WSL, složku a příkaz s limitem 15 s. [Vestavěný terminál](../windows/Terminals.cs#L240-L256) řeší i potvrzení důvěry. | Stejná pravidla v pultu a potvrzení startu |
| Další služby | [Volitelné nabídky](prvni-nastaveni.md) přicházejí nejdřív po 20 minutách za vhodných podmínek. | Uložený postup neznamená funkční připojení služby |
| Provoz | [Doctor](../connector/connect.py#L11742), [aktualizace](aktualizace.md) a návrat verze existují. SQLite je volitelné a experimentální. | Praktická zkouška z hotového ZIPu |

### Rozsah podpory pro pilot

| Prostředí | Detekce a instalace | Nová session | Existující session |
|---|---|---|---|
| WSL – primární | Výběr distribuce, příkaz spustit v projektu | Pult přes tmux nebo Windows Terminal | Hooky, obnova přes registr a procesy, ovládání dle terminálu |
| Windows – omezená | Hledání claude.exe nebo claude.cmd, příkaz pro PowerShell | Zatím ručně v PowerShellu | Ověřit hooky, neslibovat obnovu přes linuxové procesy |
| Docker – experimentální | Nejvýše 20 běžících kontejnerů na připojení, ruční mounty | Ručně v kontejneru | Závisí na uživateli, mostu a dostupnosti registru |

## P0 – podmínky rozšíření pilotu

### GH-01 · Společný výběr cíle a spuštění · 2–3 dny

[LaunchFromMenu](../windows/Terminals.cs#L179-L225) provádí kontroly, které [RouteNewSession](../windows/PultRoute.cs#L583-L605) obchází. Při nevhodné cestě může pult vzít první známou složku. [RouteDistro](../windows/PultRoute.cs#L115-L120) vychází z běžící session či historie. Jde o riziko zjištěné čtením kódu, reprodukci doplnit.

Zavést společný výběr prostředí, distribuce či kontejneru, složky, účtu a terminálu. Menu, pult, [obnova](../windows/Restore.cs) i převzetí mají cílit stejně. Automatické úlohy při nejednoznačnosti pozastavit.

- [ ] Neplatná nebo neurčitá cesta vyžádá výběr. Žádné tiché nahrazení projektu.
- [ ] Stejná cesta ve dvou distribucích se nezamění. Windows ani Docker nepřejdou do WSL bez souhlasu.
- [ ] Menu i pult použijí stejný cíl. Při chybě zůstane zadání dostupné včetně úloh z fronty.

**Stav 30. 12. 2026:** výběr cíle je v [Launch.cs](../windows/Launch.cs), společný pro menu i pult, test `tests/spusteni_check.py`. Nejasná složka nebo distribuce úkol zastaví na kartě. Zbývá zkouška na počítači se dvěma distribucemi (D11).

### GH-02 · Potvrdit start session · 1–2 dny

[OpenClaudeWindow](../windows/Terminals.cs#L258-L269) může úspěšně otevřít terminál, i když uvnitř Claude skončí. Propojit [stav předání](../windows/Transit.cs) a [konektor](../connector/connect.py) pomocí ID spuštění.

- [ ] Zobrazit průběh ihned, do 15 s vysvětlit prodlevu a po 60 s nabídnout diagnostiku, opakování a ruční postup.
- [ ] Připravenost potvrdit pro konkrétní session. Bez konektoru přiznat, že lze potvrdit pouze otevření terminálu.
- [ ] Rozlišit přihlášení, důvěru složce, chybějící wt.exe, tmux a konektor. Opakování nezaloží duplicitu.

**Stav 30. 12. 2026:** start potvrzuje hook začátku session přes soubor `starting-<id>.txt` v mostu. Po 60 s bez ozvání jde zadání vrátit na kartu. Zbývá rozlišit přihlášení od pádu Clauda a zkouška naživo (D05, D09).

### GH-03 · Dokončit první připojení · 2–3 dny

Navázat na [dotazník](../windows/Dotaznik.cs) a [průvodce](../windows/Profile.cs#L188-L272). Po výběru prostředí ukázat projekt, účet, přesný příkaz a rozsah změn. Po testu nabídnout první úkol a volitelně další služby.

- [ ] Lze přeskočit, pokračovat po restartu i znovu otevřít bez nainstalovaných skillů.
- [ ] Samostatně zobrazit CLI, Python, projekt, místní konektor, hook, MCP a odeslání zpět. Neověřený stav zůstane viditelný.
- [ ] Ověření patří konkrétnímu prostředí a projektu. Po změně cíle se zneplatní.
- [ ] Uživatel bez Clauda může používat postavu. Síťové sdílení a ovládání plochy jsou ve výchozím stavu vypnuté.

**Stav 30. 12. 2026:** úvodní dotazník i stránka připojení poznají počítač bez WSL a nabídnou instalaci ([WslSetup.cs](../windows/WslSetup.cs)). Stav po krocích ([SetupSteps.cs](../windows/SetupSteps.cs)) odděluje Clauda, Python, konektor, projekt s hookem, odpověď a MCP; ověření patří prostředí a projektu a přežije restart. Po něm jde zadat první úkol, který projekt jen čte. Zbývá zkouška naživo na počítači bez předchozí instalace a ověření odeslání z pultu zpět.

### GH-04 · Najít běžící session · 2–4 dny

Do [pultu](../windows/Sessions.cs) doplnit ruční vyhledání. Využít [kontrolu procesu](../connector/connect.py#L851-L866) a [obnovu](../connector/connect.py#L928-L978). Rozlišit viditelnou session, dostupný terminál a možnost odeslat zprávu.

- [ ] Claude spuštěný před Gothelperem je dohledatelný v podporovaném prostředí. Chybějící hooky mají postup připojení včetně případného restartu.
- [ ] Zachovat dvě session ve stejném projektu i různé účty. Nepřidávat duplicity.
- [ ] Ověřit opakovaně přidělený PID i starší záznam bez procStart. Neověřený proces nesmí získat cizí zadání.
- [ ] Po výpadku WSL lze pokračovat bez ztráty zadání nebo dvojího odeslání.

**Stav 30. 12. 2026:** záznam bez `procStart` platí za živý, jen když pod jeho číslem procesu běží Claude. Zbytek GH-04 čeká.

### GH-05 · Diagnostika prostředí · 1–2 dny

Rozšířit [sken](../windows/ClaudeDiscovery.cs). Zachovat časový rozpočet 25 s a dílčí nálezy. Umožnit ruční cestu k CLI. Kontrolovat pouze prostředí, která uživatel považuje za důvěryhodná.

- [x] Ověřit spustitelnost, odlišit rozbitý symlink, PATH v přihlašovacím shellu, chybějící Python a nepřihlášený účet.
- [x] Windows bez py nabídnou ověřený alternativní příkaz. Vypnutý Docker, chybějící sh a neprověřené cíle mají vlastní vysvětlení.
- [x] Sken nezablokuje GUI, lze jej opakovat bez restartu a výstup neobsahuje přihlašovací údaje.

**Stav 30. 12. 2026:** hotovo v kódu, sken i kontrola před otevřením session sdílejí stejný skript. Ruční cesta k CLI = odkaz v `~/.local/bin/claude`, který najde Abyssa i konektor. Vypnutý Docker, rozbitý odkaz a nvm jsou ověřené jen testem, na cizím počítači ještě ne.

### GH-06 · Sladit návody a CI · 1–2 dny

[Český start](../START-HERE.cs.md), [anglický start](../START-HERE.md), obě README a [release workflow](../.github/workflows/release.yml#L59-L94) počítají s přechodem po zadání jména. Samotný snímek po Enteru nedokládá dokončení čtyř kroků.

- [ ] Aktualizovat obě jazykové verze, obrázky, navigaci a význam přepínače `--bez-skills`.
- [ ] Na čistých Windows projít čtyři kroky s připojením i bez něj. Při chybějícím okně test selže.
- [ ] Zapojit [test dotazníku](../tests/prvni_jmeno_check.py) a [test detekce](../tests/test_claude_discovery.py) s dostupným SDK. Povinné testy nesmějí projít přeskočením.

**Stav 30. 12. 2026:** test dotazníku, stavu připojení a detekce běží v CI na Windows a přeskočením neprojdou. Obrázky a průchod čtyřmi kroky v hotovém ZIPu čekají.

## P1 – před veřejnou betou

| Hotovo | Úkol | Návrh a podmínka přijetí | Dny |
|---|---|---|---|
| ☐ | GH-07 [Windows](../windows/Terminals.cs) | Spustit přes PowerShell bez WSL, potvrdit správný projekt i cestu s mezerami. | 2–3 |
| ☐ | GH-08 [Docker](prvni-nastaveni.md) | Doplnit Compose příklad. Ověřit connector pouze pro čtení, zapisovatelný bridge, GOTHELPER_BRIDGE_DIR, stejného uživatele a trvalý HOME po restartu. | 2–3 |
| ☐ | GH-09 [Diagnostika](../connector/connect.py#L11742) | Zobrazit doctor v GUI, umožnit náhled a anonymizovaný export bez tokenů, promptů a osobních cest. | 1–2 |
| ☐ | GH-10 [Profily](../windows/Projects.cs) | Po restartu obnovit správnou kombinaci projektu, prostředí, účtu a terminálu. | 2 |
| ☐ | GH-11 [Obnova](../windows/Restore.cs) | Restart Windows, WSL i tmux bez ztráty rozpracované práce a duplicit. | 2 |
| ☐ | GH-12 [Instalace](../connector/connect.py#L10962) | Instalovat dvakrát a odinstalovat. Ostatní hooky, skilly a stavový řádek zůstanou funkční. | 1 |
| ☐ | GH-13 [Aktualizace](../windows/Aktualizace.cs) | Ze starší verze ověřit aktualizaci, odmítnutí poškozeného balíčku a návrat. | 1–2 |
| ☐ | GH-14 [Oprávnění](../SECURITY.md) | Ukázat rozsah, stav a možnost odvolání oprávnění. Ověřit účinek po restartu. | 1–2 |
| ☐ | GH-15 [Balíčky](../tools/package_abyssa.py) | Zkontrolovat obě edice, BUILD.txt, licence, soukromá data, dokumentaci a kontrolní součty. | 1 |

**P2 po betě.** Instalace jedním kliknutím, plná správa Docker session, oprava PATH, stabilizace SQLite, statistiky workerů, další postavy a AI nástroje.

## Testovací matice pro nové uživatele

Začít na čistém profilu v prázdném testovacím projektu. Pro aktualizace připravit profil starší verze. Evidovat commit, edici ZIPu, verze Windows, CLI a Pythonu, prostředí, ID testu, výsledek, dobu a anonymizované kroky reprodukce. Zaškrtnout až po ověření konkrétního kandidáta. U skupiny E ověřit před vydáním všechny položky.

### A · První spuštění

- [ ] A01 · P0 · Windows 11 CZ bez Clauda → dokončení a funkční postava
- [ ] A02 · P0 · Windows 11 EN → celý průvodce anglicky
- [ ] A03 · P0 · Windows 10 → aplikace i nastavení dostupné
- [ ] A04 · P0 · Zavření uprostřed → funkční aplikace a možnost návratu
- [ ] A05 · P0 · Změna postavy a barvy → jediný restart a pokračování k připojení
- [ ] A06 · P0 · Cesta s mezerami a diakritikou → funkční instalační příkaz
- [ ] A07 · P0 · Bez administrátorských práv → instalace do uživatelské složky
- [ ] A08 · P1 · Bez internetu → samostatný režim bez zamrznutí
- [ ] A09 · P1 · Měřítko displeje 150–200 % → všechna tlačítka dostupná
- [ ] A10 · P0 · Opětovný start → nastavení zachováno, úvod se neopakuje

### B · Detekce

- [ ] B01 · P0 · Windows claude.exe → správná nativní instalace
- [ ] B02 · P0 · Windows claude.cmd → detekce npm instalace
- [ ] B03 · P0 · WSL Ubuntu 24.04 → správná distribuce i příkaz
- [ ] B04 · P0 · Ubuntu a Debian, Claude pouze v Debianu → výběr Debianu
- [ ] B05 · P0 · NVM → funkční spuštění nebo přesná diagnostika PATH
- [ ] B06 · P0 · Rozbitý symlink → vysvětlení nefunkční instalace
- [ ] B07 · P0 · Claude pouze v Docker Desktop → nález kontejneru a ruční postup
- [ ] B08 · P0 · Docker uvnitř WSL → identifikace distribuce i kontejneru
- [ ] B09 · P1 · Docker vypnutý → rozlišit nedostupnou službu
- [ ] B10 · P1 · Kontejner bez sh → ruční konfigurace
- [ ] B11 · P0 · Chybějící Python → konkrétní návod
- [ ] B12 · P0 · Claude bez přihlášení → výzva k přihlášení
- [ ] B13 · P0 · WSL neodpovídá → časový limit bez blokace GUI

### C · Existující session

- [ ] C01 · P0 · Claude běží před Gothelperem → nález nebo vysvětlení omezení
- [ ] C02 · P0 · Claude běží před instalací hooků → postup připojení a případného restartu
- [ ] C03 · P0 · Dvě session ve stejném projektu → dva rozlišitelné svitky
- [ ] C04 · P0 · Pět souběžných projektů → zprávy vždy správnému cíli
- [ ] C05 · P0 · Dva účty → žádná záměna
- [ ] C06 · P0 · Session čeká na potvrzení → viditelná výzva
- [ ] C07 · P0 · Znovu použitý PID → žádná falešná aktivní session
- [ ] C08 · P1 · Nečinnost 12 hodin → živá session zůstane dostupná
- [ ] C09 · P0 · Restart Gothelperu → žádné duplicity
- [ ] C10 · P0 · Restart WSL → obnova a zachování zadání
- [ ] C11 · P1 · Restart kontejneru → detekce přerušení a postup obnovy

### D · Nové session

- [ ] D01 · P0 · Nový Claude z menu → vybraná složka
- [ ] D02 · P0 · Nový úkol z pultu → správný projekt a jedno předání zadání
- [ ] D03 · P0 · Nový projekt → viditelný dialog důvěry
- [ ] D04 · P0 · Neexistující složka → chyba bez změny cíle
- [ ] D05 · P0 · Chybějící Windows Terminal → návod k opravě
- [ ] D06 · P0 · Chybějící tmux → funkční alternativa nebo vysvětlení
- [ ] D07 · P0 · Zvolen Docker → žádný nechtěný start WSL
- [ ] D08 · P0 · Zvolen Windows → odpovídající postup pro Windows
- [ ] D09 · P0 · Claude se ihned ukončí → chyba a zachované zadání
- [ ] D10 · P1 · Opakované kliknutí → žádná nechtěná duplicita
- [ ] D11 · P0 · Stejná cesta ve dvou distribucích → správná distribuce

### E · Distribuce a aktualizace

- [ ] E01 · Vydání · Čistý veřejný ZIP → bezplatný skin, bez prémiových souborů
- [ ] E02 · Vydání · Čistý oficiální ZIP → Abyssa i její grafika
- [ ] E03 · Vydání · Aktualizace z v0.6.1-alpha → zachované profily, questy a nastavení
- [ ] E04 · Vydání · Poškozený balíček → odmítnutí instalace
- [ ] E05 · Vydání · Selhání aktualizace → návrat funkční verze
- [ ] E06 · Vydání · Dvojí instalace konektoru → žádné duplicitní hooky
- [ ] E07 · Vydání · Odinstalace → zachované cizí hooky a konfigurace
- [ ] E08 · Vydání · Výchozí oprávnění → vypnuté síťové sdílení a ovládání plochy

## Výchozí testy a mezery

Na linuxové kopii 25057ff prošlo 140 ze 142 testů příkazu `python3 -m unittest discover -s tests -p 'test_*.py'`. Přeskočena detekce C# bez .NET SDK a prohlížečové zrcadlení. Samostatně prošly skripty v [tests](../tests/) pro spouštěč, důvěru složce, doctor, pokračování, převzetí, živé svitky, základ repozitáře a aktualizaci konektoru.

Bez Windows, WSL a příslušného překladače nebylo možné ověřit dotazník, nastavení, start aplikace ani tmux. Reálné přihlášené session a obě edice ZIPu vyžadují pilot. Výsledek CI této revize se nepodařilo potvrdit.

## Postup vydání

1. **v0.7.0-alpha** – GH-01, GH-02, GH-03 a GH-05. Odhad 6–10 člověkodnů.
2. **v0.7.1-alpha** – GH-04, GH-06 a regresní matice. Odhad 3–6 člověkodnů.
3. **Pilot** – 6–10 nových uživatelů během 5–7 kalendářních dní. Zahrnout nativní Windows, více distribucí WSL a Claude pouze v Dockeru uvnitř WSL. Použít ručně sestavený artefakt bez nového tagu.
4. **v0.8.0-beta** – dokončit P1, vyřešit chyby pilotu a zopakovat dotčené scénáře. Odhad P1 podle tabulky 13–18 člověkodnů před opravami z pilotu.
5. **v0.9.0-rc** – ověřit kompatibilitu, aktualizaci, odinstalaci a návrat. Vyhradit 3–5 dní na stabilizaci.
6. **v1.0.0** – po vyhodnocení kandidáta a zveřejnění podporovaných verzí a omezení.

Před distribucí projít [pilot a podpis vydání](pilot-vydani.md) a aktualizovat staré položky o otevření repozitáře, licencích a anglických návodech. [GitHub workflow](../.github/workflows/release.yml#L56) sestavuje veřejnou variantu s Hřbetníkem. [Oficiální varianta](../README.md#free-vs-official-build) přidává Abyssu. Rozdíl uvést před stažením. Podpis aktualizace a podpis EXE kontrolovat odděleně.

### Podmínky veřejné bety

- [ ] Dokončené P0 a P1, úspěšné scénáře P0 i skupina E na kandidátovi, žádný přeskočený povinný test.
- [ ] Alespoň 6 nových testerů. Nejméně 90 % dokončí podporované připojení bez pomoci vývojáře. Při 6–9 testerech musí uspět všichni.
- [ ] Medián od prvního spuštění k ověřené zprávě pod 5 minut u funkčního přihlášeného Clauda ve WSL.
- [ ] Žádná záměna projektu nebo účtu, žádné tiché selhání startu ani ztracené zadání.
- [ ] Samostatně ověřené obě edice, aktualizace, návrat, odinstalace a výchozí soukromí.
- [ ] Zveřejněné testované verze a omezení Windows a Dockeru. Výsledky pilotu dohledatelné podle commitu.
