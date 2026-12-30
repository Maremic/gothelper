[English](en/voice.md) · **Čeština**

# Hlas v pultu

Ve výchozím stavu je vypnutý. Zapneš ho v pultu pod ⚙ zaškrtnutím **Hlas**, platí hned.
Nastavení je v `%LOCALAPPDATA%\Gothelper\hlas.txt`: `rezim=vypnuto` nebo `rezim=na-stisk`.

- **🔊 na kartě** přečte, kdo a na co se ptá, s volbami. Další stisk, Esc nebo psaní čtení zastaví. Čte hlas z Windows přímo
  v počítači. Příkazy, cesty, adresy a dlouhé kódy vynechá; u povolení řekne jen, ať se podíváš na obrazovku.
- **🎤 u pole** spustí diktování Windows (totéž co Win+H). Abyssa nenahrává a zvuk nedostane. Řeč převádí na text **Microsoft
  na svých serverech**, potřebuje internet a Windows si k tomu můžou říct o svolení.
- **Odeslání po diktování je jen klikem na Odeslat.** Diktování zná povel „stisknout enter“; bez pojistky by šel souhlas dát
  hlasem. Do 2 minut po stisku 🎤 proto Enter v pultu neodesílá a Enter ani mezerník nezmáčknou tlačítko. Nadiktovaný text
  je hlídaný, dokud neodejde nebo ho nesmažeš.

Meze: když spustíš Win+H sám, bez 🎤, Abyssa o diktování neví a pojistka neplatí. Neplatí ani v terminálu.

Chybí-li hlas: Nastavení Windows → Čas a jazyk → Řeč → Přidat hlasy.

Kód: `windows/Hlas.cs`, test `tests/hlas_check.py`, důvody a další kroky `docs/plan-hlas.md`.
