// Zkoušky psaní s botem bez Discordu a bez Clauda. Hlídají hlavně to, komu odpoví, kde má soukromé podklady a co se na Discord nesmí dostat.
const test = require('node:test'), assert = require('node:assert');
const fs = require('node:fs'), os = require('node:os'), path = require('node:path');
const { ChannelType, PermissionFlagsBits: P } = require('discord.js');
const { Psani, proPsani, jenMy, bezAdres, odpovedNaDiscord } = require('./psani'), { Dispecerka } = require('./dispecerka'), { pokyn } = require('./mozek');
const SET = { server: 'g', povoleni: [], podklady: [], cteni: [], prace: {}, jenPocitac: ['Firma'], model: 'm', psaniMinut: 20 };
const chvili = (ms = 10) => new Promise(r => setTimeout(r, ms));

// Kanál s právy: kdo = { role nebo člověk: vidí }. Role „vsichni“ platí pro celý server.
const kanal = (id, vidi = {}, lide = {}) => {
  const role = new Map([['vsichni', { id: 'vsichni' }], ['parta', { id: 'parta' }], ['bot', { id: 'bot', tags: { botId: 'ja' } }]]);
  const k = { id, type: ChannelType.GuildText, guild: { roles: { cache: role } }, poslano: [], historie: [], permissionsFor: r => ({ has: () => !!vidi[r.id] }), async sendTyping() {}, async send(x) { k.poslano.push(x); },
    permissionOverwrites: { cache: new Map(Object.entries(lide).map(([i, ano]) => [i, { id: i, allow: { has: p => ano && p === P.ViewChannel } }])) }, messages: { fetch: async () => new Map(k.historie.map((x, i) => [i, x])) } };
  return k;
};
const dm = () => Object.assign(kanal('dm'), { type: ChannelType.DM, guild: undefined });
const zprava = (channel, content, { kdo = 'majitel', zminka = true, bot = false } = {}) => ({ id: '9', channel, content, author: { id: kdo, bot, displayName: kdo }, guildId: channel.guild ? 'g' : null, mentions: { users: new Map(zminka ? [['ja', {}]] : []) }, attachments: new Map() });
const sestava = (set = {}, odpovez = async t => 'odpověď') => {
  const mozky = [], dispeceri = [], klient = { user: { id: 'ja' }, guilds: { cache: new Map([['g', { id: 'g', ownerId: 'majitel' }]]) } };
  const p = new Psani(klient, { ...SET, ...set }, () => {}, {
    mozek: (...a) => { const m = { a, dotazy: [], zeptej: async t => { m.dotazy.push(t); return odpovez(t, m); }, zavri() { m.zavreny = true; } }; mozky.push(m); return m; },
    dispecerka: co => { const d = { co, otevri: async () => ({ soubor: 's', jmena: ['n'] }), zavri() { d.zavreny = true; } }; dispeceri.push(d); return d; } });
  return { p, mozky, dispeceri };
};

test('komu odpoví: majiteli v soukromé zprávě a na zmínku; cizímu, botovi a bez zmínky ne', async () => {
  const { p, mozky } = sestava(), k = kanal('k', { vsichni: true }), d = dm();
  for (const m of [zprava(d, 'x', { kdo: 'cizi' }), zprava(k, 'x', { kdo: 'cizi' }), zprava(k, 'x', { zminka: false }), zprava(d, 'x', { bot: true }), { ...zprava(k, 'x'), guildId: 'jiny' }]) await p.prijmi(m);
  assert.equal(mozky.length, 0); assert.equal(k.poslano.length + d.poslano.length, 0);
  await p.prijmi(zprava(d, 'ahoj', { zminka: false })); await p.prijmi(zprava(k, '<@ja> ahoj')); assert.equal(d.poslano[0].content, 'odpověď'); assert.deepEqual(k.poslano[0].allowedMentions, { parse: [] });
  assert.equal(mozky[1].dotazy[0], 'majitel: ahoj'); p.zavri();
});
test('podklady a nástroje jen tam, kam nevidí nikdo jiný', async () => {
  const my = new Set(['majitel']), t = (...a) => jenMy(kanal('k', ...a), my, 'ja');
  assert.ok(jenMy(dm(), my, 'ja')); assert.ok(t({ bot: true }, { ja: true, majitel: true, cizi: false }));
  assert.ok(!t({ vsichni: true })); assert.ok(!t({ parta: true })); assert.ok(!t({}, { cizi: true })); assert.ok(!jenMy({ type: 99 }, my, 'ja'));
  const { p, mozky, dispeceri } = sestava(); await p.prijmi(zprava(kanal('v', { vsichni: true }), 'x')); assert.equal(dispeceri.length, 0); assert.deepEqual(mozky[0].a.slice(1, 5), ['', [], false, undefined]);
  await p.prijmi(zprava(kanal('s'), 'x')); assert.equal(dispeceri.length, 1); p.zavri();
});
test('kanál, který se otevře ostatním, začne s čistou hlavou', async () => {
  const { p, mozky, dispeceri } = sestava(), vidi = {}, k = kanal('k', vidi); await p.prijmi(zprava(k, 'a')); await p.prijmi(zprava(k, 'b')); assert.equal(mozky.length, 1);
  vidi.vsichni = true; await p.prijmi(zprava(k, 'c')); assert.equal(mozky.length, 2); assert.ok(mozky[0].zavreny && dispeceri[0].zavreny); assert.equal(mozky[1].a[1], ''); p.zavri();
});
test('„ano“ jen od majitele a až když ho Claude dostane; zprávy během přemýšlení přijdou naráz', async () => {
  let pust; const { p, mozky, dispeceri } = sestava({ povoleni: ['majitel', 'host'] }, (t, m) => m.dotazy.length === 1 ? new Promise(r => { pust = r; }) : 'druhá'), d = dm(), prvni = p.prijmi(zprava(d, 'zapiš quest'));
  await chvili(); const slysel = dispeceri[0].co.slysel; await p.prijmi(zprava(d, 'ano')); await p.prijmi(zprava(d, 'ano, ano', { kdo: 'host' })); assert.deepEqual(slysel(), ['zapiš quest']);
  pust('první'); await prvni; assert.deepEqual(slysel(), ['zapiš quest', 'ano']); assert.equal(mozky[0].dotazy[1], 'majitel: ano\nhost: ano, ano'); assert.deepEqual(d.poslano.map(x => x.content), ['první', 'druhá']); p.zavri();
});
test('naváže na dřívější zprávy, ale jen od povolených a od sebe', async () => {
  const { p, mozky } = sestava(), d = dm(), h = (id, content) => ({ content, author: { id, displayName: id } }); d.historie = [h('ja', 'novější'), h('cizi', 'PODVRH'), h('majitel', 'starší')];
  await p.prijmi(zprava(d, 'dál')); assert.match(mozky[0].dotazy[0], /majitel: starší\nAbyssa: novější\n[^]*majitel: dál$/); assert.ok(!mozky[0].dotazy[0].includes('PODVRH')); p.zavri();
});
test('chyba Clauda: omluví se a další zpráva začne znovu; po tichu se zavře', async () => {
  const { p, mozky } = sestava({ psaniMinut: 0.0005 }, async (t, m) => { if (mozky.length === 1) { m.mrtvy = true; throw new Error('x'); } return 'jde to'; }), d = dm();
  await p.prijmi(zprava(d, 'a')); assert.match(d.poslano[0].content, /zkus to/); await p.prijmi(zprava(d, 'b')); assert.equal(d.poslano[1].content, 'jde to'); assert.equal(mozky.length, 2);
  await chvili(80); assert.ok(mozky[1].zavreny);
});
test('odpověď: skrytý projekt vypadne, odkazy se samy nenačtou, dlouhá se rozdělí', async () => {
  assert.equal(odpovedNaDiscord('Webouk jede\nO FIRMĚ nic', ['Firma', 'firme']), 'Webouk jede'); assert.match(odpovedNaDiscord('Firma má chybu', ['Firma']), /zůstává to jen v počítači/);
  assert.equal(bezAdres('viz [x](HTTPS://a.cz/b) a hthttps://tps://c.cz'), 'viz [x](a.cz/b) a c.cz');
  const { p } = sestava({}, async () => 'slovo '.repeat(700)), d = dm(); await p.prijmi(zprava(d, 'x')); assert.ok(d.poslano.length > 1 && d.poslano.every(x => x.content.length <= 2000)); p.zavri();
});
test('skrytý projekt: bez podkladů, paměti, práce i chyb z produkce a jeho řádky z výpisů vypadnou', () => {
  const doma = fs.realpathSync(fs.mkdtempSync(path.join(os.tmpdir(), 'psani-'))), m = s => path.join(doma, '.claude/projects', (doma + s).replace(/[^a-zA-Z0-9]/g, '-'), 'memory');
  try {
    for (const s of ['/f/src', '/f', '/w']) fs.mkdirSync(m(s), { recursive: true });
    const s = proPsani({ ...SET, chyby: true, prace: { Firma: doma + '/f/src', Web: doma + '/w' }, podklady: [m('/f') + '/MEMORY.md', m('/w')], cteni: [m('/f/src'), m('/w'), doma + '/f/src/docs'] }, doma);
    assert.deepEqual([s.podklady, s.cteni, Object.keys(s.prace), s.chyby], [[m('/w')], [m('/w')], ['Web'], false]);
    assert.equal(s.skryj(`a · ${doma}/f\nb · ${doma}/f/wt-x\nc · ${doma}/f-jiny\nd ~/f/src\ne fírma\nf ${doma}/w`), `c · ${doma}/f-jiny\nf ${doma}/w`);
    assert.equal(proPsani({ ...SET, jenPocitac: [], chyby: true }, doma).chyby, true);
  } finally { fs.rmSync(doma, { recursive: true }); }
});
test('nástroje při psaní: skrytá session se nedá přečíst ani v přehledu čekajících a počet sedí', async () => {
  const seznam = '11111111 · Tajná · díl 2 · idle · /h/f\n22222222 · Web · idle · /h/w', skryj = t => t.split('\n').filter(r => !r.includes('/h/f')).join('\n'), cteno = [];
  const d = new Dispecerka({ session: true, questy: true, retezy: true, skryj, odkud: 'z Discordu', slysel: () => lide }, 'm', () => {}, { ceka: async () => 'Čeká na člověka 2:\nTajná · díl 2: pushnout?\nWeb: barva?\nStojí 1:\nTajná · díl 2: stojí', zeptej: async (n, a) => n === 'sessions' ? seznam : (cteno.push(a), 'text'),
    zdroj: { seznamRetezu: () => 'r', kontextRetezu: id => id === 'a' ? '# /h/f\ndetail' : '# Web\ndetail' } }), v = (n, a = {}) => d.nastroje[n][2](a), lide = [];
  assert.match(await v('session_cekaji'), /^Čeká na člověka 1:\nWeb: barva\?\nStojí 0:\n\(Část výpisu je vynechaná/);
  assert.match(d.kVypsani(seznam), /^22222222[^\n]*\n\(Část výpisu je vynechaná/); assert.equal(d.kVypsani('Web'), 'Web'); assert.match(d.kVypsani('/h/f'), /^\(Část/);
  assert.match(await v('session_stav', { session: '11111111' }), /nepíše/); assert.match(await v('session_stav', { session: '' }), /nepíše/); assert.equal(cteno.length, 0); assert.equal(await v('session_stav', { session: '22222222' }), 'text');
  assert.ok(!(await v('retez_kontext', { retez: 'a' })).includes('detail')); assert.match(await v('retez_kontext', { retez: 'b' }), /detail/);
  d.pripravQuest('Čaj'); lide.push('ano'); await v('zapis_quest'); assert.equal(cteno.at(-1).text, 'Čaj (z Discordu)');
});
test('pokyn: při psaní nemluví, zná skryté projekty; hovor zůstal hovorem', () => {
  assert.match(pokyn('p', [], false, [], ['Firma']), /Píšeš si na Discordu[^]*vůbec nic[^]*Firma/); assert.ok(!pokyn('', [], false, [], []).includes('čte nahlas:')); assert.match(pokyn('p'), /Tvůj text se čte nahlas/); assert.ok(!pokyn('p').includes('Píšeš si'));
});
test('služba: zastavení nechá bota dopsat shrnutí a po pádu se přihlašuje čím dál řidčeji', () => {
  const j = require('./sluzba').jednotka('/b', '/n/v1/node'); for (const r of ['KillMode=mixed', 'Restart=on-failure', 'RestartMaxDelaySec=600', 'WorkingDirectory=/b', 'ExecStart=/usr/bin/env node bot.js', 'WantedBy=default.target']) assert.ok(j.split('\n').includes(r), r);
});
