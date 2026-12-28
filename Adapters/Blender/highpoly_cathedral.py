"""High-quality ruined cathedral built on a World Studio boss arena (Blender 5.x, Cycles).

blender -b --factory-startup --python-exit-code 1 -P Adapters/Blender/highpoly_cathedral.py -- map_data.json out_folder [samples] [scale] [shots,comma]
With the shot name "unreal" nothing is rendered: meshes, textures and scene.json for Adapters/Unreal/import_highpoly.py are written instead.
Walkable floor, pillar footprints, torches, banners and benches come from the map. Everything above is dressing. Map (x, y, z) is Blender (x, z, y).
"""
import json, math, random, sys, time
from pathlib import Path
import bpy
import numpy as np
from mathutils import Matrix, Vector

rng = np.random.default_rng(7); random.seed(7)
M = {}
SPRING, RISE, CX, HALF = 13.0, 12.0, 19.5, 11.5                               # vault springing and rise, nave axis, half width between pillars
Y0, Y1, APSE = 18.0, 63.0, (14.3, 11.6)
RUIN = np.array([28.5, 45.0, 19.0])


# --- numpy noise ------------------------------------------------------------------------------------------------------

def _hash(i):
    n = (i[..., 0] * 374761393 + i[..., 1] * 668265263 + i[..., 2] * 2147483647).astype(np.int64) & 0xffffffff
    n = ((n ^ (n >> 13)) * 1274126177) & 0xffffffff
    return ((n ^ (n >> 16)) & 0xffff) / 65535.0


def vnoise(p):
    p = np.asarray(p, float); i = np.floor(p).astype(np.int64); f = p - i; f = f * f * (3 - 2 * f); out = 0
    for c in range(8):
        o = np.array([c & 1, c >> 1 & 1, c >> 2 & 1]); out = out + _hash(i + o) * np.prod(np.where(o, f, 1 - f), axis=-1)
    return out


def fbm(p, octaves=4):
    p = np.asarray(p, float); return sum(vnoise(p * 2 ** k + 17.3 * k) * .5 ** (k + 1) for k in range(octaves)) / (1 - .5 ** octaves)


def ruined(p, grow=0.0):
    """True where the building has collapsed."""
    p = np.asarray(p, float); d = np.linalg.norm((p - RUIN) / np.array([6.6, 6.4, 9.5]), axis=-1)
    return d + (fbm(p * .55, 4) - .5) * 1.0 < 1 + grow


def pointed(u, k=.25):
    u = np.abs(np.asarray(u, float)); return np.sqrt(np.clip(1 - ((u + k) / (1 + k)) ** 2, 0, 1)) / math.sqrt(1 - (k / (1 + k)) ** 2)


# --- meshes -----------------------------------------------------------------------------------------------------------

def add(name, v, f, mat, smooth=True, scene=True):
    me = bpy.data.meshes.new(name); me.from_pydata(np.asarray(v).tolist(), [], f if isinstance(f, list) else f.tolist()); me.polygons.foreach_set("use_smooth", [smooth] * len(me.polygons)); me.materials.append(M[mat]); me.update()
    o = bpy.data.objects.new(name, me)
    if scene:
        bpy.context.scene.collection.objects.link(o)
    return o


def put(me, loc, rot=(0, 0, 0), scale=(1, 1, 1)):
    o = bpy.data.objects.new(me.name, me); o.location, o.rotation_euler, o.scale = loc, rot, scale; bpy.context.scene.collection.objects.link(o); return o


def grid_faces(nu, nv, closed=False, base=0):
    j, i = np.meshgrid(np.arange(nv - 1), np.arange(nu if closed else nu - 1), indexing="ij"); k = (i + 1) % nu
    return np.stack([j * nu + i, j * nu + k, (j + 1) * nu + k, (j + 1) * nu + i], -1).reshape(-1, 4) + base


def stone_block(name, size, seed, n=14, chip=.05, mat="stone"):
    """A worn ashlar block: rounded by a radius that changes along the edges, with chips."""
    s = np.array(size) / 2; vs, fs, c = [], [], 0; t = np.linspace(-1, 1, n); t = np.sign(t) * (1 - (1 - np.abs(t)) ** 1.5)
    for ax in range(3):
        for sg in (-1, 1):
            a, b = np.meshgrid(t, t, indexing="xy"); p = np.zeros((n * n, 3)); p[:, ax] = sg; p[:, (ax + 1) % 3] = a.ravel(); p[:, (ax + 2) % 3] = b.ravel(); f = grid_faces(n, n, base=c); fs.append(f if sg > 0 else f[:, ::-1]); vs.append(p * s); c += n * n
    p = np.vstack(vs); q = p + seed * 13.7; r = (.012 + chip * np.clip(fbm(q * 3.2, 3) - .38, 0, 1) * 2.2 + chip * 2.4 * np.clip(fbm(q * 1.5 + 9, 3) - .60, 0, 1))[:, None]; r = np.minimum(r, s.min() * .8)
    core = np.clip(p, -(s - r), s - r); d = p - core; L = np.linalg.norm(d, axis=1, keepdims=True); p = core + d / np.maximum(L, 1e-6) * np.minimum(L, r)
    p += (p / np.linalg.norm(p, axis=1, keepdims=True)) * ((fbm(q * 7, 4) - .5) * .022)[:, None]
    return add(name, p, np.vstack(fs), mat, scene=False).data


def rock(name, seed, n=26, mat="stone"):
    a, b = np.meshgrid(np.linspace(0, 2 * np.pi, n * 2, endpoint=False), np.linspace(0, np.pi, n)); p = np.stack([np.cos(a) * np.sin(b), np.sin(a) * np.sin(b), np.cos(b)], -1).reshape(-1, 3); g = np.random.default_rng(seed)
    for _ in range(11):                                                      # flat broken faces
        d = g.normal(size=3); d /= np.linalg.norm(d); h = g.uniform(.45, .8); k = p @ d; p = p - np.maximum(k - h, 0)[:, None] * d
    p *= (1 + (fbm(p * 3 + seed * 5, 5) - .5) * .30)[:, None] * g.uniform(.7, 1.2, 3)
    return add(name, p, grid_faces(n * 2, n, True), mat, scene=False).data


def sweep(name, path, side, profile, mat, ruin=True, joints=0.0, closed=False):
    """Moulding: a 2D profile (a along side, b along the normal) carried along a path."""
    P = np.asarray(path, float); T = np.gradient(P, axis=0)
    if closed:
        T = np.roll(P, -1, 0) - np.roll(P, 1, 0)
    T /= np.linalg.norm(T, axis=1, keepdims=True); S = np.broadcast_to(np.asarray(side, float), P.shape); N = np.cross(T, S); N /= np.linalg.norm(N, axis=1, keepdims=True); pr = np.asarray(profile, float); m = len(pr)
    s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]); k = np.ones(len(P))
    if joints:
        k = 1 - .10 * np.exp(-(((s + joints / 2) % joints - joints / 2) / .018) ** 2)
    v = (P[:, None] + (S[:, None] * pr[None, :, :1] + N[:, None] * pr[None, :, 1:]) * k[:, None, None]).reshape(-1, 3); v += ((fbm(v * 5, 4) - .5) * .05 * min(1, np.ptp(pr) * 1.6))[:, None] * np.repeat(N, m, 0)
    f = grid_faces(m, len(P), True)
    if closed:
        a = np.arange(m); b = (a + 1) % m; e = (len(P) - 1) * m; f = np.vstack([f, np.stack([e + a, e + b, b, a], -1)])
    if ruin:
        f = f[~ruined(v[f].mean(1), -.02)]
    return add(name, v, f, mat) if len(f) else None


def moulding(w, d):
    """Clustered roll profile of a rib."""
    q = np.linspace(0, 2 * np.pi, 40, endpoint=False); r = 1 - .13 * (np.cos(q * 5) < -.2) - .06 * np.cos(q * 5); return np.stack([np.cos(q) * w * r, np.sin(q) * d * r], -1)


# --- materials --------------------------------------------------------------------------------------------------------

def rgb(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]; return tuple(x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4 for x in c) + (1.0,)


class G:
    def __init__(self, name):
        self.m = bpy.data.materials.new(name); self.t = self.m.node_tree; self.t.nodes.clear(); M[name] = self.m; self.out = self.n("OutputMaterial"); self.geo = self.n("NewGeometry"); self.co = self.geo.outputs["Position"]

    def n(self, kind, i=None, **kw):
        x = self.t.nodes.new("ShaderNode" + kind)
        for k, v in kw.items():
            setattr(x, k, v)
        for k, v in (i or {}).items():
            self.set(x.inputs[k], v)
        return x

    def set(self, s, v):
        if hasattr(v, "links"):
            self.t.links.new(v, s)
        else:
            s.default_value = v

    def math(self, op, a, b=0.0, clamp=False):
        x = self.n("Math", operation=op, use_clamp=clamp); self.set(x.inputs[0], a); self.set(x.inputs[1], b); return x.outputs[0]

    def noise(self, scale, detail=6, rough=.6, stretch=None):
        co = self.n("Mapping", {"Vector": self.co, "Scale": stretch}).outputs[0] if stretch else self.co
        return self.n("TexNoise", {"Vector": co, "Scale": scale, "Detail": detail, "Roughness": rough}).outputs[0]

    def ramp(self, v, lo, hi, a=0.0, b=1.0):
        return self.n("MapRange", {"Value": v, "From Min": lo, "From Max": hi, "To Min": a, "To Max": b}, interpolation_type="SMOOTHSTEP").outputs[0]

    def mix(self, f, a, b, mode="MIX"):
        x = self.n("Mix", data_type="RGBA", blend_type=mode); self.set(x.inputs[0], f); self.set(x.inputs[6], a); self.set(x.inputs[7], b); return x.outputs[2]

    def bump(self, h, s, d, normal=None):
        x = self.n("Bump", {"Height": h, "Strength": s, "Distance": d})
        if normal:
            self.set(x.inputs["Normal"], normal)
        return x.outputs[0]

    def surface(self, **kw):
        b = self.n("BsdfPrincipled", {k.replace("_", " "): v for k, v in kw.items()}); self.t.links.new(b.outputs[0], self.out.inputs[0]); return b


def stone(name, a, b, moss=.8, wet=.3, bricks=False):
    g = G(name); big, mid, fine = g.noise(.35, 5), g.noise(2.6, 10, .68), g.noise(24, 8, .7); xyz = g.n("SeparateXYZ", {0: g.co}); up = g.n("SeparateXYZ", {0: g.geo.outputs["Normal"]}).outputs[2]
    tint = g.n("ObjectInfo").outputs["Random"]; col = g.mix(g.ramp(mid, .30, .70), rgb(a), rgb(b)); col = g.mix(.55, col, g.mix(tint, (.52, .50, .50, 1), (1.18, 1.10, 1.0, 1)), "MULTIPLY"); col = g.mix(g.ramp(big, .42, .62, 0, .45), col, rgb("6a5842"), "MULTIPLY")
    streak = g.math("MULTIPLY", g.ramp(g.noise(1.4, 6, .6, (3.2, 3.2, .16)), .52, .68), g.ramp(up, .5, .1)); col = g.mix(g.math("MULTIPLY", streak, .75), col, rgb("15130f"))
    pits = g.ramp(g.n("TexVoronoi", {"Vector": g.co, "Scale": 17.0}).outputs[0], .16, .02); pits = g.math("MULTIPLY", pits, g.ramp(mid, .45, .6)); col = g.mix(g.math("MULTIPLY", pits, .7), col, rgb("0f0d0a"))
    ao = g.ramp(g.n("AmbientOcclusion", {"Distance": .35}, samples=4).outputs["AO"], .75, .15); col = g.mix(g.math("MULTIPLY", ao, .7), col, rgb("0e0c09"))
    ms = g.math("MULTIPLY", g.ramp(g.math("ADD", g.math("MULTIPLY", up, .32), g.math("ADD", g.math("MULTIPLY", big, .75), g.math("MULTIPLY", mid, .45))), .72, .92), g.ramp(xyz.outputs[2], 9, 0, .35, 1)); ms = g.math("MULTIPLY", ms, moss, True)
    col = g.mix(ms, col, g.mix(fine, rgb("10170a"), rgb("46501f"))); damp = g.math("MULTIPLY", g.ramp(g.math("ADD", big, g.math("MULTIPLY", mid, .3)), .60, .74), wet)
    h = g.math("SUBTRACT", g.math("ADD", g.math("MULTIPLY", mid, .7), g.math("MULTIPLY", fine, .3)), g.math("MULTIPLY", pits, .5)); nb = g.bump(h, .75, .035)
    if bricks:
        t = g.n("TexBrick", {"Vector": g.n("Mapping", {"Vector": g.co, "Rotation": (0, 0, 0)}).outputs[0], "Scale": 1.0, "Mortar Size": .018, "Mortar Smooth": .5, "Brick Width": .9, "Row Height": .42}); nb = g.bump(g.math("SUBTRACT", 1.0, t.outputs[1]), 1, .05, nb); col = g.mix(g.math("MULTIPLY", t.outputs[1], .8), col, rgb("0c0a08"))
    nb = g.bump(g.math("MULTIPLY", ms, g.noise(70, 4)), .9, .03, nb); col = g.mix(damp, col, (.35, .35, .37, 1), "MULTIPLY")
    g.surface(Base_Color=col, Roughness=g.math("SUBTRACT", g.ramp(mid, .3, .7, .72, .95), g.math("MULTIPLY", damp, .55), True), Normal=nb)


def materials():
    stone("stone", "5f594e", "a1967f"); stone("floor", "4a463f", "787060", .55, .85); stone("vault", "57524a", "857c6b", .25, .3, True); stone("dirt", "1d1812", "372d20", 1, .8)
    g = G("mortar"); g.surface(Base_Color=rgb("1b1814"), Roughness=1)
    g = G("water"); f = g.n("Fresnel", {"IOR": 1.33, "Normal": g.bump(g.noise(3, 3), .04, .02)}).outputs[0]; gl = g.n("BsdfGlossy", {"Color": (1, 1, 1, 1), "Roughness": .015}); tr = g.n("BsdfTransparent", {"Color": (.42, .40, .33, 1)}); mx = g.n("MixShader", {0: f, 1: tr.outputs[0], 2: gl.outputs[0]}); g.t.links.new(mx.outputs[0], g.out.inputs[0])
    g = G("glass"); v = g.n("TexVoronoi", {"Vector": g.co, "Scale": 5.2, "Randomness": .9}); e = g.n("TexVoronoi", {"Vector": g.co, "Scale": 5.2, "Randomness": .9}, feature="DISTANCE_TO_EDGE").outputs[0]; r = g.n("SeparateColor", {0: v.outputs["Color"]}).outputs[0]
    cr = g.n("ValToRGB", {0: r}); el = cr.color_ramp; el.interpolation = "CONSTANT"; cols = ("081c5c", "123f8c", "0b2f6e", "a8161c", "0a4a5e", "c87a18", "1a1450"); el.elements[0].color = rgb(cols[0]); el.elements[1].position = 1 / 7; el.elements[1].color = rgb(cols[1])
    for i in range(2, 7):
        q = el.elements.new(i / 7); q.color = rgb(cols[i])
    lead = g.ramp(e, .050, .030); tr = g.n("BsdfTransparent", {"Color": g.mix(g.ramp(g.noise(5, 4), .3, .7), (.35, .35, .35, 1), cr.outputs[0], "MULTIPLY")}); tr.inputs[0].default_value = (1, 1, 1, 1); g.set(tr.inputs[0], g.mix(1.0, cr.outputs[0], g.mix(g.ramp(g.noise(4, 6), .35, .65), (.45, .42, .38, 1), (1.5, 1.45, 1.4, 1)), "MULTIPLY")); dk = g.n("BsdfDiffuse", {"Color": (.01, .01, .01, 1)}); mx = g.n("MixShader", {0: lead, 1: tr.outputs[0], 2: dk.outputs[0]})
    hole = g.n("BsdfTransparent"); m2 = g.n("MixShader", {0: g.math("GREATER_THAN", g.math("ADD", g.noise(.55, 2), g.math("MULTIPLY", r, .16)), .715), 1: mx.outputs[0], 2: hole.outputs[0]}); g.t.links.new(m2.outputs[0], g.out.inputs[0])
    for n, a, b, k in (("ivy", "13240a", "4c6a1e", .5), ("grass", "2a3410", "75803a", .4), ("dead", "33230f", "6d5428", .3)):
        g = G(n); c = g.mix(g.ramp(g.noise(6, 4), .3, .7), rgb(a), rgb(b)); p = g.n("BsdfPrincipled", {"Base Color": c, "Roughness": .5}); t = g.n("BsdfTranslucent", {"Color": c}); mx = g.n("MixShader", {0: k, 1: p.outputs[0], 2: t.outputs[0]}); g.t.links.new(mx.outputs[0], g.out.inputs[0])
    g = G("wood"); w = g.noise(5, 8, .7, (1, 9, 9)); g.surface(Base_Color=g.mix(w, rgb("1a100a"), rgb("4a3220")), Roughness=.75, Normal=g.bump(w, .8, .012))
    g = G("iron"); w = g.noise(14, 8, .7); g.surface(Base_Color=g.mix(g.ramp(w, .4, .6), rgb("1a1918"), rgb("4a2814")), Metallic=g.ramp(w, .6, .4), Roughness=g.ramp(w, .3, .7, .45, .85), Normal=g.bump(w, .5, .006))
    g = G("wax"); g.surface(Base_Color=rgb("cbb78d"), Roughness=.45, Subsurface_Weight=.4, Subsurface_Scale=.02); g = G("flame"); g.surface(Base_Color=(0, 0, 0, 1), Emission_Color=(1, .42, .10, 1), Emission_Strength=45)
    g = G("banner"); w = g.noise(3, 8); p = g.n("BsdfPrincipled", {"Base Color": g.mix(w, rgb("2a0507"), rgb("6b1212")), "Roughness": .9}); t = g.n("BsdfTranslucent", {"Color": rgb("7a1814")}); mx = g.n("MixShader", {0: .3, 1: p.outputs[0], 2: t.outputs[0]}); g.t.links.new(mx.outputs[0], g.out.inputs[0])


# --- architecture -----------------------------------------------------------------------------------------------------

PLACED = []                                                                   # block centres and reach, for the walkable check


def wall(name, at, length, z0, z1, hole=lambda u, z: np.zeros_like(u, bool), thick=.55, ruin=True, course=.52):
    """Ashlar wall along at(u) -> (x, y, yaw). hole(u, z) is an opening. A mortar core closes the joints."""
    z, row = z0, 0
    while z < z1 - .05:
        h = course * random.uniform(.88, 1.14); u = -random.uniform(0, .9)
        while u < length:
            w = random.uniform(.75, 1.45); a, b = max(u, 0), min(u + w, length); c = (a + b) / 2; u += w
            if b - a < .12:
                continue
            t = np.array([a + .06, c, b - .06]); zz = np.array([z + h / 2] * 3)
            if hole(t, zz).any():
                if hole(t, zz).all() or b - a < .4:
                    continue
                k = ~hole(np.linspace(a, b, 12), np.full(12, z + h / 2)); q = np.linspace(a, b, 12)[k]
                if len(q) < 3:
                    continue
                a, b = q.min(), q.max(); c = (a + b) / 2
            x, y, yaw = at(c)
            if ruin and ruined((x, y, z + h / 2)):
                continue
            jut = random.gauss(0, .018); nx, ny = -math.sin(yaw), math.cos(yaw)
            put(random.choice(BLOCKS), (x + nx * jut, y + ny * jut, z + h / 2), (random.gauss(0, .006), random.gauss(0, .006) + random.choice((0, math.pi)), yaw + random.gauss(0, .005)), ((b - a) / 1.1 * .988, thick / .5, h / .5 * .985)); PLACED.append((x, y, z, thick / 2 + abs(jut)))
        z += h; row += 1
    nu, nv = max(2, int(length / .16)), max(2, int((z1 - z0) / .16)); U, Z = np.linspace(0, length, nu), np.linspace(z0 - (.6 if z0 == 0 else 0), z1, nv); A = np.array([at(u) for u in U]); v = np.array([(x, y, q) for q in Z for x, y, _ in A]); f = grid_faces(nu, nv); uu, zz = np.meshgrid(U, Z); keep = ~hole(uu.ravel()[f], zz.ravel()[f]).any(1)
    if ruin:
        keep &= ~ruined(v[f].mean(1), .05)
    o = add(name + "_core", v, f[keep], "mortar", False); m = o.modifiers.new("s", "SOLIDIFY"); m.thickness, m.offset = thick * .62, 0


def lancet(at, c, w, z0, z1, rise, glass=True, mull=2, frame_r=.16):
    """Window dressing: moulded frame, mullions, tracery and stained glass."""
    x, y, yaw = at(c); d = np.array([math.cos(yaw), math.sin(yaw), 0]); n = np.array([-math.sin(yaw), math.cos(yaw), 0]); o = np.array([x, y, 0]); up = np.array([0, 0, 1.0]); P = lambda u, z: o + d * u + up * z
    def outline(hw, zs, rs, n_=26):
        u = np.sin(np.linspace(-np.pi / 2, np.pi / 2, n_)); return [P(-hw, z0 + (zs - z0) * t) for t in np.linspace(0, 1, 24)] + [P(q * hw, zs + rs * float(pointed(q))) for q in u] + [P(hw, zs - (zs - z0) * t) for t in np.linspace(0, 1, 24)]
    for off, r in ((.0, frame_r), (.26, frame_r * .75), (-.26, frame_r * .75)):
        sweep("frame", np.array(outline(w / 2 + .02 + abs(off) * .25, z1, rise)) + n * off, n, moulding(r, r), "stone", joints=.55)
    sweep("sill", [P(-w / 2 - .25, z0 - .05), P(0, z0 - .05), P(w / 2 + .25, z0 - .05)], n, moulding(.42, .14), "stone"); s = w / (mull + 1)
    for i in range(1, mull + 1):
        u = -w / 2 + s * i; sweep("mullion", [P(u, q) for q in np.linspace(z0, z1 + rise * .25, 30)], n, moulding(.10, .065), "stone")
    for i in range(mull + 1):
        c0 = -w / 2 + s * (i + .5); q = np.sin(np.linspace(-np.pi / 2, np.pi / 2, 20)); sweep("tracery", [P(c0 + t * s / 2, z1 - .2 + s * .9 * float(pointed(t))) for t in q], n, moulding(.09, .055), "stone")
    q = np.linspace(0, 2 * np.pi, 40, endpoint=False); R = w * .19; sweep("oculus", [P(math.cos(t) * R, z1 + rise * .50 + math.sin(t) * R) for t in q], n, moulding(.09, .055), "stone", closed=True)
    for z in np.arange(z0 + .9, z1, .9):
        sweep("bar", [P(-w / 2, z), P(0, z), P(w / 2, z)], n, moulding(.02, .02), "iron")
    if glass:
        t = np.array(outline(w / 2, z1, rise)); add("glass", np.vstack([t, [P(0, (z0 + z1) / 2)]]), [(i, i + 1, len(t)) for i in range(len(t) - 1)] + [(len(t) - 1, 0, len(t))], "glass", False)


def pier(cx, cy, top=None):
    """Compound pillar: eight shafts around a core, moulded base and leafy capital, inside the 2 x 2 m footprint."""
    H = top or SPRING; q = np.linspace(0, 2 * np.pi, 192, endpoint=False); z = np.unique(np.concatenate([np.linspace(0, 1.5, 70), np.linspace(1.5, H, int((H - 1.5) / .07) + 2)])); r = np.full_like(q, .56)
    for k in range(8):
        c, s = .60, .19 if k % 2 == 0 else .135; dq = (q - k * np.pi / 4 + np.pi) % (2 * np.pi) - np.pi; d = s * s - (c * np.sin(dq)) ** 2; r = np.maximum(r, np.where((d > 0) & (np.abs(dq) < 1), c * np.cos(dq) + np.sqrt(np.clip(d, 0, None)), 0))
    oc = .90 / np.maximum(np.abs(np.cos((q + np.pi / 8) % (np.pi / 4) - np.pi / 8)), .1); ring = lambda c, w: np.exp(-((z - c) / w) ** 4); g = np.zeros_like(z); plinth = (1 / (1 + np.exp(np.clip((z - .55) / .012, -50, 50))))
    for c, w, a in ((.62, .07, .13), (.78, .045, .09), (.95, .035, .055), (6.35, .06, .06), (6.50, .08, .10)) + (() if top else ((H - 1.05, .05, .05), (H - .12, .12, .30))):
        g += a * ring(c, w)
    if not top:
        g += .20 * np.clip((z - (H - 1.0)) / .9, 0, 1) ** 1.6
    R = r[None] + g[:, None]; R = R * (1 - plinth[:, None]) + (oc[None] + .02) * plinth[:, None]; R *= 1 - .022 * np.exp(-(((z + .3) % .62 - .31) / .012) ** 2)[:, None]
    if not top:
        cap = np.clip((z - (H - .98)) / .1, 0, 1) * np.clip((H - .22 - z) / .06, 0, 1); R += cap[:, None] * .055 * np.maximum(0, np.sin(q[None] * 16 + 1.5 * np.sin(z[:, None] * 15))) * np.abs(np.sin((z[:, None] - H) * 8))
    v = np.stack([np.cos(q)[None] * R, np.sin(q)[None] * R, np.broadcast_to(z[:, None], R.shape)], -1).reshape(-1, 3); w = v + (cx, cy, 0); e = fbm(w * 2.3, 5); k = 1 - .16 * np.clip(e - .60, 0, 1) * 2 - .030 * (fbm(w * 8, 4) - .4); v[:, :2] *= k[:, None]
    if top:
        zz = v[:, 2]; cut = top - 1.3 + 2.4 * (fbm(np.stack([w[:, 0] * .9, w[:, 1] * .9, 0 * zz], -1), 4) - .35); v[:, 2] = np.minimum(zz, cut + .10 * fbm(w * 6))
    f = grid_faces(len(q), len(z), True).tolist(); f.append(list(range(len(v) - len(q), len(v)))); add("pier", v + (cx, cy, 0), f, "stone"); PLACED.append((cx, cy, 0, -1))


def vaults(bays):
    P2 = moulding(.24, .30)
    for a, b in bays:
        L, c = (b - a) / 2, (a + b) / 2; n, m = 150, 70; X, Y = np.meshgrid(np.linspace(-1, 1, n), np.linspace(-1, 1, m)); Z = SPRING + RISE * np.maximum(pointed(X), pointed(Y)); v = np.stack([CX + X * HALF, c + Y * L, Z], -1).reshape(-1, 3); v[:, 2] += (fbm(v * 1.3, 4) - .5) * .12
        f = grid_faces(n, m); f = f[~ruined(v[f].mean(1))]; o = add("vault", v, f, "vault"); s = o.modifiers.new("s", "SOLIDIFY"); s.thickness, s.offset = .38, 1
        for sg in (1, -1):
            t = np.sin(np.linspace(-np.pi / 2, np.pi / 2, 170)); path = np.stack([CX + t * HALF, c + sg * t * L, SPRING + RISE * pointed(t) - .05], -1); d = np.array([-sg * L, HALF, 0]); sweep("rib", path, d / np.linalg.norm(d), moulding(.17, .24), "stone", joints=.6)
        boss = np.array([CX, c, SPRING + RISE - .15])
        if not ruined(boss):
            put(ROCKS[0], boss, (0, 0, 0), (.55, .55, .3))
    for y in [b[0] for b in bays] + [bays[-1][1]]:
        t = np.sin(np.linspace(-np.pi / 2, np.pi / 2, 190)); sweep("transverse", np.stack([CX + t * HALF, 0 * t + y, SPRING + RISE * pointed(t) - .08], -1), (0, 1, 0), moulding(.42, .36), "stone", joints=.7)
    n, m = 120, 50; q, r = np.meshgrid(np.linspace(0, np.pi, n), np.linspace(0, 1, m)); v = np.stack([CX + np.cos(q) * r * APSE[0], Y1 + np.sin(q) * r * APSE[1], SPRING + RISE * pointed(r)], -1).reshape(-1, 3); o = add("dome", v, grid_faces(n, m), "vault"); s = o.modifiers.new("s", "SOLIDIFY"); s.thickness, s.offset = .35, -1
    for k in range(1, 8):
        q = math.pi * k / 8; t = 1 - np.linspace(0, 1, 90) ** 1.5; t = t[::-1]; sweep("dome_rib", np.stack([CX + math.cos(q) * t * APSE[0], Y1 + math.sin(q) * t * APSE[1], SPRING + RISE * pointed(t) - .08], -1), (-math.sin(q), math.cos(q), 0), moulding(.16, .24), "stone", joints=.6)


def architecture(d):
    piers = [b["center"] for b in d["graybox"] if b["kind"] == "pillar"]; broken = [p["position"] for p in d["placements"] if p["type"] == "pillar_broken"]
    for x, _, y in piers:
        pier(x, y)
    for x, _, y in broken:
        pier(x, y, 3.6)
    ys = sorted({round(p[2]) for p in piers} | {round(p[2]) for p in broken}); edges = [Y0] + ys + [Y1]; bays = list(zip(edges[:-1], edges[1:])); vaults(bays)
    for side, px, wx in ((-1, CX - HALF, 2.72), (1, CX + HALF, 36.28)):
        at = lambda u, px=px: (px, Y0 + u, math.pi / 2)                       # arcade and clerestory
        def hole(u, z):
            y = Y0 + u; h = np.zeros(np.shape(u), bool)
            for a, b in bays:
                c, L = (a + b) / 2, (b - a) / 2; t = (y - c) / L; inside = np.abs(t) <= 1; t = np.clip(t, -1, 1); ca = L - .95
                h |= inside & (np.abs(y - c) < ca) & (z < 6.6 + 4.2 * pointed((y - c) / ca)); h |= inside & (z > SPRING + RISE * pointed(t) + .1); h |= inside & (np.abs(y - c) < 1.5) & (z > 14.2) & (z < 18.4 + 2.6 * pointed((y - c) / 1.5))
            return h
        wall("clerestory", at, Y1 - Y0, 6.6, SPRING + RISE, hole, .8)
        for a, b in bays:
            c, L = (a + b) / 2, (b - a) / 2 - .95; t = np.sin(np.linspace(-np.pi / 2, np.pi / 2, 90))
            for off, r in ((0, .30), (.36, .16), (-.36, .16)):
                sweep("arcade", np.stack([0 * t + px + off, c + t * (L + .05), 6.6 + 4.2 * pointed(t)], -1), (1, 0, 0), moulding(r, r * .8), "stone", joints=.5)
            lancet(at, c - Y0, 3.0, 14.2, 18.4, 2.6)
        sweep("string", [(px - side * .42, y, 12.6) for y in np.linspace(Y0, Y1, 200)], (1, 0, 0), moulding(.16, .14), "stone")
        out = lambda u, wx=wx: (wx, Y0 + u, math.pi / 2); cs = [((a + b) / 2 - Y0) for a, b in bays]
        wall("aisle", out, Y1 - Y0 + .9, 0, 11.2, lambda u, z: np.any([(np.abs(u - c) < 1.3) & (z > 3.4) & (z < 7.4 + 2.1 * pointed((u - c) / 1.3)) for c in cs], 0), .56, False)
        for c in cs:
            lancet(out, c, 2.6, 3.4, 7.4, 2.1)
        for z, r in ((.18, .20), (2.9, .13)):
            sweep("plinth", [(wx - side * .26, y, z) for y in np.linspace(Y0, Y1, 200)], (1, 0, 0), moulding(r * .8, r), "stone", False)
        X, Y = np.meshgrid(np.linspace(min(px, wx), max(px, wx), 20), np.linspace(Y0, Y1, 160)); v = np.stack([X, Y, 11.3 - .02 * X * 0], -1).reshape(-1, 3); f = grid_faces(20, 160); f = f[~ruined(v[f].mean(1))]; o = add("aisle_roof", v, f, "vault"); s = o.modifiers.new("s", "SOLIDIFY"); s.thickness = .3
        for y in ys:
            t = np.sin(np.linspace(-np.pi / 2, np.pi / 2, 60)); w = abs(px - wx) / 2; sweep("aisle_arch", np.stack([(px + wx) / 2 + t * w, 0 * t + y, 7.8 + 3.0 * pointed(t)], -1), (0, 1, 0), moulding(.28, .25), "stone", joints=.5)
    # crossing wall in front of the apse, entrance wall
    front = lambda u: (2.2 + u, Y1 + .40, 0); wall("chancel", front, 34.6, 0, SPRING + RISE + 1, lambda u, z: ((np.abs(u + 2.2 - CX) < 13.7) & (z < 6.6)) | ((np.abs(u + 2.2 - CX) < HALF - .1) & (z < SPRING + RISE * pointed((u + 2.2 - CX) / HALF))), .7, False)
    wall("entrance", lambda u: (3 + u, Y0 - .55, 0), 33, 0, SPRING + RISE + 1, lambda u, z: (np.abs(u + 3 - CX) < 1.55) & (z < 3.4 + 1.6 * pointed((u + 3 - CX) / 1.55)), .55, False, .7)
    # apse: five tall windows, a door and a rose
    q = np.linspace(0, np.pi, 400); X, Y = CX + np.cos(q) * (APSE[0] + .3), Y1 + np.sin(q) * (APSE[1] + .3); S = np.concatenate([[0], np.cumsum(np.hypot(np.diff(X), np.diff(Y)))]); L = S[-1]
    def arc(u):
        a = float(np.interp(u, S, q)); return CX + math.cos(a) * (APSE[0] + .3), Y1 + math.sin(a) * (APSE[1] + .3), math.atan2(math.cos(a) * APSE[1], -math.sin(a) * APSE[0])
    cs = [L * k for k in (.13, .25, .37, .63, .75, .87)]; rose, rz, rr = L / 2, 9.2, 2.9
    wall("apse", arc, L, 0, SPRING + .3, lambda u, z: np.any([(np.abs(u - c) < 1.25) & (z > 3.2) & (z < 9.2 + 2.4 * pointed((u - c) / 1.25)) for c in cs] + [np.hypot(u - rose, z - rz) < rr, (np.abs(u - rose) < 1.55) & (z < 3.3 + 1.6 * pointed((u - rose) / 1.55))], 0), .56, False, .46)
    for c in cs:
        lancet(arc, c, 2.5, 3.2, 9.2, 2.4)
    x, y, _ = arc(rose); C = np.array([x, y - .05, rz]); ci = lambda r, c=(0, 0), n=72: [C + (c[0] + math.cos(t) * r, 0, c[1] + math.sin(t) * r) for t in np.linspace(0, 2 * np.pi, n, endpoint=False)]
    for r, w in ((rr + .05, .22), (rr - .28, .10), (1.15, .10), (.48, .09)):
        sweep("rose", ci(r), (0, 1, 0), moulding(w, w * .8), "stone", False, closed=True)
    for k in range(12):
        a = 2 * math.pi * k / 12; sweep("spoke", [C + (math.cos(a) * r, 0, math.sin(a) * r) for r in np.linspace(.48, rr - .2, 12)], (0, 1, 0), moulding(.075, .05), "stone", False); b = a + math.pi / 12; sweep("petal", ci(.40, (math.cos(b) * 2.12, math.sin(b) * 2.12), 30), (0, 1, 0), moulding(.06, .045), "stone", False, closed=True); sweep("petal", ci(.17, (math.cos(b) * .82, math.sin(b) * .82), 20), (0, 1, 0), moulding(.05, .035), "stone", False, closed=True)
    p = np.array(ci(rr)); add("rose_glass", np.vstack([p, [C]]), [(i, (i + 1) % 72, 72) for i in range(72)], "glass", False)
    for X0, yy in ((CX, Y0 - .3), (CX, y - .15)):
        t = np.sin(np.linspace(-np.pi / 2, np.pi / 2, 50)); sweep("portal", [(X0 - 1.6, yy, z) for z in np.linspace(0, 3.3, 20)] + [(X0 + k * 1.6, yy, 3.3 + 1.6 * float(pointed(k))) for k in t] + [(X0 + 1.6, yy, z) for z in np.linspace(3.3, 0, 20)], (0, 1, 0), moulding(.30, .20), "stone", False, .5)
    for yy, dy in ((Y0 - .9, -5), (y + .35, 5)):
        a0, a1 = min(yy, yy + dy), max(yy, yy + dy); v = [(X, Y, Z) for Z in (-.4, 6) for Y in (a0, a1) for X in (CX - 2.2, CX + 2.2)]; f = [(0, 1, 3, 2), (4, 5, 7, 6), (0, 4, 6, 2), (1, 3, 7, 5), (2, 3, 7, 6) if dy > 0 else (0, 1, 5, 4)]; add("passage", v, f, "vault", False); lamp((CX + .9, yy + dy * .6, 2.2), 45)
    for z in (.18, 2.8, 12.5):
        sweep("apse_string", [(CX + math.cos(a) * APSE[0], Y1 + math.sin(a) * APSE[1], z) for a in np.linspace(0, math.pi, 160) if z > 5 or abs(a - math.pi / 2) > .13], (0, 0, 1), moulding(.13, .17), "stone", False)


# --- ground, ruins, plants, props -------------------------------------------------------------------------------------

def inside(x, y):
    return 3.05 < x < 35.95 and Y0 - .6 < y < Y1 or (y >= Y1 and ((x - CX) / APSE[0]) ** 2 + ((y - Y1) / APSE[1]) ** 2 < 1)


def sink(x, y):
    n = float(fbm((x * .17, y * .17, 3.0), 3)); return -.085 * max(0, min(1, (n - .565) / .10))


def ground():
    y = Y0 - .7
    while y < Y1 + APSE[1]:
        d = random.uniform(.8, 1.15); x = 2.6 + random.uniform(0, .8)
        while x < 36.4:
            w = random.uniform(.8, 1.7); cx, cy = x + w / 2, y + d / 2; x += w
            hit = math.hypot((cx - 25) / 5.5, (cy - 42) / 5)
            if inside(cx, cy) and random.random() > (.30 if hit < 1 else .025):
                put(random.choice(SLABS), (cx, cy, -.070 + sink(cx, cy) + random.gauss(0, .008) - (.03 if hit < 1 else 0)), (random.gauss(0, .007 + (.03 if hit < 1 else 0)), random.gauss(0, .007 + (.03 if hit < 1 else 0)), random.choice((0, math.pi)) + random.gauss(0, .006)), (w * .985, d * .985, 1))
        y += d
    n, m = 260, 460; X, Y = np.meshgrid(np.linspace(2, 37, n), np.linspace(16.5, 76, m)); v = np.stack([X, Y, 0 * X], -1).reshape(-1, 3); v[:, 2] = -.12 + .07 * (fbm(v * 1.7, 5) - .5); add("dirt", v, grid_faces(n, m), "dirt")
    add("water", [(2, 16.5, -.052), (37, 16.5, -.052), (37, 76, -.052), (2, 76, -.052)], [(0, 1, 2, 3)], "water", False)


def rubble(d):
    for _ in range(520):                                                     # the heap below the hole, beside the route
        x, y = random.gauss(30.2, 1.9), random.gauss(44.2, 3.0)
        if not inside(x, y) or x < 24.5:
            continue
        k = math.exp(-((x - 31) / 2.6) ** 2 - ((y - 44.5) / 3.2) ** 2); s = random.random() ** 2.6 * .62 + .07; z = random.random() * 1.5 * k
        if random.random() < .42:
            put(random.choice(BLOCKS), (x, y, z + s * .2), [random.uniform(0, 6.28) for _ in range(3)], [s * random.uniform(.9, 1.5)] * 3)
        else:
            put(random.choice(ROCKS), (x, y, z + s * .2), [random.uniform(0, 6.28) for _ in range(3)], [s] * 3)
    for i, (x, y, r) in enumerate(((27.6, 41.4, .4), (26.3, 47.6, 1.2), (32.8, 49.6, 2.4))):       # fallen drums
        q = np.linspace(0, 2 * np.pi, 96, endpoint=False); z = np.linspace(-.62, .62, 26); R = .70 + .085 * np.maximum(0, np.cos(q * 8)) ; v = np.stack([np.broadcast_to(np.cos(q) * R, (26, 96)), np.broadcast_to(np.sin(q) * R, (26, 96)), np.broadcast_to(z[:, None], (26, 96))], -1).reshape(-1, 3); v *= (1 - .3 * np.clip(fbm(v * 2 + i * 7, 4) - .55, 0, 1))[:, None]
        f = grid_faces(96, 26, True).tolist() + [list(range(95, -1, -1)), list(range(25 * 96, 26 * 96))]; o = add("drum", v, f, "stone"); o.location, o.rotation_euler = (x, y, .62), (math.pi / 2 + .1, .2, r)
    for p in d["placements"]:
        if p["type"] == "rubble" and inside(p["position"][0], p["position"][2]):
            for _ in range(16):
                s = random.random() ** 2 * .26 + .05; put(random.choice(ROCKS), (p["position"][0] + random.gauss(0, .4), p["position"][2] + random.gauss(0, .4), s * .3), [random.uniform(0, 6.28) for _ in range(3)], [s] * 3)
    for _ in range(5200):                                                    # gravel gathers along walls, pillars and the heap
        r = random.random()
        if r < .45:
            x, y = random.choice((3.1 + abs(random.gauss(0, .5)), 35.9 - abs(random.gauss(0, .5)))), random.uniform(Y0, Y1)
        elif r < .8:
            x, y = random.gauss(28, 3.8), random.gauss(43.5, 4.6)
        else:
            x, y = random.uniform(3, 36), random.uniform(Y0, 73)
        if inside(x, y):
            s = random.random() ** 3 * .07 + .010; put(random.choice(PEBBLES), (x, y, s * .4 + sink(x, y)), [random.uniform(0, 6.28) for _ in range(3)], [s] * 3)


def leaves(name, P, N, size, mat):
    """One mesh of bent five-pointed leaves at P, facing N."""
    P, N = np.asarray(P, float), np.asarray(N, float); n = len(P)
    if not n:
        return
    N = N + rng.normal(0, .38, (n, 3)); N /= np.linalg.norm(N, axis=1, keepdims=True); d = np.array([0, 0, -1.0]) + rng.normal(0, .45, (n, 3)); d -= N * (d * N).sum(1, keepdims=True); d /= np.linalg.norm(d, axis=1, keepdims=True); s = np.cross(N, d); L = size * rng.uniform(.55, 1.35, n)
    shape = np.array([(0, 0, 0), (-.42, .12, .05), (-.24, .38, .02), (-.34, .66, .06), (0, 1.05, .12), (.34, .66, .06), (.24, .38, .02), (.42, .12, .05), (0, .45, -.05)]); v = (P[:, None] + (s[:, None] * shape[None, :, :1] + d[:, None] * shape[None, :, 1:2] + N[:, None] * -shape[None, :, 2:]) * L[:, None, None]).reshape(-1, 3)
    t = np.array([(8, i, i + 1) for i in range(7)] + [(8, 7, 0)]); f = (t[None] + np.arange(n)[:, None, None] * 9).reshape(-1, 3); add(name, v, f, mat)


def plants():
    P, N, stems = [], [], []
    def vine(p, n, side, steps, up=1.0, spread=.5, axis=None):
        p, n, side = np.array(p, float), np.array(n, float), np.array(side, float); a = random.gauss(0, .4); path = [p.copy()]
        for i in range(steps):
            a += random.gauss(0, .30); a *= .93; p = p + (np.array([0, 0, 1.0]) * math.cos(a) * up + side * math.sin(a)) * .11
            if axis is not None:
                r = p[:2] - axis; r /= np.linalg.norm(r); p[:2] = axis + r * (.97 if p[2] < .6 else .82); n = np.array([r[0], r[1], 0]); side = np.array([-r[1], r[0], 0])
            path.append(p.copy())
            for _ in range(random.randint(3, 6)):
                P.append(p + side * random.gauss(0, .13 * spread * 2) + np.array([0, 0, random.gauss(0, .10)]) + n * random.uniform(.03, .13)); N.append(n + (0, 0, .4))
            if random.random() < .022 and steps > 25:
                vine(p, n, side * random.choice((-1, 1)), int(steps * .55), up, spread, axis)
        stems.append(path)
    for _ in range(46):
        y = random.choice((random.gauss(47, 5), random.gauss(30, 7), random.uniform(Y0, Y1))); s = random.choice((-1, 1, 1))
        if Y0 < y < Y1:
            vine((36.0 if s > 0 else 3.0, y, 0), (-s, 0, 0), (0, 1, 0), random.randint(22, 75))
    for (x, y, k) in ((31, 36, 16), (31, 55, 13), (8, 36, 8), (8, 45, 5), (31, 26, 9), (8, 26, 5)):
        for _ in range(k):
            a = random.uniform(0, 6.28); vine((x + math.cos(a) * .80, y + math.sin(a) * .80, .2), (math.cos(a), math.sin(a), 0), (-math.sin(a), math.cos(a), 0), random.randint(18, 80), 1, .30, np.array([x, y], float))
    hang = 0; tries = 0                                                      # ivy that hangs from the broken edge
    while hang < 70 and tries < 6000:
        tries += 1; u, t = random.uniform(-1, 1), random.uniform(-1, 1); a, b = random.choice(((36, 45), (45, 55))); q = np.array([CX + u * HALF, (a + b) / 2 + t * (b - a) / 2, SPRING + RISE * float(np.maximum(pointed(u), pointed(t)))])
        if ruined(q, .09) and not ruined(q, .0):
            hang += 1; vine(q, (random.gauss(0, 1), random.gauss(0, 1), 0), (1, 0, 0), random.randint(8, 46), -1, .22)
    leaves("ivy", P, N, .125, "ivy")
    cu = bpy.data.curves.new("stems", "CURVE"); cu.dimensions = "3D"; cu.bevel_depth, cu.bevel_resolution = .012, 1; cu.materials.append(M["wood"])
    for s in stems:
        q = cu.splines.new("POLY"); q.points.add(len(s) - 1); q.points.foreach_set("co", np.c_[np.array(s), np.ones(len(s))].ravel())
    bpy.context.scene.collection.objects.link(bpy.data.objects.new("stems", cu))
    for name, count, mat, h0 in (("grass", 3400, "grass", .30), ("dry", 900, "dead", .24)):
        V, F = [], []
        for _ in range(count):
            r = random.random(); x, y = (random.choice((3.15 + abs(random.gauss(0, .30)), 35.85 - abs(random.gauss(0, .30)))), random.uniform(Y0, Y1)) if r < .5 else (random.gauss(27.5, 3.4), random.gauss(43, 4)) if r < .92 else (random.uniform(4, 35), random.uniform(19, 72))
            if not inside(x, y):
                continue
            for _ in range(random.randint(7, 17)):
                a, h, l = random.uniform(0, 6.28), h0 * random.uniform(.4, 1.5), random.uniform(.1, .7); bx, by = x + random.gauss(0, .045), y + random.gauss(0, .045); w = .0055; dx, dy = math.cos(a), math.sin(a); k = len(V)
                for t in (0, .35, .7, 1):
                    o = l * h * t * t; ww = w * (1 - t * .92); V += [(bx + dx * o - dy * ww, by + dy * o + dx * ww, h * t - .06), (bx + dx * o + dy * ww, by + dy * o - dx * ww, h * t - .06)]
                F += [(k + 2 * i, k + 2 * i + 1, k + 2 * i + 3, k + 2 * i + 2) for i in range(3)]
        add(name, V, F, mat)
    A = [(x, y) for x, y in ((random.uniform(4, 35), random.uniform(19, 72)) for _ in range(5200)) if inside(x, y)]; leaves("litter", [(x, y, .012 + sink(x, y) * .6 + random.random() * .01) for x, y in A], [(0, 0, 1)] * len(A), .075, "dead")


def lathe(name, prof, mat, n=28):
    p = np.array(prof, float); q = np.linspace(0, 2 * np.pi, n, endpoint=False); v = np.stack([np.cos(q)[None] * p[:, :1], np.sin(q)[None] * p[:, :1], np.broadcast_to(p[:, 1:], (len(p), n))], -1).reshape(-1, 3); return add(name, v, grid_faces(n, len(p), True), mat, scene=False).data


def lamp(p, e, c=(1, .50, .20), r=.05):
    l = bpy.data.lights.new("fire", "POINT"); l.energy, l.color, l.shadow_soft_size = e, c, r; o = bpy.data.objects.new("fire", l); o.location = p; bpy.context.scene.collection.objects.link(o)


def box(name, c, s, mat, rot=(0, 0, 0)):
    o = put(stone_block(name, (1, 1, 1), 3, 8, .02, mat), c, rot, s); return o


def props(d, lo=Y0 - .5, hi=75.0, crowns=True):
    flame = lathe("flame", [(0, 0), (.018, .012), (.026, .04), (.018, .085), (.006, .13), (0, .15)], "flame", 12); wax = [lathe("candle", [(0, 0), (.055, .0), (.042, .02), (.036, h * .9), (.038, h), (.02, h - .012), (0, h - .02)], "wax", 16) for h in (.12, .20, .30, .42)]
    hs = (.12, .20, .30, .42)
    def candles(x, y, z, n, spread, power=5):
        for _ in range(n):
            a, b, k = random.gauss(0, spread), random.gauss(0, spread), random.randrange(4); put(wax[k], (x + a, y + b, z), (0, 0, random.random() * 6)); put(flame, (x + a, y + b, z + hs[k]), (0, 0, 0), (.75, .75, .75))
        lamp((x, y, z + .55), power * n)
    bowl = lathe("cresset", [(0, -.42), (.022, -.40), (.026, -.10), (.075, -.06), (.13, .02), (.15, .10), (.135, .10), (.10, .02), (0, .0)], "iron")
    for p in d["placements"]:
        x, z, y = p["position"]; t = p["type"]
        if not (lo < y < hi):
            continue
        if t == "torch_wall":
            s = Vector((CX - x, (62 - y) if 62 < y < 75 else 0, 0)).normalized(); q = Vector((x, y, z)) + s * .22; put(bowl, q)
            for _ in range(5):
                put(flame, q + Vector((random.gauss(0, .035), random.gauss(0, .035), .04)), (0, 0, 0), [random.uniform(1.4, 2.4)] * 3)
            lamp(q + Vector((0, 0, .32)) + s * .06, 60)
        elif t == "candle_cluster":
            candles(x, y, z, 12, .17)
        elif t == "banner_torn":
            if y > Y1 and abs(x - CX) < 4.5:                                 # the rose window stays free
                continue
            yaw = -math.radians(p["yaw"]); n, m, W, H = 40, 110, 1.5, 4.6; U, V = np.meshgrid(np.linspace(-.5, .5, n), np.linspace(0, 1, m)); w = .10 * np.sin(U * 15 + V * 2) * (.25 + V) + .12 * (fbm(np.stack([U * 3, V * 4, 0 * U + x], -1)) - .5); v = np.stack([U * W, w + .16, 7.1 - V * H], -1).reshape(-1, 3); f = grid_faces(n, m); e = np.stack([U * 6, V * 0, 0 * U + y], -1).reshape(-1, 3); k = V.ravel() < .97 - .30 * fbm(e, 5); h = fbm(v * 3 + y, 3) < .69; f = f[(k & h)[f].all(1)]; o = add("banner", v, f, "banner"); o.rotation_euler, o.location = (0, 0, yaw + math.pi), (x, y, 0)
        elif t == "broken_bench":
            r = -math.radians(p["yaw"]) + random.gauss(0, .2); R = Matrix.Rotation(r, 3, "Z")
            for c, s, k in (((0, 0, .45), (1.9, .42, .06), .04), ((0, .20, .78), (1.9, .05, .42), .1), ((-.85, 0, .22), (.07, .42, .44), 0), ((.80, 0, .20), (.07, .42, .40), .1)):
                box("bench", Vector((x, y, 0)) + R @ Vector(c), s, "wood", (k, k, r))
        elif t == "altar_grand":
            for c, s in (((0, 0, .12), (3.4, 2.2, .24)), ((0, 0, .34), (2.8, 1.7, .22)), ((0, 0, .85), (2.0, .85, .85)), ((0, 0, 1.36), (2.4, 1.1, .18))):
                box("altar", (x + c[0], y - .6, c[2]), s, "stone")
            candles(x - .7, y - .6, 1.45, 9, .12, 7); candles(x + .75, y - .6, 1.45, 8, .10, 7); candles(x - 1.5, y - 1.2, .24, 10, .16); candles(x + 1.5, y - 1.1, .24, 10, .16)
    for y in (31, 58) if crowns else ():                                                       # iron crown lights on chains
        c = np.array([CX, y, 8.4])
        for r, z in ((1.7, 0), (.95, .75)):
            sweep("crown", [c + (math.cos(q) * r, math.sin(q) * r, z) for q in np.linspace(0, 2 * np.pi, 72, endpoint=False)], (0, 0, 1), [(-.06, -.02), (.06, -.02), (.06, .02), (-.06, .02)], "iron", False, closed=True)
            for k in range(int(r * 9)):
                q = 2 * math.pi * k / int(r * 9); p = c + (math.cos(q) * r, math.sin(q) * r, z + .05); put(wax[1], p)
                if random.random() < .75:
                    put(flame, p + (0, 0, .20), (0, 0, 0), (.8, .8, .8))
        for k in range(4):
            q = math.pi * k / 2 + .4; sweep("strut", [c + (math.cos(q) * 1.7 * (1 - t), math.sin(q) * 1.7 * (1 - t), 2.0 * t) for t in np.linspace(0, 1, 8)], (0, 0, 1) if False else (-math.sin(q), math.cos(q), 0), moulding(.018, .018), "iron", False)
        o = [lathe("x", [(0, 0), (0, .01)], "iron", 3)]; bpy.data.meshes.remove(o[0]); link = sweep("link", [(math.cos(q) * .045, 0, math.sin(q) * .085) for q in np.linspace(0, 2 * np.pi, 20, endpoint=False)], (0, 1, 0), moulding(.014, .014), "iron", False, closed=True); link.location = c + (0, 0, 2.0)
        for i in range(1, 104):
            put(link.data, c + (0, 0, 2.0 + .138 * i), (0, 0, math.pi / 2 * (i % 2)))
        lamp(c + (0, 0, .7), 420, r=.5)


# --- light, camera ----------------------------------------------------------------------------------------------------

SHOTS = {"hero": ((15.2, 19.2, 1.7), (21.6, 52, 11.2), 17, (1920, 1080)), "aisle": ((10.6, 20.5, 1.5), (29.5, 46, 6.6), 22, (1920, 1080)), "detail": ((23.4, 36.6, 1.1), (30.4, 45.5, 1.9), 30, (1920, 1080)), "apse": ((23.8, 52.0, 1.6), (18.4, 74, 7.6), 22, (1920, 1080))}


def atmosphere():
    s = bpy.context.scene; w = bpy.data.worlds.new("sky"); s.world = w; b = w.node_tree.nodes["Background"]; b.inputs[0].default_value, b.inputs[1].default_value = (.50, .68, 1, 1), 3.4
    t = w.node_tree; lp, mx, bg, wo = t.nodes.new("ShaderNodeLightPath"), t.nodes.new("ShaderNodeMixShader"), t.nodes.new("ShaderNodeBackground"), next(n for n in t.nodes if n.type == "OUTPUT_WORLD")
    bg.inputs[0].default_value, bg.inputs[1].default_value = (.42, .60, .86, 1), .95; t.links.new(lp.outputs["Is Camera Ray"], mx.inputs[0]); t.links.new(b.outputs[0], mx.inputs[1]); t.links.new(bg.outputs[0], mx.inputs[2]); t.links.new(mx.outputs[0], wo.inputs[0])       # the eye sees a calmer sky than the one that lights the room
    k = bpy.data.lights.new("skylight", "AREA"); k.energy, k.color, k.size = 1500, (.66, .80, 1), 9; q = bpy.data.objects.new("skylight", k); q.location = (28, 44.5, 23); q.visible_camera = False; s.collection.objects.link(q)
    l = bpy.data.lights.new("sun", "SUN"); l.energy, l.color, l.angle = 48, (1, .80, .56), .011; o = bpy.data.objects.new("sun", l); s.collection.objects.link(o); o.rotation_euler = Vector((.60, .30, .74)).to_track_quat("Z", "Y").to_euler()
    m = bpy.data.materials.new("fog"); t = m.node_tree; t.nodes.clear(); a, v = t.nodes.new("ShaderNodeOutputMaterial"), t.nodes.new("ShaderNodeVolumeScatter"); v.inputs["Color"].default_value, v.inputs["Density"].default_value, v.inputs["Anisotropy"].default_value = (.93, .95, 1, 1), .0048, .5; t.links.new(v.outputs[0], a.inputs["Volume"]); M["fog"] = m
    p = [(x, y, z) for z in (-.3, 27) for y in (16, 76) for x in (1.5, 37.5)]; add("fog", p, [(0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5)], "fog", False)


def cuboid(c, s):
    v = [(c[0] + i * s[0] / 2, c[1] + j * s[1] / 2, c[2] + k * s[2] / 2) for k in (-1, 1) for j in (-1, 1) for i in (-1, 1)]; return v, [(0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5)]


def annex(d):
    """The rooms before and behind the hall, straight from the map: stone walls, slabs, steps and ceilings. Only the engine export needs them."""
    for b in d["graybox"]:
        (x, z, y), (w, h, l) = b["center"], b["size"]
        a, e = y - l / 2, y + l / 2
        if a >= 17.2 and e <= 75.2:
            continue
        a, e = (a, min(e, 17.3)) if a < 17.2 else (max(a, 75.2), e); y, l = (a + e) / 2, e - a      # the hall has its own walls and floor
        if b["kind"] == "wall":
            n, t = max(w, l), min(w, l); at = (lambda u, x=x, y=y, n=n: (x - n / 2 + u, y, 0)) if w >= l else (lambda u, x=x, y=y, n=n: (x, y - n / 2 + u, math.pi / 2)); wall("annex", at, n, z - h / 2, 6.25 if 75 < y < 79 else z + h / 2 + .3, thick=t, ruin=False)
        elif b["kind"] in ("floor", "stair"):
            nx, ny = max(1, round(w / 1.15)), max(1, round(l / 1.15)); add("annex_bed", *cuboid((x, y, z - .06), (w, l, h - .12)), "dirt", False)
            for i in range(nx):
                for j in range(ny):
                    put(random.choice(SLABS), (x - w / 2 + w * (i + .5) / nx, y - l / 2 + l * (j + .5) / ny, z + h / 2 - .075 + random.gauss(0, .004)), (random.gauss(0, .004), random.gauss(0, .004), random.choice((0, math.pi))), (w / nx * .985, l / ny * .985, 1))
    for c, s in (((19.5, 7.5, 7.9), (11, 11, .4)), ((19.5, 15.2, 6.4), (5, 5.0, .4)), ((19.5, 77.6, 6.4), (5, 4.8, .4)), ((19.5, 84.5, 6.9), (11, 11, .4))):
        add("annex_roof", *cuboid(c, s), "vault", False)
    for y, z in ((12.5, 6.2), (79.5, 6.2)):                                  # the map leaves the space above the two doors open
        wall("lintel", lambda u, y=y: (17.4 + u, y, 0), 4.2, z, 8.1 if y < 20 else 7.0, thick=1.0, ruin=False)
    torches = [{"type": "torch_wall", "position": q} for q in ((23.92, 2.65, 6.5), (15.08, 2.65, 10.6), (23.92, 2.65, 10.6), (15.08, 1.9, 82.5), (23.92, 1.9, 82.5), (15.08, 1.9, 87), (23.92, 1.9, 87))]
    e = {"placements": d["placements"] + torches}; props(e, -1, Y0 - .5, False); props(e, 75.0, 99, False)


def route(d, out):
    """Can a body as wide as the boss walk from the start to the boss, the chest and the goal, past walls, pillars and every stone that has collision?"""
    from collections import deque
    s = json.loads((out / "scene.json").read_text(encoding="utf-8")); g = d["grid"]; W, H, k, R = g["width"], g["height"], 4, .55; open_ = np.repeat(np.repeat(np.array([c in (1, 3) for c in g["cells"]]).reshape(H, W), k, 0), k, 1); X, Y = np.meshgrid((np.arange(W * k) + .5) / k, (np.arange(H * k) + .5) / k)
    bad = ~open_; near = bad.copy()
    for i in range(-3, 4):
        for j in range(-3, 4):
            if math.hypot(i, j) / k <= R:
                near |= np.roll(np.roll(bad, i, 0), j, 1)
    for x in s["instances"]:
        if x["solid"]:
            for t in x["transforms"]:
                if t[2] - max(t[7:]) * .6 < 1.8:
                    near |= np.hypot(X - t[1], Y - t[0]) < R + max(t[7:]) * .62
    for x, y in ((27.6, 41.4), (26.3, 47.6), (32.8, 49.6)):
        near |= np.hypot(X - x, Y - y) < R + .95
    cell = lambda q: (int(q[2] * k), int(q[0] * k)); goals = {p["kind"]: cell(p["position"]) for p in d["placements"] if p["kind"] in ("player_spawn", "boss", "treasure", "goal")}; start = goals.pop("player_spawn"); seen, todo = {start}, deque([start])
    while todo:
        a, b = todo.popleft()
        for q in ((a + 1, b), (a - 1, b), (a, b + 1), (a, b - 1)):
            if q not in seen and 0 <= q[0] < H * k and 0 <= q[1] < W * k and not near[q]:
                seen.add(q); todo.append(q)
    return {"reachable": {n: any((a + i, b + j) in seen for i in range(-4, 5) for j in range(-4, 5)) for n, (a, b) in goals.items()}, "body_radius_m": R}


def export_unreal(d, out):
    sys.path.insert(0, str(Path(__file__).resolve().parent)); from highpoly_export import export; annex(d)
    for o in [o for o in bpy.context.scene.objects if o.name.startswith("passage")]:
        bpy.data.objects.remove(o)
    views = {n: {"at": [l[1], l[0], l[2]], "to": [t[1], t[0], t[2]], "fov": round(math.degrees(2 * math.atan(18 / f)), 2)} for n, (l, t, f, _) in SHOTS.items()}
    ys = sorted({round(b["center"][2]) for b in d["graybox"] if b["kind"] == "pillar"}); e = [Y0] + ys + [Y1]; cs = [(a + b) / 2 for a, b in zip(e[:-1], e[1:])]
    r = export(out, {"toward": [.30, .60, .74], "watts": 48, "color": [1, .87, .70]}, {"views": views, "sun_windows": [
        {"y": CX + HALF, "centers": cs, "half": 1.5, "sill": 14.2, "spring": 18.4, "rise": 2.6}, {"y": 36.28, "centers": cs, "half": 1.3, "sill": 3.4, "spring": 7.4, "rise": 2.1}]}); return {**r, "route": route(d, out)}


def render(out, shots, samples, scale):
    s = bpy.context.scene; p = bpy.context.preferences.addons["cycles"].preferences; p.compute_device_type = "OPTIX"; p.get_devices()
    for d in p.devices:
        d.use = d.type == "OPTIX"
    s.render.engine = "CYCLES"; c = s.cycles; c.device, c.samples, c.use_denoising, c.denoiser, c.max_bounces, c.diffuse_bounces, c.volume_bounces, c.transparent_max_bounces, c.sample_clamp_indirect, c.adaptive_threshold = "GPU", samples, True, "OPENIMAGEDENOISE", 8, 4, 0, 12, 6, .02
    s.render.use_persistent_data = True; s.view_settings.view_transform = "AgX"; s.view_settings.look = "AgX - Medium High Contrast"; s.view_settings.exposure = .75; cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); s.collection.objects.link(cam); s.camera = cam; done = {}
    for n in shots:
        t = time.time(); loc, to, lens, res = SHOTS[n]; cam.location, cam.data.lens, cam.data.clip_end = loc, lens, 300; cam.rotation_euler = (Vector(to) - Vector(loc)).to_track_quat("-Z", "Y").to_euler(); s.render.resolution_x, s.render.resolution_y, s.render.resolution_percentage = *res, int(scale * 100); s.render.filepath = str(out / f"{n}.png"); bpy.ops.render.render(write_still=True); done[n] = round(time.time() - t, 1)
    return done


def check(d):
    """Share of the arena's walkable cells whose centre is covered by walls or pillars."""
    g = d["grid"]; W = g["width"]; block = {(int(b["center"][0] + i), int(b["center"][2] + j)) for b in d["graybox"] if b["kind"] == "pillar" for i in (-.5, .5) for j in (-.5, .5)}; cells = [(x + .5, z + .5) for z in range(18, 74) for x in range(W) if g["cells"][z * W + x] == 1 and (x, z) not in block]; low = np.array([(x, y, r) for x, y, z, r in PLACED if z < 2.0 and r > 0]); bad = [c for c in cells if (np.hypot(low[:, 0] - c[0], low[:, 1] - c[1]) < low[:, 2] + .25).any()]
    return {"walkable_cells": len(cells), "blocked_by_walls": len(bad), "blocked": bad[:12]}


def misfit(d):
    """Why this map does not fit. Vaults, windows and apse are drawn for one hall size, so another size would give a broken building."""
    if d["map_type"] != "boss_arena":
        return f"map_type is {d['map_type']}, not boss_arena"
    size = [d["bounds_min"][0], d["bounds_min"][2], d["bounds_max"][0], d["bounds_max"][2]]
    if size != [2, 2, 37, 90]:
        return f"the hall is x {size[0]}..{size[2]}, z {size[1]}..{size[3]}, not x 2..37, z 2..90"
    odd = [b["center"] for b in d["graybox"] if b["kind"] == "pillar" and (b["center"][0] not in (CX - HALF, CX + HALF) or not Y0 < b["center"][2] < Y1)]
    return f"pillars outside the two rows: {odd[:4]}" if odd else ""


def main():
    a = sys.argv[sys.argv.index("--") + 1:]; d = json.loads(Path(a[0]).read_text(encoding="utf-8")); out = Path(a[1]).resolve(); out.mkdir(parents=True, exist_ok=True); samples, scale, shots = int(a[2]) if len(a) > 2 else 128, float(a[3]) if len(a) > 3 else 1, a[4].split(",") if len(a) > 4 else ["hero"]
    if why := misfit(d):
        raise SystemExit("MISFIT " + why)
    global BLOCKS, SLABS, ROCKS, PEBBLES
    t = time.time(); bpy.ops.wm.read_factory_settings(use_empty=True); materials()
    BLOCKS = [stone_block(f"block{i}", (1.1, .5, .5), i) for i in range(14)]; SLABS = [stone_block(f"slab{i}", (1, 1, .16), i + 40, 18, .035, "floor") for i in range(14)]; ROCKS = [rock(f"rock{i}", i) for i in range(10)]; PEBBLES = [rock(f"pebble{i}", 50 + i, 7) for i in range(6)]
    architecture(d); ground(); before = set(bpy.context.scene.objects); rubble(d)
    for o in set(bpy.context.scene.objects) - before:
        o["rubble"] = 1
    plants(); props(d)
    if shots == ["unreal"]:
        c = check(d); r = {**export_unreal(d, out), **c, "seconds": round(time.time() - t, 1)}; (out / "result.json").write_text(json.dumps(r, indent=1), encoding="utf-8"); print("RESULT " + json.dumps(r)); return
    atmosphere(); built = round(time.time() - t, 1); objs = bpy.context.scene.objects; tri = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) if o.data.users == 1 else 0 for o in objs if o.type == "MESH"); shared = {}
    for o in objs:
        if o.type == "MESH" and o.data.users > 1:
            shared[o.data.name] = shared.get(o.data.name, 0) + 1
    tri += sum(n * 2 * len(bpy.data.meshes[k].polygons) for k, n in shared.items()); result = {"build_seconds": built, "objects": len(objs), "triangles_shown": tri, **check(d)}; print("BUILT " + json.dumps(result), flush=True)
    result["render_seconds"] = render(out, shots, samples, scale); (out / "result.json").write_text(json.dumps(result, indent=1), encoding="utf-8"); print("RESULT " + json.dumps(result))


main()
