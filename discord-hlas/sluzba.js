// Aby bot běžel i po restartu počítače: zapíše ho jako službu systemd (správce programů na pozadí v Linuxu) a zapne její spouštění.
// Použití: node sluzba.js = jen ukáže, co by zapsal; node sluzba.js zapni = zapíše a zapne. Běžícího bota nerestartuje, aby neutnul hovor.
const fs = require('node:fs'), os = require('node:os'), path = require('node:path');
const { execFileSync } = require('node:child_process');
const { SLOZKA } = require('./spolecne');
const JMENO = 'abyssa-discord.service';
// KillMode=mixed: při zastavení skončí nejdřív jen bot a stihne dopsat shrnutí hovoru, proto i dvě minuty na konec.
// Node se hledá podle jména: cesta s číslem verze by po jeho aktualizaci přestala platit, proto je až poslední.
// Po pádu se zkouší znovu čím dál řidčeji (10 s až 10 min): Discord při příliš častém přihlašování token zruší.
const jednotka = (slozka = __dirname, node = process.execPath) => `[Unit]
Description=Abyssa na Discordu (hlas a psaní)

[Service]
WorkingDirectory=${slozka}
ExecStart=/usr/bin/env node bot.js
Environment="PATH=%h/.local/bin:/usr/local/bin:/usr/bin:/bin:${path.dirname(node)}"
KillMode=mixed
TimeoutStopSec=120
Restart=on-failure
RestartSec=10
RestartSteps=6
RestartMaxDelaySec=600
StandardOutput=append:${SLOZKA}/bot.log
StandardError=append:${SLOZKA}/bot.log

[Install]
WantedBy=default.target
`;
if (require.main === module) {
  if (process.argv[2] !== 'zapni') { console.log(jednotka()); process.exit(0); }
  const f = path.join(os.homedir(), '.config', 'systemd', 'user', JMENO); fs.mkdirSync(path.dirname(f), { recursive: true }); fs.writeFileSync(f, jednotka());
  for (const a of [['daemon-reload'], ['enable', JMENO]]) execFileSync('systemctl', ['--user', ...a], { stdio: 'inherit' });
  console.log(`Zapsáno: ${f}\nPo startu počítače se bot spustí sám. Hned teď (ne během hovoru): systemctl --user restart ${JMENO}`);
}
module.exports = { jednotka };
