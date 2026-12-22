# Pilot a příprava veřejného vydání

## Distribuce kolegům

1. Na GitHubu vyber kontrolovaný commit a jeho běh Release. Ruční běh vytvoří jen artefakt. Pro pilot nevytvářej tag. Větve se změnou balení mají spustit kontrolu při PR.
2. Z artefaktu abyssa-zip vybal vlastní ZIP a kontrolní součet. Zkontroluj BUILD.txt a seznam souborů. Nepřidávej instalovaný profil, pracovní kopii, databázi ani exporty.
3. Na čistém Windows otevři [návod pro kolegy](../START-HERE.cs.md). Vyzkoušej nejdřív samostatný pult, pak místní konektor v prázdném projektu. Nepoužívej produkční data.
4. Odzkoušej dva profily zvlášť. Jeden bez sdílených příkazů, druhý s koordinátorem ve WSL. U druhého otestuj pracovní větve, konflikt rezervace, obnovení výpisu a návrat ze zálohy. Výsledek každé zkoušky spoj s konkrétním commitem.
5. Ověř opakovanou instalaci i odstranění z testovacího projektu. Vlastní stavový řádek a jiné hooky musí zůstat funkční. Při potížích požádej o pilot-report a kroky pro zopakování chyby.

## Před zveřejněním

- Sjednotit [ASSETS.md](../ASSETS.md) a [ART-CREDITS.txt](../windows/ART-CREDITS.txt). U skinů se rozchází původ hotových póz a historických předloh. Doplnit čarodějku a tapety. Potvrdit oprávnění k distribuci konkrétních souborů a rozhodnout o licenci kódu a vlastní grafiky.
- Projít také historii před případným otevřením repa. Seznam povolených cest v ZIPu nekontroluje citlivé údaje uvnitř povolených souborů. Zkontrolovat texty, ukázkové cesty, obrázky a případné neveřejné odkazy.
- Vyzkoušet sestavení, čistou instalaci, aktualizaci i návrat na předchozí verzi na Windows. Ověřit vypnuté síťové sdílení a desktop, přechod do čtení nouzovou zkratkou, čitelnost menu a dostupnost návodů. Rozhodnout o podepisování EXE.
- Doplnit anglický návod a ověřené screenshoty bez osobních údajů. Zveřejnit seznam testovaných verzí a známých omezení. Tag v* spouští veřejný postup vydání na GitHubu podle viditelnosti repozitáře.
