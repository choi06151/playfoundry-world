using System;
using UnityEngine;

namespace WorldStudio.UnityAdapter
{
    /// <summary>A built-in placeholder: one low-poly mesh coloured through the palette texture.</summary>
    public sealed class PropShape
    {
        public MeshBuf Mesh = new MeshBuf();
        /// <summary>Size the mesh was modelled at; instances are scaled to the placement's height and radius.</summary>
        public float Height, Radius;
        /// <summary>Lies on the ground: height is not stretched.</summary>
        public bool Flat;
        /// <summary>Rendered shadows would only add noise.</summary>
        public bool NoShadow;
    }

    /// <summary>
    /// Composes recognisable placeholders from boxes, prisms and balls. Chosen by words inside the type name first, then by kind,
    /// so new archetype ids ("skeleton_archer_elite") still get a sensible figure.
    /// </summary>
    public sealed class PrimitiveProps
    {
        /// <summary>Rounded shapes of the stylized look instead of flat low-poly ones; null = plain.</summary>
        public WorldStudio.Core.LookSetup Look;
        private MeshBuf _b;
        private float _radius;

        private static bool Has(string s, params string[] w) { foreach (var x in w) if (s.IndexOf(x, StringComparison.Ordinal) >= 0) return true; return false; }

        // y of Box is the centre, y of Cyl is the foot.
        private void Box(Slot c, float x, float y, float z, float sx, float sy, float sz, float rx = 0, float ry = 0, float rz = 0)
        {
            _b.PaletteUV = StylePalette.UV(c);
            var keep = _b.M;
            _b.M = keep * Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(rx, ry, rz), Vector3.one);
            _b.Box(Vector3.zero, new Vector3(sx, sy, sz));
            _b.M = keep;
        }
        private void Cyl(Slot c, float x, float y, float z, float r0, float r1, float h, int sides = 8, float rx = 0, float ry = 0, float rz = 0)
        {
            _b.PaletteUV = StylePalette.UV(c);
            var keep = _b.M;
            _b.M = keep * Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(rx, ry, rz), Vector3.one);
            _b.Prism(Vector3.zero, r0, r1, h, sides);
            _b.M = keep;
        }
        private void Ball(Slot c, float x, float y, float z, float rx, float ry, float rz, int sides = 7, int rings = 4)
        {
            _b.PaletteUV = StylePalette.UV(c);
            _b.Ball(new Vector3(x, y, z), new Vector3(rx, ry, rz), sides, rings);
        }
        private void Ring(Slot c, float x, float y, float z, float r, float t, int sides, float start = 0, float sweep = 360)
        {
            _b.PaletteUV = StylePalette.UV(c);
            _b.Ring(new Vector3(x, y, z), r, t, sides, start, sweep);
        }

        public PropShape Build(string kind, string type)
        {
            var p = new PropShape();
            if (Look != null) { p.Mesh.Soft = true; p.Mesh.Exaggeration = (float)Look.Exaggeration; }
            _b = p.Mesh; _radius = 0;
            string t = (type ?? "").ToLowerInvariant();
            switch (kind)
            {
                case "enemy": Enemy(t); break;
                case "boss": Boss(t); break;
                case "npc": Npc(t); break;
                case "player_spawn": Spawn(); p.Flat = true; p.NoShadow = true; break;
                case "goal": Goal(); p.NoShadow = true; break;
                case "treasure": Chest(Has(t, "rare", "gold", "epic", "legend", "boss", "large")); break;
                case "shop": Shop(); break;
                case "checkpoint": if (Has(t, "fire")) Brazier(); else Checkpoint(); break;
                case "save_point": SavePoint(); break;
                case "quest": Quest(); break;
                case "portal": Portal(); break;
                case "key": Key(); break;
                case "trap": Trap(t); break;
                case "puzzle": case "interactive": if (!Object(t, p)) Lever(); break;
                case "resource": if (!Object(t, p)) Crystal(Slot.GlowMagic, 1f); break;
                case "light": if (!Object(t, p)) Torch(); break;
                case "landmark": if (!Landmark(t) && !Object(t, p)) Obelisk(); break;
                case "vegetation": if (!Object(t, p)) Bush(Slot.Leaf); break;
                case "decal": Decal(t); p.Flat = true; p.NoShadow = true; break;
                default: if (!Object(t, p)) Crate(); break;
            }
            float h = 0, r = 0;
            foreach (var v in _b.V) { h = Mathf.Max(h, v.y); r = Mathf.Max(r, new Vector2(v.x, v.z).magnitude); }
            p.Height = Mathf.Max(0.01f, h);
            p.Radius = _radius > 0 ? _radius : Mathf.Max(0.05f, r);
            return p;
        }

        private bool Object(string t, PropShape p)
        {
            if (Has(t, "campfire_cold")) { for (int i = 0; i < 7; i++) Ball(Slot.Rock, Mathf.Cos(i * 0.9f) * 0.45f, 0.07f, Mathf.Sin(i * 0.9f) * 0.45f, 0.13f, 0.1f, 0.13f, 5, 3); for (int i = 0; i < 3; i++) Box(Slot.WoodDark, 0, 0.12f, 0, 0.09f, 0.09f, 0.7f, 12, i * 60, 0); Cyl(Slot.Black, 0, 0, 0, 0.32f, 0.3f, 0.03f, 9); }
            else if (Has(t, "sword")) { Box(Slot.Metal, 0, 0.45f, 0, 0.09f, 0.9f, 0.025f, 0, 0, 9); Box(Slot.Gold, -0.14f, 0.9f, 0, 0.36f, 0.05f, 0.06f, 0, 0, 9); Cyl(Slot.WoodDark, -0.145f, 0.92f, 0, 0.025f, 0.025f, 0.2f, 6, 0, 0, 9); }
            else if (Has(t, "shield")) { Box(Slot.Wood, 0, 0.09f, 0, 0.6f, 0.06f, 0.75f, 0, 0, 9); Box(Slot.Metal, 0, 0.12f, 0, 0.66f, 0.04f, 0.1f, 0, 0, 9); Ball(Slot.Metal, 0, 0.13f, 0, 0.11f, 0.08f, 0.11f, 6, 4); }
            else if (Has(t, "backpack", "bag", "sack", "bedroll")) { bool roll = Has(t, "bedroll"); if (!roll) { Box(Slot.Wood, 0, 0.27f, 0, 0.45f, 0.54f, 0.3f, -12); Box(Slot.WoodDark, 0, 0.2f, 0.19f, 0.32f, 0.24f, 0.1f, -12); } Cyl(Slot.ClothAlt, roll ? -0.45f : -0.3f, roll ? 0.13f : 0.6f, 0, 0.12f, 0.12f, roll ? 0.9f : 0.6f, 8, 0, 0, -90); }
            else if (Has(t, "rope")) { for (int i = 0; i < 3; i++) Ring(Slot.Bone, 0, 0.3f + i * 0.02f, i * 0.05f, 0.24f, 0.05f, 10); }
            else if (Has(t, "book_stack", "map_scroll", "scroll", "letter")) { if (Has(t, "book")) for (int i = 0; i < 4; i++) Box(i % 2 == 0 ? Slot.Cloth : Slot.ClothAlt, 0, 0.05f + i * 0.09f, 0, 0.3f, 0.08f, 0.22f, 0, i * 23, 0); else { Box(Slot.Bone, 0, 0.02f, 0, 0.5f, 0.02f, 0.35f); Cyl(Slot.Bone, -0.27f, 0.04f, -0.18f, 0.04f, 0.04f, 0.36f, 7, 90); Cyl(Slot.Bone, 0.27f, 0.04f, -0.18f, 0.04f, 0.04f, 0.36f, 7, 90); } }
            else if (Has(t, "lectern", "podium")) { Box(Slot.WoodDark, 0, 0.05f, 0, 0.5f, 0.1f, 0.5f); Box(Slot.Wood, 0, 0.55f, 0, 0.16f, 1f, 0.16f); Box(Slot.Wood, 0, 1.1f, 0, 0.62f, 0.06f, 0.46f, 24); Box(Slot.Bone, 0, 1.15f, 0, 0.44f, 0.04f, 0.32f, 24); }
            else if (Has(t, "bowl")) { Cyl(Slot.Metal, 0, 0, 0, 0.12f, 0.24f, 0.16f, 9); Cyl(Slot.GlowGoal, 0, 0.13f, 0, 0.17f, 0.17f, 0.02f, 9); }
            else if (Has(t, "coin")) { for (int i = 0; i < 9; i++) { float a = i * 2.4f, d = 0.09f * Mathf.Sqrt(i); Cyl(Slot.Gold, Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d, 0.1f, 0.1f, 0.26f - i * 0.024f, 9); } }
            else if (Has(t, "arrow")) { for (int i = 0; i < 5; i++) { Cyl(Slot.Wood, i * 0.12f - 0.24f, 0, i % 2 * 0.14f, 0.015f, 0.015f, 0.7f, 5, 14 - i * 6, 0, i * 7 - 14); } }
            else if (Has(t, "leaves")) { for (int i = 0; i < 9; i++) Box(i % 2 == 0 ? Slot.Wood : Slot.Leaf, Mathf.Cos(i * 2.4f) * 0.09f * i, 0.012f, Mathf.Sin(i * 2.4f) * 0.09f * i, 0.16f, 0.012f, 0.1f, 0, i * 40, 0); p.Flat = true; p.NoShadow = true; }
            else if (Has(t, "cave_entrance")) { for (int i = 0; i < 9; i++) { float a = i * Mathf.PI / 8; Ball(i % 2 == 0 ? Slot.Rock : Slot.StoneDark, Mathf.Cos(a) * 1.7f, Mathf.Sin(a) * 2f, 0, 0.6f, 0.55f, 0.6f, 6, 4); } }
            else if (Has(t, "seal")) { Cyl(Slot.StoneDark, 0, 0, 0, 0.7f, 0.6f, 0.3f, 8); Cyl(Slot.Stone, 0, 0.3f, 0, 0.45f, 0.3f, 1.6f, 6); Ring(Slot.GlowMagic, 0, 1.35f, 0.02f, 0.62f, 0.09f, 12); }
            else if (Has(t, "pine", "conifer", "spruce", "fir_", "tree_fir")) Pine(Has(t, "snow"));
            else if (Has(t, "palm")) Palm();
            else if (Has(t, "tree_dead", "dead_tree", "tree_burn", "deadwood")) DeadTree();
            else if (Has(t, "birch")) Tree(Slot.White, Slot.Leaf, 0.75f);
            else if (Has(t, "tree", "oak", "willow", "maple")) Tree(Slot.Bark, Slot.Leaf, 1f);
            else if (Has(t, "fallen_log", "log")) { Cyl(Slot.Bark, -1f, 0.28f, 0, 0.28f, 0.24f, 2f, 8, 0, 0, -90); Cyl(Slot.Wood, -1.01f, 0.28f, 0, 0.2f, 0.2f, 0.02f, 8, 0, 0, -90); }
            else if (Has(t, "stump")) { Cyl(Slot.Bark, 0, 0, 0, 0.42f, 0.32f, 0.5f, 8); Cyl(Slot.Wood, 0, 0.5f, 0, 0.26f, 0.26f, 0.02f, 8); }
            else if (Has(t, "bush", "shrub", "hedge")) Bush(Slot.Leaf);
            else if (Has(t, "fern")) { for (int i = 0; i < 6; i++) Box(Slot.LeafDark, Mathf.Sin(i) * 0.22f, 0.24f, Mathf.Cos(i) * 0.22f, 0.12f, 0.03f, 0.62f, -42, i * 57.3f, 0); p.NoShadow = true; }
            else if (Has(t, "flower")) { Blades(Slot.Leaf, 5, 0.25f, 0.28f); for (int i = 0; i < 5; i++) Ball(i % 2 == 0 ? Slot.Flower : Slot.Gold, Mathf.Cos(i * 2.4f) * 0.22f, 0.36f + 0.03f * i, Mathf.Sin(i * 2.4f) * 0.22f, 0.07f, 0.05f, 0.07f, 5, 3); p.NoShadow = true; }
            else if (Has(t, "heather")) { Blades(Slot.Flower, 9, 0.35f, 0.3f); Blades(Slot.LeafDark, 5, 0.25f, 0.32f); p.NoShadow = true; }
            else if (Has(t, "reed", "cattail")) { Blades(Slot.LeafDark, 9, 1.3f, 0.3f); for (int i = 0; i < 3; i++) Cyl(Slot.Bark, Mathf.Cos(i * 2.1f) * 0.16f, 1.1f, Mathf.Sin(i * 2.1f) * 0.16f, 0.035f, 0.035f, 0.25f, 5); p.NoShadow = true; }
            else if (Has(t, "grass", "herb", "weed")) { Blades(Has(t, "beach") ? Slot.Sand : Slot.Leaf, 9, 0.5f, 0.28f); p.NoShadow = true; }
            else if (Has(t, "mushroom", "fungus")) { for (int i = 0; i < 3; i++) { float s = 1 - i * 0.28f, x = i * 0.24f - 0.15f, z = (i % 2) * 0.24f; Cyl(Slot.Bone, x, 0, z, 0.06f * s, 0.05f * s, 0.3f * s, 6); Cyl(Slot.Mushroom, x, 0.26f * s, z, 0.2f * s, 0.02f, 0.16f * s, 8); } }
            else if (Has(t, "cactus")) { Cyl(Slot.LeafDark, 0, 0, 0, 0.22f, 0.2f, 1.8f, 8); Box(Slot.LeafDark, 0.35f, 0.9f, 0, 0.5f, 0.2f, 0.2f); Box(Slot.LeafDark, 0.52f, 1.2f, 0, 0.18f, 0.6f, 0.18f); Box(Slot.LeafDark, -0.32f, 0.65f, 0, 0.45f, 0.18f, 0.18f); Box(Slot.LeafDark, -0.48f, 0.9f, 0, 0.16f, 0.5f, 0.16f); _radius = 0.35f; }
            else if (Has(t, "vine", "ivy", "root")) { for (int i = 0; i < 5; i++) Box(Slot.LeafDark, i * 0.16f - 0.32f, 1.2f - i % 3 * 0.15f, 0, 0.08f, 1.4f + i % 2 * 0.5f, 0.06f, 0, 0, (i - 2) * 4); }
            else if (Has(t, "pillar", "column", "colonnade")) Pillar(Has(t, "broken", "ruin", "fallen"));
            else if (Has(t, "rubble", "debris", "ruin")) Rubble();
            else if (Has(t, "boulder", "rock", "stone_large", "stalagmite")) { if (Has(t, "stalagmite")) { Cyl(Slot.Rock, 0, 0, 0, 0.4f, 0, 1.6f, 7); Cyl(Slot.Rock, 0.4f, 0, 0.1f, 0.24f, 0, 0.8f, 6); } else Rock(); }
            else if (Has(t, "statue", "gargoyle", "angel", "knight")) Statue();
            else if (Has(t, "banner", "flag", "tapestry")) Banner();
            else if (Has(t, "altar", "shrine")) Altar();
            else if (Has(t, "candelabra", "chandelier")) { Cyl(Slot.Metal, 0, 0, 0, 0.22f, 0.05f, 0.12f, 8); Cyl(Slot.Metal, 0, 0.1f, 0, 0.04f, 0.04f, 1.3f, 6); Box(Slot.Metal, 0, 1.3f, 0, 0.7f, 0.05f, 0.05f); for (int i = -1; i <= 1; i++) { Cyl(Slot.Bone, i * 0.32f, 1.32f, 0, 0.045f, 0.045f, 0.2f, 6); Ball(Slot.Fire, i * 0.32f, 1.6f, 0, 0.045f, 0.09f, 0.045f, 5, 4); } }
            else if (Has(t, "candle")) { for (int i = 0; i < 3; i++) { float x = i * 0.14f - 0.14f, h = 0.32f - i * 0.08f; Cyl(Slot.Bone, x, 0, i % 2 * 0.1f, 0.05f, 0.045f, h, 6); Ball(Slot.Fire, x, h + 0.07f, i % 2 * 0.1f, 0.035f, 0.07f, 0.035f, 5, 4); } }
            else if (Has(t, "brazier", "campfire", "bonfire", "fire")) Brazier();
            else if (Has(t, "lantern", "lamp")) { Cyl(Slot.Metal, 0, 0, 0, 0.1f, 0.05f, 2f, 6); Box(Slot.Metal, 0.2f, 2f, 0, 0.5f, 0.06f, 0.06f); Box(Slot.Fire, 0.4f, 1.72f, 0, 0.18f, 0.26f, 0.18f); Box(Slot.Metal, 0.4f, 1.88f, 0, 0.26f, 0.05f, 0.26f); Box(Slot.Metal, 0.4f, 1.57f, 0, 0.26f, 0.05f, 0.26f); _radius = 0.15f; }
            else if (Has(t, "torch", "sconce")) Torch();
            else if (Has(t, "chest", "treasure")) Chest(false);
            else if (Has(t, "barrel", "keg")) { Cyl(Slot.Wood, 0, 0, 0, 0.3f, 0.38f, 0.45f, 10); Cyl(Slot.Wood, 0, 0.45f, 0, 0.38f, 0.3f, 0.45f, 10); Cyl(Slot.Metal, 0, 0.16f, 0, 0.36f, 0.38f, 0.07f, 10); Cyl(Slot.Metal, 0, 0.68f, 0, 0.38f, 0.36f, 0.07f, 10); }
            else if (Has(t, "crate", "box", "cargo")) Crate();
            else if (Has(t, "vase", "urn", "pot")) { Cyl(Slot.Cloth, 0, 0, 0, 0.14f, 0.28f, 0.3f, 9); Cyl(Slot.Cloth, 0, 0.3f, 0, 0.28f, 0.11f, 0.28f, 9); Cyl(Slot.Accent, 0, 0.58f, 0, 0.11f, 0.16f, 0.09f, 9); }
            else if (Has(t, "bookshel", "shelf", "library")) { Box(Slot.WoodDark, 0, 1.1f, 0, 1.6f, 2.2f, 0.45f); for (int r = 0; r < 4; r++) for (int i = 0; i < 9; i++) Box((Slot)((i * 7 + r * 3) % 3 == 0 ? (int)Slot.Cloth : (i + r) % 2 == 0 ? (int)Slot.ClothAlt : (int)Slot.Gold), -0.64f + i * 0.16f, 0.34f + r * 0.5f, 0.2f, 0.11f, 0.34f, 0.12f); }
            else if (Has(t, "table", "desk", "workbench")) { Box(Slot.Wood, 0, 0.8f, 0, 1.6f, 0.1f, 0.9f); for (int i = 0; i < 4; i++) Box(Slot.WoodDark, i % 2 == 0 ? -0.7f : 0.7f, 0.38f, i < 2 ? -0.36f : 0.36f, 0.1f, 0.76f, 0.1f); }
            else if (Has(t, "bench", "pew", "chair", "throne")) { bool th = Has(t, "throne"); float w = th ? 1f : Has(t, "chair") ? 0.5f : 1.8f; Box(Slot.Wood, 0, 0.45f, 0, w, 0.1f, 0.5f); Box(th ? Slot.Gold : Slot.WoodDark, 0, th ? 1.1f : 0.8f, -0.22f, w, th ? 1.7f : 0.7f, 0.08f); Box(Slot.WoodDark, -w * 0.45f, 0.22f, 0, 0.1f, 0.44f, 0.46f); Box(Slot.WoodDark, w * 0.45f, 0.22f, 0, 0.1f, 0.44f, 0.46f); if (th) Box(Slot.Cloth, 0, 0.53f, 0.02f, 0.8f, 0.08f, 0.42f); }
            else if (Has(t, "coffin", "sarcoph", "tomb")) { Box(Slot.StoneDark, 0, 0.35f, 0, 1f, 0.7f, 2.1f); Box(Slot.Stone, 0, 0.78f, 0, 1.12f, 0.16f, 2.22f); Box(Slot.Stone, 0, 0.9f, 0, 0.16f, 0.1f, 1.5f); Box(Slot.Stone, 0, 0.9f, 0.4f, 0.6f, 0.1f, 0.16f); }
            else if (Has(t, "grave", "headstone", "cross")) { Box(Slot.StoneDark, 0, 0.08f, 0, 0.8f, 0.16f, 0.4f); Box(Slot.Stone, 0, 0.55f, 0, 0.6f, 0.9f, 0.18f); Cyl(Slot.Stone, 0, 1f, -0.09f, 0.3f, 0.3f, 0.18f, 10, 90); }
            else if (Has(t, "bone", "skull", "skeleton")) { Ball(Slot.Bone, 0, 0.2f, 0, 0.18f, 0.17f, 0.2f); Box(Slot.Black, -0.07f, 0.22f, 0.17f, 0.07f, 0.07f, 0.06f); Box(Slot.Black, 0.07f, 0.22f, 0.17f, 0.07f, 0.07f, 0.06f); for (int i = 0; i < 4; i++) Box(Slot.Bone, Mathf.Cos(i * 1.7f) * 0.35f, 0.05f, Mathf.Sin(i * 1.7f) * 0.35f, 0.5f, 0.07f, 0.07f, 0, i * 53, 0); }
            else if (Has(t, "fence", "rail", "barricade")) { for (int i = 0; i < 4; i++) Box(Slot.WoodDark, -0.9f + i * 0.6f, 0.5f, 0, 0.12f, 1f, 0.12f); Box(Slot.Wood, 0, 0.75f, 0, 2f, 0.12f, 0.06f); Box(Slot.Wood, 0, 0.4f, 0, 2f, 0.12f, 0.06f); }
            else if (Has(t, "carpet", "rug")) { Box(Slot.Cloth, 0, 0.015f, 0, 2f, 0.03f, 3f); Box(Slot.Gold, 0, 0.02f, 1.4f, 2f, 0.032f, 0.08f); Box(Slot.Gold, 0, 0.02f, -1.4f, 2f, 0.032f, 0.08f); p.Flat = true; p.NoShadow = true; }
            else if (Has(t, "arch", "gate")) { Box(Slot.Stone, -1.5f, 1.5f, 0, 0.6f, 3f, 0.6f); Box(Slot.Stone, 1.5f, 1.5f, 0, 0.6f, 3f, 0.6f); Ring(Slot.Stone, 0, 3f, 0, 1.5f, 0.6f, 9, 0, 180); }
            else if (Has(t, "cart", "wagon")) { Box(Slot.Wood, 0, 0.7f, 0, 1.2f, 0.5f, 2f); for (int s = -1; s <= 1; s += 2) Cyl(Slot.WoodDark, s * 0.7f, 0.45f, 0, 0.45f, 0.45f, 0.1f, 10, 0, 0, 90); Box(Slot.WoodDark, 0, 0.5f, 1.5f, 0.1f, 0.1f, 1.2f); }
            else if (Has(t, "bridge", "plank")) { for (int i = 0; i < 8; i++) Box(i % 2 == 0 ? Slot.Wood : Slot.WoodDark, 0, 0.05f, -1.75f + i * 0.5f, 2f, 0.1f, 0.46f); }
            else if (Has(t, "well", "fountain")) { Cyl(Slot.Stone, 0, 0, 0, 1f, 1f, 0.7f, 10); Cyl(Slot.Water, 0, 0.7f, 0, 0.8f, 0.8f, 0.03f, 10); Cyl(Slot.StoneDark, 0, 0.7f, 0, 0.16f, 0.1f, 0.8f, 8); }
            else if (Has(t, "pressure", "plate", "button")) { Box(Slot.StoneDark, 0, 0.04f, 0, 1.2f, 0.08f, 1.2f); Box(Slot.Accent, 0, 0.1f, 0, 0.9f, 0.08f, 0.9f); p.Flat = true; }
            else if (Has(t, "lever", "switch", "crank")) Lever();
            else if (Has(t, "pedestal", "rune", "terminal", "console")) { Cyl(Slot.Stone, 0, 0, 0, 0.45f, 0.35f, 0.25f, 8); Cyl(Slot.Stone, 0, 0.25f, 0, 0.26f, 0.26f, 0.7f, 8); Cyl(Slot.Stone, 0, 0.95f, 0, 0.28f, 0.42f, 0.15f, 8); Ball(Slot.GlowMagic, 0, 1.32f, 0, 0.16f, 0.2f, 0.16f, 4, 2); }
            else if (Has(t, "crystal", "gem", "ore", "mineral", "mana")) Crystal(Has(t, "red", "fire") ? Slot.GlowDanger : Has(t, "ore", "mineral") ? Slot.GlowCool : Slot.GlowMagic, 1f);
            else if (Has(t, "tent", "camp")) { _b.PaletteUV = StylePalette.UV(Slot.Cloth); Box(Slot.Cloth, -0.55f, 0.7f, 0, 0.06f, 1.8f, 2.2f, 0, 0, -38); Box(Slot.Cloth, 0.55f, 0.7f, 0, 0.06f, 1.8f, 2.2f, 0, 0, 38); Box(Slot.WoodDark, 0, 1.4f, 0, 0.08f, 0.08f, 2.4f); }
            else if (Has(t, "sign", "post")) { Box(Slot.WoodDark, 0, 0.7f, 0, 0.12f, 1.4f, 0.12f); Box(Slot.Wood, 0.1f, 1.15f, 0.08f, 0.9f, 0.35f, 0.06f); }
            else if (Has(t, "chain", "hook")) { for (int i = 0; i < 8; i++) Box(Slot.Metal, 0, 0.2f + i * 0.24f, 0, i % 2 == 0 ? 0.12f : 0.04f, 0.24f, i % 2 == 0 ? 0.04f : 0.12f); }
            else if (Has(t, "pipe", "machine", "generator", "server", "tank")) { Box(Slot.Metal, 0, 0.7f, 0, 1f, 1.4f, 0.8f); Box(Slot.GlowCool, 0, 1.05f, 0.41f, 0.7f, 0.12f, 0.03f); Box(Slot.StoneDark, 0, 0.5f, 0.41f, 0.7f, 0.5f, 0.03f); Cyl(Slot.Metal, 0.35f, 1.4f, 0, 0.1f, 0.1f, 0.5f, 8); }
            else return Landmark(t);
            return true;
        }

        private bool Landmark(string t)
        {
            if (Has(t, "arch")) return false;
            if (Has(t, "tower", "spire", "watch", "lighthouse", "beacon")) { Cyl(Slot.Stone, 0, 0, 0, 2.2f, 1.7f, 9f, 10); Cyl(Slot.StoneDark, 0, 9f, 0, 2.1f, 2.3f, 0.6f, 10); for (int i = 0; i < 8; i++) Box(Slot.Stone, Mathf.Cos(i * Mathf.PI / 4) * 2f, 10f, Mathf.Sin(i * Mathf.PI / 4) * 2f, 0.6f, 0.9f, 0.6f, 0, -i * 45, 0); Box(Slot.WoodDark, 0, 1.1f, 2.05f, 1.1f, 2.2f, 0.3f); Ball(Slot.Fire, 0, 10.5f, 0, 0.7f, 0.9f, 0.7f); }
            else if (Has(t, "obelisk", "monolith", "stele")) Obelisk();
            else if (Has(t, "stone_circle", "henge", "standing_stone", "circle")) { for (int i = 0; i < 7; i++) { float a = i * Mathf.PI * 2 / 7; Box(i % 2 == 0 ? Slot.Stone : Slot.StoneDark, Mathf.Cos(a) * 3f, 1.5f, Mathf.Sin(a) * 3f, 0.9f, 3f + (i % 3) * 0.4f, 0.55f, 0, -a * Mathf.Rad2Deg + 90, (i % 3 - 1) * 4); } Cyl(Slot.StoneDark, 0, 0, 0, 1f, 0.9f, 0.5f, 8); Ball(Slot.GlowMagic, 0, 1.1f, 0, 0.3f, 0.45f, 0.3f, 5, 3); }
            else if (Has(t, "giant_tree", "great_tree", "ancient_tree", "world_tree", "elder")) { Cyl(Slot.Bark, 0, 0, 0, 1.6f, 0.8f, 7f, 9); for (int i = 0; i < 5; i++) Box(Slot.Bark, Mathf.Cos(i * 1.256f) * 1.5f, 0.3f, Mathf.Sin(i * 1.256f) * 1.5f, 1.6f, 0.6f, 0.5f, 0, -i * 72, -15); Ball(Slot.LeafDark, 0, 8.5f, 0, 4f, 2.4f, 4f, 9, 5); Ball(Slot.Leaf, 2f, 10f, 1f, 2.6f, 1.8f, 2.6f, 8, 5); Ball(Slot.Leaf, -1.8f, 10f, -1f, 2.6f, 1.9f, 2.6f, 8, 5); _radius = 1.6f; }
            else if (Has(t, "temple", "ruin", "shrine", "chapel")) { Box(Slot.StoneDark, 0, 0.3f, 0, 9f, 0.6f, 7f); Box(Slot.Stone, 0, 0.75f, 0, 8f, 0.3f, 6f); for (int i = 0; i < 4; i++) for (int s = -1; s <= 1; s += 2) { float h = (i * 3 + s) % 4 == 0 ? 1.8f : 4f; Cyl(Slot.Stone, -3.3f + i * 2.2f, 0.9f, s * 2.4f, 0.42f, 0.36f, h, 8); } Box(Slot.Stone, 0.2f, 5.2f, 2.4f, 7.2f, 0.6f, 1f); Box(Slot.StoneDark, 0, 1.4f, 0, 1.6f, 1f, 1f); Ball(Slot.GlowCool, 0, 2.3f, 0, 0.28f, 0.42f, 0.28f, 5, 3); }
            else if (Has(t, "peak", "summit", "cairn", "lookout", "vista", "overlook")) { Cyl(Slot.Stone, 0, 0, 0, 1.4f, 1.1f, 0.7f, 8); Cyl(Slot.Rock, 0, 0.7f, 0, 1f, 0.7f, 0.7f, 7); Cyl(Slot.Stone, 0, 1.4f, 0, 0.65f, 0.4f, 0.6f, 7); Cyl(Slot.WoodDark, 0, 2f, 0, 0.07f, 0.06f, 3f, 6); Box(Slot.Cloth, 0.55f, 4.5f, 0, 1.1f, 0.7f, 0.05f); }
            else if (Has(t, "waterfall", "lake", "falls")) { Rock(); Rock2(1.6f, 0.4f); }
            else if (Has(t, "colossus", "giant_statue")) Statue();
            else return false;
            return true;
        }

        private void Obelisk() { Box(Slot.StoneDark, 0, 0.25f, 0, 2f, 0.5f, 2f); Cyl(Slot.Stone, 0, 0.5f, 0, 0.95f, 0.6f, 5f, 4); Cyl(Slot.Accent, 0, 5.5f, 0, 0.6f, 0, 0.9f, 4); Box(Slot.GlowCool, 0, 2.6f, 0.59f, 0.2f, 1.6f, 0.05f, -4); }

        private void Humanoid(Slot body, Slot limb, Slot head, float w)
        {
            Box(limb, -0.12f * w, 0.42f, 0, 0.17f * w, 0.84f, 0.2f); Box(limb, 0.12f * w, 0.42f, 0, 0.17f * w, 0.84f, 0.2f);
            Box(body, 0, 1.13f, 0, 0.5f * w, 0.62f, 0.3f * w);
            Box(limb, -0.34f * w, 1.12f, 0.02f, 0.14f * w, 0.6f, 0.17f); Box(limb, 0.34f * w, 1.12f, 0.02f, 0.14f * w, 0.6f, 0.17f);
            Box(head, 0, 1.62f, 0.02f, 0.28f, 0.3f, 0.28f);
        }
        private void Eyes(Slot c, float y, float z, float dx, float s) { Box(c, -dx, y, z, s, s * 0.7f, 0.04f); Box(c, dx, y, z, s, s * 0.7f, 0.04f); }

        private void Enemy(string t)
        {
            bool bone = Has(t, "skelet", "bone", "undead");
            Slot body = bone ? Slot.Bone : Slot.EnemyA, limb = bone ? Slot.Bone : Slot.EnemyB, head = bone ? Slot.Bone : Slot.EnemyA;
            _radius = 0.42f;
            if (Has(t, "fly", "bat", "drone", "wisp", "ghost", "harpy", "wraith"))
            {
                Ball(Slot.EnemyA, 0, 1.4f, 0, 0.32f, 0.28f, 0.38f); Eyes(Slot.GlowDanger, 1.46f, 0.36f, 0.12f, 0.1f);
                Box(Slot.EnemyB, -0.6f, 1.52f, 0, 0.8f, 0.05f, 0.42f, 0, 0, -18); Box(Slot.EnemyB, 0.6f, 1.52f, 0, 0.8f, 0.05f, 0.42f, 0, 0, 18); Cyl(Slot.EnemyB, 0, 0.75f, 0, 0.02f, 0.2f, 0.45f, 6);
            }
            else if (Has(t, "swarm", "spider", "rat", "crawler", "insect", "bug", "beetle"))
            {
                Ball(Slot.EnemyB, 0, 0.38f, -0.15f, 0.34f, 0.27f, 0.42f); Ball(Slot.EnemyA, 0, 0.36f, 0.34f, 0.2f, 0.17f, 0.2f); Eyes(Slot.GlowDanger, 0.42f, 0.52f, 0.08f, 0.07f);
                for (int i = 0; i < 3; i++) for (int s = -1; s <= 1; s += 2) Box(Slot.EnemyB, s * 0.45f, 0.26f, -0.3f + i * 0.28f, 0.5f, 0.06f, 0.06f, 0, 0, s * -35);
            }
            else if (Has(t, "slime", "ooze", "blob")) { Ball(Slot.EnemyA, 0, 0.35f, 0, 0.55f, 0.42f, 0.55f, 9, 5); Eyes(Slot.White, 0.5f, 0.45f, 0.15f, 0.13f); }
            else if (Has(t, "tank", "shield", "brute", "heavy", "golem", "ogre", "guardian"))
            {
                Humanoid(body, limb, head, 1.55f); Eyes(Slot.GlowDanger, 1.65f, 0.17f, 0.07f, 0.06f);
                Box(Slot.Metal, 0.3f, 1.0f, 0.42f, 0.8f, 1.2f, 0.08f); Box(Slot.Gold, 0.3f, 1.0f, 0.47f, 0.2f, 0.2f, 0.05f); Box(Slot.Metal, 0, 1.46f, 0, 1.0f, 0.18f, 0.5f);
            }
            else if (Has(t, "charg", "boar", "wolf", "hound", "beast", "bull", "dog"))
            {
                Box(body, 0, 0.72f, -0.05f, 0.5f, 0.5f, 1.1f); Box(limb, 0, 0.88f, 0.62f, 0.38f, 0.38f, 0.4f); for (int i = 0; i < 4; i++) Box(limb, i % 2 == 0 ? -0.18f : 0.18f, 0.25f, i < 2 ? -0.45f : 0.35f, 0.14f, 0.5f, 0.14f);
                Cyl(Slot.Bone, -0.15f, 0.98f, 0.75f, 0.06f, 0, 0.42f, 5, 50); Cyl(Slot.Bone, 0.15f, 0.98f, 0.75f, 0.06f, 0, 0.42f, 5, 50); Eyes(Slot.GlowDanger, 0.95f, 0.83f, 0.11f, 0.07f);
            }
            else
            {
                Humanoid(body, limb, head, 1f); Eyes(bone ? Slot.GlowDanger : Slot.Gold, 1.65f, 0.17f, 0.07f, 0.06f);
                if (Has(t, "rang", "arch", "bow", "gun", "sniper", "cross"))
                {
                    Ring(Slot.Wood, 0.42f, 1.15f, 0.3f, 0.42f, 0.05f, 8, -80, 160); Box(Slot.Bone, 0.49f, 1.15f, 0.3f, 0.015f, 0.82f, 0.015f); Box(Slot.WoodDark, -0.05f, 1.2f, -0.24f, 0.16f, 0.6f, 0.12f, 0, 0, 20);
                }
                else if (Has(t, "mage", "cast", "priest", "shaman", "cult", "witch", "necro"))
                {
                    Cyl(Slot.EnemyB, 0, 0, 0, 0.42f, 0.22f, 1.35f, 8); Cyl(Slot.EnemyB, 0, 1.7f, 0, 0.26f, 0, 0.5f, 7); Box(Slot.WoodDark, 0.45f, 1f, 0.15f, 0.06f, 2f, 0.06f); Ball(Slot.GlowDanger, 0.45f, 2.05f, 0.15f, 0.12f, 0.14f, 0.12f, 6, 4);
                }
                else
                {
                    Box(Slot.Metal, 0.38f, 1.12f, 0.5f, 0.05f, 0.1f, 0.85f, -25); Box(Slot.Gold, 0.38f, 0.94f, 0.12f, 0.06f, 0.2f, 0.06f, -25);
                    if (!bone) { Cyl(Slot.Bone, -0.12f, 1.76f, 0, 0.05f, 0, 0.2f, 5, 0, 0, 15); Cyl(Slot.Bone, 0.12f, 1.76f, 0, 0.05f, 0, 0.2f, 5, 0, 0, -15); }
                }
                if (Has(t, "elite", "champion", "captain")) { Box(Slot.Gold, 0, 1.46f, 0, 0.72f, 0.12f, 0.36f); Box(Slot.Cloth, 0, 1.05f, -0.2f, 0.5f, 0.9f, 0.05f, 8); }
            }
        }

        private void Boss(string t)
        {
            var keep = _b.M; _b.M = keep * Matrix4x4.Scale(Vector3.one * 2.1f);
            Humanoid(Slot.Boss, Slot.StoneDark, Slot.Boss, 1.6f);
            Eyes(Slot.GlowDanger, 1.66f, 0.17f, 0.075f, 0.075f);
            Cyl(Slot.Bone, -0.16f, 1.72f, 0, 0.075f, 0, 0.5f, 6, 0, 0, 32); Cyl(Slot.Bone, 0.16f, 1.72f, 0, 0.075f, 0, 0.5f, 6, 0, 0, -32);
            for (int s = -1; s <= 1; s += 2) { Box(Slot.Metal, s * 0.52f, 1.48f, 0, 0.4f, 0.2f, 0.5f, 0, 0, s * -12); Cyl(Slot.Metal, s * 0.6f, 1.55f, 0, 0.06f, 0, 0.3f, 5); }
            Box(Slot.GlowDanger, 0, 1.18f, 0.25f, 0.16f, 0.16f, 0.04f, 0, 0, 45); Box(Slot.Cloth, 0, 0.95f, -0.3f, 0.8f, 1.3f, 0.06f, 10);
            Box(Slot.WoodDark, 0.72f, 1.0f, 0.25f, 0.08f, 2.0f, 0.08f, 12); Box(Slot.Metal, 0.72f, 1.85f, 0.5f, 0.1f, 0.5f, 0.75f, 12); Box(Slot.GlowDanger, 0.72f, 1.85f, 0.88f, 0.11f, 0.42f, 0.05f, 12);
            _b.M = keep;
            _radius = 1.3f;
        }

        private void Npc(string t)
        {
            Humanoid(Slot.Npc, Slot.WoodDark, Slot.Flesh, 1f); Cyl(Slot.Npc, 0, 0.35f, 0, 0.36f, 0.26f, 0.6f, 8); Cyl(Slot.Wood, 0, 1.76f, 0, 0.32f, 0.3f, 0.04f, 10); Cyl(Slot.Wood, 0, 1.78f, 0, 0.17f, 0.13f, 0.16f, 8);
            Eyes(Slot.Black, 1.63f, 0.17f, 0.07f, 0.05f); _radius = 0.42f;
        }
        private void Spawn() { Cyl(Slot.StoneDark, 0, 0, 0, 0.95f, 0.9f, 0.05f, 20); Cyl(Slot.GlowCool, 0, 0.05f, 0, 0.75f, 0.75f, 0.02f, 20); Cyl(Slot.StoneDark, 0, 0.07f, 0, 0.6f, 0.6f, 0.01f, 20); Box(Slot.GlowCool, 0, 0.09f, 0.1f, 0.12f, 0.02f, 0.6f); Box(Slot.GlowCool, 0.12f, 0.09f, 0.3f, 0.12f, 0.02f, 0.34f, 0, -45); Box(Slot.GlowCool, -0.12f, 0.09f, 0.3f, 0.12f, 0.02f, 0.34f, 0, 45); }
        private void Goal() { Cyl(Slot.Stone, 0, 0, 0, 1.2f, 1.05f, 0.12f, 12); for (int s = -1; s <= 1; s += 2) { Box(Slot.Stone, s * 0.95f, 1.2f, 0, 0.3f, 2.4f, 0.35f); } Ring(Slot.Gold, 0, 2.3f, 0, 0.95f, 0.24f, 9, 0, 180); Ball(Slot.GlowGoal, 0, 1.5f, 0, 0.28f, 0.42f, 0.28f, 5, 3); }
        private void Chest(bool fancy)
        {
            Slot w = fancy ? Slot.Cloth : Slot.Wood;
            Box(w, 0, 0.25f, 0, 1f, 0.5f, 0.62f);
            Cyl(w, -0.5f, 0.5f, 0, 0.31f, 0.31f, 1f, 12, 0, 0, -90);
            for (int s = -1; s <= 1; s += 2) { Box(Slot.Gold, s * 0.42f, 0.27f, 0, 0.09f, 0.54f, 0.66f); Cyl(Slot.Gold, s * 0.42f - 0.045f, 0.5f, 0, 0.335f, 0.335f, 0.09f, 12, 0, 0, -90); }
            Box(Slot.Gold, 0, 0.5f, 0.32f, 1.02f, 0.07f, 0.06f); Box(Slot.Gold, 0, 0.45f, 0.35f, 0.18f, 0.22f, 0.06f); Box(Slot.Black, 0, 0.42f, 0.385f, 0.05f, 0.09f, 0.02f);
        }
        private void Shop()
        {
            Box(Slot.Wood, 0, 0.5f, 0.4f, 2.4f, 1f, 0.6f); Box(Slot.WoodDark, 0, 1.03f, 0.4f, 2.6f, 0.08f, 0.8f);
            for (int s = -1; s <= 1; s += 2) { Box(Slot.WoodDark, s * 1.2f, 1.25f, 0.75f, 0.1f, 2.5f, 0.1f); Box(Slot.WoodDark, s * 1.2f, 1.4f, -0.7f, 0.1f, 2.8f, 0.1f); }
            for (int i = 0; i < 6; i++) Box(i % 2 == 0 ? Slot.Cloth : Slot.White, -1.17f + i * 0.468f, 2.65f, 0.05f, 0.468f, 0.06f, 1.9f, 11);
            Ball(Slot.GlowDanger, -0.8f, 1.2f, 0.45f, 0.1f, 0.13f, 0.1f, 6, 4); Ball(Slot.GlowCool, -0.5f, 1.2f, 0.45f, 0.1f, 0.13f, 0.1f, 6, 4); Box(Slot.Gold, 0.1f, 1.12f, 0.45f, 0.25f, 0.1f, 0.2f); Box(Slot.Metal, 0.75f, 1.12f, 0.45f, 0.6f, 0.05f, 0.1f, 0, 25);
            var keep = _b.M; _b.M = keep * Matrix4x4.Translate(new Vector3(0, 0, -0.35f)); Humanoid(Slot.ClothAlt, Slot.WoodDark, Slot.Flesh, 1f); _b.M = keep;
        }
        private void Checkpoint() { Cyl(Slot.Stone, 0, 0, 0, 0.6f, 0.5f, 0.2f, 10); Cyl(Slot.WoodDark, 0, 0.2f, 0, 0.06f, 0.05f, 2.4f, 6); Box(Slot.Npc, 0.5f, 2.2f, 0, 0.9f, 0.6f, 0.05f); Box(Slot.GlowCool, 0.5f, 2.2f, 0, 0.3f, 0.2f, 0.07f); Ball(Slot.Gold, 0, 2.65f, 0, 0.1f, 0.1f, 0.1f); }
        private void SavePoint() { Cyl(Slot.Stone, 0, 0, 0, 0.9f, 0.75f, 0.2f, 12); Cyl(Slot.StoneDark, 0, 0.2f, 0, 0.5f, 0.35f, 0.3f, 8); Cyl(Slot.GlowCool, 0, 0.75f, 0, 0, 0.32f, 0.55f, 6); Cyl(Slot.GlowCool, 0, 1.3f, 0, 0.32f, 0, 0.85f, 6); }
        private void Quest() { Cyl(Slot.StoneDark, 0, 0, 0, 0.4f, 0.35f, 0.1f, 10); Box(Slot.GlowGoal, 0, 1.45f, 0, 0.24f, 0.9f, 0.24f); Box(Slot.GlowGoal, 0, 0.72f, 0, 0.24f, 0.24f, 0.24f); }
        private void Portal() { Cyl(Slot.StoneDark, 0, 0, 0, 1.3f, 1.2f, 0.18f, 12); Ring(Slot.Stone, 0, 1.6f, 0, 1.3f, 0.32f, 14); Cyl(Slot.GlowMagic, 0, 1.6f, -0.03f, 1.12f, 1.12f, 0.06f, 16, 90); }
        private void Key() { Cyl(Slot.StoneDark, 0, 0, 0, 0.4f, 0.32f, 0.5f, 8); Ring(Slot.GlowGoal, 0, 1.45f, 0, 0.2f, 0.09f, 10); Box(Slot.GlowGoal, 0, 0.97f, 0, 0.1f, 0.62f, 0.09f); Box(Slot.GlowGoal, 0.13f, 0.74f, 0, 0.2f, 0.08f, 0.08f); Box(Slot.GlowGoal, 0.11f, 0.9f, 0, 0.16f, 0.08f, 0.08f); }
        private void Trap(string t)
        {
            if (Has(t, "fire", "flame", "arrow", "dart", "turret")) { Box(Slot.StoneDark, 0, 0.4f, 0, 0.7f, 0.8f, 0.7f); Box(Slot.GlowDanger, 0, 0.55f, 0.36f, 0.3f, 0.2f, 0.03f); Cyl(Slot.Metal, 0, 0.55f, 0.35f, 0.1f, 0.07f, 0.3f, 8, 90); return; }
            Box(Slot.StoneDark, 0, 0.03f, 0, 1.5f, 0.06f, 1.5f); Box(Slot.GlowDanger, 0, 0.035f, 0.72f, 1.5f, 0.07f, 0.05f); Box(Slot.GlowDanger, 0, 0.035f, -0.72f, 1.5f, 0.07f, 0.05f);
            for (int i = 0; i < 9; i++) Cyl(Slot.Metal, (i % 3 - 1) * 0.45f, 0.05f, (i / 3 - 1) * 0.45f, 0.1f, 0, 0.6f, 5);
        }
        private void Lever() { Box(Slot.StoneDark, 0, 0.2f, 0, 0.7f, 0.4f, 0.5f); Box(Slot.Metal, 0, 0.42f, 0, 0.14f, 0.06f, 0.44f); Box(Slot.Wood, 0, 0.8f, 0.16f, 0.08f, 0.9f, 0.08f, 22); Ball(Slot.GlowDanger, 0, 1.24f, 0.34f, 0.12f, 0.12f, 0.12f, 6, 4); }
        private void Torch() { Box(Slot.Metal, 0, 1.55f, -0.06f, 0.16f, 0.4f, 0.06f); Cyl(Slot.WoodDark, 0, 1.4f, 0, 0.05f, 0.08f, 0.6f, 6, 12); Cyl(Slot.Metal, 0, 1.94f, 0.11f, 0.08f, 0.13f, 0.12f, 7, 12); Ball(Slot.Fire, 0, 2.2f, 0.15f, 0.11f, 0.2f, 0.11f, 6, 4); Box(Slot.Metal, 0, 0.68f, 0, 0.07f, 1.36f, 0.07f); Cyl(Slot.Metal, 0, 0, 0, 0.22f, 0.1f, 0.08f, 8); _radius = 0.22f; }
        private void Brazier() { for (int i = 0; i < 3; i++) Box(Slot.Metal, Mathf.Cos(i * 2.094f) * 0.3f, 0.35f, Mathf.Sin(i * 2.094f) * 0.3f, 0.07f, 0.75f, 0.07f, 0, -i * 120, 12); Cyl(Slot.Metal, 0, 0.6f, 0, 0.28f, 0.5f, 0.3f, 10); Cyl(Slot.Black, 0, 0.88f, 0, 0.44f, 0.4f, 0.04f, 10); Cyl(Slot.Fire, 0, 0.88f, 0, 0.3f, 0, 0.65f, 6); Cyl(Slot.Fire, 0.14f, 0.88f, 0.1f, 0.15f, 0, 0.42f, 5); Cyl(Slot.Fire, -0.14f, 0.88f, -0.06f, 0.15f, 0, 0.36f, 5); }
        private void Pillar(bool broken)
        {
            Box(Slot.StoneDark, 0, 0.15f, 0, 1.1f, 0.3f, 1.1f); Cyl(Slot.Stone, 0, 0.3f, 0, 0.46f, 0.4f, broken ? 0.9f : 2.7f, 10);
            if (broken) { Cyl(Slot.Stone, 0, 1.2f, 0, 0.4f, 0.12f, 0.35f, 5); Cyl(Slot.Stone, 0.5f, 0.38f, -0.95f, 0.38f, 0.38f, 1.1f, 10, 0, 30, -90); Box(Slot.StoneDark, -0.75f, 0.14f, 0.5f, 0.36f, 0.28f, 0.3f, 10, 30, 5); _radius = 0.9f; }
            else Box(Slot.StoneDark, 0, 3.1f, 0, 1.1f, 0.25f, 1.1f);
        }
        private void Rubble() { for (int i = 0; i < 8; i++) { float a = i * 2.4f, r = 0.1f + 0.075f * i, s = 0.42f - i * 0.035f; Box(i % 3 == 0 ? Slot.StoneDark : Slot.Stone, Mathf.Cos(a) * r, s * 0.42f, Mathf.Sin(a) * r, s, s * 0.8f, s * 1.15f, i * 17, i * 47, i * 11); } }
        private void Rock() { Ball(Slot.Rock, 0, 0.45f, 0, 0.95f, 0.78f, 0.82f, 7, 4); Rock2(0.55f, 0.35f); }
        private void Rock2(float x, float z) { Ball(Slot.StoneDark, x, 0.22f, z, 0.45f, 0.4f, 0.48f, 6, 4); }
        private void Statue() { Box(Slot.StoneDark, 0, 0.4f, 0, 1.2f, 0.8f, 1.2f); Box(Slot.Stone, 0, 0.87f, 0, 1f, 0.14f, 1f); var keep = _b.M; _b.M = keep * Matrix4x4.TRS(new Vector3(0, 0.94f, 0), Quaternion.identity, Vector3.one * 1.25f); Humanoid(Slot.Stone, Slot.Stone, Slot.Stone, 1.15f); Box(Slot.Stone, 0, 0.85f, 0.3f, 0.1f, 1.6f, 0.05f); Box(Slot.Stone, 0, 1.35f, 0.3f, 0.4f, 0.08f, 0.08f); _b.M = keep; }
        private void Banner() { Box(Slot.WoodDark, 0, 1.6f, 0, 0.08f, 3.2f, 0.08f); Box(Slot.WoodDark, 0, 3.0f, 0.06f, 1.1f, 0.07f, 0.07f); Box(Slot.Cloth, 0, 2.05f, 0.08f, 0.95f, 1.8f, 0.03f); Box(Slot.Gold, 0, 2.2f, 0.1f, 0.34f, 0.34f, 0.02f, 0, 0, 45); Box(Slot.Gold, 0, 1.2f, 0.1f, 0.95f, 0.08f, 0.02f); _radius = 0.3f; }
        private void Altar() { Box(Slot.StoneDark, 0, 0.1f, 0, 2.6f, 0.2f, 1.7f); Box(Slot.Stone, 0, 0.6f, 0, 1.8f, 0.8f, 0.9f); Box(Slot.StoneDark, 0, 1.06f, 0, 2.1f, 0.14f, 1.1f); Box(Slot.Cloth, 0, 1.14f, 0, 0.7f, 0.02f, 1.14f); Box(Slot.Cloth, 0, 0.85f, 0.56f, 0.7f, 0.58f, 0.02f); for (int s = -1; s <= 1; s += 2) { Cyl(Slot.Bone, s * 0.8f, 1.13f, 0, 0.06f, 0.05f, 0.3f, 6); Ball(Slot.Fire, s * 0.8f, 1.52f, 0, 0.05f, 0.1f, 0.05f, 5, 4); } }
        private void Crystal(Slot c, float s) { Cyl(Slot.Rock, 0, 0, 0, 0.5f, 0.3f, 0.18f, 7); for (int i = 0; i < 5; i++) { float a = i * 1.256f, l = i == 0 ? 0 : 1; Cyl(c, Mathf.Cos(a) * 0.2f * l, 0.1f, Mathf.Sin(a) * 0.2f * l, 0.12f, 0.1f, 0.5f + (i == 0 ? 0.35f : 0.06f * i), 6, Mathf.Sin(a) * 25 * l, 0, -Mathf.Cos(a) * 25 * l); } Cyl(c, 0, 0.95f, 0, 0.1f, 0, 0.2f, 6); }
        private void Crate() { Box(Slot.Wood, 0, 0.5f, 0, 0.94f, 0.94f, 0.94f); for (int s = -1; s <= 1; s += 2) for (int r = -1; r <= 1; r += 2) { Box(Slot.WoodDark, s * 0.45f, 0.5f, r * 0.45f, 0.12f, 1f, 0.12f); Box(Slot.WoodDark, 0, 0.5f + s * 0.45f, r * 0.45f, 1f, 0.12f, 0.12f); Box(Slot.WoodDark, r * 0.45f, 0.5f + s * 0.45f, 0, 0.12f, 0.12f, 1f); } _radius = 0.6f; }
        private void Decal(string t)
        {
            if (Has(t, "crack"))
            {
                // a few thin fissures from one point
                for (int i = 0; i < 5; i++)
                {
                    float a = i * 72f + (i % 2) * 19f, len = 0.42f + (i * 37 % 5) * 0.06f; Quaternion q = Quaternion.Euler(0, a, 0); Vector3 p = q * new Vector3(0, 0, len * 0.5f), k = q * new Vector3(0.05f, 0, len + 0.12f);
                    Box(Slot.StoneDark, p.x, 0.004f, p.z, 0.045f, 0.006f, len, 0, a, 0); Box(Slot.StoneDark, k.x, 0.004f, k.z, 0.028f, 0.006f, 0.32f, 0, a + 28, 0);
                }
                return;
            }
            if (Has(t, "blood"))
            {
                for (int i = 0; i < 7; i++) { float a = i * 2.4f, d = i == 0 ? 0 : 0.2f + i * 0.09f, r = i == 0 ? 0.34f : 0.2f - i * 0.018f; Cyl(Slot.Blood, Mathf.Cos(a) * d, 0.002f + i * 0.0004f, Mathf.Sin(a) * d, r, r * 0.9f, 0.004f, 8, 0, i * 31, 0); }
                return;
            }
            if (Has(t, "scorch", "stain")) Cyl(Slot.Black, 0, 0.005f, 0, 0.8f, 0.75f, 0.006f, 9); else { Cyl(Slot.Accent, 0, 0.005f, 0, 0.8f, 0.8f, 0.006f, 24); Cyl(Slot.StoneDark, 0, 0.012f, 0, 0.66f, 0.66f, 0.004f, 24); }
        }

        private void Tree(Slot bark, Slot leaf, float w)
        {
            Cyl(bark, 0, 0, 0, 0.26f * w, 0.16f * w, 2.6f, 7); Box(bark, 0.25f, 2.3f, 0, 0.8f, 0.1f, 0.1f, 0, 0, 40);
            Ball(Slot.LeafDark, 0, 3.4f, 0, 1.45f * w, 1.1f, 1.45f * w, 8, 5); Ball(leaf, 0.55f * w, 4.2f, 0.2f, 1.05f * w, 0.9f, 1.05f * w, 7, 4); Ball(leaf, -0.5f * w, 4.0f, -0.35f, 1.0f * w, 0.85f, 1.0f * w, 7, 4);
            _radius = 0.26f;
        }
        private void Pine(bool snow) { Cyl(Slot.Bark, 0, 0, 0, 0.24f, 0.14f, 1.4f, 7); for (int i = 0; i < 4; i++) { float r = 1.35f - i * 0.29f, y = 0.9f + i * 0.95f; Cyl(i % 2 == 0 ? Slot.LeafDark : Slot.Leaf, 0, y, 0, r, 0.12f, 1.5f, 8); if (snow) Cyl(Slot.Snow, 0, y + 0.5f, 0, r * 0.72f, 0.05f, 1.05f, 8); } _radius = 0.24f; }
        private void Palm() { for (int i = 0; i < 5; i++) Cyl(Slot.Bark, i * i * 0.035f, i * 0.8f, 0, 0.17f - i * 0.012f, 0.15f - i * 0.012f, 0.84f, 7, 0, 0, -i * 2.5f); for (int i = 0; i < 8; i++) { float a = i * 45f; Box(i % 2 == 0 ? Slot.Leaf : Slot.LeafDark, 0.6f + Mathf.Sin(a * Mathf.Deg2Rad) * 0.75f, 4.0f, Mathf.Cos(a * Mathf.Deg2Rad) * 0.75f, 0.34f, 0.04f, 1.6f, 22, a, 0); } Ball(Slot.Bark, 0.6f, 3.85f, 0.12f, 0.13f, 0.13f, 0.13f, 6, 4); _radius = 0.2f; }
        private void DeadTree() { Cyl(Slot.Bark, 0, 0, 0, 0.25f, 0.1f, 3f, 7); Cyl(Slot.Bark, 0, 1.4f, 0, 0.09f, 0.03f, 1.5f, 5, 0, 0, 50); Cyl(Slot.Bark, 0, 1.9f, 0, 0.08f, 0.02f, 1.4f, 5, 40, 0, -40); Cyl(Slot.Bark, 0, 2.4f, 0, 0.06f, 0.02f, 1f, 5, -45, 0, 10); _radius = 0.25f; }
        private void Bush(Slot c) { Ball(Slot.LeafDark, 0, 0.35f, 0, 0.55f, 0.42f, 0.55f, 7, 4); Ball(c, 0.3f, 0.5f, 0.15f, 0.38f, 0.34f, 0.38f, 6, 4); Ball(c, -0.28f, 0.45f, -0.15f, 0.36f, 0.32f, 0.36f, 6, 4); }
        private void Blades(Slot c, int n, float h, float r) { _b.PaletteUV = StylePalette.UV(c); for (int i = 0; i < n; i++) { float a = i * 2.4f, d = r * Mathf.Sqrt((i + 0.5f) / n), hh = h * (0.7f + 0.3f * ((i * 37) % 10) / 10f); var f = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d); var s = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)) * 0.045f; var tip = f * 1.5f + Vector3.up * hh; _b.Tri(f - s, f + s, tip, f + Vector3.up * 0.01f); _b.Tri(f - s, f + s, tip, -f - Vector3.up * 0.01f); } }
    }
}
