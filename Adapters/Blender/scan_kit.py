"""Building parts made of scanned materials. Runs inside Blender 5.x; nothing here knows a theme or a place.

A part is a mesh with UVs in metres of its scan, and vertex colours that tell the material what happened to the surface:
  red = growth (moss, soil)   green = wet   blue = dirt in corners and under edges   alpha = how far the wind moves it
Relief comes from the height map of the scan, as real geometry. The normals of the smooth surface are kept, because the normal map of the scan
already holds the same relief and would count it twice. Blender axes: x right, y ahead, z up, metres."""
import hashlib
import json
import math
from pathlib import Path

import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

UP = np.array([0, 0, 1.0])


# --- noise ------------------------------------------------------------------------------------------------------------

def _hash(i):
    n = (i[..., 0] * 374761393 + i[..., 1] * 668265263 + i[..., 2] * 2147483647).astype(np.int64) & 0xffffffff
    n = ((n ^ (n >> 13)) * 1274126177) & 0xffffffff
    return ((n ^ (n >> 16)) & 0xffff) / 65535.0


def noise(p, octaves=4, seed=0):
    """Value noise, 0..1, mean about .5."""
    p, out = np.asarray(p, float) + seed * 31.7, 0
    for k in range(octaves):
        q = p * 2 ** k + 17.3 * k
        i = np.floor(q).astype(np.int64)
        f = q - i
        f = f * f * (3 - 2 * f)
        for c in range(8):
            o = np.array([c & 1, c >> 1 & 1, c >> 2 & 1])
            out = out + _hash(i + o) * np.prod(np.where(o, f, 1 - f), axis=-1) * .5 ** (k + 1)
    return out / (1 - .5 ** octaves)


def ramp(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# --- scans ------------------------------------------------------------------------------------------------------------

class Scans:
    """The folder that Adapters/Assets/scans.py filled, seen through a theme."""

    def __init__(self, folder, theme):
        self.folder, self.theme = Path(folder), theme
        self.index = json.loads((self.folder / "scans.json").read_text(encoding="utf-8"))
        self.used, self._relief, self._models = {}, {}, {}

    def surface(self, role):
        name = self.theme["materials"][role]
        row = self.index[name]
        self.used.setdefault(role, {"kind": "surface", **{k: str(self.folder / row["maps"][k]) for k in ("diff", "nor", "arm")}, "flip_green": False, "metres": row["metres"], **self.theme.get("look", {}).get(role, {})})
        return row

    def relief(self, role, size=1024):
        """Height map, 0..1 around a mean of .5, and the metres it covers."""
        if role not in self._relief:
            row = self.surface(role)
            im = bpy.data.images.load(str(self.folder / row["maps"]["disp"]))
            im.colorspace_settings.name = "Non-Color"
            w, h = im.size
            a = np.empty(w * h * im.channels, np.float32)
            im.pixels.foreach_get(a)
            a = a.reshape(h, w, im.channels)[..., 0]
            bpy.data.images.remove(im)
            k = max(1, w // size)
            a = a[:h // k * k, :w // k * k].reshape(h // k, k, w // k, k).mean((1, 3))
            lo, hi = np.percentile(a, [1, 99])
            if hi - lo < .02:
                raise SystemExit(f"the height map of {self.theme['materials'][role]} is empty: choose another scan for '{role}'")
            a = np.clip((a - lo) / (hi - lo), 0, 1)
            self._relief[role] = (a - a.mean() + .5, row["metres"])
        return self._relief[role]

    def height(self, role, uv):
        a, _ = self.relief(role)
        h, w = a.shape
        x, y = (uv[..., 0] % 1) * w - .5, (uv[..., 1] % 1) * h - .5
        i, j = np.floor(x).astype(int), np.floor(y).astype(int)
        fx, fy = x - i, y - j
        g = lambda b, c: a[(j + b) % h, (i + c) % w]
        return (g(0, 0) * (1 - fx) + g(0, 1) * fx) * (1 - fy) + (g(1, 0) * (1 - fx) + g(1, 1) * fx) * fy

    def atlas(self, role, size=2048):
        """A sheet of leaves, packed the way the other scans are: opacity in the colour, roughness with occlusion and metal."""
        row = self.index[self.theme["materials"][role]]
        out = {k: self.folder / row["name"] / f"{row['name']}_{k}.png" for k in ("cut", "arm")}

        def read(k):
            im = bpy.data.images.load(str(self.folder / row["maps"][k]))
            w, h = im.size
            a = np.empty(w * h * im.channels, np.float32)
            im.pixels.foreach_get(a)
            s = max(1, max(w, h) // size)
            a = a.reshape(h, w, im.channels)[::s, ::s]
            bpy.data.images.remove(im)
            return a

        def write(path, a):
            im = bpy.data.images.new(path.stem, a.shape[1], a.shape[0], alpha=True)
            im.alpha_mode = "CHANNEL_PACKED"
            im.pixels.foreach_set(a.astype(np.float32).ravel())
            im.filepath_raw, im.file_format = str(path), "PNG"
            im.save()
            bpy.data.images.remove(im)
        if not all(f.exists() for f in out.values()):
            c, o, r = read("color"), read("opacity"), read("rough")
            write(out["cut"], np.dstack([c[..., :3], o[..., 0]]))
            write(out["arm"], np.dstack([np.ones_like(r[..., 0]), r[..., 0], r[..., 0] * 0, r[..., 0] * 0 + 1]))
        self.used[role] = {"kind": "cutout", "diff": str(out["cut"]), "arm": str(out["arm"]), "nor": str(self.folder / row["maps"]["nor"]), "flip_green": False, "metres": [1, 1], **self.theme.get("look", {}).get(role, {})}

    def model(self, name):
        """The objects of a scanned model, each standing on its own origin. Returns mesh datablocks."""
        if name in self._models:
            return self._models[name]
        f = self.folder / self.index[name]["file"]
        doc = json.loads(f.read_text(encoding="utf-8"))
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=str(f))
        fresh, out = [o for o in bpy.data.objects if o not in before], []
        image = lambda t: str(f.parent / doc["images"][doc["textures"][t["index"]]["source"]]["uri"]) if t else None
        for m in doc["materials"]:
            pbr = m.get("pbrMetallicRoughness", {})
            diff, see = image(pbr.get("baseColorTexture")), m.get("alphaMode", "OPAQUE") != "OPAQUE"
            if see and "glass" in m["name"].lower() or not diff:          # the pane of a lamp is seen through, not cut out; what has no picture is its bulb
                self.used[m["name"]] = {"kind": "glass" if diff else "bulb"}
                continue
            self.used[m["name"]] = {"kind": "cutout" if see else "model", "diff": diff, "arm": image(pbr.get("metallicRoughnessTexture")), "nor": image(m.get("normalTexture")), "flip_green": True, "metres": [1, 1], **self.theme.get("look", {}).get(name, {})}
        low, high = np.full(3, np.inf), np.full(3, -np.inf)
        for o in fresh:
            if o.type != "MESH":
                continue
            o.data.transform(o.matrix_world)
            v = np.empty(len(o.data.vertices) * 3, np.float32)
            o.data.vertices.foreach_get("co", v)
            v = v.reshape(-1, 3)
            c = (v.min(0) + v.max(0)) / 2
            low, high = np.minimum(low, v.min(0)), np.maximum(high, v.max(0))
            o.data["from"] = [float(c[0]), float(c[1]), float(v[:, 2].min())]
            o.data.transform(Matrix.Translation((-c[0], -c[1], -v[:, 2].min())))
            o.data["size"] = [float(x) for x in np.ptp(v, axis=0)]
            if any(self.used.get(s.name, self.used.get(s.name.rsplit(".", 1)[0], {})).get("kind") == "cutout" for s in o.data.materials):          # plants bend more the higher they are
                c = np.zeros((len(v), 4), np.float32)
                c[:, 3] = ((v[:, 2] - v[:, 2].min()) / max(np.ptp(v[:, 2]), 1e-6)) ** 1.4
                o.data.color_attributes.new("Surface", "FLOAT_COLOR", "POINT").data.foreach_set("color", c.ravel())
            for i, s in enumerate(o.data.materials):          # Blender adds .001 to a name that it has already
                if s.name not in self.used:
                    o.data.materials[i] = slot(s.name.rsplit(".", 1)[0])
            out.append(o.data)
        for me in out:                                       # where this piece sits in the whole, which stands on its own middle
            me["within"] = [me["from"][0] - float(low[0] + high[0]) / 2, me["from"][1] - float(low[1] + high[1]) / 2, me["from"][2] - float(low[2])]
        for o in fresh:
            bpy.data.objects.remove(o)
        self._models[name] = sorted(out, key=lambda m: m.name)
        return self._models[name]


# --- meshes -----------------------------------------------------------------------------------------------------------

def slot(role):
    return bpy.data.materials.get(role) or bpy.data.materials.new(role)


def grid(nu, nv, closed=False):
    j, i = np.meshgrid(np.arange(nv - 1), np.arange(nu if closed else nu - 1), indexing="ij")
    k = (i + 1) % nu
    return np.stack([j * nu + i, j * nu + k, (j + 1) * nu + k, (j + 1) * nu + i], -1).reshape(-1, 4)


def build(name, role, v, f, uv, colour=None, normals=None, link=True, sway=None):
    """uv, colour and normals are per vertex."""
    v = np.asarray(v, np.float32)
    f = np.asarray(f, np.int32)
    used, inv = np.unique(f, return_inverse=True)
    v, uv, f = v[used], np.asarray(uv, np.float32)[used], inv.reshape(f.shape).astype(np.int32)
    k = f.shape[1]
    me = bpy.data.meshes.new(name)
    me.vertices.add(len(v))
    me.vertices.foreach_set("co", v.ravel())
    me.loops.add(f.size)
    me.loops.foreach_set("vertex_index", f.ravel())
    me.polygons.add(len(f))
    me.polygons.foreach_set("loop_start", np.arange(0, f.size, k, dtype=np.int32))
    me.uv_layers.new(name="UVMap").data.foreach_set("uv", uv[f.ravel()].ravel())
    c = np.zeros((len(v), 4), np.float32)
    if sway is not None:
        c[:, 3] = np.clip(np.asarray(sway)[used], 0, 1)
    if colour is not None:
        c[:, :3] = np.clip(np.asarray(colour)[used], 0, 1)
    me.color_attributes.new("Surface", "FLOAT_COLOR", "POINT").data.foreach_set("color", c.ravel())
    me.materials.append(slot(role))
    me.update()
    me.polygons.foreach_set("use_smooth", np.ones(len(f), bool))
    if normals is not None:
        n = np.asarray(normals, np.float32)[used]
        me.normals_split_custom_set_from_vertices((n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)).tolist())
    return put(me) if link else me


def put(me, at=(0, 0, 0), turn=(0, 0, 0), scale=1.0, **flags):
    o = bpy.data.objects.new(me.name, me)
    o.location, o.rotation_euler, o.scale = at, turn, (scale,) * 3 if np.isscalar(scale) else scale
    bpy.context.scene.collection.objects.link(o)
    for k, v in flags.items():
        o[k] = v
    return o


def slopes(P):
    """Normals of a grid of points (rows, columns, 3); u runs along the columns."""
    n = np.cross(np.gradient(P, axis=1), np.gradient(P, axis=0))
    return n / np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-9)


class Surface:
    """What age does to a part: how much grows on it, how wet it is, how dirty."""

    def __init__(self, growth=.5, wet=.3, dirt=.5, seed=0):
        self.growth, self.wet, self.dirt, self.seed = growth, wet, dirt, seed

    def colour(self, P, N, cavity=0):
        big, mid = noise(P * .45, 4, self.seed + 1), noise(P * 2.3, 4, self.seed + 2)
        up = np.clip(N[..., 2], 0, 1)
        low = ramp(P[..., 2], 2.6, 0)
        g = ramp(up * .30 + low * .16 + big * .55 + mid * .30 + cavity * .25, 1.02 - self.growth * .45, 1.30 - self.growth * .45)
        w = ramp(big * .7 + low * .4 + (1 - mid) * .2, .95 - self.wet * .5, 1.2 - self.wet * .5)
        d = np.clip(self.dirt * (low * .5 + cavity * .9 + ramp(mid, .45, .8) * .35), 0, 1)
        return np.stack([g, w, d], -1)


def sheet(kit, name, role, P, uv, depth, age, keep=None, out=None, scanned_normals=True, rough=0.0):
    """A grid of points pushed out by the relief of its scan. `keep` (rows, columns) cuts holes. `out` turns the normal where the grid runs the other way."""
    N = slopes(P) * (1 if out is None else out)
    h = kit.height(role, uv)
    Q = P + N * ((h - .5) * depth + (noise(P * 1.7, 3, 5) - .5) * rough)[..., None]
    nv, nu = P.shape[:2]
    f = grid(nu, nv)
    if out == -1:
        f = f[:, ::-1]
    if keep is not None:
        f = f[keep.ravel()[f].all(1)]
    c = age.colour(Q, N, 1 - h)
    return build(name, role, Q.reshape(-1, 3), f, uv.reshape(-1, 2), c.reshape(-1, 3), (N if scanned_normals else slopes(Q) * (1 if out is None else out)).reshape(-1, 3))


# --- parts ------------------------------------------------------------------------------------------------------------

def pointed(x, half, spring, sharp=1.35):
    """Height of a pointed arch above x. The two circles have a radius of sharp * width / 2 ... ; sharp 1 is a round arch."""
    r = half * sharp
    return spring + np.sqrt(np.clip(r * r - (np.abs(x) + r - half) ** 2, 0, None))


def wall(kit, a, b, height, age, thick=.9, openings=(), top=None, step=.014, depth=.105, role="wall", core="core", trim="trim", crisp=False):
    """A wall from a to b (x, y); its good side is on the left when walking from a to b. top(u): height where it broke off, or, when crisp, where it was built to. openings: dicts of at, half, sill, spring, sharp."""
    a, b = np.array(a, float), np.array(b, float)
    L = np.linalg.norm(b - a)
    t = np.array([*(b - a) / L, 0])
    n = np.array([-t[1], t[0], 0])
    A = np.array([*a, 0])
    nu, nv = int(L / step) + 1, int(height / step) + 1
    u = np.linspace(0, L, nu)
    limit = np.full(nu, float(height)) if top is None else np.clip(top(u), .3, height)
    m = kit.surface(role)["metres"]
    shift = (a[0] * .37 + a[1] * .61) % 1
    U, V = np.meshgrid(u, np.linspace(0, 1, nv))
    Z = V * limit[None]
    keep = np.ones_like(U, bool)
    for o in openings:
        x = U - o["at"]
        keep &= ~((np.abs(x) < o["half"]) & (Z > o["sill"]) & (Z < pointed(x, o["half"], o["spring"], o.get("sharp", 1.35))))
    P = A + U[..., None] * t + Z[..., None] * UP
    parts = [sheet(kit, "wall", role, P, np.stack([U / m[0] + shift, Z / m[1]], -1), depth, age, keep, out=1 if np.dot(slopes(P[:3, :3])[0, 0], n) > 0 else -1)]
    if top is not None:                                      # the broken top shows the rubble core
        core = role if crisp else core
        c = kit.surface(core)["metres"]
        nt = int(thick / .02) + 1
        U, T = np.meshgrid(u, np.linspace(0, thick, nt))
        bump = noise(np.stack([U * 2.2, T * 2.2, U * 0], -1), 4, 8) - .5
        slip = 0 * U if crisp else (noise(np.stack([U * 1.4, T * 3.5, U * 0 + 4], -1), 4, 9) - .5) * 1.1 * ramp(T, 0, .25)          # the core breaks along another line than the face
        Z = np.clip(top(np.clip(U + slip, 0, L)), .3, height)
        w = int(.26 / step)                                  # the core stays behind the stones of the crown: the lowest point around, never a fold
        low = np.lib.stride_tricks.sliding_window_view(np.pad(Z, ((0, 0), (w, w)), mode="edge"), 2 * w + 1, axis=1).min(-1)
        Z += bump * .05 * ramp(T, 0, .07) if crisp else (np.maximum(low - .12, .2) - Z + bump * .4) * ramp(T, 0, .07)
        P = A + U[..., None] * t - T[..., None] * n + Z[..., None] * UP
        s = np.concatenate([np.zeros((nt, 1)), np.cumsum(np.hypot(np.diff(U, axis=1), np.diff(Z, axis=1)), 1)], 1)
        even = np.linspace(0, 1, int(s[:, -1].mean() / .02))                    # points at even distances along the break: a cliff gets as many as a ledge
        P = np.stack([np.stack([np.interp(even * s[i, -1], s[i], P[i, :, k]) for k in range(3)], -1) for i in range(nt)])
        U, T = even[None] * s.mean(0)[-1] + T[:, :1] * 0, T[:, :1] + even[None] * 0
        parts.append(sheet(kit, "wall_core", core, P, np.stack([U / c[0], T / c[1]], -1), .03 if crisp else .16, age, out=1 if slopes(P[:3, :3])[0, 0][2] > 0 else -1, scanned_normals=False, rough=.03 if crisp else .34))
    for o in openings:
        parts += arch(kit, A + o["at"] * t, t, n, o, age, thick, trim)
        if o.get("tracery"):
            parts += tracery(kit, A + o["at"] * t, t, n, o, age, trim)
    return parts


PROFILE = np.array([(-.02, -.30), (.10, -.30), (.13, -.27), (.13, -.21), (.09, -.18), (.04, -.17), (.02, -.14), (.05, -.10), (.09, -.08), (.09, -.04), (.05, -.015), (.0, .0), (-.06, .015), (-.09, .0), (-.12, -.02), (-.15, -.01), (-.17, .02), (-.17, .05), (-.20, .07), (-.25, .07), (-.30, .07), (-.60, .07), (-.95, .07)])


def arch(kit, foot, t, n, o, age, thick, role="trim", step=.03):
    """The moulded frame of an opening: sill to spring, over the pointed arch and down. Profile: x = out of the wall, y = towards the opening."""
    s = o.get("sharp", 1.35)
    x = np.linspace(-1, 1, 121) * o["half"]
    x = np.sign(x) * o["half"] * (1 - (1 - np.abs(x) / o["half"]) ** 1.6)
    top = np.stack([x, pointed(x, o["half"], o["spring"], s)], -1)
    leg = np.linspace(o["sill"], o["spring"], max(3, int((o["spring"] - o["sill"]) / step)))[:-1]
    path = np.vstack([np.stack([np.full(len(leg), -o["half"]), leg], -1), top, np.stack([np.full(len(leg), o["half"]), leg[::-1]], -1)])
    sill = np.linspace(o["half"], -o["half"], max(3, int(2 * o["half"] / step)))[1:]
    path = np.vstack([path, np.stack([sill, np.full(len(sill), o["sill"])], -1)])          # the frame goes on under the opening
    d = np.gradient(path, axis=0)
    d[0] = d[-1] = path[1] - path[-2]
    d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-9)
    side = np.stack([d[:, 1], -d[:, 0]], -1)                 # towards the opening
    q = dense(PROFILE * [thick / .9, 1], .012)
    run = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))])
    across = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))])
    W = path[None] + q[:, 1][:, None, None] * side[None]
    P = foot + W[..., 0:1] * t + W[..., 1:2] * UP + q[:, 0][:, None, None] * n
    return [worn(kit, "arch", role, P, run, across, age, .034)]


def dense(p, step):
    """More points along a profile, corners kept."""
    out = [p[:1]]
    for a, b in zip(p[:-1], p[1:]):
        k = max(1, int(np.linalg.norm(b - a) / step))
        out.append(a + (b - a) * (np.arange(1, k + 1) / k)[:, None])
    return np.vstack(out)


def worn(kit, name, role, P, run, across, age, chip, joint=.62, away=None):
    """A carved surface: rounded by weather, chipped, with the joints between its stones."""
    m = kit.surface(role)["metres"]
    N = slopes(P)
    if away is not None and (N * (P - away)).sum(-1).mean() < 0:
        N = -N
    U, V = np.meshgrid(run, across)
    stone = np.floor(U / joint)
    seam = np.minimum(U / joint % 1, 1 - U / joint % 1) * joint
    hit = ramp(noise(P * 3.1 + stone[..., None] * 7.7, 4, 3), .56, .74)
    cut = hit * chip * 2.2 + (1 - ramp(seam, .003, .014)) * .012 + (.5 - kit.height(role, np.stack([V / m[0] + stone * .37, U / m[1] + stone * .61], -1))) * .016 + (_hash(np.stack([stone, stone * 0 + 3, stone * 0], -1).astype(int)) - .5) * .008
    closed = np.allclose(P[:, 0], P[:, -1])
    if closed:                                               # both ends of a ring are one line
        cut[:, -1] = cut[:, 0]
        N[:, 0] = N[:, -1] = (N[:, 0] + N[:, -1]) / 2
    Q = P - N * cut[..., None]
    G = slopes(Q)
    if closed:
        G[:, 0] = G[:, -1] = (G[:, 0] + G[:, -1]) / 2
    G = G * np.sign((G * N).sum(-1, keepdims=True))
    f = grid(P.shape[1], P.shape[0])
    k = np.cross(P[0, 1] - P[0, 0], P[1, 0] - P[0, 0])
    if np.dot(k, N[0, 0]) < 0:
        f = f[:, ::-1]
    uv = np.stack([V / m[0] + stone * .37, U / m[1] + stone * .61], -1)
    c = age.colour(Q, G, np.clip(hit * .4 + (1 - ramp(seam, 0, .03)) * .8, 0, 1))
    return build(name, role, Q.reshape(-1, 3), f, uv.reshape(-1, 2), c.reshape(-1, 3), G.reshape(-1, 3))


def column(kit, at, height, age, radius=.42, shafts=8, broken=None, role="trim"):
    """Clustered pier with a moulded base and a leafy bell. broken: height where it snapped."""
    H = min(height, broken or height)
    z = np.unique(np.concatenate([np.arange(0, H, .02), np.linspace(0, .62, 60), np.linspace(height - 1.0, height, 90)]))
    z = z[z <= H]
    z = z[np.concatenate([[True], np.diff(np.round(z / .008)) > 0])]          # two rows at one height would have no slope
    a = np.linspace(0, 2 * np.pi, 241)
    base = np.interp(z, [0, .20, .205, .27, .31, .345, .40, .44, .48, .56], [.36, .36, .30, .31, .29, .20, .19, .13, .12, 0])
    head = np.interp(z, [height - .95, height - .92, height - .88, height - .85, height - .45, height - .22, height - .20, height - .06, height], [0, .05, .05, .01, .08, .24, .34, .36, .36])
    flat = np.clip(np.maximum(base / .30, head / .30), 0, 1)
    lobe = np.abs(np.cos(a * shafts / 2)) ** .55
    leaf = np.sin(a * shafts) * .5 + .5
    curl = ramp(z, height - .85, height - .5) * ramp(z, height - .21, height - .34)
    R = radius * (.74 + .26 * (lobe[None] * (1 - flat[:, None]) + flat[:, None])) + base[:, None] + head[:, None] + (curl[:, None] * leaf[None] ** 2) * .075
    if broken:
        ring = np.linspace(1, .02, 22)[1:]
        R = np.vstack([R, R[-1] * ring[:, None]])
        z = np.concatenate([z, H + .004 * np.arange(1, 22)])
    P = np.stack([R * np.cos(a), R * np.sin(a), np.broadcast_to(z[:, None], R.shape)], -1)
    if broken:
        e = ramp(P[..., 2], H - .7, H)
        P[..., 2] += e * ((noise(np.stack([P[..., 0] * 3, P[..., 1] * 3, P[..., 2] * 0], -1), 3, 12) - .5) * .42 + P[..., 0] * .4)
    P = P + np.array([*at, 0])
    if not broken:
        acanthus(kit, at, height, radius, age, role)
    # the joints of a column are level, so the run is z: rows and columns change places
    return worn(kit, "column", role, P.transpose(1, 0, 2), z, a * radius, age, .03, joint=.78, away=np.array([*at, 0]))


def acanthus(kit, at, height, radius, age, role="trim"):
    """Two rows of curling leaves around the bell of a capital."""
    for row, (n, z0, h, w, off) in enumerate(((8, height - .84, .44, .20, 0), (8, height - .62, .46, .22, .5))):
        for i in range(n):
            a0 = (i + off) / n * 2 * np.pi
            s, v = np.meshgrid(np.linspace(-1, 1, 41), np.linspace(0, 1, 46))
            half = w * np.sin(np.pi * np.clip(v, .02, .985) ** .62) ** .55 * (.80 + .20 * np.abs(np.cos(v * np.pi * 4.5)))
            curl = ramp(v, .62, 1.0)
            r = radius * 1.02 + .02 + row * .035 + .10 * v ** 2 + curl * .13 - np.abs(s) ** 1.8 * .045 + .014 * np.cos(s * np.pi * 3) * (1 - v * .5) + .012 * np.exp(-(s / .10) ** 2)
            z = z0 + h * (v - curl ** 2 * .30)
            a = a0 + s * half / np.maximum(r, .1)
            P = np.stack([at[0] + r * np.cos(a), at[1] + r * np.sin(a), z], -1)
            worn(kit, "acanthus", role, P, s[0] * w + .3, v[:, 0] * h, age, .012, joint=9.0, away=np.array([*at, height - .5]))


def sweep(kit, name, role, path, half, deep, back, foot, t, n, age):
    """A bar with rounded edges along a line in the plane of a wall."""
    q = dense(np.array([(-1, -.35), (-.55, -1), (.55, -1), (1, -.35), (1, .35), (.55, 1), (-.55, 1), (-1, .35), (-1, -.35)]) * [half, deep], .012)
    d = np.gradient(path, axis=0)
    if np.allclose(path[0], path[-1]):
        d[0] = d[-1] = path[1] - path[-2]
    d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-9)
    side = np.stack([-d[:, 1], d[:, 0]], -1)
    W = path[None] + q[:, 0][:, None, None] * side[None]
    P = foot + W[..., 0:1] * t + W[..., 1:2] * UP + (q[:, 1] - back)[:, None, None] * n
    run = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))])
    across = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))])
    N, mid = slopes(P), foot + path[None][..., 0:1] * t + path[None][..., 1:2] * UP - back * n
    if (N * (P - mid)).sum(-1).mean() < 0:                    # worn() takes the outside from the order of the points
        P, across = P[::-1], across[-1] - across[::-1]
    return worn(kit, name, role, P, run, across, age, .010, joint=.55)


def tracery(kit, foot, t, n, o, age, role="trim"):
    """Stone bars of a gothic window: a mullion, two lancets and a ring. o["tracery"]: how much of each is still there, 0..1."""
    h, spring, sill = o["half"], o["spring"], o["sill"]
    low, out = spring - h * .25, []

    def lancet(c):
        x = np.linspace(-1, 1, 81)
        x = np.sign(x) * (1 - (1 - np.abs(x)) ** 1.6) * h * .47
        return np.stack([x + c, pointed(x, h * .47, low, 1.4)], -1)
    ring = np.linspace(-np.pi / 2, 1.5 * np.pi, 121)
    c = np.array([0, spring + h * .62])
    foils = [np.stack([c[0] + h * .15 * np.cos(a) + h * .15 * np.cos(ring), c[1] + h * .15 * np.sin(a) + h * .15 * np.sin(ring)], -1) for a in np.arange(4) * np.pi / 2]
    paths = [np.stack([np.zeros(90), np.linspace(sill, low, 90)], -1), lancet(-h * .5), lancet(h * .5), np.stack([c[0] + h * .36 * np.cos(ring), c[1] + h * .36 * np.sin(ring)], -1), *foils]
    left = [*o["tracery"], 1, 1, 1, 1, 1, 1, 1, 1][:8]
    for i, (p, k) in enumerate(zip(paths, left)):
        if (m := int(len(p) * k)) > 8:
            thin = .028 if i > 3 else .05
            out.append(sweep(kit, "tracery", role, p[:m] if i != 2 else p[len(p) - m:], thin, thin * 1.7, .34, foot, t, n, age))
    return out


def leaf(role, cell, cells, size, bend=.25, sway=1.0, name="leaf"):
    """One leaf of a sheet, stem at the origin, tip along x, a little folded and bent."""
    u, v = np.meshgrid(np.linspace(0, 1, 7), np.linspace(0, 1, 5))
    P = np.stack([(u - .10) * size, (v - .5) * size, (-bend * u ** 2 + .35 * np.abs(v - .5) ** 1.3) * size], -1)
    uv = np.stack([(cell % cells[0] + .02 + u * .96) / cells[0], (cell // cells[0] + .02 + v * .96) / cells[1]], -1)
    f = grid(7, 5)
    n = slopes(P)
    return build(f"{name}{cell}", role, P.reshape(-1, 3), f, uv.reshape(-1, 2), normals=(n * np.sign(n[..., 2:3])).reshape(-1, 3), link=False, sway=((.25 + .75 * u) * sway).ravel())


def tuft(seed, blades=46, height=.26):
    """Grass: thin bent blades from one root."""
    g, vs, fs, sw, uv = np.random.default_rng(seed), [], [], [], []
    for i in range(blades):
        a, h, r = g.uniform(0, 6.28), height * g.uniform(.45, 1.15), g.uniform(0, .05)
        z = np.linspace(0, 1, 7)
        out = r + h * g.uniform(.15, .75) * z ** 2
        w = .0032 * (1 - z ** 2.2) + .0002
        c, s = np.cos(a), np.sin(a)
        for k in (-1, 1):
            vs.append(np.stack([out * c - k * w * s, out * s + k * w * c, h * z * (1 - .18 * z)], -1))
            sw.append(z ** 1.5)
            uv.append(np.stack([z * 0 + g.uniform(), z], -1))
        b = i * 14
        fs += [(b + j, b + 7 + j, b + 8 + j, b + 1 + j) for j in range(6)]
    v = np.vstack(vs)
    n = v * [1, 1, .3] + [0, 0, .12]
    return build(f"tuft{seed}", "grass", v, np.array(fs), np.vstack(uv), normals=n, link=False, sway=np.concatenate(sw))


def banner(kit, at, along, width, length, seed=0, role="cloth"):
    """Torn cloth hanging from its upper edge, already in folds."""
    m = kit.surface(role)["metres"]
    kit.used[role]["kind"] = "cutout"
    U, V = np.meshgrid(np.linspace(0, 1, int(width / .005)), np.linspace(0, 1, int(length / .005)))
    t = np.array([*along, 0]) / np.linalg.norm(along)
    n = np.array([-t[1], t[0], 0])
    hang = np.array(at) + [0, 0, .015]
    tube([hang + t * x for x in np.linspace(-.14, width + .14, 8)], .017, "stem", "pole", 1)
    fold = (.05 * np.sin(U * 17 + noise(np.stack([U * 2, V * 3, U * 0], -1), 2, seed) * 5) + .10 * (noise(np.stack([U * 3, V * 2, U * 0], -1), 3, seed + 1) - .5)) * (.25 + .75 * V)
    P = np.array(at) + (U * width)[..., None] * t - (V * length)[..., None] * UP + fold[..., None] * n
    P[..., 2] += .05 * np.sin(U * np.pi * 3) ** 2 * (1 - V) * -1
    rag = noise(np.stack([U * 9, V * 2.5, U * 0], -1), 5, seed + 2)
    keep = (V < .70 + .55 * (rag - .35)) & (noise(np.stack([U * 7, V * 12, U * 0], -1), 4, seed + 3) < .74 - .12 * V)
    f = grid(U.shape[1], U.shape[0])
    dirt = np.stack([V * 0, V * 0, ramp(V + rag * .5, .4, 1.3)], -1)
    return build("banner", role, P.reshape(-1, 3), f[keep.ravel()[f].all(1)], np.stack([U * width / m[0], V * length / m[1]], -1).reshape(-1, 2), dirt.reshape(-1, 3), slopes(P).reshape(-1, 3), sway=(V ** 1.3).ravel())


def tube(path, radius, role, name="stem", tip=.35):
    """A thin round stem along points."""
    p = np.asarray(path, float)
    d = np.gradient(p, axis=0)
    d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-9)
    a = np.cross(d, [.31, .52, .79])
    a /= np.maximum(np.linalg.norm(a, axis=1, keepdims=True), 1e-9)
    b = np.cross(d, a)
    w = np.linspace(0, 2 * np.pi, 7)
    r = radius * np.linspace(1, tip, len(p))[:, None, None]
    N = np.cos(w)[None, :, None] * a[:, None] + np.sin(w)[None, :, None] * b[:, None]
    P = p[:, None] + r * N
    s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))])
    return build(name, role, P.reshape(-1, 3), grid(7, len(p)), np.stack([np.broadcast_to(w / 6.28, (len(p), 7)), np.broadcast_to(s[:, None] * 3, (len(p), 7))], -1).reshape(-1, 2), normals=N.reshape(-1, 3))


def floor(kit, x0, x1, y0, y1, age, z=0.0, sink=.10, hole=None, step=.016, role="floor", depth=.045, water=None):
    """Flagstones that settled unevenly. hole(x, y) 0..1: where the stones are gone and soil shows."""
    m = kit.surface(role)["metres"]
    X, Y = np.meshgrid(np.arange(x0, x1, step), np.arange(y0, y1, step))
    uv = np.stack([X / m[0], Y / m[1]], -1)
    Z = z + (noise(np.stack([X * .5, Y * .5, X * 0], -1), 3, 21) - .5) * sink
    P = np.stack([X, Y, Z], -1)
    N = slopes(P)
    h = kit.height(role, uv)
    gone = np.zeros_like(X) if hole is None else hole(X, Y)
    Q = P.copy()
    Q[..., 2] += (h - .5) * depth * (1 - gone * .7) - gone * .05
    c = age.colour(Q, N * [1, 1, .55], 1 - h)
    if water is not None:                                    # stone near the water has drunk it
        c[..., 1] = np.maximum(c[..., 1], ramp(water + .05 - Q[..., 2], 0, .05))
    c[..., 0] = np.maximum(c[..., 0] * .8, ramp(gone + (1 - h) * .5, .55, 1.0))
    return build("floor", role, Q.reshape(-1, 3), grid(X.shape[1], X.shape[0]), uv.reshape(-1, 2), c.reshape(-1, 3), N.reshape(-1, 3))


def block(kit, name, size, seed, age, role="trim", chip=.05, broken=True, n=34):
    """A stone that fell out: worn edges, and one face snapped off. Returns a mesh to be placed many times."""
    s, vs, fs, c = np.array(size, float) / 2, [], [], 0
    t = np.linspace(-1, 1, n)
    for ax in range(3):
        for sg in (-1, 1):
            a, b = np.meshgrid(t, t)
            p = np.zeros((n * n, 3))
            p[:, ax], p[:, (ax + 1) % 3], p[:, (ax + 2) % 3] = sg, a.ravel(), b.ravel()
            f = grid(n, n) + c
            fs.append(f if sg > 0 else f[:, ::-1])
            vs.append(p * s)
            c += n * n
    p = np.vstack(vs)
    q = p + seed * 13.7
    r = np.minimum(.010 + chip * 2.4 * np.clip(noise(q * 3.0, 4) - .42, 0, 1) * 1.6, s.min() * .8)[:, None]
    core = np.clip(p, -(s - r), s - r)
    d = p - core
    g = np.linalg.norm(d, axis=1, keepdims=True)
    p = core + d / np.maximum(g, 1e-6) * np.minimum(g, r)
    if broken:
        g = np.random.default_rng(seed)
        for i in range(4):                                   # several breaks from different sides: no fallen stone stays a box
            k = g.normal(size=3) * ([1, .5, .5] if i == 0 else [.8, 1, 1])
            k /= np.linalg.norm(k)
            far = p @ k - np.abs(s * k).sum() * g.uniform(.45, .68) - (noise(q * 4 + i * 5, 5, 2) - .5) * .26 * s.min() * 2
            p = p - np.maximum(far, 0)[:, None] * k
    p = p + ((noise(q * 9, 4) - .5) * .02 + (noise(q * 2.5, 3, 7) - .5) * .10 * s.min())[:, None] * p / np.maximum(np.linalg.norm(p, axis=1, keepdims=True), 1e-6)
    f = np.vstack(fs)
    m = kit.surface(role)["metres"]
    k = np.cross(p[f[:, 1]] - p[f[:, 0]], p[f[:, 3]] - p[f[:, 0]])
    key = np.unique(np.round(p, 5), axis=0, return_inverse=True)[1].ravel()
    acc = np.zeros((key.max() + 1, 3))
    for i in range(4):
        np.add.at(acc, key[f[:, i]], k)
    e = acc[key]
    e /= np.maximum(np.linalg.norm(e, axis=1, keepdims=True), 1e-9)
    col = age.colour(p + seed * 3.1, e)
    col[:, 2] = np.clip(.35 + ramp(noise(q * 3, 4, 6), .35, .7) * .65, 0, 1)
    side = np.abs(e[f].mean(1)).argmax(1)                    # every face is seen from the side it looks to, so breaks are not stretched
    w = f.ravel()
    ax = np.repeat(side, 4)
    row = np.arange(len(w))
    uv = np.stack([p[w][row, (ax + 1) % 3] / m[0], p[w][row, (ax + 2) % 3] / m[1]], -1) + seed * .37 + ax[:, None] * .19
    return build(name, role, p[w], row.reshape(-1, 4), uv, col[w], e[w], link=False)


def candle(name, height, radius, seed):
    """Burnt candle with wax running down. Its flame is a mesh of its own at the origin plus `flame` metres."""
    g = np.random.default_rng(seed)
    a, z = np.linspace(0, 2 * np.pi, 37), np.linspace(0, height, 24)
    A, Z = np.meshgrid(a, z)
    drip = sum(np.exp(-((np.angle(np.exp(1j * (A - g.uniform(0, 6.28))))) / .28) ** 2) * ramp(Z, height * g.uniform(0, .7), height) for _ in range(5))
    R = radius * (1 + .20 * drip + .5 * np.exp(-Z / .012))
    R = np.vstack([R, R[-1] * .75, R[-1] * .05])
    A, Z = np.vstack([A, A[:2]]), np.vstack([Z, Z[-1:] - .004, Z[-1:] - .010])
    P = np.stack([R * np.cos(A), R * np.sin(A), Z], -1)
    return build(name, "wax", P.reshape(-1, 3), grid(37, len(R)), np.stack([A, Z], -1).reshape(-1, 2), normals=slopes(P).reshape(-1, 3), link=False)


def flame():
    a, z = np.linspace(0, 2 * np.pi, 13), np.linspace(0, 1, 12)
    r = .0075 * np.sin(np.pi * z ** .62) ** .9 + .0003
    P = np.stack([r[:, None] * np.cos(a), r[:, None] * np.sin(a), np.broadcast_to(z[:, None] * .042, (12, 13))], -1)
    return build("flame", "flame", P.reshape(-1, 3), grid(13, 12), np.zeros((156, 2)), link=False)


def resting(folder, bodies, ground):
    """The file that keeps how these stones came to rest on this ground: the simulation is the slowest step and only depends on them."""
    h = hashlib.sha1()
    for o in (*ground, *bodies):
        h.update(np.round(np.array([*np.array(o.matrix_world).ravel(), *np.array(o.bound_box).ravel(), len(o.data.vertices)], np.float64), 4).tobytes())
    return Path(folder) / f"settled_{h.hexdigest()[:16]}.npy"


def settle(bodies, ground, frames=90):
    """Let loose stones fall and come to rest with Blender's rigid bodies. ground: objects that do not move."""
    sc = bpy.context.scene
    bpy.ops.rigidbody.world_add()
    sc.rigidbody_world.collection = bpy.data.collections.new("falling")
    sc.rigidbody_world.point_cache.frame_end = frames
    sc.rigidbody_world.substeps_per_frame = 6
    for o in (*ground, *bodies):
        sc.rigidbody_world.collection.objects.link(o)
        still = o in ground
        o.rigid_body.type = "PASSIVE" if still else "ACTIVE"
        o.rigid_body.collision_shape = "MESH" if still else "CONVEX_HULL"
        o.rigid_body.friction, o.rigid_body.restitution = .85, .02
        o.rigid_body.use_margin, o.rigid_body.collision_margin = True, .004
        if not still:
            o.rigid_body.mass = max(1.0, float(np.prod(o.dimensions)) * 2300)
            o.rigid_body.linear_damping, o.rigid_body.angular_damping = .1, .35
    for i in range(1, frames + 1):
        sc.frame_set(i)
    rest = {o: o.matrix_world.copy() for o in bodies}
    bpy.ops.rigidbody.world_remove()
    sc.frame_set(1)
    for o, m in rest.items():
        o.matrix_world = m
    return bodies
