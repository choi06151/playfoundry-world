"""Shared helpers for the headless Blender scripts (Blender 4.2+, tested with 5.2)."""
import sys

import bpy


def args():
    return sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def material(name, rgb, rough=0.85):
    m = bpy.data.materials.get(name)
    if m:
        return m
    m = bpy.data.materials.new(name); m.use_nodes = True
    p = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    p.inputs["Base Color"].default_value = (*rgb, 1); p.inputs["Roughness"].default_value = rough
    m.diffuse_color = (*rgb, 1)
    return m


def mesh_object(name, verts, faces, mat=None, collection=None):
    me = bpy.data.meshes.new(name); me.from_pydata(verts, [], faces); me.validate(); me.update()
    if mat:
        me.materials.append(mat)
    o = bpy.data.objects.new(name, me); (collection or bpy.context.scene.collection).objects.link(o)
    return o


def box(cx, cy, cz, sx, sy, sz):
    """Vertices and outward faces of a box, Blender axes (Z up)."""
    v = [(cx + a * sx / 2, cy + b * sy / 2, cz + c * sz / 2) for c in (-1, 1) for b in (-1, 1) for a in (-1, 1)]
    return v, [(0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5)]


def export_glb(path):
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", export_apply=True, export_yup=True)


def render(path, target, distance, size=900):
    """Workbench preview from a raised corner."""
    from mathutils import Vector
    s = bpy.context.scene; t = Vector(target)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); s.collection.objects.link(cam); cam.data.clip_end = 5000
    cam.location = t + Vector((0.6, -0.8, 0.9)).normalized() * distance; cam.rotation_euler = (t - cam.location).to_track_quat("-Z", "Y").to_euler()
    s.camera = cam; s.render.engine = "BLENDER_WORKBENCH"; s.display.shading.light = "STUDIO"; s.display.shading.color_type = "MATERIAL"; s.display.shading.show_cavity = True
    s.render.resolution_x = size; s.render.resolution_y = int(size * 0.7); s.render.filepath = path
    bpy.ops.render.render(write_still=True); bpy.data.objects.remove(cam)
