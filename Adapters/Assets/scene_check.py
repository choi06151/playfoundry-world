"""Finds mistakes in a scene layout before anything slow starts, and says what will keep a sound layout from looking good. Plain Python, no packages; used by scans.py and Adapters/Blender/scan_scene.py.

python Adapters/Assets/scene_check.py Templates/Scenes/chapel_shrine.json"""
import json
import math
import re
import sys
from pathlib import Path

HOME = Path(__file__).resolve().parents[2] / "Templates"
AGED = {"wall", "floor", "step", "plinth", "column", "rubble", "pebbles", "buttress", "band"}
NEEDS = {                                                      # keys that every part of a kind must have
    "wall": ("from", "to", "height"), "floor": ("x", "y"), "step": ("x", "y", "z"), "plinth": ("at", "z", "size"), "column": ("at", "height"),
    "model": ("name", "at", "scale"), "rubble": ("from", "spread", "height", "count"), "scatter": ("names", "count", "x", "y", "scale"), "pebbles": ("count", "x", "y"), "candles": ("at", "radius", "count"),
    "ivy": ("at", "face", "stems", "spread", "length"), "grass": ("count", "x", "y"), "banner": ("at", "along", "width", "length"), "water": ("x", "y"), "air": ("what", "count", "x", "y", "z", "scale"), "mist": ("at", "size", "density"), "light": ("at", "candela"),
    "buttress": ("at", "face", "height"), "band": ("from", "to", "z"),          # short ways to write several of the above: expand()
}
ROLES = {"wall": ("wall", "core", "trim"), "column": ("trim",), "step": ("trim", "floor"), "plinth": ("trim",), "buttress": ("wall", "core", "trim"), "band": ("trim",), "ivy": ("ivy",), "banner": ("cloth",)}          # materials of the theme that a kind uses

LOOK = {"Tint", "Saturation", "RoughScale", "NormalScale", "Growth", "Settled", "Wet", "Damp", "Stain", "Dirt", "Dust", "Macro", "Sway", "Flutter", "Wave", "Wind", "Ripples", "layer"}          # what import_scene.py understands
LIGHT = {"sky", "sky_brightness", "fog", "fog_falloff", "cloud_material", "sky_colour", "shafts", "exposure", "bloom", "vignette", "temperature", "saturation", "contrast", "wind", "clouds", "ripples", "volumetric_clouds", "focus", "aperture", "grain", "fringe", "flare", "shadows", "highlights", "local_contrast"}
MOST = {"points": 3_000_000, "count": 20_000}                  # more points in one part, or more things in one scene, take too much memory and time


def points(p: dict) -> float:
    """Points of the grid that a part is made of."""
    try:
        if p["part"] == "wall":
            return math.dist(p["from"], p["to"]) * p["height"] / p.get("step", .014) ** 2
        if p["part"] in ("floor", "step"):
            return (p["x"][1] - p["x"][0]) * (p["y"][1] - p["y"][0]) / p.get("step", .016) ** 2
    except (KeyError, TypeError, ZeroDivisionError, IndexError):
        pass
    return 0


def _wall(p: dict) -> tuple[float, tuple, tuple]:
    """Length, direction and the side it is seen from (left of the direction)."""
    (ax, ay), (bx, by) = p["from"], p["to"]
    n = math.dist(p["from"], p["to"])
    t = ((bx - ax) / n, (by - ay) / n)
    return n, t, (-t[1], t[0])


def _block(at, t, size, z, age) -> dict:
    """A plinth whose first side lies along t. Along an axis it needs no turn."""
    turn = round(math.degrees(math.atan2(t[1], t[0])) % 180, 2)
    if turn == 90:
        size, turn = (size[1], size[0], size[2]), 0
    return {"part": "plinth", "at": [round(v, 4) for v in at], "z": round(z, 3), "size": [round(v, 4) for v in size], "age": age, **({"turn": turn} if turn % 180 else {})}


def _buttress(p: dict) -> list[dict]:
    """A pier that carries a wall: three narrow walls and a cap; with `upper` a slimmer one on top."""
    n = math.hypot(*p["face"])
    n = (p["face"][0] / n, p["face"][1] / n)
    t, into, out = (n[1], -n[0]), .4, []
    for wide, deep, high in [(p.get("width", 1.0), p.get("out", .65), p["height"]), *([(p.get("width", 1.0) * .72, p.get("out", .65) * .6, p["upper"])] if p.get("upper") else [])]:
        q = lambda along, off: [round(p["at"][i] + t[i] * along + n[i] * off, 4) for i in (0, 1)]
        for a, b in ((q(-wide / 2, deep), q(wide / 2, deep)), (q(wide / 2, deep), q(wide / 2, -into)), (q(-wide / 2, -into), q(-wide / 2, deep))):
            out.append({"part": "wall", "from": a, "to": b, "height": high, "age": p["age"], "step": p.get("step", .018)})
        out.append(_block(q(0, (deep - into) / 2), t, (wide + .12, deep + into + .12, .5), high - .08, p["age"]))
    return out


def _band(p: dict) -> list[dict]:
    """A moulded course of stone along a wall, on corbels when their distance is given."""
    n, t, face = _wall(p)
    reach, high = p.get("size", (.3, .5))
    q = lambda along, off: [p["from"][i] + t[i] * along + face[i] * off for i in (0, 1)]
    out = [_block(q(n / 2, (reach - .3) / 2), t, (n, reach + .3, high), p["z"], p["age"])]
    if p.get("corbels"):
        k = max(1, round(n / p["corbels"]))
        out += [_block(q(n * (i + .5) / k, (reach - .34) / 2), t, (.34, reach + .26, .6), p["z"] - .58, p["age"]) for i in range(k)]
    return out


def _spans(p: dict, low: float, high: float) -> list[tuple[float, float]]:
    """The pieces of a wall that have neither a hole nor a gap between two heights."""
    n = _wall(p)[0]
    holes = [(o["at"] - o["half"] - .25, o["at"] + o["half"] + .25) for o in p.get("openings", ()) if o["sill"] - .2 < high and o["spring"] + 2 * o["half"] > low]
    if (b := p.get("break")) and high > b["low"] - .5:
        holes.append((b["at"] - 1.6 * b["width"], b["at"] + 1.6 * b["width"]))
    out, a = [], 0.0
    for x, y in sorted(holes):
        out.append((a, x))
        a = max(a, y)
    return [(x, y) for x, y in (*out, (a, n)) if y - x > .8]


def _dress(p: dict) -> list[dict]:
    """What makes a wall more than a box: buttresses between its openings and a course of stone under its top."""
    d, (n, t, face), top = p["dress"], _wall(p), p["height"]
    every, bands = d.get("every", 4.5), d.get("bands", [round(top - (p["crenel"]["deep"] + .6 if "crenel" in p else top * .2), 2)])
    q = lambda u: [round(p["from"][i] + t[i] * u, 4) for i in (0, 1)]
    high, out = d.get("height", round(top * (.55 if top > 8 else .7), 2)), []
    upper = {"upper": round(min([top * .85, *[b - .5 for b in bands]]), 2)} if top > 8 and min([top, *bands]) - high > 2 else {}
    for a, b in _spans(p, 0, upper.get("upper", high)):
        k = math.ceil((b - a) / every) - 1 if every else 0
        out += [{"part": "buttress", "at": q(a + (b - a) * (i + 1) / (k + 1)), "face": list(face), "width": d.get("width", 1.0), "out": d.get("out", .65), "height": high, **upper, "age": p["age"]} for i in range(k)]
    for z in bands:
        out += [{"part": "band", "from": q(a), "to": q(b), "z": z, "corbels": d.get("corbels", .95), "age": p["age"]} for a, b in _spans(p, z - .6, z + .5)]
    return out


def expand(layout: dict) -> dict:
    """The same layout in simple parts only. What `dress` adds comes last: the look of a broken wall depends on its place in the list."""
    simple, late = [], []
    for p in layout["parts"]:
        simple += _buttress(p) if p["part"] == "buttress" else _band(p) if p["part"] == "band" else [{k: v for k, v in p.items() if k != "dress"}]
        for x in _dress(p) if p.get("dress") else ():
            late += _buttress(x) if x["part"] == "buttress" else _band(x)
    return {**layout, "parts": simple + late}


def theme_file(layout_file: Path, layout: dict) -> Path:
    """Next to the layout (../Themes), or among the themes of World Studio."""
    name = str(layout.get("theme", ""))
    if not name or not all(c.isalnum() or c in "_-" for c in name):
        raise ValueError(f"unusable theme name: {name!r}")
    for f in (layout_file.resolve().parents[1] / "Themes" / f"{name}.json", HOME / "Themes" / f"{name}.json"):
        if f.is_file():
            return f
    raise ValueError(f"no theme '{name}'. Known: {', '.join(sorted(x.stem for x in (HOME / 'Themes').glob('*.json')))}")


def problems(layout: dict, theme: dict) -> list[str]:
    out = []
    if layout.get("format") != "worldstudio.layout" or str(layout.get("format_version", "")).split(".")[0] != "1":
        return [f"not a scene layout (format={layout.get('format')})"]
    out += [f"'{k}' is missing" for k in ("name", "seed", "sun", "start", "views", "age", "parts") if k not in layout]
    if out:
        return out
    if not str(layout["name"]).replace("_", "").isalnum() or not str(layout["name"]).isascii():
        out.append("'name' may only have letters, digits and _")
    roles, models = theme.get("materials", {}), {m for group in theme.get("models", {}).values() for m in group}
    out += [f"the theme has no material '{r}'" for r in ("moss", "soil", "wall", "trim", "core") if r not in roles]          # every scene has growth and fallen stones
    wrong = [str(m) for m in (*roles.values(), *models) if not re.fullmatch(r"[A-Za-z0-9_]+|ambientcg:[A-Za-z0-9]+", str(m))]
    out += [f"unusable name of a scan: {m!r}" for m in wrong]
    out += [f"theme.look.{r}: unknown '{k}'. Known: {', '.join(sorted(LOOK))}" for r, v in theme.get("look", {}).items() for k in v if k not in LOOK]
    out += [f"theme.light: unknown '{k}'. Known: {', '.join(sorted(LIGHT))}" for k in theme.get("light", {}) if k not in LIGHT]
    if not str(theme.get("light", {}).get("cloud_material", "/Engine/")).startswith("/Engine/"):
        out.append("theme.light.cloud_material must be a material of the engine (/Engine/...)")
    if not layout["views"] or any(not {"at", "to", "fov"} <= set(v) for v in layout["views"].values()):
        out.append("'views' needs at least one camera with at, to and fov")
    out += [f"unusable name of a view: {n!r}" for n in layout["views"] if not re.fullmatch(r"[A-Za-z0-9_]+", n)]
    if (n := sum(p.get(k, 0) for p in layout["parts"] for k in ("count", "splash") if isinstance(p.get(k, 0), (int, float)))) > MOST["count"]:
        out.append(f"{n} scattered things are too many, {MOST['count']} at most")
    for i, p in enumerate(layout["parts"]):
        kind = p.get("part")
        at = f"parts[{i}] ({kind})"
        if kind not in NEEDS:
            out.append(f"{at}: unknown part. Known: {', '.join(NEEDS)}")
            continue
        out += [f"{at}: '{k}' is missing" for k in NEEDS[kind] if k not in p]
        if kind in AGED and p.get("age") not in layout["age"]:
            out.append(f"{at}: 'age' must be one of {', '.join(layout['age'])}")
        used = [*ROLES.get(kind, ()), *([p.get("role", "floor")] if kind == "floor" else []), *(["leaves"] if p.get("what") == "leaves" else [])]
        out += [f"{at}: the theme has no material '{r}'" for r in used if r not in roles]
        named = [p["name"]] if kind == "model" and "name" in p else p.get("names", []) if kind == "scatter" else p.get("rocks", []) if kind == "rubble" else []
        out += [f"{at}: the theme does not list the model '{m}'" for m in named if m not in models]
        for k in ("x", "y", "z"):
            if isinstance(v := p.get(k), list) and not v[0] < v[1]:
                out.append(f"{at}: '{k}' must go from small to large")
        if kind == "water" and not {"z", "fill"} & set(p):
            out.append(f"{at}: needs 'z' (height) or 'fill' (share of the ground under water)")
        if kind == "air" and p.get("what") not in ("leaves", "motes", "snow", "rain"):
            out.append(f"{at}: 'what' is leaves, motes, snow or rain")
        if p.get("what") == "leaves" and "cells" not in p:
            out.append(f"{at}: 'cells' is missing (columns and rows of the sheet of leaves)")
        if (n := points(p)) > MOST["points"]:
            out.append(f"{at}: {n / 1e6:.1f} million points are too many, {MOST['points'] / 1e6:g} at most: raise 'step'")
        if "lamp" in p and not (isinstance(p["lamp"], dict) and {"up", "candela"} <= set(p["lamp"])):
            out.append(f"{at}: 'lamp' needs up (metres above the foot) and candela")
        if kind == "wall" and "crenel" in p:
            if not isinstance(c := p["crenel"], dict) or not all(isinstance(c.get(k), (int, float)) and c[k] > 0 for k in ("stone", "gap", "deep")):
                out.append(f"{at}: 'crenel' needs stone, gap and deep in metres")
            elif "break" in p:
                out.append(f"{at}: a wall is either broken ('break') or crowned ('crenel'): use two walls")
        if kind == "wall" and "dress" in p and (not isinstance(d := p["dress"], dict) or set(d) - {"every", "bands", "corbels", "width", "out", "height"} or 0 < d.get("every", 4.5) < 2):
            out.append(f"{at}: 'dress' may have every (2 metres or more between buttresses, 0 for none), bands (list of heights), corbels, width, out and height")
        if kind == "buttress" and not any(p.get("face", [1])):
            out.append(f"{at}: 'face' is the direction it stands out to, such as [0, -1]")
        if kind in ("wall", "band") and p.get("from") == p.get("to"):
            out.append(f"{at}: has no length")
    return out


def _crosses(a, b, c, d) -> bool:
    side = lambda p, q, r: (q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0])
    return side(a, b, c) * side(a, b, d) < 0 and side(c, d, a) * side(c, d, b) < 0


def _bare(layout: dict) -> list[str]:
    """Walls that a player sees and that have nothing on more than 6 m: they look like boxes."""
    parts, out = layout["parts"], []
    walls = [p for p in parts if p["part"] == "wall"]
    eyes = [layout["start"][:2], *[v["at"][:2] for v in layout["views"].values()]]
    for p in walls:
        n, t, face = _wall(p)
        if n <= 6 or p["height"] < 3 or p.get("step", .014) >= .045:          # a coarse wall is a backing or far away
            continue
        taken = [(o["at"] - o["half"], o["at"] + o["half"]) for o in p.get("openings", ())]
        if b := p.get("break"):
            taken.append((b["at"] - b["width"], b["at"] + b["width"]))
        for q in parts:
            if q is p or q.get("far") or q["part"] == "plinth" and max(q["size"][:2]) > 2.5:
                continue
            for at in [q[k] for k in ("at", "from", "to") if isinstance(q.get(k), list) and q["part"] not in ("mist", "light")]:
                u, off = ((at[0] - p["from"][0]) * v[0] + (at[1] - p["from"][1]) * v[1] for v in (t, face))
                wide = q["spread"][0] if q["part"] == "rubble" else .5
                if -.5 <= off <= 1.6 + (wide if q["part"] == "rubble" else 0) and -.5 < u < n + .5:
                    taken.append((u - wide, u + wide))
        a, gap = 0.0, (0.0, 0.0)
        for x, y in (*sorted(taken), (n, n)):
            gap = max(gap, (x - a, a), key=lambda g: g[0])
            a = max(a, y)
        mid = [p["from"][i] + t[i] * (gap[1] + gap[0] / 2) + face[i] * .1 for i in (0, 1)]
        seen = any((e[0] - mid[0]) * face[0] + (e[1] - mid[1]) * face[1] > 0 and not any(_crosses(e, mid, w["from"], w["to"]) for w in walls if w is not p and w["height"] > 3 and "openings" not in w and "break" not in w) for e in eyes)
        if gap[0] > 6 and seen:
            out.append(f"the wall from {p['from']} to {p['to']} is bare for {gap[0]:.0f} m and will look like a box: give it 'dress', openings, columns, ivy or a banner")
    return out


def advice(layout: dict, theme: dict) -> list[str]:
    """What a sound layout still lacks to look good, learned from scenes that were built and judged (SCENES.md). Not mistakes: a reason to do otherwise is enough."""
    layout, light, look = expand(layout), theme.get("light", {}), theme.get("look", {})
    parts, out = layout["parts"], _bare(layout)
    kinds = {p["part"] for p in parts}
    hero = layout["views"].get("hero") or next(iter(layout["views"].values()))
    at, way = hero["at"], math.atan2(hero["to"][1] - hero["at"][1], hero["to"][0] - hero["at"][0])
    off = lambda p, eye=at, way=way: abs((math.degrees(math.atan2(p[1] - eye[1], p[0] - eye[0]) - way) + 180) % 360 - 180)
    lamps = [(p["at"], c.get("color", (1, .5, .2))) for p in parts for c in [p.get("lamp") if p["part"] == "model" else p if p["part"] in ("light", "candles") else None] if c]
    if not any(c[0] > 1.3 * c[2] and off(p) < hero["fov"] / 2 for p, c in lamps):
        out.append("no warm light in the main view: the eye needs one place that is brighter and warmer than the rest (lamp, light or candles at the subject)")
    if at[2] - layout["start"][2] > 2.2:
        out.append(f"the main camera is {at[2] - layout['start'][2]:.1f} m above the ground: at 1 to 1.7 m the place looks larger")
    near = [p for p in parts if not p.get("far") and p["part"] in ("model", "plinth", "column", "rubble", "candles", "ivy", "banner", "wall")]
    if not any(1 < math.dist(q[:2], at[:2]) < 8 and off(q) < hero["fov"] / 2 + 5 for p in near for q in [p[k] for k in ("at", "from", "to") if k in p and not (k == "to" and p["part"] != "wall")]):
        out.append("nothing stands within 8 m in the main view: a lantern, a statue or fallen stones at one side give depth")
    start, far = layout["start"], [p["at"] for p in parts if p.get("far")]
    walls = [p for p in parts if p["part"] == "wall"]
    open_to = [d for d in range(0, 360, 45) for a in [math.radians(d)] if not any(_crosses(start[:2], (start[0] + 300 * math.cos(a), start[1] + 300 * math.sin(a)), w["from"], w["to"]) for w in walls) and not any(off(m, start, a) < 32 for m in far)]
    if open_to:
        out.append(f"from the start nothing closes the view towards {', '.join(f'{d} degrees' for d in open_to)} (0 is +x, 90 is +y): put walls or far models there, or the end of the world shows")
    if (fog := light.get("fog", 0)) > .04:
        out.append(f"fog {fog} is thick: dark places turn grey and depth is lost; .02 to .035 worked, and 'mist' makes it thick in one place")
    lux, want = layout["sun"].get("lux", 0), None
    if lux > 0 and "exposure" in light and abs(light["exposure"] - (want := -6.8 - .8 * math.log2(lux / 1900))) > 1.2:
        out.append(f"exposure {light['exposure']} does not fit {lux} lux: about {want:.1f} follows from the light table of SCENES.md")
    if lost := [k for k in ("focus", "aperture", "grain", "bloom", "vignette", "shadows", "highlights", "local_contrast") if k not in light]:
        out.append(f"theme.light says nothing about {', '.join(lost)}: without them the picture looks like an editor, not like a film; take the camera values of SCENES.md")
    if any(_wall(p)[0] > 5 and p.get("step", .014) < .045 for p in walls) and not look.get("wall", {}).get("Stain"):
        out.append("theme.look.wall has no Stain: large walls stay one flat colour; 1 is right for old stone")
    sky = {p["what"] for p in parts if p["part"] == "air"}
    if "rain" in sky and not (look.get("floor", {}).get("Damp") and any(p.get("splash") for p in parts)):
        out.append("it rains, but the floor has no Damp or the rain no splash")
    if "snow" in sky and not any(v.get("Settled") for v in look.values()):
        out.append("it snows, but nothing has Settled snow on it")
    if not (sky and (kinds & {"mist", "water", "grass"} or any(v.get("Sway") or v.get("Wave") for v in look.values()))):
        out.append("too little moves: add air (leaves, motes, snow or rain) and mist, water, or Sway on plants")
    if (k := len({n for p in parts for n in ([p["name"]] if p["part"] == "model" else p.get("names", []))})) < 6:
        out.append(f"only {k} different models: a place that was lived in needs six or more, with a reason why each is there")
    return out


def load(layout_file: Path) -> tuple[dict, dict]:
    """The layout in simple parts and its theme, or ValueError with every mistake."""
    layout = json.loads(layout_file.read_text(encoding="utf-8"))
    if layout.get("format") != "worldstudio.layout":
        raise ValueError(f"not a scene layout (format={layout.get('format')})")
    theme = json.loads(theme_file(layout_file, layout).read_text(encoding="utf-8"))
    if bad := problems(layout, theme):
        raise ValueError("; ".join(bad))
    return expand(layout), theme


if __name__ == "__main__":
    try:
        found = advice(*load(Path(sys.argv[1])))
    except ValueError as e:
        raise SystemExit(f"MISFIT {e}") from None
    print("\n".join(["ok", *(f"ADVICE {x}" for x in found)]))
