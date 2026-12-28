using System;
using System.Collections.Generic;
using UnityEngine;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter
{
    /// <summary>Procedural pixel art for 2D maps: 16 px tiles and icons. Everything is drawn on demand and cached for one build.</summary>
    public sealed class TileArt
    {
        public const int Px = 16;
        private readonly StylePalette _style;
        private readonly Action<UnityEngine.Object, string, string> _own;
        private readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();
        private readonly bool _side;

        public TileArt(StylePalette style, bool sideView, Action<UnityEngine.Object, string, string> own) { _style = style; _side = sideView; _own = own; }

        private static float H(int x, int y, int s) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 1274126177); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xffff) / 65535f; } }
        private static Color Mul(Color c, float k) { return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), c.a); }

        private Sprite Make(string key, Vector2 pivot, bool physicsShape, Func<int, int, Color> pixel)
        {
            Sprite s;
            if (_sprites.TryGetValue(key, out s)) return s;
            var t = new Texture2D(Px, Px, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "tex_" + key };
            var px = new Color[Px * Px];
            for (int y = 0; y < Px; y++) for (int x = 0; x < Px; x++) px[y * Px + x] = pixel(x, y);
            t.SetPixels(px); t.Apply(false);
            _own(t, "Materials", t.name);
            s = Sprite.Create(t, new Rect(0, 0, Px, Px), pivot, Px, 0, SpriteMeshType.FullRect);
            if (physicsShape) s.OverridePhysicsShape(new List<Vector2[]> { new[] { new Vector2(0, 0), new Vector2(Px, 0), new Vector2(Px, Px), new Vector2(0, Px) } });
            _own(s, "Materials", key);
            return _sprites[key] = s;
        }

        private static readonly Vector2 Mid = new Vector2(0.5f, 0.5f);

        /// <summary>mask: neighbours that are also wall, clockwise from north, bit 0 = N, 1 = NE, 2 = E ... (same order as the core's AutoTiler).</summary>
        public Sprite Wall(int mask)
        {
            Color c = _style[Slot.Wall], edge = _side ? _style[Slot.Leaf] : Mul(c, 1.35f), dark = Mul(c, 0.45f);
            return Make("wall_blob_" + mask, Mid, true, (x, y) =>
            {
                bool n = (mask & 1) != 0, ne = (mask & 2) != 0, e = (mask & 4) != 0, se = (mask & 8) != 0, s = (mask & 16) != 0, sw = (mask & 32) != 0, w = (mask & 64) != 0, nw = (mask & 128) != 0;
                int L = Px - 1;
                if (!n && y >= L - 2 || !s && y <= 0 || !e && x >= L || !w && x <= 0) return !n && y >= L - 2 ? edge : dark;
                if (n && e && !ne && x >= L - 1 && y >= L - 1 || n && w && !nw && x <= 1 && y >= L - 1) return edge;
                if (s && e && !se && x >= L && y <= 0 || s && w && !sw && x <= 0 && y <= 0) return dark;
                // brick courses
                int row = y / 4, ox = row % 2 * 4;
                bool mortar = y % 4 == 0 || (x + ox) % 8 == 0;
                float k = mortar ? 0.55f : 0.72f + 0.14f * H((x + ox) / 8, row, 3) + (!_side && !s && y < 7 ? 0.12f : 0);
                bool deep = mask == 255 && !_side;
                return Mul(c, deep ? k * 0.45f : k);
            });
        }

        public Sprite Floor(int variant, bool edgeNorth)
        {
            Color c = _style[Slot.Floor];
            return Make("floor_" + variant + (edgeNorth ? "_shadow" : ""), Mid, false, (x, y) =>
            {
                bool joint = x % 8 == 0 || y % 8 == 0;
                float k = (joint ? 0.8f : 0.98f + 0.08f * (H(x / 8, y / 8, variant) - 0.5f)) + 0.05f * (H(x, y, variant + 9) - 0.5f);
                if (variant == 3 && (x + y * 3) % 13 == 0 && x > 3 && x < 12) k *= 0.7f; // cracks
                if (edgeNorth && y > 11) k *= 0.62f + (15 - y) * 0.07f;
                return Mul(c, k);
            });
        }

        public Sprite Special(string name)
        {
            switch (name)
            {
                case "water": return Make(name, Mid, true, (x, y) => Mul(_style[Slot.Water], (y + (x / 4 % 2) * 2) % 6 == 0 ? 1.35f : 0.95f));
                case "hazard":
                    return Make(name, Mid, false, (x, y) =>
                    {
                        int d = Mathf.Abs(x % 8 - 4); bool spike = y < 12 - d * 3;
                        return spike ? (d == 0 || x % 8 < 4 ? _style[Slot.White] : _style[Slot.Metal]) : _side ? Color.clear : Mul(_style[Slot.StoneDark], 0.8f);
                    });
                case "pillar": return Make(name, Mid, true, (x, y) => { float r = new Vector2(x - 7.5f, y - 7.5f).magnitude; return r < 6.6f ? Mul(_style[Slot.Stone], r > 5.2f ? 0.6f : 1.05f + (y - x) * 0.012f) : Mul(_style[Slot.Floor], r < 7.6f ? 0.5f : 0.9f); });
                case "ladder": return Make(name, Mid, false, (x, y) => x == 3 || x == 4 || x == 11 || x == 12 ? _style[Slot.WoodDark] : y % 5 < 2 && x > 2 && x < 13 ? _style[Slot.Wood] : Color.clear);
                case "oneway": return Make(name, Mid, false, (x, y) => y < 12 ? Color.clear : y == 15 ? Mul(_style[Slot.Wood], 1.4f) : x % 8 == 0 ? _style[Slot.WoodDark] : _style[Slot.Wood]);
                case "door_h": case "door_v": case "door_locked": case "door_secret": case "door_gate":
                    {
                        Color body = name == "door_locked" ? _style[Slot.Gold] : name == "door_gate" ? _style[Slot.Metal] : _style[Slot.Wood];
                        bool v = name == "door_v";
                        return Make(name, Mid, name == "door_locked", (x, y) =>
                        {
                            int a = v ? y : x, b = v ? x : y;
                            if (a <= 1 || a >= 14) return _style[Slot.StoneDark];
                            if (name == "door_gate") return a % 4 < 2 ? body : Mul(_style[Slot.Floor], 0.7f);
                            if (b < 3 || b > 12) return Mul(_style[Slot.Floor], 0.85f);
                            if (name == "door_locked" && Mathf.Abs(x - 7.5f) < 2 && Mathf.Abs(y - 7.5f) < 3) return _style[Slot.Black];
                            return Mul(body, a % 4 == 0 ? 0.65f : 1f);
                        });
                    }
                case "white": return Make(name, Mid, true, (x, y) => Color.white);
                default: return Floor(0, false);
            }
        }

        // ---- icons: '.' transparent, letters are palette slots ----
        private static readonly Dictionary<char, Slot> Ink = new Dictionary<char, Slot> { { 'k', Slot.Black }, { 'w', Slot.White }, { 'r', Slot.EnemyA }, { 'R', Slot.GlowDanger }, { 'p', Slot.EnemyB }, { 'b', Slot.Npc }, { 'g', Slot.Gold }, { 'G', Slot.GlowGoal }, { 'o', Slot.Wood }, { 'O', Slot.WoodDark }, { 'm', Slot.Metal }, { 's', Slot.Stone }, { 'S', Slot.StoneDark }, { 'c', Slot.GlowCool }, { 'f', Slot.Fire }, { 'n', Slot.Bone }, { 'h', Slot.Flesh }, { 'v', Slot.GlowMagic }, { 'l', Slot.Leaf }, { 'L', Slot.LeafDark }, { 'C', Slot.Cloth }, { 'B', Slot.Blood } };
        private static readonly Dictionary<string, string[]> Art = new Dictionary<string, string[]>
        {
            { "enemy", new[] { "..k........k....", "..kn......nk....", "...knkkkknk.....", "...krrrrrrk.....", "..krrrrrrrrk....", "..krRRrrRRrk....", "..krRRrrRRrk....", "..krrrrrrrrk....", "..krkwkwkwrk.m..", "...kkkkkkkk..m..", "..kpprrrrppk.m..", ".kpkrrrrrrkpkm..", ".kk.krrrrk.kgg..", "....kpkkpk..k...", "....kpk.kpk.....", "....kk...kk....." } },
            { "skeleton", new[] { "....kkkkkk......", "...knnnnnnk.....", "..knnnnnnnnk....", "..knkknnkknk....", "..knkRnnkRnk....", "..knnnkknnnk....", "...knnnnnnk.....", "....knknkn...m..", "....kkkkkk...m..", "..knnknnknnk.m..", ".knkknnnnkknkm..", ".kk.knkknk.kgg..", "....knnnnk..k...", "....knkknk......", "....knk.knk.....", "....kk...kk....." } },
            { "boss", new[] { ".n............n.", ".nn..kkkkkk..nn.", "..nnkppppppknn..", "..knppppppppnk..", "..kpppppppppkk..", "..kpRRkppkRRpk..", "..kpRRRppRRRpk..", "..kpppppppppkk..", "..kppwkwkwkppk..", ".kkkppkkkkppkkk.", "kmmmkppppppkmmmk", "kmmkppRRRRppkmmk", ".kkkpppRRpppkkk.", "...kppppppppk...", "...kppkkkkppk...", "...kkkk..kkkk..." } },
            { "npc", new[] { "....oooooo......", "...oooooooo.....", ".oooooooooooo...", "....hhhhhh......", "....hkhhkh......", "....hhhhhh......", ".....hhhh.......", "....bbbbbb......", "...bbbbbbbb.....", "..hbbbggbbbh....", "..hbbbbbbbbh....", "...bbbbbbbb.....", "...bbbbbbbb.....", "...bbbbbbbb.....", "....OO..OO......", "...OOO..OOO....." } },
            { "treasure", new[] { "................", "................", "...kkkkkkkkkk...", "..kooooooooook..", ".kogooooooogok..", ".kogooooooogok..", ".kogooooooogok..", ".kgggggkkggggk..", ".kkkkkggggkkkk..", ".kogokgkkgkogk..", ".kogookggkoogk..", ".kogooookooogk..", ".kogooooooogok..", ".kogooooooogok..", "..kkkkkkkkkkkk..", "................" } },
            { "shop", new[] { ".kkkkkkkkkkkkkk.", "kCCwwCCwwCCwwCCk", "kCCwwCCwwCCwwCCk", "kCCwwCCwwCCwwCCk", ".kCkwkCkwkCkwkk.", ".O............O.", ".O...hhhh.....O.", ".O...hkhk.....O.", ".O..bbbbbb....O.", ".O.R.bbbb.c.g.O.", "kkkkkkkkkkkkkkkk", "kooooooooooooook", "koOooooggoooooOk", "koOooooggoooooOk", "kooooooooooooook", "kkkkkkkkkkkkkkkk" } },
            { "checkpoint", new[] { "...k............", "...kkkkkkk......", "...kbbbbbbkkk...", "...kbbwwbbbbbk..", "...kbwwwwbbbbk..", "...kbbwwbbbbbk..", "...kbbbbbbbbbk..", "...kkkkbbbbkk...", "...k...kkkk.....", "...k............", "...k............", "...k............", "...k............", "..sss...........", ".sssss..........", "sssssss........." } },
            { "save_point", new[] { ".......kk.......", "......kcck......", ".....kcwcck.....", "....kcwccck.....", "....kcwcccck....", "...kcwcccccck...", "...kcwcccccck...", "...kccccccSck...", "....kccccSck....", "....kccccSck....", ".....kccSck.....", "......kcck......", ".......kk.......", "...ssssssssss...", "..ssssssssssss..", "..SSSSSSSSSSSS.." } },
            { "key", new[] { "................", "....kkkk........", "...kGGGGk.......", "..kGGkkGGk......", "..kGk..kGk......", "..kGk..kGk......", "..kGGkkGGk......", "...kGGGGk.......", "....kGGk........", "....kGGk........", "....kGGkk.......", "....kGGGk.......", "....kGGkk.......", "....kGGGGk......", "....kGGkk.......", ".....kk........." } },
            { "trap", new[] { "................", "................", "................", "................", "..m....m....m...", "..m....m....m...", ".wmm..wmm..wmm..", ".wmm..wmm..wmm..", ".wmm..wmm..wmm..", "wwmmmwwmmmwwmmm.", "wwmmmwwmmmwwmmm.", "kkkkkkkkkkkkkkkk", "kSSSSSSSSSSSSSSk", "kRSSRSSRSSRSSRSk", "kkkkkkkkkkkkkkkk", "................" } },
            { "player_spawn", new[] { "................", ".......cc.......", "......cccc......", ".....cccccc.....", "....cccccccc....", "......cccc......", "......cccc......", "......cccc......", "................", "....cccccccc....", "..ccc......ccc..", ".cc..........cc.", ".cc..........cc.", "..ccc......ccc..", "....cccccccc....", "................" } },
            { "goal", new[] { "....ssssssss....", "..sssggggggsss..", ".sssggGGGGggsss.", ".ssggGGGGGGggss.", ".ssgGGGwwGGGgss.", ".ssgGGwwwwGGgss.", ".ssgGGwwwwGGgss.", ".ssgGGwwwwGGgss.", ".ssgGGwwwwGGgss.", ".ssgGGGwwGGGgss.", ".ssgGGGwwGGGgss.", ".ssgGGGGGGGGgss.", ".ssgGGGGGGGGgss.", ".ssgGGGGGGGGgss.", "SSSSSSSSSSSSSSSS", "SSSSSSSSSSSSSSSS" } },
            { "light", new[] { ".......f........", "......ff........", "......fff.......", ".....fffff......", "....ffGGff......", "....fGGGGf......", "....fGwwGf......", ".....fwwf.......", "....kkkkkk......", ".....kook.......", ".....kook.......", ".....kook.......", "......oo........", "......oo........", "......oo........", "................" } },
            { "portal", new[] { ".....ssssss.....", "...ssvvvvvvss...", "..svvvvvvvvvvs..", ".svvvwwwwvvvvvs.", ".svvwvvvvwvvvvs.", "svvwvvvvvvwvvvvs", "svvwvvwwvvvwvvvs", "svvwvvvwvvvwvvvs", "svvvwvvvvvvwvvvs", "svvvvwwvvvwvvvvs", ".svvvvvwwwvvvvs.", ".svvvvvvvvvvvvs.", "..svvvvvvvvvvs..", "...ssvvvvvvss...", ".....ssssss.....", "................" } },
            { "interactive", new[] { "................", "..........RR....", ".........RRRR...", ".........RRRR...", "........o.RR....", ".......oo.......", "......oo........", ".....oo.........", "....oo..........", "...kkkkkkkk.....", "..kmmmmmmmmk....", ".kmmmmkkmmmmk...", ".kmmmmmmmmmmk...", ".kSSSSSSSSSSk...", ".kkkkkkkkkkkk...", "................" } },
            { "vegetation", new[] { "......LLL.......", "....LLlllLL.....", "...LllllllLL....", "..LlllLlllllL...", "..LllllllLllL...", ".LllLlllllllLL..", ".LlllllLllllLL..", ".LLllllllllLLL..", "..LLLllllLLLL...", "...LLLLLLLLL....", "......OOO.......", "......OoO.......", "......OoO.......", "......OoO.......", ".....OOoOO......", "................" } },
            { "resource", new[] { "................", ".......vv.......", "......vwvv......", ".....vwvvvv.....", ".....vwvvvv.cc..", "..cc.vwvvvv.cwc.", ".cwc.vwvvvvccwc.", ".cwccvwvvvvccwc.", ".cwccvwvvvvccwc.", ".cwccvvvvvvcccc.", "..cccvvvvvvccc..", "..ssssssssssss..", ".ssssSssssSssss.", ".SSSSSSSSSSSSSS.", "................", "................" } },
            { "prop", new[] { "................", "................", "..kkkkkkkkkkkk..", "..kOOOOOOOOOOk..", "..kOoOooooOoOk..", "..kOooOooOooOk..", "..kOoooOOoooOk..", "..kOoooOOoooOk..", "..kOooOooOooOk..", "..kOoOooooOoOk..", "..kOOOOOOOOOOk..", "..kOOOOOOOOOOk..", "..kkkkkkkkkkkk..", "................", "................", "................" } },
            { "coin", new[] { "................", "................", "................", "....kkkkkk......", "...kggggggk.....", "..kggGGGGggk....", "..kgGggggGgk....", "..kgGgkkgGgk....", "..kgGgkkgGgk....", "..kgGgkkgGgk....", "..kgGggggGgk....", "..kggGGGGggk....", "...kggggggk.....", "....kkkkkk......", "................", "................" } },
            { "gem", new[] { "................", "................", "...kkkkkkkkkk...", "..kcwwcccccvvk..", ".kcwwcccccccvvk.", ".kkkkkkkkkkkkkk.", ".kcwccccccccvvk.", "..kcwccccccvvk..", "...kcwccccvvk...", "....kcwccvvk....", ".....kcwvvk.....", "......kcvk......", ".......kk.......", "................", "................", "................" } },
            { "bush", new[] { "................", "................", "................", "................", "................", "....LLLL........", "...LllllLLLL....", "..LllLlllllLL...", ".LllllllLlllLL..", ".LlLlllllllllL..", ".LlllllLllLllLL.", ".LLlLlllllllLLL.", "..LLllllLllLLL..", "...LLLLLLLLLL...", "....LLL..LLL....", "................" } },
            { "rock", new[] { "................", "................", "................", "................", "......ssss......", "....ssssssss....", "...sswsssssss...", "..sswsssssssSs..", "..ssssssssssSSs.", ".sssssSssssssSS.", ".ssssSSsssssSSS.", ".sssssssssSSSSS.", "..SsssssSSSSSS..", "...SSSSSSSSSS...", "................", "................" } },
            { "bones", new[] { "................", "................", "................", "................", "......nnnn......", ".....nnnnnn.....", ".....nkknkkn....", ".....nkknkkn....", "......nnnnn.....", ".nn...nknkn..nn.", ".nnnn......nnnn.", "...nnnnnnnnn....", ".....nnnnnn.....", ".nnnnnn..nnnnnn.", ".nn..........nn.", "................" } },
            { "urn", new[] { "................", "................", "....kkkkkk......", "....kCCCCk......", ".....kCCk.......", "....kCCCCk......", "...kCCCCCCk.....", "..kCCCCCCCCk....", "..kCggggggCk....", "..kCCCCCCCCk....", "..kCCCCCCCCk....", "...kCCCCCCk.....", "....kCCCCk......", "....kkkkkk......", "................", "................" } },
            { "crack", new[] { "................", "................", "..S.............", "..SS.......S....", "...S......SS....", "....SS...S......", ".....SS.SS......", "......SSS.......", "......SSSS......", ".....S...SS.....", "....SS....S.....", "...S......SS....", "..S........S....", "...........SS...", "................", "................" } },
            { "blood", new[] { "................", "................", "................", "....BB..........", "...BBBB....B....", "....BBBBB.......", "..B..BBBBBB.....", "....BBBBBBBB....", "...BBBBBBBB..B..", "....BBBBBB......", ".B...BBBB.......", "......B...BB....", "..........BB....", "................", "................", "................" } },
            { "fire", new[] { "................", ".......f........", "......ff........", "......fff.......", ".....fffff..f...", "..f..ffGGff.....", ".....fGGGGff....", "....ffGwwGGf....", "....fGGwwwGf....", "....fGwwwwGf....", ".....fGwwGf.....", "...OOkffffkOO...", "..OoooOkkOoooO..", "...OOoooooOOO...", "..sskkkkkkkkss..", "................" } },
            { "quest", new[] { "......kkkk......", ".....kGGGGk.....", ".....kGGGGk.....", ".....kGGGGk.....", ".....kGGGGk.....", ".....kGGGGk.....", ".....kGGGGk.....", "......kGGk......", "......kGGk......", "......kGGk......", ".......kk.......", "......kkkk......", ".....kGGGGk.....", ".....kGGGGk.....", "......kkkk......", "................" } }
        };

        private static readonly string[][] Words =
        {
            new[] { "coin", "coin" }, new[] { "gem", "gem" }, new[] { "fern", "bush" }, new[] { "bush", "bush" }, new[] { "herb", "bush" }, new[] { "root", "bush" }, new[] { "vine", "bush" }, new[] { "grass", "bush" },
            new[] { "mushroom", "bush" }, new[] { "sapling", "vegetation" }, new[] { "moss_rock", "rock" }, new[] { "rubble", "rock" }, new[] { "boulder", "rock" }, new[] { "rock", "rock" }, new[] { "bone", "bones" }, new[] { "skelet", "bones" },
            new[] { "urn", "urn" }, new[] { "vase", "urn" }, new[] { "candle", "light" }, new[] { "torch", "light" }, new[] { "bonfire", "fire" }, new[] { "slab", "crack" }
        };

        private static string ArtFor(string kind, string type)
        {
            string t = (type ?? "").ToLowerInvariant();
            if (kind == Kinds.Enemy && (t.Contains("skelet") || t.Contains("bone") || t.Contains("undead"))) return "skeleton";
            if (kind == Kinds.Decal) return t.Contains("blood") ? "blood" : "crack";
            if (kind == Kinds.Checkpoint && t.Contains("fire")) return "fire";
            foreach (var w in Words) if (kind != Kinds.Enemy && kind != Kinds.Boss && kind != Kinds.Npc && kind != Kinds.Trap && t.Contains(w[0])) return w[1];
            if (Art.ContainsKey(kind)) return kind;
            if (kind == Kinds.Puzzle) return "interactive";
            if (kind == Kinds.Landmark) return "save_point";
            return "prop";
        }

        public Sprite Icon(string kind, string type)
        {
            string key = ArtFor(kind, type);
            var rows = Art[key];
            return Make("icon_" + key, new Vector2(0.5f, 0f), false, (x, y) =>
            {
                string row = rows[Px - 1 - y];
                char c = x < row.Length ? row[x] : '.';
                return c == '.' ? Color.clear : _style[Ink[c]];
            });
        }
    }
}
