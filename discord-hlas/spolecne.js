// Společné věci bota: kde leží nastavení a token. Nic z toho není v repu – složka je jen na tomhle počítači a čte ji jen její majitel.
const fs = require('node:fs'), path = require('node:path'), os = require('node:os');
const SLOZKA = path.join(os.homedir(), '.gothelper', 'discord-hlas');
// Výchozí chování; přepsat jde v nastaveni.json (jen klíče, které chceš jinak).
const VYCHOZI = {
  server: '',               // id serveru na Discordu
  mistnost: 'U Abyssy',     // hlasová místnost, kam Abyssa přijde
  zapisky: 'zápisky',       // textový kanál na shrnutí ('' = neposílat)
  povoleni: [],             // id lidí, které Abyssa slyší; prázdné = jen majitel serveru
  podklady: [],             // soubory a složky s .md, které Abyssa před hovorem přečte (paměť projektů); jen když v místnosti není nikdo cizí
  cteni: [],                // složky, ve kterých si smí během hovoru dohledat podrobnosti (jen číst); platí pro ně totéž co pro podklady
  net: false,               // smí hledat na webu (jen vyhledávač, stránky neotevírá); jen když v místnosti není nikdo cizí
  session: false,           // smí se podívat, co dělají session na tomhle počítači (jen číst); jen když v místnosti není nikdo cizí
  hledani: false,           // smí pustit delší hledání na webu na pozadí; jen když v místnosti není nikdo cizí
  prace: {},                // { "Název": "složka" }: nad čím smí po hlasovém „ano“ pustit session, která jen čte; výsledek řekne a zapíše na Discord
  chyby: false,             // smí říct, jaké chyby hlásí hlídač produkce v Abysse (jen číst); jen když v místnosti není nikdo cizí
  prehled: false,           // smí si přečíst ranní přehled Abyssy; jen když v místnosti není nikdo cizí
  hlidka: false,            // smí si přečíst, co našla hlídka komunit; jen když v místnosti není nikdo cizí
  pr: false,                // smí se podívat na PR projektů z „prace“ na GitHubu (jen číst); jen když v místnosti není nikdo cizí
  retezy: false,            // smí si přečíst kontext řetězů session (cíl, hotovo, zbývá); jen když v místnosti není nikdo cizí
  jenPocitac: [],           // názvy projektů, o kterých se na Discord nic nepíše (třeba práce pro cizí firmu); v počítači zůstane všechno
  questy: false,            // smí po zopakování a „ano“ zapsat quest; jen když v místnosti není nikdo cizí
  odskrtnout: false,        // smí po zopakování a „ano“ odškrtnout quest; jen když v místnosti není nikdo cizí
  karty: false,             // smí po „ano“ dát do pultu kartu s návrhem práce na projektech z „prace“; spustí ji až kliknutí; jen když v místnosti není nikdo cizí
  zpravy: false,            // smí po „ano“ poslat zprávu běžící session (potřebuje i „session“); jen když v místnosti není nikdo cizí
  psani: false,             // odpovídá na soukromé zprávy a @zmínky od povolených lidí; podklady a nástroje jen tam, kam nevidí nikdo jiný
  psaniMinut: 20,           // po kolika minutách ticha se psaný rozhovor zavře (další zpráva naváže na poslední zprávy v kanálu)
  youtube: false,           // smí na požádání pustit YouTube v připnutém okně (potřebuje v Abysse Plné ovládání); jen když v místnosti není nikdo cizí
  model: 'sonnet',          // který Claude přemýšlí
  hlas: 4,                  // pořadí hlasu v modelu: 0–4 = F1–F5, 5–9 = M1–M5
  kroky: 4,                 // 4 = rychlý hlas, 8 = lepší a pomalejší
  ticho: 0.8,               // kolik sekund ticha znamená „domluvil“
  skok: 0.6,                // jak dlouho musíš mluvit, než Abyssa přestane (s)
};
function nastaveni() {
  const f = path.join(SLOZKA, 'nastaveni.json');
  return { ...VYCHOZI, ...(fs.existsSync(f) ? JSON.parse(fs.readFileSync(f, 'utf8')) : {}) };
}
// Podklady jako jeden text. Chybějící cesta hovor nezastaví, jen se ohlásí; strop drží odpovědi rychlé.
const STROP = 110000;
const domu = c => c.replace(/^~(?=\/)/, os.homedir());
const bezHotovych = t => t.replace(/^- \[x\].*\n?/gm, ''); // hotové questy jen zdržují
function podklady(cesty, hlas = console.log) {
  let vse = '';
  for (const c of cesty) {
    const cesta = domu(c);
    try {
      const soubory = fs.statSync(cesta).isDirectory() ? fs.readdirSync(cesta).filter(f => f.endsWith('.md')).sort().map(f => path.join(cesta, f)) : [cesta];
      for (const f of soubory) {
        const kus = `\n### ${path.basename(f)}\n${bezHotovych(fs.readFileSync(f, 'utf8')).trim()}\n`;
        if (vse.length + kus.length > STROP) { hlas('podklady: nevešlo se', f); continue; }
        vse += kus;
      }
    } catch (e) { hlas('podklady:', e.message); }
  }
  return vse;
}
// Shrnutí posledních tří hovorů (bez doslovného přepisu; ten zastoupí jen shrnutí, které se nepovedlo), aby Abyssa navázala tam, kde se skončilo.
function minule(dir = path.join(SLOZKA, 'zapisky')) {
  if (!fs.existsSync(dir)) return '';
  return fs.readdirSync(dir).filter(f => f.endsWith('.md')).sort().slice(-3)
    .map(f => `\n### Minulý hovor ${f.slice(0, -3)} (UTC)\n${fs.readFileSync(path.join(dir, f), 'utf8').split('\n## Přepis').map(x => x.trim()).reduce((souhrn, prepis) => souhrn || prepis.slice(-4000))}\n`).join('');
}
// Bez diakritiky a velkých písmen, ať se jméno projektu pozná v každém tvaru.
const holy = t => t.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g, '');
// Pojistka za Claudem: řádek, kde je projekt jen pro počítač přesto jmenovaný, na Discord nejde celý.
const naDiscord = (text, jen, strop = 1000) => text.split('\n').filter(r => !jen.some(n => holy(r).includes(holy(n)))).join('\n').trim().slice(0, strop);
// Discord bere nejvýš 2000 znaků na zprávu.
const kusy = text => text.match(/[\s\S]{1,1900}(?:\n|$)|[\s\S]{1,1900}/g) || [];
const token = () => fs.readFileSync(path.join(SLOZKA, 'token'), 'utf8').trim();
module.exports = { SLOZKA, nastaveni, token, podklady, minule, domu, holy, naDiscord, kusy };
