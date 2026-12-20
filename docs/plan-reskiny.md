# Plán reskinů Abyssy (4. 12. 2026)

Kolegové se nejvíc ptali po reskinech. Navazuje na `docs/skiny-a-assety.md` (rešerše a rozhodnutí 3. 12.).

## Jak je vzhled řešený dnes (main 6e1d4ce)

| Co | Kde | Jak |
|---|---|---|
| Pózy | `windows/*.png` + `%LOCALAPPDATA%\Gothelper\obrazky` (přepíše dodané) | pevná jména (`working`, `claude-<činnost>`, `morning`, `night`…), chybějící póza = vypnutá / notebook |
| Skiny | `skins/<název>/claude-*.png` | jen **easter eggy**: občas místo pózy činnosti (9 slotů), jinak nic; jediný skin `sweet-daymares` (4 pózy) |
| Paleta | `Status.cs` `Violet()` + přepínač „Černozelená/Černofialová“ | posun zelené rampy do fialové; dvě pevné palety, `violetVisit` testuje ~50 míst ve 16 souborech |
| Barvy UI | `Tones.cs` (od 4. 12.) + `barvy.txt` | klíč → [zelená, fialová]; zatím jen karty a pult, rámečky terminálů, mlha, kletba, svitky mají barvy v kódu |
| Zjevení | `Visit.cs` + `visit.png` | jeden efekt: zrnění, malá postava sjede dolů, velká vystoupí zespodu a nakloní se |
| Kletba | `Haunt.cs` (+ `Focus.cs`) | vektorová chapadla (6 tvarů) + kouřové proužky + měsíc s čarodějnicí (game-icons, CC BY); vykresluje se každý snímek, **SoftwareOnly** |
| Chapadla u monitoru | `EdgeTentacles.cs` | vlastní kresba, barvy natvrdo |
| Hlášky | `Rhythm.cs` `DrinkLines`, `ActivityText` | natvrdo k Abysse („I chobotnice potřebuje vodu“) |

## Cíl
Skin = **celá postava** (pózy + barvy + hlášky + zjevení + kletba), přepínaná v nabídce Vzhled → Skin. Abyssa zůstává výchozí.
Co skin nemá, vezme se z náhradní pózy nebo od Abyssy. Když se postava nedá přebarvit, přebarví se aspoň UI a rámečky terminálů.

## Kroky

**1. Skin jako složka s popisem** – HOTOVO 4. 12. (windows/Skins.cs, kontrola tests/SkinCheck.cs) (`skins/<id>/skin.txt`, čitelný bez programátora)
```
nazev = Rytíř
autor = … / licence = CC0 … (do ART-CREDITS)
prebarvovat = ne            # cizí art se Violet() nepřebarvuje
zjeveni = pokleknuti        # styl efektu, viz krok 4
kletba = retezy             # styl kletby, viz krok 5
# pózy: slot = soubor[, další varianta] ; chybí-li → náhradník
morning = kneel.png         # ráno klečí a modlí se místo kávy
claude-waiting = sword-point.png   # ukazuje mečem místo klíče
night = kneel-candle.png
nahradnik = idle.png        # vše ostatní
znak = 🛡                    # místo 🐙 u terminálu
# hlášky
napij-se = Doplň čutoru, rytíři.|Voda je víc než medovina.
# barvy (stejné klíče jako Tones/barvy.txt)
karta-okraj = #C9A54A
ramecek-terminalu = #3A4A6B
```
Kód: `Skins.cs` – načte aktivní skin (`skin.txt` v `%LOCALAPPDATA%\Gothelper`), `SkinArt(slot)` vrací PNG skinu → náhradní slot → Abyssu.
Všechna místa, která dnes čtou `ArtPath`/`moodArt`/`activityGreen`, půjdou přes `SkinArt`. Easter eggy zůstanou (jiný skin občas „zaskočí“).

**2. Paleta = data, ne `violetVisit`.** – ZAČATO 4. 12.: barvy ze skinu v Tones, rámeček terminálu a popisek převedeny. `Tones` dostane barvy ze skinu (skin.txt → barvy.txt → výchozí). Dvě palety Abyssy
(zelená/fialová) se stanou dvěma „skiny“ téže postavy (stejné PNG, `prebarvovat = fialova`). Postupně převést natvrdo psané barvy
(rámečky terminálů, mlha, svitky, chapadla u monitoru, kletba, popisek činnosti) na `Tone("…")` – to je i „přebarvit aspoň okna terminálu“.
Volitelně: barevné schéma Windows Terminalu ke skinu přes fragment (výsledek rešerše níže).

**3. Okno Vzhled → Skiny** (rozhodnuto 3. 12.): seznam skinů s náhledem, sloty s náhledem, klik na slot = vybrat PNG
(uloží do `obrazky\skins\<skin>\<slot>.png`, pozadí se odstraní jako dnes). Kolega si tak skin poskládá sám.

**4. Zjevení podle postavy** – `Visit.cs` rozdělit na společný rámec (časování, Esc, monitor) + styl:
- *vynoření* (Abyssa, dnešní), *pokleknutí* (rytíř: sloup světla shora, postava se snese a poklekne, zlaté jiskry),
- *dým* (nekromant: zelený dým zespodu, lebky v mlze), *průlet* (čarodějnice: přelétne na koštěti přes obrazovku, netopýři),
- *rozpad* (kostlivec: kosti se složí), *závoj* (upírka: rudá mlha, netopýři rozletí).
Velký obrázek zjevení `visit.png` ze skinu, jinak zvětšená póza.

**5. Kletba podle postavy + optimalizace.** Tvary „ramen“ jako data (dnes 6 páteří chapadel): chapadla / řetězy / trnité šlahouny /
kostěné ruce / netopýři. Optimalizace: (a) doplnit `kletba=` do `mereni.txt` (dnes se neměří), (b) ramena předpéct do bitmap
(dnes se každý snímek kreslí vektorově 4 strany × až 13 ramen se 4 transformacemi), (c) kreslit 15–20 fps místo každého snímku,
(d) ověřit, jestli je `SoftwareOnly` nutné (přidané kvůli vrstvenému oknu – změřit obě cesty).

**6. První skin: Rytíř** (pózy viz tabulka), pak podle zájmu kolegů nekromant, čarodějnice, kostlivec.
– 7. 12.: rytíř = LuizMelo Medieval Warrior Pack (CC0), 14 snímků vyříznutých ze spritesheetů, 19 slotů v `skins/rytir/skin.txt`;
`meritko = 3` (nové v skin.txt) = všechny pózy stejným celým násobkem, ať klečící/ležící rytíř není roztažený na celý rám.
Výpad mečem (claude-waiting) se 3× nevejde do šířky → 2×. FreeSVG modlitba (pray.png) vyřazena – jiný styl než pixel art.
Další volné balíky staženy 7. 12. (Stažené\Gothelper-skiny-assety, soupis v předávce Clauda): mág/nekromant (Evil Wizard 2, Wizard Pack),
kostlivec (Monsters Creatures Fantasy), efekty (Kenney, PVFX, game-icons); čarodějnice zdarma jen malá → dogenerovat.

## Rytíř – mapa póz
| Slot | Abyssa | Rytíř |
|---|---|---|
| morning | kafe/lektvar | **modlí se** (klečí, ruce sepjaté na jílci) |
| claude-waiting | natahuje klíč | **ukazuje mečem** na diváka |
| claude-think | ruka u brady | opřený o meč |
| claude-read / write | grimoár / brk | čte svitek / píše dopis (nebo opakovat think) |
| claude-run | kotlík | brousí meč |
| claude-push | pečetí dopis | vztyčuje korouhev |
| claude-web | křišťálová koule | dalekohled / hledí do dálky |
| claude-agent | vypouští chobotničku | vypouští sokola |
| night | svíčka | noční hlídka s lucernou |
| tired-1/2 | zívá / klobouk do očí | hledí spadlé do očí |
| knit-1..3 | plete krajku | leští zbroj (rez → lesk) |
| peek-hat | klobouk | přilba s chocholem |
| kletba | chapadla | řetězy + korouhve |
| zjevení | vynoření | pokleknutí ve sloupu světla |
Chybějící sloty = opakovat nejbližší (idle / think). To je v pořádku (rozhodnutí 4. 12.).

## Pořadí a odhad
1+2 (skin.txt, SkinArt, Tones ze skinu, rámečky terminálů) → 3 (okno Skiny) → 4 (styly zjevení) → 5 (kletba + měření) → skiny.
Každý krok samostatný PR z main, build + smoke test, instalace do `app\` až po kontrole `app\verze.txt`.
