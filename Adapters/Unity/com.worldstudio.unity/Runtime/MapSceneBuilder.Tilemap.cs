using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter
{
    public sealed partial class MapSceneBuilder
    {
        private TileArt _tiles;
        private readonly Dictionary<string, Tile> _tileAssets = new Dictionary<string, Tile>();

        private Tile TileOf(string key, Sprite s, Tile.ColliderType collider)
        {
            Tile t;
            if (_tileAssets.TryGetValue(key, out t)) return t;
            t = ScriptableObject.CreateInstance<Tile>();
            t.sprite = s; t.colliderType = collider; t.name = key;
            _backend.Own(t, "Materials", "tile_" + key);
            return _tileAssets[key] = t;
        }

        /// <summary>Neighbours that count as wall, clockwise from north, corners only when both adjacent edges are set.</summary>
        public static int WallMask(GridData g, int x, int y)
        {
            int[] dx = { 0, 1, 1, 1, 0, -1, -1, -1 }, dy = { 1, 1, 0, -1, -1, -1, 0, 1 };
            bool side = g.Plane == "xy";
            int m = 0;
            for (int i = 0; i < 8; i++)
            {
                int a = x + dx[i], b = y + dy[i];
                bool wall = !g.In(a, b) ? !side || a < 0 || a >= g.Width || b < 0 : g.At(a, b) == CellType.Wall || (!side && g.At(a, b) == CellType.Void);
                if (wall) m |= 1 << i;
            }
            if ((m & 5) != 5) m &= ~2;
            if ((m & 20) != 20) m &= ~8;
            if ((m & 80) != 80) m &= ~32;
            if ((m & 65) != 65) m &= ~128;
            return m;
        }

        private void BuildTilemap()
        {
            var g = _map.Grid;
            bool side = g.Plane == "xy";
            _res.Tiles = _tiles = new TileArt(_style, side, _backend.Own);
            var grid = new GameObject("Grid");
            grid.transform.SetParent(_root, false);
            var gc = grid.AddComponent<Grid>();
            gc.cellSize = new Vector3((float)g.CellSize, (float)g.CellSize, 0);
            grid.transform.localPosition = new Vector3((float)g.Origin.X, (float)(side ? g.Origin.Y : g.Origin.Z), 0);

            var floor = Layer(grid, "Floor", 0); var wall = Layer(grid, "Walls", 2); var detail = Layer(grid, "Details", 1); var hazard = Layer(grid, "Hazards", 3); var oneway = Layer(grid, "OneWay", 3);
            var bounds = new BoundsInt(0, 0, 0, g.Width, g.Height, 1);
            int n = g.Width * g.Height;
            TileBase[] f = new TileBase[n], w = new TileBase[n], d = new TileBase[n], h = new TileBase[n], o = new TileBase[n];
            var doorAt = new Dictionary<int, DoorCell>();
            if (g.Doors != null) foreach (var c in g.Doors) if (g.In(c.X, c.Y)) doorAt[g.Idx(c.X, c.Y)] = c;

            for (int y = 0; y < g.Height; y++)
                for (int x = 0; x < g.Width; x++)
                {
                    int i = g.Idx(x, y), cell = g.Cells[i];
                    string name = g.Tiles != null && g.TileNames != null && g.Tiles[i] >= 0 && g.Tiles[i] < g.TileNames.Count ? g.TileNames[g.Tiles[i]] : null;
                    TileBase user = name != null && _opt.TileResolver != null ? _opt.TileResolver(name) : null;
                    bool ground = !side && cell != CellType.Void && cell != CellType.Wall && cell != CellType.Water;
                    if (ground)
                    {
                        int variant = (int)(Hash.Combine((ulong)x, (ulong)y) % 7); variant = variant > 3 ? 0 : variant;
                        bool shade = g.At(x, y + 1) == CellType.Wall;
                        f[i] = cell == CellType.Floor && user != null ? user : TileOf("floor_" + variant + (shade ? "_shadow" : ""), _tiles.Floor(variant, shade), Tile.ColliderType.None);
                    }
                    switch (cell)
                    {
                        case CellType.Wall:
                            int mask = WallMask(g, x, y);
                            w[i] = user ?? TileOf("wall_" + mask, _tiles.Wall(mask), Tile.ColliderType.Grid);
                            break;
                        case CellType.Pillar: w[i] = user ?? TileOf("pillar", _tiles.Special("pillar"), Tile.ColliderType.Grid); break;
                        case CellType.Water: w[i] = user ?? TileOf("water", _tiles.Special("water"), side ? Tile.ColliderType.None : Tile.ColliderType.Grid); break;
                        case CellType.Hazard: h[i] = user ?? TileOf("hazard", _tiles.Special("hazard"), Tile.ColliderType.Grid); break;
                        case CellType.OneWay: o[i] = user ?? TileOf("oneway", _tiles.Special("oneway"), Tile.ColliderType.Grid); break;
                        case CellType.Ladder: d[i] = user ?? TileOf("ladder", _tiles.Special("ladder"), Tile.ColliderType.None); break;
                        case CellType.Door:
                            if (doorAt.ContainsKey(i)) break; // separate objects below
                            string k = g.At(x - 1, y) == CellType.Wall || g.At(x + 1, y) == CellType.Wall ? "door_h" : "door_v";
                            d[i] = user ?? TileOf(k, _tiles.Special(k), Tile.ColliderType.None);
                            break;
                    }
                }
            floor.SetTilesBlock(bounds, f); wall.SetTilesBlock(bounds, w); detail.SetTilesBlock(bounds, d); hazard.SetTilesBlock(bounds, h); oneway.SetTilesBlock(bounds, o);

            Solid(wall, false);
            var hz = Solid(hazard, true); hz.isTrigger = true;
            var ow = Solid(oneway, false);
            ow.usedByEffector = true;
            var pe = oneway.gameObject.AddComponent<PlatformEffector2D>(); pe.useOneWay = true; pe.surfaceArc = 160;
            _res.Tilemaps["Floor"] = floor; _res.Tilemaps["Walls"] = wall; _res.Tilemaps["Details"] = detail; _res.Tilemaps["Hazards"] = hazard; _res.Tilemaps["OneWay"] = oneway;

            if (doorAt.Count > 0)
            {
                var doors = Child(_root, "Doors");
                foreach (var c in g.Doors)
                {
                    if (!g.In(c.X, c.Y)) continue;
                    bool hor = g.At(c.X - 1, c.Y) == CellType.Wall || g.At(c.X + 1, c.Y) == CellType.Wall;
                    string look = c.Kind == "locked" ? "door_locked" : c.Kind == "secret" ? "secret" : c.Kind == "gate" ? "door_gate" : hor ? "door_h" : "door_v";
                    var go = new GameObject("door_" + c.Edge + "_" + c.X + "_" + c.Y);
                    go.transform.SetParent(doors, false);
                    go.transform.localPosition = Conv.ToScene(_map, g.World(c.X, c.Y)) + (side ? Vector3.up * (float)g.CellSize * 0.5f : Vector3.zero);
                    go.transform.localScale = Vector3.one * (float)g.CellSize;
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = look == "secret" ? _tiles.Wall(hor ? 68 : 17) : _tiles.Special(look);
                    sr.sharedMaterial = _mats.Sprite(); sr.sortingOrder = 4;
                    go.AddComponent<BoxCollider2D>().size = Vector2.one;
                    var dr = go.AddComponent<WorldStudioDoor>();
                    dr.edge = c.Edge; dr.requires = c.Requires; dr.kind = c.Kind ?? "door"; dr.startsOpen = c.Kind == "gate"; dr.travel = 0;
                    if (dr.startsOpen && Application.isPlaying) dr.SetOpen(true);
                }
            }
        }

        private Tilemap Layer(GameObject grid, string name, int order)
        {
            var g = new GameObject(name);
            g.transform.SetParent(grid.transform, false);
            var t = g.AddComponent<Tilemap>();
            var r = g.AddComponent<TilemapRenderer>();
            r.sortingOrder = order;
            r.sharedMaterial = _mats.Sprite();
            return t;
        }

        private static CompositeCollider2D Solid(Tilemap t, bool trigger)
        {
            var g = t.gameObject;
            var rb = g.AddComponent<Rigidbody2D>(); rb.bodyType = RigidbodyType2D.Static;
            var c = g.AddComponent<TilemapCollider2D>();
            var comp = g.AddComponent<CompositeCollider2D>();
            // Polygons, not outlines: overlap tests must report a character that is inside a wall.
            comp.geometryType = CompositeCollider2D.GeometryType.Polygons;
            c.compositeOperation = Collider2D.CompositeOperation.Merge;
            comp.isTrigger = trigger;
            c.ProcessTilemapChanges(); comp.GenerateGeometry();
            return comp;
        }
    }
}
