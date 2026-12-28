"""map_data.json -> GLB with floors, walls, platforms, terrain and proxy props.
blender --background --factory-startup --python-exit-code 1 --python map_to_glb.py -- map_data.json out.glb [preview.png]"""
import json, math, os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
from ws_common import args, box, export_glb, material, mesh_object, render, reset

src, out, *rest = args()
m = json.load(open(src, encoding="utf-8"))
if m.get("format") != "worldstudio.map":
    sys.exit("not a worldstudio map")
if m.get("voxels") or m.get("cube_world"):
    sys.exit("voxel and cube worlds are not supported by the Blender adapter; use the Unity adapter")
reset()
COLORS = {"floor": (.34, .33, .36), "wall": (.22, .21, .25), "pillar": (.4, .38, .4), "platform": (.45, .5, .58), "stair": (.38, .36, .38), "door": (.45, .3, .16), "ceiling": (.2, .2, .22), "cover": (.36, .33, .3)}


def yup(p):  # left-handed Y up (map) -> right-handed Z up (Blender)
    return p[0], p[2], p[1]


groups = {}
for b in m["graybox"]:
    if b["kind"] == "ceiling":
        continue
    v, f = groups.setdefault(b["kind"], ([], [])); (cx, cy, cz), (sx, sy, sz) = yup(b["center"]), yup(b["size"])
    bv, bf = box(0, 0, 0, sx, sy, sz); a = -math.radians(b.get("yaw") or 0); n = len(v)
    v += [(cx + x * math.cos(a) - y * math.sin(a), cy + x * math.sin(a) + y * math.cos(a), cz + z) for x, y, z in bv]; f += [tuple(i + n for i in q) for q in bf]
for k, (v, f) in groups.items():
    mesh_object("WS_" + k, v, f, material("ws_" + k, COLORS.get(k, (.5, .5, .5))))

t = m.get("terrain")
if t:
    n, d, o, h = t["resolution"], t["spacing"], t["origin"], t["heights"]
    v = [(o[0] + x * d, o[2] + z * d, o[1] + h[z * n + x]) for z in range(n) for x in range(n)]
    f = [(z * n + x, z * n + x + 1, (z + 1) * n + x + 1, (z + 1) * n + x) for z in range(n - 1) for x in range(n - 1)]
    names = t.get("biome_names") or ["ground"]; bio = t.get("biomes") or [0] * (n * n)
    ob = mesh_object("WS_terrain", v, f); pal = {"snow": (.92, .95, .98), "rock": (.42, .41, .4), "forest": (.2, .36, .18), "beach": (.78, .7, .48), "grass": (.36, .52, .24)}
    for i, b in enumerate(names):
        ob.data.materials.append(material("ws_biome_" + b, next((c for k, c in pal.items() if k in b), (.4, .5, .3))))
    ob.data.polygons.foreach_set("material_index", [bio[z * n + x] for z in range(n - 1) for x in range(n - 1)]); ob.data.polygons.foreach_set("use_smooth", [True] * len(f))

KIND = {"enemy": (.75, .15, .12), "boss": (.9, .05, .1), "treasure": (.95, .75, .2), "shop": (.3, .75, .4), "checkpoint": (.3, .7, .95), "vegetation": (.2, .45, .2), "landmark": (.6, .7, .85), "key": (1, .85, .3), "goal": (.95, .95, .95)}
cache = {}
for p in m["placements"]:
    if p["kind"] in ("player_spawn", "light", "decal") or (p.get("radius") or 0) <= 0:
        continue
    key = (p["kind"], p["type"], round(p["radius"], 2), round(p.get("height") or .5, 2))
    if key not in cache:
        r, hh = key[2], max(.1, key[3]); bv, bf = box(0, 0, hh / 2, r * 1.6, r * 1.6, hh); me = bpy.data.meshes.new(p["type"]); me.from_pydata(bv, [], bf); me.materials.append(material("ws_kind_" + p["kind"], KIND.get(p["kind"], (.42, .37, .32)))); cache[key] = me
    ob = bpy.data.objects.new(p["id"], cache[key]); ob.location = yup(p["position"]); ob.rotation_euler[2] = -math.radians(p.get("yaw") or 0); bpy.context.scene.collection.objects.link(ob)
os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True); export_glb(out)
if rest:
    a, b = m["bounds_min"], m["bounds_max"]; render(rest[0], ((a[0] + b[0]) / 2, (a[2] + b[2]) / 2, a[1]), max(b[0] - a[0], b[2] - a[2]) * 1.35)
print("WORLDSTUDIO_OK", len(bpy.data.objects))
