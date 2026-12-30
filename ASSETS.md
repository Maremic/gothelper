# Obrázky a jejich původ

Kód je pod Apache License 2.0 (`LICENSE`). Grafika je rozdělená (rozhodnutí 20. 12. 2026):

- **Volná grafika v tomhle repu** (skiny `kostlivec` a `technicka`, ozdoby a lucerny ve `windows/`, neutrální ikona,
  tapety kostlivce) je pod **Creative Commons Attribution 4.0 International (CC BY 4.0)**,
  https://creativecommons.org/licenses/by/4.0/. Uvedení autora: „Gothelper contributors (Maremic)“ a odkaz na
  repozitář https://github.com/Maremic/gothelper.
- **Prémiová grafika** (postava Abyssa, její ikona, ilustrace a tapety, skiny čaroděj, čarodějnice, nekromantka,
  rytíř a sweet-daymares s tapetami) v repu není, s jedinou výjimkou: banner v README `docs/img/banner.png`
  (výřez z tapety Abyssy s textem; není pod CC BY 4.0). Jinak je jen v oficiálním sestavení pod licencí
  **Gothelper Premium Art License** (`LICENSE-ART.md`). Seznam, co je prémiové: `tools/premium_art.py`.

Cizí díla mají svou licenci, viz tabulka a `NOTICE`.

Nový obrázek nebo skin = nový řádek tady, řádky `autor` a `licence` ve `skins/<skin>/skin.txt` a zmínka ve
`windows/ART-CREDITS.txt`. Příspěvky skinů jsou pod CC BY 4.0 (`CONTRIBUTING.md`).

## Volná grafika (v repu)

| Co | Kde v repu | Autor / zdroj | Licence |
|---|---|---|---|
| Hřbetník (kostlivec) | `skins/kostlivec/` | Gothelper contributors – vlastní generovaná grafika (Vlna 2 a 3) | CC BY 4.0 |
| Technická verze (jen dekorace pultu, bez postavy) | `skins/technicka/` | Gothelper contributors | CC BY 4.0 |
| Ozdoby bez postavy: polička, kuriozity, lucerny, rám karty, rohy a proužek pultu, pečeť, roh terminálu, svitek | `windows/shelf.png`, `curios.png`, `gauge-1..3.png`, `karta-ramec.png`, `pult-roh.png`, `pult-prouzek.png`, `pult-pecet.png`, `terminal-corner.png`, `session-scroll.png` | Gothelper contributors (Maremic), generováno v ChatGPT | CC BY 4.0 |
| Ikona aplikace (neutrální lucerna) | `windows/gothelper.ico` | Gothelper contributors, zmenšenina `windows/gauge-1.png` | CC BY 4.0 |
| Tapety kostlivce (jedna a dvě obrazovky) | `wallpapers/kostlivec/single.jpg`, `dual.jpg` | Gothelper contributors – vlastní generované ilustrace (Vlna 3) | CC BY 4.0 |
| Silueta „Witch Flight“ (kletba okna) | v kódu jako vektor | Lorc, game-icons.net | CC BY 3.0 (uvádět autora) |
| xterm.js a doplňky (vestavěný terminál) | `windows/terminal/` | The xterm.js authors | MIT (`windows/terminal/LICENSE-xterm.txt`) |
| Ženský hlas Supertonic 3 (není v repu ani v ZIPu, stáhne se až na klik) | `%LOCALAPPDATA%\Gothelper\hlas\` | Supertone Inc. | Open RAIL-M (`windows/licence/supertonic-3-OpenRAIL-M.txt`), platí omezení z přílohy A |

## Prémiová grafika (jen v oficiálním sestavení, mimo repo)

Leží ve složce z proměnné `GOTHELPER_PREMIUM_DIR` se stejnými cestami jako v repu; do sestavení ji bere
`tools/package_abyssa.py --premium`, do pracovní kopie `tools/premium_art.py install` (git ji ignoruje).

| Co | Cesta (v prémiové složce) | Autor / zdroj | Licence |
|---|---|---|---|
| Abyssa (výchozí postava): pózy, karty s cedulkou, vykukující hlava, chobotnička, vape, tanec | `windows/*.png` kromě volných ozdob výše | Gothelper contributors (Maremic) – character design a úpravy, generováno v ChatGPT | Gothelper Premium Art License |
| Ikona aplikace s Abyssou | `windows/abyssa.ico` | Gothelper contributors (Maremic) | Gothelper Premium Art License |
| Ilustrace a pixelart Abyssy (velké zdroje, do ZIPu nejdou) | `art/abyssa-*.png` | Gothelper contributors (Maremic), ChatGPT | Gothelper Premium Art License |
| Volitelné pózy Abyssy (easter eggy) | `skins/sweet-daymares/` | Gothelper contributors (Maremic), ChatGPT | Gothelper Premium Art License |
| Žaltář (rytíř) | `skins/rytir/` | Gothelper contributors – vlastní generovaná grafika (Vlna 2 a 3) | Gothelper Premium Art License |
| Rubrica (nekromantka) | `skins/nekromant/` | Gothelper contributors – vlastní generovaná grafika (Vlna 2 a 3) | Gothelper Premium Art License |
| Grimoár (čaroděj) | `skins/carodej/` | Gothelper contributors – vlastní generovaná grafika (Vlna 2 a 3) | Gothelper Premium Art License |
| Palimpsesta (čarodějnice) | `skins/carodejnice/` | Gothelper contributors – vlastní generovaná grafika (od 7. 12. 2026) | Gothelper Premium Art License |
| Banner v README s Abyssou (jediná prémiová grafika ve veřejném repu) | `docs/img/banner.png` v repu | Gothelper contributors – výřez z tapety Abyssy `dual.jpg` s textem | Gothelper Premium Art License |
| Tapety Abyssy a prémiových postav | `wallpapers/{abyssa,rytir,nekromant,carodej,carodejnice}/` | Gothelper contributors – vlastní generované ilustrace (Vlna 3) | Gothelper Premium Art License |

Pozor při zveřejnění: prémiová grafika je ve starší historii gitu tohoto repa. Veřejné repo má vzniknout bez ní
(nová historie nebo vyčištěná), jinak by šla stáhnout ze starých commitů.

## Předlohy rytíře, kostlivce, nekromantky a čaroděje

První verze těchto čtyř skinů (4.–7. 12. 2026) byly výřezy ze spritesheetů LuizMelo pod CC0 1.0 (Medieval Warrior Pack,
Monsters Creatures Fantasy, Evil Wizard 3, Wizard Pack; luizmelo.itch.io). Ve Vlně 2 (8. 12. 2026) se všechny pózy
nakreslily znovu (zadání v `docs/obrazky-dogenerovat.md`, „Vlna 2 – postavy celé od chatu“) a ve Vlně 3 přibyly karty,
lampy a zjevení. Žádný dnešní obrázek v těchto skinech není shodný se souborem z doby výřezů (ověřeno porovnáním
obsahu souborů v historii). Předlohy LuizMelo zůstávají historickou inspirací; CC0 nevyžaduje uvedení autora ani nijak
neomezuje licenci odvozeného díla, přesto je uvádíme v `NOTICE` a `windows/ART-CREDITS.txt`.

Kde hledat další volné zdroje a na co si dát pozor (zákaz redistribuce, share-alike): `docs/skiny-a-assety.md`.

Poznámka k obrázkům generovaným AI: autorské právo k nim je nejisté (v řadě zemí chrání jen to, co vytvořil člověk).
Licence CC BY 4.0 platí v rozsahu, v jakém k nim autorská práva existují; v tabulce uvádíme použitý nástroj.

Názvy slotů `claude-*.png` jsou technické (činnost Clauda). Kvůli obrázkům, které si lidé vložili sami, se nepřejmenovávají.
