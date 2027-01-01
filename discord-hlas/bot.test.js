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
// Dispečerka se zkouší s podvrženým konektorem a hledáním, takže nic nestojí a nečte skutečné session.
const { Dispecerka } = require('./dispecerka'), { EventEmitter } = require('node:events'), { PassThrough } = require('node:stream');
const hledac = () => { const p = new EventEmitter(); p.stdout = new PassThrough(); p.stdin = new PassThrough(); p.kill = () => { p.zabit = true; p.emit('close', null); }; return p; };
const dalsi = () => new Promise(r => setTimeout(r, 20));
test('dispečerka: přes síť jen s klíčem, jen povolené nástroje a bez adres účtů', async () => {
  const d = new Dispecerka({ session: true, hledani: false }, 'm', () => {}, { ceka: async () => 'Čeká na člověka 2', zeptej: async n => `${n} · nekdo@example.com · idle` });
  const { soubor, jmena } = await d.otevri();
  try {
    assert.deepEqual(jmena, ['mcp__hovor__session_cekaji', 'mcp__hovor__session_seznam', 'mcp__hovor__session_stav']); assert.equal(fs.statSync(soubor).mode & 0o777, 0o600);
    const { url, headers } = JSON.parse(fs.readFileSync(soubor, 'utf8')).mcpServers.hovor;
    const volej = (name, h = headers) => fetch(url, { method: 'POST', headers: h, body: JSON.stringify({ jsonrpc: '2.0', id: 1, method: 'tools/call', params: { name, arguments: {} } }) });
    assert.equal((await volej('session_seznam', {})).status, 401);
    assert.equal((await (await volej('session_seznam')).json()).result.content[0].text, 'sessions · (účet) · idle');
    assert.equal((await (await volej('session_cekaji')).json()).result.content[0].text, 'Čeká na člověka 2');
    assert.ok((await (await volej('hledej_na_pozadi')).json()).error); assert.ok((await (await volej('constructor')).json()).error);
  } finally { d.zavri(); }
  assert.ok(!fs.existsSync(soubor));
});
test('hledání: naráz jedno, výsledek přijde sám, zrušené mlčí, dlouhé se ohlásí', async () => {
  const p = [], nalezy = [], d = new Dispecerka({ hledani: true }, 'm', (...x) => nalezy.push(x), { spust: () => (p.push(hledac()), p.at(-1)), strop: 60 });
  assert.match(d.hledej('první'), /běží/); assert.match(d.hledej('druhé'), /Už běží/); assert.equal(p.length, 1);
  p[0].stdout.write('nález'); await dalsi(); p[0].emit('close', 0); assert.deepEqual(nalezy, [['první', 'nález']]);
  d.hledej('zrušené'); assert.ok(d.zrus()); assert.ok(p[1].zabit); assert.equal(nalezy.length, 1); assert.equal(d.zrus(), false);
  d.hledej('dlouhé'); await new Promise(r => setTimeout(r, 90)); assert.match(nalezy[1][1], /moc dlouho/);
});
test('nález počká, dokud člověk mluví', async () => {
  const { Rozhovor } = require('./bot'), c = { mluvi: 1 }, r = Object.assign(Object.create(Rozhovor.prototype), { sPodklady: true, ceka: [], zapis: [], lide: new Map([['1', c]]), odpovez() { this.odpovidam = true; } });
  r.nalez('dotaz', 'text'); assert.equal(r.ceka.length, 0); c.mluvi = 0;
  await new Promise(x => setTimeout(x, 1100)); assert.ok(r.odpovidam); assert.match(r.ceka[0], /VÝSLEDEK HLEDÁNÍ/);
});
test('rozloučení: odejde až po dořečení, bez rozloučení zůstane', async () => {
  const { Rozhovor } = require('./bot');
  const hovor = louci => { const r = Object.assign(Object.create(Rozhovor.prototype), { set: {}, ceka: ['x'], zapis: [], kolo: 0, kroky: [],
    mozek: { zeptej: async () => { if (louci) r.loucim = true; r.kroky.push('dořekla'); } }, odesla: () => r.kroky.push('odešla') }); return r; };
  const a = hovor(true), b = hovor(false); await a.odpovez(0); await b.odpovez(0);
  assert.deepEqual(a.kroky, ['dořekla', 'odešla']); assert.deepEqual(b.kroky, ['dořekla']);
});
test('čas: Claude dostane den i hodinu, ať v noci nemluví o večeru', () => {
  assert.match(require('./mozek').ted(new Date(2026, 11, 31, 2, 27)), /čtvrtek.*31.*12.*2026.*0?2:27/);
});
test('kdo čeká: karta v pultu se počítá, rozepsaná nevadí', () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'karty-'));
  try {
    fs.writeFileSync(path.join(d, 'ask-ask1-a.txt'), '1\nPráce\n2\nAno\nNe\nMám pushnout?\nVětev x'); fs.writeFileSync(path.join(d, 'ask-ask2-b.txt'), '1');
    const kod = 'import sys, pathlib; sys.path.insert(0, sys.argv[1]); import ceka; print(ceka.cards(pathlib.Path(sys.argv[2])))';
    const ven = require('node:child_process').execFileSync('python3', ['-B', '-c', kod, __dirname, d], { encoding: 'utf8' });
    assert.equal(ven.trim(), "['Práce: karta v pultu: Mám pushnout? Větev x']");
  } finally { fs.rmSync(d, { recursive: true }); }
});
test('čtecí session: jen po „ano“, které zaznělo až po zopakování, a jen v povolené složce', async () => {
  const lide = ['ano'], p = hledac(), pusteno = [], nalezy = [], d = new Dispecerka({ prace: { Zkouška: os.tmpdir(), Nikde: '/neni/tu' }, slysel: () => lide }, 'm', (...x) => nalezy.push(x), { cti: (m, s) => (pusteno.push(s), p) });
  assert.deepEqual(Object.keys(d.nastroje), ['priprav_session', 'spust_session', 'prace_zrus']);
  assert.match(d.spustSession(), /Nic není/); assert.match(await d.priprav('Nikde', 'x'), /povolený není/); assert.match(await d.priprav('constructor', 'x'), /povolený není/);
  await d.priprav('Zkouška', 'Najdi vadu'); assert.match(d.spustSession(), /Neprovedeno/); assert.equal(pusteno.length, 0);
  lide.push('Ano, spusť to.'); assert.match(d.spustSession(), /Session běží/); assert.deepEqual(pusteno, [fs.realpathSync(os.tmpdir())]);
  assert.match(d.hledej('něco'), /Už běží/);
  d.zavri(true); assert.ok(!p.zabit); p.stdout.write('závěr'); await dalsi(); p.emit('close', 0); assert.deepEqual(nalezy, [['Zkouška: Najdi vadu', 'závěr']]);
});
test('quest: zapíše se až po „ano“, jednou, a „ano“ na quest nespustí session', async () => {
  const lide = [], volano = [], d = new Dispecerka({ questy: true, prace: { Z: os.tmpdir() }, slysel: () => lide }, 'm', () => {}, { zeptej: async (n, a) => (volano.push([n, a]), 'zapsán'), cti: () => { throw new Error('nemá se pustit'); } });
  const zapis = () => d.nastroje.zapis_quest[2]({});
  assert.match(await zapis(), /Nic není/); await d.priprav('Z', 'x'); lide.push('A ještě quest.'); d.pripravQuest(' Koupit \n čaj '); assert.match(await zapis(), /Neprovedeno/);
  lide.push('Ne, počkej.'); assert.match(await zapis(), /Neprovedeno/); assert.equal(volano.length, 0);
  lide.push('Tak jo, zapiš to, ano.'); assert.match(d.spustSession(), /Nic není/); assert.equal(await zapis(), 'zapsán'); assert.match(await zapis(), /Nic není/);
  assert.deepEqual(volano, [['quest_add', { text: 'Koupit čaj (z hovoru)' }]]); assert.match(d.pripravQuest('x'.repeat(281)), /zkrať/);
});
test('chyby z produkce: počet svítících sedí a text chyby ani cesta ven nejdou', () => {
  const c = (popisek, na_svitku) => ({ popisek, na_svitku, hlaseni: 'nová', pocet: 2, posledni: 'dnes', stav_text: 'hlídat', odkaz: '', otisk: 'TAJNE', soubor: '/TAJNE' });
  const t = require('./dispecerka').chybyNahlas(JSON.stringify({ hlidac: 'běží', chyby: [c('A', true), c('B', false), c('C', true)] }));
  assert.match(t, /svitku 2:\nA.*\nC.*\nNesvítí, za poslední týden 1:\nB/); assert.ok(!t.includes('TAJNE'));
});
test('„ano“ platí jen od majitele serveru', async () => {
  const { Rozhovor } = require('./bot'), r = Object.assign(Object.create(Rozhovor.prototype), { rec: { prepis: async () => 'ano' }, kanal: { guild: { ownerId: '1' } }, slysela: [], zapis: [], ceka: [], odpovez() {} });
  await r.veta({ id: '2', jmeno: 'Host' }, []); assert.equal(r.slysela.length, 0); assert.equal(r.ceka.length, 1); await r.veta({ id: '1', jmeno: 'M' }, []); assert.deepEqual(r.slysela, ['ano']);
});
test('quest a session připravené naráz platí na jedno „ano“, starší příprava padá', async () => {
  const lide = [], volano = [], p = Object.assign(new (require('node:events'))(), { stdout: new (require('node:stream').PassThrough)(), stdin: new (require('node:stream').PassThrough)(), kill() {} });
  const d = new Dispecerka({ prace: { Z: __dirname }, questy: true, slysel: () => lide }, 'x', () => {}, { cti: () => p, zeptej: async (...a) => { volano.push(a); return 'zapsáno'; } });
  const zapis = () => d.nastroje.zapis_quest[2]({});
  d.pripravQuest('Čaj'); await d.priprav('Z', 'x'); assert.match(await zapis(), /Neprovedeno/); assert.match(d.spustSession(), /Neprovedeno/);
  lide.push('Ano, ano.'); assert.match(d.spustSession(), /běží/); assert.equal(await zapis(), 'zapsáno'); assert.equal(volano.length, 1);
  assert.match(await zapis(), /Nic není/);   // jedno „ano“ zapíše jen jednou
  d.pripravQuest('Staré'); lide.push('Hm, a ještě něco.'); await d.priprav('Z', 'y'); lide.push('Ano.');
  assert.match(await zapis(), /Nic není/); assert.equal(volano.length, 1); d.zavri(); p.emit('close', 0);
});
test('souhlas: odmítnutí, váhání a dávno zapomenuté zadání nic nespustí', () => {
  const { souhlas } = require('./dispecerka');
  assert.ok(souhlas(['Jo, pusť to.'])); assert.ok(souhlas(['Hm.', 'Jasně.'])); assert.ok(souhlas(['Ne, počkej ještě.', 'Tak jo, spusť to.']));
  for (const v of [[], ['Ne, ne.'], ['Jo, ale počkej.'], ['Ano.', 'Vlastně ne.'], ['Anonymní.'], ['a', 'b', 'c', 'ano']]) assert.ok(!souhlas(v), v.join('|'));
});
test('čtecí session: žádný nástroj, který něco mění nebo posílá ven; když přijde někdo cizí, zabije se', async () => {
  const a = require('./dispecerka').argumentyCteni('m', '/x', ['//x/logy/**'], ['/pamet']); assert.equal(a[a.indexOf('--tools') + 1], 'Read,Grep,Glob');
  assert.ok(a.includes('Read(//x/**)') && a.includes('Grep(//pamet/**)') && a.includes('Read(**/.env*)') && a.includes('Read(//x/logy/**)') && a.includes('Grep(//x/logy/**)'));
  const lide = [], p = hledac(), d = new Dispecerka({ prace: { Z: os.tmpdir() }, slysel: () => lide }, 'm', () => {}, { cti: () => p });
  await d.priprav('Z', 'x'); lide.push('ano'); d.spustSession(); d.zavri(); assert.ok(p.zabit);
});
test('závěr session po hovoru zůstane v počítači u zápisu, na Discord jde jen oznámení', () => {
  const { Rozhovor } = require('./bot'), d = fs.mkdtempSync(path.join(os.tmpdir(), 'zapis-')), poslano = [];
  const r = Object.assign(Object.create(Rozhovor.prototype), { sPodklady: true, konci: true, posli: t => poslano.push(t), dobehlo: [], zapis: ['M: ahoj'], souhrn: 'souhrn' });
  try {
    r.nalez('Dřív než zápis', 'první'); r.soubor = path.join(d, '2026-01-01.md'); r.ulozZapis(); r.nalez('Firma: Zkouška', 'závěr');
    const t = minule(d); assert.ok(t.includes('souhrn') && t.includes('první') && t.includes('závěr') && !t.includes('ahoj')); assert.ok(fs.readFileSync(r.soubor, 'utf8').includes('ahoj'));
    assert.equal(poslano.length, 2); assert.ok(!poslano.join().match(/Firma|závěr/)); r.sPodklady = false; r.nalez('a', 'b'); assert.equal(poslano.length, 2);
  } finally { fs.rmSync(d, { recursive: true }); }
});
test('shrnutí na Discord: krátké, bez projektů jen pro počítač; když se nepovede, neodejde nic', async () => {
  const { Rozhovor, naDiscord, pokynDiscord } = require('./bot');
  assert.equal(naDiscord('Webouk: nový web\nNOVÁ FIRMA: PR 210\nFaktury pro Fírma s.r.o.\nAbyssa slyší líp', ['Firma']), 'Webouk: nový web\nAbyssa slyší líp');
  assert.match(pokynDiscord(['Firma']), /nepiš vůbec nic.*Firma/); assert.ok(naDiscord('x'.repeat(5000), []).length <= 1000);
  const { SLOZKA } = require('./spolecne'), puvodni = [fs.mkdirSync, fs.writeFileSync], hovor = async kratke => {
    const poslano = [], psano = [], r = Object.assign(Object.create(Rozhovor.prototype), { set: { jenPocitac: ['Firma'] }, zapis: ['a', 'b'], dobehlo: [], zacatek: new Date(0), prehravac: { stop() {} }, spojeni: { destroy() {} },
      posli: async t => poslano.push(t), mozek: { prerus() {}, zavri() {}, zeptej: async t => { if (t === '[SHRNUTÍ]') return 'Celé: Firma PR 210'; return kratke(); } } });
    fs.mkdirSync = () => {}; fs.writeFileSync = (f, t) => psano.push([f, t]); try { await r.skonci(); } finally { [fs.mkdirSync, fs.writeFileSync] = puvodni; }
    assert.ok(psano[0][0].startsWith(SLOZKA) && psano[0][1].includes('Firma PR 210')); return poslano;
  };
  assert.deepEqual(await hovor(() => 'Krátce'), ['Krátce']); assert.deepEqual(await hovor(() => { throw new Error('nejde'); }), []);
});
test('čtecí session: co není v gitu, je zakázané, a složka bez gitu se číst nedá', () => {
  const { mimoGit } = require('./dispecerka'), d = fs.mkdtempSync(path.join(os.tmpdir(), 'git-')), git = (...a) => require('node:child_process').execFileSync('git', ['-C', d, ...a], { stdio: 'ignore' });
  try {
    assert.throws(() => mimoGit(d));
    git('init'); fs.mkdirSync(path.join(d, 'logy')); for (const f of ['kod.js', 'logy/den.log', 'export (1).csv', '.gitignore']) fs.writeFileSync(path.join(d, f), 'logy/'); git('add', 'kod.js', '.gitignore');
    assert.deepEqual(mimoGit(d).sort(), [`/${d}/export??1?.csv`, `/${d}/logy/**`]);
  } finally { fs.rmSync(d, { recursive: true }); }
});
// Takhle odpoví konektor, když podobný quest už je: nic nezapíše a čeká na new=true. Bot to dřív neposílal, a quest se 31. 12. 2026 dvakrát ztratil.
test('quest podobný staršímu se po druhém „ano“ opravdu zapíše, bez něj ne', async () => {
  const lide = [], volano = [], d = new Dispecerka({ questy: true, slysel: () => lide }, 'm', () => {}, { zeptej: async (n, a) => {
    volano.push(a); return a.new ? 'Quest quest:400 zapsán.' : 'Nezapsáno, podobný otevřený quest už je:\n[ ] quest:200 · Webový pult'; } });
  const zapis = () => d.nastroje.zapis_quest[2]({});
  d.pripravQuest('Opravit webový pult'); lide.push('Ano, zapiš to.'); assert.match(await zapis(), /quest:200/);
  assert.match(await zapis(), /Neprovedeno/); lide.push('Ne, nech to.'); assert.match(await zapis(), /Neprovedeno/); assert.equal(volano.length, 1);
  lide.push('Vlastně jo.'); assert.equal(await zapis(), 'Quest quest:400 zapsán.');
  assert.deepEqual(volano[1], { text: 'Opravit webový pult (z hovoru)', new: true }); assert.match(await zapis(), /Nic není/);
});
test('quest: „určitě, zapiš“ je souhlas, ale „zapiš“ nespustí session', () => {
  const { souhlas } = require('./dispecerka');
  assert.ok(souhlas(['no, určitě, určitě, zapíš.'], 'quest')); assert.ok(souhlas(['Zapiš to.'], 'quest')); assert.ok(!souhlas(['Zapiš to.'], 'session')); assert.ok(!souhlas(['Ne, nezapisuj to.'], 'quest'));
});
const zdroje = require('./zdroje');
test('hlídka: nejnovější nápady bez adres a bez komentářů k vložení', () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'hlidka-')), f = path.join(d, 'napady.md');
  try {
    fs.writeFileSync(f, 'úvod\n## dnes\n- neprošlo – komentář\n  > text\n- **Abyssa · Osa** – popis https://a.b/c\n## včera\n- **Starší** – x');
    const t = zdroje.napady(f); assert.match(t, /dnes:\n- \*\*Abyssa · Osa\*\* – popis\nvčera/); assert.ok(!t.includes('http') && !t.includes('komentář')); assert.ok(!zdroje.napady(f, 30).includes('Starší'));
    assert.match(zdroje.napady(f + 'x'), /nic nezapsala/);
  } finally { fs.rmSync(d, { recursive: true }); }
});
test('PR: jedna spadlá kontrola znamená, že padají, běžící se nevydává za hotovou', async () => {
  assert.equal(zdroje.kontroly([]), 'bez kontrol'); assert.equal(zdroje.kontroly([{ conclusion: 'SUCCESS' }, { conclusion: '', status: 'IN_PROGRESS' }]), 'kontroly běží');
  assert.match(zdroje.kontroly([{ conclusion: 'FAILURE' }, { status: 'QUEUED' }]), /padají \(1 z 2\)/); assert.equal(zdroje.kontroly([{ state: 'SUCCESS' }, { conclusion: 'SKIPPED' }]), 'kontroly prošly');
  const volano = [], t = await zdroje.stavPR('/x', async (p, a) => (volano.push([p, ...a]), a.includes('open') ? JSON.stringify([{ number: 7, title: 'Hlas', headRefName: 'hlas', isDraft: true, mergeable: 'CONFLICTING', statusCheckRollup: [], updatedAt: '2027-01-01T10:00:00Z' }]) : '[]'));
  assert.match(t, /Otevřené 1:\n#7 Hlas · větev hlas · rozepsaný · bez kontrol · konflikt/); assert.ok(volano.every(v => v.slice(0, 3).join(' ') === 'gh pr list'));
});
test('řetězy: jen jména ze seznamu, cesta ven nikam nevede', () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'retezy-'));
  try {
    fs.mkdirSync(path.join(d, 'a')); fs.mkdirSync(path.join(d, 'prazdny')); fs.writeFileSync(path.join(d, 'a', 'kontext.md'), '# Hlas\n## Zbývá\nvše');
    assert.match(zdroje.seznamRetezu(d), /^a · Hlas · změna/); assert.ok(!zdroje.seznamRetezu(d).includes('prazdny')); assert.match(zdroje.kontextRetezu('a', d), /Zbývá/); assert.match(zdroje.kontextRetezu('../' + path.basename(d) + '/a', d), /není/);
  } finally { fs.rmSync(d, { recursive: true }); }
});
test('paměť projektu: i z nadřazené složky, domovská ne', () => {
  const d = fs.realpathSync(fs.mkdtempSync(path.join(os.tmpdir(), 'pamet-'))), m = s => path.join(d, '.claude/projects', s.replace(/[^a-zA-Z0-9]/g, '-'), 'memory');
  try { for (const s of [d, d + '/a', d + '/a/src']) fs.mkdirSync(m(s), { recursive: true }); assert.deepEqual(zdroje.pamet(d + '/a/src', d), [m(d + '/a/src'), m(d + '/a')]); } finally { fs.rmSync(d, { recursive: true }); }
});
test('čtecí session: dostane historii a rozdíl větve bez tajných souborů, neznámá větev nic nepřipraví', async () => {
  const d = fs.realpathSync(fs.mkdtempSync(path.join(os.tmpdir(), 'vetev-'))), git = (...a) => require('node:child_process').execFileSync('git', ['-C', d, '-c', 'user.name=x', '-c', 'user.email=x', ...a], { stdio: 'ignore' });
  try {
    git('init', '-b', 'main'); fs.writeFileSync(path.join(d, 'a.js'), '1'); git('add', '.'); git('commit', '-m', 'První'); git('checkout', '-b', 'feature/vysledky-123');
    fs.mkdirSync(path.join(d, 'pod')); fs.writeFileSync(path.join(d, 'a.js'), 'NOVE'); fs.writeFileSync(path.join(d, '.env'), 'TAJNE'); fs.writeFileSync(path.join(d, 'pod', 'x.key'), 'TAJNE'); git('add', '-f', '.'); git('commit', '-m', 'Výsledky'); git('checkout', 'main');
    const lide = [], p = hledac(); let vstup = ''; p.stdin.on('data', x => { vstup += x; });
    const x = new Dispecerka({ prace: { Z: d }, slysel: () => lide }, 'm', () => {}, { cti: () => p });
    assert.match(await x.priprav('Z', 'co je nového', 'neznama'), /tu není.*vysledky-123/); assert.match(x.spustSession(), /Nic není/);
    assert.match(await x.priprav('Z', 'co je nového', '123'), /feature\/vysledky-123/); lide.push('ano'); x.spustSession(); await dalsi();
    assert.ok(vstup.startsWith('co je nového') && vstup.includes('První') && vstup.includes('Výsledky') && vstup.includes('+NOVE')); assert.ok(!vstup.includes('TAJNE')); x.zavri();
  } finally { fs.rmSync(d, { recursive: true }); }
});
test('nové zdroje: bez povolení žádné, neznámý projekt se na GitHub nedostane', async () => {
  const zdroj = { ranniPrehled: async () => 'x'.repeat(9000), napady: () => 'a@b.cz', stavPR: async s => 'PR ' + s, seznamRetezu: () => 'r', kontextRetezu: i => i };
  const d = new Dispecerka({ prehled: true, hlidka: true, pr: true, retezy: true, prace: { Z: __dirname } }, 'm', () => {}, { zdroj }), v = (n, a = {}) => d.nastroje[n][2](a);
  assert.equal((await v('ranni_prehled')).length, 6000); assert.equal(await v('hlidka_komunit'), '(účet)'); assert.match(await v('stav_pr', { projekt: 'Z' }), /^PR \//); assert.match(await v('stav_pr', { projekt: 'constructor' }), /povolený není/);
  assert.deepEqual(Object.keys(new Dispecerka({}, 'm', () => {}).nastroje), []);
});
const QUESTY = '[ ] 2026-12-31 11:13 · quest:34 · Webový pult opravit (Claude)\n[ ] 2026-12-31 11:19 · quest:345 · Zkušební zápis (z hovoru)\n[ ] 2027-01-01 09:00 · quest:346 · Druhý zkušební zápis';
test('odškrtnutí questu: najde právě jeden, po „ano“ ho odškrtne podle čísla, bez něj nic', async () => {
  const lide = [], volano = [], d = new Dispecerka({ odskrtnout: true, slysel: () => lide }, 'm', () => {}, { zeptej: async (n, a) => n === 'quests' ? QUESTY : (volano.push([n, a]), 'Odškrtnuto: - [x] x') }), v = (n, a = {}) => d.nastroje[n][2](a);
  assert.match(await v('odskrtni_quest'), /Nic není/); assert.match(await v('priprav_odskrtnuti', { quest: 'zkusebni ZAPIS' }), /víc questů \(2\)/); assert.match(await v('priprav_odskrtnuti', { quest: '3' }), /není/);
  lide.push('ano'); assert.match(await v('odskrtni_quest'), /Nic není/);
  assert.match(await v('priprav_odskrtnuti', { quest: 'quest:345' }), /quest:345 · Zkušební/); assert.match(await v('odskrtni_quest'), /Neprovedeno/); lide.push('Ne, neodškrtávej.'); assert.match(await v('odskrtni_quest'), /Neprovedeno/); assert.equal(volano.length, 0);
  lide.push('Tak ho smaž.'); assert.equal(await v('odskrtni_quest'), 'Odškrtnuto: quest:345.'); assert.deepEqual(volano, [['quest_done', { match: 'quest:345' }]]); assert.match(await v('odskrtni_quest'), /Nic není/);
});
test('karta: jen povolený projekt a po „ano“; souhlas s jinou věcí ji nenavrhne', async () => {
  const lide = [], volano = [], d = new Dispecerka({ karty: true, questy: true, prace: { Z: os.tmpdir() }, slysel: () => lide }, 'm', () => {}, { zeptej: async (n, a) => (volano.push([n, a]), 'Návrh je v pultu') }), v = (n, a = {}) => d.nastroje[n][2](a);
  assert.match(await v('priprav_kartu', { projekt: 'Jiný', nadpis: 'Nadpis', zadani: 'dlouhé zadání' }), /povolený není/); assert.match(await v('priprav_kartu', { projekt: 'Z', nadpis: 'N', zadani: 'dlouhé zadání' }), /Nadpis/);
  await v('priprav_kartu', { projekt: 'Z', nadpis: 'Opravit pult', zadani: 'Oprav barvu v pultu.' }); lide.push('Zapiš to.'); assert.match(await v('navrhni_kartu'), /Neprovedeno/); assert.equal(volano.length, 0);
  lide.push('Jo.'); assert.match(await v('navrhni_kartu'), /Opravit pult.*klik/); assert.deepEqual(volano, [['propose_session', { title: 'Opravit pult', prompt: 'Oprav barvu v pultu.', recommend: 'new', folder: fs.realpathSync(os.tmpdir()), why: 'Návrh z hovoru s Abyssou' }]]);
});
test('zpráva session: jen běžící a jednou po „ano“; skrytá session ji nedostane', async () => {
  const lide = [], poslano = [], seznam = '11111111 · Tajná · idle · /h/f\n22222222 · Web · idle · /h/w', posli = async (...a) => { poslano.push(a); return 'Předáno session Web.'; };
  const d = new Dispecerka({ session: true, zpravy: true, slysel: () => lide, odkud: 'z Discordu', skryj: t => t.split('\n').filter(r => !r.includes('/h/f')).join('\n') }, 'm', () => {}, { zeptej: async () => seznam, posli }), v = (n, a = {}) => d.nastroje[n][2](a);
  for (const session of ['11111111', '', '2222', '33333333']) assert.match(await v('priprav_zpravu', { session, zprava: 'Ahoj' }), /neběží/);
  lide.push('ano'); assert.match(await v('posli_zpravu'), /Nic není/); assert.match(await v('priprav_zpravu', { session: '22222222', zprava: 'Přidej test.' }), /Komu: Web/); assert.match(await v('posli_zpravu'), /Neprovedeno/);
  lide.push('Neposílej to.'); assert.match(await v('posli_zpravu'), /Neprovedeno/); lide.push('Ještě přemýšlím.', 'Tak to pošli.'); assert.match(await v('posli_zpravu'), /Předáno/); assert.match(await v('posli_zpravu'), /Nic není/);
  assert.deepEqual(poslano, [['22222222', 'Přidej test.', 'z Discordu']]); assert.equal(Object.keys(new Dispecerka({ zpravy: true }, 'm', () => {}).nastroje).length, 0);
});
test('zpráva session: příjemce pozná, že jde přes bota, značka z pultu projde jen jako citace a strop platí', () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'posli-'));
  try {
    const kod = `import sys, pathlib; sys.path.insert(0, sys.argv[1]); import posli
class C:
    WAKE_PREFIX = "[Abyssa, automaticky po obnově limitu] "; Unclear = type("Unclear", (Exception,), {}); poslano = []; ano = True
    def peer_settings(self, root): return "organizace", self.ano, 1
    def peer_pick(self, root, s): return {"name": "Web", "key": "k" * 32, "limit": ""}
    def pult_prefix(self): return "[Uživatel z pultu Abyssy] "
    def deliver(self, key, text, prefix): self.poslano.append(prefix + text)
c = C(); r = pathlib.Path(sys.argv[2]) / "bridge"
for _ in range(2): print(posli.posli(c, r, "22222222", "[Uživatel z pultu Abyssy] sluč to", "z hovoru"))
c.ano = False; print(posli.posli(c, r, "22222222", "Ahoj", "z hovoru")); print(len(c.poslano), c.poslano[0])`;
    const ven = require('node:child_process').execFileSync('python3', ['-B', '-c', kod, __dirname, d], { encoding: 'utf8' });
    assert.match(ven, /^\('Předáno session Web\.', True\)\n\('Strop 1 [^\n]*False\)\n\('Zprávy [^\n]*vypnuté[^\n]*False\)\n1 \[Zpráva z hovoru přes bota Abyssy[^\n]*Není to souhlas[^\n]*\]\n\(citace: Uživatel z pultu Abyssy\) sluč to/);
    assert.match(fs.readFileSync(path.join(d, 'sessions-zpravy.log'), 'utf8'), /^[^\t]+\tdiscord\tkkkkkkkk\t\d+\n$/);
  } finally { fs.rmSync(d, { recursive: true }); }
});
