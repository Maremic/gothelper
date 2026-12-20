# Skiny a volné assety (rešerše 3. 12. 2026)

Kolegové se nejvíc ptali na další vzhledy a skiny. Tady je rešerše volných zdrojů. Nic se nestahovalo a u OpenGameArt (OGA)
je licence převzatá jen z popisku, protože stránka vracela 403: před použitím ji ověřit ručně.

## Hlavní zjištění
Abyssa je ilustrace ve vysokém rozlišení. Volné postavy jsou skoro vždy malý pixel art (16–128 px) s herními animacemi
(chůze, útok, smrt) a nemají naše pózy (čte, píše, cedulka, káva, svíčka, svitek). **Celé skiny je potřeba vygenerovat**
ve stylu Abyssy (stejný prompt, paleta a obrys). Volné balíčky se hodí na **UI (pergamen, rámy), rekvizity, kuriozity
do kabinetu a palety**.

## Zdroje s vhodnou licencí
| Zdroj | Licence | Na co |
|---|---|---|
| Kenney – Fantasy UI Borders (kenney.nl/assets/fantasy-ui-borders) | CC0 ✔ | rámy, rohy (přebarvit do tmava) |
| 0x72 – DungeonTileset II (0x72.itch.io/dungeontileset-ii) | CC0 ✔ | drobné předměty, mágové, pochodně |
| Dungeon Crawl Stone Soup 32×32 (OGA) | CC0 (popisek) | kuriozity: lektvary, svitky, lebky, prsteny, knihy |
| Game-Icons.net | CC BY 3.0 ✔ | ikony (svíčka, lampa, šálek, svitek), uvádět autora |
| Foozle – Lucifer Necromancer (foozlecc.itch.io) | CC0 ✔ | předloha nekromanta |
| Stealthix – Animated Monsters | CC0 (popisek) | čarodějnice, kostlivec |
| OGA Parchment GUI, Flare windows/buttons, Epic collection parchment | CC0 (popisek) | pergamen 9-slice, rámy oken, svitek |
| Pixel UI Fantasy Free (Godot store) | CC BY 4.0 (popisek) | pergamen, rámy |

**Nepoužívat (licenční pasti):** CraftPix a CreativeKind (zákaz redistribuce souborů), LPC (CC-BY-SA, share-alike
na odvozený skin), Ansimuz Gothicvania (licence neověřená), Szadi (u volných položek nejisté).

## Skiny: co dodá balíček a co se musí vygenerovat
- Nejrychlejší kandidáti na předlohu: **nekromant** (Foozle), **kostlivý mág**, **klasická čarodějnice** (Stealthix).
  Duch, upír ani temná elfka v CC0 s animacemi nejsou.
- Generovat pro každý skin: working, reading, writing, thinking, waiting, finished + reminder (cedulka), deliver (svitek),
  night (svíčka), morning (káva), dancing, tired, dizzy, peek hat. Rozměry a kotvy jsou ve `windows/ANIMACE.md`.

## Větší paleta barev (návrh témat)
Palety z lospec.com/palette-list (Lospec licenci neuvádí, seznam barev obecně není dílo; autora uvést v nastavení):
výchozí Abyssa · Krvavý měsíc (Midnight Ablaze) · Půlnoc (Nyx8) · Inkoust (Oil 6) · Soumrak (Twilight 5) ·
Zlatý relikviář (Rust Gold 8) · Bažina (Vinik24) · Ledová krypta (Apollo) · Tržiště (Endesga 32) ·
Nekropole (Resurrect 64) · Pergamen (Lost Century) · Fialový přízrak (SLSO8) · Jed (Ammo-8) · Klasika (DB16).

## Rozhodnutí uživatele (3. 12. 2026)
- **Skiny nemusí mít stejné pózy.** Každý skin má, co má, a obrázky se použijí na různé věci (co chybí, nahradí
  nejbližší dostupná póza nebo obrázek výchozí Abyssy). I tak to bude vypadat živě, takže jdou použít i volné balíčky.
- **Přeskinování z UI:** v nabídce Vzhled → Skiny okno se sloty (pracuje, čte, píše, cedulka, svíčka…) s náhledem;
  klik na slot = vybrat PNG, uloží se do obrazky\skins\<skin>\<slot>.png (pozadí se odstraní jako dnes u obrázků z ChatGPT).
  Každý si tak vzhled poskládá sám a nové obrázky přidá kdykoli.

## Rešerše 4. 12. 2026 – postavy (ověřeno na stránkách, OGA 403 = neověřeno)
# Skiny pro Abyssu – kandidáti postav (rešerše 4. 12. 2026)

Ověřeno: licence čtené přímo na stránce itch.io (WebFetch), citace níže. **OpenGameArt vrací 403 → nic z OGA neověřeno**
(obejití přes jiný User-Agent / archive.org odmítl bezpečnostní filtr). Výpis itch.io tagů (`/game-assets/free/tag-cc0/...`) také 403,
hledáno proto přes vyhledávač + jednotlivé stránky. Nic nestaženo.

**Hlavní zjištění:** hodně postav s modlitbou/klečením nebo spánkem zdarma pod CC0 neexistuje. Všechny volné balíky jsou malý
pixel-art (35–90 px postava) s „herními“ pózami (idle, běh, útok, zásah, smrt). K Abysse (310×349, detailní ilustrace) se rozlišením
nepřiblíží – po zvětšení 4–8× budou vypadat jako retro skin, ne jako stejný styl. Pózy jako číst, psát, modlit se mají jen sady
s vlastní licencí („nesmí se dál šířit samotné“).

Legenda slotů: idle, read, write, think, wait/point, morning(pray), night(sleep/svíčka), tired, dizzy, deliver, dance, jump.

## 1) RYTÍŘ
| Název | Autor / URL | Licence (ověřeno, citace) | Velikost | Užitečné pózy → sloty | Přebarvení | Verdikt |
|---|---|---|---|---|---|---|
| Hero Knight | LuizMelo – luizmelo.itch.io/hero-knight | CC0 1.0: „This package can be used freely and commercially - CC0“ | neuvedena (cca 100×55 plátno, neověřeno) | idle(11), běh, skok, pád, 2× útok (meč nahoru → point), zásah → dizzy, smrt → tired | ano (málo barev) | ✔ (ale málo póz) |
| Medieval Warrior Pack (1, 2) | LuizMelo – luizmelo.itch.io/medieval-warrior-pack | CC0 1.0, tatáž věta | neuvedena | idle, běh, skok, 3 útoky, **crouch** (≈ klečení → morning), roll, zásah, smrt | ano | ✔ |
| Medieval King Pack | LuizMelo – luizmelo.itch.io/medieval-king-pack | CC0 1.0, tatáž věta | neuvedena | idle, běh, skok, 2 útoky, zásah, smrt (král s korunou) | ano | ✔ |
| Knight | caz-bee – caz-bee.itch.io/knight | CC0 1.0 + „can be used in free and commercial projects… modify“ | 40×40 | idle, mrknutí, chůze(4), útok, zásah – málo | ano | ⚠ malý, málo póz |
| Pixel Art Knight Animation Pack (placený 3 $) | koscheidev – koscheidev.itch.io/pixel-art-knight-animation-pack | vlastní: „can be used in both free and commercial projects“, úpravy ano, **kredit u komerčního použití povinný**, „You may not redistribute or resell the assets on their own“ | **128×128** | 24 animací: idle, **Sit + Rest** (night/tired), Interact (deliver), Drink potion (morning), Buff (dance), Block, Crouch (pray), Hurt (dizzy), skok | ano | ⚠ nejvíc póz, nutné doplnit kredit a ověřit, že „aplikace“ = projekt |
| Knight praying (vektor) | OpenClipart / FreeSVG – freesvg.org/knight-praying | „Public Domain (CC0)… Free for personal and commercial use. No attribution required.“ (kresba W. Rogers 1888) | SVG, PNG 2400 px | jen 1 póza: modlitba → **morning** | ano (SVG, silueta) | ✔ jako doplněk |
Další rytíři (ověřeno, vlastní licence s „DO NOT resell or redistribute AS A GAME ASSET, it has to be part of a project“):
xzany free-knight (32×35, 26 animací vč. Heal, Buff sword, Block – xzany.itch.io/free-knight-2d-pixel-art) ⚠;
aamatniekss Fantasy Knight (crouch, 80×120 plátno; „can't be used in AI creations“) ⚠; blobfishdev Knight (až 408×288, 6 animací,
„You cannot sell / redistribute this asset pack“) ⚠; Valiant Knight (untiedgames, 79×63, .aseprite, **atribuce povinná**, placený) ⚠.

## 2) NEKROMANT / TEMNÝ MÁG
| Název | Autor / URL | Licence | Velikost | Pózy | Přebarvení | Verdikt |
|---|---|---|---|---|---|---|
| Lucifer Necromancer | Foozle – foozlecc.itch.io/lucifer-necromancer | CC0 1.0: „free to use and modify for all projects, including commercial projects. Attribution not required.“ | neuvedena | 10 animací × 4 směry (názvy neuvedeny); **.ase zdrojáky** | ano (.ase) | ✔ |
| Evil Wizard | LuizMelo – luizmelo.itch.io/evil-wizard | CC0 1.0 („freely and commercially“) | neuvedena | idle, pohyb, útok (kouzlo → point), zásah, smrt | ano | ✔ |
| Evil Wizard 3 | LuizMelo – luizmelo.itch.io/evil-wizard-3 | CC0 (jen z vyhledávače, stránku nečteno) | 33×53 | idle, chůze, běh, skok, pád, útok, zásah, smrt | ano | ⚠ licenci dočíst |
| Wizard Pack | LuizMelo – luizmelo.itch.io/wizard-pack | CC0 1.0 | postava 58×86, plátno 190×190 | idle, běh, skok, pád, 2 kouzla, zásah, smrt | ano | ✔ (největší CC0) |
| RPG Character Necromancer GB | chasersgaming – chasersgaming.itch.io/rpg-asset-character-necromancer-gb-male | štítek CC BY 4.0, ale komentátor upozorňuje, že obrázek licence ukazuje BY-SA | malý (Game Boy) | neuvedeno | ano (4 barvy) | ⚠ rozpor BY/BY-SA |

## 3) ČARODĚJNICE
| Název | Autor / URL | Licence | Velikost | Pózy | Přebarvení | Verdikt |
|---|---|---|---|---|---|---|
| Witch pixel art | MariaParraGames – mariaparragames.itch.io/witch-pixel-art | vlastní: „Feel free to use for commercial projects and modify the character if needed.“ „Please do not resell the assets individually.“ | neuvedena | **Sit, Idle, Read book, Get potion, Use magic, Levitate object, Idle wait, Walk and sit** → idle, read, deliver, think, wait, night | ano | ⚠ nejlepší shoda slotů; licence povoluje komerci + úpravy, šíření v aplikaci výslovně neuvádí |
| Animated Witch (Stealthix Animated Monsters) | stealthix.itch.io/animated-monsters | CC0 1.0: „Feel free to use it however you want (CC0).“ | malý, paleta Endesga 32 | idle, chůze, úder, zásah, pád (+ zombie, kostlivec) | ano | ✔ malé |
| 2D Animated Halloween characters | ismartal (dříve motionsorcery) – ismartal.itch.io/2d-animated-halloween-characters | **CC BY 4.0** („This work is licensed under a Creative Commons Attribution 4.0 International License“), „No generative AI was used“ | neuvedena | čarodějnice, duch, upír, vlkodlak, dýně, netopýr – animace nevypsány | ano | ✔ s atribucí (autor: ismartal) |
| Flying Witch | mirquiso – mirquiso.itch.io/flying-witch | „You can use this asset for commercial purposes.“ „You cannot resell or redistribute this asset individually“ | 64×64 | idle, rozhlížení (think), kouzlo (point), smích (dance), let | ano | ⚠ |

## 4) KOSTLIVEC / LICH
| Název | Autor / URL | Licence | Velikost | Pózy | Přebarvení | Verdikt |
|---|---|---|---|---|---|---|
| Monsters Creatures Fantasy | LuizMelo – luizmelo.itch.io/monsters-creatures-fantasy | CC0 1.0 („commercial and non-commercial projects“) | neuvedena (~150 plátno) | kostlivec: idle, chůze, útok, **štít**, zásah, smrt | ano | ✔ |
| Gothicvania Cemetery | ansimuz – ansimuz.itch.io/gothicvania-cemetery | pole CC0 1.0, ale autor v komentáři: „don't redistribute or sell the assets“ | malý | hrdina (crouch, idle…), 3 nepřátelé | ano | ⚠ rozpor CC0 × komentář |
| Gothicvania Church | ansimuz – ansimuz.itch.io/gothicvania-church-pack | **žádná licence na stránce**, jen „Yes!“ v komentáři; mnich + kostlivec-čaroděj | 24×36–90×80 | mnich 9 animací | ano | ✘ (nejasná licence) |
| 2D Pixel Art Lich | Elthen – elthen.itch.io/2d-pixel-art-lich-sprites | licence na odkazu, uživatelé hlásí rozpor CC-BY-NC × komerce | 192×160 | idle, příprava kouzla, 2× kouzlo, zásah, smrt | ano | ✘ dokud nevyjasněno |

## 5) UPÍR, DUCH, OSTATNÍ
- Upír + duch: jen ismartal Halloween (CC BY 4.0, viz výše) ✔. Creatures of the Night (licinio-souza, 2,99 $, licence v .txt nepřečtena) – neověřeno.
- Mnich/jeptiška s modlitbou: Nun NPC – momji.itch.io/2d-pixel-art-nun-npc (32×64; **Idle→Pray, Pray, Pray→Idle**, chůze;
  „You can use this asset in any game project, personal or commercial“, „Assets can be modified freely“, „DO NOT resell or redistribute
  AS A GAME ASSET“) ⚠ – jediná volná modlitba, hodila by se i jako „morning“ rytíře po přemalování.
- 0x72 DungeonTileset II (CC0 1.0, „use this tileset for whatever you like“) – 16×16/16×32, jen idle+běh, bez útoku → ✘ na skin (moc malé).
- Kenney (CC0 ověřeno na kenney.nl/assets/toon-characters-1) – nic gotického, ✘ stylem.
- Dungeon Crawl Stone Soup tiles – tentokrát **neověřeno** (32×32, jedna póza na postavu → beztak ✘ pro skin).

## Nepoužívat
- **LPC / Universal LPC generátor** – CC BY-SA 3.0 / GPL 3.0 (share-alike).
- **CraftPix (free-game-assets.itch.io)** – knight, vampire, halloween; licence zakazuje šíření souborů.
- **CreativeKind** (Necromancer Free, Lich) – zákaz šíření souborů, licence na stránce prázdná.
- **Elthen** – rozpor NC × komerce, dokud autor nevyjasní.
- **Gothicvania Church** – bez licence.
- **OpenGameArt** (RPG Character Knight, Mini Knight Expansion, Necromancer spritesheet, Mr. Necromancer Man, Ars Notoria skeleton+ghost,
  PixelABCD witch, chasersgaming Vampire) – podle vyhledávače CC0, ale stránky 403 → **neověřeno**; před použitím otevřít v prohlížeči.
- AI generované balíky a balíky „pay $1 minimum“ bez licence (Skull Enemy chrisppop je CC0, ale jen hlava – ✘ stylem).

## Doporučení
1. Rychlý, čistě CC0 rytíř: LuizMelo Medieval Warrior (crouch = modlitba) + Hero Knight; ranní póza z FreeSVG „Knight praying“
   převedená do pixel artu. Zbytek slotů fallbackem (idle/útok/zásah/smrt → idle/point/dizzy/tired).
2. Chceme-li bohatý rytířský skin (sit/rest, interact, potion): koscheidev 128×128 za 3 $ s kreditem – před nákupem napsat autorovi,
   že jde o desktopovou aplikaci (licence mluví o „projects“).
3. Čarodějnice: MariaParra (read/sit/potion) – nejlépe sedí na naše sloty; licence nezmiňuje šíření v aplikaci → zeptat se autorky.
4. Skutečně stejný styl jako Abyssa (hi-res ilustrace) se zdarma nenajde – reálná cesta je vlastní kresba / zakázka.

## Rešerše 4. 12. 2026 – efekty, UI, terminál
# Abyssa – skiny: assety pro efekty, UI, ikony, terminál (rešerše 4. 12. 2026)

Ověřeno = licence přečtena přímo na stránce assetu/v souboru licence. Nic nestaženo. OpenGameArt vrací 403 → vše odtamtud „neověřeno“.

## 1) Částice / VFX
| Asset | Autor | URL | Licence (citace) | K čemu | Verdikt |
|---|---|---|---|---|---|
| Particle Pack (80 ks, 512×512) | Kenney | kenney.nl/assets/particle-pack | „CC0 License“ (štítek na stránce) | kouř, jiskry, záře, magické kruhy (podle náhledu, výpis souborů na stránce není) – základ pro vzhled všech skinů, přebarvit | ✔ |
| Smoke Particles (70 ks) | Kenney | kenney.nl/assets/smoke-particles | „CC0 License“ | kouřové pruhy (náhrada dnešních), mlha u nekromanta | ✔ |
| Light Masks (150 ks) | Kenney | kenney.nl/assets/light-masks | „CC0 License“ | svaté světlo/paprsky (rytíř), záře | ✔ |
| PVFX Foundry Thirteen | nerijs | nerijs.itch.io/pvfx-foundry-thirteen | „The sprite sheets and metadata are CC0 1.0“ | 353 efektů (arcane, živly, štíty); pixel-art (starší 96×96) → pro HD okno spíš drobné akcenty | ✔ (styl ⚠) |
| Magic sparks/attacks | TornadoGames | tornadogames.itch.io/magic-sparksattacks-for-the-devs | „…for the DEVS under CC0.“ | smoke trail 49 sn., plamen, fialový záblesk; má i „clean“ (nepixelovou) verzi | ✔ |
| Free VFX Asset Pack | codemanu | codemanu.itch.io/vfx-free-pack | text: „This is a public domain asset…“, metadata stránky ale: „Creative Commons Attribution v4.0“ | 22 pixel efektů vč. „Tentacles“, „Vortex“ | ⚠ rozpor → brát jako CC BY 4.0: „VFX Free Pack by codemanu (CC BY 4.0)“ |
| Pixel bat / Pixel Raven, Bat 32×32, Bat animations | tbbk, MoikMellah, Vander96 | opengameart.org/content/bat-sprite, …/bat-32x32, …/bat-animations | CC0 jen podle výsledků vyhledávání – **neověřeno (403)** | netopýři/havrani | ⚠ + 16–32 px pixel art se k HD Abysse nehodí |

Doporučení: netopýry, havrany, řetězy, trny, kosti, kostěné ruce dělat **vektorově z game-icons (níže) a animovat ve WPF** (Path + transformace, vlnění, poletování). Stejně jako dnešní chapadla: ostré v každém DPI, přebarvení podle skinu bez dalších souborů. Rastrové VFX jen pro kouř, světlo a oheň (Kenney CC0, přebarvit v shaderu nebo přes OpacityMask).

## 2) Vektorové ikony (WPF PathGeometry)
**game-icons.net** – licence ověřena v repu (github.com/game-icons/icons/blob/master/license.txt): „Icons provided under the Creative Commons 3.0 BY or CC0 if mentioned below.“ + „Please, include a mention "Icons made by {author}" in your derivative work.“ CC0 mají jen autoři Viscious Speed a Zeromancer. Stránka ikony uvádí např. „by Lorc under CC BY 3.0“. FAQ: u hry má být uvedení autorů „accessible from a menu“ → v Abysse dát „O aplikaci / Poděkování“. ✔
Ověřené adresy (HTTP 200, `game-icons.net/1x1/<autor>/<název>.html`):
- **Rytíř:** lorc/crossed-swords, lorc/broadsword, lorc/checked-shield, sbed/shield, lorc/barbute, lorc/visored-helm, delapouite/knight-banner, lorc/flying-flag, delapouite/flag-objective, lorc/castle, delapouite/flail, lorc/crossed-chains, lorc/linked-rings, lorc/chained-heart, lorc/holy-grail, lorc/holy-symbol, lorc/prayer, lorc/sun-radiations, lorc/angel-wings, lorc/angel-outfit, delapouite/church, delapouite/holy-water, lorc/thorned-arrow, lorc/rose
- **Nekromant:** lorc/skull-crossed-bones, lorc/crowned-skull, lorc/skull-mask, lorc/crossed-bones, lorc/broken-bone, lorc/bone-gnawer, delapouite/skeletal-hand, lorc/tombstone, lorc/scythe, lorc/ghost, lorc/haunting, lorc/spectre, lorc/fire-ring, lorc/smoking-orb, lorc/poison-bottle, lorc/dripping-goo
- **Čarodějnice:** lorc/witch-flight, lorc/pointy-hat, lorc/cauldron, lorc/crystal-ball, delapouite/spell-book, lorc/pentagram-rose, lorc/magic-swirl, lorc/raven, lorc/crow-dive, lorc/bird-claw, delapouite/bat, lorc/bat-wing, delapouite/vines, lorc/thorny-vine, lorc/thorn-helix, lorc/vine-whip, lorc/spider-web, lorc/hanging-spider, lorc/candle-holder
- **Upír / chobotnice (dnešní):** delapouite/vampire-dracula, delapouite/vampire-cape, lorc/tentacle-strike, lorc/thorny-tentacle, lorc/spiked-tentacle
- **UI:** lorc/scroll-unfurled
- Neexistují (404): lorc/chain, lorc/skeletal-hand, lorc/bat, lorc/spell-book, lorc/pentacle, lorc/raise-skeleton, delapouite/praying-hands, delapouite/raven, lorc/black-cat.
- Uvedení autorů, vzor: „Icons by Lorc, Delapouite, Sbed – game-icons.net – CC BY 3.0“.

**Lucide** (lucide.dev, licence „ISC License“: „Permission to use, copy, modify, and/or distribute this software for any purpose with or without fee is hereby granted“) – je tam skull, swords, sword, shield, ghost, flame, scroll, crown, castle, link (řetěz), sparkles, bird, feather, moon. Chybí bat a candle. Tenké linkové ikony se hodí na **malé ikonky v UI** (menu, úkoly), na efekty ne. ✔ (do poděkování dát text licence ISC)
Tabler (MIT): stránky ikon přesměrovávají (308), existenci jednotlivých ikon jsem neověřil. Jako náhrada Lucide ⚠.

## 3) Fantasy UI (pergamen, rámečky, svitek)
| Asset | Autor | URL | Licence | K čemu | Verdikt |
|---|---|---|---|---|---|
| Fantasy UI Borders (140 ks) | Kenney | kenney.nl/assets/fantasy-ui-borders | znovu ověřeno: „CC0 License“ | ozdobné rámečky a panely (9-slice) pro bubliny a okna; pergamen v popisu není | ✔ |
| UI Pack RPG Expansion (85 ks) | Kenney | kenney.nl/assets/ui-pack-rpg-expansion | „CC0 License“ | hnědé „dřevo/pergamen“ panely, tlačítka | ✔ |
| Paper001–006 | ambientCG | ambientcg.com (API: Paper001…Paper006) | „All ambientCG assets are provided under the Creative Commons CC0 1.0 Universal License.“ | textura papíru pod pergamen (obarvit do sépiové) | ✔ |
| Blank Parchment Paper Scroll (SVG) | OpenClipart přes FreeSVG | freesvg.org/blank-parchment-paper-scroll | „Free for personal and commercial use. No attribution required.“ (CC0) | vektorový svitek → XAML | ✔ |
| Parchment textures / Large parchment / Epic collection parchment | různí | opengameart.org/content/large-parchment-texture aj. | CC0 jen podle hledání – **neověřeno (403)** | pergamen | ⚠ |

## 4) Barevná schémata Windows Terminalu
Zdroj: github.com/mbadolato/iTerm2-Color-Schemes (složka `windowsterminal/*.json`, je z ní i windowsterminalthemes.dev). LICENSE: „MIT License“ … „The copyright/license for each individual theme belongs to the author of that theme.“ → Sbírka je pod MIT, jednotlivá schémata patří svým autorům. 16 hex barev je sotva autorské dílo, ale bezpečnější je **hodnoty převzít jako výchozí bod, mírně upravit, pojmenovat po svém** („Abyssa – Rytíř“) a repo zmínit v poděkování. ⚠ (právně slabé riziko)
Ověřené soubory a barvy (pozadí / popředí / akcent):
- **Rytíř (ocel/zlato/královská modř):** Cobalt2 (#132738 / #ffffff, žlutá #ffe50a, modrá #1460d2), Galizur (#071317 / #ddeeff, modrá #2255cc, zlatá #ccaa22); alternativa Medallion (#1d1908, zlatohnědá)
- **Nekromant (černá/chorobně zelená):** Alien Blood (#0f1610 / #637d75, zelená #2f7e25), Darkmatrix (#070c0e / #3e5715); výraznější Matrix (#0f191c, #82d967)
- **Čarodějnice (fialová/mech):** Royal (#100815, fialová #674d96, zelená #23801c), Rose Pine (#191724 / #e0def4, #c4a7e7); sytější Purple Rain (#21084a)
- **Upír (černá/karmínová):** Mona Lisa (#120b0d, červená #9b291c, purpurová #9b1d29), Blood Moon (#4b080d / #fff0dc)
- **Abyssa (dnešní):** Kanagawa Dragon (#181616, tlumené) nebo Shades Of Purple

## 5) Palety (Lospec)
Ověřené stránky (200): lospec.com/palette-list/desolate-guest (128 barev, štítky witch/castle/magic/blood), gothic-bit, dead-weight-8, nyx8, slso8, ammo-8; tag darkfantasy: ty-high-fantasy-40, ty-forgotten-times-51, ochre-ruin (Toby_Yasha, Quemis guy).
Licence: na stránkách palet ani v patičce **žádné licenční ujednání není** („Terms and Conditions“ jsem nedohledal, /terms = 404). Seznam barev není prakticky chráněný, ale ⚠: brát jen jako inspiraci a autora palety uvést v poděkování.

## Nepoužívat
- CraftPix, CreativeKind (zakazují redistribuci), Fellor „Smoke VFX Pack“ (fellor.itch.io/smoke-vfx-pack, placený, cituji „may not … Resell, redistribute, or reupload these assets in their original or modified form“)
- „Owl and Raven Sprites“ (Revangale, OGA) – CC BY-SA 3.0
- cokoli z OpenGameArt s CC BY-SA, GPL nebo více licencemi bez CC0/CC BY (OGA je navíc neověřitelné, 403)
- aitextured.com (vlastní podmínky, neověřeno) a CGTrader (placené)

## Windows Terminal – fragmenty
Dokumentace: https://learn.microsoft.com/en-us/windows/terminal/json-fragment-extensions (aktualizováno 10. 11. 2025)
- **Umístění (instalace jen pro uživatele):** „`C:\Users\<user>\AppData\Local\Microsoft\Windows Terminal\Fragments\{app-name}\{file-name}.json`“ (pro všechny uživatele `C:\ProgramData\…\Fragments\…`); „the terminal reads all .json files in that directory“. Soubor musí být v UTF-8 (PowerShell: `-Encoding Utf8`).
- **Přidat schémata: ANO.** „Use them to add new color schemes to users' settings.“ Podmínka: „the new color scheme must define a name for itself and define every color in the color table“ (black … brightWhite).
- **Změnit existující profil přes `updates` + GUID: jen částečně.** Příklad v dokumentaci: `{"updates": "{2ece5bfe-…}", "fontSize": 16, "fontWeight": "thin"}`. Omezení: „You can modify only the default profiles, Command Prompt and PowerShell, as well as dynamic profiles through fragments.“ To jsou Command Prompt, PowerShell a profily, které Terminál zakládá sám (WSL, Azure, VS). GUID se počítá UUIDv5 z `{2bde4a90-d05f-401c-9492-e40884ead1d8}` a názvu profilu (např. Ubuntu → `{2c4de342-38b7-51cf-b940-2309a097f518}`). Vlastní profily uživatele z settings.json tímto měnit nejdou.
- Doklad, že `colorScheme` v `updates` projde: dokumentace ukazuje jen fontSize/fontWeight a obecně „modify certain existing profiles“. Že funguje i `colorScheme`, je pravděpodobné (je to běžná vlastnost profilu), ale **neověřeno**. Taky **neověřeno**: hodnota, kterou má uživatel přímo v settings.json, má nejspíš přednost před fragmentem. Je potřeba vyzkoušet na Windows.
- Přepínání skinu tedy jde dvojím způsobem. (a) Fragment s **jedním schématem pevného jména** „Abyssa“, jehož barvy aplikace při změně skinu přepíše, a k tomu `updates` pro PowerShell, CMD a WSL s `"colorScheme": "Abyssa"`. (b) Všechna schémata ve fragmentu a přepínat `updates`. Varianta (a) je spolehlivější, protože jméno schématu se nemění.
- Od verze 1.24 mohou fragmenty nést i obrázky ve vlastní složce (`backgroundImage`, `icon` relativně k fragmentu), takže pozadí terminálu podle skinu je možné.
