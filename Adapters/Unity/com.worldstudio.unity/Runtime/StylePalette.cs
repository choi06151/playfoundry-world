using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldStudio.UnityAdapter
{
    /// <summary>Named colours of the built-in placeholder art. All props share one material whose texture holds these entries.</summary>
    public enum Slot
    {
        Floor, Wall, Ceiling, Platform, Stair, Accent, Stone, StoneDark, Wood, WoodDark, Metal, Gold, Cloth, ClothAlt, Leaf, LeafDark, Bark, Rock, Bone, Flesh,
        EnemyA, EnemyB, Boss, Npc, White, Black, Dirt, Sand, Snow, Water, Fire, GlowCool, GlowDanger, GlowGoal, GlowMagic, Mushroom, Flower, Blood, Count
    }

    public sealed class StylePalette
    {
        public const int Side = 8;
        public string Name;
        public readonly Color[] Colors = new Color[(int)Slot.Count];
        /// <summary>none | flagstone | brick | grid | noise | panel</summary>
        public string FloorPattern = "flagstone", WallPattern = "brick";
        /// <summary>Grid lines are drawn on graybox surfaces when true.</summary>
        public bool Proto;

        public Color this[Slot s] { get { return Colors[(int)s]; } set { Colors[(int)s] = value; } }

        public static bool Emissive(Slot s) { return s == Slot.Fire || s == Slot.GlowCool || s == Slot.GlowDanger || s == Slot.GlowGoal || s == Slot.GlowMagic; }
        public static Vector2 UV(Slot s) { int i = (int)s; return new Vector2((i % Side + 0.5f) / Side, (i / Side + 0.5f) / Side); }

        private static Color C(int hex) { return new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f, 1); }

        private StylePalette Set(params object[] kv)
        {
            for (int i = 0; i < kv.Length; i += 2) Colors[(int)(Slot)kv[i]] = C((int)kv[i + 1]);
            return this;
        }

        private static StylePalette Base()
        {
            return new StylePalette { Name = "neutral", Proto = true, FloorPattern = "grid", WallPattern = "grid" }.Set(
                Slot.Floor, 0x8d9196, Slot.Wall, 0xb9bdc2, Slot.Ceiling, 0x6f747a, Slot.Platform, 0x7f98b0, Slot.Stair, 0xa3a08f, Slot.Accent, 0xd98c3a,
                Slot.Stone, 0x9a9a9c, Slot.StoneDark, 0x5b5d62, Slot.Wood, 0x8a5f3a, Slot.WoodDark, 0x553a24, Slot.Metal, 0x8c949e, Slot.Gold, 0xe0b040,
                Slot.Cloth, 0x9c2f35, Slot.ClothAlt, 0x3b5a94, Slot.Leaf, 0x5c9a45, Slot.LeafDark, 0x3a6f38, Slot.Bark, 0x5e4630, Slot.Rock, 0x7c7a78,
                Slot.Bone, 0xd9d0b8, Slot.Flesh, 0xd1a084, Slot.EnemyA, 0xb23b3b, Slot.EnemyB, 0x6e2f4e, Slot.Boss, 0x4a1c28, Slot.Npc, 0x3f7fbf,
                Slot.White, 0xf0f0f0, Slot.Black, 0x1a1a1e, Slot.Dirt, 0x735a40, Slot.Sand, 0xd2bd86, Slot.Snow, 0xe9f0f6, Slot.Water, 0x2f7fa8,
                Slot.Fire, 0xffa040, Slot.GlowCool, 0x55c8ff, Slot.GlowDanger, 0xff3a2c, Slot.GlowGoal, 0xffdc5a, Slot.GlowMagic, 0xb070ff,
                Slot.Mushroom, 0xc04a3a, Slot.Flower, 0xe889b8, Slot.Blood, 0x3f1013);
        }

        private static bool Has(string s, params string[] words)
        {
            foreach (var w in words) if (s.IndexOf(w, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// <summary>Palette from the free-text theme and art style. Unknown words give the neutral prototype look.</summary>
        public static StylePalette For(string theme, string artStyle)
        {
            string s = ((theme ?? "") + " " + (artStyle ?? "")).ToLowerInvariant();
            var p = Base();
            if (Has(artStyle == null ? "" : artStyle.ToLowerInvariant(), "graybox", "greybox", "prototype") && string.IsNullOrEmpty(theme)) return p;
            if (Has(s, "lava", "volcan", "hell", "infern", "ember"))
            {
                p.Name = "volcanic"; p.Set(Slot.Floor, 0x5a4a46, Slot.Wall, 0x4a3b3a, Slot.Ceiling, 0x2c2424, Slot.Platform, 0x6b514a, Slot.Stair, 0x6a5852, Slot.Stone, 0x6a5854, Slot.StoneDark, 0x3a2e2e, Slot.Rock, 0x4d4240, Slot.Accent, 0xe0562a, Slot.Leaf, 0x7a5a34, Slot.LeafDark, 0x563e28);
            }
            else if (Has(s, "ice", "snow", "frost", "glaci", "winter"))
            {
                p.Name = "ice"; p.Set(Slot.Floor, 0xa9c2d3, Slot.Wall, 0x86a6bf, Slot.Ceiling, 0x56738a, Slot.Platform, 0x9fc4da, Slot.Stair, 0xb5cad6, Slot.Stone, 0x9db4c4, Slot.StoneDark, 0x54697c, Slot.Rock, 0x8ba0b0, Slot.Accent, 0x4aa8d8, Slot.Leaf, 0x6f9c94, Slot.LeafDark, 0x466f70);
            }
            else if (Has(s, "desert", "sand", "egypt", "tomb", "pyramid"))
            {
                p.Name = "desert"; p.Set(Slot.Floor, 0xc9ab77, Slot.Wall, 0xb8935e, Slot.Ceiling, 0x7c6240, Slot.Platform, 0xc29a63, Slot.Stair, 0xcdb586, Slot.Stone, 0xc4a877, Slot.StoneDark, 0x80643f, Slot.Rock, 0xb08a5b, Slot.Accent, 0x2f8f9a, Slot.Leaf, 0x8a9a4a, Slot.LeafDark, 0x66743a);
            }
            else if (Has(s, "scifi", "sci-fi", "sci_fi", "cyber", "neon", "space", "tech", "lab", "industrial"))
            {
                p.Name = "scifi"; p.FloorPattern = "panel"; p.WallPattern = "panel";
                p.Set(Slot.Floor, 0x4c5562, Slot.Wall, 0x6b7686, Slot.Ceiling, 0x343b46, Slot.Platform, 0x5a6c86, Slot.Stair, 0x5b6675, Slot.Stone, 0x7a8493, Slot.StoneDark, 0x39414d, Slot.Rock, 0x5a6270, Slot.Accent, 0x27d0e0, Slot.Wood, 0x59677a, Slot.WoodDark, 0x364150, Slot.Cloth, 0x1f9fb8);
                p.Proto = false; return p;
            }
            else if (!Has(s, "forest", "moss", "overgrown", "jungle", "cave", "sky") && Has(s, "gothic", "dark", "cathedral", "crypt", "undead", "castle", "medieval", "dungeon", "horror", "souls", "abbey"))
            {
                p.Name = "gothic"; p.Set(Slot.Floor, 0x74706c, Slot.Wall, 0x68646a, Slot.Ceiling, 0x38363c, Slot.Platform, 0x6d6970, Slot.Stair, 0x7d7873, Slot.Stone, 0x86827f, Slot.StoneDark, 0x47454c, Slot.Rock, 0x635f60, Slot.Accent, 0x8e2430, Slot.Wood, 0x6a452c, Slot.WoodDark, 0x3d281b, Slot.Leaf, 0x5b6a40, Slot.LeafDark, 0x3d4a30);
            }
            else if (Has(s, "forest", "nature", "jungle", "grove", "garden", "meadow", "ruin"))
            {
                p.Name = "forest"; p.Set(Slot.Floor, 0x7d8a5c, Slot.Wall, 0x7b7c6c, Slot.Ceiling, 0x4b5240, Slot.Platform, 0x8a8f6a, Slot.Stair, 0x92917a, Slot.Stone, 0x8d8f80, Slot.StoneDark, 0x55594a, Slot.Rock, 0x7f8174, Slot.Accent, 0x7fb04a);
            }
            else if (Has(s, "cave", "crystal", "underground", "mine"))
            {
                p.Name = "cave"; p.FloorPattern = "noise"; p.WallPattern = "noise";
                p.Set(Slot.Floor, 0x6f655c, Slot.Wall, 0x5d5550, Slot.Ceiling, 0x3b3634, Slot.Platform, 0x76695c, Slot.Stair, 0x7b6f63, Slot.Stone, 0x7b726a, Slot.StoneDark, 0x47413d, Slot.Rock, 0x6b625b, Slot.Accent, 0x55c8c8);
                p.Proto = false; return p;
            }
            else if (Has(s, "sky", "cloud", "candy", "toy", "cute", "casual", "cartoon"))
            {
                p.Name = "bright"; p.Set(Slot.Floor, 0xe3d3b0, Slot.Wall, 0xf2e8d5, Slot.Ceiling, 0xb7a98f, Slot.Platform, 0x7cc4c0, Slot.Stair, 0xe7d9bd, Slot.Stone, 0xd9cfbd, Slot.StoneDark, 0x9d907c, Slot.Accent, 0xff8f5a, Slot.Leaf, 0x7ccf5f, Slot.LeafDark, 0x4faa54);
            }
            else return p;
            p.Proto = false; p.FloorPattern = "flagstone"; p.WallPattern = "brick";
            return p;
        }

        /// <summary>Colours of a stylized map: large surfaces from the look, everything else clearer and never close to black.</summary>
        public void Apply(WorldStudio.Core.LookSetup look)
        {
            for (int i = 0; i < Colors.Length; i++) Colors[i] = Clear(Colors[i]);
            Color floor = Of(look, "floor"), wall = Of(look, "wall"), pillar = Of(look, "pillar"), accent = Of(look, "accent");
            this[Slot.Floor] = this[Slot.Platform] = floor; this[Slot.Stair] = Color.Lerp(floor, Color.white, 0.08f); this[Slot.Wall] = wall; this[Slot.Ceiling] = Color.Lerp(wall, Color.black, 0.3f);
            this[Slot.Stone] = this[Slot.Rock] = pillar; this[Slot.StoneDark] = Color.Lerp(Color.Lerp(pillar, floor, 0.4f), Color.black, 0.35f); this[Slot.Accent] = this[Slot.Cloth] = accent; Proto = false;
        }
        public static Color Of(WorldStudio.Core.LookSetup look, string name) { double[] c; return look.Colors != null && look.Colors.TryGetValue(name, out c) ? Conv.FromLinear(c, Color.grey) : Color.grey; }
        /// <summary>More saturated and lifted out of black; greys stay grey.</summary>
        public static Color Clear(Color c) { float h, s, v; Color.RGBToHSV(c, out h, out s, out v); return Color.HSVToRGB(h, Mathf.Clamp01(s * 1.25f), Mathf.Clamp01(0.12f + v * 0.92f)); }

        /// <summary>Colour of a voxel or biome from its name.</summary>
        public Color Natural(string name)
        {
            string s = (name ?? "").ToLowerInvariant();
            if (Has(s, "snow_grass", "snowy")) return C(0xdfe8ee);
            if (Has(s, "snow", "tundra", "peak")) return C(0xeaf1f7);
            if (Has(s, "packed_ice", "ice", "glaci")) return C(0xa8d4ea);
            if (Has(s, "lava", "magma")) return C(0xff6a20);
            if (Has(s, "deep_ocean", "ocean", "water", "river", "lake")) return C(0x2e7fae);
            if (Has(s, "coal")) return C(0x3c3c40);
            if (Has(s, "iron")) return C(0xb98d6e);
            if (Has(s, "gold")) return C(0xe2b440);
            if (Has(s, "crystal", "diamond", "gem")) return C(0x5fd6dc);
            if (Has(s, "moss")) return C(0x68803f);
            if (Has(s, "bedrock")) return C(0x343438);
            if (Has(s, "sandstone")) return C(0xc9a968);
            if (Has(s, "red_sand", "mesa", "badland", "terracotta", "clay")) return C(0xb5643c);
            if (Has(s, "sand", "beach", "desert", "dune", "shore")) return C(0xdac583);
            if (Has(s, "dark_leaves", "conifer", "taiga", "pine")) return C(0x3f6b46);
            if (Has(s, "leaves", "foliage", "canopy")) return C(0x4f8f3e);
            if (Has(s, "jungle")) return C(0x3f8a35);
            if (Has(s, "swamp", "marsh")) return C(0x5b6b3e);
            if (Has(s, "savanna")) return C(0xb1a750);
            if (Has(s, "forest", "wood_land")) return C(0x4d8040);
            if (Has(s, "grass", "plain", "meadow", "turf", "valley", "lowland")) return C(0x74a94c);
            if (Has(s, "log", "trunk", "wood", "plank", "bark")) return C(0x74532f);
            if (Has(s, "podzol", "mud")) return C(0x5b4630);
            if (Has(s, "dirt", "soil", "trail", "path", "earth")) return C(0x86643f);
            if (Has(s, "gravel", "scree")) return C(0x8f8b85);
            if (Has(s, "mushroom")) return Colors[(int)Slot.Mushroom];
            if (Has(s, "cobble", "brick")) return C(0x77777c);
            if (Has(s, "stone", "rock", "cliff", "mountain", "alpine", "highland", "granite")) return C(0x84827f);
            if (Has(s, "volcan", "ash", "basalt", "obsidian")) return C(0x4a4244);
            if (Has(s, "hill")) return C(0x6d9548);
            // Unknown names still get a stable, distinct colour.
            uint h = (uint)(WorldStudio.Core.Hash.Fnv64(s) & 0xffffff);
            return Color.HSVToRGB((h % 360) / 360f, 0.35f, 0.65f);
        }
    }
}
