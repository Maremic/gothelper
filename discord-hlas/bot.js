// ABYSSA NA DISCORDU. Tady je hlas (quest:304), psaní je v psani.js, trvalé spouštění v sluzba.js.
// Když povolený člověk vejde do místnosti, Abyssa přijde za ním, poslouchá, přemýšlí a odpovídá hlasem.
// Když odejdou všichni povolení, napíše shrnutí do kanálu a odejde. Slyší jen povolené lidi, zvuk ostatních vůbec neodebírá. Nahrávky se neukládají.
// Cesta: Discord → konec věty (Silero) → text (Parakeet) → Claude (mozek.js) → hlas F5 → Discord. Spuštění: node bot.js
// Pod systemd nutně KillMode=mixed: jinak zastavení ukončí i Clauda a hovor zůstane bez shrnutí.
require('./hodiny');   // první, jinak hlas přeskakuje
const fs = require('node:fs'), path = require('node:path');
const { Readable } = require('node:stream');
const { Client, GatewayIntentBits, ChannelType, Partials } = require('discord.js');
const V = require('@discordjs/voice');
const OpusScript = require('opusscript');
const { SLOZKA, nastaveni, token, podklady, minule, naDiscord, kusy } = require('./spolecne');
const { nacti, usi, na16k, proDiscord } = require('./rec');
const { Mozek } = require('./mozek');
const { Dispecerka } = require('./dispecerka');
const { Psani } = require('./psani');

const cas = () => new Date().toLocaleTimeString('cs-CZ');
const log = (...x) => console.log(cas(), ...x);
// Je v místnosti někdo, kdo není na seznamu povolených (jiní boti se nepočítají)? Abyssu by slyšel, takže nesmí znát soukromé podklady.
const jeCizi = (kanal, povoleni) => kanal.members.some(m => !m.user.bot && !povoleni.has(m.id));

// Na Discord jde jen krátká verze shrnutí: je to cizí server a hovory se týkají i práce pro jiné firmy. Celé shrnutí a přepis zůstávají v počítači.
const pokynDiscord = jen => `[SHRNUTÍ NA DISCORD]\nTři až pět krátkých řádků, do 600 znaků: hlavní témata, rozhodnutí a co dál. Bez čísel a názvů PR, větví a úkolů, bez jmen lidí, chyb z produkce a čísel firem.${
  jen.length ? ` O těchto projektech nepiš vůbec nic, ani že se o nich mluvilo: ${jen.join(', ')}.` : ''} Nezbude-li nic, napiš jen „Nic pro Discord.“`;

class Rozhovor {
  constructor(kanal, set, rec, povoleni) {
    Object.assign(this, { kanal, set, rec, povoleni });
    this.lide = new Map(); this.ceka = []; this.zapis = []; this.slysela = []; this.dobehlo = []; this.kolo = 0; this.hraje = Promise.resolve(); this.zacatek = new Date();
    this.sPodklady = set.podklady.length > 0 && !jeCizi(kanal, povoleni);
    const text = this.sPodklady ? podklady(set.podklady, log) + minule() : ''; log('podklady:', text.length, 'znaků');
    this.text = text;
    this.prehravac = V.createAudioPlayer({ behaviors: { noSubscriber: V.NoSubscriberBehavior.Play } });
    this.prehravac.on('error', e => log('přehrávání:', e.message));
    this.spojeni = V.joinVoiceChannel({ channelId: kanal.id, guildId: kanal.guild.id, adapterCreator: kanal.guild.voiceAdapterCreator, selfDeaf: false });
    this.spojeni.on('error', e => log('spojení:', e.message));
    this.spojeni.subscribe(this.prehravac);
    this.spojeni.receiver.speaking.on('start', id => this.poslouchej(id));
    // Discord v tichu nic neposílá, takže by se konec věty nikdy nepoznal: ticho doplňujeme sami.
    this.hodiny = setInterval(() => { for (const c of this.lide.values()) if (Date.now() - c.naposled > 100 && c.doplneno < 1.5) { c.doplneno += 0.064; this.zvuk(c, new Float32Array(1024)); } }, 64);
  }
  // Přišel někdo cizí: začne s čistou hlavou bez podkladů. Zpátky je dostane až v dalším hovoru.
  zapomen() {
    if (!this.sPodklady) return; this.sPodklady = false; log('přišel někdo cizí, zapomínám podklady'); this.dispecerka?.zavri();
    this.kolo++; this.mluvim = false; this.prehravac.stop(true);
    const stary = this.mozek; stary.prerus(); this.mozek = new Mozek(this.set.model); stary.zavri();
  }
  // Mozek vzniká až tady, protože nástroje hovoru potřebují chvilku na rozběh.
  async pripoj() {
    let mcp;
    if (this.sPodklady) {
      this.dispecerka = new Dispecerka({ ...this.set, slysel: () => this.slysela, odejdi: () => { this.loucim = true; } }, this.set.model, (dotaz, nalez) => this.nalez(dotaz, nalez));
      mcp = await this.dispecerka.otevri();
    }
    this.mozek = this.sPodklady ? new Mozek(this.set.model, this.text, this.set.cteni, this.set.net, mcp) : new Mozek(this.set.model);
    await V.entersState(this.spojeni, V.VoiceConnectionStatus.Ready, 20000); log('jsem v místnosti', this.kanal.name);
  }
  // Dlouhý text do kanálu na zápisky.
  async posli(text) {
    const kam = this.kanal.guild.channels.cache.find(c => c.type === ChannelType.GuildText && c.name === this.set.zapisky);
    if (text && kam) for (const cast of kusy(text)) await kam.send({ content: cast, allowedMentions: { parse: [] } }).catch(e => log('zápisky:', e.message));
  }
  // Práce na pozadí doběhla: výsledek počká na pauzu, aby Abyssa nikomu neskočila do řeči.
  nalez(dotaz, text) {
    if (!this.sPodklady) return;
    if (this.konci) {
      log('doběhlo po hovoru:', dotaz.slice(0, 100)); this.dobehlo.push(`### Doběhlo po hovoru: ${dotaz}\n\n${text}`);
      if (this.soubor) this.ulozZapis();   // jinak ho zapíše skonci(), až bude shrnutí
      return void this.posli('**Doběhlo po hovoru.** Závěr je v počítači u zápisu hovoru.');
    }
    if (this.pracuje || this.ceka.length || [...this.lide.values()].some(c => c.mluvi > 0)) return void setTimeout(() => this.nalez(dotaz, text), 1000);
    log('na pozadí doběhlo:', dotaz.slice(0, 100)); this.zapis.push(`Na pozadí „${dotaz}“: ${text}`);
    this.ceka.push(`[VÝSLEDEK HLEDÁNÍ na „${dotaz}“]\n${text}`); this.odpovez(Date.now());
  }
  poslouchej(id) {
    if (this.lide.has(id) || !this.povoleni.has(id)) return;
    const jmeno = this.kanal.guild.members.cache.get(id)?.displayName || 'Někdo';
    const c = { id, jmeno, vad: usi(this.set.ticho), opus: new OpusScript(48000, 2), naposled: Date.now(), doplneno: 0, mluvi: 0 };
    this.lide.set(id, c); log('slyším:', jmeno);
    const proud = this.spojeni.receiver.subscribe(id, { end: { behavior: V.EndBehaviorType.Manual } });
    proud.on('data', p => {
      c.naposled = Date.now(); c.doplneno = 0;
      try { this.zvuk(c, na16k(Buffer.from(c.opus.decode(p)))); } catch (e) { if (!c.vadny) log('nečitelný zvuk:', e.message); c.vadny = true; }
    });
    const pryc = () => { if (this.lide.get(id) === c) { this.lide.delete(id); c.opus.delete(); } };
    proud.on('error', e => { log('příjem:', e.message); pryc(); }); proud.on('close', pryc);
  }
  zvuk(c, samples) {
    c.vad.acceptWaveform(samples);
    c.mluvi = c.vad.isDetected() ? c.mluvi + samples.length / 16000 : 0;
    if (c.mluvi > this.set.skok && this.mluvim) this.zmlkni(c.jmeno);
    while (!c.vad.isEmpty()) { const s = c.vad.front(false).samples; c.vad.pop(); this.veta(c, s); }
  }
  async veta(c, samples) {
    const t = Date.now();
    try {
      const text = await this.rec.prepis(samples);
      if (!text) return;
      log(`${c.jmeno}: ${text}  (přepis ${Date.now() - t} ms)`);
      if (c.id === this.kanal.guild.ownerId) this.slysela.push(text);   // „ano“ platí jen od majitele serveru, ne od každého povoleného
      this.zapis.push(`${c.jmeno}: ${text}`); this.ceka.push(`${c.jmeno}: ${text}`); this.odpovez(t);
    } catch (e) { log('přepis:', e.message); }
  }
  // Co lidé řekli, zatímco přemýšlela, dostane najednou v dalším kole.
  async odpovez(odKdy) {
    if (this.pracuje || !this.ceka.length || this.konci) return;
    this.pracuje = true; const kolo = ++this.kolo; const text = this.ceka.splice(0).join('\n');
    this.mluvim = true; let prvni = true, myslela = 0; const receno = []; this.hraje = Promise.resolve();
    try {
      await this.mozek.zeptej((this.skoceno ? '[Skočili ti do řeči, předchozí odpověď nedozněla.]\n' : '') + (this.skoceno = false, text), veta => {
        if (kolo !== this.kolo) return;
        if (!myslela) myslela = Date.now() - odKdy;
        const zvuk = this.rec.rekni(veta, this.set.hlas, this.set.kroky); zvuk.catch(() => {});
        this.hraje = this.hraje.then(async () => {
          const a = await zvuk; if (kolo !== this.kolo) return;
          if (prvni) { log(`první slovo za ${Date.now() - odKdy} ms od konce věty (+ ${this.set.ticho} s ticha; z toho přepis a Claude ${myslela} ms)`); prvni = false; }
          receno.push(veta); await this.prehraj(a);
        }).catch(e => log('hlas:', e.message));
      });
      await this.hraje;
    } catch (e) { log('Claude:', e.message); }
    if (receno.length) { log('Abyssa:', receno.join(' ')); this.zapis.push('Abyssa: ' + receno.join(' ')); }
    if (kolo === this.kolo) this.mluvim = false;
    this.pracuje = false; if (this.loucim && !this.konci) return this.odesla?.();
    this.odpovez(Date.now());
  }
  async prehraj(a) {
    this.prehravac.play(V.createAudioResource(Readable.from([proDiscord(a.samples, a.sampleRate)], { objectMode: false }), { inputType: V.StreamType.Raw }));
    await V.entersState(this.prehravac, V.AudioPlayerStatus.Playing, 3000);
    await V.entersState(this.prehravac, V.AudioPlayerStatus.Idle, 60000);
  }
  zmlkni(kdo) { log(kdo, 'mi skočil do řeči'); this.kolo++; this.mluvim = false; this.skoceno = true; this.prehravac.stop(true); this.mozek.prerus(); }
  // Zápis hovoru v počítači. Závěr, který doběhl až po hovoru, patří nad přepis: z té části Abyssa příště čte, na čem se skončilo.
  ulozZapis() {
    fs.writeFileSync(this.soubor, `${[this.souhrn, ...this.dobehlo].filter(Boolean).join('\n\n')}\n\n## Přepis\n\n${this.zapis.join('\n\n')}\n`, { mode: 0o600 });
  }
  async skonci() {
    if (this.konci) return; this.konci = true; clearInterval(this.hodiny); this.kolo++;
    this.prehravac.stop(true); this.mozek?.prerus(); this.spojeni.destroy(); this.dispecerka?.zaves();
    for (let i = 0; i < 40 && this.pracuje; i++) await new Promise(r => setTimeout(r, 250));
    if (this.zapis.length > 1) {
      try { this.souhrn = await this.mozek.zeptej('[SHRNUTÍ]'); } catch (e) { log('shrnutí:', e.message); }
      const dir = path.join(SLOZKA, 'zapisky'); fs.mkdirSync(dir, { recursive: true, mode: 0o700 });
      this.soubor = path.join(dir, this.zacatek.toISOString().slice(0, 16).replace(/[T:]/g, '-') + '.md');
      this.ulozZapis(); log('zápis:', this.soubor);
      // Nepovede-li se krátká verze, na Discord nejde nic: celé shrnutí tam nepatří ani omylem.
      if (this.souhrn) try { const jen = this.set.jenPocitac || []; await this.posli(naDiscord(await this.mozek.zeptej(pokynDiscord(jen)), jen)); } catch (e) { log('shrnutí na Discord:', e.message); }
    }
    this.mozek?.zavri(); this.dispecerka?.zavri(true); log('konec rozhovoru');
  }
}

async function main() {
  const set = nastaveni(); log('načítám řeč…'); const rec = await nacti();
  // Soukromá zpráva přijde jen s Partials.Channel: kanál s člověkem bot předem nezná.
  const klient = new Client({ intents: [GatewayIntentBits.Guilds, GatewayIntentBits.GuildVoiceStates, ...(set.psani ? [GatewayIntentBits.GuildMessages, GatewayIntentBits.DirectMessages] : [])], partials: [Partials.Channel] });
  const psani = set.psani && new Psani(klient, set, log);
  if (psani) klient.on('messageCreate', m => psani.prijmi(m).catch(e => log('psaní:', e.message)));
  let rozhovor = null, odchod = null, meni = false, spi = false; // spi = rozloučila se; vrátí se, až člověk z místnosti odejde a zase přijde
  const zkontroluj = async guild => {
    const kanal = guild.channels.cache.find(c => c.type === ChannelType.GuildVoice && c.name === set.mistnost);
    if (!kanal) return log('místnost neexistuje:', set.mistnost);
    const povoleni = new Set(set.povoleni.length ? set.povoleni : [guild.ownerId]);
    const nekdo = kanal.members.some(m => povoleni.has(m.id));
    if (nekdo) { clearTimeout(odchod); odchod = null; } else spi = false;
    if (rozhovor && jeCizi(kanal, povoleni)) rozhovor.zapomen();
    if (nekdo && !rozhovor && !meni && !spi) {
      meni = true; const r = new Rozhovor(kanal, set, rec, povoleni);
      r.odesla = () => { log('rozloučila jsem se'); spi = true; rozhovor = null; r.skonci(); };
      try { await r.pripoj(); rozhovor = r; if (jeCizi(kanal, povoleni)) r.zapomen(); } catch (e) { log('nepřipojila jsem se:', e.message); await r.skonci(); }
      meni = false;
    }
    // Krátký výpadek není odchod: počká 20 s.
    if (!nekdo && rozhovor && !odchod) odchod = setTimeout(async () => { odchod = null; const r = rozhovor; rozhovor = null; await r.skonci(); }, 20000);
  };
  klient.on('voiceStateUpdate', (a, b) => { if (b.guild.id === set.server) zkontroluj(b.guild).catch(e => log(e.message)); });
  klient.on('error', e => log('Discord:', e.message));
  klient.once('clientReady', async () => { log('připravena jako', klient.user.tag); zkontroluj(await klient.guilds.fetch(set.server)).catch(e => log(e.message)); });
  for (const s of ['SIGINT', 'SIGTERM']) process.on(s, async () => { psani && psani.zavri(); await rozhovor?.skonci(); await klient.destroy(); process.exit(0); });
  await klient.login(token());
}
if (require.main === module) main().catch(e => { console.error(e.message); process.exit(1); });
module.exports = { Rozhovor, jeCizi, naDiscord, pokynDiscord };
