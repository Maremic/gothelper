"""Kontrola id questů (connector/connect.py: number_quests, quests, add_quest, quest_done, step_ids/auto_claim s quest:<n>),
bez Abyssy. Spuštění: python3 tests/quest_id_check.py  → QUEST-ID-OK. Běží v dočasné složce (vlastní HOME), nic jiného nemění.

Proč (rozhodnutí 11. 12. 2026): úkol z questu neměl id, takže zabírání kroků nepoznalo, že ho dělají dvě session. Quest teď má
trvalé „quest:<n>“ (neměnné, neopakované ani po smazání řádku); session ho dává do větve a commitů a zabírání ho pozná.
Formát řádku musí dál sedět na windows/Quests.cs (stejný regex, id hned za časem)."""
import importlib.util
import os
import subprocess
import sys
import tempfile
from pathlib import Path

here = Path(__file__).resolve().parent.parent


def check(ok, what):
    if not ok:
        raise SystemExit("quest_id_check: " + what)


with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    root, home, repo = tmp / "Gothelper" / "most", tmp / "home", tmp / "repo"
    for folder in (root, home, repo):
        folder.mkdir(parents=True)
    os.environ["HOME"] = str(home)
    sys.argv = ["connect.py"]
    spec = importlib.util.spec_from_file_location("connect", here / "connector" / "connect.py")
    connect = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(connect)

    # Staré questy bez id (CRLF z Abyssy, jeden psaný ručně) dostanou id při prvním čtení, pořadí podle souboru.
    path = root.parent / "questy.md"
    path.write_bytes("# Questy – rychlé poznámky (Abyssa)\r\n\r\n"
                     "- [x] 2026-12-01 10:00 · hotový dřív\r\n"
                     "- [ ] 2026-12-11 13:20 · Pult: volba na kartě (Claude)\r\n"
                     "ručně psaná poznámka\r\n".encode("utf-8"))
    items = connect.quests(root)
    check([(i[3], i[2]) for i in items] == [(1, "hotový dřív"), (2, "Pult: volba na kartě (Claude)"), (3, "ručně psaná poznámka")],
          "doplnění id: " + repr(items))
    text = path.read_bytes().decode("utf-8")
    check("- [ ] 2026-12-11 13:20 · quest:2 · Pult" in text and "- [ ] quest:3 · ručně psaná poznámka\r\n" in text
          and text.count("\r\n") == text.count("\n"), "formát po očíslování: " + repr(text))
    check(connect.QUEST_LINE.match("- [ ] 2026-12-11 13:20 · quest:2 · Pult").group(2) == "2026-12-11 13:20", "regex Quests.cs")
    again = path.read_bytes()
    connect.quests(root)
    check(path.read_bytes() == again, "druhé čtení soubor změnilo")
    check("[ ] 2026-12-11 13:20 · quest:2 · Pult" in connect.quest_text(items), "id v textu pro session")

    # Nový quest: další číslo; smazaný poslední řádek číslo neuvolní.
    check(connect.add_quest(root, "první nový") == 4, "add_quest id")
    lines = path.read_text(encoding="utf-8").splitlines()
    check(lines[-1].endswith("· quest:4 · první nový (Claude)"), "řádek nového questu: " + lines[-1])
    path.write_text("\n".join(lines[:-1]) + "\n", encoding="utf-8")
    check(connect.add_quest(root, "druhý nový") == 5, "smazané id se použilo znovu")
    for n in range(6, 13):
        connect.add_quest(root, "výplň " + str(n))

    # Odškrtnutí podle id: quest:1 je přesně quest 1 (hotový → nic), quest:12 nenajde quest:1/2.
    check("Žádný" in connect.quest_done(root, "quest:1"), "hotový quest:1 odškrtnut znovu")
    check(connect.quest_done(root, "quest:12").startswith("Odškrtnuto:") and "výplň 12" in path.read_text(encoding="utf-8").splitlines()[-1],
          "odškrtnutí podle id")
    check(connect.quest_done(root, "QUEST:2").startswith("Odškrtnuto:"), "id bez ohledu na velikost písmen")

    # Zabírání: quest ve větvi/commitu je krok „quest:<n>“ bez jména repa; číslo questu není úkol repa.
    check(connect.step_ids("worktree-w-quest-12-hlidani", "gothelp", True) == ["quest:12"], "quest ve větvi")
    check(connect.step_ids("quest-123-oprava", "gothelp", True) == ["quest:123"], "quest-123 vzat jako úkol #123")
    check(connect.step_ids("Hlídání souborů (quest:7, #123)", "gothelp") == ["quest:7", "gothelp#123"], "quest v commitu")
    subprocess.run(["git", "init", "-q", str(repo)], check=True)
    subprocess.run(["git", "-C", str(repo), "remote", "add", "origin", "git@github.com:Maremic/Gothelp.git"], check=True)
    a, b = "a" * 32, "b" * 32
    for key in (a, b):
        (root / ("session-" + key + ".txt")).write_text("working\n", encoding="utf-8")

    def commit(key, branch, message):
        return connect.auto_claim(root, key, {"tool_name": "Bash", "tool_input": {"command": 'git commit -m "' + message + '"'},
                                              "cwd": str(repo)}, str(repo) + "|" + branch, "Session " + key[0])

    check(commit(a, "worktree-w-quest-9-x", "bez id ve zprávě") is None, "vlastní zabrání varovalo")
    check(any(r[0] == "quest:9" and r[1] == a[:8] for r in connect.read_claims()), "quest z větve nezabrán: " + repr(connect.read_claims()))
    told = commit(b, "jina", "taky na tom (quest:9)")
    check(told and "quest:9" in told and "DOMLUVTE" in told, "srážka na questu nevarovala: " + str(told))
    note = connect.prompt_claims(root, b, "pokračuj na quest:9")
    check(note and "quest:9" in note, "zadání s id questu nevarovalo")

print("QUEST-ID-OK")
