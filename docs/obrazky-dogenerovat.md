# Obrázky k dogenerování (zadání pro chat / generátor obrázků)

Stav 7. 12. 2026. Tenhle soubor je **jediný seznam toho, co u obrázků chybí** (nahrazuje `docs/skiny-co-dogenerovat.py`).
Abyssa sama má všechno z `windows/ANIMACE.md`; povinné pózy a karty ostatních postav i základ Čarodějnice jsou dodané. Dokončené jsou i volitelné sady pultu, korouhev a přilba rytíře a druhá sada čarodějnice.
Co dodáš, odškrtni tady (`[ ]` → `[x]`) ve stejném commitu.

## Jak obrázek dodat, aby ho Abyssa opravdu použila

1. **Kam:** `skins/<id>/<soubor>.png` v tomhle repu (`<id>` = `rytir`, `nekromant`, `kostlivec`, `carodej`, nově `carodejnice`).
2. **`skin.txt` – důležité:** když má slot v `skins/<id>/skin.txt` řádek (např. `claude-read = idle-2.png`), soubor
   `claude-read.png` se **ignoruje** – řádek má přednost (`SkinFile` ve `windows/Skins.cs`). U každé pózy níže označené
   „přepsat řádek“ proto změň řádek na nový soubor, např. `claude-read = claude-read.png`. Sloty bez řádku (`deliver`,
   `knit-1..3`, `visit`, `finished`, `pripominka`) stačí uložit pod přesným názvem.
3. **Styl a měřítko póz (pixel art):** stejný styl jako snímky, které už ve složce skinu jsou (ty přilož generátoru jako vzor),
   **v původním rozlišení 1 px = 1 px, nezvětšovat**. Abyssa pózy zvětšuje sama celým násobkem `meritko` ze `skin.txt`;
   velký obrázek by se nezvětšil a postava by vyšla jinak velká než v ostatních pózách. Postava ve stoje má stejnou výšku
   jako `idle.png` toho skinu (tabulka níže), klečící/sedící je úměrně menší. Průhledné pozadí, nohy na spodním okraji,
   prázdný okraj nevadí. Když generátor vrátí velký obrázek, zmenši ho **nejbližším sousedem** na tohle měřítko.
4. **Karty** `finished.png` (karta „Hotovo“, i portrét v okně povolení/týmu) a `pripominka.png` (připomínka questu):
   720 × 480 px (nebo 1536 × 1024), postava drží **prázdnou tmavou** cedulku/desku na místě zleva 53–95 % šířky a shora
   50–79 % výšky (text tam píše kód). Bez nich mají cizí postavy v těch oknech Abyssu. Variant může být víc:
   `finished-<cokoli>.png`, `pripominka-<cokoli>.png`.
5. **Zjevení** `visit.png`: velký obraz přes obrazovku, 800 × 449 px, průhledné pozadí. Bez něj se zjeví zvětšená postava v klidu.
6. Bílé nebo šachovnicové pozadí Abyssa odstraní sama, ale do repa radši průhledné PNG.
7. **Licence:** do `windows/ART-CREDITS.txt` připiš řádek, že pózy jsou vlastní (generované) a v jakém stylu (skin vychází z CC0
   balíčku LuizMelo). Kód neměň; když něco bez úpravy kódu nejde, zapiš to sem pod „Otázky“.

| skin | `meritko` | `idle.png` (ve stoje) | vzor stylu |
| --- | --- | --- | --- |
| Rytíř `rytir` | 3 | 44 × 81 px | `skins/rytir/*.png` (LuizMelo Medieval Warrior) |
| Nekromant `nekromant` | 5 | 33 × 53 px | `skins/nekromant/*.png` (LuizMelo Evil Wizard 3) |
| Kostlivec `kostlivec` | 5 | 45 × 51 px | `skins/kostlivec/*.png` (LuizMelo Monsters Creatures Fantasy) |
| Čaroděj `carodej` | 3 | 57 × 86 px | `skins/carodej/*.png` (LuizMelo Wizard Pack) |
| Čarodějnice `carodejnice` (nová) | 3 | cca 57 × 86 px | styl jako Čaroděj |

## Rytíř (`skins/rytir/`)

- [x] `morning.png` ★ uživatelovo přání, má přednost – klečí, ruce sepjaté na jílci meče (teď `kneel.png`) – přepsat řádek `morning`
- [x] `night.png` – noční hlídka s lucernou (teď `lying.png`, leží a působí jako padlý) – přepsat řádek `night`
- [x] `claude-read.png` – čte rozvinutý svitek (teď stojí, `idle-2.png`) – přepsat řádek
- [x] `claude-write.png` – píše brkem dopis opřený o štít (teď meč dole, `sword-low.png`) – přepsat řádek
- [x] `claude-web.png` – hledí dalekohledem (teď `ready.png`) – přepsat řádek
- [x] `claude-agent.png` – vypouští sokola z rukavice (teď napřahuje meč, `sword-back.png`) – přepsat řádek
- [x] `deliver.png` – podává svitek s pečetí, úklona
- [x] `knit-1.png`, `knit-2.png`, `knit-3.png` – leští zbroj: 1 zrezivělá, 2 napůl, 3 září
- [x] `visit.png` – klečí ve sloupu světla, meč před sebou
- [x] `finished.png` – drží prázdný štít jako cedulku
- [x] `pripominka.png` – ukazuje mečem na prázdnou korouhev
- [x] volitelně: `claude-run.png` brousí meč, jiskry
- [x] volitelně: `claude-push.png` vztyčuje korouhev; `peek-hat.png` přilba s chocholem (160 × 90 px)

## Nekromant (`skins/nekromant/`)

- [x] `claude-read.png` – čte z černé knihy (teď hledí do lebky, `skull-gaze-2.png`) – přepsat řádek
- [x] `claude-write.png` – píše zeleným inkoustem do knihy (teď `staff-up.png`) – přepsat řádek
- [x] `claude-agent.png` – vyvolává malého kostlivce (teď kouzlo, `orb.png`) – přepsat řádek
- [x] `morning.png` – pije z poháru zelený lektvar (teď klečí, `kneel.png`) – přepsat řádek
- [x] `night.png` – svíčka v lebce (teď zhroucený, `slump.png`) – přepsat řádek
- [x] `deliver.png` – podává svitek převázaný černou stuhou
- [x] `knit-1.png`, `knit-2.png`, `knit-3.png` – skládá kostlivce: 1 lebka, 2 trup, 3 hotový pomocník
- [x] `visit.png` – vystupuje z dýmu, ruce rozpřažené
- [x] `finished.png` – drží prázdnou kamennou desku
- [x] `pripominka.png` – drží prázdný svitek

## Kostlivec (`skins/kostlivec/`)

- [x] `claude-read.png` – čte, kostěným prstem jede po řádcích (teď stojí, `idle-2.png`) – přepsat řádek
- [x] `claude-write.png` – tesá runy do kamenné desky (teď `hit.png`) – přepsat řádek
- [x] `claude-web.png` – hledí prázdnými očnicemi do koule (teď `hit-2.png`) – přepsat řádek
- [x] `claude-agent.png` – kost odběhne jako pejsek (teď výpad, `lunge.png`) – přepsat řádek
- [x] `deliver.png` – podává svitek kostěnou rukou
- [x] `knit-1.png`, `knit-2.png`, `knit-3.png` – plete si šálu z pavučin (krátká → delší → omotaná)
- [x] `visit.png` – vylézá ze země, hlína a kosti
- [x] `finished.png` – drží prázdnou náhrobní desku
- [x] `pripominka.png` – drží prázdný svitek
- [x] volitelně: `morning.png` pije, voda protéká žebry (teď hromádka kostí, `pile.png`) – přepsat řádek

## Čaroděj (`skins/carodej/`)

V původním seznamu nebyl (přibyl 7. 12. z Wizard Packu). Chybí stejné sloty jako ostatním; náměty jsou návrh, uživatel je může změnit.

- [x] `deliver.png` – podává svitek s voskovou pečetí
- [x] `knit-1.png`, `knit-2.png`, `knit-3.png` – zapisuje do knihy kouzel, kniha postupně tlustší
- [x] `visit.png` – objeví se ve víru jisker
- [x] `finished.png` – drží prázdnou tabulku/svitek
- [x] `pripominka.png` – ukazuje holí na prázdný svitek

## Čarodějnice – nový skin (`skins/carodejnice/`)

Jedna a táž čarodějnice na všech obrázcích (stejný obličej, oblečení, barvy), pixel art ve stylu `skins/carodej/` (LuizMelo
Wizard Pack), celá postava, průhledné pozadí, bez textu a stínu na zemi. Měřítko podle pravidla 3 výš (ve stoje cca 86 px,
**ne** plátno 310 × 349 – tak to stálo v prvním zadání ze 7. 12., s `meritko = 3` by byla jinak velká než ostatní pózy).
Návrh postavy: zelená nebo bledá kůže, černý špičatý klobouk, tmavě fialové šaty, koště, kotlík jen kde je uvedeno.

- [x] `idle.png` – stojí v klidu, drží koště
- [x] `idle-2.png` – čte z knihy kouzel
- [x] `ponder.png` – přemýšlí, prst u brady
- [x] `staff-fwd.png` – míří koštětem/hůlkou dopředu (píše kouzlo)
- [x] `spark.png` – sesílá kouzlo, jiskry z ruky
- [x] `point.png` – ukazuje hůlkou na diváka (čeká na tebe)
- [x] `kneel.png` – klečí u kotlíku a míchá (ráno)
- [x] `rest.png` – sedí a odpočívá, ospalá
- [x] `sink.png` – unaveně se hroutí, ramena dolů
- [x] `stumble.png` – motá se, klobouk jí padá
- [x] `jump.png` – vyskočí, sukně vlaje
- [x] `peek-hat.png` – jen klobouk a oči vykukují zespodu (plátno 160 × 90 px, spodní okraj = hrana okna)
- [x] `skin.txt` – podle `skins/carodej/skin.txt` (stejné přiřazení slotů, `nazev = Čarodějnice`, `znak`, barvy, hlášky)
- [x] později: `deliver`, `knit-1..3` (váže byliny), `visit`, `finished`, `pripominka`

## Grafika pultu pro skiny (volitelné)

Abyssa má od 7. 12. `windows/pult-roh.png`, `pult-pecet.png`, `pult-mini.png`, `pult-prouzek.png` (popis a rozměry
v `windows/ANIMACE.md`, sekce Pult). Skin může mít vlastní sadu se stejnými názvy ve své složce; bez ní má pult obyčejný
barevný rám a ve složené lištičce `peek-hat.png` postavy.

- [x] Rytíř – kování štítu, erb jako pečeť
- [x] Nekromant – kosti, lebka jako pečeť
- [x] Kostlivec
- [x] Čaroděj
- [x] Technická verze (`skins/technicka/`) – jen pokud se hodí k černo-červenému vzhledu bez postavy

## Vlna 2 – postavy celé od chatu, rámečky, chapadla, barvy (rozhodnutí 7. 12. 2026 večer)

Uživatel: „chat verze postav jsou lepší než assety, co původně máme, klidně bych je s ním předělal; rámečky nejsou upravené,
schvalovací rámečky asi ještě nemáme, chapadla by mohla být něco jiného pro ostatní postavy, barevný theme může být
s postavami taky.“ Postavy dnes míchají pózy z volných balíčků LuizMelo s pózami od chatu; cíl je jedna ucelená sada
na postavu ve stylu Čarodějnice (`skins/carodejnice/`), včetně všech ozdob kolem a barev.

### A. Chat (jen obrázky a `skin.txt`, bez kódu)

**A1. Předělat všechny pózy postavy** – každé PNG pózy ve `skins/<id>/` (všechny soubory, na které ukazuje `skin.txt`,
plus `idle.png`, `idle-2.png`, `peek-hat.png`) nakreslit znovu jednou rukou: stejná postava, stejné oblečení a barvy na všech,
styl jako `skins/carodejnice/`. **Stejné názvy souborů** → `skin.txt` se nemění (jen `autor`/`licence` a komentář nahoře).
Měřítko podle pravidla 3 výš: ve stoje stejná výška jako dnešní `idle.png`, nebo všechny pózy nově a k tomu upravit `meritko`
tak, aby postava na obrazovce vyšla zhruba stejně velká jako dnes. Karty a zjevení předělat jen tam, kde by stylem nesedly.
- [x] Rytíř `rytir`
- [x] Nekromant `nekromant`
- [x] Kostlivec `kostlivec`
- [x] Čaroděj `carodej`
- [x] `windows/ART-CREDITS.txt`: u předělaných postav už ne LuizMelo, ale vlastní (generované)

**A2. Rámeček terminálu a svitek session pro každou postavu** – dnes u všech visí Abyssino chapadlo (skin vlastní obrázek nemá,
tak se vezme Abyssin). Stačí soubor ve složce skinu, kód ho načte (`Sessions.cs CreateReel` → `ArtPath` → skin má přednost):
- `terminal-corner.png` – ozdoba levého horního rohu okna terminálu (ostatní rohy se zrcadlí), cca 96 × 96 px, průhledné,
  decentní. Rytíř: kované kování / řetěz; Nekromant: kostěné prsty / lebka; Kostlivec: kosti; Čaroděj: runový roh /
  hvězdy; Čarodějnice: koště / pavučina.
- `session-scroll.png` – pozadí svitku session (vedle postavy, jeden svitek = jedna session); roztahuje se jako devítidílný
  obraz (rohy zůstanou, střed se táhne), světlý podklad pro tmavý text, vlevo 14 px volno pro barevnou tečku stavu.
  Místo chapadla, které svitek drží: rukavice / kostěná ruka / pařát / hůl…
- [x] Rytíř  - [x] Nekromant  - [x] Kostlivec  - [x] Čaroděj  - [x] Čarodějnice

**A3. Předávka pro postavy** – dnes se u cizí postavy vypne (láhev a chobotnička jsou jen Abyssiny). S vlastním obrázkem se zapne:
`handoff-bottle.png` (postava balí svitek / zprávu, rám póz), `handoff-octopus.png` (malý posel odnáší zprávu, 96 × 96 px:
sokol, netopýr, krysa, havran…).
- [x] Rytíř  - [x] Nekromant  - [x] Kostlivec  - [x] Čaroděj  - [x] Čarodějnice

**A4. Barevný motiv postavy** – `skin.txt` umí přepsat **všechny** barvy Abyssy řádkem `barva.<klíč> = #RRGGBB` (klíče
v `windows/Tones.cs`: `karta-*` karty a okno povolení, `riziko-*` okraj podle rizika povolení, `pult-*` pult, `svitek-*`
svitky session, `ramecek-terminalu`, `popisek-pozadi`, `pripnuto-neon`, `stav-*`, `zmeny-*`…). Dnes skiny nastavují jen 3.
Navrhni celou paletu ke každé postavě (Rytíř ocel + zlatá + modrá, Nekromant černá + jedovatě zelená, Kostlivec kost + rez,
Čaroděj fialová + modrá, Čarodějnice fialová + zelená) – čitelnost: světlý text na tmavém, `riziko-nebezpeci` musí zůstat
výrazně „nebezpečná“. K tomu pult (`pult-roh/pecet/mini/prouzek.png`) v té paletě, pokud dnešní nesedí.
- [x] Rytíř  - [x] Nekromant  - [x] Kostlivec  - [x] Čaroděj  - [x] Čarodějnice

**A5. Rámeček karty povolení a otázky** `karta-ramec.png` – 96 × 96 px, průhledné, rozměry a pravidla v `windows/ANIMACE.md`
(sekce „Rámeček karty povolení a otázky“): 3 × 3 díly po 32 px, střed prázdný, ozdoba kolem linie 8 px od kraje, nejvýš 24 px dovnitř.
Abyssa do `windows/`, postavy do `skins/<id>/`.
- [x] Abyssa  - [x] Rytíř  - [x] Nekromant  - [x] Kostlivec  - [x] Čaroděj  - [x] Čarodějnice

**A6. Ramena kolem monitoru** `okraj-*.png` – 256 × 256 px, průhledné, kořen na horní hraně uprostřed, rameno visí dolů
(pravidla v `windows/ANIMACE.md`, sekce „Ramena postavy kolem monitoru“). 2–4 varianty na postavu do `skins/<id>/`.
Rytíř: řetěz s hákem / kopí s korouhvičkou; Nekromant: kostěná ruka / zelený dým s lebkou; Kostlivec: kostěná paže / páteř;
Čaroděj: runový šlahoun / hůl; Čarodějnice: koště / šlahoun s trny.
- [x] Rytíř  - [x] Nekromant  - [x] Kostlivec  - [x] Čaroděj  - [x] Čarodějnice

### B. Claude (kód) – navazuje, chat k tomu dodá obrázky, až kód bude

- [x] **B1. Rámeček okna povolení a otázky** (hotovo 7. 12., `karta-ramec.png`, zadání obrázku = A5) („schvalovací rámeček“, Asks.cs): dnes jen barva okraje. Přidat volitelný
      devítidílný obraz `karta-ramec.png` (rohy pevné, strany se táhnou) – Abyssa i každý skin vlastní, okraj dál barvený
      podle rizika. Zadání obrázku pro chat dopsat sem, až bude jasný rozměr.
- [x] **B2. Chapadla kolem monitoru podle postavy** (hotovo 7. 12. jako obrázky ramen `okraj-*.png`, zadání = A6; barvy Abyssiných chapadel zůstávají na B4) (EdgeTentacles.cs): dnes vektorová chapadla s barvou natvrdo. Tvar jako
      data ze skinu (řetězy, kostěné ruce, šlahouny, netopýři – `docs/plan-reskiny.md` krok 5) nebo obrázek ramene ze skinu;
      barvy z Tones.
- [x] **B3. Kletba podle postavy** (hotovo 8. 12.: ramena postavy `okraj-*.png` místo chapadel, pečeť `pult-pecet.png` místo měsíce, kouř a závoj v barvách postavy; bez ramen jen kouř) (Haunt.cs, krok 5 plánu) – stejné tvary jako B2.
- [x] **B4. Zbylé natvrdo psané barvy na Tones** – hotovo 8. 12.: kletba, chapadla, mlha kolem připnutých oken, Abyssino oko a stín (`kletba-*`, `chapadla-*`, `mlha-*`, `oko`, `stin-*`); barvu volí Vzhled → Barva postavy / okno Vzhled i pro Abyssu
- [x] **B5. S postavou měnit i tapetu plochy** (8. 12., Wallpaper.cs): Vzhled → „S postavou měnit i tapetu plochy“ (výchozí vypnuto).
      Tapety `wallpapers/<postava>/single.jpg` (1920 × 1080) a `dual.jpg` (3840 × 1080, přes oba monitory) dodal chat ve vlně 3.
      Původní tapetu si Abyssa zapamatuje a odškrtnutí ji vrátí; technická verze a postava bez tapety vrátí původní.
- [x] **B6. Pozadí pultu, když nic nečeká** (8. 12., Wallpaper.cs + PultLook.cs): ztlumený `single.jpg` postavy, nahoře do ztracena;
      technická verze velké oko (TechSigil) v barvě technické verze. Jakmile něco čeká, zmizí. Vypínač ve Vzhledu.

## Vlna 3 – karty Hotovo, povolení a připomínka s variantami (rozhodnutí 8. 12. 2026)

Každá postava (i Abyssa) dostane tři druhy karet, u každého **2–3 varianty** (vybírá se náhodně, ať se neokouká).
Všechny ve stylu nových póz postavy, pravidla karet beze změny: 720 × 480 px, postava drží **prázdnou tmavou** cedulku /
desku / svitek, která leží zleva 53–95 % a shora 50–79 % (text a tlačítka tam kreslí kód), pozadí průhledné.
Tím se zároveň vyřeší „Karty a zjevení ve stylu nových postav“ níž (zjevení `visit.png` zůstává tam).

- **Hotovo** `finished.png`, `finished-2.png`, … – Claude doběhl: spokojená, hotová práce (rytíř zasouvá meč, Rubrica zavírá knihu…).
- **Povolení / otázka** `povoleni.png`, `povoleni-2.png`, … – Claude se ptá, jestli smí: postava čeká na tvé rozhodnutí,
  napjatě / zkoumavě (drží pečeť, klíč, váhy…). Nový druh, dřív se brala připomínka nebo Hotovo.
- **Připomínka questu** `pripominka.png`, `pripominka-2.png`, … – připomíná úkol: ukazuje na cedulku, různé nálady.

| postava | Hotovo | Povolení | Připomínka |
| --- | --- | --- | --- |
| Abyssa (`windows/`) | [x] | [x] | [x] |
| Žaltář `rytir` | [x] | [x] | [x] |
| Rubrica `nekromant` | [x] | [x] | [x] |
| Hřbetník `kostlivec` | [x] | [x] | [x] |
| Grimoár `carodej` | [x] | [x] | [x] |
| Palimpsesta `carodejnice` | [x] | [x] | [x] |

**Lampa limitů Clauda** `gauge-1.png`, `gauge-2.png`, `gauge-3.png` – dnes mají všechny postavy Abyssinu olejovou lucernu.
Postava ji drží / má u nohou a ukazuje, kolik zbývá z limitu Clauda: 1 = plná, jasně svítí; 2 = půl, slabší; 3 = skoro
prázdná, skomírá. Každá zvlášť, 64 × 64 px, průhledné, stejná pozice ve všech třech. Bez úpravy kódu (skin má přednost,
Barva postavy ji obarví). Náměty: Žaltář pochodeň / železná lucerna, Rubrica svíce v lebce, Hřbetník hřbitovní lucerna
s bludičkou, Grimoár krystal / hvězda v kouli, Palimpsesta kotlík s žhnoucím lektvarem nebo svíčka.

| postava | gauge 1–3 |
| --- | --- |
| Žaltář `rytir` | [x] |
| Rubrica `nekromant` | [x] |
| Hřbetník `kostlivec` | [x] |
| Grimoár `carodej` | [x] |
| Palimpsesta `carodejnice` | [x] |

Kontrola po dodání: místo pro text prázdné a tmavé (Claude ji měří – do 2 % světlých pixelů v obdélníku).

## Opravit po kontrole vlny 2 (8. 12. 2026, Claude)

Kontrola dodávky 008ad64: pózy, rámečky terminálu, svitky, předávka, rámečky karet, ramena, pult i palety v pořádku
(53 platných barev na postavu, kontrast textu 7–18 : 1). Nesedí jen to, co se nepředělalo:

- [x] **Karty a zjevení ve stylu nových postav** – `finished.png`, `pripominka.png` a `visit.png` jsou u Rytíře, Nekromanta,
      Kostlivce a Čaroděje pořád s původní postavou z balíčku (rytíř bez modrého pláště s liliemi, jiný čaroděj…), vedle
      nových póz nesedí. Předělat podle nových póz, pravidla karet beze změny (720 × 480, prázdná tmavá cedulka zleva 53–95 %,
      shora 50–79 %; zjevení 800 × 449). Čarodějnice je v pořádku.
      - [x] Rytíř  - [x] Nekromant  - [x] Kostlivec  - [x] Čaroděj
- [x] `skins/rytir/pripominka.png` – meč už je v pořádku, ale zlatý špičatý spodek korouhve zasahuje do spodku místa pro text
      (≈ 10 % světlých pixelů v obdélníku). Korouhev prodloužit, ať špička začíná až pod 79 % výšky – vyřeší se s předěláním karty.

## Opravit po kontrole (7. 12. 2026 večer, Claude)

Kontrola dodávky (da653a7): všechny soubory existují, `skin.txt` na ně ukazují, měřítko póz sedí na `idle.png` každého skinu.
Karty změřené v obdélníku pro text (zleva 53–95 %, shora 50–79 %): u všech 0–2 % světlých pixelů, kromě jedné.

- [x] `skins/rytir/pripominka.png` – meč vede přes korouhev do místa pro text (12,5 % světlých pixelů v obdélníku, text by
      ležel přes čepel). Meč má končit před levým okrajem korouhve (pod 53 % šířky), korouhev uvnitř obdélníku prázdná a tmavá.

## Otázky

(sem zapiš, co bez úpravy kódu nešlo)
