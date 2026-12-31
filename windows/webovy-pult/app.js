// Webový pult Abyssy (windows/WebPult.cs, akce WebPultAkce.cs). Stav chodí přes Server-Sent Events z /udalosti; prohlížeč
// se po výpadku připojí sám. Text z dat se vkládá jen přes textContent (nikdy jako HTML), ať obsah session nemůže do
// stránky vložit skript. Akce (jen v režimu „ovladat“) jdou jako POST /akce s hlavičkou X-Abyssa-Pult – server jiné odmítne.
// Stránka se při každé změně stavu kreslí znovu: rozepsaný text a rozbalené session si proto drží sama (rozepsano, otevreno).
// Karty čekajících a řádky session se ale kreslí „podle klíče“ (seznam()): co se nezměnilo, zůstane na stránce beze změny –
// jinak by terminál na mobilu při každé zprávě skočil a přerušilo by se posouvání prstem.
// Během psaní se nepřekresluje (klávesnice mobilu by přišla o rozepsané slovo) – nový stav se ukáže, až pole opustíš.
"use strict";
// Jazyk stránky. Český text je zároveň klíč, stejně jako v aplikaci (windows/Lang.cs). Slovník pošle server na adrese /slova.txt podle
// jazyka zvoleného v Abysse (slova-en.txt vedle téhle stránky); v češtině je prázdný. Co ve slovníku není, zůstane česky.
//   T(text, …) = text téhle stránky, {0} {1} jsou proměnné.
//   P(text)    = hotová věta ze serveru (štítek, hláška), i s dosazeným jménem: hledá se podle vzoru s {0}. Texty session
//                a uživatele přes ni nechodí, ty se nepřekládají.
const slova = new Map(); let vzory = [];
async function nactiSlova() {
  let text = "";
  try { const r = await fetch("/slova.txt", { credentials: "same-origin" }); if (r.ok) text = await r.text(); } catch (_) { /* zůstane čeština */ }
  for (const radek of text.replace(/^\uFEFF/, "").split(/\r?\n/)) {
    const i = radek.indexOf("\t");
    if (i > 0 && radek[0] !== "#") slova.set(radek.slice(0, i), radek.slice(i + 1));
  }
  // Nejdřív vzory s nejdelším pevným textem, ať obecnější („stojí {0}“) nepřebije přesnější.
  vzory = [...slova].filter(([cs]) => /\{\d\}/.test(cs)).sort((a, b) => b[0].replace(/\{\d\}/g, "").length - a[0].replace(/\{\d\}/g, "").length)
    .map(([cs, preklad]) => ({ preklad, poradi: [...cs.matchAll(/\{(\d)\}/g)].map(m => +m[1]),
      re: new RegExp("^" + cs.replace(/[.*+?^$()|[\]\\]/g, "\\$&")
        .replace(/„\{\d\}“/g, "„(.*)“").replace(/\{\d\}/g, "((?:(?! · ).)*)") + "$", "s") }));   // přes „ · “ jen název v uvozovkách
}
const dosad = (text, hodnoty) => text.replace(/\{(\d)\}/g, (cele, i) => i in hodnoty ? hodnoty[i] : cele);
const T = (cs, ...hodnoty) => dosad(slova.get(cs) || cs, hodnoty);
function P(cs) {
  if (!cs || !slova.size) return cs || "";
  if (slova.has(cs)) return slova.get(cs);
  for (const v of vzory) {
    const m = v.re.exec(cs); if (!m) continue;
    const hodnoty = []; v.poradi.forEach((cislo, i) => { hodnoty[cislo] = m[i + 1]; });
    return dosad(v.preklad, hodnoty);
  }
  const casti = cs.split(" · ");   // složený štítek „pracuje · čte · krok před 3 min“ po částech
  return casti.length > 1 ? casti.map(P).join(" · ") : cs;
}
const jenText = hlaskaSCasem => hlaskaSCasem.replace(/^([\d:]+ · )?(.*)$/s, (cele, cas, text) => (cas || "") + P(text));
// Název session je uživatelův text; přeloží se jen značka „ · díl 2“, kterou na Macu přidává pult_stav.py (Windows ji posílá přeloženou).
const jmeno = n => mistni ? (n || "").replace(/ · ((?:předáno → )?díl \d+)$/, (cele, dil) => " · " + P(dil)) : n;
function prelozStranku() {   // pevné texty z index.html
  if (!slova.size) return;
  document.documentElement.lang = T("cs"); document.title = T(document.title);
  const texty = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  while (texty.nextNode()) { const u = texty.currentNode, cs = u.data.trim(); if (cs) u.data = u.data.replace(cs, () => T(cs)); }
}

const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; };
const $ = id => document.getElementById(id);
const rozepsano = {};          // id pole → text, ať ho nové vykreslení nesmaže
const otevreno = new Set();    // klíče rozbalených session
let psat = new Set();          // session, do jejichž terminálu jde psát (stav: typing)
let potvrzuji = null;          // { id, do } – první klepnutí na Povolit, druhé do 5 s potvrdí
let posledni = null, ovladat = false, odlozeno = false;
// Pult přímo na tomhle počítači (Mac, connector/pult.py) nemá postavu, terminál, změny, nastavení, fotky ani Nový úkol. Na Windows se otevírá jen
// přes adresu Tailscale, takže místní adresa = Mac.
const mistni = ["127.0.0.1", "localhost"].includes(location.hostname);
const pise = () => document.activeElement && document.activeElement.tagName === "TEXTAREA";
document.addEventListener("focusout", () => setTimeout(() => { if (odlozeno && !pise()) { odlozeno = false; kresli(); } }, 400));

async function akce(data) {
  let j;
  try {
    const r = await fetch("/akce", { method: "POST", credentials: "same-origin",
      headers: { "Content-Type": "application/json", "X-Abyssa-Pult": "1" }, body: JSON.stringify(data) });
    j = await r.json().catch(() => ({ ok: false, zprava: T("Chyba {0}", r.status) }));
  } catch (_) { j = { ok: false, zprava: mistni ? T("Pult neodpovídá. Běží ještě connect.py pult?") : T("PC neodpovídá – zkus to znovu.") }; }
  hlaska(P(j.zprava), j.ok);
  return j.ok;
}
let hlaskaCas;
function hlaska(text, ok) {
  const h = $("hlaska"); h.textContent = text || ""; h.className = ok ? "ok" : "chyba"; h.hidden = !text;
  clearTimeout(hlaskaCas); hlaskaCas = setTimeout(() => { h.hidden = true; }, ok ? 6000 : 15000);
}

// Terminál session (GET /terminal, výtah z přepisu rozhovoru jako terminál v pultu na ploše). Obnovuje se každé 3 s,
// jen u terminálů, které jsou zrovna vidět, a překreslí se jen jeho rámeček (ne celá stránka – nevadí psaní).
const termData = {}, termCas = {}, termZavreny = new Set();
const znak = { you: "› ", claude: "", tool: "⚙ ", result: "⎿ ", error: "✗ ", info: "" };
// misto = kde terminál je („ceka“ / „vse“): stejná session může mít terminál v kartě i v řádku a každý má svou pozici.
function terminal(key, misto) {
  const box = el("div", "terminal");
  const zavreny = termZavreny.has(key);
  box.append(tlacitko((zavreny ? "▸ " : "▾ ") + T("Terminál"), "male term-hlava", () => {
    if (zavreny) termZavreny.delete(key); else termZavreny.add(key);
    kresli();
  }));
  if (!zavreny) {
    // Tělo terminálu, které už na stránce je, se jen přenese (i s tím, kam bylo odrolované); nové se postaví a sjede dolů.
    const misto2 = misto + "|" + key;
    let t = document.querySelector('[data-term-misto="' + CSS.escape(misto2) + '"]');
    if (t) t._pozice = naKonci(t) ? -1 : t.scrollTop;
    else { t = el("div", "term-telo"); t.dataset.term = key; t.dataset.termMisto = misto2; naplnTerm(t); t._pozice = -1; }
    box.append(t);
    // Psát přímo do terminálu: session ve vestavěném terminálu velínu (tmux) i v okně Windows Terminalu (typing ze stavu).
    if (ovladat && (psat.has(key) || (termData[key] && termData[key].mode === "tmux"))) {
      const k = el("div", "tlacitka klavesy");
      [["Esc", "Escape"], ["↑", "Up"], ["↓", "Down"], ["Tab", "Tab"], ["⌫", "BSpace"], ["⏎", "Enter"]].forEach(([n, v]) =>
        k.append(tlacitko(n, "male", () => akce({ co: "terminal", klic: key, klavesa: v }).then(() => setTimeout(() => obnovTerminaly(true), 400)))));
      box.append(k, pole("term|" + key, T("Psát do terminálu (Enter se pošle sám)…"), "⏎",
        text => akce({ co: "terminal", klic: key, text }).then(ok => { setTimeout(() => obnovTerminaly(true), 600); return ok; })));
    }
  }
  return box;
}

// Karty Nového úkolu (PultRoute.cs): stejné volby jako v pultu na PC. Zadání a odpovědi na otázky jdou upravit.
const volbyUkolu = [["new", "Nová session"], ["agent", "Vypustit agenta"], ["note", "Jen zapsat"], ["drop", "Zahodit"]];
function kartaUkolu(r) {
  const k = el("article", "karta ukol");
  const hlava = el("div", "hlava");
  hlava.append(el("strong", null, r.title), el("span", "stitek", r.origin ? T("návrh od „{0}“", r.origin) : T("nový úkol")));
  if (r.priority) hlava.append(el("span", "stitek" + (r.priority === "high" ? " vysoka" : ""), T("priorita {0}", T(priority[r.priority] || r.priority))));
  k.append(hlava);
  if (r.why) k.append(el("p", "kontext tlumene", r.why));
  const policko = (id, vychozi, napoveda) => {
    const t = el("textarea"); t.rows = 3; t.dataset.id = id; t.placeholder = napoveda || "";
    t.value = id in rozepsano ? rozepsano[id] : vychozi; t.oninput = () => { rozepsano[id] = t.value; }; return t;
  };
  const odpovedi = (r.questions || []).map((q, i) => { k.append(el("p", "otazka", "✦ " + q)); const t = policko("rq|" + r.id + "|" + i, r.answers[i] || "", T("nepovinné")); t.rows = 1; k.append(t); return t; });
  const zadani = policko("rz|" + r.id, r.prompt, T("Zadání"));
  k.append(zadani);
  // Složka, účet a „jako koordinátor“ jako na kartě v pultu na PC (PultRoute.cs BuildRouteOptions).
  const slozka = vyber("rs|" + r.id, (r.folders || []).map(f => [f, f]), r.folder, true);
  const ucet = vyber("ra|" + r.id, (r.accounts || []).map(a => [a.id, a.label, a.enabled]), r.account);
  const koord = zaskrtnout("rk|" + r.id, T("jako koordinátor"), r.coordinator,
    T("Nová session úkol rozdělí na části, rozpis ti ukáže ke schválení a pak pustí pomocníky na pozadí (každého ve vlastní git worktree)."));
  const volby = el("div", "volby-ukolu");
  volby.append(popsat(T("Složka"), slozka), popsat(T("Účet"), ucet), koord);
  k.append(volby);
  if (r.trouble) k.append(el("p", "chyba", T("⚠ {0} – vyber jiný účet, nebo počkej na obnovu.", r.trouble)));
  const posli = (volba, cil, naUctu) => akce({ co: "rozhodit", klic: r.id, volba, cil, zadani: zadani.value, odpovedi: odpovedi.map(t => t.value),
    slozka: slozka.value, ucet: naUctu || ucet.value, koordinator: koord.querySelector("input").checked })
    .then(ok => { if (ok) Object.keys(rozepsano).filter(x => /^r[zqsak]\|/.test(x) && x.split("|")[1] === r.id).forEach(x => delete rozepsano[x]); });
  // Účet úkolu je na limitu: otevřít rovnou na účtu s rezervou (stejné tlačítko jako na kartě na PC).
  if (r.offer) { const box = el("div", "tlacitka"); box.append(tlacitko(r.offer.label, "silne", () => posli("new", undefined, r.offer.id))); k.append(box); }
  if (r.countdown) {
    const box = el("div", "tlacitka");
    box.append(el("span", "tlumene", T("Za chvilku se samo potvrdí: {0}", T((volbyUkolu.find(v => v[0] === r.recommend) || [, r.recommend])[1] || "?"))),
      tlacitko(T("Zastavit"), "", () => posli("zastavit")));
    k.append(box);
  }
  const box = el("div", "tlacitka");
  volbyUkolu.forEach(([v, n]) => { if (v === "agent" && !r.agent) return; box.append(tlacitko(T(n), v === r.recommend ? "silne" : "", () => posli(v))); });
  k.append(box);
  // Předat běžící session: výběr ze všech session.
  const predat = el("select"); predat.append(el("option", null, T("Předat session…")));
  (posledni.sessions || []).forEach(x => { const o = el("option", null, x.name); o.value = x.key; predat.append(o); });
  predat.onchange = () => { if (predat.value && predat.selectedIndex > 0) posli("session", predat.value); };
  k.append(predat);
  return k;
}
const priority = { high: "vysoká", normal: "běžná", low: "nízká" };
// Výběr (select) a zaškrtávátko, které si volbu drží přes překreslení stránky (rozepsano[id]). jina = jde napsat vlastní složku.
function vyber(id, volby, vychozi, jina) {
  const v = el("select"); v.dataset.id = id;
  const hodnota = id in rozepsano ? rozepsano[id] : (vychozi || "");
  const vse = volby.slice();
  if (jina && hodnota && !vse.some(x => x[0] === hodnota)) vse.unshift([hodnota, hodnota]);
  vse.forEach(([h, n, ok]) => { const o = el("option", null, n); o.value = h; if (ok === false) o.disabled = true; v.append(o); });
  if (jina) { const o = el("option", null, T("Jiná složka…")); o.value = "\u0000jina"; v.append(o); }
  v.value = hodnota;
  if (v.selectedIndex < 0) v.selectedIndex = 0;
  v.onchange = () => {
    if (v.value === "\u0000jina") {
      const cesta = (prompt(T("Cesta ke složce v Linuxu (WSL), např. /home/user/projekt:"), "") || "").trim();
      if (cesta) rozepsano[id] = cesta;
      kresli(); return;
    }
    rozepsano[id] = v.value;
  };
  return v;
}
function zaskrtnout(id, text, vychozi, napoveda, zmena) {
  const l = el("label", "zaskrtnout"); const c = el("input"); c.type = "checkbox";
  c.checked = id in rozepsano ? rozepsano[id] === "1" : !!vychozi;
  c.onchange = () => { rozepsano[id] = c.checked ? "1" : "0"; if (zmena) zmena(c.checked); };
  l.append(c, document.createTextNode(" " + text)); if (napoveda) l.title = napoveda;
  return l;
}
function popsat(text, prvek) { const l = el("label", "popsane"); l.append(el("span", "tlumene", text + ": "), prvek); return l; }

// Pomocníci na pozadí (PultWorkers.cs): koordinátor a jeho workeři – stav, závěr, Terminál, Změny, Zastavit.
const pomocnikOtevren = new Set();
let zastavuji = null;          // { key, do } – první klepnutí na Zastavit, druhé do 5 s potvrdí
function pomocnici(skupiny) {
  const box = $("pomocnici-box");
  box.hidden = !skupiny || !skupiny.length;
  if (box.hidden) return;
  const vsichni = skupiny.flatMap(g => g.workers);
  $("pomocnici-pocet").textContent = "(" + vsichni.length + ")";
  if (vsichni.some(w => w.tone === "otazka" || w.tone === "riziko")) box.open = true;
  $("pomocnici-hlava").textContent = skupiny.map(g => g.summary).join(" · ");
  // Kreslí se podle klíče jako karty a session (seznam), ať otevřený terminál pomocníka při obnově neskáče.
  const polozky = [];
  skupiny.forEach(g => {
    polozky.push({ typ: "g", coordinator: g.coordinator, label: g.label, progress: g.progress });
    g.workers.forEach(w => polozky.push(Object.assign({ typ: "w", otevren: pomocnikOtevren.has(w.key),
      ceka: !!(zastavuji && zastavuji.key === w.key && zastavuji.do > Date.now()) }, w)));
  });
  seznam($("pomocnici"), polozky, it => it.typ === "g" ? "g|" + it.coordinator : it.key, pomocnik);
}
// Stav pomocníka (WebPultAkce.cs) → stejná barva jako u session (app.css „barva-…“); zelená je jen hotovo.
const barvaPomocnika = { otazka: "stav-otazka", riziko: "riziko-nebezpeci", hotovo: "stav-hotovo", pracuje: "stav-pracuje" };
function pomocnik(w) {
  if (w.typ === "g") return el("p", "pomocnici-koord", T("pro koordinátora „{0}“", P(w.coordinator)) + " · " + P(w.label) + (w.progress ? " · " + w.progress : ""));
  const k = el("article", "karta pomocnik barva-" + (barvaPomocnika[w.tone] || "pult-tlumene"));
  const hlava = el("div", "hlava");
  hlava.append(el("strong", null, w.name + (w.model ? " · " + w.model : "")), el("span", "stitek", P(w.label)));
  k.append(hlava);
  k.append(el("div", "kde tlumene", T("spuštěn {0}", w.started)));
  if (w.result) k.append(el("p", "kontext tlumene", w.result));
  if (!w.running) return k;
  const t = el("div", "tlacitka"), zm = el("div", "zmeny");
  t.append(tlacitko((w.otevren ? "▾ " : "▸ ") + T("Terminál"), "male", () => {
    if (pomocnikOtevren.has(w.key)) pomocnikOtevren.delete(w.key); else pomocnikOtevren.add(w.key);
    kresli(); obnovTerminaly(true);
  }));
  t.append(tlacitko(T("Změny"), "male", () => zmeny(w.key, zm)));
  if (ovladat) {
    t.append(tlacitko(w.ceka ? T("Opravdu zastavit?") : T("Zastavit"), w.ceka ? "male silne varovani" : "male", async () => {
      if (!w.ceka) { zastavuji = { key: w.key, do: Date.now() + 5000 }; kresli(); setTimeout(() => { if (zastavuji && zastavuji.do <= Date.now()) { zastavuji = null; kresli(); } }, 5100); return; }
      zastavuji = null;
      await akce({ co: "worker-zastavit", klic: w.key, potvrzeno: true });
    }));
  }
  k.append(t, zm);
  if (w.otevren) k.append(terminal(w.key, "pomocnik"));
  return k;
}

// Volby pod polem Nový úkol jako v pultu na PC: jako koordinátor (+ složka), účet, průvodce zadáním.
function volbyNovehoUkolu(n) {
  const box = el("div", "volby-ukolu");
  const koordinator = rozepsano["nk"] === "1";
  box.append(zaskrtnout("nk", T("jako koordinátor"), false,
    T("Zadání se nerozděluje na karty: rovnou se otevře nová session jako koordinátor, rozpis ti ukáže ke schválení a pak pustí pomocníky na pozadí."), () => kresli()));
  if (koordinator) box.append(popsat(T("Složka"), vyber("ns", [["", T("podle zadání (vybere Abyssa)")]].concat((n.folders || []).map(f => [f, f])), "", true)));
  box.append(popsat(T("Účet"), vyber("na", (n.accounts || []).map(a => [a.id, a.label, a.enabled]), "")));
  const pr = zaskrtnout("np-" + (n.guide ? 1 : 0), T("Průvodce zadáním"), n.guide,
    T("Claude se při rozdělení doptá na to, co v zadání chybí (0–3 otázky na kartě)."), on => akce({ co: "pruvodce", zapnout: on }));
  box.append(pr);
  return box;
}

const zdroj = { tmux: "živě · terminál ve velínu", okno: "živě · text z okna terminálu", prepis: "přepis rozhovoru (okno session teď nejde přečíst)" };
function naplnTerm(t) {
  const d = termData[t.dataset.term];
  if (!d) { t.replaceChildren(el("div", "tlumene", T("Načítám…"))); return; }
  const radky = [];
  if (d.mode) radky.push(el("div", "term-zdroj", T(zdroj[d.mode] || d.mode)));
  if (d.screen != null) radky.push(obrazovka(d.screen));
  else (d.lines || []).forEach(l => radky.push(el("div", "t-" + l.kind, (znak[l.kind] || "") + l.text)));
  if (d.info) radky.push(el("div", "tlumene", P(d.info)));
  t.replaceChildren(...radky);
}
// Obrazovka terminálu s barvami: ANSI kódy (SGR, ESC[…m) z tmuxu → <span> s barvou; text jen přes textContent.
const ANSI16 = ["#1e1e1e","#e06c75","#98c379","#e5c07b","#61afef","#c678dd","#56b6c2","#dcdfe4",
                "#5c6370","#ff7b86","#b5e890","#ffd68a","#7dc4ff","#de97ff","#7fdbe6","#ffffff"];
function barva256(n) {
  if (n < 16) return ANSI16[n];
  if (n >= 232) { const v = 8 + (n - 232) * 10; return "rgb(" + v + "," + v + "," + v + ")"; }
  n -= 16; const k = [0, 95, 135, 175, 215, 255];
  return "rgb(" + k[Math.floor(n / 36)] + "," + k[Math.floor(n / 6) % 6] + "," + k[n % 6] + ")";
}
function obrazovka(text) {
  const pre = el("pre", "obrazovka");
  let st = {};
  const kus = s => {
    if (!s) return;
    const sp = el("span", null, s);
    if (st.fg) sp.style.color = st.fg;
    if (st.bg) sp.style.backgroundColor = st.bg;
    if (st.b) sp.style.fontWeight = "bold";
    if (st.d) sp.style.opacity = ".65";
    if (st.i) sp.style.fontStyle = "italic";
    if (st.u) sp.style.textDecoration = "underline";
    if (st.r) { const f = sp.style.color; sp.style.color = sp.style.backgroundColor || "#0e0c14"; sp.style.backgroundColor = f || "ivory"; }
    pre.append(sp);
  };
  const re = /\x1b\[([0-9;:]*)([A-Za-z])|\x1b[()][A-Za-z0-9]|\x1b\][^\x07\x1b]*(?:\x07|\x1b\\)/g;
  let od = 0, m;
  while ((m = re.exec(text))) {
    kus(text.slice(od, m.index)); od = re.lastIndex;
    if (m[2] !== "m") continue;
    const p = (m[1] || "0").split(/[;:]/).map(x => parseInt(x || "0", 10));
    for (let i = 0; i < p.length; i++) {
      const c = p[i];
      if (c === 0) st = {};
      else if (c === 1) st.b = true; else if (c === 2) st.d = true; else if (c === 3) st.i = true; else if (c === 4) st.u = true; else if (c === 7) st.r = true;
      else if (c === 22) { st.b = st.d = false; } else if (c === 23) st.i = false; else if (c === 24) st.u = false; else if (c === 27) st.r = false;
      else if (c >= 30 && c <= 37) st.fg = ANSI16[c - 30]; else if (c >= 90 && c <= 97) st.fg = ANSI16[c - 82];
      else if (c >= 40 && c <= 47) st.bg = ANSI16[c - 40]; else if (c >= 100 && c <= 107) st.bg = ANSI16[c - 92];
      else if (c === 39) st.fg = null; else if (c === 49) st.bg = null;
      else if ((c === 38 || c === 48) && p[i + 1] === 5) { st[c === 38 ? "fg" : "bg"] = barva256(p[i + 2] || 0); i += 2; }
      else if ((c === 38 || c === 48) && p[i + 1] === 2) { st[c === 38 ? "fg" : "bg"] = "rgb(" + (p[i + 2] || 0) + "," + (p[i + 3] || 0) + "," + (p[i + 4] || 0) + ")"; i += 4; }
    }
  }
  kus(text.slice(od));
  return pre;
}
function dolu(t) { t.scrollTop = t.scrollHeight; }
const naKonci = t => t.scrollHeight - t.scrollTop - t.clientHeight < 30;
async function obnovTerminaly(hned) {
  if (document.hidden) return;
  const vidim = [...document.querySelectorAll("[data-term]")].filter(t => t.offsetParent !== null);
  for (const key of new Set(vidim.map(t => t.dataset.term))) {
    if (!hned && termCas[key] && Date.now() - termCas[key] < 1500) continue;
    termCas[key] = Date.now();
    let text;
    try { const r = await fetch("/terminal?klic=" + encodeURIComponent(key), { credentials: "same-origin" }); if (!r.ok) continue; text = await r.text(); }
    catch (_) { continue; }
    if (termData[key] && termData[key]._json === text) continue;
    const bylMod = termData[key] && termData[key].mode;
    try { termData[key] = JSON.parse(text); termData[key]._json = text; } catch (_) { continue; }
    if (bylMod !== termData[key].mode) { vykresli(posledni); continue; }   // jiný zdroj = jiné ovládání pod terminálem
    document.querySelectorAll('[data-term="' + CSS.escape(key) + '"]').forEach(t => {
      const dole = naKonci(t) || !t.childElementCount || t.firstChild.textContent === T("Načítám…");
      naplnTerm(t); if (dole) dolu(t);
    });
  }
}
setInterval(obnovTerminaly, 2000);

// Živá postava z plochy PC v hlavičce: číslo verze se ptá každé 2 s, obrázek stáhne jen při změně. Je vidět = Abyssa běží a je spojeno.
let postavaVerze = "";
async function obnovPostavu() {
  if (document.hidden || mistni) return;
  try {
    const r = await fetch("/postava-verze", { credentials: "same-origin" });
    const v = r.ok ? (await r.text()).trim() : "0";
    const img = $("postava");
    if (v === "0") { img.hidden = true; postavaVerze = v; return; }
    if (v !== postavaVerze) { postavaVerze = v; img.src = "/postava.png?v=" + encodeURIComponent(v); img.hidden = false; }
  } catch (_) { $("postava").classList.add("odpojeno"); return; }
  $("postava").classList.remove("odpojeno");
}
setInterval(obnovPostavu, 2000);
document.addEventListener("visibilitychange", obnovPostavu);
document.addEventListener("visibilitychange", () => obnovTerminaly(true));

function tlacitko(text, cls, fn) { const b = el("button", cls, text); b.type = "button"; b.onclick = fn; return b; }

// Pole s tlačítkem (odpověď na kartu, zpráva session, nový quest). Po úspěchu se vyprázdní.
// Fotka z mobilu (jako fotoaparát u pole v pultu na PC): zmenší se v telefonu na JPEG (nejvýš 1600 px), pošle na PC
// (POST /obrazek) a do pole se vloží cesta – Claude si obrázek otevře. createImageBitmap, ne <img>: stránka nesmí blob: (CSP).
async function posliFotku(soubor) {
  const bmp = await createImageBitmap(soubor);
  const k = Math.min(1, 1600 / Math.max(bmp.width, bmp.height));
  const c = document.createElement("canvas"); c.width = Math.round(bmp.width * k); c.height = Math.round(bmp.height * k);
  c.getContext("2d").drawImage(bmp, 0, 0, c.width, c.height);
  const blob = await new Promise(r => c.toBlob(r, "image/jpeg", 0.85));
  const data = await new Promise(r => { const fr = new FileReader(); fr.onload = () => r(String(fr.result).split(",")[1]); fr.readAsDataURL(blob); });
  try {
    const r = await fetch("/obrazek", { method: "POST", credentials: "same-origin",
      headers: { "Content-Type": "application/json", "X-Abyssa-Pult": "1" }, body: JSON.stringify({ data }) });
    return await r.json();
  } catch (_) { return { ok: false, zprava: T("PC neodpovídá – zkus to znovu.") }; }
}
function tlacitkoFotky(id, t) {
  const vstup = el("input"); vstup.type = "file"; vstup.accept = "image/*"; vstup.hidden = true;
  const b = tlacitko("📷", "male", () => vstup.click()); b.title = T("Přiložit fotku (Claude dostane cestu k obrázku)");
  vstup.onchange = async () => {
    const f = vstup.files && vstup.files[0]; if (!f) return;
    b.disabled = true; hlaska(T("Posílám fotku…"), true);
    let j; try { j = await posliFotku(f); } catch (_) { j = { ok: false, zprava: T("Fotku se nepodařilo zpracovat.") }; }
    b.disabled = false; vstup.value = "";
    hlaska(P(j.zprava), j.ok);
    if (j.ok && j.cesta) { const pred = (rozepsano[id] || t.value || "").trimEnd(); rozepsano[id] = (pred ? pred + " " : "") + j.cesta + " "; t.value = rozepsano[id]; kresli(); }
  };
  return [b, vstup];
}

function pole(id, napoveda, popisek, odeslat, foto) {
  const f = el("form", "pole");
  const t = el("textarea"); t.rows = 1; t.placeholder = napoveda; t.dataset.id = id; t.value = rozepsano[id] || "";
  t.oninput = () => { rozepsano[id] = t.value; };
  const b = el("button", "silne", popisek); b.type = "submit";
  f.onsubmit = async e => {
    e.preventDefault();
    const text = t.value.trim(); if (!text) return;
    b.disabled = true;
    if (await odeslat(text)) { delete rozepsano[id]; t.value = ""; }
    b.disabled = false;
  };
  f.append(t, ...(foto && ovladat && !mistni ? tlacitkoFotky(id, t) : []), b);
  return f;
}

function tlacitkaKarty(w) {
  const box = el("div", "tlacitka");
  if (w.ask) {
    if (w.shot) {
      // Fotí se PC: okno, ve kterém jsi naposledy pracoval, nebo celá obrazovka (monitor s myší). Výřez jen na PC.
      box.append(tlacitko(T("Vyfotit okno"), "silne", () => akce({ co: "snimek", klic: w.ask, kde: "okno" })));
      box.append(tlacitko(T("Celá obrazovka"), "silne", () => akce({ co: "snimek", klic: w.ask, kde: "obrazovka" })));
      box.append(tlacitko(T("Nefotit"), "", () => akce({ co: "odpoved", klic: w.ask, druh: "declined" })));
      box.append(el("span", "tlumene", T("Výřez jde jen na PC.")));
      return [box];
    }
    for (const o of w.options) {
      const id = w.ask + "|" + o;
      // Dvě klepnutí: Povolit (jednou) a Odeslat navržený mail (celý je vidět nad tlačítky).
      const odeslatMail = !!w.mail && o === "Odeslat";
      const povolit = (w.kind === "perm" && o === "Povolit") || odeslatMail;
      const ceka = povolit && potvrzuji && potvrzuji.id === id && potvrzuji.do > Date.now();
      box.append(tlacitko(ceka ? T(odeslatMail ? "Opravdu odeslat mail?" : "Opravdu povolit (jednou)?") : T(o), ceka ? "silne varovani" : "silne", async () => {
        if (povolit && !ceka) {   // první klepnutí jen ukáže potvrzení – příkaz je vidět nad tlačítky
          potvrzuji = { id, do: Date.now() + 5000 };
          vykresli(posledni);
          setTimeout(() => { if (potvrzuji && potvrzuji.id === id && potvrzuji.do <= Date.now()) { potvrzuji = null; vykresli(posledni); } }, 5100);
          return;
        }
        potvrzuji = null;
        await akce({ co: "odpoved", klic: w.ask, druh: "option", text: o, potvrzeno: povolit });
      }));
    }
    return [box, pole("odp|" + w.ask, T(w.kind === "perm" ? "Nepovolit a napsat, co jinak…" : "Napsat jinak…"), T("Odpovědět"),
      text => akce({ co: "odpoved", klic: w.ask, druh: "text", text }), true)];
  }
  // Karta session v „Čeká na tebe“: stejné ovládání jako rozbalený řádek ve „Všech session“ – i akce svitku (Ukončit,
  // Navázat, Předat…). Dřív tu byly jen Odložit / Na později (uživatel 20. 12. 2026: „na určitých session nemám Ukončit“).
  if (w.session) {
    const radek = (posledni.sessions || []).find(x => x.key === w.session);
    return ovladaniSession(Object.assign({}, radek || {}, { key: w.session, state: radek ? radek.state : w.state }));
  }
  return [];
}

function ovladaniSession(x) {
  const out = [];
  if (x.state === "working") {
    const box = el("div", "tlacitka");
    box.append(tlacitko(T("Přerušit"), "", () => { if (confirm(T("Přerušit session? Claude přestane a počká na tebe."))) akce({ co: "prerusit", klic: x.key }); }));
    out.push(box);
  }
  // Akce svitku (Ukončit, Nový úkol, Navázat, Předat…) – u řádku session i u karty v „Čeká na tebe“ (tlacitkaKarty).
  if (x.actions && x.actions.length) {
    const box = el("div", "tlacitka");
    x.actions.forEach(a => {
      const b = tlacitko(a.label, "", () => {
        if (a.confirm && !confirm(a.label + "?\n\n" + a.tip)) return;
        akce({ co: "svitek", klic: x.key, akce: a.id, potvrzeno: !!a.confirm });
      });
      b.title = a.tip;
      box.append(b);
    });
    out.push(box);
  }
  if (x.state === "idle" || x.state === "working")
    out.push(pole("msg|" + x.key, T(x.state === "working" ? "Zpráva (vezme ji po dokončení kola)…" : "Napsat session…"), T("Poslat"),
      text => akce({ co: "zprava", klic: x.key, text }), true));
  return out;
}

// Štítky jako v řádku pultu na PC: pečeť projektu a účet Clauda (barvy z nastavení Abyssy).
function stitky(b) {
  const out = [];
  if (b && b.project) { const p = el("span", "pecet", b.project.mark); p.style.background = b.project.color; p.title = T("Projekt: {0}", b.project.name); out.push(p); }
  if (b && b.account) { const a = el("span", "ucet", b.account.name); a.style.background = b.account.color; a.title = b.account.tip; out.push(a); }
  return out;
}

// „Změny a testy“ (GET /zmeny, connect.py changes jako okno Změny na PC): co session změnila v repu, jen ke čtení.
async function zmeny(key, box) {
  box.replaceChildren(el("p", "tlumene", T("Načítám změny…")));
  let j;
  try { j = await (await fetch("/zmeny?klic=" + encodeURIComponent(key), { credentials: "same-origin" })).json(); }
  catch (_) { box.replaceChildren(el("p", "chyba", T("Změny se nepodařilo načíst."))); return; }
  const out = [];
  if (j.tests) out.push(el("p", "testy " + j.testsState, j.tests));   // poslední běh testů session (PultChanges.cs, TestsText)
  (j.notes || []).forEach(n => out.push(el("p", "tlumene", P(n))));
  (j.repos || []).forEach(r => {
    out.push(el("p", null, r.top + (r.branch ? " · " + r.branch : "") + (r.more ? " · " + T("+{0} dalších souborů", r.more) : "")));
    r.files.forEach(f => {
      const d = el("details", "zmena");
      d.append(el("summary", null, f.path + " · " + P(f.kind) + " +" + f.added + " −" + f.removed + (f.earlier ? " · " + T("dřív") : "")));
      const pre = el("pre", "diff");
      f.diff.forEach(l => pre.append(el("span", l.startsWith("+") ? "plus" : l.startsWith("-") ? "minus" : l.startsWith("@@") ? "hunk" : null, l + "\n")));
      if (f.cut) pre.append(el("span", "tlumene", T("… a {0} řádků dál (celé na PC)", f.cut) + "\n"));
      d.append(pre); out.push(d);
    });
  });
  if (!out.length) out.push(el("p", "tlumene", T("Žádné změny.")));
  box.replaceChildren(...out);
}

function karta(w) {
  const k = el("article", "karta " + (w.kind || "") + " barva-" + w.tone);
  const hlava = el("div", "hlava");
  hlava.append(...stitky(w.badges), el("strong", null, jmeno(w.name) || "?"), el("span", "stitek", P(w.label)));
  k.append(hlava);
  if (w.where) k.append(el("div", "kde tlumene", P(w.where)));
  if (w.question) k.append(el("p", "otazka", w.question));
  if (w.context) k.append(el("p", "kontext tlumene", w.context));
  if (w.mailDraft) {
    const m = w.mailDraft, c = el("div", "potvrzeni");
    c.append(el("p", "otazka", T("Návrh mailu · {0}", m.source)),
      el("p", "tlumene", T("Komu: {0}", m.to) + (m.cc ? " · " + T("Kopie: {0}", m.cc) : "")), el("p", "otazka", m.subject), el("p", "kontext", m.text));
    k.append(c);
  }
  if (w.session && !w.ask && !mistni) {   // kontrola hotové práce jedním klepnutím, bez hledání ve „Všech session“
    const zm = el("div", "zmeny"), zt = el("div", "tlacitka");
    zt.append(tlacitko(T("Změny a testy"), "male", () => zmeny(w.session, zm)));
    k.append(zt, zm);
  }
  if (w.session && !mistni) k.append(terminal(w.session, "ceka"));
  if (ovladat) {
    k.append(...tlacitkaKarty(w));
    // Odložit / Na později jako v pultu na PC (schová řádek, dokud se v session něco nezmění).
    const box = el("div", "tlacitka");
    box.append(tlacitko(T("Odložit"), "male", () => akce({ co: "odlozit", klic: w.key })));
    if (w.later) box.append(tlacitko(T("Na později"), "male", () => akce({ co: "pozdeji", klic: w.key })));
    k.append(box);
  }
  else if (w.options && w.options.length) {
    const ol = el("ol", "volby");
    w.options.forEach(o => ol.append(el("li", null, T(o))));
    k.append(ol);
  }
  return k;
}

// Řádek v „Všech session“: klepnutím se rozbalí zadání, shrnutí poslední odpovědi a ovládání.
function session(x) {
  const li = el("li", "session barva-" + x.tone);
  const d = el("details"); d.open = otevreno.has(x.key);
  d.ontoggle = () => { if (d.open) { otevreno.add(x.key); obnovTerminaly(true); } else otevreno.delete(x.key); };
  const s = el("summary");
  s.append(...stitky(x.badges), el("span", "jmeno", jmeno(x.name)), el("span", "stav", P(x.label) + " · " + x.since));
  if (x.unsaved && x.unsaved.length) { const u = el("span", "nezapsano", "📝"); u.title = T("Nezapsaný kontext po: {0}", x.unsaved.join("; ")); s.append(u); }
  if (x.overlap && x.overlap.length) { const u = el("span", "nezapsano", "🔀"); u.title = T("Stejné soubory mění i {0}", x.overlap.map(P).join("; ")); s.append(u); }
  if (x.where) s.append(el("span", "kde tlumene", P(x.where)));
  d.append(s);
  const telo = el("div", "telo");
  if (x.prompt) telo.append(el("p", "tlumene", T("Zadání: {0}", x.prompt)));
  if (x.briefQuestion || x.briefContext) {
    telo.append(el("p", "tlumene", T("Poslední odpověď") + (x.briefTime ? " · " + x.briefTime : "") + ":"));
    if (x.briefQuestion) telo.append(el("p", "otazka", x.briefQuestion));
    if (x.briefContext) telo.append(el("p", "kontext tlumene", x.briefContext));
  }
  if (x.folder) telo.append(el("p", "tlumene", T("Složka: {0}", x.folder)));
  if (x.context >= 0) telo.append(el("p", "tlumene", T("Kontext session: {0} %", x.context)));
  if (x.stepPrice) telo.append(el("p", "tlumene", T("Cena podle ceníku: {0}", x.stepPrice)));
  if (x.unsaved && x.unsaved.length) telo.append(el("p", "tlumene", "📝 " + T("Nezapsaný kontext po: {0}", x.unsaved.join("; "))));
  if (x.overlap && x.overlap.length) telo.append(el("p", "tlumene", "🔀 " + T("Stejné soubory mění i {0}", x.overlap.map(P).join("; "))));
  const zm = el("div", "zmeny");
  const zt = el("div", "tlacitka");
  if (!mistni) zt.append(tlacitko(T("Změny a testy"), "male", () => zmeny(x.key, zm)));
  if (ovladat && !mistni && x.unsaved && x.unsaved.length && (x.state === "idle" || x.state === "working"))
    zt.append(tlacitko(T("Ať zapíše kontext"), "male", () => akce({ co: "zapsat-kontext", klic: x.key })));
  telo.append(zt, zm);
  if (!mistni) telo.append(terminal(x.key, "vse"));
  if (ovladat) telo.append(...ovladaniSession(x));
  d.append(telo);
  li.append(d);
  return li;
}

// Komunikace (Messages.cs přes WebPultAkce.cs): zpráva, Otevřít (jen https), Skrýt, a v režimu send Navrhnout / Odeslat.
// Odeslat má dvě klepnutí: první ukáže KAM a PŘESNÝ text (pole se zamkne), teprve „Ano, odeslat“ pošle – jako v okně na PC.
const navrhVideny = {};        // id zprávy → poslední návrh ze serveru; nový návrh přepíše rozepsaný text (pokyn)
let odesilam = null;           // id zprávy, u které se ukazuje potvrzení odeslání
function zprava(m, mode) {
  const k = el("article", "karta zprava");
  const hlava = el("div", "hlava");
  hlava.append(el("strong", null, m.source + " · " + m.conversation),
    el("span", "stitek", [m.from, m.when, m.count && m.count !== "1" ? T("{0} zpráv", m.count) : ""].filter(Boolean).join(" · ")));
  k.append(hlava);
  if (m.subject) k.append(el("p", "otazka", m.subject));
  k.append(el("p", "kontext", m.text));
  const id = "zpr|" + m.id;
  if (m.draft && navrhVideny[m.id] !== m.draft) { navrhVideny[m.id] = m.draft; rozepsano[id] = m.draft; }
  const box = el("div", "tlacitka");
  if (m.link) { const a = el("a", "male tlacitko-odkaz", T("Otevřít")); a.href = m.link; a.target = "_blank"; a.rel = "noopener"; box.append(a); }
  if (ovladat) box.append(tlacitko(T("Skrýt"), "male", () => akce({ co: "zpravy-skryt", klic: m.id })));
  k.append(box);
  if (!ovladat || mode !== "send") return k;
  const t = el("textarea"); t.rows = 2; t.placeholder = T("Odpověď – nebo jen o čem, a Navrhnout"); t.dataset.id = id; t.value = rozepsano[id] || "";
  t.oninput = () => { rozepsano[id] = t.value; };
  const potvrdit = odesilam === m.id;
  t.readOnly = potvrdit || m.sending;
  const b2 = el("div", "tlacitka");
  b2.append(tlacitko(T(m.drafting ? "Píšu…" : "Navrhnout"), "male", () => {
    if (!m.drafting) akce({ co: "zpravy-navrh", klic: m.id, text: t.value.trim() });
  }));
  if (!potvrdit) b2.append(tlacitko(T(m.sending ? "Odesílám…" : "Odeslat…"), "silne", () => {
    if (m.sending) return;
    if (!t.value.trim()) { hlaska(T("Prázdnou odpověď neposílám."), false); return; }
    rozepsano[id] = t.value; odesilam = m.id; kresli();
  }));
  k.append(t, b2);
  if (potvrdit) {
    const c = el("div", "potvrzeni");
    c.append(el("p", "otazka", T("{0} tento text?", P(m.target))), el("p", "kontext", (rozepsano[id] || "").trim()));
    const cb = el("div", "tlacitka");
    cb.append(tlacitko(T("Ano, odeslat"), "silne varovani", async () => {
      const text = (rozepsano[id] || "").trim(); odesilam = null;
      if (await akce({ co: "zpravy-odeslat", klic: m.id, text, potvrzeno: true })) { delete rozepsano[id]; }
      kresli();
    }), tlacitko(T("Zpět"), "male", () => { odesilam = null; kresli(); }));
    c.append(cb); k.append(c);
  }
  return k;
}
// Nový mail jako okno Nový mail na PC: schránka, Komu, Kopie, Předmět, text; „Odeslat…“ ukáže celý mail (pole se zamknou),
// teprve „Ano, odeslat“ pošle. Rozepsané se drží v rozepsano (nm|…).
let novyMail = false, mailPotvrdit = false;
function formularMailu(schranky) {
  const k = el("article", "karta zprava");
  k.append(el("strong", null, T("Nový mail")));
  const radek = (id, nazev, vychozi) => { const t = el("textarea"); t.rows = id === "nm|text" ? 6 : 1; t.dataset.id = id; t.placeholder = nazev;
    t.value = id in rozepsano ? rozepsano[id] : (vychozi || ""); t.oninput = () => { rozepsano[id] = t.value; }; t.readOnly = mailPotvrdit; return t; };
  const box = vyber("nm|box", schranky.map(b => [b, b]), schranky[0]); box.disabled = mailPotvrdit;
  const komu = radek("nm|komu", T("Komu (adresy oddělené čárkou)")), kopie = radek("nm|kopie", T("Kopie (nepovinné)")),
        predmet = radek("nm|predmet", T("Předmět")), text = radek("nm|text", T("Text mailu"));
  k.append(popsat(T("Schránka"), box), komu, kopie, predmet, text);
  const hodnoty = () => ({ schranka: box.value, komu: komu.value.trim(), kopie: kopie.value.trim(), predmet: predmet.value.trim(), text: text.value.trim() });
  const b = el("div", "tlacitka");
  if (!mailPotvrdit) {
    b.append(tlacitko(T("Odeslat…"), "silne", () => {
      const v = hodnoty(); if (!v.komu || !v.predmet || !v.text) { hlaska(T("Vyplň Komu, Předmět a text."), false); return; }
      Object.assign(rozepsano, { "nm|box": v.schranka, "nm|komu": v.komu, "nm|kopie": v.kopie, "nm|predmet": v.predmet, "nm|text": v.text });
      mailPotvrdit = true; kresli();
    }));
    k.append(b); return k;
  }
  const v = hodnoty(), c = el("div", "potvrzeni");
  c.append(el("p", "otazka", T("Odeslat tento mail?")), el("p", "tlumene", T("Schránka: {0}", v.schranka) + " · " + T("Komu: {0}", v.komu) + (v.kopie ? " · " + T("Kopie: {0}", v.kopie) : "")),
    el("p", "otazka", v.predmet), el("p", "kontext", v.text));
  b.append(tlacitko(T("Ano, odeslat"), "silne varovani", async () => {
    mailPotvrdit = false;
    if (await akce(Object.assign({ co: "mail-novy", potvrzeno: true }, v))) { Object.keys(rozepsano).filter(x => x.startsWith("nm|")).forEach(x => delete rozepsano[x]); novyMail = false; }
    kresli();
  }), tlacitko(T("Zpět"), "male", () => { mailPotvrdit = false; kresli(); }));
  c.append(b); k.append(c); return k;
}
// ⚙ Nastavení pultu jako zaškrtávátka v pultu na PC (stejné soubory, změna platí i na PC). Po jednom řeší vlastní přepínač.
function nastaveni(n) {
  $("nastaveni").replaceChildren(...(ovladat ? [zaskrtnout("set-haiku-" + (n.haiku ? 1 : 0), T("Lidské shrnutí od Haiku (stojí trochu kreditů)"), n.haiku,
    T("Po každé hotové odpovědi napíše malý model Haiku lidsky, na co se Claude ptá a co navrhuje. Bez něj pult bere začátek a konec odpovědi."),
    on => akce({ co: "nastaveni-haiku", zapnout: on }))] : [el("p", "tlumene", T("Shrnutí od Haiku: {0}", T(n.haiku ? "zapnuté" : "vypnuté")))]));
}
// Komunikace je nahoře (uživatel 20. 12. 2026: „dole dost zapadne“) a rozbalí se sama, když přibude zpráva – jako chyby z produ.
// V režimu send je rozbalená vždy při prvním načtení, ať je vidět i Nový mail…; sbalení rukou platí, dokud nepřijde nová.
let zpravyRozbaleno = null;    // poslední počet zpráv
function komunikace(z) {
  const box = $("zpravy-box");
  box.hidden = !z || z.mode === "off";
  if (box.hidden) return;
  const items = z.items || [];
  if (zpravyRozbaleno !== null && items.length > zpravyRozbaleno) box.open = true;
  if (zpravyRozbaleno === null) box.open = items.length > 0 || (ovladat && z.mode === "send");
  zpravyRozbaleno = items.length;
  $("zpravy-pocet").textContent = "(" + items.length + ")";
  $("zpravy-hlava").textContent = (items.length ? T("{0} nových", items.length) : T("Nic nového")) +
    (z.mode === "read" ? " · " + T("jen čtení") : "") + (z.sources && z.sources.length ? " · " + z.sources.join(", ") : "") + (z.fetching ? " · " + T("stahuji…") : "");
  const kusy = (z.errors || []).map(e => el("p", "chyba", "⚠ " + P(e)));
  if (ovladat) {
    const t = el("div", "tlacitka"); t.append(tlacitko(T("Stáhnout teď"), "male", () => akce({ co: "zpravy-stahnout" })));
    if (z.mode === "send" && (z.mailboxes || []).length) t.append(tlacitko(T(novyMail ? "Zavřít nový mail" : "Nový mail…"), "male", () => { novyMail = !novyMail; mailPotvrdit = false; kresli(); }));
    kusy.push(t);
    if (novyMail && z.mode === "send") kusy.push(formularMailu(z.mailboxes || []));
  }
  $("zpravy").replaceChildren(...kusy, ...items.map(m => zprava(m, z.mode)));
}

// Chyby z produkce (docs/plan-webovy-pult.md §7): stejné řádky jako prod_errors, bez otisku a záznamu.
// Sekce se rozbalí sama, když je něco na svitku (hlídač to právě hlásí); označené za 7 dní jsou pod tím.
function chybaProdu(c, mark) {
  const k = el("article", "karta prod" + (c.na_svitku ? "" : " tlumene-karta"));
  const hlava = el("div", "hlava");
  hlava.append(el("strong", null, c.popisek), el("span", "stitek", P(c.stav_text)));
  k.append(hlava);
  if (c.misto) k.append(el("p", "kontext", c.misto));
  const kdy = c.prvni === c.posledni ? T("jednou {0}", c.posledni.slice(5, 16)) : T("poprvé {0} · naposledy {1}", c.prvni.slice(5, 16), c.posledni.slice(5, 16));
  k.append(el("p", "tlumene", [c.pocet + "×", c.za_okno ? T("{0}× za posledních 10 min", c.za_okno) : "", kdy, P(c.hlaseni)].filter(Boolean).join(" · ")));
  if (mark) {
    const t = el("div", "tlacitka");
    const oznac = (stav, odkaz, potvrzeno) => akce({ co: "prod-oznacit", klic: c.id, stav, odkaz: odkaz || "", potvrzeno: !!potvrzeno });
    if (c.stav !== "hlidat") t.append(tlacitko(T("Hlídat"), "male", () => oznac("hlidat")));
    if (c.stav !== "pozdeji") t.append(tlacitko(T("Na později"), "male", () => oznac("pozdeji")));
    t.append(tlacitko(T("Řeší se…"), "male", () => { const o = prompt(T("Řeší se – odkaz (např. #1468), nepovinně:"), c.stav === "resi" ? c.odkaz : ""); if (o !== null) oznac("resi", o.trim()); }));
    t.append(tlacitko(T("Opraveno…"), "male", () => {
      const r = prompt(T("Revize opravy (commit, 7–40 znaků 0-9 a-f). Chyba zhasne a ozve se, jen když přijde po nasazení opravy:"), "");
      if (r && confirm(T("Označit „{0}“ jako opravené v {1}?", c.popisek, r.trim()))) oznac("opraveno", r.trim(), true);
    }));
    if (c.stav !== "ignorovat") t.append(tlacitko(T("Ignorovat"), "male", () => { if (confirm(T("Ignorovat „{0}“? Hlídač ji pak už nikdy neohlásí.", c.popisek))) oznac("ignorovat", "", true); }));
    k.append(t);
  }
  return k;
}

let prodRozbaleno = null;      // poslední počet chyb na svitku – sekce se sama rozbalí, když přibyde
function produkce(p) {
  const box = $("prod-box");
  box.hidden = !p;
  if (!p) return;
  const rows = p.rows || [], svitek = rows.filter(c => c.na_svitku).length;
  // Popisek v nadpisu (uživatel 20. 12. 2026): „N čeká“ = na svitku hlídače, tedy k vyřízení; „M za týden“ = ohlášené nebo
  // označené chyby za posledních p.dni dní, už vyřízené (zašedlé). Celkový počet známých chyb je v řádku hlídače pod tím.
  const dni = p.dni === 7 ? T("za týden") : T("za {0} dní", p.dni);
  $("prod-pocet").textContent = "(" + T("{0} čeká", svitek) + (rows.length > svitek ? " · " + (rows.length - svitek) + " " + dni : "") + ")";
  $("prod-hlava").textContent = P(p.status) + (p.mark ? "" : " · " + T("jen čtení"));
  if (prodRozbaleno !== null && svitek > prodRozbaleno) box.open = true;
  if (prodRozbaleno === null) box.open = svitek > 0;
  prodRozbaleno = svitek;
  $("prod").replaceChildren(...(rows.length ? rows.map(c => chybaProdu(c, p.mark)) : [el("p", "tlumene", T("Na produ teď nic nepadá."))]));
}

// Quest jako ve svitku na PC: odkaz Otevřít (jen https), ✓ odškrtnout; připomínaný quest má Vyřízeno / Za 10 min
// (karta připomínky na PC), hotový Vrátit mezi otevřené.
function quest(x, hotovy) {
  const li = el("li", x.due ? "pripominka" : null);
  li.append(el("span", "quest-text", (x.due ? "⏰ " + (P(x.dueTitle) || T("Připomínka")) + " · " : "") + (x.id ? "#" + x.id + " · " : "") + x.text));
  if (x.url) { const a = el("a", "male tlacitko-odkaz", T("Otevřít")); a.href = x.url; a.target = "_blank"; a.rel = "noopener"; li.append(a); }
  if (!ovladat) return li;
  if (hotovy) { if (x.id) li.append(tlacitko(T("Vrátit"), "male", () => akce({ co: "quest-vratit", klic: String(x.id) }))); return li; }
  if (x.due) {
    li.append(tlacitko(T("Vyřízeno"), "male", () => akce({ co: "quest-pripominka", klic: x.key, volba: "vyrizeno" })));
    li.append(tlacitko(T("Za 10 min"), "male", () => akce({ co: "quest-pripominka", klic: x.key, volba: "pozdeji" })));
  }
  if (x.id) li.append(tlacitko("✓", "male", () => akce({ co: "quest-hotovo", klic: String(x.id) })));
  return li;
}

// Překreslení seznamu podle klíče: položka se stejnými daty (a stejným stavem ovládání) zůstane tentýž uzel, změněná se
// postaví znovu a nové/zmizelé se přidají/odeberou. Na zbylé uzly se nesahá – nepřesouvají se, takže neztratí pozici.
// (Obecná knihovna typu morphdom/idiomorph by uzly „přelévala“ i s obsluhami kliků, které tu drží odkazy na své prvky.)
function seznam(box, items, klic, tvor) {
  const stare = new Map([...box.children].map(n => [n.dataset.k, n]));
  const videne = new Set();
  const nove = items.map((it, i) => {
    let k = String(klic(it)); if (videne.has(k)) k += "#" + i; videne.add(k);
    const kk = klic(it);
    const podpis = JSON.stringify([it, ovladat, psat.has(kk), termZavreny.has(kk), termData[kk] && termData[kk].mode, potvrzuji && potvrzuji.id]);
    const n = stare.get(k);
    if (n && n._podpis === podpis) return n;
    const m = tvor(it); m.dataset.k = k; m._podpis = podpis; return m;
  });
  const zustava = new Set(nove);
  [...box.children].forEach(n => { if (!zustava.has(n)) n.remove(); });
  nove.forEach((n, i) => { if (box.children[i] !== n) box.insertBefore(n, box.children[i] || null); });
}

// „Po jednom“ jako pult na PC (Pult.cs PultHold + PultQueueLine, uživatel 4. a 7. 12. 2026: „pokaždé jedna otázka, podávané
// postupně ze všech oken, ať nejsem přehlcený“). Vidět je jen jedna čekající věc; zůstane, dokud na ni nezareaguješ nebo
// nezmizí sama (vyřízená). Nové se jen zařadí do řádku fronty – i povolení a otázky (❗), tučně ty, které přibyly mezitím.
// Klepnutí na položku fronty ji ukáže hned a po jejím vyřízení se pult vrátí k původní; rozepsaný text drží rozepsano[].
// Přepínač Po jednom / Vše si pamatuje prohlížeč (každý mobil zvlášť), výchozí je Po jednom jako na PC.
let poJednom = localStorage.getItem("pult-po-jednom") !== "0";
let ukazano = null, skok = null, skokOd = null;
const znamo = new Set();       // co čekalo, když se zobrazená začala držet (zbytek = nové → tučně)
const rozepsanaU = i => ["odp|" + i.ask, "msg|" + i.session, "term|" + i.session].some(k => (rozepsano[k] || "").trim());
function drz(items) {
  const je = k => k && items.some(i => i.key === k);
  if (skok && !je(skok)) { skok = null; if (je(skokOd)) ukazano = skokOd; skokOd = null; }
  let drzim = skok || (items.find(rozepsanaU) || {}).key;
  if (!drzim && je(ukazano)) drzim = ukazano;
  if (!drzim) { znamo.clear(); items.forEach(i => znamo.add(i.key)); ukazano = items.length ? items[0].key : null; return items; }
  ukazano = drzim;
  return [items.find(i => i.key === drzim), ...items.filter(i => i.key !== drzim)];
}
function fronta(items) {
  const f = $("fronta");
  f.hidden = !items.length;
  if (!items.length) { f.replaceChildren(); return; }
  const prepni = tlacitko(T(poJednom ? "Ukázat vše" : "Po jednom"), "male prepni", () => {
    poJednom = !poJednom; localStorage.setItem("pult-po-jednom", poJednom ? "1" : "0"); skok = skokOd = null; kresli();
  });
  if (!poJednom) { f.replaceChildren(prepni, el("span", "tlumene", T("Vše · čeká {0}", items.length))); return; }
  const ostatni = items.slice(1);
  const kusy = [prepni];
  if (ostatni.some(i => i.urgent)) kusy.push(el("span", "chyba", "❗ "));
  kusy.push(el("span", "tlumene", ostatni.length ? T("Po jednom · čeká ještě {0}:", ostatni.length) + " " : T("Po jednom · nic dalšího nečeká")));
  ostatni.slice(0, 5).forEach((i, n) => {
    if (n) kusy.push(el("span", "tlumene", ", "));
    const b = tlacitko((i.urgent ? "❗" : "") + (jmeno(i.name) || T("otázka")) + (i.kind === "perm" ? " (" + T("povolení") + ")" : i.urgent ? " (" + T("otázka") + ")" : "") + " " + (i.since || ""),
      "odkaz barva-" + i.tone + (znamo.has(i.key) ? "" : " nove"), () => {
        if (!skok) skokOd = ukazano;
        skok = ukazano = i.key; kresli();
      });
    kusy.push(b);
  });
  if (ostatni.length > 5) kusy.push(el("span", "tlumene", " " + T("a další")));
  f.replaceChildren(...kusy);
}

// Upozornění prohlížeče (jen Mac, connector/pult.py): na Windows na čekající session upozorní Abyssa sama. Zapíná se tlačítkem, protože
// svolení smí prohlížeč chtít jen po klepnutí. Přijde, když přibude čekající řádek a stránka zrovna není vpředu; musí zůstat otevřená.
// Je v něm jen název session a štítek, ne text otázky: upozornění bývá vidět i na zamčené obrazovce.
const videno = new Set();
let zvonek = null, prvniStav = true;
const zvoni = () => mistni && "Notification" in window && Notification.permission === "granted" && localStorage.getItem("pult-upozorneni") === "1";
function popisZvonek() { zvonek.textContent = T(zvoni() ? "🔔 Upozornění zapnutá" : "🔕 Upozorňovat"); zvonek.setAttribute("aria-pressed", String(zvoni())); }
function pridejZvonek() {
  if (!mistni || !("Notification" in window)) return;
  zvonek = tlacitko("", "male zvonek", async () => {
    const zapnout = !zvoni();
    if (zapnout && await Notification.requestPermission() !== "granted") hlaska(T("Prohlížeč upozornění nepovolil. Změníš to v jeho nastavení pro tuhle stránku."), false);
    else localStorage.setItem("pult-upozorneni", zapnout ? "1" : "0");
    popisZvonek();
  });
  popisZvonek();
  document.querySelector(".hlavicka").append(zvonek);
}
function upozorni(cekaji) {
  for (const w of cekaji) {
    const id = [w.key, w.ask || w.kind, w.since].join("|");
    if (videno.has(id)) continue;
    videno.add(id);
    if (prvniStav || !zvoni() || document.hasFocus() || w.kind === "continue" || w.kind === "continue-new") continue;
    const n = new Notification(jmeno(w.name) || "Claude", { body: P(w.label), tag: w.key });
    n.onclick = () => { window.focus(); n.close(); if (w.done) { $("hotove-box").open = true; return; } if (!skok) skokOd = ukazano; skok = ukazano = w.key; kresli(); };
  }
  prvniStav = false;
}

function vykresli(s) {
  if (!s) return;
  posledni = s;
  if (mistni) upozorni(s.waiting || []);
  if (pise()) { odlozeno = true; return; }
  kresli();
}
function kresli() {
  const s = posledni; ovladat = !!s.control;
  psat = new Set((s.sessions || []).filter(x => x.typing).map(x => x.key));
  // Hotové session nic nechtějí: mají vlastní skupinu a do počtu čekajících nepatří (quest:335), jako ve velínu na PC.
  const vsichni = s.waiting || [], hotove = vsichni.filter(w => w.done), cekaji = drz(vsichni.filter(w => !w.done));
  fronta(cekaji);
  seznam($("ceka"), poJednom ? cekaji.slice(0, 1) : cekaji, w => w.session || w.key || w.ask || w.name, karta);
  $("nikdo").hidden = cekaji.length > 0;
  $("hotove-box").hidden = !hotove.length;
  $("hotove-pocet").textContent = "(" + hotove.length + ")";
  seznam($("hotove"), hotove, w => w.session || w.key, karta);
  seznam($("vse"), s.sessions || [], x => x.key, session);
  $("vse-pocet").textContent = "(" + (s.sessions || []).length + ")";
  const qs = s.quests || [];
  $("questy").replaceChildren(...qs.filter(x => x.due).concat(qs.filter(x => !x.due)).map(x => quest(x, false)));
  if (qs.some(x => x.due)) $("questy-box").open = true;
  $("questy-hotove").replaceChildren(...(s.questsDone || []).map(x => quest(x, true)));
  $("questy-hotove-box").hidden = !(s.questsDone || []).length;
  $("questy-pocet").textContent = "(" + (s.quests || []).length + ")";
  $("novy-ukol").replaceChildren(...(ovladat && !mistni ? [pole("ukol", T("Nový úkol…"), T(rozepsano["nk"] === "1" ? "Koordinátor" : "Zadat"),
    text => akce({ co: "ukol", text, koordinator: rozepsano["nk"] === "1", slozka: rozepsano["nk"] === "1" ? (rozepsano["ns"] || "") : "", ucet: rozepsano["na"] || "" })
      .then(ok => { if (ok) { delete rozepsano["nk"]; delete rozepsano["ns"]; delete rozepsano["na"]; } return ok; }), true),
    volbyNovehoUkolu(s.newTask || {})] : []));
  pomocnici(s.workers);
  $("ukoly").replaceChildren(...(ovladat ? (s.routes || []).map(kartaUkolu) : []));
  $("novy-quest").replaceChildren(...(ovladat ? [pole("quest", T("Nový quest…"), T("Zapsat"), text => akce({ co: "quest", text }))] : []));
  $("nastaveni-box").hidden = mistni;
  nastaveni(s.settings || {});
  komunikace(s.messages);
  produkce(s.prod);
  $("zaznam").replaceChildren(...(s.feed || []).map(f => el("li", "tlumene", jenText(f))));
  $("zaznam-box").hidden = !(s.feed || []).length;
  // Přenesená a nová těla terminálu: vrátit pozici (nebo dolů, když byl uživatel dole / terminál je nový).
  document.querySelectorAll("[data-term]").forEach(t => { if (t._pozice === undefined) return; if (t._pozice < 0) dolu(t); else t.scrollTop = t._pozice; delete t._pozice; });
  obnovTerminaly(false);
  $("pata").textContent = mistni ? T("Povolit jde jen jednou a po druhém klepnutí. „Povolit vždy“ a příkazy „/…“ a „!…“ patří do terminálu.")
    : ovladat ? T("Ovládání zapnuté. Povolit jde jen jednou a po druhém klepnutí; „Povolit vždy“ a příkazy jen na PC.")
                                  : T("Jen ke čtení (webovy-pult.txt: rezim=ovladat zapne odpovídání). Data z pracovního PC přes Tailscale.");
}

// Spojení s PC. Když PC neodpovídá (vypnuté, bez sítě, Abyssa neběží), řekne proč a od kdy jsou data stará.
// Prohlížeč sám znovu připojuje jen po výpadku spojení; po chybě serveru (502 od Tailscale, když Abyssa neběží)
// spojení zavře natrvalo – proto pak zkoušíme znovu sami každých 10 s.
let naposledy = null;
function pripoj() {
  const zdroj = new EventSource("/udalosti");
  zdroj.onmessage = e => {
    let s; try { s = JSON.parse(e.data); } catch (_) { return; }
    vykresli(s);
    naposledy = new Date();
    $("spojeni").textContent = T("Aktuální") + " · " + naposledy.toLocaleTimeString(T("cs-CZ"), { hour: "2-digit", minute: "2-digit", second: "2-digit" });
    $("spojeni").className = "tlumene";
  };
  zdroj.onerror = () => {
    const kdy = naposledy ? " " + T("Data jsou z {0}.", naposledy.toLocaleTimeString(T("cs-CZ"), { hour: "2-digit", minute: "2-digit" })) : "";
    $("spojeni").textContent = (mistni ? T("Pult neběží. Spusť znovu connect.py pult a otevři novou adresu.")
      : navigator.onLine === false ? T("Mobil je bez internetu – zkouším znovu…")
      : T("PC nedostupné (vypnuté, bez sítě, nebo Abyssa neběží) – zkouším znovu…")) + kdy;
    $("spojeni").className = "chyba";
    if (zdroj.readyState === EventSource.CLOSED) setTimeout(pripoj, 10000);
  };
}
if (poJednom) $("vse-box").open = false;   // v režimu Po jednom je seznam všech session sbalený (méně posouvání)
// PWA: přidání na plochu a pult i bez PC (sw.js ukládá jen kostru stránky, žádná data).
if ("serviceWorker" in navigator) navigator.serviceWorker.register("/sw.js").catch(() => {});
nactiSlova().then(() => { prelozStranku(); pridejZvonek(); pripoj(); obnovPostavu(); });
