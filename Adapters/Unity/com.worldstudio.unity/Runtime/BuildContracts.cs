using System;
using System.Collections.Generic;
using UnityEngine;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter
{
    /// <summary>What to draw for a placement.</summary>
    public struct AssetRequest
    {
        public string Kind, Type, Theme, ArtStyle;
    }

    /// <summary>Maps a placement to a prefab. Return null to fall back to the built-in primitives.</summary>
    public interface IAssetResolver
    {
        /// <param name="scale">Extra uniform scale for the prefab. The prefab's own size is respected: placement height/radius are not applied to user art.</param>
        GameObject Resolve(AssetRequest request, out float scale);
    }

    /// <summary>
    /// Where the builder's by-products go. At runtime they are tracked and destroyed on regeneration;
    /// in the editor they become project assets and prefabs.
    /// </summary>
    public interface IBuildBackend
    {
        /// <summary>Takes ownership of a new asset. Called before TerrainData is filled and after every other asset is complete.</summary>
        void Own(UnityEngine.Object asset, string folder, string name);
        /// <summary>Turns a freshly built object into a reusable template (prefab or hidden object). The source must not be used afterwards.</summary>
        GameObject MakeTemplate(GameObject source, string name, Transform root);
        GameObject Spawn(GameObject template, Transform parent);
        /// <summary>Called after transform and components of a spawned template are set.</summary>
        void Finished(GameObject instance);
    }

    public sealed class RuntimeBackend : IBuildBackend
    {
        public readonly List<UnityEngine.Object> Owned = new List<UnityEngine.Object>();
        private Transform _templates;

        public void Own(UnityEngine.Object asset, string folder, string name) { asset.name = name; Owned.Add(asset); }

        public GameObject MakeTemplate(GameObject source, string name, Transform root)
        {
            if (_templates == null)
            {
                var g = new GameObject("_Templates");
                g.transform.SetParent(root, false);
                g.SetActive(false);
                _templates = g.transform;
            }
            source.name = name;
            source.transform.SetParent(_templates, false);
            return source;
        }

        public GameObject Spawn(GameObject template, Transform parent) { return UnityEngine.Object.Instantiate(template, parent, false); }
        public void Finished(GameObject instance) { }

        public void DestroyOwned()
        {
            foreach (var o in Owned)
                if (o != null) { if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o); }
            Owned.Clear();
        }
    }

    public sealed class BuildOptions
    {
        public IAssetResolver Assets;
        public IBuildBackend Backend;
        /// <summary>Overrides the mesher named in the map ("greedy" etc.). Null = <see cref="VoxelMeshers.Get"/>.</summary>
        public IVoxelChunkMesher VoxelMesher;
        /// <summary>Optional tiles for resolved tile names (grid.tile_names) of 2D maps.</summary>
        public Func<string, UnityEngine.Tilemaps.TileBase> TileResolver;
        /// <summary>Null = shown for third and first person cameras, hidden for cameras that look from above.</summary>
        public bool? ShowCeilings;
        public bool CreateCamera = true;
        public bool CreateLighting = true;
        /// <summary>Metres per render chunk for boxes that have no room.</summary>
        public float ChunkSize = 24f;
        /// <summary>Point lights beyond this count are dropped, lowest intensity first; a warning is recorded.</summary>
        public int MaxPointLights = 128;
    }

    public sealed class BuildResult
    {
        public GameObject Root;
        public WorldStudioLevelInfo Info;
        public Camera Camera;
        public bool Is2D;
        public readonly List<string> Warnings = new List<string>();
        /// <summary>Tilemap layers by name (2D maps).</summary>
        public readonly Dictionary<string, UnityEngine.Tilemaps.Tilemap> Tilemaps = new Dictionary<string, UnityEngine.Tilemaps.Tilemap>();
        /// <summary>Sprites of a 2D map.</summary>
        public TileArt Tiles;
        /// <summary>One entry per cube face (cube worlds), otherwise empty.</summary>
        public readonly List<GameObject> CubeFaces = new List<GameObject>();
        public double Seconds;
    }

    public static class Conv
    {
        public static Vector3 V(this Vec3 v) { return new Vector3((float)v.X, (float)v.Y, (float)v.Z); }
        public static Vec3 ToCore(this Vector3 v) { return new Vec3(v.x, v.y, v.z).Rounded(); }

        /// <summary>Linear RGB from the map to the gamma-space colour that Unity's Light, RenderSettings and Material properties expect.</summary>
        public static Color FromLinear(double[] rgb, Color fallback)
        {
            if (rgb == null || rgb.Length < 3) return fallback;
            return new Color((float)rgb[0], (float)rgb[1], (float)rgb[2], 1f).gamma;
        }

        /// <summary>True for map types authored as Unity 2D content (tilemaps, Physics2D).</summary>
        public static bool Is2D(MapData m)
        {
            return m.Grid != null && (m.MapType == MapTypes.TilemapDungeon || m.MapType == MapTypes.TilemapWfc || m.MapType == MapTypes.Platformer2D || m.Grid.Plane == "xy");
        }

        /// <summary>
        /// Map space to scene space. 3D maps are unchanged. 2D maps live in Unity's XY plane: a top-down grid (plane xz) maps world Z to Y.
        /// </summary>
        public static Vector3 ToScene(MapData m, Vec3 p)
        {
            if (!Is2D(m)) return p.V();
            return m.Grid.Plane == "xy" ? new Vector3((float)p.X, (float)p.Y, 0) : new Vector3((float)p.X, (float)p.Z, 0);
        }
    }
}
