using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    public sealed class PropRule
    {
        public string Type { get; set; }
        /// <summary>wall | corner | floor | center</summary>
        public string Anchor { get; set; } = "wall";
        /// <summary>Roles it may appear in; null = any.</summary>
        public List<string> Roles { get; set; }
        public double Weight { get; set; } = 1;
        public double Radius { get; set; } = 0.4;
        public double Height { get; set; } = 1;
        public bool Blocks { get; set; } = true;
        public double ScaleMin { get; set; } = 0.9;
        public double ScaleMax { get; set; } = 1.1;
        /// <summary>Metres to the next prop of the same type.</summary>
        public double MinSpacing { get; set; } = 3;
        public string Kind { get; set; } = Kinds.Prop;
    }

    /// <summary>A small staged scene that tells the player something: one focus prop with satellites around it.</summary>
    public sealed class Vignette
    {
        public string Id { get; set; }
        public List<string> Roles { get; set; }
        public string Focus { get; set; }
        public double FocusRadius { get; set; } = 0.6;
        public double FocusHeight { get; set; } = 1;
        public List<string> Satellites { get; set; } = new List<string>();
        public string Story { get; set; }
    }

    public sealed class StyleProfile
    {
        public string Id { get; set; }
        /// <summary>Words matched against art_style and theme.</summary>
        public List<string> Keywords { get; set; } = new List<string>();
        public List<PropRule> Props { get; set; } = new List<PropRule>();
        public List<Vignette> Vignettes { get; set; } = new List<Vignette>();
        public string LandmarkProp { get; set; } = "statue";
        /// <summary>Props per 100 m² of room floor at density 1.</summary>
        public double PropsPer100m2 { get; set; } = 7;
        public string TimeOfDay { get; set; } = "interior";
        public string Weather { get; set; } = "clear";
        public double[] Ambient { get; set; } = { 0.25, 0.27, 0.32 };
        public double[] Sun { get; set; } = { 1, 0.95, 0.85 };
        public double SunIntensity { get; set; } = 1;
        public double[] Fog { get; set; } = { 0.5, 0.55, 0.6 };
        public double FogDensity { get; set; } = 0.005;
        public double[] PathLight { get; set; } = { 1, 0.62, 0.28 };
        public double[] RewardLight { get; set; } = { 1, 0.85, 0.45 };
        public double[] DangerLight { get; set; } = { 1, 0.2, 0.12 };
        public double[] LandmarkLight { get; set; } = { 0.45, 0.7, 1 };
        public double Exposure { get; set; }
        public double Bloom { get; set; } = 0.4;
        public double Vignette { get; set; } = 0.2;
        public double Saturation { get; set; }
        public double Contrast { get; set; } = 5;
        /// <summary>Material tints for adapters: floor, wall, pillar, trim, accent (linear RGB).</summary>
        public Dictionary<string, double[]> Palette { get; set; } = new Dictionary<string, double[]>();
        public string PathLightProp { get; set; } = "torch_wall";
        /// <summary>Look used when the spec names none. Null = plain. Give an id and only what differs from its defaults.</summary>
        public LookSetup Look { get; set; }
    }

    public static class Styles
    {
        private static readonly SortedDictionary<string, StyleProfile> All = new SortedDictionary<string, StyleProfile>(StringComparer.Ordinal);
        static Styles() { foreach (var s in BuiltIn()) All[s.Id] = s; }
        /// <summary>Hosts call this for each JSON file in Profiles/ArtStyle; files override built-ins of the same id.</summary>
        public static void Register(StyleProfile s) { lock (All) All[s.Id] = s; }
        public static IEnumerable<StyleProfile> List() { lock (All) return new List<StyleProfile>(All.Values); }

        public static StyleProfile Resolve(LevelSpec spec)
        {
            lock (All)
            {
                StyleProfile s;
                if (!string.IsNullOrEmpty(spec.Environment.StyleProfile))
                {
                    if (All.TryGetValue(spec.Environment.StyleProfile, out s)) return s;
                    throw new SpecException("environment.style_profile '" + spec.Environment.StyleProfile + "' not found. Known: " + string.Join(", ", All.Keys));
                }
                string text = ((spec.ArtStyle ?? "") + " " + (spec.Theme ?? "")).ToLowerInvariant(); StyleProfile best = All["neutral"]; int bs = 0;
                foreach (var k in All.Values) { int c = 0; foreach (string w in k.Keywords) if (text.Contains(w)) c++; if (c > bs) { bs = c; best = k; } }
                return best;
            }
        }

        private static PropRule P(string type, string anchor, double w, double r, double h, bool blocks, double spacing, params string[] roles)
        {
            return new PropRule { Type = type, Anchor = anchor, Weight = w, Radius = r, Height = h, Blocks = blocks, MinSpacing = spacing, Roles = roles.Length == 0 ? null : new List<string>(roles) };
        }
        private static Vignette V(string id, string focus, double r, double h, string story, string[] roles, params string[] sat)
        {
            return new Vignette { Id = id, Focus = focus, FocusRadius = r, FocusHeight = h, Story = story, Roles = new List<string>(roles), Satellites = new List<string>(sat) };
        }

        public static List<StyleProfile> BuiltIn()
        {
            var l = new List<StyleProfile>();
            l.Add(new StyleProfile
            {
                Id = "neutral", Keywords = { "graybox", "neutral" }, PropsPer100m2 = 4,
                Props = { P("crate", "wall", 2, 0.5, 1, true, 3), P("barrel", "corner", 2, 0.4, 1, true, 2), P("column_marker", "wall", 1, 0.3, 2, true, 6) },
                Palette = { { "floor", new[] { 0.45, 0.45, 0.47 } }, { "wall", new[] { 0.3, 0.32, 0.36 } }, { "pillar", new[] { 0.38, 0.38, 0.42 } }, { "trim", new[] { 0.6, 0.6, 0.6 } }, { "accent", new[] { 0.9, 0.5, 0.1 } } }
            });
            l.Add(new StyleProfile
            {
                Id = "dark_fantasy", Keywords = { "dark", "gothic", "cathedral", "ruin", "ancient", "crypt", "dungeon" }, PropsPer100m2 = 8,
                Props =
                {
                    P("rubble", "wall", 3, 0.6, 0.6, true, 3), P("bone_pile", "corner", 1.6, 0.45, 0.3, false, 4), P("candle_cluster", "wall", 2, 0.3, 0.5, false, 3),
                    P("urn", "corner", 2, 0.35, 0.8, true, 2), P("broken_bench", "wall", 1.2, 0.8, 0.7, true, 4, "explore", "rest", "start", "boss"), P("bookshelf", "wall", 1.5, 0.7, 2.2, true, 4, "shop", "secret", "puzzle", "explore"),
                    P("banner_torn", "wall", 1.4, 0.2, 2.6, false, 5), P("roots", "wall", 1.2, 0.7, 1.2, true, 5), P("cracked_slab", "floor", 2, 0.7, 0.06, false, 4), P("blood_stain", "floor", 1.2, 0.6, 0.02, false, 6, "combat", "elite", "boss"),
                    P("chains", "corner", 1, 0.2, 2.5, false, 5, "combat", "elite", "boss", "key"), P("sarcophagus", "wall", 1.2, 1.0, 0.9, true, 6, "treasure", "secret", "key", "elite", "explore")
                },
                Vignettes =
                {
                    V("fallen_expedition", "campfire_cold", 0.5, 0.3, "An expedition camped here and never left: cold fire, scattered packs, one skeleton facing the door it did not reach.", new[] { "start", "explore" }, "backpack", "skeleton_seated", "lantern_broken"),
                    V("last_stand", "barricade", 1.0, 1.0, "Defenders held this room; the barricade faces the way the player is heading, warning of what came from there.", new[] { "combat", "elite" }, "sword_stuck", "shield_broken", "skeleton_prone"),
                    V("vigil", "altar_small", 0.8, 1.0, "Someone still lights these candles. The last quiet place before the boss.", new[] { "rest" }, "candle_cluster", "candle_cluster", "offering_bowl"),
                    V("hidden_study", "lectern", 0.5, 1.2, "A scholar walled themselves in to finish the work on the lectern.", new[] { "secret" }, "book_stack", "candle_cluster", "map_scroll"),
                    V("hoard", "sarcophagus_open", 1.0, 0.9, "Grave goods, already half looted: the thief's rope still hangs from the wall.", new[] { "treasure", "key" }, "coin_pile", "urn", "rope")
                },
                LandmarkProp = "statue_colossal", TimeOfDay = "interior", Weather = "mist",
                Ambient = new[] { 0.16, 0.18, 0.25 }, Sun = new[] { 0.55, 0.65, 0.95 }, SunIntensity = 0.5, Fog = new[] { 0.10, 0.12, 0.17 }, FogDensity = 0.012, Exposure = 0.35, Bloom = 0.8, Vignette = 0.3, Saturation = -12, Contrast = 14,
                Palette = { { "floor", new[] { 0.20, 0.19, 0.19 } }, { "wall", new[] { 0.13, 0.13, 0.155 } }, { "pillar", new[] { 0.21, 0.20, 0.22 } }, { "trim", new[] { 0.30, 0.26, 0.19 } }, { "accent", new[] { 0.55, 0.08, 0.06 } } }
            });
            l.Add(new StyleProfile
            {
                Id = "forest_ruins", Keywords = { "forest", "overgrown", "moss", "jungle", "grove" }, PropsPer100m2 = 10,
                Props =
                {
                    P("fern", "wall", 3, 0.4, 0.6, false, 1.5), P("moss_rock", "wall", 2.5, 0.6, 0.7, true, 3), P("roots", "wall", 2.5, 0.7, 1.2, true, 4), P("mushroom_cluster", "corner", 2, 0.3, 0.4, false, 2.5),
                    P("rubble", "wall", 2, 0.6, 0.6, true, 3), P("fallen_leaves", "floor", 3, 0.8, 0.02, false, 3), P("sapling", "corner", 1.5, 0.3, 2.2, true, 5), P("urn", "corner", 1, 0.35, 0.8, true, 3), P("vine_curtain", "wall", 1.5, 0.2, 2.6, false, 4)
                },
                Vignettes =
                {
                    V("abandoned_camp", "campfire_cold", 0.5, 0.3, "Rangers' camp overtaken by roots in a single season.", new[] { "start", "explore", "rest" }, "backpack", "bedroll", "lantern_broken"),
                    V("shrine", "altar_small", 0.8, 1.0, "The forest grew around the shrine, not over it.", new[] { "secret", "treasure", "rest" }, "offering_bowl", "mushroom_cluster", "candle_cluster"),
                    V("ambush_site", "cart_broken", 1.1, 1.1, "A supply cart stopped here; the arrows came from the next room.", new[] { "combat", "elite" }, "arrow_cluster", "crate", "skeleton_prone")
                },
                LandmarkProp = "ancient_tree", TimeOfDay = "day", Weather = "mist",
                Ambient = new[] { 0.24, 0.30, 0.25 }, Sun = new[] { 1, 0.93, 0.74 }, SunIntensity = 0.9, Fog = new[] { 0.32, 0.42, 0.36 }, FogDensity = 0.010, PathLight = new[] { 0.95, 0.75, 0.40 }, LandmarkLight = new[] { 0.5, 1.0, 0.65 }, Exposure = 0.2, Bloom = 0.6, Vignette = 0.22, Saturation = 4, Contrast = 8,
                Palette = { { "floor", new[] { 0.22, 0.24, 0.17 } }, { "wall", new[] { 0.17, 0.20, 0.155 } }, { "pillar", new[] { 0.27, 0.28, 0.23 } }, { "trim", new[] { 0.32, 0.38, 0.20 } }, { "accent", new[] { 0.30, 0.65, 0.38 } } }
            });
            l.Add(new StyleProfile
            {
                Id = "stylized_nature", Keywords = { "nature", "alpine", "mountain", "island", "voxel", "pastoral", "bright" }, TimeOfDay = "day", Weather = "clear", PropsPer100m2 = 4,
                Props = { P("moss_rock", "wall", 2, 0.6, 0.7, true, 3), P("fern", "wall", 2, 0.4, 0.6, false, 2) }, LandmarkProp = "stone_circle",
                Ambient = new[] { 0.42, 0.48, 0.56 }, Sun = new[] { 1, 0.95, 0.84 }, SunIntensity = 1.3, Fog = new[] { 0.66, 0.76, 0.86 }, FogDensity = 0.0022, Bloom = 0.3, Vignette = 0.12, Saturation = 10, Contrast = 6,
                Palette = { { "floor", new[] { 0.36, 0.42, 0.24 } }, { "wall", new[] { 0.40, 0.38, 0.36 } }, { "pillar", new[] { 0.45, 0.43, 0.40 } }, { "trim", new[] { 0.55, 0.48, 0.34 } }, { "accent", new[] { 0.95, 0.60, 0.20 } } }
            });
            l.Add(new StyleProfile
            {
                Id = "sky_course", Keywords = { "parkour", "sky", "abstract", "neon", "course", "cube" }, TimeOfDay = "dusk", Weather = "clear",
                Ambient = new[] { 0.40, 0.42, 0.55 }, Sun = new[] { 1, 0.80, 0.62 }, SunIntensity = 1.2, Fog = new[] { 0.55, 0.50, 0.66 }, FogDensity = 0.003, Bloom = 0.5, Vignette = 0.12, Saturation = 12,
                Palette = { { "floor", new[] { 0.55, 0.56, 0.62 } }, { "wall", new[] { 0.40, 0.42, 0.52 } }, { "pillar", new[] { 0.45, 0.47, 0.58 } }, { "trim", new[] { 0.95, 0.65, 0.25 } }, { "accent", new[] { 0.20, 0.75, 0.85 } } }
            });
            return l;
        }
    }
}
