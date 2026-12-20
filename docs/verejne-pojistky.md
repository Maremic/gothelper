# Pojistky veřejného repa

Abyssa se vyvíjí přímo ve veřejném repu a píše do něj víc session Claude najednou. Aby do něj neuteklo nic citlivého,
hlídají každou změnu dvě kontroly – na třech místech:

| Co hlídá | Nástroj | Před commitem (hook) | Claude před `git commit/push` | CI u PR a pushe |
|---|---|---|---|---|
| tajemství (klíče, tokeny, hesla) | gitleaks + `.gitleaks.toml` | ano | ano (G5, `connect.py`) | ano, všechny commity PR/pushe |
| osobní údaje (jména, firmy, cesty, e-maily) | `tools/private_check.py` | ano, přidané řádky | – | ano, všechny soubory + zprávy a změny commitů |

CI je workflow `.github/workflows/verejne-pojistky.yml`. Hook před commitem je `tools/git-hooks/pre-commit`; v klonu ho
zapneš jednou: `git config core.hooksPath tools/git-hooks`. Jestli je zapnutý, hlásí `python3 connector/connect.py doctor`.

## Co kontrola osobních údajů hledá

- **Soukromý seznam vzorů** – jména lidí, firem, domén a adres, které nesmí ven. V repu být nesmí (sám by je prozradil),
  proto je mimo něj: lokálně v profilu Abyssy, v CI v GitHub secretu.
- **Obecné vzory** (jsou v repu, nic neprozradí): cesta `/home/<jméno>`, `C:\Users\<jméno>` a `/mnt/c/Users/<jméno>`
  a e-mailová adresa mimo vyhrazené domény (`example.com`, `*.example`, `*.test`). Zástupná jména (`user`, `uzivatel`,
  `x`…) projdou. Vymyšlenou adresu v testu, která přesto vadí, povol úzkým vzorem v `tools/private-allow.txt`.

Nález se vypíše jen jako `soubor:řádek – druh` (např. `notes.md:3 – osobní vzor č. 2`), nikdy samotný text – výpis z CI
je u veřejného repa veřejný. Číslo vzoru je pořadí platného řádku v seznamu (bez prázdných řádků a poznámek).
Bez seznamu kontrola projde s upozorněním a hlídá jen obecné vzory.

## Formát seznamu

Obyčejný text, jeden řádek = jeden vzor (regulární výraz, velikost písmen nehraje roli), řádek s `#` je poznámka:

```
# lidé
Jan\s+Novák
\bnovak\b
# firmy a domény
Firma\s+s\.r\.o\.
firma\.cz
```

Tip: diakritiku pokryj oběma tvary (`Nov[aá]k`), u krátkých slov dej `\b`, ať nechytají kus jiného slova.

## Nastavení lokálně (pro hook a doctor)

Ulož seznam do profilu Abyssy jako `verejne-vzory.txt`:

- Windows: `%LOCALAPPDATA%\Gothelper\profil\verejne-vzory.txt`
- ve WSL stejný soubor: `/mnt/c/Users/<uživatel>/AppData/Local/Gothelper/profil/verejne-vzory.txt`

`connect.py doctor` pak ukáže „seznam osobních vzorů: N vzorů“ (rozbitý vzor hlásí číslem řádku). Jinde než u Abyssy
nastav cestu proměnnou `PRIVATE_PATTERNS_FILE=/cesta/k/seznamu.txt`.

Ruční kontrola celého repa: `python3 tools/private_check.py` (jen připravený commit: `--staged`, rozmezí commitů:
`--commits origin/main..HEAD`).

## Nastavení v CI (GitHub secret)

1. Repo na GitHubu → **Settings → Secrets and variables → Actions → New repository secret**.
2. Name: `PRIVATE_PATTERNS`, Secret: obsah stejného seznamu (zkopíruj celý soubor `verejne-vzory.txt`).
3. Uložit. Další běh workflow „Public repo safeguards“ ho použije; v souhrnu běhu zmizí upozornění „seznam osobních
   vzorů není nastavený“.

Z příkazové řádky totéž: `gh secret set PRIVATE_PATTERNS < verejne-vzory.txt`.

PR z cizího forku secret nedostane (GitHub ho forkům nedává) – takový PR se zkontroluje jen obecnými vzory a před
sloučením ho je dobré projít ručně nebo `python3 tools/private_check.py --commits <základ>..<PR>` u sebe.
