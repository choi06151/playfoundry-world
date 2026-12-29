"""Finds mistakes in a scene layout before anything slow starts. Plain Python, no packages; used by scans.py and Adapters/Blender/scan_scene.py.

python Adapters/Assets/scene_check.py Templates/Scenes/chapel_shrine.json"""
import json
import math
import re
import sys
from pathlib import Path

HOME = Path(__file__).resolve().parents[2] / "Templates"
AGED = {"wall", "floor", "step", "plinth", "column", "rubble", "pebbles"}
NEEDS = {                                                      # keys that every part of a kind must have
    "wall": ("from", "to", "height"), "floor": ("x", "y"), "step": ("x", "y", "z"), "plinth": ("at", "z", "size"), "column": ("at", "height"),
    "model": ("name", "at", "scale"), "rubble": ("from", "spread", "height", "count"), "scatter": ("names", "count", "x", "y", "scale"), "pebbles": ("count", "x", "y"), "candles": ("at", "radius", "count"),
    "ivy": ("at", "face", "stems", "spread", "length"), "grass": ("count", "x", "y"), "banner": ("at", "along", "width", "length"), "water": ("x", "y"), "air": ("what", "count", "x", "y", "z", "scale"), "mist": ("at", "size", "density"), "light": ("at", "candela"),
}
ROLES = {"wall": ("wall", "core", "trim"), "column": ("trim",), "step": ("trim", "floor"), "plinth": ("trim",), "ivy": ("ivy",), "banner": ("cloth",)}          # materials of the theme that a kind uses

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
        if kind == "wall" and p.get("from") == p.get("to"):
            out.append(f"{at}: has no length")
    return out


def load(layout_file: Path) -> tuple[dict, dict]:
    """The layout and its theme, or ValueError with every mistake."""
    layout = json.loads(layout_file.read_text(encoding="utf-8"))
    if layout.get("format") != "worldstudio.layout":
        raise ValueError(f"not a scene layout (format={layout.get('format')})")
    theme = json.loads(theme_file(layout_file, layout).read_text(encoding="utf-8"))
    if bad := problems(layout, theme):
        raise ValueError("; ".join(bad))
    return layout, theme


if __name__ == "__main__":
    try:
        load(Path(sys.argv[1]))
    except ValueError as e:
        raise SystemExit(f"MISFIT {e}") from None
    print("ok")
