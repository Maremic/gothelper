# Připraví soubory úkolu v prázdné pracovní složce běhu.
set -e
cat > git-log.txt <<'KONEC'
* c81d0e2 (origin/main, main) Merge pull request #31: export faktur do CSV (quest:12)
* 77ab310 Export faktur: test na prázdný měsíc (quest:12)
| * 5e09f4c (quest-14-tmavy-rezim) Tmavý režim: rozdělané barvy (quest:14)
|/
* 2b6d915 Merge pull request #30: oprava překlepu v patičce
KONEC
