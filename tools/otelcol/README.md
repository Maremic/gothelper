# Místní sběrač telemetrie (volitelné)

Claude Code umí posílat vlastní telemetrii (tokeny, cena, nástroje, délky odpovědí) přes OpenTelemetry.
Tady je sběrač, který ji přijímá **jen z tohoto počítače** a ukládá do `~/.gothelper/otel/*.jsonl`.
Z nich `connect.py analytika [den]` skládá sekci **Telemetrie** v Přehledu dne. Ven nic nejde.

Soubory:
- `config.yaml` – konfigurace sběrače (127.0.0.1:4317 gRPC a :4318 HTTP, rotace 50 MB / 30 dní / 10 záloh).
- `otelcol.service` – služba pro `systemd --user` (WSL potřebuje `systemd=true` v `/etc/wsl.conf`).

## Zapojení (WSL / Linux)

1. Binárka `otelcol-contrib` z https://github.com/open-telemetry/opentelemetry-collector-releases/releases
   (balík `otelcol-contrib_<verze>_linux_amd64.tar.gz`) do `~/.local/bin/`. Ověřeno s 0.167.0.
2. Konfigurace a služba:
   ```sh
   mkdir -p ~/.config/otelcol ~/.config/systemd/user ~/.gothelper/otel
   cp tools/otelcol/config.yaml ~/.config/otelcol/
   cp tools/otelcol/otelcol.service ~/.config/systemd/user/
   otelcol-contrib validate --config ~/.config/otelcol/config.yaml
   systemctl --user daemon-reload && systemctl --user enable --now otelcol
   ```
3. Do `~/.claude/settings.json` (u každého účtu, `env`):
   ```json
   "CLAUDE_CODE_ENABLE_TELEMETRY": "1",
   "OTEL_METRICS_EXPORTER": "otlp",
   "OTEL_LOGS_EXPORTER": "otlp",
   "OTEL_EXPORTER_OTLP_PROTOCOL": "http/json",
   "OTEL_EXPORTER_OTLP_ENDPOINT": "http://127.0.0.1:4318",
   "OTEL_METRIC_EXPORT_INTERVAL": "60000"
   ```
   Platí pro nově spuštěné session.
4. `python3 connector/connect.py doctor` – řádek „telemetrie“ má být v pořádku.

`OTEL_LOG_USER_PROMPTS` nezapínej: bez něj Claude Code text promptů neposílá (v logu je `<REDACTED>`).
