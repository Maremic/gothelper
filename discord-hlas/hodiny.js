// Hodiny, které neskáčou. Hodiny počítače se ve WSL srovnávají skokem (změřeno 31. 12. 2026: o 1–2 s zhruba každou půlminutu) a knihovna
// @discordjs/voice podle nich odměřuje zvuk po 20 ms: po skoku pošle vteřiny řeči naráz nebo se odmlčí a Abyssa „skáče“ uprostřed slov.
// Knihovna jiné hodiny nastavit neumí, proto se Date.now() v celém botovi počítá od spuštění programu. Musí se načíst před ní.
Date.now = () => Math.floor(performance.timeOrigin + performance.now());
