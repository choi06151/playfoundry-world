using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WorldStudio.UnityAdapter
{
    /// <summary>Creates the few shared URP materials a level needs. One instance per build.</summary>
    public sealed class MaterialLibrary
    {
        public readonly StylePalette Style;
        /// <summary>Metres covered by one repeat of a surface texture.</summary>
        public const float MetresPerTile = 4f;
        private readonly IBuildBackend _backend;
        private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();
        private readonly Dictionary<string, Texture2D[]> _textures = new Dictionary<string, Texture2D[]>();

        /// <summary>Null = plain URP/Lit materials.</summary>
        public readonly WorldStudio.Core.LookSetup Look;

        public MaterialLibrary(StylePalette style, IBuildBackend backend, WorldStudio.Core.LookSetup look = null) { Style = style; _backend = backend; Look = look; }
        public int Count { get { return _materials.Count; } }

        public static Shader Lit()
        {
            var s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) throw new System.InvalidOperationException("Shader 'Universal Render Pipeline/Lit' not found. The Universal Render Pipeline must be installed and assigned (menu World Studio > Set Up URP Project).");
            return s;
        }

        public static Shader Stylized()
        {
            var s = Resources.Load<Shader>("WorldStudioStylized");
            if (s == null || !s.isSupported) throw new System.InvalidOperationException("Shader 'World Studio/Stylized' is missing or does not work with this render pipeline (needs URP).");
            return s;
        }

        /// <summary>Empty material in the look of the level.</summary>
        private Material Body(string key)
        {
            if (Look == null) return Make(key, Lit());
            var m = Make(key, Stylized()); Dress(m); return m;
        }
        private void Dress(Material m)
        {
            m.SetFloat("_Bands", Look.ShadeBands); m.SetFloat("_BandSoftness", (float)Look.BandSoftness); m.SetFloat("_Rim", (float)Look.Rim); m.SetFloat("_Gradient", (float)Look.Gradient); m.SetFloat("_Paint", (float)Look.Pattern);
            m.SetFloat("_OutlineWidth", (float)Look.Outline); m.SetColor("_ShadowTint", Conv.FromLinear(Look.ShadowTint, new Color(0.6f, 0.6f, 0.8f)));
            m.SetShaderPassEnabled("SRPDefaultUnlit", Look.Outline > 0); // the outline pass
        }

        /// <summary>Same material without an outline: seams between merged floors and walls and marks on the ground would be drawn as broken lines.</summary>
        private Material Plain(string key, Material source)
        {
            Material m;
            if (_materials.TryGetValue(key, out m)) return m;
            m = new Material(source) { name = "WS_" + key }; m.SetFloat("_OutlineWidth", 0); m.SetShaderPassEnabled("SRPDefaultUnlit", false);
            return Keep(key, m);
        }
        /// <summary>Material of props that lie flat on the ground.</summary>
        public Material PaletteFlat() { return Look == null || Look.Outline <= 0 ? Palette() : Plain("PaletteFlat", Palette()); }
        /// <summary>Material of the large merged boxes; single stones and pillars keep their outline.</summary>
        public Material Ground(string kind) { return Look == null || Look.Outline <= 0 || (kind != "floor" && kind != "wall" && kind != "stair" && kind != "ceiling") ? Surface(kind) : Plain("Ground_" + kind, Surface(kind)); }

        /// <summary>A model from outside in the look of the level: keeps its colours and texture. Transparent and cut-out materials stay as they are.</summary>
        public Material Restyle(Material source)
        {
            if (Look == null || source == null || source.shader == null || source.shader.name == "World Studio/Stylized" || source.renderQueue > (int)RenderQueue.Geometry + 100) return source;
            string key = "Model_" + source.name + "_" + source.GetInstanceID(); Material m;
            if (_materials.TryGetValue(key, out m)) return m;
            m = Body(key);
            string map = source.HasProperty("_BaseMap") ? "_BaseMap" : source.HasProperty("_MainTex") ? "_MainTex" : null, tint = source.HasProperty("_BaseColor") ? "_BaseColor" : source.HasProperty("_Color") ? "_Color" : null;
            if (map != null) { m.SetTexture("_BaseMap", source.GetTexture(map)); m.SetTextureScale("_BaseMap", source.GetTextureScale(map)); m.SetTextureOffset("_BaseMap", source.GetTextureOffset(map)); }
            if (tint != null) m.SetColor("_BaseColor", source.GetColor(tint));
            if (source.IsKeywordEnabled("_EMISSION") && source.HasProperty("_EmissionColor")) { m.SetColor("_EmissionColor", source.GetColor("_EmissionColor")); if (source.HasProperty("_EmissionMap") && source.GetTexture("_EmissionMap") != null) m.SetTexture("_EmissionMap", source.GetTexture("_EmissionMap")); }
            return Keep(key, m);
        }

        private Material Make(string key, Shader shader)
        {
            return new Material(shader) { name = "WS_" + key, enableInstancing = true };
        }
        private Material Keep(string key, Material m) { _backend.Own(m, "Materials", m.name); _materials[key] = m; return m; }

        /// <summary>The one material of all built-in props.</summary>
        public Material Palette()
        {
            Material m;
            if (_materials.TryGetValue("Palette", out m)) return m;
            int n = StylePalette.Side;
            var tex = NewTex(n, n, false, false, "WS_PaletteColors");
            var em = NewTex(n, n, false, false, "WS_PaletteGlow");
            var c = new Color[n * n]; var e = new Color[n * n];
            for (int i = 0; i < c.Length; i++)
            {
                c[i] = i < (int)Slot.Count ? Style.Colors[i] : Color.magenta;
                e[i] = i < (int)Slot.Count && StylePalette.Emissive((Slot)i) ? Style.Colors[i] : Color.black;
            }
            tex.SetPixels(c); tex.Apply(false); em.SetPixels(e); em.Apply(false);
            Own(tex); Own(em);
            m = Body("Palette");
            m.SetTexture("_BaseMap", tex);
            if (Look == null) m.SetFloat("_Smoothness", 0.18f);
            Emission(m, em, Color.white * 2.2f);
            return Keep("Palette", m);
        }

        /// <summary>Texture of n flat colours laid out in one row, with matching glow.</summary>
        public Material Swatches(string key, IList<Color> colors, IList<bool> glow)
        {
            Material m;
            if (_materials.TryGetValue(key, out m)) return m;
            int n = Mathf.Max(1, colors.Count);
            var tex = NewTex(n, 1, false, false, "WS_" + key + "Colors");
            var em = NewTex(n, 1, false, false, "WS_" + key + "Glow");
            bool any = false;
            for (int i = 0; i < colors.Count; i++) { tex.SetPixel(i, 0, colors[i]); em.SetPixel(i, 0, glow[i] ? colors[i] : Color.black); any |= glow[i]; }
            tex.Apply(false); em.Apply(false);
            Own(tex); Own(em);
            m = Body(key);
            m.SetTexture("_BaseMap", tex);
            if (Look == null) m.SetFloat("_Smoothness", 0.05f);
            if (any) Emission(m, em, Color.white * 1.8f);
            return Keep(key, m);
        }

        private static void Emission(Material m, Texture map, Color c)
        {
            if (m.shader.name != "World Studio/Stylized") m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.SetTexture("_EmissionMap", map);
            m.SetColor("_EmissionColor", c);
        }

        /// <summary>Material of a graybox kind: floor, wall, pillar, platform, stair, door, ceiling, cover.</summary>
        public Material Surface(string kind)
        {
            Material m;
            if (_materials.TryGetValue(kind, out m)) return m;
            Slot slot; string pattern; float smooth = 0.15f;
            switch (kind)
            {
                case "floor": slot = Slot.Floor; pattern = Style.FloorPattern; smooth = 0.25f; break;
                case "wall": slot = Slot.Wall; pattern = Style.WallPattern; break;
                case "ceiling": slot = Slot.Ceiling; pattern = Style.Proto ? "grid" : "noise"; break;
                case "pillar": slot = Slot.Stone; pattern = Style.Proto ? "grid" : "noise"; break;
                case "platform": slot = Slot.Platform; pattern = Style.Proto ? "grid" : "panel"; break;
                case "stair": slot = Slot.Stair; pattern = Style.Proto ? "grid" : "noise"; break;
                case "door": slot = Slot.Wood; pattern = "plank"; break;
                case "cover": slot = Slot.StoneDark; pattern = Style.Proto ? "grid" : "noise"; break;
                case "platform_start": slot = Slot.GlowCool; pattern = "panel"; break;
                case "platform_checkpoint": slot = Slot.Npc; pattern = "panel"; break;
                case "platform_goal": slot = Slot.Gold; pattern = "panel"; break;
                case "platform_optional": slot = Slot.Accent; pattern = "panel"; break;
                case "bridge": slot = Slot.Wood; pattern = "plank"; break;
                case "hazard": slot = Slot.GlowDanger; pattern = "noise"; break;
                case "door_locked": slot = Slot.Gold; pattern = "plank"; break;
                case "door_gate": slot = Slot.Metal; pattern = "plank"; break;
                case "accent": slot = Slot.Accent; pattern = "noise"; break;
                default: slot = Slot.Stone; pattern = "noise"; break;
            }
            if (Look != null)
            {
                // no texture: broad patches come from the shader, masonry from real stones (Dresser)
                m = Body("Surface_" + kind); m.SetColor("_BaseColor", kind == "trim" ? StylePalette.Of(Look, "trim") : Style[slot]);
                return Keep(kind, m);
            }
            var t = Textures(pattern);
            m = Make("Surface_" + kind, Lit());
            m.SetTexture("_BaseMap", t[0]);
            m.SetColor("_BaseColor", Style[slot]);
            m.SetTexture("_BumpMap", t[1]);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.SetFloat("_Smoothness", smooth);
            return Keep(kind, m);
        }

        public Material Water()
        {
            Material m;
            if (_materials.TryGetValue("Water", out m)) return m;
            m = Make("Water", Lit());
            Color c = Style[Slot.Water]; c.a = 0.72f;
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", 0.9f);
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)RenderQueue.Transparent;
            return Keep("Water", m);
        }

        public Material Terrain()
        {
            Material m;
            if (_materials.TryGetValue("Terrain", out m)) return m;
            var s = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (s == null) throw new System.InvalidOperationException("Shader 'Universal Render Pipeline/Terrain/Lit' not found.");
            return Keep("Terrain", new Material(s) { name = "WS_Terrain", enableInstancing = true });
        }

        /// <summary>
        /// Gradient sky as a small cube map: exactly the fog colour at and below the horizon, so distant geometry melts into it and levels that
        /// float in the air have no fake ground. Colours are linear.
        /// </summary>
        public Material Sky(Color horizon, Color zenith, Color sun, Vector3 toSun)
        {
            Material m;
            if (_materials.TryGetValue("Sky", out m)) return m;
            var s = Shader.Find("Skybox/Cubemap");
            if (s == null) return null;
            const int n = 64;
            var cube = new Cubemap(n, TextureFormat.RGBAHalf, false) { name = "WS_SkyCube", filterMode = FilterMode.Bilinear };
            var px = new Color[n * n]; toSun = toSun.normalized;
            for (int f = 0; f < 6; f++)
            {
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = 2 * (x + 0.5f) / n - 1, v = 2 * (y + 0.5f) / n - 1; Vector3 d;
                        switch ((CubemapFace)f)
                        {
                            case CubemapFace.PositiveX: d = new Vector3(1, -v, -u); break;
                            case CubemapFace.NegativeX: d = new Vector3(-1, -v, u); break;
                            case CubemapFace.PositiveY: d = new Vector3(u, 1, v); break;
                            case CubemapFace.NegativeY: d = new Vector3(u, -1, -v); break;
                            case CubemapFace.PositiveZ: d = new Vector3(u, -v, 1); break;
                            default: d = new Vector3(-u, -v, -1); break;
                        }
                        d.Normalize();
                        float up = Mathf.Max(0, d.y), glow = Mathf.Pow(Mathf.Max(0, Vector3.Dot(d, toSun)), 24) * Mathf.Clamp01(d.y * 8 + 0.4f);
                        Color c = Color.Lerp(horizon, zenith, 1 - Mathf.Pow(1 - up, 2.2f)) * (d.y < 0 ? Mathf.Lerp(1, 0.8f, -d.y) : 1) + sun * (0.45f * glow); c.a = 1;
                        px[y * n + x] = c;
                    }
                cube.SetPixels(px, (CubemapFace)f);
            }
            cube.Apply(false);
            _backend.Own(cube, "Environment", cube.name);
            m = new Material(s) { name = "WS_Sky" };
            m.SetTexture("_Tex", cube); m.SetFloat("_Exposure", 1f);
            return Keep("Sky", m);
        }

        public Material Sprite()
        {
            Material m;
            if (_materials.TryGetValue("Sprite", out m)) return m;
            var s = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
            return Keep("Sprite", new Material(s) { name = "WS_Sprite" });
        }

        /// <summary>Tiling noise texture in one colour, for terrain layers.</summary>
        public Texture2D Ground(string name, Color c, float contrast)
        {
            const int n = 128;
            var t = NewTex(n, n, true, false, "WS_Ground_" + name);
            var px = new Color[n * n];
            int salt = (int)(WorldStudio.Core.Hash.Fnv64(name) & 0xffff);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float f = 0.55f * Noise(x, y, n, 6, salt) + 0.3f * Noise(x, y, n, 21, salt + 1) + 0.15f * Noise(x, y, n, 64, salt + 2);
                    float k = 1 + (f - 0.5f) * contrast;
                    px[y * n + x] = new Color(c.r * k, c.g * k, c.b * k, 0);
                }
            t.SetPixels(px); t.Apply(true);
            Own(t);
            return t;
        }

        // ---- procedural surface textures ----

        private void Own(Texture2D t) { _backend.Own(t, "Materials", t.name); }

        private static Texture2D NewTex(int w, int h, bool repeat, bool linear, string name)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, repeat, linear)
            {
                name = name, wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp, filterMode = repeat ? FilterMode.Trilinear : FilterMode.Point, anisoLevel = repeat ? 8 : 0
            };
        }

        private static float H(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }
        /// <summary>Periodic value noise in [0,1].</summary>
        private static float Noise(int px, int py, int n, int cells, int salt)
        {
            float fx = (float)px * cells / n, fy = (float)py * cells / n;
            int x = (int)fx, y = (int)fy; float tx = fx - x, ty = fy - y;
            tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
            int x1 = (x + 1) % cells, y1 = (y + 1) % cells; x %= cells; y %= cells;
            return Mathf.Lerp(Mathf.Lerp(H(x, y, salt), H(x1, y, salt), tx), Mathf.Lerp(H(x, y1, salt), H(x1, y1, salt), tx), ty);
        }

        /// <summary>[albedo, normal] for a pattern, 256 px covering <see cref="MetresPerTile"/> metres.</summary>
        private Texture2D[] Textures(string pattern)
        {
            Texture2D[] r;
            if (_textures.TryGetValue(pattern, out r)) return r;
            const int n = 256;
            var height = new float[n * n]; var tint = new float[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float grain = 0.6f * Noise(x, y, n, 16, 3) + 0.4f * Noise(x, y, n, 64, 5);
                    float h, t;
                    switch (pattern)
                    {
                        case "flagstone": Blocks(x, y, n, 4, 4, 3, out h, out t); break;
                        case "brick": Blocks(x, y, n, 4, 8, 3, out h, out t); break;
                        case "plank": Blocks(x, y, n, 16, 2, 2, out h, out t); break;
                        case "panel": Blocks(x, y, n, 2, 2, 4, out h, out t); t = 0.5f + (t - 0.5f) * 0.4f; grain = 0.5f + (grain - 0.5f) * 0.3f; break;
                        case "grid":
                            {
                                int m = n / 4, mx = x % m, my = y % m;
                                bool line = mx == 0 || my == 0 || mx == m - 1 || my == m - 1, major = x < 2 || y < 2 || x >= n - 2 || y >= n - 2;
                                h = 0.5f; grain = 0.5f; t = major ? -0.6f : line ? -0.1f : ((x / m + y / m) % 2 == 0 ? 0.62f : 0.42f);
                                break;
                            }
                        default: // noise
                            h = 0.6f * Noise(x, y, n, 5, 9) + 0.4f * Noise(x, y, n, 13, 11); t = h; break;
                    }
                    height[y * n + x] = pattern == "grid" ? 0.5f : h * 0.8f + grain * 0.2f;
                    float baseLum = 0.86f + (t - 0.5f) * 0.22f + (grain - 0.5f) * 0.16f;
                    if (h < 0.25f && pattern != "noise") baseLum *= 0.55f;
                    tint[y * n + x] = Mathf.Clamp01(baseLum);
                }
            var a = NewTex(n, n, true, false, "WS_" + pattern + "_Albedo");
            var nm = NewTex(n, n, true, true, "WS_" + pattern + "_Normal");
            var ca = new Color[n * n]; var cn = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float l = tint[y * n + x];
                    ca[y * n + x] = new Color(l, l, l, 1);
                    float dx = height[y * n + (x + n - 1) % n] - height[y * n + (x + 1) % n], dy = height[((y + n - 1) % n) * n + x] - height[((y + 1) % n) * n + x];
                    var v = new Vector3(dx * 1.4f, dy * 1.4f, 1).normalized;
                    // Valid for both plain RGB and DXT5nm (AG) unpacking: UnpackNormal multiplies r by a.
                    cn[y * n + x] = new Color(v.x * 0.5f + 0.5f, v.y * 0.5f + 0.5f, v.z * 0.5f + 0.5f, 1);
                }
            a.SetPixels(ca); a.Apply(true); nm.SetPixels(cn); nm.Apply(true);
            Own(a); Own(nm);
            return _textures[pattern] = new[] { a, nm };
        }

        private static void Blocks(int x, int y, int n, int cols, int rows, int groove, out float h, out float tint)
        {
            int bh = n / rows, row = y / bh, bw = n / cols, ox = (row % 2) * (bw / 2), xx = (x + ox) % n, col = xx / bw;
            int ex = Mathf.Min(xx % bw, bw - 1 - xx % bw), ey = Mathf.Min(y % bh, bh - 1 - y % bh), e = Mathf.Min(ex, ey);
            h = e < groove ? 0.05f + 0.15f * e / groove : Mathf.Clamp01(0.7f + 0.1f * (e - groove));
            tint = H(col, row, 17);
        }
    }
}
