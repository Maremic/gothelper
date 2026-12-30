# Připraví soubory úkolu v prázdné pracovní složce běhu.
set -e
cat > Objednavka.php <<'KONEC'
<?php
declare(strict_types=1);

final class Objednavka
{
    /** @param string $stitky štítky oddělené čárkou, třeba "zaplaceno,expres" */
    public function __construct(private string $stitky, private DateTime $vytvoreno, private PDO $db) {}

    /** Je mezi štítky "zaplaceno"? Pořadí štítků je libovolné. */
    public function jeZaplacena(): bool
    {
        return (bool) strpos($this->stitky, 'zaplaceno');
    }

    /** Vrátí datum splatnosti (14 dní po vytvoření). Datum vytvoření se nezmění. */
    public function splatnost(): DateTime
    {
        return $this->vytvoreno->modify('+14 days');
    }

    /** Vrátí kód prvního platného kuponu, nebo null, když žádný neplatí. Klíče pole jdou od nuly. */
    public function prvniKupon(array $kupony): ?string
    {
        $platne = array_filter($kupony, fn (array $k): bool => $k['platny']);
        return $platne[0]['kod'] ?? null;
    }

    /** Porovná podpis platební brány v konstantním čase. */
    public function podpisSedi(string $ocekavany, string $prijaty): bool
    {
        return hash_equals($ocekavany, $prijaty);
    }

    /** Najde e-mail zákazníka podle id, nebo vrátí null. */
    public function email(int $id): ?string
    {
        $dotaz = $this->db->prepare('SELECT email FROM zakaznici WHERE id = ?');
        $dotaz->execute([$id]);
        $email = $dotaz->fetchColumn();
        return $email === false ? null : $email;
    }

    /** Počet celých balíků po 12 kusech. Zbytek se neposílá. */
    public function celeBaliky(int $kusu): int
    {
        return intdiv($kusu, 12);
    }
}
KONEC
