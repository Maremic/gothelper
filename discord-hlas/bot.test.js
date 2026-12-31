// Zkoušky toho, co jde ověřit bez Discordu, modelů a Clauda: dělení na věty, převod zvuku a hlavně kdo kam vidí. Spuštění: npm test
const test = require('node:test'), assert = require('node:assert');
const fs = require('node:fs'), os = require('node:os'), path = require('node:path');
const { podklady, minule } = require('./spolecne'), { jeCizi } = require('./bot');
const { PermissionFlagsBits: P } = require('discord.js');
const { vety, zacatek, pokyn, nastroje } = require('./mozek'), { na16k, proDiscord, odCasu } = require('./rec'), { prava } = require('./postav-server');

test('věty: datum větu nekončí, rozepsaný zbytek čeká', () => {
  assert.deepEqual(vety('Sejdeme se 30. prosince. Co ty na to? Já bych'), [['Sejdeme se 30. prosince.', 'Co ty na to?'], 'Já bych']);
});
test('první věta smí začít u čárky, krátká ne', () => {
  assert.deepEqual(zacatek('Můj nápad je udělat z toho hru, kterou budou znát'), ['Můj nápad je udělat z toho hru,', 'kterou budou znát']);
  assert.equal(zacatek('Jo, to jde'), null);
});
test('zvuk: tón projde tam a zpátky ve správné délce i síle', () => {
  const s = Float32Array.from({ length: 44100 }, (_, i) => 0.5 * Math.sin(2 * Math.PI * 440 * i / 44100));
  const pcm = proDiscord(s, 44100), z = na16k(pcm);
  assert.equal(pcm.length, 48000 * 4); assert.equal(z.length, 16000);
  assert.ok(Math.abs(Math.max(...z) - 0.5) < 0.02);
});
test('podklady: složka i soubor se načtou, chybějící cesta nevadí, jiné přípony ne', () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'podklady-'));
  try {
    fs.writeFileSync(path.join(d, 'a.md'), 'Webouk dělá weby\n- [x] HOTOVO\n- [ ] zbývá'); fs.writeFileSync(path.join(d, 'token.txt'), 'TAJNE');
    const chyby = [], t = podklady([d, path.join(d, 'a.md'), '/neni/tu'], (...x) => chyby.push(x));
    assert.equal(t.match(/Webouk dělá weby/g).length, 2); assert.ok(!t.includes('TAJNE') && !t.includes('HOTOVO') && t.includes('zbývá')); assert.equal(chyby.length, 1);
    assert.ok(pokyn(t).includes('Webouk')); assert.ok(!pokyn('').includes('<podklady>'));
  } finally { fs.rmSync(d, { recursive: true }); }
});
test('nástroje: bez povolení žádné, jinak jen čtení daných složek a vyhledávač', () => {
  assert.deepEqual(nastroje([], false), ['--tools', '']);
  const n = nastroje(['/pamet'], true); assert.equal(n[1], 'Read,Grep,WebSearch'); assert.ok(n.includes('Read(//pamet/**)') && n.includes('dontAsk'));
});
test('minulé hovory: jen poslední tři a bez doslovného přepisu', () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'minule-'));
  try {
    for (const i of [1, 2, 3, 4]) fs.writeFileSync(path.join(d, `2026-01-0${i}.md`), `souhrn${i}\n\n## Přepis\n\ndoslova${i}`);
    const t = minule(d); assert.ok(!t.includes('souhrn1') && t.includes('souhrn2') && t.includes('souhrn4') && !t.includes('doslova'));
    fs.writeFileSync(path.join(d, '2026-01-05.md'), '\n\n## Přepis\n\ndoslova5'); assert.ok(minule(d).includes('doslova5'));
    assert.equal(minule(d + '/neni'), '');
  } finally { fs.rmSync(d, { recursive: true }); }
});
test('cizí v místnosti: nepovolený člověk ano, povolený ani bot ne', () => {
  const kanal = (...m) => ({ members: new Map(m.map(x => [x.id, x])) }); const c = (...m) => { const k = kanal(...m); k.members.some = f => [...k.members.values()].some(f); return k; };
  const ja = { id: '1', user: { bot: false } }, bot = { id: '2', user: { bot: true } }, host = { id: '3', user: { bot: false } };
  assert.equal(jeCizi(c(ja, bot), new Set(['1'])), false); assert.equal(jeCizi(c(ja, bot, host), new Set(['1'])), true);
});
test('soukromá kategorie je zavřená všem, neznámý přístup skončí chybou', () => {
  const g = { id: 'vsichni' }, role = new Map([['Parta', { id: 'parta' }]]);
  assert.ok(prava('soukrome', g, role, 'bot').find(x => x.id === 'vsichni').deny.includes(P.ViewChannel));
  assert.ok(prava('role:Parta', g, role, 'bot').find(x => x.id === 'vsichni').deny.includes(P.ViewChannel));
  assert.throws(() => prava('soukromne', g, role, 'bot')); assert.throws(() => prava('role:Nikdo', g, role, 'bot'));
});
test('hodiny bota neskočí, ani když skočí hodiny počítače', () => {
  const { execFileSync } = require('node:child_process');
  // V novém procesu: skok napodobí podvržené Date.now, které musí hodiny.js nahradit.
  const kod = `Date.now = () => 5; require('./hodiny'); const a = Date.now(); console.log(a > 1.7e12 && Date.now() - a < 100)`;
  assert.equal(execFileSync(process.execPath, ['-e', kod], { cwd: __dirname, encoding: 'utf8' }).trim(), 'true');
  assert.match(fs.readFileSync(path.join(__dirname, 'bot.js'), 'utf8').split('\n').find(r => r.includes('require(')), /hodiny/);
});
test('přepis: česká předpona se do textu nedostane, první slovo věty zůstane', () => {
  const r = { tokens: [' Dob', 'ře', '.', ' Tak', ' jo', '.'], timestamps: [0.1, 0.4, 4.5, 5.2, 5.5, 5.7] };
  assert.equal(odCasu(r, 4.95), 'Tak jo.'); assert.equal(odCasu(r, 6), '');
});
