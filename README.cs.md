[English](README.md) · **Čeština**

<div align="center">

<img src="docs/img/banner.png" alt="Gothelper – Abyssa, čarodějnice z hlubin, u podmořského okna" width="100%">

# Gothelper

**Na ploše ti straší. Ať to aspoň pracuje.**

Koordinátor souběžných session Claude Code ve Windows v podobě gotické společnice na ploše. Výchozí postava Abyssa je součástí oficiálního sestavení.

</div>

## Co to je

Gothelper dá na plochu Windows animovanou pomocnici a jedno místo, odkud sleduješ a řídíš své session Claude Code. **Gothelper** je název produktu, **Abyssa** jeho výchozí postava (skin) v oficiálním sestavení. Další postavy s vlastními jmény a technický režim bez postavy jsou skiny (viz [Volné a oficiální sestavení](#volné-a-oficiální-sestavení)). Některé soubory nesou jméno výchozí postavy (`Abyssa.exe`); nástroje MCP patří serveru `gothelper` (`mcp__gothelper__ask`, `mcp__gothelper__quest_add`, …). Samotná společnice na ploše žádný AI model nepotřebuje; volitelný konektor z ní udělá pracovní prostředí pro vývojáře.

<img src="https://raw.githubusercontent.com/Maremic/gothelper/main/docs/img/control-room.cs.png" alt="Velín s ukázkovými daty: vlevo svitky session a kdo čeká, uprostřed terminál, vpravo nový úkol a pomocníci na pozadí" width="100%">

Velín: pult přes celý monitor, s ukázkovými daty. Vlevo svitky všech session a kdo na tebe čeká, uprostřed terminál té vybrané, vpravo nový úkol a pomocníci na pozadí.

## Koordinace session

Pustit pět session Claude Code je snadné. Potíže přijdou potom: dvě opravují tutéž chybu, jedna hodinu čeká na „ano“, další dojde kontext a restart shodí všechny. Gothelper se stará o to, co se děje *mezi* nimi.

- **Session o sobě vědí.** Když session založí větev, commitne nebo otevře pull request s číslem úkolu, úkol si zabere. Další session, která po něm sáhne, se dozví, kdo ho má. Claude dostane upozornění i před úpravou souboru, který právě mění jiná živá session v jiné worktree. Zabrání nic neblokuje a po čase vyprší.
- **Workeři s návaznostmi.** `/koordinator` rozdělí úkol, ukáže ti plán a po tvém „ano“ pustí každou část jako session na pozadí ve vlastní git worktree. Část může počkat, až jiná doběhne, až se zkontroluje její commit, nebo až se několik ověřených commitů složí do nové worktree. Při konfliktu se další worker nespustí.
- **„Hotovo“ je tvrzení, ne důkaz.** Worker může odevzdat výsledek s commitem, příkazem testů a jejich výsledkem. Koordinátor ho zkontroluje, než naváže další práce. Cílené testy znamenají jen „prošlo částečně“, „ověřeno“ platí až po celé sadě a přeskočené testy jsou vypsané.
- **Práce přežije konec kontextu.** Session zapíše předávku a nová pokračuje. Celý řetěz sdílí složku s cílem, rozhodnutími a zbývajícími kroky. Když to povolíš, session, které dochází kontext a čeká na tebe, se předá sama a stejnou otázku ti položí ta nová.
- **Práce přežije restart.** Po pádu nebo restartu počítače Gothelper nabídne znovu otevřít session, které běžely. Když na přerušenou session navážeš v nové, dostane seznam kroků bez zapsaného výsledku, takže je nejdřív ověří a nepouští je naslepo znovu.
- **Rozhoduješ ty, na jednom místě.** Otázky a žádosti o povolení ze všech session chodí jako karty. Každá odpověď končí řádkem se stavem, takže pult ví, kdo je hotový, kdo pokračuje a kdo tě potřebuje.
- **Limity na očích.** Týdenní tempo proti limitu tarifu, volitelný úsporný režim a návrh modelu pro každého workera.

Jsou to hooky, místní server MCP a obyčejné soubory vedle tvého Claude Code; žádná naše hostovaná služba mezi tím není. Podrobnosti ke koordinaci: [connector/README.md](connector/README.md).

## Co dělá

Popis odpovídá verzi v0.6.2-alpha. Větev `main` může být o něco napřed před posledním [vydáním](https://github.com/Maremic/gothelper/releases).

- **Pult:** všechny běžící session se stavem (pracuje, čeká na tebe, hotovo), odpovědi bez přepínání oken, žádosti o povolení a otázky na jednom panelu, vestavěný terminál ([docs/vestaveny-terminal.md](docs/vestaveny-terminal.md)). Pruh nahoře ukazuje jednu věc, která tě potřebuje nejvíc, a pracující session svítí. Jedna barva znamená všude jeden stav: žlutá čeká na tebe, zelená je hotovo, oranžová potíž. Pult se otevře po startu Gothelperu (jde to vypnout).
- **Koordinace:** vše [výše](#koordinace-session), k tomu zprávy mezi session, více účtů Claude a pokračování session na jiném tvém účtu. Přesýpací hodiny ukazují, že převod běží a jak dlouho; agenti a workeři, kteří 20 minut stojí, se ohlásí sami.
- **Kontrola práce:** fronta hotových výsledků a náhled (jen pro čtení), co session v repozitáři od začátku změnila. Na zkoušku: druhá session Claude jen pro čtení umí hotovou práci prověřit a ke každému nálezu musí citovat kód (čerpá limit tarifu).
- **Kontrola tvrzení:** `connect.py tvrzeni` porovná, co session tvrdila („testy prošly“, „upravil jsem X“), s tím, co opravdu běželo. Pevná pravidla, bez AI a bez tokenů.
- **Ranní přehled:** co čeká, co stojí, termíny a nesloučené větve. Pravidelné spouštění je ve výchozím stavu vypnuté. Jednou týdně umí ukázat i to, co různým session opravuješ pořád dokola, a krátký výběr z fór a repozitářů; obojí je ve výchozím stavu vypnuté a stojí tokeny.
- **Úklid session:** navrhne zavřít session, které už nemají co dělat; když to povolíš, zavře je sama a nezodpovězená otázka zůstane v pultu.
- **Samohlídání:** pozná, že Abyssa zamrzla nebo spadla nebo že WSL dochází paměť, a zapíše to do questu. `connect.py doctor` navíc hledá ztracené poznámky a mrtvé odkazy v paměti Clauda.
- **Aktualizace:** ohlásí novější verzi a co přináší. Po tvém potvrzení stáhne vydání, ověří jeho podpis a vymění aplikaci i konektor, až budou session v klidu (nebo hned, když řekneš). Když se nová verze nerozběhne, vrátí se stará; vrátit se můžeš i ručně. Funguje od verze v0.6.0-alpha, starší kopii je potřeba jednou stáhnout ručně ([docs/aktualizace.md](docs/aktualizace.md)).
- **První spuštění:** krátký dotazník: jazyk, jméno, postava, její barva s živým náhledem a kde hledat nápovědu. Každý krok jde přeskočit a z nabídky ho otevřeš znovu.
- **Průvodce nastavením:** najde Claude Code ve Windows, WSL i Dockeru, dá ti instalační příkaz a potvrdí, že spojení funguje.
- **Komunikace:** nové zprávy ze Slacku a pošta z Gmailu nebo jakékoli schránky IMAP v jednom okně; Claude navrhne odpověď, nic neodejde bez tvého potvrzení ([docs/komunikace.md](docs/komunikace.md)).
- **Pult v mobilu:** volitelná webová stránka přes tvoji síť Tailscale, ve výchozím stavu vypnutá ([docs/webovy-pult.md](docs/webovy-pult.md)).
- **Hlídač příkazů:** přehled a rušení pravidel „Vždy povolit“, výběr příkazů, na které se má vždy ptát, odhalení zaseknutých session a opakovaných chyb. S nainstalovaným [gitleaks](https://github.com/gitleaks/gitleaks) se commit nebo push od Clauda, ve kterém je tajemství, zastaví a zeptá se tě.
- **Mirror:** volitelné porovnání místní webové stránky před změnou a po ní: Claude ji zaznamená, provede úpravu a přehraje stejné kroky (potřebuje Playwright; [connector/README.md](connector/README.md)).
- **Strážní věž:** seskupené chyby z logů Laravelu, místních nebo přes SSH, bez spotřeby AI kreditů.
- **Pomocníci na ploše:** questy a připomínky v obyčejném Markdownu, snímky oken a výřezů po tvém souhlasu, rozložení oken, úklid plochy s možností vrácení, soustředění.
- **Ovládání plochy Claudem:** volitelné, ve výchozím stavu vypnuté; čtení oken, klikání, psaní a práce s dialogy Otevřít a Uložit, s nouzovou zkratkou. Malá opakovatelná zkouška měří správnost, čas a cenu ([docs/zkouska-plochy.md](docs/zkouska-plochy.md)).
- **Academy:** krátké lekce ke změně, na které pracuješ, na vyžádání; ukládání potřebuje volitelnou databázi SQLite.
- **Skiny a tapety:** animovaná postava s tapetami pro jeden i dva monitory; Abyssa je v oficiálním sestavení.

## Jak to vypadá

<img src="https://raw.githubusercontent.com/Maremic/gothelper/main/docs/img/panel.cs.png" alt="Pult s ukázkovými session: jedna chce povolení, jedna se ptá, jedna je hotová, k tomu tři pomocníci na pozadí" width="560">

Pult jako úzké okno, s ukázkovými daty: kdo na tebe čeká, na co se ptá, a hned pod tím pole na odpověď. Přes celý monitor ho ukazuje [snímek nahoře](#co-to-je). Co znamenají svitky a štítky, vysvětlí *Nápověda* v nabídce nebo „?“ v liště pultu.

## Postavy

Obrázek je tapeta projektu; samotná aplikace je na [snímku výš](#jak-to-vypadá).

| Hřbetník — kostlivec (volný) |
|:---:|
| ![Hřbetník](wallpapers/kostlivec/single.jpg) |

Oficiální sestavení přidává **Abyssu** (výchozí postavu) s vlastními tapetami. Mezi Abyssou a Hřbetníkem jde kdykoli přepnout.

## Volné a oficiální sestavení

Zdrojový kód je zdarma (Apache-2.0) a kdokoli si z něj sestaví plně funkční Gothelper. Grafika je rozdělená:

| | Volné sestavení (ze zdrojáků nebo veřejný ZIP) | Oficiální sestavení (placené, [na itch.io](https://mortician.itch.io/gothelper)) |
|---|---|---|
| Kód a všechny funkce | ✔ | ✔ |
| Skiny | Hřbetník (kostlivec), technický režim bez postavy | volné skiny + Abyssa |
| Tapety | kostlivec | kostlivec a Abyssa |
| Ikona aplikace | neutrální lucerna | Abyssa |
| Licence grafiky | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | volná část CC BY 4.0, prémiová [Gothelper Premium Art License](LICENSE-ART.md) |

Bez prémiové grafiky aplikace naběhne s prvním dostupným skinem (kostlivec) a Abyssu v nabídce nenabízí. Texty, které o Abysse mluví, zůstávají – v oficiálním sestavení existuje. Oficiální sestavení se prodává [na itch.io](https://mortician.itch.io/gothelper) a jeho koupí podpoříš vývoj. Volné sestavení má všechny funkce; prémiová grafika v tomhle repu není (kromě banneru v README) a dál se šířit nesmí.

Pro správce: prémiová grafika leží mimo repo ve složce z proměnné `GOTHELPER_PREMIUM_DIR` (stejné cesty jako v repu). `python3 tools/premium_art.py install` ji nakopíruje do pracovní kopie (git ji ignoruje), `python3 tools/package_abyssa.py <verze> --premium` sestaví oficiální ZIP, samotné `python3 tools/package_abyssa.py <verze>` veřejný.

## Požadavky

- Windows 10 nebo 11. .NET Framework 4 je součástí Windows, SDK není potřeba.
- Pro napojení na Claude Code: [Claude Code](https://docs.claude.com/en/docs/claude-code) ve WSL nebo ve Windows a Python 3.8+ tam, kde Claude Code běží.
- Hlavní prostředí je WSL; některé funkce (vestavěný terminál používá tmux) na něm stojí.

## Instalace

1. Aplikace: stáhni ZIP z [Releases](https://github.com/Maremic/gothelper/releases) a rozbal ho do `C:\Programs`, nebo naklonuj repozitář ve Windows (`git clone https://github.com/Maremic/gothelper.git`) a spusť `windows\Spustit.cmd` (přeloží `windows\Abyssa.exe` a spustí ho). Sestavení není podepsané.
2. Zadej jméno; pak se otevře průvodce (i v nabídce u hodin: *Nastavení a nástroje → Nastavení → První nastavení a připojení…*). Zapni v něm místní konektor pro Claude Code.

   <img src="https://raw.githubusercontent.com/Maremic/gothelper/main/docs/img/first-setup.png" alt="Průvodce s instalačním příkazem a zkušební zprávou (anglická verze)" width="420">
3. V terminálu **svého projektu** vlož příkaz z průvodce. Vypadá takhle:

   ```bash
   # WSL
   python3 /mnt/c/Programs/Abyssa/connector/connect.py install --bez-skills
   # Windows
   py -3 C:\Programs\Abyssa\connector\connect.py install --bez-skills
   ```

   `--bez-skills` nechá sdílené skilly Claude beze změny; bez něj se přidá koordinátor a průvodce nastavením.
4. Otevři novou session Claude Code a vlož do ní zkušební zprávu z průvodce. V `/mcp` má být `gothelper`, v `/hooks` položky s `connect.py`.
5. Kontrola: `python3 ~/.gothelper/connect.py doctor`. Projekt odpojíš příkazem `python3 ~/.gothelper/connect.py uninstall` v jeho složce.

Podrobnosti, soukromí, neoficiální části Claude Code a odinstalace: [START-HERE.cs.md](START-HERE.cs.md), [docs/instalace.md](docs/instalace.md) a [connector/README.md](connector/README.md). Po instalaci se skilly spustí `/gothelper-nastaveni` v Claude Code průvodce ([docs/prvni-nastaveni.md](docs/prvni-nastaveni.md)).

## Na obzoru

Nápady, ne hotové funkce: vizuální ověření po akcích na ploše, mapa toho, co ses naučil(a), opakovatelné postupy a skiny jako balíčky ke sdílení.

## Stav projektu

[Plán přechodu z veřejné alfy k betě](docs/plan-verejne-bety.md) – úkoly, kritéria vydání a testovací matice pro nové uživatele.

**Raná alfa / náhled pro vývojáře.** Funkce se mění a některé jsou pokusné. Část napojení stojí na neoficiálním chování Claude Code, takže jeho aktualizace ho může rozbít. Aplikace je česky nebo anglicky podle Windows. Známá omezení: [START-HERE.cs.md](START-HERE.cs.md#známá-omezení-alfy).

## Složky

- `windows/` – aplikace ve WPF (C#, soubor na funkci) a výchozí grafika.
- `connector/` – konektor pro Claude Code: MCP server, hooky a skilly koordinátora.
- `skins/`, `wallpapers/` – volné postavy a tapety (prémiové v repu nejsou).
- `tests/` – samostatné kontroly modulů a konektoru.
- `docs/` – návrhy a návody.

## Přispívání a bezpečnost

Zdroj a hlášení chyb: [github.com/Maremic/gothelper](https://github.com/Maremic/gothelper). Viz [CONTRIBUTING.md](CONTRIBUTING.md) (anglicky). Zranitelnosti hlas podle [SECURITY.md](SECURITY.md).

## Licence

Zdrojový kód: [Apache License 2.0](LICENSE). Vlastní grafika projektu v tomhle repu (volné skiny, ozdoby, ikona, tapety) je pod [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/); uveď „Gothelper contributors (Maremic)“ a odkaz na https://github.com/Maremic/gothelper. Abyssa a prémiové skiny jsou jen v oficiálním sestavení pod [Gothelper Premium Art License](LICENSE-ART.md); banner v README (`docs/img/banner.png`) ukazuje Abyssu a platí pro něj stejná licence, ne CC BY 4.0. „Gothelper“ a „Abyssa“ jsou názvy projektu a jeho postavy, viz [LICENSE-ART.md](LICENSE-ART.md). Díla třetích stran a jejich licence jsou v [NOTICE](NOTICE); původ obrázků popisuje [ASSETS.md](ASSETS.md) a [windows/ART-CREDITS.txt](windows/ART-CREDITS.txt).

## Podpora

Ušetří-li ti Gothelper čas, můžeš ho podpořit na [buymeacoffee.com/abyssa](https://buymeacoffee.com/abyssa).
