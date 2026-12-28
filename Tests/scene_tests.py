"""Scene layouts: the templates are sound, and mistakes are found before anything slow starts. python Tests/scene_tests.py"""
import copy
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "Adapters" / "Assets"))
import scene_check as check                                   # noqa: E402

LAYOUTS = sorted((ROOT / "Templates" / "Scenes").glob("*.json"))


class Scenes(unittest.TestCase):
    def setUp(self):
        self.layout, self.theme = check.load(ROOT / "Templates" / "Scenes" / "chapel_shrine.json")

    def test_every_template_is_sound(self):
        self.assertTrue(LAYOUTS)
        for f in LAYOUTS:
            with self.subTest(f.name):
                layout, _ = check.load(f)
                self.assertEqual(layout["name"], f.stem)

    def mistake(self, change, text):
        layout, theme = copy.deepcopy(self.layout), copy.deepcopy(self.theme)
        change(layout, theme)
        found = check.problems(layout, theme)
        self.assertTrue(any(text in x for x in found), found)

    def test_mistakes_are_named(self):
        part = lambda kind: next(i for i, p in enumerate(self.layout["parts"]) if p["part"] == kind)
        for change, text in (
            (lambda a, t: a["parts"].append({"part": "tower"}), "unknown part"),
            (lambda a, t: a["parts"][part("wall")].pop("height"), "'height' is missing"),
            (lambda a, t: a["parts"][part("wall")].update(age="old"), "'age' must be one of"),
            (lambda a, t: a["parts"][part("model")].update(name="dragon"), "'dragon'"),
            (lambda a, t: a["parts"][part("water")].pop("fill"), "'z' (height) or 'fill'"),
            (lambda a, t: a["parts"][part("water")].update(x=[5, -5]), "small to large"),
            (lambda a, t: t["materials"].pop("cloth"), "no material 'cloth'"),
            (lambda a, t: a.pop("start"), "'start' is missing"),
            (lambda a, t: a.update(name="../evil"), "'name' may only"),
            (lambda a, t: a.update(format="worldstudio.map"), "not a scene layout"),
        ):
            with self.subTest(text):
                self.mistake(change, text)

    def test_a_layout_elsewhere_uses_the_themes_of_the_studio(self):
        with tempfile.TemporaryDirectory() as d:
            f = Path(d) / "Levels" / "mine.json"
            f.parent.mkdir()
            f.write_text(json.dumps(self.layout), encoding="utf-8")
            self.assertEqual(check.theme_file(f, self.layout).parent, check.HOME / "Themes")
            with self.assertRaises(ValueError):
                check.theme_file(f, {"theme": "../../secret"})
            with self.assertRaises(ValueError):
                check.theme_file(f, {"theme": "nowhere"})


if __name__ == "__main__":
    unittest.main()
