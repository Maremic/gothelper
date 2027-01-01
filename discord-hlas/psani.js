// PSANÍ S ABYSSOU (quest:340): odpoví na soukromou zprávu a na zmínku (@Abyssa) v kanálu. Mozek i nástroje jsou stejné jako v hovoru, jen se píše místo mluvení.
// Poslouchá jen povolené lidi, ostatním mlčí. Soukromé podklady a nástroje má jen tam, kam nevidí nikdo jiný: v soukromé zprávě a v kanálu zavřeném pro všechny ostatní.
// Co se napíše, leží na cizím serveru. Proto se o projektech z „jenPocitac“ nic nepíše: nedostane o nich podklady, z výpisů vypadnou a hotová odpověď se ještě jednou projde.
// Text cizích zpráv bot nevidí a nepotřebuje na to zvláštní povolení Discordu: soukromé zprávy a zprávy se zmínkou dostává každý bot i bez něj.
const fs = require('node:fs'), os = require('node:os'), path = require('node:path');
const { ChannelType, PermissionFlagsBits: P } = require('discord.js');
const { podklady, minule, domu, holy, naDiscord, kusy } = require('./spolecne');
const { Mozek } = require('./mozek'), { Dispecerka } = require('./dispecerka'), zdroje = require('./zdroje');

// Nastavení hovoru zúžené na to, co smí na Discord, a funkce skryj, která z textu vyhodí řádky o skrytých projektech (podle jména i složky).
function proPsani(set, doma = os.homedir()) {
  const jen = set.jenPocitac || [], skryty = n => jen.some(j => holy(n).includes(holy(j)));
  const prace = Object.entries(set.prace || {}), cesty = [], pameti = [];
  for (const [n, s] of prace) if (skryty(n)) {
    const slozka = domu(s); pameti.push(...zdroje.pamet(slozka, doma));
    for (let c = slozka; c.startsWith(doma + path.sep); c = path.dirname(c)) cesty.push(c, '~' + c.slice(doma.length));
  }
  const vzory = cesty.map(c => new RegExp(c.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '(?![\\w.-])'));
  const skryj = t => t.split('\n').filter(r => !skryty(r) && !vzory.some(v => v.test(r))).join('\n');
  const skutecna = c => { try { return fs.realpathSync(domu(c)); } catch { return domu(c); } };
  const venku = c => !vzory.some(v => v.test(domu(c))) && !pameti.some(p => (skutecna(c) + path.sep).startsWith(p + path.sep));
  return { ...set, jenPocitac: jen, prace: Object.fromEntries(prace.filter(([n]) => !skryty(n))), podklady: set.podklady.filter(venku), cteni: set.cteni.filter(venku),
    chyby: set.chyby && !jen.length,   // hlídač neříká, ze kterého projektu chyba je, takže při skrytém projektu radši nic
    skryj, odkud: 'z Discordu' };
}

// Vidí do kanálu jen povolení lidé a tenhle bot? Rozhodují práva rolí i jednotlivců; co se nepozná, bere se jako cizí.
function jenMy(kanal, povoleni, ja) {
  if (kanal.type === ChannelType.DM) return true;
  const g = kanal.guild, zaklad = kanal.isThread?.() ? kanal.parent : kanal;
  if (!g || !zaklad) return false;
  const role = [...g.roles.cache.values()].filter(r => r.tags?.botId !== ja), lide = [...zaklad.permissionOverwrites.cache.values()].filter(o => !g.roles.cache.has(o.id));
  return role.length > 0 && role.every(r => zaklad.permissionsFor(r)?.has(P.ViewChannel) === false) && lide.every(o => o.id === ja || povoleni.has(o.id) || !o.allow.has(P.ViewChannel));
}

// Odkaz bez „https://“ Discord nenačítá. Jinak by si jeho server sám otevřel adresu, do které mohla podvržená stránka z hledání schovat kus poznámek.
function bezAdres(t) { for (let pred; pred !== t;) { pred = t; t = t.replace(/https?:\/\//gi, ''); } return t; }
const SOUKROME = 'O tom sem na Discord nepíšu, zůstává to jen v počítači.';
const odpovedNaDiscord = (text, jen) => bezAdres(naDiscord(text, jen, 6000)) || (text.trim() ? SOUKROME : 'Na tohle teď nemám co říct.');

const zprava = (m, ja) => {
  const text = m.content.replaceAll(`<@${ja}>`, '').replaceAll(`<@!${ja}>`, '').trim(), prilohy = [...(m.attachments?.values() || [])].map(a => a.name);
  return `${m.member?.displayName || m.author.displayName}: ${text || '(bez textu)'}${prilohy.length ? `\n[Příloha, kterou nevidíš: ${prilohy.join(', ')}]` : ''}`;
};

// Jeden kanál = jeden rozhovor s vlastním Claudem. Po chvíli ticha se zavře; kdo napíše později, naváže, protože Abyssa dostane poslední zprávy z kanálu.
class Vlakno {
  constructor(kanal, set, soukrome, log, { mozek = (...a) => new Mozek(...a), dispecerka = (...a) => new Dispecerka(...a) } = {}) {
    Object.assign(this, { kanal, soukrome, log, novyMozek: mozek, novaDispecerka: dispecerka }); this.set = proPsani(set); this.ceka = []; this.slysela = [];
  }
  async otevri(historie) {
    const s = this.set; let text = '', mcp;
    if (this.soukrome) {
      text = s.skryj(podklady(s.podklady, this.log) + minule());
      this.dispecerka = this.novaDispecerka({ ...s, slysel: () => this.slysela }, s.model, (dotaz, nalez) => this.nalez(dotaz, nalez));
      mcp = await this.dispecerka.otevri();
    }
    if (this.konec) return void this.dispecerka?.zavri();
    this.mozek = this.soukrome ? this.novyMozek(s.model, text, s.cteni, s.net, mcp, s.jenPocitac) : this.novyMozek(s.model, '', [], false, undefined, s.jenPocitac);
    if (historie) this.ceka.unshift({ text: `[DŘÍVĚJŠÍ ZPRÁVY v tomhle kanálu, jen pro souvislost]\n${historie}\n[KONEC DŘÍVĚJŠÍCH ZPRÁV]` });
  }
  pridej(text, majitel) { this.ceka.push({ text, majitel }); return this.odpovez(); }
  nalez(dotaz, text) { if (this.konec) return; this.log('psaní: na pozadí doběhlo'); return this.pridej(`[VÝSLEDEK HLEDÁNÍ na „${dotaz}“]\n${text}`); }
  async odpovez() {
    if (this.pracuje || !this.mozek || this.konec) return;
    this.pracuje = true; clearTimeout(this.ticho);
    while (this.ceka.length && !this.konec) {
      const davka = this.ceka.splice(0); const t = Date.now();
      // „Ano“ platí jen od majitele serveru a počítá se, až když ho Claude dostane: odpověď napsaná ještě před otázkou tak nic nespustí.
      for (const d of davka) if (d.majitel) this.slysela.push(d.majitel);
      const pise = () => this.kanal.sendTyping?.().catch(() => {}); pise(); const tecky = setInterval(pise, 8000); let ven;
      try { ven = odpovedNaDiscord(await this.mozek.zeptej(davka.map(d => d.text).join('\n')).then(cely => this.mozek.zaver || cely), this.set.jenPocitac); }
      catch (e) { this.log('psaní, Claude:', e.message); ven = 'Teď mi to nejde, zkus to prosím za chvíli znovu.'; }
      clearInterval(tecky);
      if (this.konec) break;
      try { for (const k of kusy(ven)) await this.kanal.send({ content: k, allowedMentions: { parse: [] } }); this.log(`psaní: odpověď za ${Date.now() - t} ms, ${ven.length} znaků`); }
      catch (e) { this.log('psaní, odeslání:', e.message); }
      if (this.mozek.mrtvy) break;
    }
    this.pracuje = false; if (!this.konec) this.odpocet();
  }
  // Běžící hledání nebo čtecí session se neutne: počká se ještě jedno kolo.
  odpocet() { clearTimeout(this.ticho); this.ticho = setTimeout(() => this.dispecerka?.bezi ? this.odpocet() : this.zavri(), this.set.psaniMinut * 60000); this.ticho.unref?.(); }
  zavri() { if (this.konec) return; this.konec = true; clearTimeout(this.ticho); this.mozek?.zavri(); this.dispecerka?.zavri(); this.log('psaní: konec rozhovoru'); }
}

class Psani {
  constructor(klient, set, log = () => {}, nahrady) { Object.assign(this, { klient, set, log, nahrady }); this.vlakna = new Map(); }
  async prijmi(m) {
    const ja = this.klient.user.id, guild = this.klient.guilds.cache.get(this.set.server), dm = m.channel.type === ChannelType.DM;
    if (!guild || m.author.bot || m.webhookId || m.system) return;
    if (!dm && (m.guildId !== guild.id || !m.mentions.users.has(ja))) return;
    const povoleni = new Set(this.set.povoleni.length ? this.set.povoleni : [guild.ownerId]);
    if (!povoleni.has(m.author.id)) return this.log('psaní: nepovolený člověk, neodpovídám');
    const soukrome = jenMy(m.channel, povoleni, ja); let v = this.vlakna.get(m.channel.id);
    // Změnila-li se práva kanálu, začne s čistou hlavou: co ví ze soukromého, nesmí do kanálu, kam už vidí i ostatní.
    if (v && (v.konec || v.mozek?.mrtvy || v.soukrome !== soukrome)) { v.zavri(); v = null; }
    const text = zprava(m, ja), majitel = m.author.id === guild.ownerId ? m.content : undefined;
    if (v) return v.pridej(text, majitel);
    this.log('psaní:', dm ? 'soukromá zpráva' : 'zmínka', soukrome ? '(s podklady)' : '(bez podkladů)');
    v = new Vlakno(m.channel, this.set, soukrome, this.log, this.nahrady); this.vlakna.set(m.channel.id, v); v.ceka.push({ text, majitel });
    try { await v.otevri(await this.historie(m, povoleni, ja)); } catch (e) { this.log('psaní:', e.message); v.zavri(); return void m.channel.send('Teď mi to nejde, zkus to prosím za chvíli znovu.').catch(() => {}); }
    return v.odpovez();
  }
  // Posledních pár zpráv, aby šlo navázat i po zavření nebo restartu. Jen od povolených lidí a od ní samotné; když se nenačtou, jde to i bez nich.
  async historie(m, povoleni, ja) {
    try {
      const z = [...(await m.channel.messages.fetch({ limit: 10, before: m.id })).values()].reverse().filter(x => x.content && (x.author.id === ja || povoleni.has(x.author.id)));
      return z.map(x => x.author.id === ja ? `Abyssa: ${x.content}` : zprava(x, ja)).join('\n').slice(-6000);
    } catch { return ''; }
  }
  zavri() { for (const v of this.vlakna.values()) v.zavri(); }
}
module.exports = { Psani, Vlakno, proPsani, jenMy, bezAdres, odpovedNaDiscord };
