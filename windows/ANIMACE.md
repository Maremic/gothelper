# Obrázky, které Abyssa umí použít

Stav 7. 12. 2026: Abyssa má všechny obrázky z tabulek níž. **Co zbývá dogenerovat (skiny, Čarodějnice, pult pro skiny):
`docs/obrazky-dogenerovat.md`.** Popisy „zatím kreslené kódem“ u jednotlivých sekcí jsou z doby, kdy obrázek chyběl.

**Kam s nimi:** PNG pod názvem z tabulky vlož do `%LOCALAPPDATA%\Gothelper\obrazky` (v nabídce Abyssy
„Složka na nové obrázky“). Abyssa se do pár sekund sama restartuje a obrázek použije; složka přežije nové verze.
Bílé nebo „šachovnicové“ pozadí z ChatGPT odstraní sama, velký obrázek (1024 px) zmenší hladce. Stejný název
přepíše i dodaný obrázek (`working.png`, `held.png`).

Kód je hotový: když soubor leží vedle `Abyssa.exe`, Abyssa ho použije sama. Dokud chybí, sedí u notebooku
(`working.png`) a pod ní je krátký popisek („čte · wt-hledani“). Švestková paleta se přepočítá automaticky,
kreslí se jen zelená verze.

**Společné pro všechny:** PNG s průhledností, bez poloprůhledného světlého lemu (čistý pixel art), stejná velikost
a měřítko pixelu jako `working.png` (310 × 349 px), postava ve stejném místě rámu (kotva = spodní střed, nohy/sukně
na spodním okraji), aby přepnutí pózy necukalo. Prázdné okraje nevadí, Abyssa je ořízne. Jeden snímek stačí.

## Póza podle toho, co dělá Claude

| Soubor | Kdy | Co na obrázku |
| --- | --- | --- |
| `claude-read.png` | čte soubory, hledá v kódu | listuje grimoárem / rozvinuje svitek |
| `claude-write.png` | píše kód | píše brkem, kapka inkoustu |
| `claude-run.png` | spouští příkaz (testy, skripty) | míchá kotlík |
| `claude-push.png` | `git push` | pečetí dopis voskem, havran |
| `claude-web.png` | hledá na webu | hledí do křišťálové koule |
| `claude-agent.png` | pouští pomocného agenta | vypouští malou chobotničku |
| `claude-waiting.png` | čeká na povolení / odpověď | natahuje ruku s klíčem, dívá se na diváka |
| `claude-think.png` | přemýšlí (po zadání, mezi kroky) | ruka u brady / klobouk nakloněný |
| `claude-tool.png` | jiný nástroj (PhpStorm, prohlížeč…) | drží lucernu nebo neutrální póza |

Vpravo nahoře u notebooku zůstává odznak s počtem běžících session (při čekání „?“), na obrázku tam nechat volné místo
cca 50 × 30 px. Dole uprostřed je popisek, spodních ~40 px nemá nést důležitý detail.

## Svitky session v chapadlech

Každá otevřená session Clauda visí vedle Abyssy jako svitek (složka, při najetí stav a začátek posledního zadání,
klik = přepnout na terminál). Zatím je to jednoduchý pergamenový proužek kreslený kódem.

| Soubor | Kdy | Co na obrázku |
| --- | --- | --- |
| `session-scroll.png` | pozadí jednoho svitku | rozvinutý pergamen, vlevo konec chapadla, které ho drží; roztahuje se do šířky (cca 180–280 × 26–90 px), obrázek se roztáhne celý, proto bez detailů, které by roztažení pokřivilo |

Text je tmavě zelený, pozadí tedy světlé. Barevná tečka stavu (zelená pracuje, oranžová čeká, šedá hotovo) je vlevo,
nech tam 14 px volného místa.

## Předat a navázat

Zatím jen bublina („Píšu předávku…“, „Otevírám novou session…“). Až budou obrázky, použijí se místo bubliny.

| Soubor | Kdy | Co na obrázku |
| --- | --- | --- |
| `handoff-bottle.png` | kopie session píše předávku | Abyssa sbaluje svitek do lahve (stejný rám jako `working.png`, 310 × 349 px) |
| `handoff-octopus.png` | otevírá se nová session | malá chobotnička s lahví odplouvá (cca 96 × 96 px, kotva spodní střed, průhledné pozadí) |

## Rámeček kolem terminálu Clauda

Zatím jemný tenký tmavě zelený rámeček (záře podle stavu) a štítek s názvem session kreslené kódem. Volitelně:

| Soubor | Kdy | Co na obrázku |
| --- | --- | --- |
| `terminal-corner.png` | rohy rámečku terminálu | konec chapadla, které objímá levý horní roh okna (ostatní rohy se zrcadlí), cca 96 × 96 px, průhledné pozadí, decentní – nemá přebít Abyssu |

## Skiny – jiná postava (od 4. 12. 2026)

Nabídka **Vzhled → Postava (skin)** přepne Abyssu na jinou postavu (výběr v `vybrany-skin.txt`, Abyssa se restartuje).
Skin = složka `skins/<id>/` vedle programu nebo `%LOCALAPPDATA%\Gothelper\obrazky\skins\<id>\` (vlastní mají přednost).
Obrázky se jmenují **stejně jako u Abyssy** (tabulky v tomto souboru), `abyssa.png` = postava v klidu. Velikost je jedno:
Abyssa obrázek ořízne a vloží do svého rámu (nohy dole uprostřed), malý pixel art zvětší ostře. Co skin nemá, nahradí
`nahradnik` ze `skin.txt` – pózy se smějí opakovat. Popis `skin.txt` (vzor `skins/rytir/skin.txt`): název, licence,
slot = soubor(y), `prebarvovat`, `znak` (místo 🐙 u terminálu), `barva.<klíč>` (jako barvy.txt), `hlaska.napij-se`.
Cizí postava nemá Abyssino oko, ohýbání chapadel, vape ani vykukující klobouk (bez vlastního `peek-hat.png`).
Co pro který skin dogenerovat a jak (měřítko, `skin.txt`): `docs/obrazky-dogenerovat.md`.

## Easter eggy (skins)

Složka `skins/<název>/` (vedle `windows/`, nebo `%LOCALAPPDATA%\Gothelper\obrazky\skins\<název>\`) může obsahovat
stejně pojmenované pracovní pózy (`claude-read.png`, `claude-think.png` …, rám 310 × 349 px). Při změně pózy se
občas místo běžné ukáže jedna z nich a vydrží, dokud Claude dělá totéž. Jak často: menu Abyssy „Easter eggy“
(vypnuto / občas = 1 z 6 / často = 1 z 2 / vždy). Teď: `sweet-daymares` (čte, přemýšlí, čeká, web).

## Připomínka questu a karta „Hotovo“ – víc variant

Připomínka questu přijde jako Abyssa, která vyjede zespodu obrazovky (vpravo dole) a drží cedulku s textem questu
a tlačítky (Otevřít / OK / Za 10 min). Dokud není vlastní obrázek, použije se `finished.png`. **Variant může být
kolik chceš:** pokaždé se vybere náhodně jedna.

| Soubor | Kdy | Co na obrázku |
| --- | --- | --- |
| `pripominka.png`, `pripominka-<cokoli>.png` (např. `pripominka-svudna.png`, `pripominka-2.png`) | připomínka questu | Abyssa ukazuje/drží **prázdnou** cedulku, různé nálady (svůdná, rozverná, přísná s lornětem…) |
| `finished-<cokoli>.png` | karta „Hotovo“ po doběhnutí Clauda | další varianty k `finished.png`, stejná pravidla |
| `povoleni.png`, `povoleni-<cokoli>.png` | karta povolení / otázky Clauda (tlačítka Povolit, Zamítnout… na cedulce) | postava drží prázdnou cedulku jako u Hotovo; bez něj se náhodně vezme připomínka nebo Hotovo |

**Rám obou karet:** poměr 3 : 2 jako `finished.png` (720 × 480 px, klidně 1536 × 1024). Text se píše kódem do
obdélníku cedulky, takže cedulka musí být **prázdná a na stejném místě jako ve `finished.png`**: zleva 53–95 %
šířky, shora 50–79 % výšky (u 720 × 480 px zhruba x 382–684, y 239–380 px). Cedulka tmavá (text je světlý).
Postava ve zbytku obrázku, pozadí průhledné (bílé/šachovnici odstraní Abyssa sama).

## Vlna 2 – požadavky (kód zatím jen část) (kód se dopisuje postupně – kresli klidně všechno najednou)

Velké pózy = stejné společné zadání a plátno 310 × 349 px jako výš.

V kódu už: `night`, `morning`, `tired-1/2`, `deliver`, `dizzy` (windows/Rhythm.cs), `knit-1..3`, `curios`, `shelf` (windows/Cabinet.cs). `gauge-1..3` (windows/Lantern.cs, čísla z connect.py statusline). `peek-hat` (windows/PeekHat.cs). Vlna 2 je celá zapojená.

| Soubor | Zadání |
| --- | --- |
| `deliver.png` | Abyssa podává divákovi převázaný svitek nebo malý balíček se pečetí, vlídný pohled (předává soubor). |
| `tired-1.png` | Zívá, ruka před pusou, klobouk lehce sjíždí (dlouhá session). |
| `tired-2.png` | Klobouk jí spadl do očí, chapadla ochable visí, ospalá. |
| `knit-1.png` | Plete krajku jehlicemi, krajka je krátká (kousek). |
| `knit-2.png` | Totéž, krajka je delší, visí jí přes klín. |
| `knit-3.png` | Totéž, z krajky je dlouhá šála omotaná kolem chapadel, spokojená. |
| `dizzy.png` | Zamotaná hlava: ve viditelném oku spirála, klobouk nakřivo, chapadla zamotaná do sebe. |
| `night.png` | Noční čepice přetažená přes klobouk, svíčka v ruce, ospalé oči (po 22:00). |
| `morning.png` | Drží hrnek s kouřícím zeleným lektvarem místo kávy, ranní rozcuchané vlasy. |

Malé a zvláštní obrázky:

| Soubor | Zadání |
| --- | --- |
| `peek-hat.png` | Jen klobouk a horní půlka hlavy s očima vykukující zespodu (jako zpoza okraje okna), nic víc. Plátno 160 × 90 px, průhledné pozadí, spodní okraj = hrana okna. |
| `gauge-1.png`, `gauge-2.png`, `gauge-3.png` | Malá olejová lucerna ve stylu Abyssy: 1 = plná, jasně svítí; 2 = půl oleje, slabší světlo; 3 = skoro prázdná, plamínek skomírá. Každá zvlášť, plátno 64 × 64 px, průhledné pozadí, stejná pozice lucerny ve všech třech. |
| `shelf.png` | Úzká dřevěná polička s gotickými konzolemi, prázdná. Plátno 320 × 48 px, průhledné pozadí. |
| `curios.png` | List 12 drobností vedle sebe v mřížce 4 × 3, každá v políčku 48 × 48 px (plátno 192 × 144 px): lebečka, mušle, klíček, oko ve sklenici, svíčka, pírko, lahvička s jedem, hvězdice, zub, prstýnek, zlatá rybí kost (vzácná), hvězdná chobotnička (vzácná). Průhledné pozadí. |

## Pult jako hlavní panel (7. 12. 2026, PultLook.cs)

Pult načítá následující čtyři PNG. Pro vlastní výtvarnou sadu dej stejně pojmenované soubory do složky skinu. Cizí postava bez `pult-mini.png` použije vlastní `peek-hat.png`, pokud jej má. Chybějící ornamenty zastoupí běžný barevný rám a text lišty.

| Soubor | Kde | Co na obrázku | Velikost |
| --- | --- | --- | --- |
| `pult-roh.png` | 4 rohy rámu pultu (zrcadlí se) | ornament rohu grimoáru: kovové kování / chapadlo stočené do spirály | 48 × 48 px, průhledné |
| `pult-pecet.png` | vlevo na liště místo ☽ | malá pečeť / sigil Abyssy | 24 × 24 px, průhledné |
| `pult-mini.png` | složená lištička vlevo | hlava Abyssy vykukující z okraje (jako peek-hat) | 32 × 32 px, průhledné |
| `pult-prouzek.png` | pozadí lišty, opakuje se do šířky | jemný vzor runových znaků, tmavý na tmavém | 256 × 34 px, dlaždice |

## Rámeček karty povolení a otázky (7. 12. 2026, Asks.cs NineFrame)

| Soubor | Kde | Co na obrázku | Velikost |
| --- | --- | --- | --- |
| `karta-ramec.png` | ozdoba kolem bubliny s otázkou na kartě povolení / otázky Clauda | rám kolem obdélníku: Abyssa chapadla a krajka, skin svůj (kování, kosti…) | 96 × 96 px, průhledné |

Obrázek se rozřízne na 3 × 3 díly po 32 px: rohy zůstanou, prostřední díly stran se natáhnou, **střed (32–64 px) se nekreslí**.
Okraj bubliny leží 8 px od kraje obrázku: ozdoba má být kolem téhle linie, nejvýš 24 px od kraje obrázku (dál už je text);
rohy smějí být bohatší, ale jejich vnitřní čtvrtina (24–32 px) průhledná. Tenký okraj bubliny v barvě rizika (oranžový = nebezpečné)
kreslí kód pod ozdobu, ozdoba ho nemá celý zakrýt. Skin dává vlastní do své složky; cizí postava bez něj a technická verze
mají bublinu bez ozdoby.

## Ramena postavy kolem monitoru (7. 12. 2026, EdgeTentacles.cs)

Abyssa má kolem monitoru vlastní kreslená chapadla (kód). Postava může mít svoje ramena: řetěz, kostěná ruka, šlahoun, pařát…
Bez nich cizí postava chapadla kolem monitoru nemá (dřív u ní lezla Abyssina).

| Soubor | Kde | Co na obrázku | Velikost |
| --- | --- | --- | --- |
| `okraj.png`, `okraj-<cokoli>.png` (např. `okraj-1.png`, `okraj-retez.png`) | vyleze z okraje obrazovky, pohupuje se, před myší ucukne | jedno rameno, **kořen na horní hraně uprostřed**, visí dolů nejvýš do ~70 % výšky | čtverec, 256 × 256 px, průhledné |

Kód rameno natočí k okraji (nahoře, dole, vlevo, vpravo), náhodně zrcadlí a „poškozené“ záblesky (posun barev, roztržené
řádky) si spočítá sám – negeneruj je. Variant může být víc, vybírá se náhodně (Abyssa má 6). Na obrazovce je 110–170 px.
