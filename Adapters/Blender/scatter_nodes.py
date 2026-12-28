"""Geometry Nodes scatter built by script: Poisson-disk points on a ground mesh, slope mask, random scale and yaw. Saves a .blend whose modifier stays editable.
blender --background --factory-startup --python-exit-code 1 --python scatter_nodes.py -- out.blend [min_distance] [density] [seed]"""
import math, os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
from ws_common import args, material, mesh_object, render, reset

out, *r = args(); dist = float(r[0]) if r else 1.2; dens = float(r[1]) if len(r) > 1 else 1.0; seed = int(r[2]) if len(r) > 2 else 1
reset(); n = 60
h = lambda x, y: 2.2 * math.sin(x * .17 + seed) * math.cos(y * .13) + .6 * math.sin(x * .5 + y * .4)
ground = mesh_object("ground", [(x - n / 2, y - n / 2, h(x, y)) for y in range(n + 1) for x in range(n + 1)], [(y * (n + 1) + x, y * (n + 1) + x + 1, (y + 1) * (n + 1) + x + 1, (y + 1) * (n + 1) + x) for y in range(n) for x in range(n)], material("ground", (.34, .45, .25)))
v = [(0, 0, 0)] + [(.45 * math.cos(i * math.pi / 3), .45 * math.sin(i * math.pi / 3), .35) for i in range(6)] + [(0, 0, 2)]
tree = mesh_object("tree", v, [(0, (i + 1) % 6 + 1, i + 1) for i in range(6)] + [(i + 1, (i + 1) % 6 + 1, 7) for i in range(6)], material("tree", (.15, .32, .17))); tree.location = (0, 0, -50)

g = bpy.data.node_groups.new("WS_Scatter", "GeometryNodeTree"); g.is_modifier = True; I = g.interface
I.new_socket("Geometry", in_out="INPUT", socket_type="NodeSocketGeometry")
for name, kind, val in (("Min Distance", "NodeSocketFloat", dist), ("Density", "NodeSocketFloat", dens), ("Seed", "NodeSocketInt", seed), ("Max Slope Cos", "NodeSocketFloat", .9)):
    I.new_socket(name, in_out="INPUT", socket_type=kind).default_value = val
I.new_socket("Geometry", in_out="OUTPUT", socket_type="NodeSocketGeometry")
N = lambda t: g.nodes.new(t); L = g.links.new
gi, go, dp, inst, ob, joinn = N("NodeGroupInput"), N("NodeGroupOutput"), N("GeometryNodeDistributePointsOnFaces"), N("GeometryNodeInstanceOnPoints"), N("GeometryNodeObjectInfo"), N("GeometryNodeJoinGeometry")
dp.distribute_method = "POISSON"; ob.inputs["Object"].default_value = tree; ob.transform_space = "ORIGINAL"
nor, sep, cmp = N("GeometryNodeInputNormal"), N("ShaderNodeSeparateXYZ"), N("FunctionNodeCompare"); cmp.data_type = "FLOAT"; cmp.operation = "GREATER_THAN"
rs, ry, comb = N("FunctionNodeRandomValue"), N("FunctionNodeRandomValue"), N("ShaderNodeCombineXYZ"); rs.data_type = ry.data_type = "FLOAT"
fl = lambda node, name: next(s for s in node.inputs if s.name == name and s.type == "VALUE" and s.enabled)
fl(rs, "Min").default_value = .7; fl(rs, "Max").default_value = 1.4; fl(ry, "Max").default_value = math.tau; out_f = lambda node: next(s for s in node.outputs if s.type == "VALUE" and s.enabled)
L(gi.outputs["Geometry"], dp.inputs["Mesh"]); L(gi.outputs["Min Distance"], dp.inputs["Distance Min"]); L(gi.outputs["Density"], dp.inputs["Density Max"]); L(gi.outputs["Seed"], dp.inputs["Seed"])
L(nor.outputs[0], sep.inputs[0]); L(sep.outputs["Z"], fl(cmp, "A")); L(gi.outputs["Max Slope Cos"], fl(cmp, "B")); L(cmp.outputs[0], dp.inputs["Selection"])
L(dp.outputs["Points"], inst.inputs["Points"]); L(ob.outputs["Geometry"], inst.inputs["Instance"]); L(out_f(rs), inst.inputs["Scale"]); L(out_f(ry), comb.inputs["Z"]); L(comb.outputs[0], inst.inputs["Rotation"])
L(gi.outputs["Geometry"], joinn.inputs[0]); L(inst.outputs[0], joinn.inputs[0]); L(joinn.outputs[0], go.inputs[0])
mod = ground.modifiers.new("Scatter", "NODES"); mod.node_group = g
dg = bpy.context.evaluated_depsgraph_get(); pts = [i.matrix_world.translation.copy() for i in dg.object_instances if i.is_instance]
gap = min(((a - b).length for k, a in enumerate(pts) for b in pts[k + 1:]), default=0)
os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True); bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(out)); render(os.path.splitext(os.path.abspath(out))[0] + ".png", (0, 0, 0), 75)
print(f"WORLDSTUDIO_OK instances={len(pts)} closest={gap:.3f} wanted>={dist}")
if not pts or gap < dist * .98:
    sys.exit(1)
