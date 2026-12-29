"""Podpis vydání Gothelperu (quest:291). Bez něj si nainstalované kopie nové vydání samy nestáhnou.

  python3 tools/podepsat_vydani.py novy-klic <soubor.pem>          jednou: vytvoří soukromý klíč, zeptá se na heslo k němu
  python3 tools/podepsat_vydani.py verejny <soubor.pem>            vypíše veřejný klíč do windows/Aktualizace.cs (updateKeys)
  python3 tools/podepsat_vydani.py podepsat <tag> <soubor.pem>     u každého vydání: ověří koncept, podepíše a zveřejní

Proč: kdo by získal přístup k účtu na GitHubu, mohl by tam nahrát podvržený program a všem by se sám nainstaloval. Podpis tomu
brání, protože soukromý klíč na GitHubu není. Drž ho na svém počítači a zálohu mimo něj (třeba ve správci hesel); do repa ani do
GitHub secrets nepatří. Když se ztratí, nainstalované kopie už žádné další vydání nepřijmou a lidé musí jednou stáhnout ZIP ručně.
Potřebuje openssl a přihlášené gh. Heslo si openssl bere samo z terminálu, tenhle skript ho nevidí."""
import base64
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
REPO = "Maremic/gothelper"


def run(*args, **more):
    done = subprocess.run([str(a) for a in args], stdout=subprocess.PIPE, **more)   # stderr nechat: openssl se tudy ptá na heslo
    if done.returncode:
        raise SystemExit(args[0] + " " + str(args[1]) + " selhalo (kód " + str(done.returncode) + ").")
    return done.stdout


def new_key(key, extra=()):
    key = Path(key).expanduser().resolve()
    if key.exists():
        raise SystemExit("Soubor " + str(key) + " už existuje, nepřepisuji ho: starý klíč by byl nenávratně pryč.")
    if ROOT in key.parents:
        raise SystemExit("Klíč nepatří do složky repozitáře, vyber jiné místo.")
    key.parent.mkdir(parents=True, exist_ok=True)
    old = os.umask(0o077)   # soubor od první chvíle čitelný jen pro tebe
    try:
        run("openssl", "genpkey", "-algorithm", "RSA", "-pkeyopt", "rsa_keygen_bits:3072", "-aes-256-cbc", *extra, "-out", key)
    finally:
        os.umask(old)
    print("Klíč je v " + str(key) + ". Ulož si jeho kopii a heslo mimo tenhle počítač.")


def public_xml(key, extra=()):
    """Veřejná polovina klíče ve tvaru, který umí .NET Framework (RSACryptoServiceProvider.FromXmlString)."""
    pem = run("openssl", "pkey", "-in", Path(key).expanduser(), *extra, "-pubout")
    modulus = run("openssl", "rsa", "-pubin", "-noout", "-modulus", input=pem).decode().strip().split("=", 1)[1]
    text = run("openssl", "rsa", "-pubin", "-noout", "-text", input=pem).decode()
    exponent = int(re.search(r"Exponent: (\d+)", text).group(1))
    encode = lambda raw: base64.b64encode(raw).decode()
    return pem, "<RSAKeyValue><Modulus>%s</Modulus><Exponent>%s</Exponent></RSAKeyValue>" % (
        encode(bytes.fromhex(modulus)), encode(exponent.to_bytes((exponent.bit_length() + 7) // 8, "big")))


def known_keys():
    source = (ROOT / "windows" / "Aktualizace.cs").read_text(encoding="utf-8")
    return re.findall(r'"(<RSAKeyValue>.*?</RSAKeyValue>)"', source)


def verify_archive(archive, sums, tag, commit):
    """Je to opravdu ZIP z tohohle tagu a veřejného sestavení? Podepisuje se jen to, co tu projde."""
    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    if sums.read_text(encoding="utf-8").split()[:1] != [digest]:
        raise SystemExit("Otisk sha256 nesouhlasí se ZIPem.")
    with zipfile.ZipFile(archive) as z:
        rows = z.read("Abyssa/BUILD.txt").decode("utf-8").split()
    if rows != [tag, commit, "public"]:
        raise SystemExit("BUILD.txt v ZIPu (" + " ".join(rows) + ") nesedí s tagem " + tag + " na commitu " + commit + ".")
    return digest


def sign(tag, key, ask=input, extra=()):
    if not re.fullmatch(r"v\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?", tag):
        raise SystemExit("Tag má tvar v1.2.3 nebo v1.2.3-alpha.")
    pem, xml = public_xml(key, extra)
    if xml not in known_keys():
        raise SystemExit("Tenhle klíč není v updateKeys (windows/Aktualizace.cs): nainstalované kopie by podpis neuznaly.")
    release = json.loads(run("gh", "release", "view", tag, "-R", REPO, "--json", "isDraft,assets"))
    commit = run("gh", "api", "repos/" + REPO + "/commits/" + tag, "--jq", ".sha").decode().strip()
    # Tag mimo hlavní větev = sestavení, které neprošlo stejnou cestou jako ostatní.
    state = run("gh", "api", "repos/" + REPO + "/compare/main..." + commit, "--jq", ".status").decode().strip()
    if state not in ("identical", "behind"):
        raise SystemExit("Commit " + commit[:7] + " není v hlavní větvi.")
    name = "Gothelper-" + tag + ".zip"
    with tempfile.TemporaryDirectory() as temp:
        temp = Path(temp)
        run("gh", "release", "download", tag, "-R", REPO, "-D", temp, "-p", name, "-p", name + ".sha256")
        digest = verify_archive(temp / name, temp / (name + ".sha256"), tag, commit)
        signature, public = temp / (name + ".sig"), temp / "verejny.pem"
        run("openssl", "dgst", "-sha256", "-sign", Path(key).expanduser(), *extra, "-out", signature, temp / name)
        public.write_bytes(pem)
        run("openssl", "dgst", "-sha256", "-verify", public, "-signature", signature, temp / name)
        print("\nVydání  " + tag + "\ncommit  " + commit + "\nsha256  " + digest + "\npodpis  v pořádku")
        draft = release["isDraft"]
        if ask("Nahrát podpis" + (" a zveřejnit vydání" if draft else "") + "? Napiš ano: ").strip().lower() != "ano":
            raise SystemExit("Nic se nenahrálo.")
        run("gh", "release", "upload", tag, "-R", REPO, signature, "--clobber")
        if draft:   # až když je podpis nahraný: zveřejněné vydání bez podpisu by si nikdo nestáhl
            run("gh", "release", "edit", tag, "-R", REPO, "--draft=false")
    print("Hotovo: https://github.com/" + REPO + "/releases/tag/" + tag)


if __name__ == "__main__":
    args = sys.argv[1:]
    if len(args) == 2 and args[0] == "novy-klic":
        new_key(args[1])
    elif len(args) == 2 and args[0] == "verejny":
        print('        "' + public_xml(args[1])[1] + '",')
    elif len(args) == 3 and args[0] == "podepsat":
        sign(args[1], args[2])
    else:
        raise SystemExit(__doc__)
