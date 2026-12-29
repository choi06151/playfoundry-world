"""Scene layouts: the templates are sound, and mistakes are found before anything slow starts. python Tests/scene_tests.py"""
import copy
import json
import re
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
            (lambda a, t: a["parts"][part("wall")].update(step=.001), "million points"),
            (lambda a, t: a["parts"][part("pebbles")].update(count=90000), "too many"),
            (lambda a, t: a["parts"][part("air")].update(splash=90000), "too many"),
            (lambda a, t: t["materials"].update(wall="../x"), "unusable name"),
            (lambda a, t: t["light"].update(sunny=1), "unknown 'sunny'"),
            (lambda a, t: t["light"].update(cloud_material="/Game/x"), "of the engine"),
            (lambda a, t: t["look"]["wall"].update(Shiny=1), "unknown 'Shiny'"),
            (lambda a, t: a["parts"][0].update(crenel={"stone": 1}), "stone, gap and deep"),
            (lambda a, t: a["parts"][0].update(crenel={"stone": 1, "gap": .7, "deep": .9}), "either broken"),
            (lambda a, t: a["parts"].append({"part": "light", "at": [0, 0, 1]}), "'candela' is missing"),
            (lambda a, t: a["parts"][part("air")].update(what="hail"), "leaves, motes, snow or rain"),
            (lambda a, t: a["parts"][part("model")].update(lamp={"up": .3}), "up (metres above the foot) and candela"),
            (lambda a, t: a.update(views={}), "'views' needs"),
            (lambda a, t: a["views"].update({"a;b": a["views"]["hero"]}), "name of a view"),
        ):
            with self.subTest(text):
                self.mistake(change, text)

    def test_the_check_knows_what_the_importer_knows(self):
        code = (ROOT / "Adapters" / "Unreal" / "import_scene.py").read_text(encoding="utf-8")
        names = lambda v: set(re.findall(r'"(\w+)": ', re.search(rf"^{v} = (.+)$", code, re.M).group(1)))
        self.assertEqual(check.LIGHT, names("LIGHT"))
        self.assertEqual(check.LOOK, names("LOOK") | names("MOVE") | {"Wind", "Ripples", "layer"})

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
