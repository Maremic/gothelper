// Postaví server podle rozvrzeni.json: role, kategorie, kanály a kdo kam vidí. Jde pouštět opakovaně: co už existuje pod stejným
// názvem, jen srovná. Nikdy nic nemaže, kanály navíc jen vypíše. Spuštění: node postav-server.js
// Ikonu serveru a podobu bota nastaví jen „node postav-server.js obrazky“ (Discord dovolí jen pár změn za hodinu).
const { Client, GatewayIntentBits, ChannelType, PermissionFlagsBits: P } = require('discord.js');
const path = require('node:path');
const { nastaveni, token } = require('./spolecne');
const plan = require('./rozvrzeni.json');

// Práva kategorie: cteni = všichni čtou, píše majitel a bot; vsichni; role:X = jen ta role; soukrome = jen majitel a bot.
// Majitel serveru vidí vždy všechno, práva se na něj nevztahují.
function prava(pristup, guild, role, ja) {
  const bot = { id: ja, allow: [P.ViewChannel, P.SendMessages, P.Connect, P.Speak] };
  if (pristup === 'vsichni') return [];
  if (pristup === 'cteni') return [{ id: guild.id, allow: [P.ViewChannel], deny: [P.SendMessages] }, bot];
  const zavreno = { id: guild.id, deny: [P.ViewChannel, P.Connect] };
  if (pristup === 'soukrome') return [zavreno, bot];
  if (pristup.startsWith('role:')) {
    const r = role.get(pristup.slice(5));
    if (!r) throw new Error('neznámá role: ' + pristup);
    return [zavreno, { id: r.id, allow: [P.ViewChannel, P.Connect] }, bot];
  }
  throw new Error('neznámý přístup: ' + pristup);   // překlep nesmí skončit otevřeným kanálem
}

async function postav(guild) {
  await guild.channels.fetch(); await guild.roles.fetch();
  const role = new Map(), znam = new Set();
  for (const r of plan.role) {
    const uz = guild.roles.cache.find(x => x.name === r.nazev);
    role.set(r.nazev, uz || await guild.roles.create({ name: r.nazev, colors: { primaryColor: r.barva }, hoist: !!r.zvlast, permissions: [] }));
  }
  for (const k of plan.kategorie) {
    const overwrites = prava(k.pristup, guild, role, guild.client.user.id);
    let kat = guild.channels.cache.find(c => c.type === ChannelType.GuildCategory && c.name === k.nazev);
    if (kat) await kat.permissionOverwrites.set(overwrites);
    else kat = await guild.channels.create({ name: k.nazev, type: ChannelType.GuildCategory, permissionOverwrites: overwrites });
    znam.add(kat.id);
    for (const c of k.kanaly) {
      const type = c.hlas ? ChannelType.GuildVoice : ChannelType.GuildText;
      let kanal = guild.channels.cache.find(x => x.type === type && x.name === c.nazev && x.parentId === kat.id);
      if (!kanal) kanal = await guild.channels.create({ name: c.nazev, type, parent: kat.id, topic: c.hlas ? undefined : c.popis, userLimit: c.limit });
      else { await kanal.lockPermissions(); if (!c.hlas && kanal.topic !== c.popis) await kanal.setTopic(c.popis); }
      znam.add(kanal.id);
      console.log(`${k.nazev} / ${c.nazev}: v pořádku`);
    }
  }
  for (const c of guild.channels.cache.values()) if (!znam.has(c.id)) console.log('navíc (nemažu):', c.name);
}
async function obrazky(guild) {
  const f = n => path.join(__dirname, 'obrazky', n);
  await guild.client.user.setAvatar(f('bot.png')); console.log('bot: podoba nastavená');
  await guild.setIcon(f('server.png')); console.log('server: ikona nastavená');
}
module.exports = { prava };

if (require.main === module) {
  const klient = new Client({ intents: [GatewayIntentBits.Guilds] });
  klient.once('clientReady', async () => {
    let kod = 0;
    try { await (process.argv[2] === 'obrazky' ? obrazky : postav)(await klient.guilds.fetch(nastaveni().server)); } catch (e) { console.error('Nepovedlo se:', e.message); kod = 1; }
    await klient.destroy(); process.exit(kod);
  });
  klient.login(token());
}
