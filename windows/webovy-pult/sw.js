// Service worker webového pultu (plán docs/plan-webovy-pult.md, krok 3 = PWA).
// Co dělá pro uživatele: pult jde přidat na plochu mobilu jako aplikace a otevře se, i když je pracovní PC vypnuté
// nebo Abyssa neběží – místo chybové stránky prohlížeče ukáže pult s hláškou „PC nedostupné“.
// Do mezipaměti jde JEN kostra stránky (HTML, skript, styl, ikony). Data (stav, terminál, zprávy, obrázky) nikdy –
// v telefonu po pultu nezůstane nic z obsahu session.
// Vždy nejdřív síť (nová verze stránky se projeví hned), mezipaměť jen když PC neodpoví.
const KOSTRA = "pult-kostra-v2";
const SOUBORY = ["/", "/app.js", "/app.css", "/manifest.webmanifest", "/ikona-192.png", "/ikona-512.png", "/slova.txt"];

self.addEventListener("install", e => {
  e.waitUntil(caches.open(KOSTRA).then(c => c.addAll(SOUBORY)).then(() => self.skipWaiting()));
});
self.addEventListener("activate", e => {
  e.waitUntil(caches.keys().then(k => Promise.all(k.filter(n => n !== KOSTRA).map(n => caches.delete(n)))).then(() => self.clients.claim()));
});
self.addEventListener("fetch", e => {
  const url = new URL(e.request.url);
  if (e.request.method !== "GET" || url.origin !== location.origin || !SOUBORY.includes(url.pathname)) return; // data jdou rovnou na síť
  e.respondWith(fetch(e.request).then(r => {
    // 502/504 = Tailscale běží, ale Abyssa ne: ukázat uloženou kostru (ta sama napíše, že PC neodpovídá).
    if (r.status >= 500) return caches.match(url.pathname).then(c => c || r);
    if (r.ok) { const kopie = r.clone(); caches.open(KOSTRA).then(c => c.put(url.pathname, kopie)); }
    return r;
  }, () => caches.match(url.pathname).then(c => c || Response.error())));
});
