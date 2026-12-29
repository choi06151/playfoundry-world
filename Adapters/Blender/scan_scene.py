"""Layout + theme + scans -> meshes and scene.json for Adapters/Unreal/import_scene.py. Blender 5.x.

blender -b --factory-startup --python-exit-code 1 -P Adapters/Blender/scan_scene.py -- Templates/Scenes/chapel_shrine.json Workspace/Scans <output folder> [detail 1]
detail 2 halves the mesh spacing work: quicker, for trying out a layout. Another place is another layout file, another look another theme file."""
import json
import math
import shutil
import struct
import sys
import time
from pathlib import Path

import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Assets"))
import scan_kit as K                                           # noqa: E402
import scene_check                                             # noqa: E402

SWAP = np.array([[0, 1, 0], [1, 0, 0], [0, 0, 1]], float)       # Blender (x, y, z) is Unreal (y, x, z)
LIGHTS, MIST = [], []


# --- parts of a layout ------------------------------------------------------------------------------------------------

def breaking(b, seed):
    """Where a wall broke: high away from the gap, low in it, in steps of a course of stones."""
    def top(u):
        t = K.ramp(np.abs(u - b["at"]), b["width"] * .35, b["width"] * 1.6)
        h = b["low"] + (b["high"] - b["low"]) * t
        n = K.noise(np.stack([u * .9, u * 0, u * 0], -1), 3, seed)
        h = h + (n - .5) * 1.6
        course = np.floor(h / .72 + (K.noise(np.stack([np.floor(u / .55), u * 0, u * 0], -1), 1, seed + 3) - .5)) * .72
        return .35 * h + .65 * course + (K.noise(np.stack([u * 7, u * 0, u * 0], -1), 3, seed + 5) - .5) * .16
    return top


def crenels(p):
    """The teeth on top of a fortress wall: stones as high as the wall, gaps `deep` below."""
    c = p["crenel"]
    return lambda u: p["height"] - c["deep"] * ((u + c["gap"] / 2) % (c["stone"] + c["gap"]) < c["gap"])


def slab(kit, p, age, d):
    """A step or plinth: a worn block with real joints, open below."""
    if p["part"] == "plinth":
        (sx, sy, h), (cx, cy), z0 = p["size"], p["at"], p["z"]
        x0, x1, y0, y1, z1 = cx - sx / 2, cx + sx / 2, cy - sy / 2, cy + sy / 2, z0 + h
        side = np.array([(.06, 0), (.06, .10), (.04, .13), (.0, .16), (-.02, .19), (-.02, h - .20), (.0, h - .17), (.05, h - .13), (.06, h - .10), (.06, h - .02), (.045, h), (-.35, h), (-sx / 2 * .99, h)])
    else:
        (x0, x1), (y0, y1), z1 = p["x"], p["y"], p["z"]
        z0 = -.1
        h = z1 - z0
        side = np.array([(-.02, 0), (-.02, h - .075), (.03, h - .06), (.045, h - .04), (.045, h - .015), (.03, h), (-.4, h), (-min(x1 - x0, y1 - y0) / 2 * .98, h)])
    q = K.dense(side, .012 * d)
    r = .03
    corners = [(x0 + r, y0 + r, math.pi), (x1 - r, y0 + r, 1.5 * math.pi), (x1 - r, y1 - r, 0), (x0 + r, y1 - r, .5 * math.pi)]
    ring, out = [], []
    for i, (x, y, a) in enumerate(corners):
        for t in np.linspace(a, a + math.pi / 2, 5):
            ring.append((x + r * math.cos(t), y + r * math.sin(t)))
            out.append((math.cos(t), math.sin(t)))
        nx, ny, na = corners[(i + 1) % 4]
        e, f = np.array(ring[-1]), np.array([nx + r * math.cos(na), ny + r * math.sin(na)])
        k = max(2, int(np.linalg.norm(f - e) / (.02 * d)))
        for t in np.arange(1, k) / k:
            ring.append(tuple(e + (f - e) * t))
            out.append(out[-1])
    ring.append(ring[0])
    out.append(out[0])
    ring, out = np.array(ring), np.array(out)
    run = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(ring, axis=0), axis=1))])
    c = np.array([(x0 + x1) / 2, (y0 + y1) / 2])
    half = np.array([(x1 - x0) / 2, (y1 - y0) / 2])
    P = np.zeros((len(q), len(ring), 3))
    for j, (o, z) in enumerate(q):
        s = 1 + np.maximum(o, -half * .98) / half if o < -.3 else 1          # a long block closes over its short side first
        P[j, :, :2] = c + (ring - c) * s if o < -.3 else ring + out * o
        P[j, :, 2] = z0 + z
    if turn := math.radians(p.get("turn", 0)):                 # only a plinth can stand askew
        P[..., :2] = c + (P[..., :2] - c) @ np.array([[math.cos(turn), math.sin(turn)], [-math.sin(turn), math.cos(turn)]])
    across = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))])
    if p["part"] == "plinth" or min(x1 - x0, y1 - y0) < 2.2:
        return [K.worn(kit, p["part"], "trim", P, run, across, age, .010, joint=.95, away=np.array([*c, z0 - 1]))]
    k = int(np.searchsorted(across, across[-1] - np.linalg.norm(q[-1] - q[-2]) * 1.0 - .36))     # rim carved, middle paved
    rim = K.worn(kit, "step", "trim", P[:k], run, across[:k], age, .010, joint=.95, away=np.array([*c, z0 - 1]))
    top = K.floor(kit, x0 + .30, x1 - .30, y0 + .30, y1 + .05, age, z=z1 - .012, sink=.02, step=.016 * d, depth=.03)
    return [rim, top]


def crown(p, top, rng, blocks, thick=.9):
    """Stones that still stick in the line where a wall broke: courses in place, a little loosened."""
    a, b = np.array(p["from"], float), np.array(p["to"], float)
    L = np.linalg.norm(b - a)
    t = (b - a) / L
    n, yaw = np.array([-t[1], t[0]]), math.atan2(t[1], t[0])
    u = np.linspace(0, L, int(L / .01))
    z = np.minimum(top(u), p["height"])
    s = np.concatenate([[0], np.cumsum(np.hypot(np.diff(u), np.diff(z)))])
    for k in np.arange(.06, s[-1], .19):
        x, h = np.interp(k, s, u), np.interp(k, s, z)
        for w in (.10, .30, .52, .76):
            if rng.uniform() < .14:
                continue
            m = blocks[rng.integers(len(blocks))]
            q = a + t * (x + rng.uniform(-.08, .08)) - n * (w * thick + rng.uniform(-.06, .06))
            K.put(m, (*q, h - rng.uniform(.04, .30)), (*rng.normal(0, .12, 2), yaw + rng.normal(0, .15) + math.pi * rng.integers(2)), float(rng.uniform(.40, .78)))
            if w < .4 or rng.uniform() < .5:                   # a second layer closes the gaps
                K.put(m, (*(q + t * rng.uniform(-.2, .2)), h - rng.uniform(.30, .60)), (*rng.normal(0, .2, 2), yaw + rng.normal(0, .3)), float(rng.uniform(.45, .8)))


def rubble(kit, p, age, rng, blocks, d):
    x, y = p["from"]
    out = []
    rocks = [m for n in p.get("rocks", []) for m in kit.model(n)]
    for i in range(p["count"]):
        a, r = rng.uniform(0, 2 * math.pi), math.sqrt(rng.uniform(0, 1))
        px, py = x + math.cos(a) * r * p["spread"][0], y + math.sin(a) * r * p["spread"][1]
        big = i < p["count"] * .16
        if rocks and rng.uniform() < .30:
            m = rocks[rng.integers(len(rocks))]
            s = float(rng.uniform(.35, .8) if big else rng.uniform(.12, .35)) / max(m["size"])
        else:
            m, s = blocks[rng.integers(len(blocks))], float(rng.uniform(.75, 1.2) if big else .14 + .5 * rng.uniform() ** 2)
        out.append(K.put(m, (px, py, .35 + rng.uniform(0, 1) * p["height"] * (1.1 - r * .7) + (0 if big else .4)), tuple(rng.uniform(0, 6.28, 3)), s, solid=max(m["size"] if "size" in m else (1, .5, .5)) * s > .3))
    return out


def ivy(kit, p, rng, dg):
    """Climbs a wall from its foot, or hangs from an edge when `hang` is given. Leaves lie on what the stem finds."""
    if "ivy" not in kit.used:
        kit.atlas("ivy")
    cells = p.get("cells", [3, 3])
    leaves = [bpy.data.meshes.get(f"ivy{i}") or K.leaf("ivy", i, cells, .105, name="ivy") for i in range(cells[0] * cells[1])]
    face, scene = np.array([*p["face"], 0.0]), bpy.context.scene
    t = np.array([-face[1], face[0], 0.0])
    stems, spots = [], []
    for s in range(p["stems"]):
        q, a, line = np.array(p["at"], float) + t * rng.normal(0, p["spread"]), rng.normal(0, .35), []
        for i in range(int(p["length"] * rng.uniform(.45, 1.1) / .045)):
            a = a * .96 + rng.normal(0, .16)
            q = q + (np.array([0, 0, -1.0]) + t * .25 * math.sin(i * .3 + s) if p.get("hang") else UPWARD * math.cos(a) + t * math.sin(a)) * .045
            ok, hit, n, _, _, _ = scene.ray_cast(dg, Vector(q + face * .8), Vector(-face), distance=1.7)
            if ok and not p.get("hang"):
                n = np.array(n) * (1 if np.array(n) @ face > 0 else -1)          # some walls are built facing the other way
                w = np.array(hit) + n * .012
            elif p.get("hang"):
                w, n = q + face * (.05 + .10 * math.sin(i * .21 + s)), face
            else:
                break
            if line and np.linalg.norm(w - line[-1]) > .30:
                break
            line.append(w)
            for _ in range(rng.poisson(p.get("dense", 1.5))):
                spots.append((w + t * rng.normal(0, .06) + n * rng.uniform(.005, .05), n))
        if len(line) > 5:
            stems.append(np.array(line))
    for line in stems:
        K.tube(line, float(rng.uniform(.004, .009)), "stem")
    for w, n in spots:
        z = n + rng.normal(0, .35, 3)
        z /= np.linalg.norm(z)
        x = np.array([0, 0, -1.0]) + t * rng.normal(0, .7) + n * .25
        x -= z * (x @ z)
        x /= np.linalg.norm(x)
        R = Matrix(np.stack([x, np.cross(z, x), z], -1).tolist())
        K.put(leaves[rng.choice(len(leaves), p=LEAF_ODDS) if len(leaves) == 9 else rng.integers(len(leaves))], w, R.to_euler(), float(rng.uniform(.45, 1.15)))


UPWARD, LEAF_ODDS = np.array([0, 0, 1.0]), [.02, .02, .13, .14, .13, .14, .14, .14, .14]          # two of the nine leaves are withered: rare


def card(kit, kind):
    """A square that the material turns to the camera: dust, a flake, a streak of rain."""
    kit.used[kind] = {"kind": kind}
    return bpy.data.meshes.get(kind) or K.build(kind, kind, [(-.5, 0, -.5), (.5, 0, -.5), (.5, 0, .5), (-.5, 0, .5)], np.array([(0, 1, 2, 3)]), [(0, 0), (1, 0), (1, 1), (0, 1)], normals=[(0, 0, 1)] * 4, link=False)


def lamps(kit, p):
    """A light of its own, for a lantern or a room behind a window. flame: how many times the flame of a candle."""
    if p.get("flame"):
        kit.used["flame"] = {"kind": "flame"}
        K.put(bpy.data.meshes.get("flame") or K.flame(), p["at"], (0, 0, 0), p["flame"])
    LIGHTS.append({"at": list(p["at"]), "candela": p["candela"], "color": p.get("color", [1.0, .52, .20]), "radius": p.get("radius", .1)})


def ground_hit(dg, x, y, z=6.0):
    ok, at, n, _, _, _ = bpy.context.scene.ray_cast(dg, Vector((x, y, z)), Vector((0, 0, -1)))
    return (at.copy(), n.copy()) if ok else (None, None)


def compose(layout, theme, scans, d):
    kit, rng = K.Scans(scans, theme), np.random.default_rng(layout["seed"])
    age = {k: K.Surface(**v, seed=i) for i, (k, v) in enumerate(layout["age"].items())}
    kit.used["stem"] = {"kind": "stem"}
    for i, (role, me) in enumerate((("wax", None), ("flame", None))):
        K.slot(role)
        kit.used[role] = {"kind": role}
    size = [(.95, .55, .5), (.7, .5, .45), (.55, .5, .5), (.85, .4, .3)]
    blocks = []
    for i in range(12):
        m = K.block(kit, f"block{i}", size[i % 4], i, age.get("fallen", K.Surface()), ("trim", "wall", "core", "wall")[i % 4])
        m["size"] = list(size[i % 4])
        blocks.append(m)
    fixed, loose, later, spent, since = [], [], [], {}, time.time()
    for i, p in enumerate(layout["parts"]):
        a, kind = age.get(p.get("age")), p["part"]
        if kind == "wall":
            top = breaking(p["break"], i) if "break" in p else None
            if top:
                crown(p, top, rng, blocks)
            crisp = "crenel" in p
            fixed += K.wall(kit, p["from"], p["to"], p["height"], a, openings=p.get("openings", ()), top=crenels(p) if crisp else top, step=p.get("step", .014) * d, crisp=crisp)
        elif kind == "floor":
            s = p.get("soil", 0)
            hole = (lambda X, Y, s=s: K.ramp(K.noise(np.stack([X * .55, Y * .55, X * 0], -1), 4, 33), 1 - s * .85, 1.12 - s * .85)) if s else None
            fixed.append(K.floor(kit, *p["x"], *p["y"], a, z=p.get("z", 0), sink=p.get("sink", .1), hole=hole, water=p.get("water"), role=p.get("role", "floor"), step=p.get("step", .016) * d, depth=p.get("depth", .045)))
        elif kind in ("step", "plinth"):
            fixed += slab(kit, p, a, d)
        elif kind == "column":
            fixed.append(K.column(kit, p["at"], p["height"], a, broken=p.get("broken")))
        elif kind == "rubble":
            loose += rubble(kit, p, a, rng, blocks, d)
        else:
            later.append(p)
        spent[kind], since = spent.get(kind, 0) + time.time() - since, time.time()
    for o in fixed:
        o["solid"] = True
    print(f"built {len(fixed)} parts", flush=True)
    if loose:
        bpy.context.view_layer.update()
        rest = K.resting(kit.folder, loose, fixed)
        if rest.exists():
            for o, m in zip(loose, np.load(rest)):
                o.matrix_world = Matrix(m.tolist())
        else:
            proxy = []
            for o in fixed:                                        # the simulation needs shapes, not millions of points
                q = o.copy()
                q.data = o.data.copy()
                bpy.context.scene.collection.objects.link(q)
                mod = q.modifiers.new("d", "DECIMATE")
                mod.ratio = min(1.0, 6000 / max(1, len(o.data.polygons)))
                me = bpy.data.meshes.new_from_object(q.evaluated_get(bpy.context.evaluated_depsgraph_get()))
                q.modifiers.clear()
                q.data = me
                proxy.append(q)
            K.settle(loose, proxy, 130)
            for q in proxy:
                bpy.data.objects.remove(q)
            np.save(rest, np.array([np.array(o.matrix_world) for o in loose]))
        bpy.context.view_layer.update()
        for o in [o for o in loose if o.matrix_world.translation.z < -1.5]:
            bpy.data.objects.remove(o)
        print(f"settled {len(loose)} stones", flush=True)
    spent["settle"], since = time.time() - since, time.time()
    bpy.context.view_layer.update()
    pebble = [K.block(kit, f"pebble{i}", (1, .7, .55), 40 + i, age.get("fallen", K.Surface()), "trim" if i % 2 else "core", n=12) for i in range(6)]
    for p in later:
        kind, dg, spot = p["part"], bpy.context.evaluated_depsgraph_get(), []         # all places are looked up before anything is put there: a new object would rebuild the whole scene
        if kind == "model":
            turn = [math.radians(x) for x in p["lay"]] if "lay" in p else (0, 0, math.radians(p.get("turn", 0)))
            foot = Vector(p["at"])
            if p.get("ground") and (h := ground_hit(dg, foot.x, foot.y, foot.z + 1.5)[0]):          # stands on what is there, `at` z above it
                foot.z += h.z
            if lamp := p.get("lamp"):
                lamps(kit, {**lamp, "at": [foot.x, foot.y, foot.z + lamp["up"]]})
            for m in kit.model(p["name"]):                     # a model of several pieces stays together
                K.put(m, foot + Euler(turn).to_matrix() @ (Vector(m["within"]) * p["scale"]), turn, p["scale"], solid="lay" not in p and not p.get("far"), lamp="lamp" in p)
        elif kind in ("scatter", "pebbles"):
            meshes = pebble if kind == "pebbles" else [m for n in p["names"] for m in kit.model(n)]
            for _ in range(p["count"] * 12):
                if len(spot) >= p["count"]:
                    break
                x, y = rng.uniform(*p["x"]), rng.uniform(*p["y"])
                near = min(x - p["x"][0], p["x"][1] - x) / p.get("edge", 1.6)
                if rng.uniform() > math.exp(-near) + .08:              # things gather along walls
                    continue
                at, up = ground_hit(dg, x, y, 3.2)
                if at is None or up.z < .75 or at.z > 1.6:
                    continue
                spot.append((at, up))
            for at, up in spot:
                q = Vector((0, 0, 1)).rotation_difference(up).to_matrix() @ Euler((0, 0, rng.uniform(0, 6.28))).to_matrix()
                s = float(rng.uniform(.015, .075) ** 1.0 if kind == "pebbles" else rng.uniform(*p["scale"]))
                K.put(meshes[rng.integers(len(meshes))], at - Vector((0, 0, .01 if kind == "pebbles" else .02)), q.to_euler() if kind != "pebbles" else tuple(rng.uniform(0, 6.28, 3)), s)
        elif kind == "ivy":
            ivy(kit, p, rng, dg)
        elif kind == "grass":
            tufts = [bpy.data.meshes.get(f"tuft{i}") or K.tuft(i) for i in range(6)]
            kit.used["grass"] = {"kind": "grass"}
            tries = [(rng.uniform(*p["x"]), rng.uniform(*p["y"])) for _ in range(p["count"] * 4)]
            grown = K.noise(np.array([(x * 1.1, y * 1.1, 7) for x, y in tries]), 3, 41)
            for (x, y), g in zip(tries, grown):
                near = min(x - p["x"][0], p["x"][1] - x, y - p["y"][0], p["y"][1] - y) / p.get("edge", 1e9)
                if g > .52 and len(spot) < p["count"] and rng.uniform() < math.exp(-near) + .05 and (h := ground_hit(dg, x, y, 3.2))[0] is not None and h[1].z > .6 and p.get("above", -9) < h[0].z < 1.2:
                    spot.append(h)
            for at, up in spot:
                K.put(tufts[rng.integers(6)], at - Vector((0, 0, .012)), (0, 0, rng.uniform(0, 6.28)), float(rng.uniform(*p.get("scale", [.45, 1.25]))))
        elif kind == "banner":
            K.banner(kit, p["at"], p["along"], p["width"], p["length"], p.get("seed", 0))
        elif kind == "water":
            (x0, x1), (y0, y1) = p["x"], p["y"]
            if "fill" in p:                                    # the share of the ground that stands under water
                low = [h.z for h, _ in (ground_hit(dg, rng.uniform(x0, x1), rng.uniform(y0, y1), .3) for _ in range(500)) if h is not None]
                p["z"] = float(np.percentile(low, p["fill"] * 100))
                print(f"water at {p['z']:.3f}, ground {min(low):.2f} to {max(low):.2f}", flush=True)
            K.build("water", "water", [(x0, y0, p["z"]), (x1, y0, p["z"]), (x1, y1, p["z"]), (x0, y1, p["z"])], np.array([(0, 1, 2, 3)]), [(x0, y0), (x1, y0), (x1, y1), (x0, y1)], normals=[(0, 0, 1)] * 4)
            kit.used["water"] = {"kind": "water"}
        elif kind == "air":
            if p["what"] == "leaves":
                kit.atlas("leaves")
                kit.used["leaves"]["kind"] = "drift"
                bits = [K.leaf("leaves", i, p["cells"], .11, bend=.45, name="drift") for i in range(p["cells"][0] * p["cells"][1])]
            else:
                bits = [card(kit, {"snow": "flake", "rain": "rain"}.get(p["what"], "mote"))]
                hits = [h for _ in range(p.get("splash", 0)) if (h := ground_hit(dg, rng.uniform(*p["x"]), rng.uniform(*p["y"]), p["z"][1])[0])]
                for at in hits:                                # drops that hit the ground, whatever is there
                    K.put(card(kit, "splash"), at, (0, 0, 0), float(rng.uniform(.05, .11)))
            for _ in range(p["count"]):
                K.put(bits[rng.integers(len(bits))], [rng.uniform(*p[k]) for k in "xyz"], tuple(rng.uniform(0, 6.28, 3)), float(rng.uniform(*p["scale"])))
        elif kind == "mist":
            MIST.append({"at": p["at"], "size": p["size"], "density": p["density"]})
        elif kind == "candles":
            c = np.array(p["at"])
            spots = []
            while len(spots) < p["count"]:
                a, r = rng.uniform(0, 6.28), math.sqrt(rng.uniform()) * p["radius"]
                q = (c[0] + r * math.cos(a), c[1] + r * math.sin(a) * .7)
                if all(math.dist(q, s) > .062 for s in spots):
                    spots.append(q)
            fl = bpy.data.meshes.get("flame") or K.flame()
            for (x, y), (at, _) in [(q, ground_hit(dg, *q, c[2] + .3)) for q in spots]:
                if at and abs(at.z - c[2]) > .06:              # nobody lights a candle on a fallen rock
                    continue
                h, r = float(rng.uniform(.05, .30)), float(rng.uniform(.018, .033))
                z = at.z if at else c[2]
                K.put(K.candle(f"candle{len(bpy.data.meshes)}", h, r, int(rng.integers(1e6))), (x, y, z - .004))
                if rng.uniform() < .8:
                    K.put(fl, (x, y, z + h - .004), (0, 0, 0), float(rng.uniform(.8, 1.25)))
            LIGHTS.append({"at": (c + [0, -.03, .34]).tolist(), "candela": 110.0 * p["count"], "color": [1.0, .52, .20], "radius": p["radius"] * .6})
        elif kind == "light":
            lamps(kit, p)
        else:
            raise SystemExit(f"unknown part: {kind}")
        spent[kind], since = spent.get(kind, 0) + time.time() - since, time.time()
    print("took " + ", ".join(f"{k} {v:.0f}s" for k, v in sorted(spent.items(), key=lambda x: -x[1]) if v >= 1), flush=True)
    return kit


# --- files ------------------------------------------------------------------------------------------------------------

def corners(me):
    """One vertex per different corner, triangles by material slot, in Blender's axes."""
    me.calc_loop_triangles()
    n = len(me.loop_triangles)
    L, P = np.empty(n * 3, np.int32), np.empty(n, np.int32)
    me.loop_triangles.foreach_get("loops", L)
    me.loop_triangles.foreach_get("material_index", P)
    vi, co, no, uv = np.empty(len(me.loops), np.int32), np.empty(len(me.vertices) * 3, np.float32), np.empty(len(me.loops) * 3, np.float32), np.zeros(len(me.loops) * 2, np.float32)
    me.loops.foreach_get("vertex_index", vi)
    me.vertices.foreach_get("co", co)
    me.corner_normals.foreach_get("vector", no)
    if me.uv_layers:
        me.uv_layers.active.data.foreach_get("uv", uv)
    col = np.zeros((len(me.vertices), 4), np.float32)
    if "Surface" in me.color_attributes:
        me.color_attributes["Surface"].data.foreach_get("color", c := np.empty(len(me.vertices) * 4, np.float32))
        col = c.reshape(-1, 4)
    no, uv = no.reshape(-1, 3), uv.reshape(-1, 2)
    key = np.stack([vi.astype(np.int64), *(np.round(no * 200).astype(np.int64).T), *(np.round(uv * 20000).astype(np.int64).T)], -1)
    h = np.zeros(len(key), np.uint64)
    for i in range(key.shape[1]):
        h = (h ^ key[:, i].astype(np.uint64)) * np.uint64(0x9E3779B97F4A7C15)
        h ^= h >> np.uint64(29)
    _, first, inv = np.unique(h, return_index=True, return_inverse=True)
    return co.reshape(-1, 3)[vi[first]], no[first], uv[first], col[vi[first]], inv[L].reshape(-1, 3), P


def glb(path, me):
    """glTF (x, y, z) is Blender (y, z, x): a pure turn, and the importer makes Unreal's (y, x, z) of it."""
    v, n, uv, c, t, slot = corners(me)
    q = lambda p: p[:, [1, 2, 0]].astype("<f4")
    P, N = q(v), q(n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9))
    UV = np.stack([uv[:, 0], 1 - uv[:, 1]], -1).astype("<f4")
    C = (np.clip(c, 0, 1) * 65535 + .5).astype("<u2")
    slots = [i for i in range(max(1, len(me.materials))) if (slot == i).any()]
    parts = [P.tobytes(), N.tobytes(), UV.tobytes(), C.tobytes(), *[t[slot == i].astype("<u4").tobytes() for i in slots]]
    off = np.concatenate([[0], np.cumsum([len(x) for x in parts])]).tolist()
    acc = [{"bufferView": 0, "componentType": 5126, "count": len(P), "type": "VEC3", "min": P.min(0).tolist(), "max": P.max(0).tolist()}, {"bufferView": 1, "componentType": 5126, "count": len(P), "type": "VEC3"},
           {"bufferView": 2, "componentType": 5126, "count": len(P), "type": "VEC2"}, {"bufferView": 3, "componentType": 5123, "normalized": True, "count": len(P), "type": "VEC4"}]
    acc += [{"bufferView": 4 + k, "componentType": 5125, "count": int((slot == i).sum()) * 3, "type": "SCALAR"} for k, i in enumerate(slots)]
    names = [me.materials[i].name for i in slots]
    j = {"asset": {"version": "2.0"}, "scene": 0, "scenes": [{"nodes": [0]}], "nodes": [{"mesh": 0, "name": path.stem}], "materials": [{"name": m} for m in names],
         "meshes": [{"name": path.stem, "primitives": [{"attributes": {"POSITION": 0, "NORMAL": 1, "TEXCOORD_0": 2, "COLOR_0": 3}, "indices": 4 + k, "material": k} for k in range(len(slots))]}],
         "buffers": [{"byteLength": off[-1]}], "bufferViews": [{"buffer": 0, "byteOffset": off[i], "byteLength": len(parts[i]), "target": 34963 if i > 3 else 34962} for i in range(len(parts))], "accessors": acc}
    s = json.dumps(j).encode()
    s += b" " * (-len(s) % 4)
    with open(path, "wb") as f:
        f.write(struct.pack("<III", 0x46546C67, 2, 28 + len(s) + off[-1]) + struct.pack("<II", len(s), 0x4E4F534A) + s + struct.pack("<II", off[-1], 0x004E4942))
        for x in parts:
            f.write(x)
    return names, len(t)


def quat(R):
    k = np.array([[R[0, 0] - R[1, 1] - R[2, 2], 0, 0, 0], [R[0, 1] + R[1, 0], R[1, 1] - R[0, 0] - R[2, 2], 0, 0], [R[0, 2] + R[2, 0], R[1, 2] + R[2, 1], R[2, 2] - R[0, 0] - R[1, 1], 0], [R[2, 1] - R[1, 2], R[0, 2] - R[2, 0], R[1, 0] - R[0, 1], np.trace(R)]]) / 3
    return np.linalg.eigh(k)[1][:, -1]


def export(layout, kit, out):
    if (out / "meshes").exists():
        shutil.rmtree(out / "meshes")
    (out / "meshes").mkdir(parents=True)
    bpy.context.view_layer.update()
    rows, total = {}, 0
    for o in bpy.context.scene.objects:
        if o.type != "MESH":
            continue
        M = np.array(o.matrix_world)
        T = SWAP @ M[:3, :3] @ SWAP
        s = np.linalg.norm(T, axis=0)
        rows.setdefault((o.data.name, bool(o.get("solid")), bool(o.get("lamp"))), []).append([*(SWAP @ M[:3, 3]), *quat(T / s), *s])
    names, meshes = {}, []
    for (key, solid, lamp), items in sorted(rows.items()):
        if key not in names:
            name = "SM_" + "".join(c if c.isalnum() else "_" for c in key)
            names[key] = (name, *glb(out / "meshes" / f"{name}.glb", bpy.data.meshes[key]))
        name, mats, tris = names[key]
        total += tris * len(items)
        meshes.append({"name": name, "materials": mats, "triangles": tris, "solid": solid, **({"shadow": False} if lamp else {}), "transforms": np.round(items, 5).tolist()})
    turn = lambda p: [p[1], p[0], p[2]]
    used = {m for x in meshes for m in x["materials"]}
    scene = {"format": "worldstudio.scene", "format_version": "1.0", "name": layout["name"], "materials": {k: v for k, v in kit.used.items() if k in used}, "layers": {k: kit.used[k] for k in ("moss", "soil")}, "meshes": meshes,
             "lights": [{**l, "at": turn(l["at"])} for l in LIGHTS], "mist": [{**m, "at": turn(m["at"]), "size": turn(m["size"])} for m in MIST], "sun": {**layout["sun"], "toward": turn(layout["sun"]["toward"])}, "views": {k: {**v, "at": turn(v["at"]), "to": turn(v["to"])} for k, v in layout["views"].items()}, "start": turn(layout["start"]), "markers": [{**m, "at": turn(m["at"])} for m in layout.get("markers", [])], "look": kit.theme.get("light", {}), "triangles_shown": total}
    if lost := used - set(scene["materials"]):
        raise SystemExit(f"materials without a source: {sorted(lost)}")
    (out / "scene.json").write_text(json.dumps(scene), encoding="utf-8")
    return {"meshes": len(names), "instances": sum(len(m["transforms"]) for m in meshes), "lights": len(LIGHTS), "triangles_shown": total, "materials": sorted(used)}


def main():
    a = sys.argv[sys.argv.index("--") + 1:]
    t, src = time.time(), Path(a[0]).resolve()
    try:
        layout, theme = scene_check.load(src)
    except ValueError as e:
        raise SystemExit(f"MISFIT {e}") from None
    out = Path(a[2]).resolve()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    kit = compose(layout, theme, Path(a[1]).resolve(), float(a[3]) if len(a) > 3 else 1.0)
    for r in ("moss", "soil"):
        kit.surface(r)
    print(f"composed {time.time() - t:.0f}s", flush=True)
    r = {**export(layout, kit, out), "seconds": round(time.time() - t, 1)}
    (out / "result.json").write_text(json.dumps(r, indent=1), encoding="utf-8")
    print("RESULT " + json.dumps(r))


main()
