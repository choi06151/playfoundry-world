"""Finds mistakes in a scene layout before anything slow starts. Plain Python, no packages; used by scans.py and Adapters/Blender/scan_scene.py.

python Adapters/Assets/scene_check.py Templates/Scenes/chapel_shrine.json"""
import json
import sys
from pathlib import Path

HOME = Path(__file__).resolve().parents[2] / "Templates"
AGED = {"wall", "floor", "step", "plinth", "column", "rubble", "pebbles"}
NEEDS = {                                                      # keys that every part of a kind must have
    "wall": ("from", "to", "height"), "floor": ("x", "y"), "step": ("x", "y", "z"), "plinth": ("at", "z", "size"), "column": ("at", "height"),
    "model": ("name", "at", "scale"), "rubble": ("from", "spread", "height", "count"), "scatter": ("names", "count", "x", "y", "scale"), "pebbles": ("count", "x", "y"), "candles": ("at", "radius", "count"),
    "ivy": ("at", "face", "stems", "spread", "length"), "grass": ("count", "x", "y"), "banner": ("at", "along", "width", "length"), "water": ("x", "y"), "air": ("what", "count", "x", "y", "z", "scale"), "mist": ("at", "size", "density"),
}
ROLES = {"wall": ("wall", "core", "trim"), "column": ("trim",), "step": ("trim", "floor"), "plinth": ("trim",), "ivy": ("ivy",), "banner": ("cloth",)}          # materials of the theme that a kind uses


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
        if kind == "air" and p.get("what") not in ("leaves", "motes"):
            out.append(f"{at}: 'what' is leaves or motes")
        if p.get("what") == "leaves" and "cells" not in p:
            out.append(f"{at}: 'cells' is missing (columns and rows of the sheet of leaves)")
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
