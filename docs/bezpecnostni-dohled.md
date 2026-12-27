# Abyssa a externí bezpečnostní kontroly

Stav návrhu — zatím bez implementace. Funkce patří do pultu Gothelperu a funguje i v technickém režimu bez postavy.

## Co uvidí uživatel

Po nasazení přijde do pultu karta s výsledkem předem definovaného testu z internetu. Například „Odhlášení na stagingu selhalo. Po obnovení stránky zůstal viditelný profil testovacího účtu.“ Karta ukáže očekávání, skutečnost, čas, prostředí a poslední úspěšný běh. Nabídne otevření výsledku a založení úkolu přes quest_add po potvrzení.

## První verze

1. Průvodce umožní zapnout dohled pro konkrétní projekt. Výchozí stav je vypnuto. Uživatel vybere zdroj výsledků a povolené identifikátory kontrol.
2. Konektor načte výsledky pouze ke čtení přes odchozí spojení. Pro první prototyp stačí import lokálního JSON. Žádné otevřené porty na desktopu.
3. Uloží do lokální databáze projektu ID běhu, ID kontroly, prostředí, čas, stav a stručné očištěné shrnutí. Stejné ID běhu zpracuje jen jednou. Při výpadku zdroje zobrazí stáří posledního výsledku.
4. Nové selhání založí kartu. Opakování aktualizuje počítadlo. Úspěšný retest označí obnovu, ponechá historii a neuzavře sám úkol.
5. Volitelný model vysvětlí rozdíl a navrhne regresní test. Lokální model je první volba, cloud vyžaduje zapnutí pro daný projekt. Bez modelu se zobrazí stejná fakta.

## Hranice

Externí služba nebo vlastní oddělený runner provádí schválené scénáře. Na produkci začít dostupností a platností certifikátu. Pro přihlášení a odhlášení použít staging se syntetickými účty. Importovaný text je nedůvěryhodný vstup. Nesmí spouštět příkazy ani měnit cíle. Do modelu ani historie neposílat cookies, tokeny, těla odpovědí nebo osobní údaje. Odkaz na detail sestavit z ověřené adresy služby a ID běhu.

## Ověření prototypu

Importovat postupně úspěch, selhání, duplikát selhání a úspěšný retest. Očekáváme jedinou kartu s historií obnovy. Ověřit i neznámou kontrolu, chybějící spojení a vypnutý model. Nedostupný výsledek se nikdy nesmí zobrazit jako úspěch.

## Správa více klientů

- Každá zakázka má vlastní seznam schválených domén, služeb, prostředí, kontrol, intervalů, kontaktů a platnosti souhlasu. Při vypršení pozastavit plánování u poskytovatele a upozornit správce. Samostatný pentest vyžaduje zvlášť dohodnutý rozsah.
- Izolovat přístupy, historii, úkoly i kontext modelu podle klienta a projektu. ID klienta odvodit z nastavení konektoru. Deduplikaci vázat na klienta, projekt, zdroj a ID běhu.
- Oddělit externí dostupnost od interních dokladů o aktualizacích serveru a poslední ověřené obnově zálohy. Chybějící údaje označit jako neověřené.
- Měsíční report uvede pokrytí, výpadky, opravy, výsledky opakovaných kontrol a otevřené úkoly s odpovědnou osobou. Před odesláním vyžádat kontrolu správce. Zelený stav platí pouze pro uvedené kontroly.
- Test izolace použije dva klienty se stejným ID běhu. Výsledky se nesmějí sloučit ani objevit v cizím reportu. Při ukončení správy zrušit přístupy a uplatnit sjednanou dobu uchování.
