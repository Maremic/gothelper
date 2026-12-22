"""Překlady (windows/lang, connector/lang): vadný řádek se v aplikaci tiše ukáže česky, proto ho má najít test."""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[1]


class Lang(unittest.TestCase):
    def test_lines_are_usable(self):
        for file in [*ROOT.glob("windows/lang/**/*.txt"), *ROOT.glob("connector/lang/**/*.txt")]:
            for number, raw in enumerate(file.read_text(encoding="utf-8-sig").splitlines(), 1):
                if not raw or raw.startswith("#"):
                    continue
                with self.subTest(place=file.name + ":" + str(number)):
                    self.assertEqual(raw.count("\t"), 1)
                    key, value = raw.split("\t")
                    self.assertTrue(value)
                    # Stejné proměnné {0}, {1}… a hvězdička (= začátek textu) na obou stranách.
                    self.assertEqual(set(re.findall(r"\{\d", key)), set(re.findall(r"\{\d", value)))
                    self.assertEqual(key.endswith("*"), value.endswith("*"))


if __name__ == "__main__":
    unittest.main()
