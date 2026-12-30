"""Kontrola výchozího stavu repa (connector/connect.py, note_base) na dočasných repech, bez Abyssy.
Spuštění: python3 tests/base_check.py  → BASE-OK. Nic mimo dočasnou složku nemění."""
import importlib.util
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path
from unittest.mock import patch

here = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
connect = importlib.util.module_from_spec(spec)
spec.loader.exec_module(connect)


def git(folder, *args):
    subprocess.run(["git", "-C", str(folder), "-c", "user.name=t", "-c", "user.email=t@t"] + list(args),
                   check=True, capture_output=True)


def check(ok, what):
    if not ok:
        raise SystemExit("base_check: " + what)


with tempfile.TemporaryDirectory() as tmp, patch.object(Path, "home", return_value=Path(tmp)):
    tmp = Path(tmp)
    root = tmp / "most"
    root.mkdir()
    clean, dirty, plain = tmp / "ciste", tmp / "rozpracovane", tmp / "mimo-git"
    plain.mkdir()
    for repo in (clean, dirty):
        repo.mkdir()
        git(repo, "init", "-q", "-b", "main")
        (repo / "a.txt").write_text("a\n")
        (repo / "b.txt").write_text("b\n")
        git(repo, "add", ".")
        git(repo, "commit", "-q", "-m", "start")
    (dirty / "a.txt").write_text("změna\n")
    git(dirty, "mv", "b.txt", "c.txt")
    (dirty / "novy soubor.txt").write_text("nový\n")
    index_before = (dirty / ".git" / "index").read_bytes()

    key = "k" * 32
    base = root / ("base-" + key + ".txt")
    # Úklid starých souborů běží jednou za den, ne u každé zprávy (quest:241).
    def old_base(name):
        path = root / ("base-" + name * 32 + ".txt")
        path.write_text("x\n")
        os.utime(path, (time.time() - 8 * 86400,) * 2)
        return path
    first = old_base("1")
    connect.forget_old_bases(root)
    check(not first.exists(), "starý base- se neuklidil")
    second = old_base("2")
    connect.forget_old_bases(root)
    check(second.exists(), "úklid base- běžel týž den podruhé")
    os.utime(tmp / ".gothelper" / "base-uklid.stamp", (time.time() - 90000,) * 2)
    connect.forget_old_bases(root)
    check(not second.exists(), "druhý den se base- neuklidil")

    connect.note_base(root, key, "UserPromptSubmit", {"cwd": str(clean / "podslozka-neexistuje")})
    check(not base.exists(), "neexistující složka nemá nic zapsat")
    connect.note_base(root, key, "UserPromptSubmit", {"cwd": str(clean)})
    lines = base.read_text(encoding="utf-8").splitlines()
    check(len(lines) == 1, "zadání v repu má zapsat jeden řádek")
    top, branch, head, stamp, state = lines[0].split("\t")[:5]
    check(Path(top) == clean and branch == "main" and len(head) == 40 and stamp.isdigit() and state == "cisto",
          "čisté repo: složka, větev, HEAD, čas, stav – " + lines[0])

    # Příkaz s cd do jiného repa a do složky mimo git.
    connect.note_base(root, key, "PreToolUse", {"cwd": str(clean), "tool_name": "Bash",
                                                "tool_input": {"command": "cd " + str(dirty) + " && sed -i s/a/b/ a.txt; cd " + str(plain)}})
    lines = base.read_text(encoding="utf-8").splitlines()
    check(len(lines) == 2, "cd do druhého repa má přidat řádek, složka mimo git nic")
    fields = lines[1].split("\t")
    check(fields[4] == "rozpracovano" and set(fields[5:]) == {"a.txt", "c.txt", "novy soubor.txt"},
          "rozpracované soubory (změna, přejmenování, nový s mezerou) – " + json.dumps(fields[5:], ensure_ascii=False))
    check((dirty / ".git" / "index").read_bytes() == index_before, "kontrola nesmí zapsat do indexu repa")

    # Druhé sáhnutí na stejné repo (Edit) stav nepřepíše, i když se mezitím změnil.
    git(dirty, "add", ".")
    git(dirty, "commit", "-q", "-m", "práce session")
    connect.note_base(root, key, "PreToolUse", {"cwd": str(clean), "tool_name": "Edit",
                                                "tool_input": {"file_path": str(dirty / "a.txt")}})
    check(base.read_text(encoding="utf-8").splitlines() == lines, "výchozí stav se při dalším kroku nemá přepsat")

    # Čtení nic nezapisuje.
    other = root / ("base-" + "o" * 32 + ".txt")
    connect.note_base(root, "o" * 32, "PreToolUse", {"cwd": str(dirty), "tool_name": "Read",
                                                     "tool_input": {"file_path": str(dirty / "a.txt")}})
    check(not other.exists(), "čtení nemá zapisovat výchozí stav")

    # ---- connect.py changes: co session změnila proti výchozímu stavu ----
    import io

    def changes(k):
        saved = sys.stdout
        sys.stdout = io.TextIOWrapper(io.BytesIO(), encoding="utf-8")
        try:
            connect.changes(root, k)
            sys.stdout.flush()
            return sys.stdout.buffer.getvalue().decode("utf-8").splitlines()
        finally:
            sys.stdout = saved

    check(changes("n" * 32)[0].startswith("@none\t"), "session bez výchozího stavu má dostat @none")
    (dirty / "a.txt").write_text("změna\nsession\n")          # rozpracovaný už předtím + další úprava
    (dirty / "d.txt").write_text("nový od session\n")         # nový, necommitnutý
    out = changes(key)
    repos = [l for l in out if l.startswith("@repo")]
    check(len(repos) == 2, "dvě repa = dva bloky @repo")
    clean_block = out[out.index(repos[0]) + 1:out.index(repos[1])]
    check(not any(l.startswith("@file") for l in clean_block), "čisté repo bez práce nemá soubory")
    files = {l.split("\t")[2]: l.split("\t") for l in out if l.startswith("@file")}
    check(set(files) == {"a.txt", "c.txt", "novy soubor.txt", "d.txt"}, "soubory proti výchozímu stavu – " + ", ".join(files))
    check(files["c.txt"][1] == "R" and files["c.txt"][3] == "b.txt", "přejmenování se má poznat i se starou cestou")
    check(files["a.txt"][4] == "1" and files["d.txt"][4] == "0" and files["d.txt"][1] == "?", "značka rozpracovaný předtím / nový soubor")
    check(files["a.txt"][5] == "2" and files["a.txt"][6] == "1", "počty řádků +2 −1 u a.txt – " + "/".join(files["a.txt"][5:]))
    check("|+session" in out and all(l[:1] in "@|" for l in out), "řádky diffu s předponou |, nic jiného")

    # Řádek @tests: poslední běh testů z přepisu a soubory, které se změnily až po něm.
    check(not any(l.startswith("@tests") for l in out), "bez přepisu session není co říct o testech")
    transcript = tmp / "prepis.jsonl"
    ran = time.time() - 600
    stamp_text = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime(ran))
    transcript.write_text("\n".join(json.dumps({"type": kind, "timestamp": stamp_text, "message": {"content": [part]}}) for kind, part in (
        ("assistant", {"type": "tool_use", "id": "t1", "name": "Bash", "input": {"command": "python3 -m pytest"}}),
        ("user", {"type": "tool_result", "tool_use_id": "t1", "content": "8 passed, 1 skipped in 2s"}))), encoding="utf-8")
    (root / ("session-" + key + ".txt")).write_text("idle\n" + "\n" * 7 + str(transcript) + "\n", encoding="utf-8")
    for name in ("a.txt", "c.txt", "novy soubor.txt", "d.txt"):
        os.utime(dirty / name, (ran - 60,) * 2)
    check("@tests\tok\t8\t0\t1\t" in changes(key), "nic se po testech neměnilo – " + repr([l for l in changes(key) if l.startswith("@tests")]))
    os.utime(dirty / "d.txt", (ran + 60,) * 2)
    check("@tests\tok\t8\t0\t1\td.txt" in changes(key), "soubor změněný po testech")
    check("@tests\tok\t8\t0\t1\t" in "\n".join(changes(key)) and connect.tests_line(root, "n" * 32, []) == "", "session bez přepisu")
    shutil.rmtree(clean)
    final = changes(key)
    check(any(l.startswith("@gone\t") for l in final), "smazané repo má dát @gone")
    if "--dump" in sys.argv:  # vstup pro tests/ChangesCheck.cs (čtení v Abysse)
        Path(sys.argv[sys.argv.index("--dump") + 1]).write_text("\n".join(final) + "\n", encoding="utf-8")

print("BASE-OK")
