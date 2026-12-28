[English](en/messages.md) · **Čeština**

# Okno Komunikace

Nové zprávy ze Slacku (přímé zprávy, skupiny, kanály), z Gmailu a z jakékoli schránky přes IMAP na jednom místě. U každé zprávy jsou tři akce:
**Otevřít** vede rovnou do kanálu nebo vlákna. **Navrhnout** nechá Clauda napsat návrh odpovědi a nic neodešle.
**Odeslat…** se ptá dvakrát: nejdřív ukáže, kam a co odejde, a pošle se teprve po „Ano, odeslat“.

Otevírá se z pultu (tlačítko „✉ Komunikace · N nových“) nebo z nabídky Abyssy „Komunikace – nové zprávy…“.
Ve velínu může tlačítko viset uprostřed pod terminálem (výchozí), v pravém sloupci pod trasou nebo v levém nad svitky:
pravý klik na tlačítko → Místo ve velínu, nebo ručně řádek `komunikace = pult | vpravo | vlevo` ve `velin.txt`.

## Nový mail (Gmail a schránky IMAP)

Kromě odpovědí jde napsat i **nový mail** (nové vlákno, libovolný adresát) z kterékoli zapnuté a přihlášené schránky
(`gmail:<jméno>`, `imap:<jméno>`). Musí být zapnutý režim `mode = send`. Nové přihlášení není potřeba, stačí
dosavadní oprávnění `gmail.send`.

- **Z okna:** tlačítko **Nový mail…** otevře formulář: schránka, Komu, Kopie (nepovinné), Předmět, text. Adresy se oddělují
  čárkou, např. `Jana Nová <jana@firma.cz>, petr@firma.cz`. **Odeslat…** ukáže celý mail. Pošle se teprve po „Ano, odeslat“.
- **Návrh od Clauda:** session může mail jen *navrhnout* nástrojem `mail_new`, sama ho poslat nemůže. Abyssa ukáže
  kartu (v pultu nebo velkou kartu u Abyssy) se schránkou, adresáty, předmětem a celým textem. Volby jsou **Odeslat**
  a **Zamítnout**. Přes **Napsat jinak…** napíšeš Claudovi vlastními slovy, co má změnit, a nic se neodešle. Po „Odeslat“
  mail pošle Abyssa, ne session, a Claude se dozví, jestli odešel. Karta platí 30 minut, pak zmizí a nic se neodešle.

## Pošta pro session: hledat, číst, odpovědět (17. 12. 2026)

Session Clauda pracuje se všemi zapnutými schránkami (Gmail i IMAP) najednou, například s osobní i s firemní. Konektor
claude.ai umí jen jeden účet. Tady se použije stávající přihlášení Komunikace, nové přihlášení ani oprávnění nejsou potřeba.

- `mail_search`: hledá stejným zápisem jako Gmail (`from:`, `subject:`, `newer_than:7d`, `in:sent`…) a vrátí ID
  zpráv. Parametr `account` vybírá schránku: `gmail:firma`, `firma`, e-mail účtu nebo jeho odesílací adresu (alias
  z Gmailu „Odeslat jako“, např. firemní adresa vedená pod gmailovým účtem).
- `mail_read`: přečte celé vlákno (text, přílohy jen jménem, odkaz do Gmailu). Nic neoznačí jako přečtené.
- `mail_new` s `reply_to` (ID zprávy): odpověď do existujícího vlákna. Předmět se doplní na „Re: …“ a hlavičky
  vlákna se berou z Gmailu. Když je `source` alias, odejde mail z této adresy (ověří se v Gmailu před odesláním).
  Karta ukáže i „Od“ a na co se odpovídá. Odesílá se dál jen po kliknutí na „Odeslat“.

Potřebuje `mode = read` (hledat, číst) nebo `send` (i odpovídat). Do záznamu jde jen akce (`mail-search`, `mail-read`,
`reply-mail`), schránka a počet, nikdy dotaz, adresy ani text. Koncepty v Gmailu se nezakládají: chtěly by oprávnění
`gmail.compose` a nové přihlášení obou schránek. Konceptem je karta, kterou jde zamítnout nebo poslat zpět k úpravě.

Pojistky: adresa, která nevypadá jako e-mail, celou žádost zastaví. Odejde nejvýš 20 adresátů. Při chybě se odeslání
neopakuje. Do záznamu se zapíše jen akce (`new-mail`), schránka a počet znaků, nikdy adresy, předmět ani text.

## Jak to funguje

| Část | Kde | Co dělá |
|---|---|---|
| Zdroje | `connector/messages.py` (`SlackSource`, `GmailSource`, `ImapSource`) | stahují zprávy přímo přes API služby nebo IMAP, bez AI |
| Stažení | Abyssa každých `interval` minut spustí `connect.py messages fetch` | výsledek zapíše do `messages.json` v mostu |
| Okno | `windows/Messages.cs` | čte `messages.json` a kreslí karty |
| Návrh | `connect.py messages draft <id>` | vlákno pošle Claudovi bez nástrojů (model `draft.model`) |
| Odeslání | `connect.py messages send <id>` | jen v režimu `send`, jen s potvrzením a jen na zprávu, která je v seznamu |
| Nový mail | `connect.py messages new-mail <id>` | jen poštovní schránky, jen v režimu `send`, jen s potvrzením; spouští ho Abyssa po kliknutí |

Kam se odpověď pošle, se bere vždy ze stažené zprávy, nikdy ze žádosti okna. Podstrčit jiný kanál tedy nejde.

Proč vlastní přístup k API, a ne konektory claude.ai: konektory fungují jen uvnitř session Clauda a patří k jednomu
účtu. Pravidelné stahování přes session by stálo tokeny a bylo pomalé. Odeslání by navíc záviselo na tom, že model
přesně dodrží pokyn. Přímé API nic nestojí, je rychlé a odešle přesně ten text. Claude se použije jen na návrh odpovědi.

## Nastavení: `komunikace.txt` vedle mostu (`%LOCALAPPDATA%\Gothelper\`)

Soubor se založí při prvním otevření okna. Výchozí stav je **vypnuto**. Otevřeš ho v okně tlačítkem „Nastavení“.

- `mode = off | read | send`: vypnuto / jen čtení / čtení a odpovědi (každou potvrzuješ na kartě)
- `sources = slack, gmail, imap:<jméno>`: zapnuté zdroje
- `interval = 3`: po kolika minutách se stahuje
- `limit = 60`: kolik zpráv okno drží
- `slack.scope = dm | all`: jen přímé a skupinové zprávy, nebo i kanály, kde jsi členem
- `slack.channels = 40`: kolik kanálů se přečte za jedno kolo (limity Slacku); zbytek přijde na řadu v dalším kole
- `gmail.query = is:unread in:inbox`: co se v Gmailu počítá jako nové (běžné hledání Gmailu)
- víc schránek Gmail: v `sources` místo `gmail` napiš `gmail:<jméno>` za každou (např. `sources = slack, gmail:osobni, gmail:firma`)
  a každou přihlas zvlášť. Vlastní hledání dostane řádkem `gmail.<jméno>.query`, např. `gmail.firma.query = label:prace is:unread`;
  bez něj platí `gmail.query`. Odpověď vždy odejde ze schránky, do které zpráva přišla.
- `imap.query` a `imap.<jméno>.query`: totéž pro schránky IMAP (výchozí `is:unread in:inbox`), stejný zápis jako u Gmailu
- `draft.model = haiku`: model pro návrh odpovědi

Záznam akcí je v `komunikace-log.tsv` (čas, akce, zdroj, ID kanálu, počet). Text zpráv ani jména se do něj nezapisují.
Skryté zprávy jsou v `komunikace-skryto.txt`.

## Přihlášení (jednou, v terminálu WSL)

Tokeny se zadávají skrytě v terminálu a ukládají se do `~/.gothelper/secrets/<zdroj>.json` s právy 600. Nikdy je
nepiš do chatu s Claudem ani do profilu.

### Slack

1. Na https://api.slack.com/apps zvol **Create New App → From scratch** a vyber svůj workspace.
2. Otevři **OAuth & Permissions → User Token Scopes** a přidej: `channels:history groups:history im:history mpim:history
   channels:read groups:read im:read mpim:read users:read chat:write`.
3. Dej **Install to Workspace**. Pokud workspace vyžaduje schválení aplikací, schválí ji správce.
4. Spusť `python3 ~/.gothelper/connect.py messages login slack` a vlož **User OAuth Token** (`xoxp-…`).

Zprávy se odesílají pod tvým jménem, stejně jako bys je napsal v aplikaci.

### Gmail

1. V Google Cloud Console založ projekt a zapni **Gmail API**.
2. Na **OAuth consent screen** zvol typ *Internal* (Google Workspace), nebo *External* a sebe přidej jako testovacího
   uživatele.
3. V **Credentials → Create credentials → OAuth client ID** zvol typ **Desktop app**.
4. Spusť `python3 ~/.gothelper/connect.py messages login gmail` a zadej Client ID a Client secret. Otevři vypsanou adresu
   a povol přístup. Žádá se jen o čtení (`gmail.readonly`) a odesílání (`gmail.send`), bez mazání a úprav.
5. Další schránka: `python3 ~/.gothelper/connect.py messages login gmail:<jméno>` (stejné Client ID a secret, v prohlížeči
   vyber druhý účet). U typu *External* přidej mezi testovací uživatele každou schránku.
6. Typ *External* ve stavu *Testing* vydává přihlášení jen na 7 dní. Aby se nemuselo přihlašovat každý týden, přepni
   v **OAuth consent screen → Publishing status** na *In production*. Aplikaci pro vlastní potřebu Google neověřuje;
   při přihlášení jen ukáže varování „Google tuto aplikaci neověřil“ → *Pokročilé* → *Přejít na …*.

### Jiná schránka (IMAP): vlastní doména, hosting, Seznam…

Funguje s každou poštou, která má IMAP a SMTP a přihlašuje se jménem a heslem.

1. Spusť `python3 ~/.gothelper/connect.py messages login imap:<jméno>` (jméno si zvol, např. `imap:web`; malá písmena bez diakritiky).
2. Zadej adresu a heslo. Servery se nabídnou jako `mail.<doména>`; Enter je potvrdí, nebo napiš jiné. SMTP je na portu 465,
   jinak zadej 587. Heslo se při psaní neukazuje.
3. Přihlášení se hned vyzkouší (čtení i odesílání, nic se nepošle). Když nevyjde, nic se neuloží a uvidíš důvod.
4. V `komunikace.txt` přidej zdroj: `sources = gmail, imap:web`.

Co je dobré vědět:

- Abyssa ve schránce nic nemění ani neoznačuje jako přečtené. Jediný zápis je kopie odeslaného mailu do Odeslaných.
- Hledání má stejný zápis jako Gmail (`from:`, `to:`, `subject:`, `is:unread`, `in:sent`, `newer_than:7d`, `after:2026/12/01`,
  `has:attachment`, `-` = kromě). `OR` a závorky IMAP neumí a Abyssa to řekne. Koš, spam a koncepty se prohledají jen přes `in:`.
- Odpověď z okna jde na adresu, kterou karta ukazuje. Má-li mail vyplněné „Odpovědět na“ (kontaktní formuláře), je to ta.
- **Otevřít** vede do webové pošty Roundcube, když ji přihlášení najde na stejném serveru. Jinak odkaz není.
- Odesílat jde jen z adresy schránky, ne z aliasů.
- Když se mail odešle, ale kopie do Odeslaných se neuloží, je to v záznamu jako `sent-copy-error`. Mail neposílej znovu.
- Přístup zrušíš smazáním `~/.gothelper/secrets/imap-<jméno>.json` a zdroje z `komunikace.txt`. Heslo je v tom souboru čitelné
  (práva 600, jen pro tebe), proto pro schránku použij vlastní heslo, které nemáš jinde.

## Známá omezení

- Slack: odpovědi uvnitř vláken se ukážou, jen když jsou poslané i do kanálu. Veřejné API Slacku nemá přehled
  „nepřečtená vlákna“. Přímé a skupinové zprávy chodí celé.
- Slack: zpráva zmizí, až ji přečteš ve Slacku, nebo když ji tady skryješ. Odpověď z okna ji skryje sama.
- Gmail i IMAP: odpověď z okna jde jen odesílateli poslední stažené zprávy (žádné „odpovědět všem“).

## Další kanál (Teams…)

Do `messages.py` přidej třídu s metodami `fetch(state)`, `thread(reply)`, `send(reply, text)` a `login()`, která vrací
zprávy přes `item(...)`, a zapiš ji do `SOURCES`. Okno ji ukáže samo.
