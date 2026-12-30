[English](en/voice.md) · **Čeština**

# Hlas v pultu

Ve výchozím stavu je vypnutý. Zapneš ho v pultu pod ⚙ zaškrtnutím **Hlas**, platí hned.
Nastavení je v `%LOCALAPPDATA%\Gothelper\hlas.txt`: `rezim=vypnuto` nebo `rezim=na-stisk`.

- **🔊 na kartě** přečte, kdo a na co se ptá, s volbami. Další stisk, Esc nebo psaní čtení zastaví. Čte přímo
  v počítači hlas z Windows, nebo stažený ženský. Příkazy, cesty, adresy a dlouhé kódy vynechá; u povolení řekne jen, ať se podíváš na obrazovku.
- **🎤 u pole** spustí diktování Windows (totéž co Win+H). Abyssa nenahrává a zvuk nedostane. Řeč převádí na text **Microsoft
  na svých serverech**, potřebuje internet a Windows si k tomu můžou říct o svolení.
- **Odeslání po diktování je jen klikem na Odeslat.** Diktování zná povel „stisknout enter“; bez pojistky by šel souhlas dát
  hlasem. Do 2 minut po stisku 🎤 proto Enter v pultu neodesílá a Enter ani mezerník nezmáčknou tlačítko. Nadiktovaný text
  je hlídaný, dokud neodejde nebo ho nesmažeš.

Meze: když spustíš Win+H sám, bez 🎤, Abyssa o diktování neví a pojistka neplatí. Neplatí ani v terminálu.

## Ženský hlas
⚙ → Hlas → **Stáhnout ženský hlas** (138 MB, na disku asi 170 MB, jen 64bitové Windows). Hlas je strojový, běží v počítači a text
nikam neposílá. Po stažení tam vybereš hlas (žena 1–5, muž 1–5, nebo z Windows) a kvalitu, pustíš **Ukázku** nebo hlas smažeš.

- Po delší pauze začne mluvit asi za 3 s, jinak do sekundy. Při čtení zabírá asi 350 MB paměti, po 5 minutách ticha ji vrátí.
- Když se nespustí nebo neodpoví, přečte otázku hlas z Windows.
- **Výslovnost** otevře `vyslovnost.txt`: na řádek `pull request = pul rikvest`. Platí i pro hlas z Windows.
- Volby v `hlas.txt`: `hlas=F5` (F1–F5, M1–M5, `windows`), `kvalita=rychla` nebo `lepsi`.
- Licence modelu Supertonic 3 je Open RAIL-M (tlačítko **Licence**); příloha A vyjmenovává, k čemu se hlas používat nesmí.

Chybí-li hlas z Windows: Nastavení Windows → Čas a jazyk → Řeč → Přidat hlasy.

Kód: `windows/Hlas.cs`, `windows/HlasMluvci.cs`, test `tests/hlas_check.py`, důvody a další kroky `docs/plan-hlas.md`.
