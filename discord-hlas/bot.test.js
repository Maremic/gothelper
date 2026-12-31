// Zkoušky toho, co jde ověřit bez Discordu, modelů a Clauda: dělení na věty, převod zvuku a hlavně kdo kam vidí. Spuštění: npm test
const test = require('node:test'), assert = require('node:assert');
const { PermissionFlagsBits: P } = require('discord.js');
const { vety, zacatek } = require('./mozek'), { na16k, proDiscord } = require('./rec'), { prava } = require('./postav-server');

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
test('soukromá kategorie je zavřená všem, neznámý přístup skončí chybou', () => {
  const g = { id: 'vsichni' }, role = new Map([['Parta', { id: 'parta' }]]);
  assert.ok(prava('soukrome', g, role, 'bot').find(x => x.id === 'vsichni').deny.includes(P.ViewChannel));
  assert.ok(prava('role:Parta', g, role, 'bot').find(x => x.id === 'vsichni').deny.includes(P.ViewChannel));
  assert.throws(() => prava('soukromne', g, role, 'bot')); assert.throws(() => prava('role:Nikdo', g, role, 'bot'));
});
