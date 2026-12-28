"""map_data.json -> new Unreal level (graybox boxes, PlayerStart, lights, tagged proxies). UE 5.x editor Python.

Headless: worldstudio export --engine unreal   (needs unreal.project), or
  UnrealEditor-Cmd <x.uproject> -run=pythonscript -script=<this file> -unattended -nullrhi
Paths come from the environment, because -script= cannot carry spaces safely:
  WORLDSTUDIO_MAP     map_data.json (required)
  WORLDSTUDIO_RESULT  result JSON (optional)
  WORLDSTUDIO_FOLDER  content folder, default /Game/WorldStudio
An existing level is never overwritten: the name gets the next free number."""
import json
import os
import traceback

import unreal

CM = 100.0
SKIP_KINDS = {"ceiling"}
MAX_ACTORS = 6000


def pos(p):
    """Metres, Y up, Z forward -> centimetres, Z up, X forward. Both systems are left-handed, so no mirroring."""
    return unreal.Vector(p[2] * CM, p[0] * CM, p[1] * CM)


def scale(s):
    return unreal.Vector(max(s[2], .01), max(s[0], .01), max(s[1], .01))  # the engine cube is 1 m


def yaw(d):
    return unreal.Rotator(roll=0, pitch=0, yaw=d.get("yaw") or 0)


def free_name(folder, name):
    path, n = f"{folder}/{name}", 1
    while unreal.EditorAssetLibrary.does_asset_exist(path):
        n += 1
        path = f"{folder}/{name}_{n}"
    return path


def run():
    with open(os.environ["WORLDSTUDIO_MAP"], encoding="utf-8") as f:
        m = json.load(f)
    if m.get("format") != "worldstudio.map":
        raise ValueError("not a worldstudio map")
    unsupported = [k for k in ("voxels", "cube_world", "terrain", "tilemap") if m.get(k)]
    if not m.get("graybox"):
        raise ValueError(f"map has no graybox boxes; {unsupported} is not supported by the Unreal adapter")

    levels = unreal.get_editor_subsystem(unreal.LevelEditorSubsystem)
    actors = unreal.get_editor_subsystem(unreal.EditorActorSubsystem)
    safe = "".join(c if c.isalnum() else "_" for c in m["level_name"])
    path = free_name(os.environ.get("WORLDSTUDIO_FOLDER", "/Game/WorldStudio"), safe)
    if not levels.new_level(path):
        raise RuntimeError(f"could not create level {path}")

    cube = unreal.load_asset("/Engine/BasicShapes/Cube")
    count, warnings = {}, [f"{k} data was not imported" for k in unsupported]

    def add(cls, p, r, label, folder, tags=()):
        a = actors.spawn_actor_from_class(cls, p, r)
        if a is None:
            raise RuntimeError(f"could not spawn {label}")
        a.set_actor_label(label)
        a.set_folder_path(unreal.Name("WorldStudio/" + folder))
        a.tags = [unreal.Name(t) for t in tags]
        count[folder] = count.get(folder, 0) + 1
        return a

    def add_box(p, r, s, label, folder, tags, collide=True):
        a = add(unreal.StaticMeshActor, p, r, label, folder, tags)
        c = a.static_mesh_component
        c.set_static_mesh(cube)
        a.set_actor_scale3d(s)
        if not collide:
            c.set_collision_enabled(unreal.CollisionEnabled.NO_COLLISION)
        return a

    boxes = [b for b in m["graybox"] if b["kind"] not in SKIP_KINDS]
    if len(boxes) > MAX_ACTORS:
        raise ValueError(f"{len(boxes)} boxes exceed the limit of {MAX_ACTORS} actors")
    for i, b in enumerate(boxes):
        add_box(pos(b["center"]), yaw(b), scale(b["size"]), f"{b['kind']}_{i:04d}", "Graybox/" + b["kind"], ["worldstudio", b["kind"], b.get("room") or ""])

    for p in m["placements"]:
        kind, at, tags = p["kind"], pos(p["position"]), ["worldstudio", p["kind"], p["type"], p["id"]]
        if kind == "player_spawn":
            at.z += 100
            add(unreal.PlayerStart, at, yaw(p), p["id"], "Gameplay", tags)
        elif kind == "light":
            a = add(unreal.PointLight, at, yaw(p), p["id"], "Lighting", tags)
            a.point_light_component.set_editor_property("attenuation_radius", max(4.0, p.get("radius") or 0) * CM * 2)
        else:
            r, h = p.get("radius") or 0, max(.1, p.get("height") or .5)
            if r <= 0:
                add(unreal.TargetPoint, at, yaw(p), p["id"], "Gameplay/" + kind, tags)
                continue
            at.z += h * CM / 2
            add_box(at, yaw(p), unreal.Vector(r * 1.6, r * 1.6, h), p["id"], ("Environment/" if kind in ("prop", "vegetation", "landmark") else "Gameplay/") + kind, tags, collide=kind in ("prop", "landmark"))

    sun = add(unreal.DirectionalLight, unreal.Vector(0, 0, 2000), unreal.Rotator(roll=0, pitch=-50, yaw=35), "Sun", "Lighting")
    sun.light_component.set_editor_property("intensity", 3.0)
    add(unreal.SkyLight, unreal.Vector(0, 0, 2000), unreal.Rotator(), "Sky", "Lighting")
    if not levels.save_current_level():
        raise RuntimeError("the level could not be saved")

    # read back what was really stored, in the engine
    spawned = [a for a in actors.get_all_level_actors() if "worldstudio" in [str(t) for t in a.tags]]
    lo, hi = m["bounds_min"], m["bounds_max"]
    out = [a.get_actor_label() for a in spawned if not (lo[2] * CM - 200 <= a.get_actor_location().x <= hi[2] * CM + 200 and lo[0] * CM - 200 <= a.get_actor_location().y <= hi[0] * CM + 200)]
    want = len(boxes) + len(m["placements"])
    ok = len(spawned) == want and not out and sum(isinstance(a, unreal.PlayerStart) for a in spawned) >= 1
    return {"success": ok, "engine": unreal.SystemLibrary.get_engine_version(), "level": path, "evidence": "engine_measured", "actors_expected": want, "actors_found": len(spawned), "out_of_bounds": out[:20], "counts": count, "warnings": warnings}


try:
    result = run()
except Exception as e:  # the caller only sees the result file
    result = {"success": False, "message": str(e), "trace": traceback.format_exc()}
target = os.environ.get("WORLDSTUDIO_RESULT")
if target:
    with open(target, "w", encoding="utf-8") as f:
        json.dump(result, f, indent=2)
print("WORLDSTUDIO_RESULT " + json.dumps(result))
if not result["success"]:
    unreal.log_error(result.get("message", "verification failed"))
