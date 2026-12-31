// Společné věci bota: kde leží nastavení a token. Nic z toho není v repu – složka je jen na tomhle počítači a čte ji jen její majitel.
const fs = require('node:fs'), path = require('node:path'), os = require('node:os');
const SLOZKA = path.join(os.homedir(), '.gothelper', 'discord-hlas');
// Výchozí chování; přepsat jde v nastaveni.json (jen klíče, které chceš jinak).
const VYCHOZI = {
  server: '',               // id serveru na Discordu
  mistnost: 'U Abyssy',     // hlasová místnost, kam Abyssa přijde
  zapisky: 'zápisky',       // textový kanál na shrnutí ('' = neposílat)
  povoleni: [],             // id lidí, které Abyssa slyší; prázdné = jen majitel serveru
  model: 'sonnet',          // který Claude přemýšlí
  hlas: 4,                  // pořadí hlasu v modelu: 0–4 = F1–F5, 5–9 = M1–M5
  kroky: 4,                 // 4 = rychlý hlas, 8 = lepší a pomalejší
  ticho: 0.8,               // kolik sekund ticha znamená „domluvil“
  skok: 0.35,               // jak dlouho musíš mluvit, než Abyssa přestane (s)
};
function nastaveni() {
  const f = path.join(SLOZKA, 'nastaveni.json');
  return { ...VYCHOZI, ...(fs.existsSync(f) ? JSON.parse(fs.readFileSync(f, 'utf8')) : {}) };
}
const token = () => fs.readFileSync(path.join(SLOZKA, 'token'), 'utf8').trim();
module.exports = { SLOZKA, nastaveni, token };
