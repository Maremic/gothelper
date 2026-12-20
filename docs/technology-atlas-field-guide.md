# Technology Atlas — field guide

<!-- Generováno z docs/technology-atlas-catalog.json skriptem tools/atlas_field_guide.py. Neupravuj ručně: změň katalog a skript spusť znovu. -->

Katalog verze 3, aktualizace 2026-12-10, záznamů: 41.

Generic research candidates; selected internal code reviewed in authorized context, no proprietary code or production data included. Prefer open-source/free; verify licenses and versions before adoption. Czech fields (aliases_cs, body_cs, limits, not_worth_when, alternatives) are initial notes from the 2026-12-10 review, not benchmarks; trust them only as far as the entry status says.

## Stavy

- **discovered** – Nalezeno, nic neověřeno – jen tip k prozkoumání.
- **docs_checked** – Přečtená veřejná dokumentace; nic nenainstalováno ani nezměřeno.
- **prototyped** – Vyzkoušeno v pokusu (worktree), bez porovnání s výchozím stavem.
- **evaluated** – Změřeno proti výchozímu stavu; výsledek zapsán.
- **retained** – Přijato a používá se.
- **rejected** – Vyzkoušeno nebo posouzeno a odmítnuto; důvod zapsat, ať se nenavrhuje znovu.
- **archived** – Už neaktuální (nahrazeno, opuštěno).

Pilíře podle `docs/abyssa-operating-system-vision.md`: Command Center, Academy / Grimoire, Workshop, Creative Studio, Watchtower, Project & Business, Familiar.

## Přehled

| Id | Název | Pilíř | Stav |
|---|---|---|---|
| OPT-01 | Constraint programming / CP-SAT | Command Center | docs_checked |
| OPT-02 | Discrete event simulation | Command Center | discovered |
| OPT-03 | Routing and batching | Workshop | discovered |
| OPS-01 | Process mining | Watchtower | discovered |
| OPS-02 | Statistical process control | Watchtower | discovered |
| OPS-03 | Queueing theory | Command Center | discovered |
| DATA-01 | Columnar analytics | Watchtower | discovered |
| DATA-02 | Probabilistic entity resolution | Academy / Grimoire | discovered |
| DATA-03 | Forecasting and quantiles | Watchtower | discovered |
| DATA-04 | Survival analysis | Project & Business | discovered |
| DATA-05 | Data/model drift | Watchtower | docs_checked |
| COM-01 | Contribution margin and inventory economics | Project & Business | discovered |
| COM-02 | Price elasticity and markdown optimization | Project & Business | discovered |
| COM-03 | Recommendation systems | Project & Business | discovered |
| COM-04 | Hybrid retrieval | Academy / Grimoire | discovered |
| COM-05 | Experimentation and causal inference | Project & Business | discovered |
| COM-06 | Basket analysis | Project & Business | discovered |
| COM-07 | Web performance and accessibility | Project & Business | discovered |
| AG-01 | Desktop semantic automation | Workshop | docs_checked |
| AG-02 | Durable workflows | Command Center | discovered |
| AG-03 | Tracing | Watchtower | discovered |
| AG-04 | Dependency scheduling | Command Center | discovered |
| AG-05 | Contextual technology discovery | Academy / Grimoire | discovered |
| AG-06 | Resource isolation | Command Center | discovered |
| VIS-01 | GPU spatial typography | Creative Studio | discovered |
| VIS-02 | Graph visualization | Creative Studio | discovered |
| VIS-03 | Generative feedback and shaders | Creative Studio | discovered |
| VIS-04 | Spatial captures and models | Creative Studio | discovered |
| VIS-05 | Deep zoom | Creative Studio | discovered |
| VIS-06 | Emergent systems | Familiar | discovered |
| OPS-04 | Sessionization | Watchtower | discovered |
| OPT-04 | Uncertain bin packing | Workshop | discovered |
| DATA-06 | Pagination extraction and quantile regression | Academy / Grimoire | discovered |
| OPS-05 | Work measurement and earned standard hours | Project & Business | discovered |
| OPS-06 | ITSM and problem management | Academy / Grimoire | discovered |
| OPS-07 | Financial reconciliation | Project & Business | discovered |
| UX-01 | Information architecture and findability | Academy / Grimoire | discovered |
| UX-02 | Design governance | Familiar | discovered |
| COM-08 | Semantic SEO and link graph | Project & Business | discovered |
| AG-07 | Hybrid desktop computer use | Workshop | discovered |
| AG-08 | Developer experiment laboratory | Academy / Grimoire | discovered |

## OPT-01 — Constraint programming / CP-SAT

Najde rozvrh nebo přiřazení, které splní všechna tvrdá pravidla (směny, kapacity, termíny) a zároveň je co nejlepší podle zvoleného cíle.

- Stav: docs_checked (záznam zkontrolován 2026-12-10) · Pilíř: Command Center
- Nástroje: OR-Tools
- Hledat též: rozvrh směn, plánování, přiřazení úkolů, omezení, solver, optimalizace
- Kdy se hodí: Many hard constraints, shifts, assignments
- E-shop (příklad): Staffing by skills, breaks, deadlines and capacity
- Abyssa: Agent allocation under account and dependency limits
- Umělecký web (příklad): Constrained procedural layouts
- Ověření: Compare feasible schedules, objective and solver gap
- Co neumí: Neumí pravidla, která nejdou zapsat jako omezení; u velkých úloh může najít jen přibližné řešení v časovém limitu.
- Kdy se nevyplatí: Pár lidí nebo úkolů a pravidla se dají projít ručně či jednoduchým pravidlem.
- Alternativy: ruční pravidla / greedy, MiniZinc, Timefold
- Co už máme v kódu: Nic; workery rozděluje koordinátor ručně (connector/skills/koordinator).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - OR-Tools: Apache-2.0 (https://github.com/google/or-tools)
- Zdroj: https://developers.google.com/optimization/cp

## OPT-02 — Discrete event simulation

Na počítači přehraje provoz (příchody, obsluha, fronty) a ukáže, kde se tvoří úzká hrdla, ještě než se něco změní naostro.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Command Center
- Nástroje: SimPy
- Hledat též: simulace, fronta, úzké hrdlo, čekání, digitální dvojče, kapacita
- Kdy se hodí: Queues, variable service times, bottlenecks
- E-shop (příklad): Expedition and intake digital twin
- Abyssa: Agent queue and desktop resource contention
- Umělecký web (příklad): Simulated observatory
- Ověření: Compare throughput, p90 wait and utilization
- Co neumí: Výsledek je jen tak dobrý jako vstupní předpoklady o časech; neoptimalizuje sám, jen porovnává varianty.
- Kdy se nevyplatí: Proces je stabilní a stačí průměry nebo Littleův zákon (OPS-03).
- Alternativy: OPS-03 teorie front, tabulkový model, Salabim
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - SimPy: MIT (https://simpy.readthedocs.io/en/latest/about/license.html)
- Zdroj: https://simpy.readthedocs.io/

## OPT-03 — Routing and batching

Seskupí položky do dávek a seřadí je tak, aby se nachodilo co nejméně a stihly se termíny.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Workshop
- Nástroje: OR-Tools routing
- Hledat též: trasa, vychystávání, dávkování, sběr, pochůzky, sklad
- Kdy se hodí: Repeated walking or collection routes
- E-shop (příklad): Picking batches and warehouse travel
- Abyssa: Group desktop tasks by context
- Umělecký web (příklad): Spatial navigation
- Ověření: Compare distance and deadline misses
- Co neumí: Potřebuje vzdálenosti nebo mapu skladu; při častých změnách pořadí je přínos menší.
- Kdy se nevyplatí: Malý sklad nebo málo položek na objednávku.
- Alternativy: řazení podle polohy regálu, greedy nejbližší soused
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - OR-Tools: Apache-2.0 (https://github.com/google/or-tools)
- Zdroj: https://developers.google.com/optimization/routing

## OPS-01 — Process mining

Z logu událostí (případ, krok, čas) poskládá skutečný průběh procesu a ukáže varianty, smyčky a čekání.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Watchtower
- Nástroje: PM4Py
- Hledat též: procesy, tok objednávek, log událostí, průběh práce, opakované postupy
- Kdy se hodí: Event logs with case IDs and timestamps
- E-shop (příklad): Discover actual order and intake flows
- Abyssa: Discover repeated agent workflows
- Umělecký web (příklad): Explore archive paths with consent
- Ověření: Compare variants and rework
- Co neumí: Potřebuje stabilní ID případu a časy kroků; neví, co se dělo mimo log.
- Kdy se nevyplatí: Proces má pár kroků a je vidět i bez analýzy.
- Alternativy: DuckDB dotazy nad logem (DATA-01), Celonis (placené)
- Co už máme v kódu: Kroky session se zapisují do prehled/<den>.tsv (connector/connect.py); process mining nad nimi není.
- Cena: Zdarma (open source, viz licence). Pozor: AGPL-3.0 omezuje šíření upraveného kódu.
- Licence:
  - PM4Py: AGPL-3.0 (https://github.com/process-intelligence-solutions/pm4py)
- Zdroj: https://pm4py.fit.fraunhofer.de/

## OPS-02 — Statistical process control

Statistické regulační diagramy (EWMA, CUSUM) rozliší běžné kolísání od skutečné změny, třeba zpomalení práce nebo zaseknutí.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Watchtower
- Nástroje: EWMA, CUSUM, control charts
- Hledat též: regulační diagram, výkyvy, zpomalení, odchylka, statistika rychlosti, hlídání trendu
- Kdy se hodí: Noisy speed metrics or sudden changes
- E-shop (příklad): Warehouse speed analysis: compare like tasks, quality and uncertainty
- Abyssa: Detect session stalls and regressions
- Umělecký web (příklad): Signal anomaly studies
- Ověření: False alarm rate, quality-adjusted throughput
- Co neumí: Předpokládá srovnatelné úkoly; při míchání různě těžké práce hlásí falešné poplachy.
- Kdy se nevyplatí: Málo dat (desítky měření) nebo jednorázová akce.
- Alternativy: pevný práh, klouzavý průměr, DATA-05 drift
- Co už máme v kódu: windows/Health.cs hlásí „stojí“ podle pevného prahu minut (nastavení zaseknuti), bez statistiky.
- Cena: Metoda – bez licence a ceny; náklad je jen čas na zavedení.
- Zdroj: https://www.itl.nist.gov/div898/handbook/pmc/section3/pmc3.htm

## OPS-03 — Queueing theory

Littleův zákon: rozpracované = příchody × doba průběhu. Rychle ukáže, kolik souběžné práce systém unese a jak dlouho se bude čekat.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Command Center
- Nástroje: Little's law, Erlang models
- Hledat též: fronta, průběžná doba, rozpracovanost, nedodělky, kapacita, souběžnost
- Kdy se hodí: Backlog and lead time
- E-shop (příklad): Capacity and dispatch promises
- Abyssa: Agent concurrency and backpressure
- Umělecký web (příklad): Signal queues
- Ověření: Validate steady-state assumptions
- Co neumí: Platí pro průměry v ustáleném stavu; neřekne nic o špičkách a rozptylu.
- Kdy se nevyplatí: Krátkodobé výkyvy nebo jednotlivé zakázky.
- Alternativy: OPT-02 simulace, měření p90 doby
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Metoda – bez licence a ceny; náklad je jen čas na zavedení.
- Zdroj: https://en.wikipedia.org/wiki/Little%27s_law

## DATA-01 — Columnar analytics

Lokální sloupcové databáze rychle spočítají souhrny nad velkými soubory (CSV, Parquet) bez serveru.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Watchtower
- Nástroje: DuckDB / Polars
- Hledat též: analytika, velké exporty, pomalé SQL, statistika session, sloupcová databáze
- Kdy se hodí: Large exports or slow analytical SQL
- E-shop (příklad): Margin, inventory and operational analysis
- Abyssa: Local session analytics
- Umělecký web (příklad): Archive exploration
- Ověření: Benchmark against existing SQL
- Co neumí: Nejsou na souběžné zápisy z více procesů ani jako transakční úložiště aplikace.
- Kdy se nevyplatí: Data se vejdou do tabulky a stačí jednoduchý dotaz.
- Alternativy: SQLite, pandas
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - DuckDB: MIT (https://github.com/duckdb/duckdb)
  - Polars: MIT (https://github.com/pola-rs/polars)
- Zdroj: https://duckdb.org/docs/stable/

## DATA-02 — Probabilistic entity resolution

Pravděpodobnostní párování najde duplicitní záznamy i bez spolehlivého ID a ke každé dvojici dá míru jistoty.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Academy / Grimoire
- Nástroje: Splink
- Hledat též: duplicity, párování záznamů, slučování, shoda vydání, deduplikace
- Kdy se hodí: Duplicate records without reliable IDs
- E-shop (příklad): Book edition matching beyond ISBN
- Abyssa: Deduplicate knowledge entries
- Umělecký web (příklad): Source deduplication
- Ověření: Precision/recall on labeled pairs
- Co neumí: Potřebuje ruční kontrolu nejistých dvojic a dobře zvolená porovnávací pole.
- Kdy se nevyplatí: Existuje spolehlivý klíč (ISBN, EAN) nebo jde o stovky záznamů.
- Alternativy: přesná shoda + RapidFuzz, ruční kontrola
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - Splink: MIT (https://github.com/moj-analytical-services/splink)
- Zdroj: https://splink.readthedocs.io/

## DATA-03 — Forecasting and quantiles

Předpověď s rozpětím (např. 10.–90. percentil) místo jednoho čísla, aby plán počítal s nejistotou.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Watchtower
- Nástroje: statsmodels / LightGBM
- Hledat též: předpověď, poptávka, odhad doby, interval spolehlivosti, kvantily
- Kdy se hodí: Variable demand and uncertain duration
- E-shop (příklad): Workload and dispatch prediction intervals
- Abyssa: Agent duration estimates
- Umělecký web (příklad): Observation series
- Ověření: Rolling time split, calibration, MAE
- Co neumí: Potřebuje historii; na zlomy (nový produkt, změna procesu) reaguje pozdě.
- Kdy se nevyplatí: Krátká historie nebo stačí hrubý odhad.
- Alternativy: medián a percentily z historie, naivní sezónní model
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - statsmodels: BSD-3-Clause (https://github.com/statsmodels/statsmodels)
  - LightGBM: MIT (https://github.com/lightgbm-org/LightGBM)
- Zdroj: https://www.statsmodels.org/stable/generated/statsmodels.regression.quantile_regression.QuantReg.html

## DATA-04 — Survival analysis

Analýza přežití správně počítá i s položkami, které se ještě neprodaly (cenzurovaná data), takže odhad doby do prodeje není zkreslený.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Project & Business
- Nástroje: lifelines
- Hledat též: doba do prodeje, stárnutí zásob, neprodané, doba dokončení, přežití
- Kdy se hodí: Unsold items or incomplete durations
- E-shop (příklad): Time to sale and stock aging with censoring
- Abyssa: Time to completion or abandonment
- Umělecký web (příklad): Persistence of simulated signals
- Ověření: Calibration and censored validation
- Co neumí: Nevysvětlí příčinu; s malým počtem událostí jsou odhady široké.
- Kdy se nevyplatí: Skoro všechny položky už událost mají (prodáno, dokončeno).
- Alternativy: průměr jen z prodaných (zkreslený), statsmodels
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - lifelines: MIT (https://github.com/CamDavidsonPilon/lifelines)
- Zdroj: https://lifelines.readthedocs.io/

## DATA-05 — Data/model drift

Hlídá, jestli se vstupní data nebo kvalita modelu v čase nemění, aby se včas poznalo, že model přestal sedět.

- Stav: docs_checked (záznam zkontrolován 2026-12-10) · Pilíř: Watchtower
- Nástroje: Evidently
- Hledat též: drift, změna dat, kvalita modelu, monitoring modelu
- Kdy se hodí: Changing input distributions or model quality
- E-shop (příklad): Monitor pricing and demand models
- Abyssa: Monitor agent recommendation quality
- Umělecký web (příklad): Compare experimental distributions
- Ověření: Drift is not proof of failure; validate outcomes
- Co neumí: Upozorní na změnu, ale neřekne, jestli vadí; potřebuje referenční období.
- Kdy se nevyplatí: Žádný model v provozu nebo se přetrénovává pokaždé.
- Alternativy: OPS-02 regulační diagramy, ruční porovnání histogramů
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - Evidently: Apache-2.0 (https://github.com/evidentlyai/evidently)
- Zdroj: https://github.com/evidentlyai/evidently

## COM-01 — Contribution margin and inventory economics

Seřadí sortiment podle skutečného příspěvku po odečtení nákladů na manipulaci a sklad (ABC/XYZ, GMROI), ne jen podle tržeb.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Project & Business
- Nástroje: ABC/XYZ, GMROI, marginal cost
- Hledat též: marže, zásoby, ABC analýza, příspěvek na úhradu, náklady skladu, ziskovost
- Kdy se hodí: Revenue rises without profit or space is scarce
- E-shop (příklad): Rank inventory policies by net contribution after handling and storage
- Abyssa: Prioritize work by benefit and cost
- Umělecký web (příklad): Resource allocation experiments
- Ověření: Margin per item and constrained resource, not revenue alone
- Co neumí: Bez spolehlivých nákladů na položku je výsledek jen odhad.
- Kdy se nevyplatí: Náklady se nedají přiřadit k položkám.
- Alternativy: tržby po kategoriích, DATA-01 analytika
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Metoda – bez licence a ceny; náklad je jen čas na zavedení.
- Zdroj: https://en.wikipedia.org/wiki/Gross_margin_return_on_inventory_investment (Obecný zdroj k metodě; odborný přímý zdroj zatím chybí.)

## COM-02 — Price elasticity and markdown optimization

Odhadne, jak cena ovlivní prodej, a navrhne plán slev, který udrží marži a zároveň uvolní staré zásoby.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Project & Business
- Nástroje: Regression, constrained optimization
- Hledat též: sleva, cenová elasticita, výprodej, staré zásoby, cenotvorba
- Kdy se hodí: Old stock or price changes
- E-shop (příklad): Test discount schedules with margin and sell-through constraints
- Abyssa: Not primary
- Umělecký web (příklad): Economic simulations
- Ověření: Randomized or credible causal comparison; avoid naive correlation
- Co neumí: Potřebuje cenové změny v historii; u unikátních kusů (použité knihy, sběratelské zboží) je dat málo.
- Kdy se nevyplatí: Každý kus je unikát nebo se cena skoro nemění.
- Alternativy: pravidlo stáří → sleva, COM-05 test
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - statsmodels: BSD-3-Clause (https://github.com/statsmodels/statsmodels)
- Zdroj: https://www.statsmodels.org/stable/regression.html

## COM-03 — Recommendation systems

Z nákupů a prohlížení doporučí související položky (kolaborativní filtrování).

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Project & Business
- Nástroje: implicit / LightFM
- Hledat též: doporučování, podobné knihy, související, zákazníci také koupili, doporučení nástrojů
- Kdy se hodí: Sparse customer-item interactions
- E-shop (příklad): Related books, author discovery, complementary baskets
- Abyssa: Recommend tools from local context
- Umělecký web (příklad): Related research trails
- Ověření: Temporal holdout, coverage, diversity, margin and returns
- Co neumí: Studený start: nové položky a zákazníci bez historie nedostanou dobré návrhy.
- Kdy se nevyplatí: Málo interakcí; lépe poslouží pravidla (stejný autor, kategorie).
- Alternativy: COM-06 košíková analýza, obsahová podobnost
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - implicit: MIT (https://github.com/benfred/implicit)
  - LightFM: Apache-2.0 (https://github.com/lyst/lightfm) – Poslední změna v repu 2024-07 – málo udržované.
- Zdroj: https://benfred.github.io/implicit/

## COM-04 — Hybrid retrieval

Spojí přesné hledání slov (BM25) s významovým (embeddingy) a výsledky sloučí (RRF), takže najde přesný titul i synonymum.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Academy / Grimoire
- Nástroje: BM25, embeddings, RRF, reranking
- Hledat též: vyhledávání, fulltext, synonyma, našeptávač, relevance, hybridní hledání
- Kdy se hodí: Search misses synonyms or exact titles
- E-shop (příklad): Catalog search with ISBN/exact-match priority
- Abyssa: Local knowledge retrieval
- Umělecký web (příklad): Archive search
- Ověření: NDCG, exact-title recall, latency
- Co neumí: Embeddingy potřebují model a přepočet; ladění relevance vyžaduje testovací dotazy.
- Kdy se nevyplatí: Malý katalog, kde stačí fulltext s aliasy.
- Alternativy: SQLite FTS5 (AG-05), Meilisearch, Typesense
- Co už máme v kódu: windows/Toolbox.cs hledá podřetězcem bez diakritiky (Fold), bez řazení podle relevance.
- Cena: Elasticsearch: licence a cena RRF neověřeny. Metody BM25/RRF samy jsou bez licence.
- Licence:
  - Elasticsearch: neověřeno (https://github.com/elastic/elasticsearch) – GitHub licenci neurčil (NOASSERTION); před použitím přečíst soubor LICENSE. Je-li RRF v placené úrovni, neověřeno.
- Zdroj: https://www.elastic.co/guide/en/elasticsearch/reference/current/rrf.html

## COM-05 — Experimentation and causal inference

Poctivě změří, jestli změna (cena, vzhled, doporučení) opravdu pomohla, a oddělí její vliv od náhody a sezóny.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Project & Business
- Nástroje: A/B tests, CUPED, DoWhy
- Hledat též: A/B test, experiment, dopad změny, kauzalita, měření účinku
- Kdy se hodí: Unclear effect of changes
- E-shop (příklad): Test checkout, recommendations, presentation and pricing
- Abyssa: Compare assistant interventions
- Umělecký web (příklad): Voluntary experience studies
- Ověření: Predefine outcome, sample size, guardrails; no peeking
- Co neumí: Potřebuje dost návštěv nebo objednávek; malý provoz dá neprůkazné výsledky.
- Kdy se nevyplatí: Málo provozu nebo změna je zjevně nutná (oprava chyby).
- Alternativy: před/po s kontrolní skupinou, CUPED v SQL
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - DoWhy: MIT (https://github.com/py-why/dowhy)
- Zdroj: https://www.pywhy.org/dowhy/

## COM-06 — Basket analysis

Najde položky a kategorie, které se často kupují spolu (FP-growth), jako podklad pro balíčky a odkazy.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Project & Business
- Nástroje: FP-growth / mlxtend
- Hledat též: košík, kupováno spolu, balíčky, asociační pravidla, související kategorie
- Kdy se hodí: Co-purchased items
- E-shop (příklad): Bundles and related categories
- Abyssa: Common tool sequences
- Umělecký web (příklad): Co-occurring concepts
- Ověření: Lift, support, temporal validation
- Co neumí: Ukazuje souvislost, ne příčinu; vzácné kombinace zahltí výsledky.
- Kdy se nevyplatí: Objednávky mají většinou jednu položku.
- Alternativy: COM-03 doporučování, SQL počítání dvojic
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - mlxtend: neověřeno (https://github.com/rasbt/mlxtend) – GitHub licenci neurčil (NOASSERTION); před použitím přečíst soubor LICENSE.
- Zdroj: https://rasbt.github.io/mlxtend/

## COM-07 — Web performance and accessibility

Změří rychlost a přístupnost stránek (LCP, INP, CLS, axe) a ukáže, co brzdí nákup.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Project & Business
- Nástroje: Lighthouse, Web Vitals, axe-core
- Hledat též: rychlost webu, přístupnost, Core Web Vitals, pokladna, měření výkonu
- Kdy se hodí: Slow pages or checkout friction
- E-shop (příklad): Measure LCP, INP, CLS and conversion
- Abyssa: Accessible desktop surfaces
- Umělecký web (příklad): Keep experimental visuals usable
- Ověření: Field metrics and accessibility tests
- Co neumí: Laboratorní měření se liší od reálných uživatelů; automatika najde jen část chyb přístupnosti.
- Kdy se nevyplatí: Web má minimum návštěv nebo jde o interní nástroj.
- Alternativy: PageSpeed Insights, ruční kontrola klávesnicí
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - Lighthouse: Apache-2.0 (https://github.com/GoogleChrome/lighthouse)
  - web-vitals: Apache-2.0 (https://github.com/GoogleChrome/web-vitals)
  - axe-core: MPL-2.0 (https://github.com/dequelabs/axe-core)
- Zdroj: https://web.dev/vitals/

## AG-01 — Desktop semantic automation

Windows UI Automation čte a ovládá prvky oken podle významu (tlačítko, text), ne podle souřadnic.

- Stav: docs_checked (záznam zkontrolován 2026-12-10) · Pilíř: Workshop
- Nástroje: Windows UI Automation
- Hledat též: ovládání oken, UI Automation, čtení obrazovky, automatizace plochy
- Kdy se hodí: Need to inspect or control windows
- E-shop (příklad): Test internal tools
- Abyssa: Permission-scoped semantic desktop control
- Umělecký web (příklad): Not primary
- Ověření: Selector reliability, confirmation and emergency stop
- Co neumí: Aplikace bez přístupnostního stromu (hry, některé Electron/Canvas) neumí.
- Kdy se nevyplatí: Existuje API nebo CLI dané aplikace.
- Alternativy: AG-07 hybridní ovládání, API aplikace
- Co už máme v kódu: windows/TerminalText.cs čte text terminálu přes UI Automation (AutomationElement).
- Cena: Součást Windows – bez licence a ceny.
- Zdroj: https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-uiautomationoverview

## AG-02 — Durable workflows

Dlouhé úlohy se ukládají po krocích, takže po pádu nebo restartu pokračují tam, kde skončily.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Command Center
- Nástroje: Temporal / state machines
- Hledat též: dlouhé úlohy, opakování po chybě, stavový automat, odolné workflow, checkpoint
- Kdy se hodí: Long jobs, retries, crashes
- E-shop (příklad): Feed and dispatch jobs
- Abyssa: Agent orchestration with checkpoints
- Umělecký web (příklad): Long-running imports
- Ověření: Idempotency, recovery and cancellation tests
- Co neumí: Vyžaduje běžící server a deterministický kód workflow; na malé úlohy je těžkopádný.
- Kdy se nevyplatí: Úlohy trvají minuty a dají se bezpečně spustit znovu.
- Alternativy: stavový automat v SQLite, fronta s opakováním
- Co už máme v kódu: Nic z Temporalu; navázání session řeší předávka a řetězy ~/.gothelper/retezy (mcp__gothelper__continue, tests/retez_check.py).
- Cena: Server zdarma (MIT); Temporal Cloud je placený – cena neověřena.
- Licence:
  - Temporal: MIT (https://github.com/temporalio/temporal)
- Zdroj: https://docs.temporal.io/

## AG-03 — Tracing

Trasování zaznamená, kolik času strávil každý krok napříč komponentami, a ukáže, kde to vázne.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Watchtower
- Nástroje: OpenTelemetry
- Hledat též: trasování, latence, kde to vázne, telemetrie, doba nástrojů
- Kdy se hodí: Unknown latency across components
- E-shop (příklad): Trace order and job lifecycle
- Abyssa: Agent spans, tool latency, retries
- Umělecký web (příklad): Renderer diagnostics
- Ověření: Trace completeness and overhead
- Co neumí: Potřebuje úložiště a prohlížeč tras; instrumentace přidává práci.
- Kdy se nevyplatí: Jediný proces, kde stačí log s časy.
- Alternativy: log událostí s časy, DATA-01 analytika logu
- Co už máme v kódu: Jen přehled dne prehled/<den>.tsv (connector/connect.py), bez trasování.
- Cena: Zdarma (open source, viz licence).
- Licence:
  - OpenTelemetry: Apache-2.0 (https://github.com/open-telemetry/opentelemetry-specification)
- Zdroj: https://opentelemetry.io/docs/

## AG-04 — Dependency scheduling

Úkoly a jejich závislosti jako graf: topologické řazení dá pořadí, kritická cesta ukáže, co zdržuje konec.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Command Center
- Nástroje: DAG, topological sort, critical path
- Hledat též: závislosti, pořadí úkolů, kritická cesta, graf úkolů, souběh workerů
- Kdy se hodí: Tasks depend on other tasks
- E-shop (příklad): Job sequencing
- Abyssa: Worktree workers and agent dependencies
- Umělecký web (příklad): Research pipeline
- Ověření: Makespan, cycle detection, failure propagation
- Co neumí: Neřeší kapacitu lidí a strojů (to OPT-01); graf musí někdo udržovat.
- Kdy se nevyplatí: Pár nezávislých úkolů.
- Alternativy: ruční pořadí, graphlib ze standardní knihovny Pythonu
- Co už máme v kódu: Nic; koordinátor (connector/skills/koordinator) nemá graf závislostí.
- Cena: Zdarma (open source, viz licence).
- Licence:
  - NetworkX: neověřeno (https://github.com/networkx/networkx) – GitHub licenci neurčil (NOASSERTION); před použitím přečíst soubor LICENSE.
- Zdroj: https://networkx.org/documentation/stable/

## AG-05 — Contextual technology discovery

Lokální fulltext (SQLite FTS5) najde k zadání vhodné záznamy atlasu, i česky a bez diakritiky.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Academy / Grimoire
- Nástroje: SQLite FTS5, embeddings, hybrid ranking
- Hledat též: hledání v atlasu, doporučení techniky, znalosti, fulltext, rada, katalog
- Kdy se hodí: Repeated tasks or unfamiliar problem patterns
- E-shop (příklad): Suggest applicable methods to developers
- Abyssa: Match local task descriptions to atlas entries
- Umělecký web (příklad): Discover related experiments
- Ověření: Precision of suggestions, dismissals, privacy
- Co neumí: Hledá slova, ne význam; bez českých aliasů nenajde anglické záznamy.
- Kdy se nevyplatí: Katalog má jednotky záznamů.
- Alternativy: COM-04 hybridní hledání, embeddingy (sqlite-vec)
- Co už máme v kódu: Nic; windows/Toolbox.cs hledá podřetězcem (Fold). Plán K3 v docs/atlas-plan-academy.md (větev atlas-plan-academy).
- Cena: Zdarma (public domain), součást Pythonu.
- Licence:
  - SQLite: Public domain (https://www.sqlite.org/copyright.html)
- Zdroj: https://www.sqlite.org/fts5.html

## AG-06 — Resource isolation

Omezí paměť a CPU skupiny procesů a při ukončení uklidí i potomky (Job Objects ve Windows, cgroups v Linuxu).

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Command Center
- Nástroje: Windows Job Objects, cgroups
- Hledat též: izolace, limit paměti, zabití procesů, uklid potomků, cgroups
- Kdy se hodí: Runaway subprocesses or memory pressure
- E-shop (příklad): Isolate batch jobs
- Abyssa: Limit agent processes and clean up children
- Umělecký web (příklad): Isolate experiment builds
- Ověření: Resource limits and cleanup
- Co neumí: Job Objects nevidí procesy ve WSL (běží ve VM); tam je potřeba cgroups (systemd-run --user).
- Kdy se nevyplatí: Procesy jsou krátké a uklidí se samy.
- Alternativy: Process.Kill s časovým limitem, systemd-run --user
- Co už máme v kódu: Jen Process.Kill po timeoutu (např. windows/Continue.cs, windows/ProdSsh.cs); Job Objects ani cgroups nejsou.
- Cena: Součást Windows a Linuxu – bez licence a ceny.
- Zdroj: https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects

## VIS-01 — GPU spatial typography

Vykreslí text v 3D scéně ostře a rychle na GPU.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Creative Studio
- Nástroje: Three.js / Troika
- Hledat též: 3D text, prostorová typografie, WebGL, efekt písma
- Kdy se hodí: Text needs spatial presentation
- E-shop (příklad): Optional collectible presentation
- Abyssa: Ambient UI
- Umělecký web (příklad): Thought Chamber
- Ověření: FPS, legibility, fallback
- Co neumí: Webová technologie; do WPF aplikace jen přes WebView.
- Kdy se nevyplatí: Běžné UI, kde stačí 2D text.
- Alternativy: CSS 3D transformace, WPF 3D
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - Three.js: MIT (https://github.com/mrdoob/three.js)
  - Troika: MIT (https://github.com/protectwise/troika)
- Zdroj: https://protectwise.github.io/troika/troika-three-text/

## VIS-02 — Graph visualization

Zobrazí vztahy (knihy–autoři, agenti–závislosti) jako interaktivní síť.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Creative Studio
- Nástroje: D3-force / Cytoscape.js / Sigma.js
- Hledat též: graf vztahů, síť, vizualizace závislostí, uzly a hrany
- Kdy se hodí: Relationships hidden in tables
- E-shop (příklad): Book and edition networks
- Abyssa: Agent dependency graph
- Umělecký web (příklad): Semantic constellations
- Ověření: Graph readability and scale
- Co neumí: Velké sítě jsou nepřehledné; rozložení se při každém běhu liší.
- Kdy se nevyplatí: Vztahů je málo nebo stačí tabulka.
- Alternativy: tabulka s odkazy, Graphviz
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - D3: ISC (https://github.com/d3/d3)
  - Cytoscape.js: MIT (https://github.com/cytoscape/cytoscape.js)
  - Sigma.js: MIT (https://github.com/jacomyal/sigma.js)
- Zdroj: https://d3js.org/d3-force

## VIS-03 — Generative feedback and shaders

Živé generativní efekty na GPU (shadery) pro vizuální experimenty a podklady.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Creative Studio
- Nástroje: Hydra / GLSL / WebGPU
- Hledat též: shader, generativní grafika, vizuální experiment, efekty
- Kdy se hodí: Procedural visual experiments
- E-shop (příklad): Marketing assets offline
- Abyssa: Organic desktop effects
- Umělecký web (příklad): Residual memory and patina
- Ověření: GPU budget and reduced motion
- Co neumí: Náročné na GPU; výsledky se špatně přenášejí do WPF.
- Kdy se nevyplatí: Statický obrázek nebo hotový asset.
- Alternativy: předrenderované video, WPF efekty
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence). Hydra je AGPL-3.0.
- Licence:
  - Hydra: AGPL-3.0 (https://github.com/hydra-synth/hydra)
- Zdroj: https://hydra.ojack.xyz/

## VIS-04 — Spatial captures and models

Prohlížení reálných předmětů a prostorů jako 3D modelu nebo splat scény.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Creative Studio
- Nástroje: glTF / Gaussian splatting / SuperSplat
- Hledat též: 3D model, sken objektu, gaussovské splaty, prohlížení předmětu
- Kdy se hodí: Need to explore real objects or spaces
- E-shop (příklad): Collectible models
- Abyssa: Spatial desktop experiments
- Umělecký web (příklad): Liminal spaces
- Ověření: Asset size, provenance and device compatibility
- Co neumí: Pořízení skenu je pracné; soubory jsou velké.
- Kdy se nevyplatí: Stačí fotografie z několika stran.
- Alternativy: galerie fotek, VIS-05 deep zoom
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - glTF: neověřeno (https://github.com/KhronosGroup/glTF) – GitHub licenci neurčil (NOASSERTION); před použitím přečíst soubor LICENSE.
  - SuperSplat: MIT (https://github.com/playcanvas/supersplat)
- Zdroj: https://superspl.at/

## VIS-05 — Deep zoom

Plynulé přibližování velkých obrázků po dlaždicích (grafiky, detail poškození knihy).

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Creative Studio
- Nástroje: OpenSeadragon
- Hledat též: přiblížení, velký obrázek, detail, deep zoom, stav knihy
- Kdy se hodí: Large images with fine detail
- E-shop (příklad): Historical prints and book condition
- Abyssa: Screenshot inspection
- Umělecký web (příklad): Archival photographs
- Ověření: Tile loading and detail visibility
- Co neumí: Obrázky je nutné předem rozřezat na dlaždice.
- Kdy se nevyplatí: Obrázky malé rozlišení.
- Alternativy: obyčejná lupa, odkaz na plné rozlišení
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - OpenSeadragon: BSD-3-Clause (https://github.com/openseadragon/openseadragon)
- Zdroj: https://openseadragon.github.io/

## VIS-06 — Emergent systems

Jednoduchá lokální pravidla (buněčné automaty, hejna, reakce–difuze) vytvářejí živé organické vzory.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Familiar
- Nástroje: DLA, Gray-Scott, cellular automata, boids
- Hledat též: emergentní vzory, buněčné automaty, hejna, organický efekt, procedurální
- Kdy se hodí: Local rules generate global patterns
- E-shop (příklad): Procedural visual assets
- Abyssa: Ambient corruption
- Umělecký web (příklad): Living projections
- Ověření: Reproducibility and performance
- Co neumí: Těžko se ladí do předem daného vzhledu; může zatěžovat CPU.
- Kdy se nevyplatí: Stačí ručně kreslený nebo předrenderovaný efekt.
- Alternativy: VIS-03 shadery, předrenderovaná animace
- Co už máme v kódu: windows/EdgeTentacles.cs má efekt „poškozeného systému“ (posun kanálů), bez emergentních pravidel.
- Cena: Metoda – bez licence a ceny; náklad je jen čas na zavedení.
- Zdroj: https://natureofcode.com/ (Kniha The Nature of Code, ne software.)

## OPS-04 — Sessionization

Rozdělí proud událostí na sezení podle mezer v čase (SQL LAG a okna), aby šlo měřit délku práce.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Watchtower
- Nástroje: SQL LAG, window functions, DuckDB
- Hledat též: délka session, intervaly mezi kroky, seskupení událostí, sessionizace, doba práce
- Kdy se hodí: Event timestamps and mixed activities
- E-shop (příklad): Warehouse speed analysis: cache identity, N-1 intervals, stable event IDs, midnight and late corrections
- Abyssa: Agent session durations
- Ověření: Compare batch/single parity and synthetic edge cases
- Co neumí: Mezera v logu neznamená nečinnost; práce mimo log se nezapíše.
- Kdy se nevyplatí: Události už nesou ID session.
- Alternativy: SQLite okenní funkce, Python itertools
- Co už máme v kódu: windows/DayOverview.cs seskupuje přehled dne podle session z prehled/<den>.tsv.
- Cena: Zdarma (open source, viz licence).
- Licence:
  - DuckDB: MIT (https://github.com/duckdb/duckdb)
- Pozor: Do not equate unobserved work with inactivity
- Zdroj: https://duckdb.org/docs/stable/sql/functions/window_functions

## OPT-04 — Uncertain bin packing

Rozdělí položky do přihrádek nebo krabic podle rozměrů, i když jsou rozměry jen přibližné.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Workshop
- Nástroje: OR-Tools, greedy first fit
- Hledat též: balení, přihrádky vozíku, bin packing, rozměry, rozdělení do krabic
- Kdy se hodí: Cart compartments and uncertain dimensions
- E-shop (příklad): Compare priority-first fit to snapshot solver with atomic commit
- Abyssa: Resource packing
- Ověření: Overflow, exact fit, concurrency, deadlines and runtime
- Co neumí: Nejisté rozměry vyžadují rezervu; řešič neví o křehkosti a pořadí.
- Kdy se nevyplatí: Málo položek nebo velké přihrádky.
- Alternativy: greedy first fit podle priority
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - OR-Tools: Apache-2.0 (https://github.com/google/or-tools)
- Pozor: Greedy fallback; preserve order integrity
- Zdroj: https://developers.google.com/optimization/pack/bin_packing

## DATA-06 — Pagination extraction and quantile regression

Nejdřív strojově rozebere zápis rozsahu (stránky, svazky), pak z něj odhadne fyzickou tloušťku s rozpětím.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Academy / Grimoire
- Nástroje: Lark, Pandera, statsmodels, scikit-learn
- Hledat též: stránkování, počet stran, tloušťka knihy, parsování údajů, kvantilová regrese
- Kdy se hodí: Messy pagination and uncertain thickness
- E-shop (příklad): Separate parsing from physical model; verify cover units and inclusive volume ranges
- Abyssa: Extract structured metadata
- Ověření: Measured edition holdout, MAE and underestimation calibration
- Co neumí: Neobvyklé zápisy parser nezachytí; horní kvantily nelze prostě sčítat.
- Kdy se nevyplatí: Rozměry jsou změřené.
- Alternativy: regulární výrazy + tabulka průměrů
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - Lark: MIT (https://github.com/lark-parser/lark)
  - Pandera: MIT (https://github.com/unionai-oss/pandera)
  - statsmodels: BSD-3-Clause (https://github.com/statsmodels/statsmodels)
  - scikit-learn: BSD-3-Clause (https://github.com/scikit-learn/scikit-learn)
- Pozor: Do not sum upper quantiles blindly
- Zdroj: https://www.statsmodels.org/stable/generated/statsmodels.regression.quantile_regression.QuantReg.html

## OPS-05 — Work measurement and earned standard hours

Odhadne náročnost typů úkolů zvlášť od lidí, kteří je dělají, aby se plánovalo podle práce, ne podle osob.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Project & Business
- Nástroje: statsmodels, PyMC, robust regression
- Hledat též: náročnost úkolu, normohodiny, výkon práce, odhad pracnosti
- Kdy se hodí: Mixed task difficulty and flexible shifts
- E-shop (příklad): Estimate task complexity separately from worker forecast and compensation
- Abyssa: Estimate task effort, not employee ranking
- Ověření: Shadow comparison, quality, coverage and uncertainty
- Co neumí: Snadno sklouzne k hodnocení lidí; potřebuje lidskou kontrolu a citlivá data.
- Kdy se nevyplatí: Úkoly jsou podobné nebo je jich málo.
- Alternativy: medián doby podle typu úkolu
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - statsmodels: BSD-3-Clause (https://github.com/statsmodels/statsmodels)
  - PyMC: neověřeno (https://github.com/pymc-devs/pymc) – GitHub licenci neurčil (NOASSERTION); před použitím přečíst soubor LICENSE.
- Pozor: No automatic personal pay target escalation; human review
- Zdroj: https://www.pymc.io/projects/docs/en/stable/learn.html

## OPS-06 — ITSM and problem management

Najde podobná hlášení a dotazy (BM25, shlukování), propojí je s příčinou a návodem.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Academy / Grimoire
- Nástroje: BM25, TF-IDF, HDBSCAN, DuckDB
- Hledat též: opakované chyby, příbuzné hlášení, problem management, podobné dotazy, znalostní báze
- Kdy se hodí: Repeated issue reports and chat questions
- E-shop (příklad): Link incidents, root causes, tasks and guides with permissions
- Abyssa: Retrieve related resolved issues
- Ověření: Duplicate precision, recurrence and resolution time
- Co neumí: Shluky je nutné kontrolovat ručně; soukromé chaty vyžadují řízení přístupu.
- Kdy se nevyplatí: Hlášení je málo a pamatují se.
- Alternativy: fulltext nad úkoly, ruční štítky
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - HDBSCAN: BSD-3-Clause (https://github.com/scikit-learn-contrib/hdbscan)
  - scikit-learn: BSD-3-Clause (https://github.com/scikit-learn/scikit-learn)
  - DuckDB: MIT (https://github.com/duckdb/duckdb)
- Pozor: Human review, private chat access controls
- Zdroj: https://scikit-learn.org/stable/modules/clustering.html

## OPS-07 — Financial reconciliation

Spáruje platby s doklady: nejdřív přesně, pak podobností textu a částky, zbytek jako výjimky pro člověka.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Project & Business
- Nástroje: RapidFuzz, OR-Tools, rules engine
- Hledat též: párování plateb, nespárované platby, rekonciliace, účetní výjimky
- Kdy se hodí: Unmatched payments and multiple sources
- E-shop (příklad): Exact match then fuzzy candidates and constrained assignment; exception center
- Abyssa: Match local records
- Ověření: False matches, conservation, idempotency
- Co neumí: Nejednoznačné dvojice nesmí jít automaticky do účetnictví.
- Kdy se nevyplatí: Platby nesou spolehlivý variabilní symbol.
- Alternativy: přesná shoda VS + ruční zbytek
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - RapidFuzz: MIT (https://github.com/rapidfuzz/RapidFuzz)
  - OR-Tools: Apache-2.0 (https://github.com/google/or-tools)
- Pozor: No ambiguous automatic posting
- Zdroj: https://github.com/rapidfuzz/RapidFuzz

## UX-01 — Information architecture and findability

Uživatel najde funkci hledáním přes aliasy a úkoly místo procházení menu.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Academy / Grimoire
- Nástroje: MiniSearch, Fuse.js, tree testing
- Hledat též: najít funkci, menu, navigace, aliasy, vyhledávání v aplikaci
- Kdy se hodí: Users cannot find functions despite menu redesign
- E-shop (příklad): Extend existing registry with aliases, tasks, contextual links and stable navigation
- Abyssa: Search tools and rituals
- Ověření: Task completion, time to find, zero results
- Co neumí: Hledání neřeší oprávnění; aliasy je nutné udržovat.
- Kdy se nevyplatí: Funkcí je pár a menu je přehledné.
- Alternativy: AG-05 FTS5, tree testing navigace
- Co už máme v kódu: windows/Toolbox.cs hledá v návodech podřetězcem bez diakritiky (Fold).
- Cena: Zdarma (open source, viz licence).
- Licence:
  - MiniSearch: MIT (https://github.com/lucaong/minisearch) – Poslední změna v repu 2025-09.
  - Fuse.js: Apache-2.0 (https://github.com/krisk/Fuse)
- Pozor: Permissions enforced separately; avoid moving menus
- Zdroj: https://github.com/lucaong/minisearch

## UX-02 — Design governance

Katalog komponent a automatické kontroly hlídají jednotný vzhled a přístupnost.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Familiar
- Nástroje: Storybook, axe-core, Playwright, Style Dictionary
- Hledat též: konzistence vzhledu, design systém, vizuální regrese, přístupnost UI
- Kdy se hodí: Growing UI inconsistency
- E-shop (příklad): CI checks registry coverage, accessibility and visual regressions
- Abyssa: Consistent assistant panels
- Ověření: Regression fixtures and accessibility checks
- Co neumí: Snímkové testy dělají šum; webové nástroje se na WPF nehodí přímo.
- Kdy se nevyplatí: Malé UI s jedním autorem.
- Alternativy: ruční kontrolní seznam, sdílené styly
- Co už máme v kódu: Kontroly skinů a barev v tests/SkinCheck.cs a tests/TintCheck.cs; katalog komponent není.
- Cena: Zdarma (open source, viz licence).
- Licence:
  - Storybook: MIT (https://github.com/storybookjs/storybook)
  - axe-core: MPL-2.0 (https://github.com/dequelabs/axe-core)
  - Playwright: Apache-2.0 (https://github.com/microsoft/playwright)
  - Style Dictionary: Apache-2.0 (https://github.com/style-dictionary/style-dictionary)
- Pozor: Avoid snapshot noise and unnecessary redesign
- Zdroj: https://storybook.js.org/

## COM-08 — Semantic SEO and link graph

Prolezením webu najde kanonické chyby, osiřelé a příliš hluboké stránky a navrhne užitečné vnitřní odkazy.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Project & Business
- Nástroje: Scrapy, NetworkX, Search Console
- Hledat též: SEO, struktura webu, kanonické URL, sitemap, osiřelé stránky, interní odkazy
- Kdy se hodí: Large catalog and faceted URLs
- E-shop (příklad): Audit canonical, sitemap, orphan pages, depth and useful entity links
- Abyssa: Knowledge graph navigation
- Ověření: Crawl sample, index coverage and matched page cohorts
- Co neumí: Interní PageRank není Google; neplatí za obsah.
- Kdy se nevyplatí: Malý web nebo bez organické návštěvnosti.
- Alternativy: Screaming Frog (placené), Search Console přehledy
- Co už máme v kódu: Nic nenalezeno (grep windows/, connector/, tests/ 2026-12-10).
- Cena: Zdarma (open source, viz licence). Search Console je zdarma.
- Licence:
  - Scrapy: BSD-3-Clause (https://github.com/scrapy/scrapy)
  - NetworkX: neověřeno (https://github.com/networkx/networkx) – GitHub licenci neurčil (NOASSERTION); před použitím přečíst soubor LICENSE.
- Pozor: Internal PageRank is not Google ranking; no mass filler
- Zdroj: https://developers.google.com/search/docs/specialty/ecommerce/help-google-understand-your-ecommerce-site-structure

## AG-07 — Hybrid desktop computer use

Když API nestačí: nejdřív UI Automation, pak rozpoznání obrazu a nakonec simulované klávesy a myš.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Workshop
- Nástroje: winapp ui, FlaUI, SendInput, OpenCV
- Hledat též: ovládání počítače, klikání, computer use, rozpoznání obrazu, simulace kláves
- Kdy se hodí: API cannot complete desktop task
- E-shop (příklad): Approved internal UI testing
- Abyssa: Possession mode: API first, UIA then vision and physical input
- Ověření: Notepad fixture, DPI, focus, cancellation and latency
- Co neumí: Křehké při změně vzhledu; jedno sdílené ovládání vyžaduje zámek a nouzové zastavení.
- Kdy se nevyplatí: Existuje API nebo CLI.
- Alternativy: AG-01 UI Automation, API aplikace
- Co už máme v kódu: windows/Continue.cs posílá klávesy přes SendInput; windows/TerminalText.cs čte UI Automation.
- Cena: Zdarma (open source, viz licence).
- Licence:
  - winapp CLI: MIT (https://github.com/microsoft/winappCli)
  - FlaUI: MIT (https://github.com/FlaUI/FlaUI)
  - OpenCV: Apache-2.0 (https://github.com/opencv/opencv)
- Pozor: Single input lease, emergency stop, consequential action confirmation
- Zdroj: https://learn.microsoft.com/en-us/windows/apps/dev-tools/winapp-cli/ui-automation
- Podrobnosti: `docs/academy-daily-development.md`

## AG-08 — Developer experiment laboratory

Laboratoř: změří kandidáta proti výchozímu stavu v oddělené worktree a hlídá zranitelné závislosti.

- Stav: discovered (záznam zkontrolován 2026-12-10) · Pilíř: Academy / Grimoire
- Nástroje: hyperfine, tree-sitter, OSV-Scanner, Playwright
- Hledat též: benchmark, porovnání nástrojů, měření rychlosti, zranitelnosti, zastaralé závislosti, pokus
- Kdy se hodí: Need to compare tools or avoid stale dependencies
- E-shop (příklad): Reproducible algorithm benchmarks
- Abyssa: Isolated worktree, baseline, research radar and feedback
- Ověření: Correctness, runtime, memory and reproducibility
- Co neumí: Měření na sdíleném stroji kolísá; offline DB zranitelností stárne.
- Kdy se nevyplatí: Jednorázová změna bez alternativy.
- Alternativy: ruční time, Dependabot (auto-PR – nechceme)
- Co už máme v kódu: Koordinátor pouští workery ve worktree (connector/skills/koordinator); měření ani radar nejsou.
- Cena: Zdarma (open source, viz licence).
- Licence:
  - hyperfine: Apache-2.0 (https://github.com/sharkdp/hyperfine)
  - tree-sitter: MIT (https://github.com/tree-sitter/tree-sitter)
  - OSV-Scanner: Apache-2.0 (https://github.com/google/osv-scanner)
  - Playwright: Apache-2.0 (https://github.com/microsoft/playwright)
- Pozor: No auto upgrades or production credentials
- Zdroj: https://github.com/sharkdp/hyperfine
- Podrobnosti: `docs/academy-daily-development.md`
