// Webový pult Abyssy (windows/WebPult.cs, akce WebPultAkce.cs). Stav chodí přes Server-Sent Events z /udalosti; prohlížeč
// se po výpadku připojí sám. Text z dat se vkládá jen přes textContent (nikdy jako HTML), ať obsah session nemůže do
// stránky vložit skript. Akce (jen v režimu „ovladat“) jdou jako POST /akce s hlavičkou X-Abyssa-Pult – server jiné odmítne.
// Stránka se při každé změně stavu kreslí znovu: rozepsaný text a rozbalené session si proto drží sama (rozepsano, otevreno).
// Karty čekajících a řádky session se ale kreslí „podle klíče“ (seznam()): co se nezměnilo, zůstane na stránce beze změny –
// jinak by terminál na mobilu při každé zprávě skočil a přerušilo by se posouvání prstem.
// Během psaní se nepřekresluje (klávesnice mobilu by přišla o rozepsané slovo) – nový stav se ukáže, až pole opustíš.
"use strict";
const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; };
const $ = id => document.getElementById(id);
const rozepsano = {};          // id pole → text, ať ho nové vykreslení nesmaže
const otevreno = new Set();    // klíče rozbalených session
let psat = new Set();          // session, do jejichž terminálu jde psát (stav: typing)
let potvrzuji = null;          // { id, do } – první klepnutí na Povolit, druhé do 5 s potvrdí
let posledni = null, ovladat = false, odlozeno = false;
const pise = () => document.activeElement && document.activeElement.tagName === "TEXTAREA";
document.addEventListener("focusout", () => setTimeout(() => { if (odlozeno && !pise()) { odlozeno = false; kresli(); } }, 400));

async function akce(data) {
  let j;
  try {
    const r = await fetch("/akce", { method: "POST", credentials: "same-origin",
      headers: { "Content-Type": "application/json", "X-Abyssa-Pult": "1" }, body: JSON.stringify(data) });
    j = await r.json().catch(() => ({ ok: false, zprava: "Chyba " + r.status }));
  } catch (_) { j = { ok: false, zprava: "PC neodpovídá – zkus to znovu." }; }
  hlaska(j.zprava, j.ok);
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
  box.append(tlacitko((zavreny ? "▸" : "▾") + " Terminál", "male term-hlava", () => {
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
      box.append(k, pole("term|" + key, "Psát do terminálu (Enter se pošle sám)…", "⏎",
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
  hlava.append(el("strong", null, r.title), el("span", "stitek", r.origin ? "návrh od „" + r.origin + "“" : "nový úkol"));
  if (r.priority) hlava.append(el("span", "stitek" + (r.priority === "high" ? " vysoka" : ""), "priorita " + (priority[r.priority] || r.priority)));
  k.append(hlava);
  if (r.why) k.append(el("p", "kontext tlumene", r.why));
  const policko = (id, vychozi, napoveda) => {
    const t = el("textarea"); t.rows = 3; t.dataset.id = id; t.placeholder = napoveda || "";
    t.value = id in rozepsano ? rozepsano[id] : vychozi; t.oninput = () => { rozepsano[id] = t.value; }; return t;
  };
  const odpovedi = (r.questions || []).map((q, i) => { k.append(el("p", "otazka", "✦ " + q)); const t = policko("rq|" + r.id + "|" + i, r.answers[i] || "", "nepovinné"); t.rows = 1; k.append(t); return t; });
  const zadani = policko("rz|" + r.id, r.prompt, "Zadání");
  k.append(zadani);
  // Složka, účet a „jako koordinátor“ jako na kartě v pultu na PC (PultRoute.cs BuildRouteOptions).
  const slozka = vyber("rs|" + r.id, (r.folders || []).map(f => [f, f]), r.folder, true);
  const ucet = vyber("ra|" + r.id, (r.accounts || []).map(a => [a.id, a.label, a.enabled]), r.account);
  const koord = zaskrtnout("rk|" + r.id, "jako koordinátor", r.coordinator,
    "Nová session úkol rozdělí na části, rozpis ti ukáže ke schválení a pak pustí pomocníky na pozadí (každého ve vlastní git worktree).");
  const volby = el("div", "volby-ukolu");
  volby.append(popsat("Složka", slozka), popsat("Účet", ucet), koord);
  k.append(volby);
  if (r.trouble) k.append(el("p", "chyba", "⚠ " + r.trouble + " – vyber jiný účet, nebo počkej na obnovu."));
  const posli = (volba, cil, naUctu) => akce({ co: "rozhodit", klic: r.id, volba, cil, zadani: zadani.value, odpovedi: odpovedi.map(t => t.value),
    slozka: slozka.value, ucet: naUctu || ucet.value, koordinator: koord.querySelector("input").checked })
    .then(ok => { if (ok) Object.keys(rozepsano).filter(x => /^r[zqsak]\|/.test(x) && x.split("|")[1] === r.id).forEach(x => delete rozepsano[x]); });
  // Účet úkolu je na limitu: otevřít rovnou na účtu s rezervou (stejné tlačítko jako na kartě na PC).
  if (r.offer) { const box = el("div", "tlacitka"); box.append(tlacitko(r.offer.label, "silne", () => posli("new", undefined, r.offer.id))); k.append(box); }
  if (r.countdown) {
    const box = el("div", "tlacitka");
    box.append(el("span", "tlumene", "Za chvilku se samo potvrdí: " + ((volbyUkolu.find(v => v[0] === r.recommend) || [, r.recommend])[1] || "?")),
      tlacitko("Zastavit", "", () => posli("zastavit")));
    k.append(box);
  }
  const box = el("div", "tlacitka");
  volbyUkolu.forEach(([v, n]) => { if (v === "agent" && !r.agent) return; box.append(tlacitko(n, v === r.recommend ? "silne" : "", () => posli(v))); });
  k.append(box);
  // Předat běžící session: výběr ze všech session.
  const predat = el("select"); predat.append(el("option", null, "Předat session…"));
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
  if (jina) { const o = el("option", null, "Jiná složka…"); o.value = "\u0000jina"; v.append(o); }
  v.value = hodnota;
  if (v.selectedIndex < 0) v.selectedIndex = 0;
  v.onchange = () => {
    if (v.value === "\u0000jina") {
      const cesta = (prompt("Cesta ke složce v Linuxu (WSL), např. /home/user/projekt:", "") || "").trim();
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
  if (w.typ === "g") return el("p", "pomocnici-koord", "pro koordinátora „" + w.coordinator + "“ · " + w.label + (w.progress ? " · " + w.progress : ""));
  const k = el("article", "karta pomocnik barva-" + (barvaPomocnika[w.tone] || "pult-tlumene"));
  const hlava = el("div", "hlava");
  hlava.append(el("strong", null, w.name + (w.model ? " · " + w.model : "")), el("span", "stitek", w.label));
  k.append(hlava);
  k.append(el("div", "kde tlumene", "spuštěn " + w.started));
  if (w.result) k.append(el("p", "kontext tlumene", w.result));
  if (!w.running) return k;
  const t = el("div", "tlacitka"), zm = el("div", "zmeny");
  t.append(tlacitko(w.otevren ? "▾ Terminál" : "▸ Terminál", "male", () => {
    if (pomocnikOtevren.has(w.key)) pomocnikOtevren.delete(w.key); else pomocnikOtevren.add(w.key);
    kresli(); obnovTerminaly(true);
  }));
  t.append(tlacitko("Změny", "male", () => zmeny(w.key, zm)));
  if (ovladat) {
    t.append(tlacitko(w.ceka ? "Opravdu zastavit?" : "Zastavit", w.ceka ? "male silne varovani" : "male", async () => {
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
  box.append(zaskrtnout("nk", "jako koordinátor", false,
    "Zadání se nerozděluje na karty: rovnou se otevře nová session jako koordinátor, rozpis ti ukáže ke schválení a pak pustí pomocníky na pozadí.", () => kresli()));
  if (koordinator) box.append(popsat("Složka", vyber("ns", [["", "podle zadání (vybere Abyssa)"]].concat((n.folders || []).map(f => [f, f])), "", true)));
  box.append(popsat("Účet", vyber("na", (n.accounts || []).map(a => [a.id, a.label, a.enabled]), "")));
  const pr = zaskrtnout("np-" + (n.guide ? 1 : 0), "Průvodce zadáním", n.guide,
    "Claude se při rozdělení doptá na to, co v zadání chybí (0–3 otázky na kartě).", on => akce({ co: "pruvodce", zapnout: on }));
  box.append(pr);
  return box;
}

const zdroj = { tmux: "živě · terminál ve velínu", okno: "živě · text z okna terminálu", prepis: "přepis rozhovoru (okno session teď nejde přečíst)" };
function naplnTerm(t) {
  const d = termData[t.dataset.term];
  if (!d) { t.replaceChildren(el("div", "tlumene", "Načítám…")); return; }
  const radky = [];
  if (d.mode) radky.push(el("div", "term-zdroj", zdroj[d.mode] || d.mode));
  if (d.screen != null) radky.push(obrazovka(d.screen));
  else (d.lines || []).forEach(l => radky.push(el("div", "t-" + l.kind, (znak[l.kind] || "") + l.text)));
  if (d.info) radky.push(el("div", "tlumene", d.info));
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
      const dole = naKonci(t) || !t.childElementCount || t.firstChild.textContent === "Načítám…";
      naplnTerm(t); if (dole) dolu(t);
    });
  }
}
setInterval(obnovTerminaly, 2000);

// Živá postava z plochy PC v hlavičce: číslo verze se ptá každé 2 s, obrázek stáhne jen při změně. Je vidět = Abyssa běží a je spojeno.
let postavaVerze = "";
async function obnovPostavu() {
  if (document.hidden) return;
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
  } catch (_) { return { ok: false, zprava: "PC neodpovídá – zkus to znovu." }; }
}
function tlacitkoFotky(id, t) {
  const vstup = el("input"); vstup.type = "file"; vstup.accept = "image/*"; vstup.hidden = true;
  const b = tlacitko("📷", "male", () => vstup.click()); b.title = "Přiložit fotku (Claude dostane cestu k obrázku)";
  vstup.onchange = async () => {
    const f = vstup.files && vstup.files[0]; if (!f) return;
    b.disabled = true; hlaska("Posílám fotku…", true);
    let j; try { j = await posliFotku(f); } catch (_) { j = { ok: false, zprava: "Fotku se nepodařilo zpracovat." }; }
    b.disabled = false; vstup.value = "";
    hlaska(j.zprava, j.ok);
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
  f.append(t, ...(foto && ovladat ? tlacitkoFotky(id, t) : []), b);
  return f;
}

function tlacitkaKarty(w) {
  const box = el("div", "tlacitka");
  if (w.ask) {
    if (w.shot) {
      // Fotí se PC: okno, ve kterém jsi naposledy pracoval, nebo celá obrazovka (monitor s myší). Výřez jen na PC.
      box.append(tlacitko("Vyfotit okno", "silne", () => akce({ co: "snimek", klic: w.ask, kde: "okno" })));
      box.append(tlacitko("Celá obrazovka", "silne", () => akce({ co: "snimek", klic: w.ask, kde: "obrazovka" })));
      box.append(tlacitko("Nefotit", "", () => akce({ co: "odpoved", klic: w.ask, druh: "declined" })));
      box.append(el("span", "tlumene", "Výřez jde jen na PC."));
      return [box];
    }
    for (const o of w.options) {
      const id = w.ask + "|" + o;
      // Dvě klepnutí: Povolit (jednou) a Odeslat navržený mail (celý je vidět nad tlačítky).
      const odeslatMail = !!w.mail && o === "Odeslat";
      const povolit = (w.kind === "perm" && o === "Povolit") || odeslatMail;
      const ceka = povolit && potvrzuji && potvrzuji.id === id && potvrzuji.do > Date.now();
      box.append(tlacitko(ceka ? (odeslatMail ? "Opravdu odeslat mail?" : "Opravdu povolit (jednou)?") : o, ceka ? "silne varovani" : "silne", async () => {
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
    return [box, pole("odp|" + w.ask, w.kind === "perm" ? "Nepovolit a napsat, co jinak…" : "Napsat jinak…", "Odpovědět",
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
    box.append(tlacitko("Přerušit", "", () => { if (confirm("Přerušit session? Claude přestane a počká na tebe.")) akce({ co: "prerusit", klic: x.key }); }));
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
    out.push(pole("msg|" + x.key, x.state === "working" ? "Zpráva (vezme ji po dokončení kola)…" : "Napsat session…", "Poslat",
      text => akce({ co: "zprava", klic: x.key, text }), true));
  return out;
}

// Štítky jako v řádku pultu na PC: pečeť projektu a účet Clauda (barvy z nastavení Abyssy).
function stitky(b) {
  const out = [];
  if (b && b.project) { const p = el("span", "pecet", b.project.mark); p.style.background = b.project.color; p.title = "Projekt: " + b.project.name; out.push(p); }
  if (b && b.account) { const a = el("span", "ucet", b.account.name); a.style.background = b.account.color; a.title = b.account.tip; out.push(a); }
  return out;
}

// „Zobrazit změny“ (GET /zmeny, connect.py changes jako okno Změny na PC): co session změnila v repu, jen ke čtení.
async function zmeny(key, box) {
  box.replaceChildren(el("p", "tlumene", "Načítám změny…"));
  let j;
  try { j = await (await fetch("/zmeny?klic=" + encodeURIComponent(key), { credentials: "same-origin" })).json(); }
  catch (_) { box.replaceChildren(el("p", "chyba", "Změny se nepodařilo načíst.")); return; }
  const out = [];
  (j.notes || []).forEach(n => out.push(el("p", "tlumene", n)));
  (j.repos || []).forEach(r => {
    out.push(el("p", null, r.top + (r.branch ? " · " + r.branch : "") + (r.more ? " · +" + r.more + " dalších souborů" : "")));
    r.files.forEach(f => {
      const d = el("details", "zmena");
      d.append(el("summary", null, f.path + " · " + f.kind + " +" + f.added + " −" + f.removed + (f.earlier ? " · dřív" : "")));
      const pre = el("pre", "diff");
      f.diff.forEach(l => pre.append(el("span", l.startsWith("+") ? "plus" : l.startsWith("-") ? "minus" : l.startsWith("@@") ? "hunk" : null, l + "\n")));
      if (f.cut) pre.append(el("span", "tlumene", "… a " + f.cut + " řádků dál (celé na PC)\n"));
      d.append(pre); out.push(d);
    });
  });
  if (!out.length) out.push(el("p", "tlumene", "Žádné změny."));
  box.replaceChildren(...out);
}

function karta(w) {
  const k = el("article", "karta " + (w.kind || "") + " barva-" + w.tone);
  const hlava = el("div", "hlava");
  hlava.append(...stitky(w.badges), el("strong", null, w.name || "?"), el("span", "stitek", w.label));
  k.append(hlava);
  if (w.where) k.append(el("div", "kde tlumene", w.where));
  if (w.question) k.append(el("p", "otazka", w.question));
  if (w.context) k.append(el("p", "kontext tlumene", w.context));
  if (w.mailDraft) {
    const m = w.mailDraft, c = el("div", "potvrzeni");
    c.append(el("p", "otazka", "Návrh mailu · " + m.source),
      el("p", "tlumene", "Komu: " + m.to + (m.cc ? " · Kopie: " + m.cc : "")), el("p", "otazka", m.subject), el("p", "kontext", m.text));
    k.append(c);
  }
  if (w.session) k.append(terminal(w.session, "ceka"));
  if (ovladat) {
    k.append(...tlacitkaKarty(w));
    // Odložit / Na později jako v pultu na PC (schová řádek, dokud se v session něco nezmění).
    const box = el("div", "tlacitka");
    box.append(tlacitko("Odložit", "male", () => akce({ co: "odlozit", klic: w.key })));
    if (w.later) box.append(tlacitko("Na později", "male", () => akce({ co: "pozdeji", klic: w.key })));
    k.append(box);
  }
  else if (w.options && w.options.length) {
    const ol = el("ol", "volby");
    w.options.forEach(o => ol.append(el("li", null, o)));
    k.append(ol);
  }
  return k;
}

// Řádek v „Všech session“: klepnutím se rozbalí zadání, shrnutí poslední odpovědi a ovládání.
function session(x) {
  if (x.cizi) return ciziSession(x);
  const li = el("li", "session barva-" + x.tone);
  const d = el("details"); d.open = otevreno.has(x.key);
  d.ontoggle = () => { if (d.open) { otevreno.add(x.key); obnovTerminaly(true); } else otevreno.delete(x.key); };
  const s = el("summary");
  if (x.pc) s.append(stitekPc(x.pc));
  s.append(...stitky(x.badges), el("span", "jmeno", x.name), el("span", "stav", x.label + " · " + x.since));
  if (x.unsaved && x.unsaved.length) { const u = el("span", "nezapsano", "📝"); u.title = "Nezapsaný kontext po: " + x.unsaved.join("; "); s.append(u); }
  if (x.where) s.append(el("span", "kde tlumene", x.where));
  d.append(s);
  const telo = el("div", "telo");
  if (x.prompt) telo.append(el("p", "tlumene", "Zadání: " + x.prompt));
  if (x.briefQuestion || x.briefContext) {
    telo.append(el("p", "tlumene", "Poslední odpověď" + (x.briefTime ? " · " + x.briefTime : "") + ":"));
    if (x.briefQuestion) telo.append(el("p", "otazka", x.briefQuestion));
    if (x.briefContext) telo.append(el("p", "kontext tlumene", x.briefContext));
  }
  if (x.folder) telo.append(el("p", "tlumene", "Složka: " + x.folder));
  if (x.context >= 0) telo.append(el("p", "tlumene", "Kontext session: " + x.context + " %"));
  if (x.unsaved && x.unsaved.length) telo.append(el("p", "tlumene", "📝 Nezapsaný kontext po: " + x.unsaved.join("; ")));
  const zm = el("div", "zmeny");
  const zt = el("div", "tlacitka");
  zt.append(tlacitko("Zobrazit změny", "male", () => zmeny(x.key, zm)));
  if (ovladat && x.unsaved && x.unsaved.length && (x.state === "idle" || x.state === "working"))
    zt.append(tlacitko("Ať zapíše kontext", "male", () => akce({ co: "zapsat-kontext", klic: x.key })));
  telo.append(zt, zm);
  telo.append(terminal(x.key, "vse"));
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
    el("span", "stitek", [m.from, m.when, m.count && m.count !== "1" ? m.count + " zpráv" : ""].filter(Boolean).join(" · ")));
  k.append(hlava);
  if (m.subject) k.append(el("p", "otazka", m.subject));
  k.append(el("p", "kontext", m.text));
  const id = "zpr|" + m.id;
  if (m.draft && navrhVideny[m.id] !== m.draft) { navrhVideny[m.id] = m.draft; rozepsano[id] = m.draft; }
  const box = el("div", "tlacitka");
  if (m.link) { const a = el("a", "male tlacitko-odkaz", "Otevřít"); a.href = m.link; a.target = "_blank"; a.rel = "noopener"; box.append(a); }
  if (ovladat) box.append(tlacitko("Skrýt", "male", () => akce({ co: "zpravy-skryt", klic: m.id })));
  k.append(box);
  if (!ovladat || mode !== "send") return k;
  const t = el("textarea"); t.rows = 2; t.placeholder = "Odpověď – nebo jen o čem, a Navrhnout"; t.dataset.id = id; t.value = rozepsano[id] || "";
  t.oninput = () => { rozepsano[id] = t.value; };
  const potvrdit = odesilam === m.id;
  t.readOnly = potvrdit || m.sending;
  const b2 = el("div", "tlacitka");
  b2.append(tlacitko(m.drafting ? "Píšu…" : "Navrhnout", "male", () => {
    if (!m.drafting) akce({ co: "zpravy-navrh", klic: m.id, text: t.value.trim() });
  }));
  if (!potvrdit) b2.append(tlacitko(m.sending ? "Odesílám…" : "Odeslat…", "silne", () => {
    if (m.sending) return;
    if (!t.value.trim()) { hlaska("Prázdnou odpověď neposílám.", false); return; }
    rozepsano[id] = t.value; odesilam = m.id; kresli();
  }));
  k.append(t, b2);
  if (potvrdit) {
    const c = el("div", "potvrzeni");
    c.append(el("p", "otazka", m.target + " tento text?"), el("p", "kontext", (rozepsano[id] || "").trim()));
    const cb = el("div", "tlacitka");
    cb.append(tlacitko("Ano, odeslat", "silne varovani", async () => {
      const text = (rozepsano[id] || "").trim(); odesilam = null;
      if (await akce({ co: "zpravy-odeslat", klic: m.id, text, potvrzeno: true })) { delete rozepsano[id]; }
      kresli();
    }), tlacitko("Zpět", "male", () => { odesilam = null; kresli(); }));
    c.append(cb); k.append(c);
  }
  return k;
}
// Nový mail jako okno Nový mail na PC: schránka, Komu, Kopie, Předmět, text; „Odeslat…“ ukáže celý mail (pole se zamknou),
// teprve „Ano, odeslat“ pošle. Rozepsané se drží v rozepsano (nm|…).
let novyMail = false, mailPotvrdit = false;
function formularMailu(schranky) {
  const k = el("article", "karta zprava");
  k.append(el("strong", null, "Nový mail"));
  const radek = (id, nazev, vychozi) => { const t = el("textarea"); t.rows = id === "nm|text" ? 6 : 1; t.dataset.id = id; t.placeholder = nazev;
    t.value = id in rozepsano ? rozepsano[id] : (vychozi || ""); t.oninput = () => { rozepsano[id] = t.value; }; t.readOnly = mailPotvrdit; return t; };
  const box = vyber("nm|box", schranky.map(b => [b, b]), schranky[0]); box.disabled = mailPotvrdit;
  const komu = radek("nm|komu", "Komu (adresy oddělené čárkou)"), kopie = radek("nm|kopie", "Kopie (nepovinné)"),
        predmet = radek("nm|predmet", "Předmět"), text = radek("nm|text", "Text mailu");
  k.append(popsat("Schránka", box), komu, kopie, predmet, text);
  const hodnoty = () => ({ schranka: box.value, komu: komu.value.trim(), kopie: kopie.value.trim(), predmet: predmet.value.trim(), text: text.value.trim() });
  const b = el("div", "tlacitka");
  if (!mailPotvrdit) {
    b.append(tlacitko("Odeslat…", "silne", () => {
      const v = hodnoty(); if (!v.komu || !v.predmet || !v.text) { hlaska("Vyplň Komu, Předmět a text.", false); return; }
      Object.assign(rozepsano, { "nm|box": v.schranka, "nm|komu": v.komu, "nm|kopie": v.kopie, "nm|predmet": v.predmet, "nm|text": v.text });
      mailPotvrdit = true; kresli();
    }));
    k.append(b); return k;
  }
  const v = hodnoty(), c = el("div", "potvrzeni");
  c.append(el("p", "otazka", "Odeslat tento mail?"), el("p", "tlumene", "Schránka: " + v.schranka + " · Komu: " + v.komu + (v.kopie ? " · Kopie: " + v.kopie : "")),
    el("p", "otazka", v.predmet), el("p", "kontext", v.text));
  b.append(tlacitko("Ano, odeslat", "silne varovani", async () => {
    mailPotvrdit = false;
    if (await akce(Object.assign({ co: "mail-novy", potvrzeno: true }, v))) { Object.keys(rozepsano).filter(x => x.startsWith("nm|")).forEach(x => delete rozepsano[x]); novyMail = false; }
    kresli();
  }), tlacitko("Zpět", "male", () => { mailPotvrdit = false; kresli(); }));
  c.append(b); k.append(c); return k;
}
// ⚙ Nastavení pultu jako zaškrtávátka v pultu na PC (stejné soubory, změna platí i na PC). Po jednom řeší vlastní přepínač.
function nastaveni(n) {
  $("nastaveni").replaceChildren(...(ovladat ? [zaskrtnout("set-haiku-" + (n.haiku ? 1 : 0), "Lidské shrnutí od Haiku (stojí trochu kreditů)", n.haiku,
    "Po každé hotové odpovědi napíše malý model Haiku lidsky, na co se Claude ptá a co navrhuje. Bez něj pult bere začátek a konec odpovědi.",
    on => akce({ co: "nastaveni-haiku", zapnout: on }))] : [el("p", "tlumene", "Shrnutí od Haiku: " + (n.haiku ? "zapnuté" : "vypnuté"))]));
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
  $("zpravy-hlava").textContent = (items.length ? items.length + " nových" : "Nic nového") +
    (z.mode === "read" ? " · jen čtení" : "") + (z.sources && z.sources.length ? " · " + z.sources.join(", ") : "") + (z.fetching ? " · stahuji…" : "");
  const kusy = (z.errors || []).map(e => el("p", "chyba", "⚠ " + e));
  if (ovladat) {
    const t = el("div", "tlacitka"); t.append(tlacitko("Stáhnout teď", "male", () => akce({ co: "zpravy-stahnout" })));
    if (z.mode === "send" && (z.mailboxes || []).length) t.append(tlacitko(novyMail ? "Zavřít nový mail" : "Nový mail…", "male", () => { novyMail = !novyMail; mailPotvrdit = false; kresli(); }));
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
  hlava.append(el("strong", null, c.popisek), el("span", "stitek", c.stav_text));
  k.append(hlava);
  if (c.misto) k.append(el("p", "kontext", c.misto));
  const kdy = c.prvni === c.posledni ? "jednou " + c.posledni.slice(5, 16) : "poprvé " + c.prvni.slice(5, 16) + " · naposledy " + c.posledni.slice(5, 16);
  k.append(el("p", "tlumene", [c.pocet + "×", c.za_okno ? c.za_okno + "× za posledních 10 min" : "", kdy, c.hlaseni].filter(Boolean).join(" · ")));
  if (mark) {
    const t = el("div", "tlacitka");
    const oznac = (stav, odkaz, potvrzeno) => akce({ co: "prod-oznacit", klic: c.id, stav, odkaz: odkaz || "", potvrzeno: !!potvrzeno });
    if (c.stav !== "hlidat") t.append(tlacitko("Hlídat", "male", () => oznac("hlidat")));
    if (c.stav !== "pozdeji") t.append(tlacitko("Na později", "male", () => oznac("pozdeji")));
    t.append(tlacitko("Řeší se…", "male", () => { const o = prompt("Řeší se – odkaz (např. #1468), nepovinně:", c.stav === "resi" ? c.odkaz : ""); if (o !== null) oznac("resi", o.trim()); }));
    t.append(tlacitko("Opraveno…", "male", () => {
      const r = prompt("Revize opravy (commit, 7–40 znaků 0-9 a-f). Chyba zhasne a ozve se, jen když přijde po nasazení opravy:", "");
      if (r && confirm("Označit „" + c.popisek + "“ jako opravené v " + r.trim() + "?")) oznac("opraveno", r.trim(), true);
    }));
    if (c.stav !== "ignorovat") t.append(tlacitko("Ignorovat", "male", () => { if (confirm("Ignorovat „" + c.popisek + "“? Hlídač ji pak už nikdy neohlásí.")) oznac("ignorovat", "", true); }));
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
  const dni = p.dni === 7 ? "za týden" : "za " + p.dni + " dní";
  $("prod-pocet").textContent = "(" + svitek + " čeká" + (rows.length > svitek ? " · " + (rows.length - svitek) + " " + dni : "") + ")";
  $("prod-hlava").textContent = p.status + (p.mark ? "" : " · jen čtení");
  if (prodRozbaleno !== null && svitek > prodRozbaleno) box.open = true;
  if (prodRozbaleno === null) box.open = svitek > 0;
  prodRozbaleno = svitek;
  $("prod").replaceChildren(...(rows.length ? rows.map(c => chybaProdu(c, p.mark)) : [el("p", "tlumene", "Na produ teď nic nepadá.")]));
}

// Quest jako ve svitku na PC: odkaz Otevřít (jen https), ✓ odškrtnout; připomínaný quest má Vyřízeno / Za 10 min
// (karta připomínky na PC), hotový Vrátit mezi otevřené.
function quest(x, hotovy) {
  const li = el("li", x.due ? "pripominka" : null);
  li.append(el("span", "quest-text", (x.due ? "⏰ " + (x.dueTitle || "Připomínka") + " · " : "") + (x.id ? "#" + x.id + " · " : "") + x.text));
  if (x.url) { const a = el("a", "male tlacitko-odkaz", "Otevřít"); a.href = x.url; a.target = "_blank"; a.rel = "noopener"; li.append(a); }
  if (!ovladat) return li;
  if (hotovy) { if (x.id) li.append(tlacitko("Vrátit", "male", () => akce({ co: "quest-vratit", klic: String(x.id) }))); return li; }
  if (x.due) {
    li.append(tlacitko("Vyřízeno", "male", () => akce({ co: "quest-pripominka", klic: x.key, volba: "vyrizeno" })));
    li.append(tlacitko("Za 10 min", "male", () => akce({ co: "quest-pripominka", klic: x.key, volba: "pozdeji" })));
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
  const prepni = tlacitko(poJednom ? "Ukázat vše" : "Po jednom", "male prepni", () => {
    poJednom = !poJednom; localStorage.setItem("pult-po-jednom", poJednom ? "1" : "0"); skok = skokOd = null; kresli();
  });
  if (!poJednom) { f.replaceChildren(prepni, el("span", "tlumene", "Vše · čeká " + items.length)); return; }
  const ostatni = items.slice(1);
  const kusy = [prepni];
  if (ostatni.some(i => i.urgent)) kusy.push(el("span", "chyba", "❗ "));
  kusy.push(el("span", "tlumene", ostatni.length ? "Po jednom · čeká ještě " + ostatni.length + ": " : "Po jednom · nic dalšího nečeká"));
  ostatni.slice(0, 5).forEach((i, n) => {
    if (n) kusy.push(el("span", "tlumene", ", "));
    const b = tlacitko((i.urgent ? "❗" : "") + (i.name || "otázka") + (i.kind === "perm" ? " (povolení)" : i.urgent ? " (otázka)" : "") + " " + (i.since || ""),
      "odkaz barva-" + i.tone + (znamo.has(i.key) ? "" : " nove"), () => {
        if (!skok) skokOd = ukazano;
        skok = ukazano = i.key; kresli();
      });
    kusy.push(b);
  });
  if (ostatni.length > 5) kusy.push(el("span", "tlumene", " a další"));
  f.replaceChildren(...kusy);
}

// ---- Víc počítačů (Zarizeni.cs, docs/vice-pocitacu.md): session a questy ostatních PC, jen ke čtení ----
// Stránka se ptá každého PC přímo na jeho /prehled, takže výpadek jednoho neskryje druhé. V telefonu zůstávají uložené jen
// názvy a adresy počítačů (ať se dají zeptat, i když je domovské PC pultu vypnuté), nikdy jejich session ani questy.
const pocitace = new Map();    // adresa → { data, kdy, chyba }
const BARVY_PC = ["fialova", "modra", "zelena", "zluta", "ruzova", "tyrkysova"];
let spojene = [];              // [{ adresa, nazev, barva }]
try { spojene = JSON.parse(localStorage.getItem("pult-pocitace") || "[]"); } catch (_) {}
if (!Array.isArray(spojene)) spojene = [];
let mojePc = null, domaDostupne = false;
const stitekPc = p => el("span", "pc pc-" + (BARVY_PC.includes(p.barva) ? p.barva : "fialova"), p.nazev);
const hodiny = d => d.toLocaleTimeString("cs-CZ", { hour: "2-digit", minute: "2-digit" });
const jmenoZAdresy = a => { try { return new URL(a).hostname.split(".")[0]; } catch (_) { return "počítač"; } };
function spojenePocitace(c) {
  mojePc = c && c.ostatni.length ? { nazev: c.nazev, barva: c.barva, id: c.id } : null;
  const nove = (c ? c.ostatni : []).map(a => spojene.find(p => p.adresa === a) || { adresa: a, nazev: jmenoZAdresy(a), barva: "fialova" });
  const zmena = JSON.stringify(nove.map(p => p.adresa)) !== JSON.stringify(spojene.map(p => p.adresa));
  spojene = nove;
  [...pocitace.keys()].forEach(a => { if (!nove.some(p => p.adresa === a)) pocitace.delete(a); });
  if (zmena) { ulozPocitace(); zeptejSe(); }
}
const ulozPocitace = () => localStorage.setItem("pult-pocitace", JSON.stringify(spojene));
async function zeptejSe() {
  if (document.hidden || !spojene.length) return;
  await Promise.all(spojene.map(async p => {
    const stav = pocitace.get(p.adresa) || { data: null, kdy: null };
    try {
      const r = await fetch(p.adresa + "/prehled", { credentials: "omit", cache: "no-store", signal: AbortSignal.timeout(8000) });
      if (!r.ok) throw new Error(r.status === 403 ? "spojení odmítl" : r.status >= 502 ? "Abyssa tam neběží" : "chyba " + r.status);
      const d = await r.json();
      if (!Array.isArray(d.sessions) || !Array.isArray(d.quests)) throw new Error("odpověděl nečitelně");
      const nazev = String(d.nazev || p.nazev).slice(0, 24), barva = String(d.barva);
      if (nazev !== p.nazev || barva !== p.barva) { p.nazev = nazev; p.barva = barva; ulozPocitace(); }
      pocitace.set(p.adresa, { data: d, kdy: new Date(), chyba: "" });
    } catch (e) {
      // Nedostupný a odmítnutý bez hlavičky pro tuhle stránku vypadají v prohlížeči stejně (TypeError), proto obojí v hlášce.
      const znamy = e instanceof Error && !(e instanceof TypeError) && !(e instanceof SyntaxError) && e.name === "Error";
      pocitace.set(p.adresa, { data: stav.data, kdy: stav.kdy, chyba: znamy ? e.message : "neodpovídá (vypnutý, bez sítě, nebo spojení nepovoluje)" });
    }
  }));
  if (pise()) odlozeno = true; else kresli();
}
setInterval(zeptejSe, 15000);
document.addEventListener("visibilitychange", zeptejSe);
function ciziSession(x) {
  const li = el("li", "session barva-" + x.tone + (x.stare ? " stare" : ""));
  const s = el("div", "cizi-hlava");
  s.append(stitekPc(x.pc), " ", el("span", "jmeno", x.name), " ", el("span", "stav", x.label + " · " + x.since));
  if (x.where) s.append(el("div", "kde tlumene", x.where));
  li.append(s); return li;
}
// Řádek nahoře: všechny počítače a co na nich čeká. Neznámý stav se vždycky řekne, prázdno by vypadalo jako klid.
function radekPocitacu() {
  const box = $("pocitace"); box.hidden = !spojene.length;
  if (!spojene.length) { box.replaceChildren(); return; }
  const kusy = [];
  if (mojePc) {
    const n = (posledni && posledni.waiting || []).length, k = el("span", domaDostupne ? null : "nedostupny");
    k.append(stitekPc(mojePc), " " + (domaDostupne ? (n ? "čeká " + n : "nic nečeká") : "neodpovídá")); kusy.push(k);
  }
  spojene.forEach(p => {
    const st = pocitace.get(p.adresa), k = el("span", st && st.chyba ? "nedostupny" : null);
    k.append(stitekPc(p), " " + (!st ? "zjišťuji…" : st.chyba ? st.chyba + (st.kdy ? ", stav z " + hodiny(st.kdy) : "")
      : st.data.ceka > 0 ? "čeká " + st.data.ceka : "nic nečeká"));
    kusy.push(k);
  });
  box.replaceChildren(...kusy);
}
// Položky ostatních PC do společných seznamů; PC se stejným id jako tohle (dvě adresy téhož počítače) se vynechá.
function zOstatnich(co) {
  return spojene.flatMap(p => {
    const st = pocitace.get(p.adresa);
    if (!st || !st.data || mojePc && st.data.id === mojePc.id) return [];
    return st.data[co].map((x, i) => ({ ...x, cizi: true, stare: !!st.chyba, pc: { nazev: p.nazev, barva: p.barva }, key: "pc|" + p.adresa + "|" + i }));
  });
}
function ciziQuest(x) {
  const li = el("li", x.stare ? "stare" : null);
  li.append(stitekPc(x.pc), el("span", "quest-text", "quest:" + x.id + " · " + x.text)); return li;
}

function vykresli(s) {
  if (!s) return;
  posledni = s; domaDostupne = true;
  spojenePocitace(s.computer);
  if (pise()) { odlozeno = true; return; }
  kresli();
}
function kresli() {
  const s = posledni || {}; ovladat = !!s.control;
  radekPocitacu();
  psat = new Set((s.sessions || []).filter(x => x.typing).map(x => x.key));
  const cekaji = drz(s.waiting || []);
  fronta(cekaji);
  seznam($("ceka"), poJednom ? cekaji.slice(0, 1) : s.waiting || [], w => w.session || w.key || w.ask || w.name, karta);
  // „Nikdo nečeká“ jen, když to víme o všech počítačích.
  const nevim = !posledni || spojene.some(p => { const st = pocitace.get(p.adresa); return !st || st.chyba; });
  const jindeCeka = spojene.some(p => { const st = pocitace.get(p.adresa); return st && st.data && st.data.ceka > 0; });
  $("nikdo").hidden = (s.waiting || []).length > 0 || jindeCeka || !posledni;
  $("nikdo").textContent = nevim ? "Tady nikdo nečeká, ale všechny počítače neodpověděly." : "Nikdo na tebe nečeká.";
  const vse = (s.sessions || []).map(x => mojePc ? { ...x, pc: mojePc } : x).concat(zOstatnich("sessions"));
  seznam($("vse"), vse, x => x.key, session);
  $("vse-pocet").textContent = "(" + vse.length + ")";
  const qs = s.quests || [];
  $("questy").replaceChildren(...qs.filter(x => x.due).concat(qs.filter(x => !x.due)).map(x => quest(x, false)), ...zOstatnich("quests").map(ciziQuest));
  if (qs.some(x => x.due)) $("questy-box").open = true;
  $("questy-hotove").replaceChildren(...(s.questsDone || []).map(x => quest(x, true)));
  $("questy-hotove-box").hidden = !(s.questsDone || []).length;
  $("questy-pocet").textContent = "(" + ((s.quests || []).length + zOstatnich("quests").length) + ")";
  $("novy-ukol").replaceChildren(...(ovladat ? [pole("ukol", "Nový úkol…", rozepsano["nk"] === "1" ? "Koordinátor" : "Zadat",
    text => akce({ co: "ukol", text, koordinator: rozepsano["nk"] === "1", slozka: rozepsano["nk"] === "1" ? (rozepsano["ns"] || "") : "", ucet: rozepsano["na"] || "" })
      .then(ok => { if (ok) { delete rozepsano["nk"]; delete rozepsano["ns"]; delete rozepsano["na"]; } return ok; }), true),
    volbyNovehoUkolu(s.newTask || {})] : []));
  pomocnici(s.workers);
  $("ukoly").replaceChildren(...(ovladat ? (s.routes || []).map(kartaUkolu) : []));
  $("novy-quest").replaceChildren(...(ovladat ? [pole("quest", "Nový quest…", "Zapsat", text => akce({ co: "quest", text }))] : []));
  nastaveni(s.settings || {});
  komunikace(s.messages);
  produkce(s.prod);
  $("zaznam").replaceChildren(...(s.feed || []).map(f => el("li", "tlumene", f)));
  $("zaznam-box").hidden = !(s.feed || []).length;
  // Přenesená a nová těla terminálu: vrátit pozici (nebo dolů, když byl uživatel dole / terminál je nový).
  document.querySelectorAll("[data-term]").forEach(t => { if (t._pozice === undefined) return; if (t._pozice < 0) dolu(t); else t.scrollTop = t._pozice; delete t._pozice; });
  obnovTerminaly(false);
  $("pata").textContent = !posledni ? "" : ovladat ? "Ovládání zapnuté. Povolit jde jen jednou a po druhém klepnutí; „Povolit vždy“ a příkazy jen na PC."
                                  : "Jen ke čtení (webovy-pult.txt: rezim=ovladat zapne odpovídání). Data z pracovního PC přes Tailscale.";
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
    $("spojeni").textContent = "Aktuální · " + naposledy.toLocaleTimeString("cs-CZ", { hour: "2-digit", minute: "2-digit", second: "2-digit" });
    $("spojeni").className = "tlumene";
  };
  zdroj.onerror = () => {
    const kdy = naposledy ? " Data jsou z " + naposledy.toLocaleTimeString("cs-CZ", { hour: "2-digit", minute: "2-digit" }) + "." : "";
    $("spojeni").textContent = (navigator.onLine === false ? "Mobil je bez internetu – zkouším znovu…"
      : "PC nedostupné (vypnuté, bez sítě, nebo Abyssa neběží) – zkouším znovu…") + kdy;
    $("spojeni").className = "chyba";
    if (domaDostupne) { domaDostupne = false; if (pise()) odlozeno = true; else kresli(); }
    if (zdroj.readyState === EventSource.CLOSED) setTimeout(pripoj, 10000);
  };
}
if (poJednom) $("vse-box").open = false;   // v režimu Po jednom je seznam všech session sbalený (méně posouvání)
// PWA: přidání na plochu a pult i bez PC (sw.js ukládá jen kostru stránky, žádná data).
if ("serviceWorker" in navigator) navigator.serviceWorker.register("/sw.js").catch(() => {});
pripoj();
if (spojene.length) { kresli(); zeptejSe(); }   // domovské PC pultu může být vypnuté, ostatní se ukážou i tak
obnovPostavu();
