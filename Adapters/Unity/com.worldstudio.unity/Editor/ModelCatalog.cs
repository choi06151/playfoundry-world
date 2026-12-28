using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter.EditorTools
{
    /// <summary>
    /// Resolves placements through an asset_catalog JSON. Project assets are used in place; model files from outside are copied below
    /// Assets/WorldStudio.Generated/Models once. Whatever cannot be used is reported and keeps the built-in primitive.
    /// </summary>
    public sealed class ModelCatalog : IAssetResolver
    {
        private sealed class File_ { public List<Entry> Assets { get; set; } }
        private sealed class Entry { public string Type { get; set; } public string Path { get; set; } public List<string> Styles { get; set; } public string Qa { get; set; } }

        private const string ModelFolder = MapSceneExporter.DefaultRoot + "/Models";
        private readonly Dictionary<string, List<KeyValuePair<Entry, GameObject>>> _byType = new Dictionary<string, List<KeyValuePair<Entry, GameObject>>>(StringComparer.Ordinal);
        public readonly List<string> Warnings = new List<string>();
        public readonly SortedSet<string> Used = new SortedSet<string>(StringComparer.Ordinal);

        /// <param name="types">Placement types of the map; other entries are not imported.</param>
        public static ModelCatalog Load(string json, ICollection<string> types)
        {
            var c = new ModelCatalog(); var file = Json.Read<File_>(System.IO.File.ReadAllText(json));
            foreach (var e in file.Assets ?? new List<Entry>())
            {
                if (string.IsNullOrEmpty(e.Type) || string.IsNullOrEmpty(e.Path) || !types.Contains(e.Type)) continue;
                if (e.Qa == "failed") { c.Warnings.Add("Asset '" + e.Type + "' skipped: its own QA failed."); continue; }
                string asset = InProject(e.Path) ? e.Path : Copy(e.Path, c.Warnings);
                var go = asset == null ? null : AssetDatabase.LoadAssetAtPath<GameObject>(asset);
                if (go == null) { if (asset != null) c.Warnings.Add("Asset '" + e.Type + "' skipped: Unity cannot load " + Path.GetFileName(e.Path) + " as a model" + (Path.GetExtension(e.Path).ToLowerInvariant().StartsWith(".gl") ? " (glTF needs an importer package; use FBX)." : ".")); continue; }
                if (!c._byType.TryGetValue(e.Type, out var l)) c._byType[e.Type] = l = new List<KeyValuePair<Entry, GameObject>>();
                l.Add(new KeyValuePair<Entry, GameObject>(e, go));
            }
            return c;
        }

        private static bool InProject(string p) { return p.StartsWith("Assets/", StringComparison.Ordinal) || p.StartsWith("Packages/", StringComparison.Ordinal); }

        private static string Copy(string file, List<string> warnings)
        {
            if (!System.IO.File.Exists(file)) { warnings.Add("Asset file not found: " + file); return null; }
            Directory.CreateDirectory(ModelFolder);
            byte[] bytes = System.IO.File.ReadAllBytes(file);
            string target = ModelFolder + "/" + Path.GetFileNameWithoutExtension(file) + "_" + Hash.Sha256(bytes).Substring(0, 8) + Path.GetExtension(file);
            if (!System.IO.File.Exists(target)) { System.IO.File.WriteAllBytes(target, bytes); AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport); }
            return target;
        }

        /// <summary>An entry made for the map's art style wins over the first entry of that type.</summary>
        public GameObject Resolve(AssetRequest r, out float scale)
        {
            scale = 1;
            if (r.Type == null || !_byType.TryGetValue(r.Type, out var l)) return null;
            int i = Math.Max(0, l.FindIndex(k => k.Key.Styles != null && k.Key.Styles.Contains(r.ArtStyle)));
            Used.Add(r.Type); return l[i].Value;
        }
    }
}
