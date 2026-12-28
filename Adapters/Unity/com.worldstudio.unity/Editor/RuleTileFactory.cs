using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter.EditorTools
{
    /// <summary>
    /// RuleTiles for hand editing of generated 2D maps. The generated layers themselves use fixed tiles, so that what the map says
    /// and what the scene shows cannot drift apart. Rules are mutually exclusive (all 47 blob shapes), so their order does not matter.
    /// </summary>
    public static class RuleTileFactory
    {
        private static readonly Vector3Int[] Dir = { new Vector3Int(0, 1, 0), new Vector3Int(1, 1, 0), new Vector3Int(1, 0, 0), new Vector3Int(1, -1, 0), new Vector3Int(0, -1, 0), new Vector3Int(-1, -1, 0), new Vector3Int(-1, 0, 0), new Vector3Int(-1, 1, 0) };

        public static RuleTile Wall(TileArt art)
        {
            var t = ScriptableObject.CreateInstance<RuleTile>();
            t.m_DefaultSprite = art.Wall(255); t.m_DefaultColliderType = Tile.ColliderType.Grid;
            int id = 1;
            for (int m = 0; m < 256; m++)
            {
                if (Reduce(m) != m) continue;
                var n = new Dictionary<Vector3Int, int>();
                for (int i = 0; i < 8; i++)
                {
                    if (i % 2 == 1 && ((m & (1 << (i - 1))) == 0 || (m & (1 << ((i + 1) % 8))) == 0)) continue; // corner does not matter
                    n[Dir[i]] = (m & (1 << i)) != 0 ? RuleTile.TilingRuleOutput.Neighbor.This : RuleTile.TilingRuleOutput.Neighbor.NotThis;
                }
                var r = new RuleTile.TilingRule { m_Id = id++, m_Sprites = new[] { art.Wall(m) }, m_ColliderType = Tile.ColliderType.Grid, m_Output = RuleTile.TilingRuleOutput.OutputSprite.Single };
                r.ApplyNeighbors(n);
                t.m_TilingRules.Add(r);
            }
            t.UpdateNeighborPositions();
            return t;
        }

        public static RuleTile Floor(TileArt art)
        {
            var t = ScriptableObject.CreateInstance<RuleTile>();
            t.m_DefaultSprite = art.Floor(0, false); t.m_DefaultColliderType = Tile.ColliderType.None;
            var edge = new RuleTile.TilingRule { m_Id = 1, m_Sprites = new[] { art.Floor(0, true) }, m_ColliderType = Tile.ColliderType.None };
            edge.ApplyNeighbors(new Dictionary<Vector3Int, int> { { new Vector3Int(0, 1, 0), RuleTile.TilingRuleOutput.Neighbor.NotThis } });
            t.m_TilingRules.Add(edge);
            t.m_TilingRules.Add(new RuleTile.TilingRule { m_Id = 2, m_Sprites = new[] { art.Floor(0, false), art.Floor(1, false), art.Floor(2, false), art.Floor(3, false) }, m_Output = RuleTile.TilingRuleOutput.OutputSprite.Random, m_PerlinScale = 0.7f, m_ColliderType = Tile.ColliderType.None });
            t.UpdateNeighborPositions();
            return t;
        }

        private static int Reduce(int m)
        {
            if ((m & 5) != 5) m &= ~2;
            if ((m & 20) != 20) m &= ~8;
            if ((m & 80) != 80) m &= ~32;
            if ((m & 65) != 65) m &= ~128;
            return m;
        }

        /// <summary>Paints the walls of the grid with the RuleTile in a scratch tilemap and compares the chosen sprites with the generated ones.</summary>
        public static void Compare(GridData g, RuleTile wall, Tilemap generated, out int cells, out int equal)
        {
            cells = equal = 0;
            var go = new GameObject("RuleTileCheck", typeof(Grid)) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var c = new GameObject("t"); c.transform.SetParent(go.transform, false);
                var tm = c.AddComponent<Tilemap>();
                // same convention as the generated layer: void and the outside count as wall
                bool side = g.Plane == "xy";
                for (int y = -1; y <= g.Height; y++) for (int x = -1; x <= g.Width; x++)
                    {
                        bool w = g.In(x, y) ? g.At(x, y) == CellType.Wall || (!side && g.At(x, y) == CellType.Void) : !side || y < 0 || ((x < 0 || x >= g.Width) && y < g.Height);
                        if (w) tm.SetTile(new Vector3Int(x, y, 0), wall);
                    }
                for (int y = 0; y < g.Height; y++) for (int x = 0; x < g.Width; x++)
                    {
                        if (g.At(x, y) != CellType.Wall) continue;
                        cells++;
                        if (tm.GetSprite(new Vector3Int(x, y, 0)) == generated.GetSprite(new Vector3Int(x, y, 0))) equal++;
                    }
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
