"""Pirati dei Kalewi shows no religious or occult line, and the tool that says so reads C# strings correctly."""
import unittest

import pirate_text


class PirateEditionText(unittest.TestCase):
    def test_every_line_of_the_game_has_a_pirate_version(self):
        found = pirate_text.findings()
        self.assertEqual([], [f"{code} {where}: {text!r}" for code, where, text in found],
                         "give it a pirate version in Rules/Editions/PirateText.cs and run python tools/pirate_text.py wrap,"
                         " or list it in tools/pirate_allow.txt if the player never reads it")

    def test_an_interpolated_line_is_found_by_its_composite_format(self):
        source = 'var a = $"Ondata {round}  +{bonus:0.0} punti {(won ? "vinta" : "persa")} {{x}}";'
        self.assertEqual(["Ondata {0}  +{1:0.0} punti {2} {{x}}", "vinta", "persa"],
                         [lit.key for lit in pirate_text.literals(source)])

    def test_comments_and_characters_are_not_lines(self):
        source = '// "abate"\n/* "monaco" */ var c = \'"\'; var v = @"a ""b""";'
        self.assertEqual(['a "b"'], [lit.key for lit in pirate_text.literals(source)])

    def test_the_d_pad_is_not_a_cross(self):
        self.assertIsNone(pirate_text.banned("Croce giù: Carillon (tenuta: Mina)"))
        self.assertIsNotNone(pirate_text.banned("una croce di legno"))


if __name__ == "__main__":
    unittest.main()
