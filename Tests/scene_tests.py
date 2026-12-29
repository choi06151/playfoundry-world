"""Scene layouts: the sample of the format is sound, and mistakes are found before anything slow starts. python Tests/scene_tests.py"""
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

SAMPLE = ROOT / "Templates" / "SceneFormat" / "Scenes" / "every_part.json"


class Scenes(unittest.TestCase):
    def setUp(self):
        self.layout, self.theme = [json.loads(f.read_text(encoding="utf-8")) for f in (SAMPLE, SAMPLE.parents[1] / "Themes" / SAMPLE.name)]

    def test_the_sample_is_sound_and_shows_every_part(self):
        check.load(SAMPLE)
        self.assertEqual({p["part"] for p in self.layout["parts"]}, set(check.NEEDS))

    def test_no_finished_place_is_shipped(self):
        """World Studio holds the way to make places. The places belong to the game projects."""
        found = [f for f in (ROOT / "Templates").rglob("*.json") if json.loads(f.read_text(encoding="utf-8-sig")).get("format") == "worldstudio.layout"]
        self.assertEqual(found, [SAMPLE])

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
            (lambda a, t: a["parts"][part("wall")].update(age="ancient"), "'age' must be one of"),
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
            (lambda a, t: a["parts"][part("wall")].update(dress={"every": 1}), "'dress' may have"),
            (lambda a, t: a["parts"][part("wall")].update(dress={"evry": 4}), "'dress' may have"),
            (lambda a, t: a["parts"].append({"part": "buttress", "at": [0, 0], "face": [0, 0], "height": 4, "age": "stone"}), "stands out to"),
            (lambda a, t: a["parts"].append({"part": "band", "from": [0, 0], "to": [4, 0], "z": 3}), "'age' must be"),
        ):
            with self.subTest(text):
                self.mistake(change, text)

    def test_short_parts_become_simple_ones(self):
        wall = {"part": "wall", "from": [10, 5], "to": [-10, 5], "height": 6, "age": "stone", "openings": [{"at": 10, "half": 1, "sill": 0, "spring": 2.5}], "dress": {"every": 4}}
        layout = {**self.layout, "parts": [wall, {"part": "column", "at": [0, 0], "height": 4, "age": "stone"}]}
        parts = check.expand(layout)["parts"]
        self.assertEqual([p["part"] for p in parts[:2]], ["wall", "column"])                # what was written keeps its place
        self.assertFalse({p["part"] for p in parts} - {"wall", "column", "plinth"} or any("dress" in p for p in parts))
        fronts = [p for p in parts[2:] if p["part"] == "wall" and p["from"][1] == p["to"][1]]
        self.assertEqual(len(fronts), 4)                                                       # two on each side of the door
        for p in fronts:
            self.assertAlmostEqual(p["from"][1], 4.35)                                         # in front of the wall, seen from the same side
            self.assertGreater(p["from"][0], p["to"][0])
            self.assertGreater(abs(p["from"][0] + p["to"][0]) / 2, 1.75)                       # and none in the door
        self.assertIn("dress", layout["parts"][0])                                             # the layout itself is not changed

    def test_a_slanted_course_is_turned(self):
        block = check._band({"from": [0, 0], "to": [3, 3], "z": 2, "age": "stone"})[0]
        self.assertEqual(block["turn"], 45)
        self.assertNotIn("turn", check._band({"from": [0, 3], "to": [0, 0], "z": 2, "age": "stone"})[0])

    def yard(self):
        """A small court in the rain that follows every rule of SCENES.md. Only for this test: not a place to start from."""
        n, wall = 8, lambda a, b, **k: {"part": "wall", "from": a, "to": b, "height": 6, "age": "stone", "dress": {"every": 4}, **k}
        lamp = {"up": .3, "candela": 1500, "color": [1.0, .56, .24]}
        parts = [wall([n, n], [-n, n], openings=[{"at": 8, "half": 1, "sill": 0, "spring": 2.6}]), wall([-n, n], [-n, -n]), wall([-n, -n], [n, -n]), wall([n, -n], [n, n]), {"part": "floor", "x": [-n, n], "y": [-n, n], "age": "stone"},
                 *({"part": "model", "name": m, "at": [x, y, 0], "scale": 1, **({"lamp": lamp} if i == 0 else {})} for i, (m, x, y) in enumerate((("a", 1, 6), ("b", -2.6, -3), ("c", 3, 0), ("d", -4, 2), ("e", 5, 5), ("f", 4, -4)))),
                 {"part": "air", "what": "rain", "count": 900, "splash": 300, "x": [-n, n], "y": [-n, n], "z": [1, 7], "scale": [.3, .6]}, {"part": "mist", "at": [0, 0, 1], "size": [9, 9, 2], "density": .02}]
        layout = {**self.layout, "sun": {"toward": [1, 0, 1], "lux": 1900}, "start": [0, -5, 0], "views": {"hero": {"at": [-1, -6.5, 1.3], "to": [0, 8, 3], "fov": 70}}, "age": {"stone": {}}, "parts": parts}
        light = {"exposure": -6.8, "fog": .022, "focus": 11, "aperture": 2.8, "grain": .2, "bloom": .7, "vignette": .6, "shadows": [.93, 1, 1.1], "highlights": [1.05, 1, .94], "local_contrast": .85}
        return layout, {**self.theme, "models": {"all": list("abcdef")}, "look": {"wall": {"Stain": 1}, "floor": {"Damp": .6}}, "light": light}

    def test_advice_names_what_is_missing(self):
        layout, theme = self.yard()
        self.assertEqual(check.problems(layout, theme), [])
        self.assertEqual(check.advice(layout, theme), [])
        for change, text in (
            (lambda a, t: a["parts"].append({"part": "wall", "from": [6, 0], "to": [-6, 0], "height": 5, "age": "stone"}), "look like a box"),
            (lambda a, t: a.update(parts=[p for p in a["parts"] if p["part"] != "light" and "lamp" not in p]), "no warm light"),
            (lambda a, t: a["views"]["hero"].update(at=[-1, -6.5, 6]), "main camera"),
            (lambda a, t: a.update(parts=[p for p in a["parts"] if p["part"] != "wall"]), "nothing closes the view"),
            (lambda a, t: t["light"].update(fog=.09), "is thick"),
            (lambda a, t: t["light"].update(exposure=-9.5), "does not fit 1900 lux"),
            (lambda a, t: t["light"].pop("focus"), "says nothing about focus"),
            (lambda a, t: t["look"]["wall"].pop("Stain"), "no Stain"),
            (lambda a, t: t["look"]["floor"].pop("Damp"), "it rains"),
            (lambda a, t: a.update(parts=[p for p in a["parts"] if p["part"] != "air"]), "too little moves"),
        ):
            with self.subTest(text):
                a, t = copy.deepcopy(layout), copy.deepcopy(theme)
                change(a, t)
                found = check.advice(a, t)
                self.assertTrue(any(text in x for x in found), found)

    def test_the_check_knows_what_the_importer_knows(self):
        code = (ROOT / "Adapters" / "Unreal" / "import_scene.py").read_text(encoding="utf-8")
        names = lambda v: set(re.findall(r'"(\w+)": ', re.search(rf"^{v} = (.+)$", code, re.M).group(1)))
        self.assertEqual(check.LIGHT, names("LIGHT"))
        self.assertEqual(check.LOOK, names("LOOK") | names("MOVE") | {"Wind", "Ripples", "layer"})

    def test_a_layout_uses_the_theme_beside_it(self):
        with tempfile.TemporaryDirectory() as d:
            f = Path(d) / "Levels" / "mine.json"
            f.parent.mkdir()
            f.write_text(json.dumps(self.layout), encoding="utf-8")
            with self.assertRaises(ValueError):
                check.theme_file(f, self.layout)
            theme = Path(d) / "Themes" / f"{self.layout['theme']}.json"
            theme.parent.mkdir()
            theme.write_text("{}", encoding="utf-8")
            self.assertTrue(check.theme_file(f, self.layout).samefile(theme))
            with self.assertRaises(ValueError):
                check.theme_file(f, {"theme": "../../secret"})
            with self.assertRaises(ValueError):
                check.theme_file(f, {"theme": "nowhere"})


if __name__ == "__main__":
    unittest.main()
