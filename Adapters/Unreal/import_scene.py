"""scene.json of Adapters/Blender/scan_scene.py -> an Unreal level. UE 5.8 editor Python, headless.

  WORLDSTUDIO_SCENE   scene.json (required)
  WORLDSTUDIO_LEVEL   level to make or to fill again, for example /Game/Maps/World/My_Place (required)
  WORLDSTUDIO_RESULT  result JSON (optional)
Only meshes whose file changed are imported again.
What moves is in the materials (wind, water, air, light), so it costs no game code and works in every project.
All scans share one parent material: scan + macro variation + dirt + growth + water, driven by the vertex colours of scan_kit.py.
An existing level is only filled again when this script made it. Units are physical and exposure is fixed."""
import hashlib
import json
import os
import traceback

import unreal

CM, TAG = 100.0, "worldstudio_scene"
mel, eal, tools = unreal.MaterialEditingLibrary, unreal.EditorAssetLibrary, unreal.AssetToolsHelpers.get_asset_tools()
P, ST = unreal.MaterialProperty, unreal.MaterialSamplerType
USE = (unreal.MaterialUsage.MATUSAGE_NANITE, unreal.MaterialUsage.MATUSAGE_INSTANCED_STATIC_MESHES)
LOOK = {"Tint": (1, 1, 1), "Saturation": 1.0, "RoughScale": 1.0, "NormalScale": 1.0, "Growth": 1.0, "Settled": 0.0, "Wet": 1.0, "Damp": 0.0, "Stain": 0.0, "Dirt": 1.0, "Dust": 0.0, "Macro": 1.0}
MOVE = {"Sway": 9.0, "Flutter": 1.0, "Wave": 0.0}             # cm at the tip in a gust, quick shiver of leaves, travelling folds of cloth in cm
LIGHT = {"sky": 3.0, "sky_brightness": 0.35, "fog": 0.05, "fog_falloff": 0.02, "cloud_material": "/Engine/EngineSky/VolumetricClouds/m_SimpleVolumetricCloud_Inst", "sky_colour": (1, 1, 1), "shafts": 1.0, "exposure": -7.7, "bloom": 0.5, "vignette": 0.4, "temperature": 6500.0, "saturation": 0.95, "contrast": 1.06, "wind": 1.0, "clouds": 0.0, "ripples": 1.0, "volumetric_clouds": False, "focus": 0.0, "aperture": 4.0, "grain": 0.0, "fringe": 0.0, "flare": 1.0, "shadows": (1, 1, 1), "highlights": (1, 1, 1), "local_contrast": 1.0}          # from focus on: the camera. focus in metres, 0 is sharp everywhere


# --- files -> assets --------------------------------------------------------------------------------------------------

def bring(files, folder, options=None):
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
    m, c, q = p.get_editor_property("mesh_pipeline"), p.get_editor_property("common_meshes_properties"), p.get_editor_property("material_pipeline")
    q.set_editor_property("import_materials", False)
    q.get_editor_property("texture_pipeline").set_editor_property("import_textures", False)
    for k, v in {"build_nanite": nanite, "collision": False, "generate_lightmap_u_vs": False}.items():
        m.set_editor_property(k, v)
    for k, v in {"recompute_normals": False, "recompute_tangents": True, "vertex_color_import_option": unreal.InterchangeVertexColorImportOption.IVCIO_REPLACE}.items():
        c.set_editor_property(k, v)
    o = unreal.InterchangePipelineStackOverride()
    o.add_pipeline(p)
    return o


def find(folder, name, kind):
    a = eal.load_asset(f"{folder}/{name}") if eal.does_asset_exist(f"{folder}/{name}") else None
    if isinstance(a, kind):
        return a
    for x in eal.list_assets(folder, True):
        if x.split(".")[-1] == name and isinstance(a := eal.load_asset(x), kind):
            return a
    return None


def bring_textures(rows, folder):
    """rows: {file: (kind, flip green)}"""
    stem = lambda f: os.path.splitext(os.path.basename(f))[0].replace(".", "_")
    fresh = [f for f in rows if not find(folder, stem(f), unreal.Texture2D)]
    bring(fresh, folder)
    out = {}
    for f, (kind, flip) in rows.items():
        t = find(folder, stem(f), unreal.Texture2D)
        if t is None:
            raise RuntimeError(f"texture was not imported: {f}")
        if f in fresh:
            t.set_editor_property("srgb", kind == "diff")
            if kind != "diff":
                t.set_editor_property("compression_settings", unreal.TextureCompressionSettings.TC_NORMALMAP if kind == "nor" else unreal.TextureCompressionSettings.TC_MASKS)
            if kind == "nor":
                t.set_editor_property("flip_green_channel", flip)
            t.set_editor_property("lod_group", unreal.TextureGroup.TEXTUREGROUP_WORLD_NORMAL_MAP if kind == "nor" else unreal.TextureGroup.TEXTUREGROUP_WORLD)
        out[f] = t
    eal.save_directory(folder, True, True)
    return out


# --- materials --------------------------------------------------------------------------------------------------------

class Graph:
    def __init__(self, folder, name, **props):
        self.m = eal.load_asset(f"{folder}/{name}") if eal.does_asset_exist(f"{folder}/{name}") else tools.create_asset(name, folder, unreal.Material, unreal.MaterialFactoryNew())
        mel.delete_all_material_expressions(self.m)
        for k, v in props.items():
            self.m.set_editor_property(k, v)
        self.x = -400

    def node(self, cls, **props):
        self.x -= 60
        e = mel.create_material_expression(self.m, getattr(unreal, "MaterialExpression" + cls), self.x, 0)
        for k, v in props.items():
            e.set_editor_property(k, v)
        return e

    def link(self, a, b, pin="", out=""):
        if not mel.connect_material_expressions(a, out, b, pin):
            raise RuntimeError(f"{self.m.get_name()}: cannot connect {a.get_name()}.{out} to {b.get_name()}.{pin}")

    def custom(self, code, size, **inputs):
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

    def sample(self, name, uv, default, kind):
        t = self.node("TextureSampleParameter2D", parameter_name=name, texture=default, sampler_type={"diff": ST.SAMPLERTYPE_COLOR, "nor": ST.SAMPLERTYPE_NORMAL, "arm": ST.SAMPLERTYPE_MASKS}[kind], sampler_source=unreal.SamplerSourceMode.SSM_WRAP_WORLD_GROUP_SETTINGS)
        self.link(uv, t, "UVs")
        return t

    def number(self, name, value):
        if isinstance(value, tuple):
            return (self.node("VectorParameter", parameter_name=name, default_value=unreal.LinearColor(*value, 1)), "")
        return self.node("ScalarParameter", parameter_name=name, default_value=value)

    def out(self, e, prop, pin=""):
        if not mel.connect_material_property(e, pin, prop):
            raise RuntimeError(f"{self.m.get_name()}: cannot connect {prop}")

    def done(self):
        for u in USE:
            mel.set_base_material_usage(self.m, u, True)
        if errors := mel.recompile_material(self.m):
            raise RuntimeError(f"{self.m.get_name()}: {list(errors)[:3]}")
        return self.m


# g: growth, p: standing water, w: damp. The scan of the growth decides where it breaks through first, so the edge is never a soft gradient.
# Damp: wet at least this much, everywhere: rain.
# Stain: dark runs down a wall and large lighter and darker areas, so that one scan does not repeat over a whole building.
# Settled: how much of what falls from the sky (snow, ash, sand: the scan of the layer) stays on every face that looks up, down to the ledge of a single stone.
MASKS = """float up=saturate(N.z);
float g=saturate(V.r*Growth); float ly=dot(G,float3(.3,.6,.1)); ly=lerp(ly-.12,(ly/max(dot(L,float3(.3,.6,.1)),.02)-1)*.12,step(.3,dot(L,float3(.3,.6,.1))))*1.1; g=smoothstep(.38,.62,g+ly*step(.02,g));
g=max(g,smoothstep(.40,.60,normalize(W).z*Settled+ly));
float w=max(saturate(V.g*Wet),Damp), p=smoothstep(.62,.80,w-(A.r-.75)*.25)*smoothstep(.93,.985,N.z);
"""
COLOUR = "NOISE" + MASKS + """float3 c=D*Tint; float l=dot(c,float3(.3,.59,.11)); c=lerp(l.xxx,c,Saturation);
float m=dot(B,float3(.3,.59,.11))/max(dot(E,float3(.3,.59,.11)),.02); c*=lerp(1,clamp(m,.55,1.6),.55*Macro);
c*=lerp(float3(1,1,1),float3(.40,.36,.31),saturate(V.b*Dirt)*.8); float run=0;
[branch] if(Stain>0){ float3 k=P/100.0; float a=(k.x+k.y)*1.1; run=smoothstep(.44,.66,q.n(float3(a*2.3,(k.x-k.y)*.9,k.z*.13))*.55+q.n(float3(a*.35,7,k.z*.22))*.45)*(1-up)*saturate(Stain); c*=lerp(float3(1,1,1),float3(.36,.38,.36),run); c*=lerp(1,lerp(.62,1.3,q.fbm(k*.33+5)),saturate(Stain)); }
c=lerp(c,float3(.20,.175,.145),saturate(up*up*Dust*(.55+.45*A.g)));
c=lerp(c,G*lerp(.75,1.15,A.r),g);
c*=lerp(1,.50,w*(1-.4*g)); c=lerp(c,c*float3(.45,.42,.36),p);
float r=lerp(A.g*RoughScale,H.g,g); r=lerp(r,r*.55,w); r*=1-.35*run*Damp; r=lerp(r,.045,p);
return float4(c,clamp(r,.04,1));"""
NORMAL = "RIPPLE" + MASKS + """float3 n=X; n.xy*=NormalScale; n=normalize(lerp(n,Y,g)); return normalize(lerp(n,float3(rp,1),p*.97));"""


NOISE = """struct F { float h(float3 p){ p=frac(p*.1031); p+=dot(p,p.yzx+33.33); return frac((p.x+p.y)*p.z); }
float n(float3 p){ float3 i=floor(p), f=frac(p); f=f*f*(3-2*f);
return lerp(lerp(lerp(h(i),h(i+float3(1,0,0)),f.x),lerp(h(i+float3(0,1,0)),h(i+float3(1,1,0)),f.x),f.y),lerp(lerp(h(i+float3(0,0,1)),h(i+float3(1,0,1)),f.x),lerp(h(i+float3(0,1,1)),h(i+1),f.x),f.y),f.z); }
float fbm(float3 p){ return n(p)*.53+n(p*2.03+7)*.27+n(p*4.1+13)*.14+n(p*8.3+29)*.06; } } q;
"""
# Gusts travel through the place, so plants answer one after the other. A is painted by the kit: 0 at the root, 1 at the tip.
WIND = NOISE + """float2 d=normalize(float2(.35,1)); float3 w=P/100.0;
float gust=q.n(float3(w.xy*.22-d*T*.55,1))*.75+q.n(float3(w.xy*.7-d*T*1.3,5))*.35; gust=gust*gust;
float3 o=float3(d*(gust*1.5-.25+.12*sin(T*2.1+dot(w.xy,float2(1.9,1.3)))),-.35*gust)*Sway;
o+=float3(sin(T*7.3+dot(w,float3(23,17,11))),cos(T*6.1+dot(w,float3(13,29,19))),sin(T*8.7+dot(w,float3(31,7,23))))*Flutter*(.25+gust);
o+=N*sin(w.z*3.6+T*2.3+w.x*1.7+w.y*1.7+gust*3)*Wave*(.35+gust);
return o*A*Wind;"""
# Falling leaves and dust: every instance follows its own path around the place where it was put, and vanishes while it starts again.
DRIFT = NOISE + """float r=q.h(floor(O*3.1)), t=frac(T*Speed*(.7+.6*r)/Fall+r); float3 l=P-O; float k=saturate(t*12)*saturate((1-t)*12);
float3 way=float3(sin(T*.7+r*40)*28+(t-.5)*Fall*.45*(.5+r),cos(T*.6+r*70)*22+(t-.5)*Fall*.8*(.5+r),(.5-t)*Fall)*Wind;
#if BILL
l=(ResolvedView.ViewRight*(UV.x-.5)+ResolvedView.ViewUp*(UV.y-.5))*length(l)*1.41;
#else
float a=T*(1.2+2*r)+r*60, b=T*(.9+1.5*frac(r*7))+r*90; float s,c; sincos(a,s,c); l=float3(l.x*c-l.y*s,l.x*s+l.y*c,l.z); sincos(b,s,c); l=float3(l.x,l.y*c-l.z*s,l.y*s+l.z*c);
#endif
return O+way+l*k-P;"""
# Rain: thin streaks along the way they fall, never thinner than a pixel, and what jumps up where a drop hits the ground.
RAIN = NOISE + """float r=q.h(floor(O*3.1)), s=length(P-O)*1.41, t=frac(T*Speed*(.85+.3*r)/Fall+r); float3 dir=normalize(float3(float2(.35,1)*.13*Wind,-1)), at=O+dir*(t-.5)*Fall, v=at-C;
return at+normalize(cross(dir,v))*(UV.x-.5)*max(.20,length(v)*.0011)+dir*(UV.y-.5)*s-P;"""
RAIN_SEEN = """float d=length(P-C); return saturate(1-abs(UV.x-.5)*2)*sin(UV.y*3.1416)*.34*saturate(.25/(d*.0012)+.25)*saturate((d-60)/90);"""
SPLASH = NOISE + """float r=q.h(floor(O*3.1)), k=T*2.6+r*17, s=length(P-O)*1.41*(.5+.7*frac(k)); float3 at=O+float3(q.h(O+floor(k))-.5,q.h(O.yzx+floor(k)*3)-.5,0)*30;
return at+normalize(cross(float3(0,0,1),at-C))*(UV.x-.5)*s+float3(0,0,(1-UV.y)*s*.7)-P;"""
SPLASH_SEEN = NOISE + """float r=q.h(floor(O*3.1)), k=T*2.6+r*17, f=frac(k), x=abs(UV.x-.5)*2, y=1-UV.y; float n=q.n(float3(UV*13,floor(k)+r*50));
return smoothstep(.5,.72,n)*saturate(1-abs(y-sin(f*3.1416)*(.25+.6*x))*3.2)*saturate((1-x)*3)*(1-f)*.75;"""
RIPPLE = """struct R { float2 ring(float2 p,float t){ float2 s=0; for(int i=-1;i<=1;i++) for(int j=-1;j<=1;j++){ float2 c=floor(p)+float2(i,j); float3 h=frac(sin(float3(dot(c,float2(127.1,311.7)),dot(c,float2(269.5,183.3)),dot(c,float2(419.2,371.9))))*43758.5453);
float2 v=p-c-h.xy; float a=frac(t*.23+h.z), d=length(v), w=d-a*1.1; s+=v/max(d,.01)*sin(w*42)*exp(-w*w*90)*(1-a)*(1-a)*step(.45,h.x); } return s; }
float2 wave(float2 p,float t){ return float2(cos(p.x*5.1+p.y*2.3+t*1.3)+cos(p.x*-3.7+p.y*6.9-t*1.7)*.6,cos(p.y*4.7-p.x*2.9+t*1.1)+cos(p.y*7.3+p.x*3.1+t*1.9)*.6); } } y;
float2 rp=(y.ring(P.xy/70.0,T)*.16+y.wave(P.xy/100.0,T)*.012)*Ripples;
"""


def wind(g):
    v = g.node("VertexColor")
    o = g.custom(WIND, 3, P=g.node("WorldPosition"), T=g.node("Time"), A=(v, "A"), N=g.node("VertexNormalWS"), Wind=g.number("Wind", 1.0), **{k: g.number(k, x) for k, x in MOVE.items()})
    g.out(o, P.MP_WORLD_POSITION_OFFSET)


def origin(g):
    """Where the instance was put."""
    o = g.node("TransformPosition", transform_source_type=unreal.MaterialPositionTransformSource.TRANSFORMPOSSOURCE_INSTANCE, transform_type=unreal.MaterialPositionTransformSource.TRANSFORMPOSSOURCE_WORLD)
    g.link(g.node("Constant3Vector", constant=unreal.LinearColor(0, 0, 0, 0)), o)
    return o


def drift(g, fall, speed, bill):
    code = DRIFT.replace("BILL", "1" if bill else "0")
    o = g.custom(code, 3, P=g.node("WorldPosition"), O=origin(g), T=g.node("Time"), UV=g.node("TextureCoordinate"), Wind=g.number("Wind", 1.0), Fall=g.number("Fall", fall), Speed=g.number("Speed", speed))
    g.out(o, P.MP_WORLD_POSITION_OFFSET)


def scan_material(folder, name, tex, layer, cutout=False, falling=False):
    props = dict(max_world_position_offset_displacement=600.0 if falling else 45.0, blend_mode=unreal.BlendMode.BLEND_MASKED, two_sided=True, shading_model=unreal.MaterialShadingModel.MSM_TWO_SIDED_FOLIAGE, opacity_mask_clip_value=.4) if cutout else {}
    g = Graph(folder, name, **props)
    uv, n, v, w = g.node("TextureCoordinate"), g.node("VertexNormalWS"), g.node("VertexColor"), g.node("WorldPosition")
    far = g.custom("return U*.137+.31;", 2, U=uv)
    side = g.custom("float2 a=abs(N.z)>.55?P.xy:float2(P.x+P.y,P.z); return a/100.0/Size;", 2, N=n, P=w, Size=g.number("LayerSize", 2.0))
    d, x, a = g.sample("Diff", uv, tex["diff"], "diff"), g.sample("Nor", uv, tex["nor"], "nor"), g.sample("Arm", uv, tex["arm"], "arm")
    b, gd, gn, ga = g.sample("Diff", far, tex["diff"], "diff"), g.sample("LayerDiff", side, layer["diff"], "diff"), g.sample("LayerNor", side, layer["nor"], "nor"), g.sample("LayerArm", side, layer["arm"], "arm")
    mean = g.node("TextureSampleParameter2D", parameter_name="Diff", texture=tex["diff"], sampler_type=ST.SAMPLERTYPE_COLOR, sampler_source=unreal.SamplerSourceMode.SSM_WRAP_WORLD_GROUP_SETTINGS, mip_value_mode=unreal.TextureMipValueMode.TMVM_MIP_LEVEL, const_mip_value=11)
    g.link(uv, mean, "UVs")
    k = {n_: g.number(n_, v_) for n_, v_ in LOOK.items()}
    flat = g.node("TextureSampleParameter2D", parameter_name="LayerDiff", texture=layer["diff"], sampler_type=ST.SAMPLERTYPE_COLOR, sampler_source=unreal.SamplerSourceMode.SSM_WRAP_WORLD_GROUP_SETTINGS, mip_value_mode=unreal.TextureMipValueMode.TMVM_MIP_LEVEL, const_mip_value=11)
    g.link(side, flat, "UVs")
    world = g.node("Transform", transform_source_type=unreal.MaterialVectorCoordTransformSource.TRANSFORMSOURCE_TANGENT, transform_type=unreal.MaterialVectorCoordTransform.TRANSFORM_WORLD)
    g.link(x, world, out="RGB")
    masks = dict(N=n, V=(v, ""), G=(gd, "RGB"), L=(flat, "RGB"), W=world, A=(a, "RGB"), Growth=k["Growth"], Settled=k["Settled"], Wet=k["Wet"], Damp=k["Damp"])
    c = g.custom(COLOUR.replace("NOISE", NOISE), 4, **masks, P=w, Stain=k["Stain"], D=(d, "RGB"), B=(b, "RGB"), E=(mean, "RGB"), H=(ga, "RGB"), Tint=k["Tint"], **{q: k[q] for q in ("Saturation", "Macro", "Dirt", "Dust", "RoughScale")})
    nn = g.custom(NORMAL.replace("RIPPLE", RIPPLE), 3, **masks, P=w, T=g.node("Time"), Ripples=g.number("Ripples", 1.0), X=(x, "RGB"), Y=(gn, "RGB"), NormalScale=k["NormalScale"])
    rgb, rough = g.node("ComponentMask", r=True, g=True, b=True, a=False), g.node("ComponentMask", r=False, g=False, b=False, a=True)
    g.link(c, rgb)
    g.link(c, rough)
    g.out(rgb, P.MP_BASE_COLOR)
    g.out(rough, P.MP_ROUGHNESS)
    g.out(nn, P.MP_NORMAL)
    g.out(a, P.MP_AMBIENT_OCCLUSION, "R")
    if cutout:
        g.out(d, P.MP_OPACITY_MASK, "A")
        s = g.custom("return C*Tint*float3(.95,1.0,.7)*.7;", 3, C=(d, "RGB"), Tint=k["Tint"])
        g.out(s, P.MP_SUBSURFACE_COLOR)
        drift(g, 520.0, 55.0, False) if falling else wind(g)
    else:
        g.out(a, P.MP_METALLIC, "B")
    return g.done()


def plain(folder, name, colour, rough, emissive=None, opacity=None, **props):
    g = Graph(folder, name, **props)
    g.out(g.node("Constant3Vector", constant=unreal.LinearColor(*colour, 1)), P.MP_BASE_COLOR)
    g.out(g.node("Constant", r=rough), P.MP_ROUGHNESS)
    if emissive:
        g.out(g.node("Constant3Vector", constant=unreal.LinearColor(*emissive, 1)), P.MP_EMISSIVE_COLOR)
    if opacity:
        g.out(g.node("Constant", r=opacity), P.MP_OPACITY)
    return g.done()


def leafy(folder, name, root, tip, rough, stiff=False):
    """Grass and stems: a colour from root to tip, a little different at every place, and the wind."""
    g = Graph(folder, name, two_sided=True, shading_model=unreal.MaterialShadingModel.MSM_TWO_SIDED_FOLIAGE, max_world_position_offset_displacement=45.0)
    c = g.custom(NOISE + "float3 c=lerp(Tip,Root,saturate(U.y)); float n=q.n(O/37.0); return c*lerp(float3(.7,.75,.8),float3(1.35,1.15,.8),n);", 3, U=g.node("TextureCoordinate"), O=origin(g), Root=g.number("Root", root), Tip=g.number("Tip", tip))
    g.out(c, P.MP_BASE_COLOR)
    g.out(g.custom("return C*.9;", 3, C=c), P.MP_SUBSURFACE_COLOR)
    g.out(g.node("Constant", r=rough), P.MP_ROUGHNESS)
    if not stiff:
        wind(g)
    return g.done()


def flame(folder):
    g = Graph(folder, "M_Flame", two_sided=True, max_world_position_offset_displacement=6.0)
    o, w, t = origin(g), g.node("WorldPosition"), g.node("Time")
    dark = g.node("Constant3Vector", constant=unreal.LinearColor(0, 0, 0, 1))
    g.out(dark, P.MP_BASE_COLOR)
    g.out(g.custom(NOISE + "return float3(26000,9500,1900)*(.65+.6*q.n(float3(O.xy*.7,T*7)));", 3, O=o, T=t), P.MP_EMISSIVE_COLOR)
    g.out(g.custom(NOISE + "float h=max(P.z-O.z,0); float2 s=float2(q.n(float3(O.xy*.5,T*4)),q.n(float3(O.yx*.5+9,T*4.6)))-.5; return float3(s*h*.55,h*.45*(q.n(float3(O.xy,T*6))-.5));", 3, O=o, P=w, T=t), P.MP_WORLD_POSITION_OFFSET)
    return g.done()


def water(folder):
    """Shallow clear water: what lies below is seen through it, rings from drops, small waves."""
    if eal.does_asset_exist(folder + "/M_Water"):            # its output node cannot be deleted, and two of them do not compile
        eal.delete_asset(folder + "/M_Water")
    g = Graph(folder, "M_Water", shading_model=unreal.MaterialShadingModel.MSM_SINGLE_LAYER_WATER)
    g.out(g.custom(RIPPLE + "return normalize(float3(rp,1));", 3, P=g.node("WorldPosition"), T=g.node("Time"), Ripples=g.number("Ripples", 1.0)), P.MP_NORMAL)
    for v, p in ((.03, P.MP_ROUGHNESS), (.5, P.MP_SPECULAR), (0.0, P.MP_OPACITY)):
        g.out(g.node("Constant", r=v), p)
    g.out(g.node("Constant3Vector", constant=unreal.LinearColor(0, 0, 0, 1)), P.MP_BASE_COLOR)
    e = g.node("SingleLayerWaterMaterialOutput")
    g.link(g.node("Constant3Vector", constant=unreal.LinearColor(.0016, .0020, .0014, 1)), e, "ScatteringCoefficients")
    g.link(g.node("Constant3Vector", constant=unreal.LinearColor(.050, .036, .040, 1)), e, "AbsorptionCoefficients")
    return g.done()


def mote(folder, snow=False):
    """Dust in the sun: lit by the light that reaches the place, so it only shows in the beams. Snow is the same, denser and falling."""
    g = Graph(folder, "M_Flake" if snow else "M_Mote", two_sided=True, blend_mode=unreal.BlendMode.BLEND_TRANSLUCENT, translucency_lighting_mode=unreal.TranslucencyLightingMode.TLM_VOLUMETRIC_NON_DIRECTIONAL, max_world_position_offset_displacement=600.0)
    g.out(g.node("Constant3Vector", constant=unreal.LinearColor(1, .95, .85, 1)), P.MP_BASE_COLOR)
    g.out(g.custom("float d=length(UV-.5)*2; return POWER*saturate((length(P-C)-40)/60);".replace("POWER", "saturate((1-d)*2.2)*.9" if snow else "pow(saturate(1-d),1.5)*.8"), 1, UV=g.node("TextureCoordinate"), P=g.node("WorldPosition"), C=g.node("CameraPositionWS")), P.MP_OPACITY)
    drift(g, 700.0 if snow else 260.0, 95.0 if snow else 5.0, True)
    return g.done()


def rain(folder, splash=False):
    g = Graph(folder, "M_Splash" if splash else "M_Rain", two_sided=True, blend_mode=unreal.BlendMode.BLEND_TRANSLUCENT, translucency_lighting_mode=unreal.TranslucencyLightingMode.TLM_VOLUMETRIC_NON_DIRECTIONAL, max_world_position_offset_displacement=600.0)
    at = dict(O=origin(g), T=g.node("Time"), UV=g.node("TextureCoordinate"), P=g.node("WorldPosition"), C=g.node("CameraPositionWS"))
    g.out(g.node("Constant3Vector", constant=unreal.LinearColor(.80, .88, 1, 1)), P.MP_BASE_COLOR)
    g.out(g.custom(SPLASH if splash else RAIN, 3, **at, Wind=g.number("Wind", 1.0), Fall=g.number("Fall", 900.0), Speed=g.number("Speed", 720.0)), P.MP_WORLD_POSITION_OFFSET)
    g.out(g.custom(SPLASH_SEEN if splash else RAIN_SEEN, 1, **at), P.MP_OPACITY)
    return g.done()


def mist(folder):
    g = Graph(folder, "M_Mist", material_domain=unreal.MaterialDomain.MD_VOLUME, blend_mode=unreal.BlendMode.BLEND_ADDITIVE)
    g.out(g.node("Constant3Vector", constant=unreal.LinearColor(.86, .9, .95, 1)), P.MP_BASE_COLOR)
    d = g.custom(NOISE + """float3 e=abs(P-Centre)/Half; float b=saturate((1-max(e.x,e.y))*3)*saturate((1-e.z)*1.6)*saturate((1-e.z)*1.6);
float3 w=P/100.0; w.xy-=float2(.35,1)*T*.16*Wind; float n=q.fbm(w*float3(.55,.55,1.1)+float3(0,0,T*.03));
return b*smoothstep(.42,.78,n)*Density;""", 1, P=g.node("WorldPosition"), T=g.node("Time"), Centre=g.number("Centre", (0.0, 0.0, 0.0)), Half=g.number("Half", (100.0, 100.0, 100.0)), Density=g.number("Density", .1), Wind=g.number("Wind", 1.0))
    g.out(d, P.MP_SUBSURFACE_COLOR)                          # the pin that a volume calls Extinction, per metre
    return g.done()


def light_function(folder, name, code):
    """How a light changes: clouds that pass the sun, or a fire that is never still."""
    g = Graph(folder, name, material_domain=unreal.MaterialDomain.MD_LIGHT_FUNCTION)
    g.out(g.custom(NOISE + code, 3, P=g.node("WorldPosition"), T=g.node("Time"), Amount=g.number("Amount", .5), Seed=g.number("Seed", 0.0)), P.MP_EMISSIVE_COLOR)
    return g.done()


def instance(folder, name, parent, **values):
    path = f"{folder}/{name}"
    i = eal.load_asset(path) if eal.does_asset_exist(path) else tools.create_asset(name, folder, unreal.MaterialInstanceConstant, unreal.MaterialInstanceConstantFactoryNew())
    mel.set_material_instance_parent(i, parent)
    for k, v in values.items():
        if isinstance(v, (tuple, list)):
            mel.set_material_instance_vector_parameter_value(i, k, unreal.LinearColor(*v, 1))
        else:
            mel.set_material_instance_scalar_parameter_value(i, k, float(v))
    mel.update_material_instance(i)
    return i


def materials(s, base):
    kinds = ("diff", "nor", "arm")
    scans = {n: m for n, m in s["materials"].items() if m["kind"] in ("surface", "model", "cutout", "drift")}
    if bad := [n for n, m in scans.items() if not all(m.get(k) for k in kinds)]:
        raise RuntimeError(f"materials without all of their textures: {bad}")
    files = {m[k]: (k, m["flip_green"]) for m in (*scans.values(), *s["layers"].values()) for k in kinds}
    tex = bring_textures(files, base + "/Textures")
    pick = lambda m: {k: tex[m[k]] for k in kinds}
    first, moss = pick(next(iter(scans.values()))), pick(s["layers"]["moss"])
    home, kinds_used, look = base + "/Materials", {m["kind"] for m in s["materials"].values()}, {**LIGHT, **s.get("look", {})}
    parent = {n: scan_material(home, f"M_Scan{n}", first, moss, bool(n), n == "Drift") for n in ("", "Cutout", "Drift")}
    out = {"wax": plain(base + "/Materials", "M_Wax", (.62, .52, .36), .38, emissive=(16, 6, 1.4)), "flame": flame(home)}
    own = {"grass": lambda: leafy(home, "M_Grass", (.035, .040, .014), (.20, .22, .070), .55), "stem": lambda: leafy(home, "M_Stem", (.055, .042, .028), (.075, .060, .035), .8, True), "water": lambda: water(home), "mote": lambda: mote(home), "glass": lambda: plain(home, "M_Glass", (.5, .5, .5), .08, blend_mode=unreal.BlendMode.BLEND_TRANSLUCENT, opacity=.12), "flake": lambda: mote(home, True), "bulb": lambda: plain(home, "M_Bulb", (.5, .4, .3), .3, emissive=(9000, 3900, 1000)), "rain": lambda: rain(home), "splash": lambda: rain(home, True)}
    made = {k: make() for k, make in own.items() if k in kinds_used}
    out.update({n: made[m["kind"]] for n, m in s["materials"].items() if m["kind"] in made})
    for n, m in scans.items():
        path = f"{base}/Materials/MI_{n}"
        i = eal.load_asset(path) if eal.does_asset_exist(path) else tools.create_asset(f"MI_{n}", base + "/Materials", unreal.MaterialInstanceConstant, unreal.MaterialInstanceConstantFactoryNew())
        mel.set_material_instance_parent(i, parent[{"cutout": "Cutout", "drift": "Drift"}.get(m["kind"], "")])
        layer = s["layers"][m.get("layer", "moss")]
        for k, v in {"Diff": tex[m["diff"]], "Nor": tex[m["nor"]], "Arm": tex[m["arm"]], "LayerDiff": tex[layer["diff"]], "LayerNor": tex[layer["nor"]], "LayerArm": tex[layer["arm"]]}.items():
            mel.set_material_instance_texture_parameter_value(i, k, v)
        mel.set_material_instance_scalar_parameter_value(i, "LayerSize", float(layer["metres"][0]))
        for k, v in {"Wind": look["wind"], "Ripples": look["ripples"], **m}.items():
            if k in LOOK and isinstance(v, list):
                mel.set_material_instance_vector_parameter_value(i, k, unreal.LinearColor(*v, 1))
            elif k in LOOK or k in MOVE or k in ("Wind", "Ripples"):
                mel.set_material_instance_scalar_parameter_value(i, k, float(v))
        mel.update_material_instance(i)
        out[n] = i
    return out


# --- level ------------------------------------------------------------------------------------------------------------

def run():
    with open(os.environ["WORLDSTUDIO_SCENE"], encoding="utf-8") as f:
        s = json.load(f)
    if s.get("format") != "worldstudio.scene" or s["format_version"].split(".")[0] != "1":
        raise ValueError("not a scene of World Studio")
    src, level = os.path.dirname(os.environ["WORLDSTUDIO_SCENE"]).replace("\\", "/"), os.environ["WORLDSTUDIO_LEVEL"]
    base = level + "_Assets"
    levels, actors = (unreal.get_editor_subsystem(x) for x in (unreal.LevelEditorSubsystem, unreal.EditorActorSubsystem))
    soft = ("flame", "water", "mote", "flake", "rain", "splash", "leaves", "ivy", *(n for n, m in s["materials"].items() if m["kind"] == "glass"))          # without Nanite
    names, fresh = {x["name"]: x["materials"] for x in s["meshes"]}, 0
    for nanite in (True, False):
        want = {}
        for n in (n for n, m in names.items() if (not set(m) & set(soft)) == nanite):
            with open(f"{src}/meshes/{n}.glb", "rb") as f:
                mark_of = f"{hashlib.sha1(f.read()).hexdigest()}-{int(nanite)}"
            old = eal.load_asset(f"{base}/Meshes/{n}") if eal.does_asset_exist(f"{base}/Meshes/{n}") else None
            if old is None or eal.get_metadata_tag(old, "worldstudio_file") != mark_of:
                want[n] = mark_of
        if want:
            bring([f"{src}/meshes/{n}.glb" for n in want], base + "/Meshes", mesh_options(nanite))
            for n, mark_of in want.items():
                if a := find(base + "/Meshes", n, unreal.StaticMesh):
                    eal.set_metadata_tag(a, "worldstudio_file", mark_of)
            fresh += len(want)
            eal.save_directory(base + "/Meshes", False, True)
    mesh = {n: find(base + "/Meshes", n, unreal.StaticMesh) for n in names}
    if lost := [n for n, m in mesh.items() if m is None]:
        raise RuntimeError(f"{len(lost)} meshes were not imported: {lost[:5]}")
    mats = materials(s, base)
    solid = {x["name"] for x in s["meshes"] if x["solid"]}
    for n, m in mesh.items():
        for i, k in enumerate(names[n]):
            at = m.get_material_index(k)
            m.set_material(at if at >= 0 else i, mats[k])
        if n in solid:
            m.get_editor_property("body_setup").set_editor_property("collision_trace_flag", unreal.CollisionTraceFlag.CTF_USE_COMPLEX_AS_SIMPLE)

    if eal.does_asset_exist(level):
        if not levels.load_level(level):
            raise RuntimeError(f"could not load {level}")
        old = actors.get_all_level_actors()
        if any(unreal.Name(TAG) not in a.tags for a in old if isinstance(a, (unreal.StaticMeshActor, unreal.Light))):
            raise RuntimeError(f"{level} holds actors that this script did not make: choose another level name")
        for a in old:
            if unreal.Name(TAG) in a.tags:
                actors.destroy_actor(a)
    elif not levels.new_level(level):
        raise RuntimeError(f"could not create {level}")

    def mark(kind, label, folder, at=(0, 0, 0), rot=None, tags=()):
        a = actors.spawn_actor_from_class(kind, unreal.Vector(*[q * CM for q in at]), rot or unreal.Rotator())
        a.set_actor_label(label)
        a.set_folder_path(unreal.Name(folder))
        a.tags = [unreal.Name(t) for t in (TAG, *tags)]
        return a

    placed = 0
    for x in s["meshes"]:
        rows = [unreal.Transform(unreal.Vector(*[q * CM for q in t[:3]]), unreal.Quat(*t[3:7]).rotator(), unreal.Vector(*t[7:10])) for t in x["transforms"]]
        if len(rows) == 1:
            a = mark(unreal.StaticMeshActor, x["name"], "Scene")
            a.set_actor_transform(rows[0], False, False)
            c = a.static_mesh_component
        else:
            a = mark(unreal.Actor, x["name"], "Instances")
            e = unreal.get_engine_subsystem(unreal.SubobjectDataSubsystem)
            e.add_new_subobject(unreal.AddNewSubobjectParams(parent_handle=e.k2_gather_subobject_data_for_instance(a)[0], new_class=unreal.InstancedStaticMeshComponent, blueprint_context=None))
            c = a.get_component_by_class(unreal.InstancedStaticMeshComponent)
        c.set_editor_property("static_mesh", mesh[x["name"]])
        c.set_editor_property("cast_shadow", x.get("shadow", True) and x["materials"][0] not in ("flame", "water", "mote", "flake", "rain", "splash"))
        c.set_collision_profile_name("BlockAll" if x["solid"] else "NoCollision")
        if len(rows) > 1:
            c.add_instances(rows, False, True)
            placed += c.get_instance_count()
        else:
            placed += 1

    home = base + "/Materials"
    look, d = {**LIGHT, **s.get("look", {})}, s["sun"]["toward"]
    colour = lambda c: unreal.Color(*[int(255 * q ** (1 / 2.2)) for q in reversed(c)], 255)
    k = mark(unreal.DirectionalLight, "Sun", "Light", (0, 0, 30), unreal.MathLibrary.make_rot_from_x(unreal.Vector(-d[0], -d[1], -d[2]))).light_component
    k.set_mobility(unreal.ComponentMobility.MOVABLE)
    for n, v in {"intensity": s["sun"]["lux"], "indirect_lighting_intensity": 1.6, "light_color": colour(s["sun"]["color"]), "light_source_angle": .7, "volumetric_scattering_intensity": look["shafts"]}.items():
        k.set_editor_property(n, v)
    if look["clouds"]:
        dapple = light_function(home, "LF_Clouds", "float n=q.fbm(float3(P.xy/1400.0-float2(.35,1)*T*.022,T*.012)); return lerp(1-Amount,1.0,smoothstep(.36,.56,n));")
        k.set_light_function_material(instance(home, "LFI_Clouds", dapple, Amount=look["clouds"]))
        k.set_light_function_fade_distance(100000.0)
    fire = light_function(home, "LF_Fire", "return .74+.34*q.n(float3(Seed,3,T*5.5))+.14*(q.n(float3(Seed+9,1,T*13))-.5);")
    for i, l in enumerate(s["lights"]):
        k = mark(unreal.PointLight, "Fire", "Light", l["at"]).point_light_component
        k.set_mobility(unreal.ComponentMobility.MOVABLE)
        k.set_editor_property("intensity_units", unreal.LightUnits.CANDELAS)
        for n, v in {"intensity": l["candela"], "light_color": colour(l["color"]), "source_radius": 1.5, "soft_source_radius": l["radius"] * CM * .5, "specular_scale": .25,          # wet stone mirrors the flames themselves, not a ball of light
                      "attenuation_radius": 1200.0, "volumetric_scattering_intensity": .5}.items():
            k.set_editor_property(n, v)
        k.set_light_function_material(instance(home, f"LFI_Fire{i}", fire, Seed=i * 17.3))
    for i, m in enumerate(s.get("mist", [])):
        a = mark(unreal.StaticMeshActor, "Mist", "Light", m["at"])
        a.set_actor_scale3d(unreal.Vector(*m["size"]))
        c = a.static_mesh_component
        c.set_editor_property("static_mesh", eal.load_asset("/Engine/BasicShapes/Cube"))
        c.set_material(0, instance(home, f"MI_Mist{i}", mist(home) if not i else eal.load_asset(home + "/M_Mist"), Centre=[q * CM for q in m["at"]], Half=[q * CM / 2 for q in m["size"]], Density=m["density"], Wind=look["wind"]))
        c.set_editor_property("cast_shadow", False)
        c.set_collision_profile_name("NoCollision")
    air = mark(unreal.SkyAtmosphere, "Atmosphere", "Light").get_component_by_class(unreal.SkyAtmosphereComponent)
    air.set_editor_property("sky_luminance_factor", unreal.LinearColor(*[look["sky_brightness"]] * 3, 1))
    sky = mark(unreal.SkyLight, "Sky", "Light", (0, 0, 30)).light_component
    sky.set_mobility(unreal.ComponentMobility.MOVABLE)
    for n, v in {"real_time_capture": True, "intensity": look["sky"] / look["sky_brightness"], "volumetric_scattering_intensity": .4, "light_color": colour(look["sky_colour"])}.items():
        sky.set_editor_property(n, v)
    if look["volumetric_clouds"]:
        c = mark(unreal.VolumetricCloud, "Clouds", "Light").get_component_by_class(unreal.VolumetricCloudComponent)
        c.set_editor_property("material", eal.load_asset(look["cloud_material"]))
    fog = mark(unreal.ExponentialHeightFog, "Fog", "Light").component
    for n, v in {"fog_density": look["fog"], "fog_height_falloff": look["fog_falloff"], "enable_volumetric_fog": True, "volumetric_fog_scattering_distribution": .55, "volumetric_fog_distance": 5000.0, "sky_atmosphere_ambient_contribution_color_scale": unreal.LinearColor(.5, .55, .65, 1)}.items():
        fog.set_editor_property(n, v)
    post = mark(unreal.PostProcessVolume, "Look", "Light")
    post.set_editor_property("unbound", True)
    q = post.get_editor_property("settings")
    grade, tint = lambda v: unreal.Vector4(1, 1, 1, v), lambda c: unreal.Vector4(*c, 1)
    lens = {"grain": ("film_grain_intensity",), "fringe": ("scene_fringe_intensity",), "flare": ("lens_flare_intensity",), "shadows": ("color_gain_shadows",), "highlights": ("color_gain_highlights",), "local_contrast": ("local_exposure_highlight_contrast_scale", "local_exposure_shadow_contrast_scale")}
    camera = {n: tint(v) if k in ("shadows", "highlights") else v for k, v in s.get("look", {}).items() for n in lens.get(k, ())}          # what the theme does not name stays as the project has it
    if look["focus"]:
        camera.update(depth_of_field_focal_distance=look["focus"] * CM, depth_of_field_fstop=look["aperture"])
    for n, v in {"auto_exposure_method": unreal.AutoExposureMethod.AEM_MANUAL, "auto_exposure_apply_physical_camera_exposure": False, "auto_exposure_bias": look["exposure"], "bloom_intensity": look["bloom"], "vignette_intensity": look["vignette"], "motion_blur_amount": .2, "white_temp": look["temperature"],
                 "color_saturation": grade(look["saturation"]), "color_contrast": grade(look["contrast"]), "dynamic_global_illumination_method": unreal.DynamicGlobalIlluminationMethod.LUMEN, "reflection_method": unreal.ReflectionMethod.LUMEN, "lumen_scene_detail": 2.0, "lumen_final_gather_quality": 2.0, "lumen_max_trace_distance": 6000.0, **camera}.items():
        q.set_editor_property("override_" + n, True)
        q.set_editor_property(n, v)
    post.set_editor_property("settings", q)
    at = s["start"]
    mark(unreal.PlayerStart, "Start", "Game", (at[0], at[1], at[2] + 1.0))
    for m in s["markers"]:
        mark(unreal.TargetPoint, m["kind"], "Game", (m["at"][0], m["at"][1], m["at"][2] + 1.0), tags=("worldstudio", m["kind"]))
    if not levels.save_current_level() or not eal.save_directory(base, True, True):
        raise RuntimeError("the level could not be saved")
    want = sum(len(x["transforms"]) for x in s["meshes"])
    return {"success": placed == want, "level": level, "meshes": len(mesh), "imported": fresh, "nanite_meshes": sum(m.get_editor_property("nanite_settings").enabled for m in mesh.values()), "instances_expected": want, "instances": placed, "materials": len(mats), "lights": len(s["lights"]), "triangles_shown": s["triangles_shown"]}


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
