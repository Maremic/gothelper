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

## Vydání nové verze

Nainstalované kopie se samy aktualizují jen na vydání podepsané klíčem, který mají v sobě ([aktualizace.md](aktualizace.md)).

Jednou na začátku:

1. `python3 tools/podepsat_vydani.py novy-klic ~/klice/gothelper-vydani.pem` vytvoří soukromý klíč a zeptá se na heslo. Kopii klíče i
   heslo ulož mimo tenhle počítač. Do repa ani na GitHub nepatří.
2. `python3 tools/podepsat_vydani.py verejny ~/klice/gothelper-vydani.pem` vypíše řádek do `updateKeys` ve `windows/Aktualizace.cs`.

U každého vydání:

1. Tag na commitu v hlavní větvi: `git tag v0.6.0-alpha && git push origin v0.6.0-alpha`. Workflow sestaví ZIP a založí **koncept** vydání.
2. `python3 tools/podepsat_vydani.py podepsat v0.6.0-alpha ~/klice/gothelper-vydani.pem` ověří otisk, commit a variantu, podepíše ZIP a
   po potvrzení vydání zveřejní.

Ztracený klíč: kopie u lidí nové vydání nepřijmou a musí si ho jednou stáhnout ručně. Plánovaná výměna klíče: nejdřív vydat verzi, která
má v `updateKeys` oba klíče, podepsanou starým; novým podepisovat až další vydání.

## Zkouška každodenní práce

- [ ] Ve dvou projektech a dvou účtech ověřit oddělení souhrnů. Bez OTel zkontrolovat hodnotu null. Nevkládat skutečné zákaznické údaje.
- [ ] Zapnout nabídky v Academy. V jedné testovací úloze vyvolat třikrát chybu téhož nástroje. Během práce se karta nesmí zobrazit. Po skončení ji přeskočit. Ověřit, že nedošlo k žádnému odeslání ani opakované kartě.
- [ ] Otevřít kartu u jiné testovací složky. Ověřit chování s rozepsanou odpovědí a po přepnutí session. Prohlédnout zadání před vložením. Volbu vysvětlení vyzkoušet ve dvou úrovních.
- [ ] Procvičit téma, změnit verzi balíčku v testovací kopii a zkontrolovat oddělení staré lekce v Grimoáru.
- [ ] Koordinátorovi odevzdat neúspěšný výsledek a otevřenou otázku. Ověřit, že worker-review vrátí obě příčiny a následník dál čeká. Změnit pracovní kopii po kontrole a ověřit opětovné zařazení.
