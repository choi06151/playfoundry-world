"""scene.json of Adapters/Blender/highpoly_export.py -> dresses a level that import_map.py made. UE 5.8 editor Python, headless.

  WORLDSTUDIO_SCENE   scene.json (required)
  WORLDSTUDIO_LEVEL   the level to dress, for example /Game/Maps/World/AAA_Cathedral (required)
  WORLDSTUDIO_RESULT  result JSON (optional)
The boxes of the map stay in the level as invisible collision. Repeating it replaces what an earlier run placed. Meshes that exist are kept unless WORLDSTUDIO_REIMPORT=1.
Units are physical (lux, candela, nits) and exposure is fixed, so the picture does not depend on where the player looks."""
import json
import os
import traceback

import unreal

CM = 100.0
WATT = 683.0                       # Blender's watts to photometric units, the factor of the glTF standard
TAG = "worldstudio_highpoly"
mel, eal, tools = unreal.MaterialEditingLibrary, unreal.EditorAssetLibrary, unreal.AssetToolsHelpers.get_asset_tools()
P = unreal.MaterialProperty
NO_NANITE = {"glass", "water", "flame"}
NAVE = 17.5                        # metres; the nave starts here
NO_SHADOW = {"glass", "water", "flame"}


def lin(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return [x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4 for x in c]


def f3(c):
    return "float3(%.5f,%.5f,%.5f)" % tuple(c)


# --- files -> assets --------------------------------------------------------------------------------------------------

def import_files(files, folder, options=None):
    rows = []
    for f in files:
        t = unreal.AssetImportTask()
        for k, v in {"filename": f, "destination_path": folder, "automated": True, "replace_existing": True, "save": False}.items():
            t.set_editor_property(k, v)
        if options:
            t.set_editor_property("options", options)
        rows.append(t)
    tools.import_asset_tasks(rows)


def mesh_options(nanite):
    p = unreal.InterchangeGenericAssetsPipeline()
    p.set_editor_property("use_source_name_for_asset", True)
    m, c = p.get_editor_property("mesh_pipeline"), p.get_editor_property("common_meshes_properties")
    p.get_editor_property("material_pipeline").set_editor_property("import_materials", False)
    p.get_editor_property("material_pipeline").get_editor_property("texture_pipeline").set_editor_property("import_textures", False)
    m.set_editor_property("build_nanite", nanite)
    m.set_editor_property("collision", False)
    m.set_editor_property("generate_lightmap_u_vs", False)
    c.set_editor_property("recompute_normals", False)
    o = unreal.InterchangePipelineStackOverride()
    o.add_pipeline(p)
    return o


def find_mesh(folder, name):
    for path in (f"{folder}/{name}", f"{folder}/{name}/{name}", f"{folder}/StaticMeshes/{name}", f"{folder}/{name}/StaticMeshes/{name}"):
        if eal.does_asset_exist(path):
            return unreal.load_asset(path)
    return None


def textures(src, folder):
    import_files([f"{src}/textures/{n}.png" for n in ("stone_masks", "stone_normal")], folder)
    masks, normal = (unreal.load_asset(f"{folder}/{n}") for n in ("stone_masks", "stone_normal"))
    for t, c in ((masks, unreal.TextureCompressionSettings.TC_BC7), (normal, unreal.TextureCompressionSettings.TC_NORMALMAP)):
        t.set_editor_property("srgb", False)
        t.set_editor_property("compression_settings", c)
        t.set_editor_property("flip_green_channel", False)
    return masks, normal


# --- materials --------------------------------------------------------------------------------------------------------

class Graph:
    def __init__(self, folder, name, **props):
        path = f"{folder}/{name}"
        self.m = unreal.load_asset(path) if eal.does_asset_exist(path) else tools.create_asset(name, folder, unreal.Material, unreal.MaterialFactoryNew())
        mel.delete_all_material_expressions(self.m)
        for k, v in props.items():
            self.m.set_editor_property(k, v)
        self.x = -400

    def node(self, cls, **props):
        self.x -= 40
        e = mel.create_material_expression(self.m, getattr(unreal, "MaterialExpression" + cls), self.x, 0)
        for k, v in props.items():
            e.set_editor_property(k, v)
        return e

    def link(self, a, b, pin="", out=""):
        if not mel.connect_material_expressions(a, out, b, pin):
            raise RuntimeError(f"{self.m.get_name()}: cannot connect {a.get_name()}.{out} to {b.get_name()}.{pin}")

    def custom(self, code, size, **inputs):
        """HLSL with named inputs. An input is an expression or (expression, output pin)."""
        e = self.node("Custom", code=code, output_type=getattr(unreal.CustomMaterialOutputType, f"CMOT_FLOAT{size}"))
        rows = []
        for n in inputs:
            i = unreal.CustomInput()
            i.set_editor_property("input_name", n)
            rows.append(i)
        e.set_editor_property("inputs", rows)
        for n, v in inputs.items():
            self.link(v[0] if isinstance(v, tuple) else v, e, n, v[1] if isinstance(v, tuple) else "")
        return e

    def out(self, e, prop, pin=""):
        if not mel.connect_material_property(e, pin, prop):
            raise RuntimeError(f"{self.m.get_name()}: cannot connect {prop}")

    def metres(self):
        w, d = self.node("WorldPosition"), self.node("Divide", const_b=CM)
        self.link(w, d, "A")
        return d

    def uv(self, p, r, g, b, scale):
        m, s = self.node("ComponentMask", r=r, g=g, b=b, a=False), self.node("Multiply", const_b=scale)
        self.link(p, m)
        self.link(m, s, "A")
        return s

    def sample(self, tex, uv, normal=False):
        t = self.node("TextureSample", texture=tex, sampler_type=unreal.MaterialSamplerType.SAMPLERTYPE_NORMAL if normal else unreal.MaterialSamplerType.SAMPLERTYPE_LINEAR_COLOR, sampler_source=unreal.SamplerSourceMode.SSM_WRAP_WORLD_GROUP_SETTINGS)
        self.link(uv, t, "UVs")
        return t

    def done(self, *usages):
        for u in usages:
            mel.set_base_material_usage(self.m, u, True)
        errors = mel.recompile_material(self.m)
        if errors:
            raise RuntimeError(f"{self.m.get_name()}: {list(errors)[:3]}")
        return self.m


RAMP = "#define RMP(v,lo,hi) smoothstep(0.0,1.0,saturate(((v)-(lo))/((hi)-(lo))))\n"
END = "\n#undef RMP"
SHARED = "float3 w=pow(abs(N),4.0); w/=dot(w,1.0); float4 m=MX*w.x+MY*w.y+MZ*w.z; float mid=m.r, fine=m.g, pit=m.b;\n"
MOSS = "float ms=saturate(RMP(N.z*.32+Big*.75+mid*.45,.80,1.02)*lerp(.35,1.0,RMP(W.z,9.0,0.0))*MOSS);\nfloat damp=RMP(Big+mid*.3,.60,.74)*WET;\n"
COLOR = RAMP + SHARED + """float3 c=lerp(CA,CB,RMP(mid,.30,.70));
c=lerp(c,c*lerp(float3(.52,.50,.50),float3(1.18,1.10,1.0),RND),.55);
c=lerp(c,c*WARM,RMP(Big,.42,.62)*.45);
c=lerp(c,DARK,RMP(Str,.54,.74)*RMP(N.z,.5,.1)*.5);
c=lerp(c,PIT,pit*.7);
c*=lerp(.7,1.0,RMP(mid,.18,.42));
""" + MOSS + """c=lerp(c,lerp(MA,MB,fine),ms);
c=lerp(c,c*float3(.35,.35,.37),damp);
BRICK
TINT
float r=saturate(lerp(.72,.95,RMP(mid,.3,.7))-damp*.55);
return float4(c,r);""" + END
BRICKS = """bool flat_=abs(N.z)>.6; float along=flat_?W.y:(abs(N.x)>abs(N.y)?W.y:W.x), up_=flat_?W.x:W.z;
float2 q=float2(along/.9+.5*fmod(abs(floor(up_/.42)),2.0),up_/.42); float2 e=(.5-abs(frac(q)-.5))*float2(.9,.42);
float mo=1.0-smoothstep(.006,.030,min(e.x,e.y));
"""
NORMAL = SHARED + """float3 d=float3(0,NX.x,NX.y)*w.x+float3(NY.x,0,NY.y)*w.y+float3(NZ.x,NZ.y,0)*w.z;
BRICK
return normalize(N+d*STRENGTH);"""


def tint(sun, windows):
    """Sunlight takes the colour of the glass it came through: follow the ray back to the window it passes. Shadow maps cannot do this, so the stone does.
    Only faces turned to the sun, and nothing under the roof of the vestibule: torches would show the pattern there."""
    code = "float3 D=" + f3(sun) + "; float lit=smoothstep(.02,.2,dot(N,D))*step(%s,W.x);\n" % NAVE
    for w in windows:
        code += f"if(W.y<{w['y']}-.1){{ float3 h=W+D*(({w['y']}-W.y)/D.y); float s=9; " + " ".join(f"s=min(s,abs(h.x-{c}));" for c in w["centers"]) + f" float u=saturate(s/{w['half']}); float top={w['spring']}+{w['rise']}*sqrt(max(0,1-pow((u+.25)/1.25,2)))/.98;\nif(s<{w['half']}&&h.z>{w['sill']}&&h.z<top){{ float2 p=h.xz*5.2; {GLASS_CELLS} c*=lerp(1.0,g*3.2,.85*(1.0-lead)*lit); }} }}\n"
    return code


def stone(folder, name, tex, a, b, moss, wet, bricks=False, instanced=False, strength=.9):
    masks, normal = tex
    g = Graph(folder, name, tangent_space_normal=False)
    w, n = g.metres(), g.node("VertexNormalWS")
    planes = {"X": (False, True, True), "Y": (True, False, True), "Z": (True, True, False)}
    uv = {k: g.uv(w, *v, 1 / 3.0) for k, v in planes.items()}
    m = {"M" + k: (g.sample(masks, v), "RGBA") for k, v in uv.items()}
    big = g.sample(masks, g.custom("return float2(P.x+P.z*.5,P.y+P.z*.7)/8.6;", 2, P=w))
    streak = g.sample(masks, g.custom("return float2((P.x+P.y)*.56,P.z*.028);", 2, P=w))
    code = COLOR
    for k, v in {"CA": f3(lin(a)), "CB": f3(lin(b)), "WARM": f3(lin("8c7a60")), "DARK": f3(lin("15130f")), "PIT": f3(lin("0f0d0a")), "MA": f3(lin("1d2912")), "MB": f3(lin("5c682c")), "MOSS": f"{moss:.2f}", "WET": f"{wet:.2f}", "RND": "Rnd" if instanced else ".55"}.items():
        code = code.replace(k, v)
    code = code.replace("TINT", SUNLIT)
    code = code.replace("BRICK", BRICKS + "c=lerp(c," + f3(lin("0c0a08")) + ",mo*.8);" if bricks else "")
    c = g.custom(code, 4, W=w, N=n, Big=(big, "A"), Str=(streak, "R"), **m, **({"Rnd": g.node("PerInstanceRandom")} if instanced else {}))
    k = {f"N{a_}": (g.sample(normal, v, True), "RGB") for a_, v in uv.items()}
    tilt = BRICKS + "float2 s=(frac(q)-.5); d+=(e.x<e.y?float3(0,sign(s.x),0):float3(sign(s.y),0,0))*mo*.8*abs(N.z);" if bricks else ""
    nn = g.custom(NORMAL.replace("BRICK", tilt).replace("STRENGTH", f"{strength:.2f}"), 3, W=w, N=n, **m, **k)
    rgb, rough = g.node("ComponentMask", r=True, g=True, b=True, a=False), g.node("ComponentMask", r=False, g=False, b=False, a=True)
    g.link(c, rgb)
    g.link(c, rough)
    g.out(rgb, P.MP_BASE_COLOR)
    g.out(rough, P.MP_ROUGHNESS)
    g.out(nn, P.MP_NORMAL)
    g.out(g.node("Constant", r=.35), P.MP_SPECULAR)
    return g.done(*USE)


CELLS = """float2 i=floor(p),f=frac(p); float d1=9,d2=9; float2 id=0;
for(int a=-1;a<=1;a++) for(int b=-1;b<=1;b++){ float2 g=float2(a,b); float2 h=frac(sin(float2(dot(i+g,float2(127.1,311.7)),dot(i+g,float2(269.5,183.3))))*43758.5453); float d=length(g+h*.9-f); if(d<d1){d2=d1;d1=d;id=i+g;} else if(d<d2) d2=d; }
float r=frac(sin(dot(id,float2(12.9898,78.233)))*43758.5453); float lead=1.0-smoothstep(.05,.09,d2-d1);
float3 g=r<.143?CA:r<.286?CB:r<.429?CC:r<.571?CD:r<.714?CE:r<.857?CF:CG;
"""
for _k, _h in zip(("CA", "CB", "CC", "CD", "CE", "CF", "CG"), ("081c5c", "123f8c", "0b2f6e", "a8161c", "0a4a5e", "c87a18", "1a1450")):
    CELLS = CELLS.replace(_k, f3(lin(_h)))
GLASS = "float2 t=float2(-N.y,N.x); t*=sign(t.x+t.y*.5+.0001); float2 p=float2(dot(P.xy,t),P.z)*5.2;\n" + CELLS.replace("float2 g=float2(a,b)", "float2 o=float2(a,b)").replace("i+g", "i+o").replace("length(g+", "length(o+") + """float hole=Big+r*.16>.70?0.0:1.0;
float grime=lerp(.45,1.5,smoothstep(.3,.7,M));
return float4(g*(1.0-lead)*grime*NITS*lerp(1.0,3.2,saturate((P.y-28.0)/3.0)),hole);"""


def simple(folder, name, color, rough, metal=0.0, emissive=None, **props):
    g = Graph(folder, name, **props)
    g.out(g.node("Constant3Vector", constant=unreal.LinearColor(*color, 1)), P.MP_BASE_COLOR)
    g.out(g.node("Constant", r=rough), P.MP_ROUGHNESS)
    g.out(g.node("Constant", r=metal), P.MP_METALLIC)
    if emissive:
        g.out(g.node("Constant3Vector", constant=unreal.LinearColor(*emissive, 1)), P.MP_EMISSIVE_COLOR)
    return g.done(*USE)


def mottled(folder, name, masks, a, b, rough, scale, metal=None, subsurface=0.0, stretch=None, **props):
    """Two colours mixed by the stone noise: wood, iron, cloth and leaves."""
    if subsurface:
        props.update(shading_model=unreal.MaterialShadingModel.MSM_TWO_SIDED_FOLIAGE, two_sided=True)
    g = Graph(folder, name, **props)
    s = stretch or (1, 1, 1)
    t = g.sample(masks, g.custom(f"return float2(P.x*{s[0]}+P.z*.37*{s[2]},P.y*{s[1]}+P.z*.61*{s[2]})*{scale};", 2, P=g.metres()))
    c = g.custom(f"return lerp({f3(lin(a))},{f3(lin(b))},smoothstep(.3,.7,M));", 3, M=(t, "R"))
    g.out(c, P.MP_BASE_COLOR)
    g.out(g.node("Constant", r=rough), P.MP_ROUGHNESS)
    if metal is not None:
        g.out(g.custom(f"return {metal}*(1-smoothstep(.4,.6,M));", 1, M=(t, "R")), P.MP_METALLIC)
    if subsurface:
        k = g.node("Multiply", const_b=subsurface)
        g.link(c, k, "A")
        g.out(k, P.MP_SUBSURFACE_COLOR)
    return g.done(*USE)


def materials(folder, tex):
    masks, out = tex[0], {}
    for n, a in {"stone": ("5f594e", "a1967f", .4, .2), "floor": ("4a463f", "787060", .45, .85), "vault": ("57524a", "857c6b", .25, .3, True), "dirt": ("1d1812", "372d20", .8, .8)}.items():
        out[n, False] = stone(folder, f"M_{n}", tex, *a)
        if n in ("stone", "floor"):
            out[n, True] = stone(folder, f"M_{n}_i", tex, *a, instanced=True)
    g = Graph(folder, "M_glass", blend_mode=unreal.BlendMode.BLEND_MASKED, two_sided=True)
    w = g.metres()
    big, m = (g.sample(masks, g.custom(f"return float2(P.x+P.y,P.z)*{s};", 2, P=w)) for s in (.18, .5))
    c = g.custom(GLASS.replace("NITS", "1500.0"), 4, P=w, N=g.node("VertexNormalWS"), Big=(big, "A"), M=(m, "R"))
    rgb, a = g.node("ComponentMask", r=True, g=True, b=True, a=False), g.node("ComponentMask", r=False, g=False, b=False, a=True)
    g.link(c, rgb)
    g.link(c, a)
    g.out(rgb, P.MP_EMISSIVE_COLOR)
    g.out(a, P.MP_OPACITY_MASK)
    g.out(g.node("Constant3Vector", constant=unreal.LinearColor(.01, .01, .012, 1)), P.MP_BASE_COLOR)
    g.out(g.node("Constant", r=.25), P.MP_ROUGHNESS)
    out["glass", False] = g.done(*USE)
    out["mortar", False] = simple(folder, "M_mortar", lin("1b1814"), 1.0)
    out["water", False] = simple(folder, "M_water", (.012, .010, .007), .03)
    out["wax", False] = simple(folder, "M_wax", lin("cbb78d"), .45, emissive=(14, 6, 1.6))
    out["flame", False] = simple(folder, "M_flame", (0, 0, 0), 1.0, emissive=(30000, 11000, 2200))
    out["wood", False] = mottled(folder, "M_wood", masks, "1a100a", "4a3220", .75, .6, stretch=(1, 7, 7))
    out["iron", False] = mottled(folder, "M_iron", masks, "1a1918", "4a2814", .6, 1.6, metal=1.0)
    out["banner", False] = mottled(folder, "M_banner", masks, "2a0507", "6b1212", .9, .4, subsurface=.5)
    out["ivy", False] = mottled(folder, "M_ivy", masks, "13240a", "4c6a1e", .5, .8, subsurface=1.2)
    out["grass", False] = mottled(folder, "M_grass", masks, "2a3410", "75803a", .6, .8, subsurface=.9)
    out["dead", False] = mottled(folder, "M_dead", masks, "33230f", "6d5428", .7, .8, subsurface=.5)
    return out


# --- level ------------------------------------------------------------------------------------------------------------

def instanced(actors, label):
    """An empty actor with one instanced mesh component, made the way the editor's Add button does it."""
    a = actors.spawn_actor_from_class(unreal.Actor, unreal.Vector(), unreal.Rotator())
    a.set_actor_label(label)
    s = unreal.get_engine_subsystem(unreal.SubobjectDataSubsystem)
    root = s.k2_gather_subobject_data_for_instance(a)[0]
    h, why = s.add_new_subobject(unreal.AddNewSubobjectParams(parent_handle=root, new_class=unreal.InstancedStaticMeshComponent, blueprint_context=None))
    c = a.get_component_by_class(unreal.InstancedStaticMeshComponent)
    if c is None:
        raise RuntimeError(f"no instanced component: {why}")
    return a, c


def run():
    global USE, SUNLIT, GLASS_CELLS
    USE = (unreal.MaterialUsage.MATUSAGE_NANITE, unreal.MaterialUsage.MATUSAGE_INSTANCED_STATIC_MESHES)
    src = os.path.dirname(os.environ["WORLDSTUDIO_SCENE"]).replace("\\", "/")
    with open(os.environ["WORLDSTUDIO_SCENE"], encoding="utf-8") as f:
        s = json.load(f)
    if s.get("format") != "worldstudio.highpoly" or s["format_version"].split(".")[0] != "1":
        raise ValueError("not a highpoly scene of World Studio")
    GLASS_CELLS = CELLS.replace("float2 g=float2(a,b)", "float2 o=float2(a,b)").replace("i+g", "i+o").replace("length(g+", "length(o+").replace("\n", " ")
    SUNLIT = tint(s["sun"]["toward"], s.get("sun_windows", []))
    level = os.environ["WORLDSTUDIO_LEVEL"]
    base = level + "_Highpoly"
    levels, actors, editor = (unreal.get_editor_subsystem(x) for x in (unreal.LevelEditorSubsystem, unreal.EditorActorSubsystem, unreal.StaticMeshEditorSubsystem))
    names = {x["name"]: x["material"] for x in (*s["meshes"], *s["instances"])}
    again = os.environ.get("WORLDSTUDIO_REIMPORT") == "1"
    for nanite in (True, False):
        want = [n for n, m in names.items() if (m not in NO_NANITE) == nanite and (again or not find_mesh(base + "/Meshes", n))]
        if want:
            import_files([f"{src}/meshes/{n}.glb" for n in want], base + "/Meshes", mesh_options(nanite))
            eal.save_directory(base + "/Meshes", False, True)
    mesh = {n: find_mesh(base + "/Meshes", n) for n in names}
    if lost := [n for n, m in mesh.items() if m is None]:
        raise RuntimeError(f"{len(lost)} meshes were not imported: {lost[:5]}; found {[str(x) for x in eal.list_assets(base, True)][:5]}")
    mats = materials(base + "/Materials", textures(src, base + "/Textures"))

    solid = {x["name"] for x in (*s["meshes"], *s["instances"]) if x["solid"]}
    for n, m in mesh.items():
        m.set_material(0, mats[names[n], False])
        if n in solid:
            m.get_editor_property("body_setup").set_editor_property("collision_trace_flag", unreal.CollisionTraceFlag.CTF_USE_COMPLEX_AS_SIMPLE)

    if not levels.load_level(level):
        raise RuntimeError(f"could not load {level}")
    hidden = 0
    for a in actors.get_all_level_actors():
        tags = [str(t) for t in a.tags]
        if TAG in tags or isinstance(a, (unreal.DirectionalLight, unreal.SkyLight, unreal.PointLight, unreal.PostProcessVolume, unreal.SkyAtmosphere, unreal.ExponentialHeightFog)):
            actors.destroy_actor(a)
        elif "worldstudio" in tags and isinstance(a, unreal.StaticMeshActor):
            c = a.static_mesh_component               # still stops characters and the camera
            for k in ("visible", "cast_shadow", "affect_distance_field_lighting", "affect_dynamic_indirect_lighting", "visible_in_ray_tracing"):
                c.set_editor_property(k, False)
            hidden += 1

    def mark(a, label, folder):
        a.set_actor_label(label)
        a.set_folder_path(unreal.Name("Highpoly/" + folder))
        a.tags = [unreal.Name(TAG)]
        return a

    def dress(c, material, is_solid):
        c.set_editor_property("cast_shadow", material not in NO_SHADOW)
        c.set_collision_profile_name("BlockAll" if is_solid else "NoCollision")
        c.set_editor_property("can_ever_affect_navigation", is_solid)

    for x in s["meshes"]:
        a = mark(actors.spawn_actor_from_class(unreal.StaticMeshActor, unreal.Vector(), unreal.Rotator()), x["name"], x["material"])
        a.static_mesh_component.set_static_mesh(mesh[x["name"]])
        dress(a.static_mesh_component, x["material"], x["solid"])
    placed = 0
    for x in s["instances"]:
        a, c = instanced(actors, x["name"])
        mark(a, x["name"] + ("_solid" if x["solid"] else ""), "Instances")
        c.set_editor_property("static_mesh", mesh[x["name"]])
        c.set_material(0, mats.get((x["material"], True), mats[x["material"], False]))
        dress(c, x["material"], x["solid"])
        rows = [unreal.Transform(unreal.Vector(t[0] * CM, t[1] * CM, t[2] * CM), unreal.Quat(*t[3:7]).rotator(), unreal.Vector(*t[7:10])) for t in x["transforms"]]
        c.add_instances(rows, False, True)
        placed += c.get_instance_count()

    d = s["sun"]["toward"]
    sun = mark(actors.spawn_actor_from_class(unreal.DirectionalLight, unreal.Vector(0, 0, 3000), unreal.MathLibrary.make_rot_from_x(unreal.Vector(-d[0], -d[1], -d[2]))), "Sun", "Light")
    k = sun.light_component
    k.set_mobility(unreal.ComponentMobility.MOVABLE)
    for n, v in {"intensity": s["sun"]["watts"] * WATT * .6, "indirect_lighting_intensity": 2.5, "light_color": unreal.Color(*[int(255 * c ** (1 / 2.2)) for c in reversed(s["sun"]["color"])], 255), "light_source_angle": .8, "volumetric_scattering_intensity": 1.0, "dynamic_shadow_distance_movable_light": 12000.0}.items():
        k.set_editor_property(n, v)
    for l in s["lights"]:
        a = mark(actors.spawn_actor_from_class(unreal.PointLight, unreal.Vector(*[q * CM for q in l["at"]]), unreal.Rotator()), "Fire", "Light")
        k = a.point_light_component
        k.set_mobility(unreal.ComponentMobility.MOVABLE)
        k.set_editor_property("intensity_units", unreal.LightUnits.CANDELAS)
        for n, v in {"intensity": l["watts"] * WATT / 12.566, "light_color": unreal.Color(*[int(255 * c ** (1 / 2.2)) for c in reversed(l["color"])], 255), "source_radius": l["radius"] * CM, "attenuation_radius": 1800.0 if l["watts"] > 200 else 1000.0, "volumetric_scattering_intensity": .6}.items():
            k.set_editor_property(n, v)
    mark(actors.spawn_actor_from_class(unreal.SkyAtmosphere, unreal.Vector()), "Atmosphere", "Light")
    sky = mark(actors.spawn_actor_from_class(unreal.SkyLight, unreal.Vector(0, 0, 3000)), "Sky", "Light").light_component
    sky.set_mobility(unreal.ComponentMobility.MOVABLE)
    for n, v in {"real_time_capture": True, "intensity": 2.5, "volumetric_scattering_intensity": .5}.items():
        sky.set_editor_property(n, v)
    fog = mark(actors.spawn_actor_from_class(unreal.ExponentialHeightFog, unreal.Vector()), "Fog", "Light").component
    for n, v in {"fog_density": .045, "fog_height_falloff": .01, "enable_volumetric_fog": True, "volumetric_fog_scattering_distribution": .5, "volumetric_fog_distance": 9000.0, "sky_atmosphere_ambient_contribution_color_scale": unreal.LinearColor(.1, .1, .1, 1)}.items():
        fog.set_editor_property(n, v)
    post = mark(actors.spawn_actor_from_class(unreal.PostProcessVolume, unreal.Vector()), "Look", "Light")
    post.set_editor_property("unbound", True)
    q = post.get_editor_property("settings")
    for n, v in {"auto_exposure_method": unreal.AutoExposureMethod.AEM_MANUAL, "auto_exposure_apply_physical_camera_exposure": False, "auto_exposure_bias": -7.7, "bloom_intensity": .5, "vignette_intensity": .35, "motion_blur_amount": .2, "dynamic_global_illumination_method": unreal.DynamicGlobalIlluminationMethod.LUMEN, "reflection_method": unreal.ReflectionMethod.LUMEN, "lumen_max_trace_distance": 12000.0, "lumen_final_gather_quality": 1.5}.items():
        q.set_editor_property("override_" + n, True)
        q.set_editor_property(n, v)
    post.set_editor_property("settings", q)

    if not levels.save_current_level() or not eal.save_directory(base, False, True):
        raise RuntimeError("the level could not be saved")
    want = sum(len(x["transforms"]) for x in s["instances"])
    nanite = sum(m.get_editor_property("nanite_settings").enabled for m in mesh.values())
    box = mesh["SM_i_block0"].get_bounding_box() if "SM_i_block0" in mesh else None
    return {"success": placed == want, "level": level, "meshes": len(mesh), "nanite_meshes": nanite, "instances_expected": want, "instances": placed, "lights": len(s["lights"]), "collision_boxes": hidden, "triangles_shown": s["triangles_shown"], "views": s.get("views", {}), "block_size_cm": [round(v, 1) for v in (box.max - box.min).to_tuple()] if box else None}


try:
    result = run()
except Exception as e:  # the caller only sees the result file
    result = {"success": False, "message": str(e), "trace": traceback.format_exc()}
if target := os.environ.get("WORLDSTUDIO_RESULT"):
    with open(target, "w", encoding="utf-8") as f:
        json.dump(result, f, indent=2)
print("WORLDSTUDIO_RESULT " + json.dumps(result))
if not result["success"]:
    unreal.log_error(result.get("message", "verification failed"))
