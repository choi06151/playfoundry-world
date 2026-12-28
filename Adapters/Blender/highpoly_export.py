"""Scene of highpoly_cathedral.py -> files that Adapters/Unreal/import_highpoly.py reads. Runs inside Blender.

meshes/*.glb   geometry, already turned into Unreal's axes: Blender (x, y, z) becomes Unreal (y, x, z)
textures/*.png tileable stone data (noise masks and a normal map); the materials themselves are written again in Unreal
scene.json     what stands where: single meshes, instances, lights
Repeated meshes stay instances, so 14,000 stones cost 14 meshes."""
import json
import struct
import zlib

import bpy
import numpy as np

TILE = 3.0                                                                    # metres that one stone texture covers
SOLID = 0.24                                                                  # rubble from this size stops a character
SWAP = np.array([[0, 1, 0], [1, 0, 0], [0, 0, 1]], float)
SPLIT = {"ivy", "grass", "dead"}                                              # one big mesh of small parts: cut into cells of 12 m


def arrays(o, dg):
    """Vertices, normals, triangles in Unreal's axes and centimetre-free metres."""
    e = o.evaluated_get(dg); m = e.to_mesh(); m.calc_loop_triangles(); n = len(m.vertices); t = np.empty(len(m.loop_triangles) * 3, np.int32)
    v = np.empty(n * 3, np.float32); m.vertices.foreach_get("co", v); v = v.reshape(-1, 3)
    if len(m.polygons) and m.polygons[0].use_smooth:
        m.loop_triangles.foreach_get("vertices", t); k = np.empty(n * 3, np.float32); m.vertices.foreach_get("normal", k); k = k.reshape(-1, 3)
    else:
        lt = np.empty(len(t), np.int32); m.loop_triangles.foreach_get("vertices", lt); v = v[lt]; f = np.cross(v[1::3] - v[0::3], v[2::3] - v[0::3]); k = np.repeat(f / np.maximum(np.linalg.norm(f, axis=1, keepdims=True), 1e-9), 3, 0).astype(np.float32); t = np.arange(len(lt), dtype=np.int32)
    e.to_mesh_clear(); return v, k, t.reshape(-1, 3)


def glb(path, v, n, t):
    """glTF is right-handed and Y-up. The importer turns (x, y, z) into (x, z, y), so Unreal (a, b, c) is written as (a, c, b): one reflection, and Blender -> Unreal is another. The winding is therefore the one of Blender turned once."""
    q = lambda p: np.stack([p[:, 1], p[:, 2], p[:, 0]], -1).astype("<f4")
    P, N, I = q(v), q(n), t.astype("<u4").ravel(); parts = [P.tobytes(), N.tobytes(), I.tobytes()]; off = np.concatenate([[0], np.cumsum([len(x) for x in parts])]).tolist(); blob = b"".join(parts)
    j = {"asset": {"version": "2.0"}, "scene": 0, "scenes": [{"nodes": [0]}], "nodes": [{"mesh": 0, "name": path.stem}], "meshes": [{"name": path.stem, "primitives": [{"attributes": {"POSITION": 0, "NORMAL": 1}, "indices": 2}]}], "buffers": [{"byteLength": len(blob)}],
         "bufferViews": [{"buffer": 0, "byteOffset": off[i], "byteLength": len(parts[i]), "target": 34963 if i == 2 else 34962} for i in range(3)],
         "accessors": [{"bufferView": 0, "componentType": 5126, "count": len(P), "type": "VEC3", "min": P.min(0).tolist(), "max": P.max(0).tolist()}, {"bufferView": 1, "componentType": 5126, "count": len(N), "type": "VEC3"}, {"bufferView": 2, "componentType": 5125, "count": len(I), "type": "SCALAR"}]}
    s = json.dumps(j).encode(); s += b" " * (-len(s) % 4); path.write_bytes(struct.pack("<III", 0x46546C67, 2, 28 + len(s) + len(blob)) + struct.pack("<II", len(s), 0x4E4F534A) + s + struct.pack("<II", len(blob), 0x004E4942) + blob)


def png(path, a):
    a = (np.clip(a, 0, 1) * 255 + .5).astype(np.uint8); h, w, c = a.shape; raw = np.concatenate([np.zeros((h, 1), np.uint8), a.reshape(h, -1)], 1).tobytes(); chunk = lambda k, d: struct.pack(">I", len(d)) + k + d + struct.pack(">I", zlib.crc32(k + d))
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, {3: 2, 4: 6}[c], 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 3)) + chunk(b"IEND", b""))


def tile_noise(size, cells, octaves, rough, seed):
    """Gradient noise that repeats at the edge; mean .5, about the spread of Blender's noise node."""
    u = np.arange(size) / size; out, total = np.zeros((size, size)), 0; g = np.random.default_rng(seed)
    for k in range(octaves):
        c = cells * 2 ** k
        if c > size // 2:
            break
        a = g.uniform(0, 2 * np.pi, (c, c)); gx, gy = np.cos(a), np.sin(a); p = u * c; i = p.astype(int); f = p - i; s = f * f * f * (f * (f * 6 - 15) + 10); j = (i + 1) % c
        d = lambda yi, xi, fy, fx: gx[np.ix_(yi, xi)] * fx[None] + gy[np.ix_(yi, xi)] * fy[:, None]
        top = d(i, i, f, f) * (1 - s)[None] + d(i, j, f, f - 1) * s[None]; bot = d(j, i, f - 1, f) * (1 - s)[None] + d(j, j, f - 1, f - 1) * s[None]; out += (top * (1 - s)[:, None] + bot * s[:, None]) * rough ** k; total += rough ** k
    return np.clip(.5 + out / total * 1.25, 0, 1)


def pits(size, cells, seed):
    g = np.random.default_rng(seed); P = g.random((cells, cells, 2)); u = np.arange(size) / size * cells; i = u.astype(int); f = u - i; best = np.full((size, size), 9.0)
    for a in (-1, 0, 1):
        for b in (-1, 0, 1):
            q = P[np.ix_((i + a) % cells, (i + b) % cells)]; best = np.minimum(best, np.hypot(q[..., 1] + b - f[None], q[..., 0] + a - f[:, None]))
    t = np.clip((.16 - best) / .14, 0, 1); return t * t * (3 - 2 * t)


def textures(out, size=2048):
    mid, fine, big = tile_noise(size, 8, 8, .68, 1), tile_noise(size, 72, 5, .7, 2), tile_noise(size, 3, 6, .6, 3); t = np.clip((mid - .45) / .15, 0, 1); pit = pits(size, 51, 4) * t * t * (3 - 2 * t)
    png(out / "stone_masks.png", np.stack([mid, fine, pit, big], -1)); h = (.7 * mid + .3 * fine - .5 * pit) * .016; px = TILE / size; dx, dy = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) / (2 * px), (np.roll(h, -1, 0) - np.roll(h, 1, 0)) / (2 * px); n = np.stack([-dx, -dy, np.ones_like(dx)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True); png(out / "stone_normal.png", n * .5 + .5)


def quat(R):
    """Rotation matrix -> x, y, z, w."""
    k = np.array([[R[0, 0] - R[1, 1] - R[2, 2], 0, 0, 0], [R[0, 1] + R[1, 0], R[1, 1] - R[0, 0] - R[2, 2], 0, 0], [R[0, 2] + R[2, 0], R[1, 2] + R[2, 1], R[2, 2] - R[0, 0] - R[1, 1], 0], [R[2, 1] - R[1, 2], R[0, 2] - R[2, 0], R[1, 0] - R[0, 1], np.trace(R)]]) / 3
    return np.linalg.eigh(k)[1][:, -1]


def export(out, sun, extra=None):
    for d in ("meshes", "textures"):
        (out / d).mkdir(parents=True, exist_ok=True)
        for f in (out / d).glob("*.*"):
            f.unlink()
    dg = bpy.context.evaluated_depsgraph_get(); single, shared, lights, total = {}, {}, [], 0
    for o in bpy.context.scene.objects:
        if o.type == "LIGHT" and o.data.type == "POINT":
            p = o.matrix_world.translation; lights.append({"at": [p.y, p.x, p.z], "watts": o.data.energy, "color": list(o.data.color), "radius": o.data.shadow_soft_size})
        elif o.type in ("MESH", "CURVE"):
            mat = o.data.materials[0].name; M = np.array(o.matrix_world)
            if o.type == "MESH" and o.data.users > 1:
                T = SWAP @ M[:3, :3] @ SWAP; s = np.linalg.norm(T, axis=0); solid = bool(o.get("rubble")) and float(s.max()) >= SOLID; r = shared.setdefault((o.data.name, solid), {"object": o, "material": mat, "items": []}); r["items"].append([*(SWAP @ M[:3, 3]), *quat(T / s), *s])
                continue
            v, n, t = arrays(o, dg)
            if not len(t):
                continue
            v = v @ M[:3, :3].T + M[:3, 3]; n = n @ np.linalg.inv(M[:3, :3]); n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9); solid = bool(o.get("rubble"))
            if mat in SPLIT:
                c = v[t].mean(1); key = np.floor(c[:, :2] / 12).astype(int)
                for a, b in np.unique(key, axis=0):
                    f = t[(key == (a, b)).all(1)]; ids, inv = np.unique(f, return_inverse=True); single.setdefault((mat, a, b, 0, False), []).append((v[ids], n[ids], inv.reshape(-1, 3)))
            else:
                c = (v.min(0) + v.max(0)) / 2; single.setdefault((mat, *np.floor(c / (12, 12, 9)).astype(int), solid), []).append((v, n, t))
    scene = {"format": "worldstudio.highpoly", "format_version": "1.0", "tile_metres": TILE, "meshes": [], "instances": [], "lights": lights, "sun": sun, **(extra or {})}
    for (mat, a, b, c, solid), parts in sorted(single.items()):
        base = np.concatenate([[0], np.cumsum([len(p[0]) for p in parts])]); v, n, t = np.vstack([p[0] for p in parts]), np.vstack([p[1] for p in parts]), np.vstack([p[2] + base[i] for i, p in enumerate(parts)]); name = f"SM_{mat}_{a}_{b}_{c}{'_solid' if solid else ''}".replace("-", "m"); glb(out / "meshes" / f"{name}.glb", v, n, t); total += len(t); scene["meshes"].append({"name": name, "material": mat, "triangles": len(t), "solid": solid})
    done = set()
    for (key, solid), r in sorted(shared.items()):
        name = "SM_i_" + key.replace(".", "_")
        if name not in done:
            v, n, t = arrays(r["object"], dg); glb(out / "meshes" / f"{name}.glb", v, n, t); done.add(name); r["object"]["tris"] = len(t)
        scene["instances"].append({"name": name, "material": r["material"], "solid": solid, "transforms": np.round(np.array(r["items"]), 5).tolist()}); total += len(r["items"]) * int(r["object"].get("tris", 0))
    textures(out / "textures"); scene["triangles_shown"] = total; (out / "scene.json").write_text(json.dumps(scene), encoding="utf-8")
    return {"meshes": len(scene["meshes"]) + len(done), "instances": sum(len(i["transforms"]) for i in scene["instances"]), "lights": len(lights), "triangles_shown": total}
