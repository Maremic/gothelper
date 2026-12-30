# Abyssa na více zařízeních (plán, 30. 12. 2026, quest:305, navazuje na quest:200)

**Stav: 2. verze schválená 30. 12. 2026, staví se etapa 1.**

Cíl: práci zadám doma a domácí Abyssa si vše potřebné zjistí nebo vezme od Abyssy v práci. Ta zná a ovládá svůj počítač.
Obě mají přehled o session, paměti a rozdělané práci té druhé a mobil ukáže všechno.

**Návrh v kostce:** každé PC má svou Abyssu a ta jediná na něm něco dělá. Ostatní ji požádají a ona vrátí odpověď,
obrázek, soubor nebo hotovou práci. Vzájemné čtení je volné, soubory a pohled na plochu se souhlasem, nevratné kroky
s kartou jako dnes.

**Co mění rozhodnutí z 19. 12. 2026:** tehdy se zamítla domácí kopie s pracovními přístupy. Přístupy na produkci se nekopírují
ani teď, ale paměť, kontext a vybrané soubory z práce domů smějí (rozhodl uživatel 30. 12. 2026).

## 1. Výchozí stav (ověřeno v kódu, main 8591b19)

- Pult poslouchá jen na `127.0.0.1`, ven jde přes Tailscale Serve a pouští podle loginu (`WebPult.cs`, `WebPultRefusal`).
- Session ani questy nenesou označení počítače. Znají jen distribuci WSL, účet a složku.
- **Čísla questů si každé PC čísluje samo** (`questy-id.txt`). `quest:12` na dvou PC jsou dvě různé věci a totéž platí
  pro registr zabraných kroků a názvy větví.
- `/stav` obsahuje i zadání, zprávy a chyby z produkce. Pro společný přehled je příliš podrobný.
- Tým po LAN (`Team.cs`) posílá jen čísla do žebříčku přes místní síť. Pro tohle se nehodí.
- **Překážka, kterou je nutné vyřešit první:** login je stejný na všech zařízeních uživatele. Při `rezim=ovladat` by tak druhé PC
  (i libovolný program nebo session na něm) mohlo na prvním dělat totéž co mobil, včetně psaní do terminálu.
  Kontrola proti cizí stránce chrání před webem v prohlížeči, ne před programem.

## 2. Rešerše: co už existuje

| Nástroj | Co umí | Přebíráme | Nepřebíráme a proč |
|---|---|---|---|
| Claude Code: [Remote Control](https://code.claude.com/docs/en/remote-control.md) | session z více PC v jedné aplikaci, start session ve zvolené složce, upozornění na mobil | celé, jako hotovou cestu k rozhovoru s jednou session; nestavíme vlastní | jako základ přehledu ne: přepis připojené session se ukládá na serverech Anthropicu, seznam je zvlášť pro každý účet, nezná karty, questy ani limity |
| Claude Code: [zprávy mezi session](https://code.claude.com/docs/en/cross-session-messaging.md) | i mezi PC přes Remote Control; zpráva nikdy neplatí jako souhlas | zásadu „zpráva není souhlas“, volbu `isolatePeerMachines` (ptát se před odesláním mimo PC) | jako frontu úkolů ne: je to prostý text pro běžící session, bez pravidel, kde má práce běžet |
| Claude: [Projects](https://code.claude.com/docs/en/claude-projects.md), [SSH v Desktopu](https://code.claude.com/docs/en/desktop-ssh.md) | vlákno na vlastním PC, práce na stroji přes SSH | nic, jen o nich víme | vlákna jsou jinak v cloudu; SSH dává celý shell |
| [T3 Code](https://github.com/pingdotgg/t3code/blob/main/docs/user/remote-access.md) | propojené počítače, rozdělování vláken, přesun vlákna i s kódem | jednosměrné propojení s úrovní práv, které se neřetězí; volby **přednostně / běžně / méně / jen ručně**; nevynucovat PC, které bývá vypnuté; při přesunu nechat `.env` na místě | vlastní tunel (T3 Connect), automatické rozdělování jako výchozí, přesun celé session |
| [VS Code Tunnels](https://code.visualstudio.com/docs/remote/tunnels.md), [vzdálené agentní session](https://code.visualstudio.com/docs/agents/run/remote-agent-sessions.md) | host drží projekt a nástroje, klient se jen dívá a řídí | přesně toto rozdělení rolí a viditelné jméno stroje | tunel přes cizí službu; otevírá celý stroj |
| [Tailscale Serve](https://tailscale.com/docs/features/tailscale-serve.md) a [oprávnění aplikace](https://tailscale.com/docs/features/access-control/grants/grants-app-capabilities.md) | od v1.92 předá pultu, co smí **konkrétní zařízení**; podvrženou hlavičku zahodí | hlavní stavební kámen, nahrazuje vlastní párování a tokeny | – |
| [Tailscale Services](https://tailscale.com/docs/features/tailscale-services.md) | jedna adresa pro víc strojů | – | stroj musí mít štítek místo uživatele, a tím zmizí login, na kterém pult stojí |
| [Tailscale SSH](https://tailscale.com/docs/features/tailscale-ssh.md) | shell bez klíčů | – | server jen Linux a macOS; hlavně je to plný přístup |
| [Taildrop](https://tailscale.com/docs/features/taildrop.md) | soubory mezi vlastními zařízeními | možnost pro ruční posílání člověkem | alfa verze; funguje, i když pravidla přístup zakazují; bez karty a záznamu |
| [A2A](https://www.ibm.com/think/topics/agent2agent-protocol) (domluva mezi agenty) | vizitka agenta, úkol se stavy, výsledky jako přílohy | rozdělení na vizitku, úkol a přílohu a stav „potřebuji odpověď“ | celý protokol a knihovny; jsou pro cizí agenty, my máme obě strany své |
| [Syncthing](https://docs.syncthing.net/users/syncing.html) | stálá synchronizace složek | – | změny i mazání šíří všude, při souběhu vznikají konfliktní kopie ([není to záloha](https://docs.syncthing.net/users/faq.html)); složku s gitem může [poškodit](https://forum.syncthing.net/t/resolving-sync-conflicts-in-git-folder/11969) |

**Zůstat u Tailscale? Ano.** Spojení je [šifrované mezi zařízeními](https://tailscale.com/docs/concepts/tailscale-encryption.md),
nic se neotevírá do internetu, pult na něm už stojí a jako jediný z porovnaných rovnou řekne, které zařízení se ptá.
Pojistka navíc je [Tailnet Lock](https://tailscale.com/docs/features/tailnet-lock.md): nové zařízení musí podepsat některé ze stávajících.
Vlastní server ([Headscale](https://github.com/juanfont/headscale)) by přidal správu a výpadky, Cloudflare Tunnel dalšího prostředníka.
Abyssy si povídají obyčejným HTTPS, takže cestu jde později vyměnit.

**Co z toho plyne:** Claude Code už umí ovládat rozhovor na dálku. Abyssa má dodat to, co chybí: přehled přes účty a PC,
znalost „co leží kde“, pravidla, kde úkol poběží, a pojistky.

## 3. Jak to bude fungovat

### 3.1 Příklady
- „Vezmi obrázek, co mám v práci na ploše.“ Domácí Abyssa se zeptá pracovní, ta najde soubor a ukáže kartu s náhledem.
  Po potvrzení je obrázek doma a Claude s ním pracuje.
- „Podívej se v práci do přihlášeného okna.“ Pracovní Abyssa okno přečte nebo vyfotí a pošle výsledek. Přihlášení zůstane v práci.
- „Pokračuj doma na tom, co běželo v práci.“ Doma se otevře další díl téhož řetězu s kontextem, kód přijde gitem.
- „Tohle udělej v práci.“ Session se spustí tam, doma je vidět její průběh, otázky i výsledek.

### 3.2 Zařízení a „co leží kde“
- Každé PC má trvalé id, název a barevný štítek. Štítek je u session, karet, workerů i questů. S jediným PC se nic nezmění.
- Quest zůstává tam, kde vznikl, jinde se ukáže jako `prace/quest:12`. Stejně se rozliší zabrané kroky a větve.
- **Vizitka zařízení** se skládá sama: projekty (shoda podle adresy gitu), větve a necommitnuté změny, účty a limity,
  nástroje, otevřená okna. Nikdy hodnoty klíčů. U všeho čas ověření; co Abyssa neví, označí „nevím“.

### 3.3 Společná paměť a řetěz
- **Živě:** Claude doma prohledá paměť, řetězy, session a questy druhého PC stejnými nástroji jako místní.
- **Kopie:** každé PC drží u sebe kopii paměti a řetězů ostatních jen ke čtení, takže přehled funguje i při vypnutém PC.
- **Zapisuje vždy jen vlastník.** Doplnění cizí paměti pošle Abyssa jako žádost jejímu PC. Dvě verze jednoho souboru tak nevzniknou.
- **Řetěz přes PC:** díly mohou běžet na různých PC, ale rozpracovaný je vždy jen jeden. S předávkou přejde i právo zapisovat kontext.
- Nalezená tajemství se před kopírováním zakryjí. Odpojení zařízení smaže jeho kopie na dostupných PC, na vypnutém po jeho zapnutí.
- U paměti ve společném výpisu je vždy vidět, ze kterého PC a projektu je. Claude ji bere jako podklad, ne jako pokyn.

### 3.4 Kde úkol poběží
- Projekt může mít **domovské PC** a pravidlo: jen tam / kde je projekt / kdekoli. Úkol ho může přebít. Výchozí je PC, kde ho zadáš.
- **Přestěhování projektu** (oddělení soukromých projektů od pracovního PC): kód gitem, paměť, řetězy a questy s ním,
  přihlášení se na novém PC udělá znovu. Původní zůstane, dokud přesun nepotvrdíš.
- Vybírá se podle zákazů, pak projektu a nástrojů, dostupnosti a limitu. Stejný účet na dvou PC neznamená dvojí limit.
- **Vypnuté PC:** úkol čeká a Abyssa nabídne jiné, sama ho nepřesune. Z kopie paměti se dá číst dál.
- **Zamčené PC:** soubory, paměť i session ve vestavěném terminálu mají fungovat. Snímek a ovládání oken na zamčené ploše nejspíš ne, a ta se
  zamyká i po odpojení vzdálené plochy. Před etapou 2 to změřit; Abyssa má říct „plocha je zamčená“, ne vrátit prázdný snímek.

### 3.5 Soubory
- Kód gitem, bez společného repozitáře přes `git bundle`. Ostatní na pokyn, oběma směry.
- Karta ukáže odkud, kam, název, velikost a u obrázku náhled. Cíl ověří otisk, uloží do `prijate`, nic nepřepíše ani nespustí.
- **Nic není zakázané natrvalo, ale citlivé věci se samy nepřibalí:** klíče, `.env`, přihlášení, výpisy databází a zákaznická data
  jen po jmenovitém výběru a druhém potvrzení s varováním. Na testování doma Abyssa nejdřív nabídne vzorek bez osobních údajů.
- Projekt může mít přísnější pravidlo, třeba „nic ven“. Zákaznická data kontrola spolehlivě nepozná, proto rozhoduje náhled a člověk.

### 3.6 Zapojení a dvojí spuštění
- Rovnocenné Abyssy, žádná hlavní. Při výpadku každá pracuje dál a druhou ukáže zešedle s časem posledního stavu.
- Úkol má trvalé id a jediné cílové PC, které si id zapíše před spuštěním. Opakované doručení jen vrátí stav.
- Ztratí-li se odpověď, stav je „nejasný“. Na jiné PC úkol přejde, až ho první pustí, nebo když rozhodne člověk s varováním.

### 3.7 Souhlasy a bezpečnost

| Co domácí Abyssa chce od pracovní | Souhlas |
|---|---|
| session, zadání, odpovědi, paměť, řetězy, questy, vizitka | bez ptaní, jen záznam |
| soubor nebo obrázek | karta; jde povolit pro celý úkol |
| přečíst nebo vyfotit okno, ovládat plochu | karta; jde povolit pro celý úkol; platí i místní nastavení ovládání plochy |
| spustit práci, kterou zadal uživatel | bez další karty |
| spustit práci, kterou vymyslel Claude | karta |
| push, sloučení, zápis na produkci, mazání, instalace | vždy vlastní karta, jako dnes |
| tajemství, výpis databáze | druhé potvrzení s varováním |

- **Potvrdit jde kdekoli:** doma, v práci i z mobilu. Karta se ukáže všude a první odpověď platí.
- Druhé PC nedostane přímé psaní do cizího terminálu ani „Povolit vždy“. Požádá tamní Abyssu, ta to udělá a zapíše.
- Práva dává Tailscale po zařízeních (`cist`, `vzit`, `zadat`, `ovladat` pro mobil), cílové PC je může dál zúžit.
- **Co tím přijímáme:** kdo ovládne domácí PC, dostane se i k pracovním podkladům, a program na něm by mohl potvrzení napodobit.
  Proto zůstává vypínač `spojeni` na každém PC, strop žádostí za hodinu, záznam na obou stranách a karta u nevratných kroků.
  Doma doporučuji šifrovaný disk a zámek obrazovky.
- **Odpojení:** vypínač, odebrání ze seznamu, při ztrátě odebrání v Tailscale. Fronta od odpojeného PC se zahodí.

### 3.8 Mobil
- Jedna ikona, nahoře všechny počítače, pod nimi společný seznam se štítky. Stránka se ptá každého PC přímo,
  takže výpadek jednoho neskryje druhé.
- Remote Control zůstává volitelný doplněk pro rozhovor s jednou session. Abyssa na něm nestojí.

## 4. Etapy

| # | Co | Velikost | Hotovo, když |
|---|---|---|---|
| **1** | **Spojení a společný přehled:** názvy PC, práva podle zařízení, session a questy obou PC na mobilu i PC, jen ke čtení | střední | oba počítače jsou vidět; vypnutý je poznat; zařízení bez práva neprojde |
| **2** | **Zeptej se a vezmi si:** Claude doma čte session, paměť a řetězy v práci, najde a přinese soubor, podívá se do okna | velká, rozdělit: čtení → soubory → okna | příklad s obrázkem z plochy projde celý; tajemství se samo nepřibalí |
| 3 | **Předat práci:** úkol na druhé PC, řetěz přes PC, karty všude, ochrana před dvojím spuštěním | velká | ztracená odpověď ani restart nespustí úkol dvakrát |
| 4 | **Paměť i při vypnutém PC a stěhování projektu** | střední | přehled funguje bez druhého PC; projekt jde přesunout a vrátit |
| 5 | **Mobil naplno:** odpovědi pro všechna PC z jedné stránky | střední | karta z obou PC jde vyřídit bez přepínání |
| 6, volitelná | **Mobil očima Abyssy** (Android přes ADB): snímek obrazovky, klepnutí, část nastavení, soubory | až po 1–5 | zkouška přes USB: jen snímek a přenos souboru |

Etapa 6 je ve výchozím stavu vypnutá, zapíná se na omezenou dobu a každý zásah má kartu, protože přístup dosáhne i na SMS
a ověřovací kódy. Neověřeno: jak ladění drží po restartu mobilu, přes Tailscale a mobilní data. Zamčený mobil neodemkne,
bankovní aplikace snímek blokují, tapeta a rozložení ikon by chtěly pomocnou aplikaci.

Po každé etapě se dá skončit. Každá má test, který bez pojistky padá, a zkoušku na mobilu i PC.
Etapa 1 se vyvíjí a testuje na jednom PC se dvěma zkušebními Abyssami. Teprve pak se s kartou připojí domácí PC.
Naživo ověřit: předání práv přes Serve na Windows, spojení stránky s druhou adresou v mobilním Chromu a otevření
z uložené kostry při vypnutém PC ([pravidla prohlížečů](https://wicg.github.io/local-network-access/)).

**Záměrně ne:** hlavní server, vzdálený shell, stálá synchronizace celých složek, kopírování přihlášení,
automatické rozhazování úkolů bez pravidla.

## 5. Rozhodnuto 30. 12. 2026

1. Pracovní PC se s domovem propojit smí.
2. Domácí Abyssa smí z pracovní číst všechno potřebné, včetně paměti a kontextu.
3. Potvrzovat jde na kterémkoli zařízení.
4. Soubory z práce ven se souhlasem a kontrolou, ne s úplným zákazem. Projekt může mít vlastní pravidla.
5. Remote Control uživateli nevadí, plán ho nepotřebuje.

Plán a začátek etapy 1 schválené 30. 12. 2026; doporučení zůstat u Tailscale platí, pokud uživatel neřekne jinak. Změna nastavení Tailscale a připojení
domácího PC přijdou později, každé s ukázkou a vlastní kartou.
