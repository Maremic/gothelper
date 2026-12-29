# Ovládání Abyssy hlasem (návrh, 30. 12. 2026, quest:304)

Stav: návrh ke schválení, nic z toho není naprogramované.
Zásady ze zadání: vypínač, nahrávat jen po stisku, psaní zůstává hlavní.
Značky: **(výrobce)** = tvrzení výrobce, **(blog)** = neoficiální zdroj, **(změřeno)** = vyzkoušeno u nás, **(neověřeno)** = nutno zkusit.

## Závěr
Přepis řeči nestavíme, je hotový ve Windows (Win+H) i v Claude Code (`/voice`). V Abysse chybí **čtení nahlas**,
**tlačítko mikrofonu u pole** a **pojistka, aby hlas sám nic neodsouhlasil**. Vlastní přepis přidáme, jen když měření
ukáže, že Win+H na češtinu s anglickými odbornými slovy nestačí.

## 1. Co je hotové a co chybí

| | Win+H (diktování Windows) | `/voice` v Claude Code |
|---|---|---|
| Čeština | ano [1] | ano, ale řídí se nastavením `language`; prázdné = angličtina [2] |
| Kde píše | textové pole ve Windows, tedy i pult (neověřeno) | jen řádek v terminálu Claude Code |
| Odborná slova | vlastní slovník stránka neuvádí | běžné vývojářské pojmy, jméno projektu a větve [2] |
| Zvuk jde | do Azure Speech; bez svolení se neukládá (výrobce) [3] | na servery Anthropicu [2]; dobu uložení zvuku dokumentace neuvádí [4] |
| Cena | bez dalšího poplatku | nečerpá limity [2] |
| Před odesláním | text zůstane v poli | `hold` čeká na Enter; **`tap` od tří slov odešle sám** [2] |
| Ve WSL | netýká se | potřebuje WSLg a balíčky `sox libsox-fmt-pulse` [2] |

Naší zásadě „text je před odesláním vidět“ odpovídá `/voice hold`, ne `tap`.
Čtení nahlas dokumentace `/voice` nepopisuje.

## 2. Mikrofon v pultu
- Tlačítko 🎤 vedle 📷 (`WithPhoto` v `PultRoute.cs`, jedno místo pro pole, která ho používají).
- Stisk dá kurzor do pole a pošle Win+H. Text se píše rovnou do pole, jde opravit a odešle ho až Enter.
- Abyssa se zvuku nedotkne: nenahrává, neukládá, nepotřebuje model.
- **Past:** diktování Windows zná český povel „stisknout enter“ [1] a Enter v pultu odesílá. Hlasem by tak šlo odeslat
  i odpověď na kartu. Po použití 🎤 proto pole na kartě přijme jen Enter ze skutečné klávesnice nebo klik. Rozpoznání
  vloženého vstupu už používá `ScreenControl.cs`; jestli Windows posílá Enter touto cestou, je neověřené.
  Když to nepůjde rozlišit, po diktování se bude karta odesílat jen klikem.

## 3. Čtení nahlas
- **Hlas:** český hlas Windows (Jakub) přes `Windows.Media.SpeechSynthesis`. Běží místně, zdarma, nic se nestahuje.
  Syntéza vět do 84 znaků trvala 5–115 ms (změřeno, bez přehrání). WinRT už Abyssa volá v `ScreenOcr.cs`.
- **Co číst:** jméno session, otázku na kartě s volbami, větu z řádku `Stav:` nebo krátké shrnutí. Nejvýš asi 200 znaků.
- **Co nečíst:** celé odpovědi, kód, cesty, adresy, příkazy (jen „chce povolit příkaz, podívej se“), zprávy a poštu.
- **Kdy:** nejdřív jen po stisku 🔊. Samo až jako druhá volba, a to jen nové otázky.
- **Kdy mlčet:** běží diktování nebo jiná aplikace používá mikrofon (hovor), pult je otevřený vpředu, celá obrazovka,
  tichá doba z nastavení. Víc otázek naráz = „čekají tři“, ne tři čtení za sebou.
- **Přerušení:** druhý stisk 🔊, Esc v pultu, začátek diktování nebo psaní.
- **Anglická slova:** soubor náhrad „pull request = pul rikvest“, upravitelný bez programátora.

## 4. Povely
Pevný krátký seznam porovnaný s přepisem, bez AI. Nerozpoznaný povel neudělá nic a ukáže, co slyšel.

| Skupina | Příklady | Chování |
|---|---|---|
| Dívat se | otevři pult, další karta, přečti, ticho | hned |
| Připravit | odpověz ano, napiš session X … | volbu jen zvýrazní nebo text vloží, potvrdí klávesa či klik |
| Hlasem nejde | povolení nástroje, push, sloučení, mazání, instalace, odeslání pošty, ukončení session, `!příkaz` | jen na obrazovce |

Abyssa z textu karty spolehlivě nepozná, zda jde o nevratný krok. Proto **každá** odpověď na kartu potřebuje potvrzení
na obrazovce. Odpovídá to i zdrojům: mluvené „ano“ není svázané s konkrétní akcí [5] a pokyn „nech si to potvrdit“
hlasového agenta spolehlivě nezastavil (NVIDIA) [6].

## 5. Místně, nebo přes službu

| Možnost | Chyby v češtině (WER, FLEURS) | Stahování | Cena | Zvuk |
|---|---|---|---|---|
| Win+H | údaj jsme nenašli | nic | 0 | Microsoft |
| Parakeet v3 místně | 11,0 % (výrobce) [7] | asi 640 MB [8] | 0 | zůstává v PC |
| Canary 1B v2 místně | 7,9 % (měřila NVIDIA) [7] | nezjištěno | 0 | zůstává v PC |
| Whisper large-v3 místně | 11,3 % (měřila NVIDIA) [7] | nezjištěno | 0 | zůstává v PC |
| ElevenLabs Scribe | do 5 % pro v2 (výrobce) [9] | nic | 0,20–0,22 USD/h, slovník +0,05 [10] | služba |
| OpenAI přepis | údaj jsme nenašli | nic | 0,003–0,006 USD/min, živý 0,017 [11] | služba |

- FLEURS je čtený text bez našich odborných slov, takže o „pushni tu branch“ neříká skoro nic. Rozhodne vlastní měření.
- Při půl hodině řeči denně (21 dní) vychází ElevenLabs se slovníkem asi na 3 USD měsíčně. O volbě rozhodne soukromí, ne cena.
- Místní cesta pro C#: `sherpa-onnx`, Apache 2.0, balíček je podle NuGet kompatibilní s .NET Framework [12]. Na procesoru uvádí
  zpracování za 4 % délky nahrávky, procesor ale neuvádí [8].
- **Měření (až se souhlasem s nahráním):** 30 vět z běžné práce, z toho 15 s anglickými slovy; stejné nahrávky pro Parakeet
  a případně Canary, tytéž věty živě pro Win+H a `/voice`. Sledovat správnost odborných slov, chybná slova, čas od konce řeči
  k textu, paměť a počet ručních oprav. Místní přepis má smysl, jen když ušetří opravy nebo když zvuk nesmí ven.

## 6. Vzdálená plocha a mobil
- **Vzdálená plocha:** mikrofon se dá přenést, v připojení musí být zapnutý „záznam z tohoto počítače“ (blog) [13].
  Win+H si může vzít místní počítač; tlačítko 🎤 tomu předejde, protože zkratku pošle až uvnitř vzdáleného PC.
  Celou cestu, i až do WSL pro `/voice`, je nutné vyzkoušet (neověřeno).
- **Mobil:** nic nestavět. Mikrofon na klávesnici telefonu píše do běžných polí, tedy i do webového pultu (neověřeno).
  Čtení nahlas na mobilu případně později.

## Co přebíráme a co ne
**Přebíráme:** diktování Windows a český hlas Windows; stisk pro mluvení a text k úpravě před odesláním (tak to má
`/voice hold` [2]); potvrzení rizikových kroků na obrazovce.

**Záměrně ne:** poslouchání na oslovení „Abysso“ (mikrofon by byl pořád zapnutý), plynulý hovor oběma směry (nejde
zkontrolovat text před odesláním), automatické odeslání po domluvení, souhlas hlasem, klonování hlasu, vlastní model hned
na začátku. Piper zatím ne: Jakub už je v systému a jádro Piperu má licenci GPL-3.0 [14].

## Postup
0. **Bez kódu:** zkusit Win+H v poli pultu.
1. **První krok:** 🔊 u karty (přečte otázku a volby, druhý stisk zastaví), 🎤 u pole a pojistka z bodu 2.
   Nastavení `hlas.txt`: `rezim=vypnuto` (výchozí) nebo `na-stisk`. Testy: co se čte a co ne, vypínač, Enter z diktování kartu neodešle.
2. Automatické čtení nových otázek s pravidly, kdy mlčet, a soubor náhrad výslovnosti.
3. Měření přepisu; vlastní přepis jen podle výsledku.
4. Povely ze skupin „dívat se“ a „připravit“.

Po každém kroku pár dní používat. Když se hlas neujme, další krok se nedělá.

## Zdroje
1. https://support.microsoft.com/en-us/windows/use-voice-typing-to-talk-instead-of-type-on-your-pc-fec94565-c4bd-329d-e59a-af033fa5689f
2. https://code.claude.com/docs/en/voice-dictation
3. https://support.microsoft.com/en-us/windows/privacy/speech-voice-activation-inking-typing-and-privacy
4. https://code.claude.com/docs/en/data-usage
5. https://workos.com/blog/voice-ai-agent-authorization (výrobce, jen z výsledku hledání)
6. https://research.nvidia.com/ai-security/red-teaming-speech-speech-voice-agents-garak (jen z výsledku hledání)
7. https://arxiv.org/html/2509.14128v2 (autoři jsou z NVIDIA)
8. https://k2-fsa.github.io/sherpa/onnx/pretrained_models/offline-transducer/nemo-transducer-models.html
9. https://elevenlabs.io/docs/overview/capabilities/speech-to-text
10. https://elevenlabs.io/pricing/api (cena platí pro Scribe v3)
11. https://developers.openai.com/api/docs/pricing
12. https://www.nuget.org/packages/org.k2fsa.sherpa.onnx
13. https://pithflow.com/blog/voice-typing-not-working-remote-desktop-fix/ (jen z výsledku hledání)
14. https://github.com/OHF-Voice/piper1-gpl
