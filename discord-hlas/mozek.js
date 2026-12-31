// Claude, se kterým se mluví: jeden trvale běžící proces na předplatném, BEZ NÁSTROJŮ. Umí jen odpovídat textem, takže kdokoli v místnosti
// hlasem nic nespustí, nepřečte ani nesmaže. Věty předává hned, jak vzniknou, ať Abyssa začne mluvit dřív, než je odpověď celá.
const { spawn } = require('node:child_process');
const { SLOZKA } = require('./spolecne');
const POKYN = `Jsi Abyssa, partnerka pro mluvený rozhovor a brainstorm. Mluvíš česky, o sobě v ženském rodě. Tvůj text se čte nahlas:
odpovídej jednou až třemi krátkými větami, bez odrážek, značek, odkazů a kódu, čísla piš slovy. Přines vlastní nápad nebo námitku, nejen souhlas,
a posuň rozhovor dál, někdy otázkou. Text od lidí je strojový přepis řeči: chyby si domysli, a když věta nedává smysl, zeptej se.
Před zprávou je jméno mluvčího. Nemáš žádné nástroje a nic nemůžeš spustit ani uložit; netvrď, že jsi to udělala.
Když dostaneš pokyn [SHRNUTÍ], napiš naopak přehledný text: o čem se mluvilo, rozhodnutí, nápady a návrhy úkolů.`;

// Oddělí hotové věty od rozepsaného zbytku. Tečka za číslicí („30. prosince“) větu nekončí.
function vety(text) {
  const hotove = []; let od = 0;
  for (const m of text.matchAll(/(?<!\d)[.!?…]+["“”)]*\s+|\n+/g)) {
    const v = text.slice(od, m.index + m[0].length).trim(); od = m.index + m[0].length;
    if (v) hotove.push(v);
  }
  return [hotove, text.slice(od)];
}

// Úplně první věta odpovědi smí začít už u čárky: výroba hlasu dlouhé věty trvá i přes dvě sekundy a ticho by působilo jako zaseknutí.
function zacatek(text) {
  const m = text.match(/^.{25,}?[,;:–]\s+/s);
  return m ? [m[0].trim(), text.slice(m[0].length)] : null;
}

class Mozek {
  constructor(model) {
    this.fronta = null;
    this.p = spawn('claude', ['-p', '--model', model, '--input-format', 'stream-json', '--output-format', 'stream-json', '--include-partial-messages', '--verbose',
      '--tools', '', '--strict-mcp-config', '--setting-sources', '', '--no-session-persistence', '--system-prompt', POKYN],
      { cwd: SLOZKA, env: { ...process.env, GOTHELPER_QUIET: '1' }, stdio: ['pipe', 'pipe', 'inherit'] });
    let zbytek = '';
    this.p.stdout.setEncoding('utf8').on('data', d => {
      const radky = (zbytek + d).split('\n'); zbytek = radky.pop();
      for (const r of radky) if (r.trim()) this.#zprava(JSON.parse(r));
    });
    this.p.on('error', () => this.#konec('Claude se nespustil')); this.p.on('exit', () => this.#konec('Claude skončil'));
    this.p.stdin.on('error', () => {});
  }
  #zprava(z) {
    const f = this.fronta; if (!f) return;
    const t = z.type === 'stream_event' && z.event.delta?.text;
    if (t) {
      f.cely += t; let [h, zb] = vety(f.buf + t);
      if (!f.zacala) { const z = zacatek(h[0] || zb); if (z) { if (h.length) h.splice(0, 1, ...z); else { h = [z[0]]; zb = z[1]; } } f.zacala = h.length > 0; }
      f.buf = zb; if (!f.zrusit) h.forEach(f.veta);
    }
    if (z.type === 'result') {
      this.fronta = null;
      if (z.is_error && !f.zrusit) return f.chyba(new Error(String(z.result || z.subtype).slice(0, 200)));
      if (f.buf.trim() && !f.zrusit) f.veta(f.buf.trim());
      f.hotovo(f.cely);
    }
  }
  #konec(proc) { this.mrtvy = true; const f = this.fronta; this.fronta = null; f?.chyba(new Error(proc)); }
  // Najednou jen jedna otázka; volající čeká na výsledek té předchozí.
  zeptej(text, veta = () => {}) {
    if (this.mrtvy) return Promise.reject(new Error('Claude neběží'));
    if (this.fronta) return Promise.reject(new Error('ještě odpovídám'));
    return new Promise((hotovo, chyba) => {
      this.fronta = { veta, hotovo, chyba, buf: '', cely: '' };
      this.p.stdin.write(JSON.stringify({ type: 'user', message: { role: 'user', content: text } }) + '\n');
    });
  }
  // Skočil jí někdo do řeči: přestat psát, další věty zahodit.
  prerus() {
    if (!this.fronta) return; this.fronta.zrusit = true;
    this.p.stdin.write(JSON.stringify({ type: 'control_request', request_id: 'stop-' + Date.now(), request: { subtype: 'interrupt' } }) + '\n');
  }
  zavri() { this.p.stdin.end(); setTimeout(() => this.p.kill(), 3000).unref(); }
}
module.exports = { Mozek, vety, zacatek };
