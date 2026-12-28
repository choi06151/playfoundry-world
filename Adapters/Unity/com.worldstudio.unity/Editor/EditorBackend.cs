using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;

namespace WorldStudio.UnityAdapter.EditorTools
{
    /// <summary>Saves everything the builder creates as assets and prefabs below one folder.</summary>
    public sealed class EditorBackend : IBuildBackend
    {
        private readonly string _root;
        private readonly Dictionary<string, WorldStudioAssetContainer> _containers = new Dictionary<string, WorldStudioAssetContainer>();
        private VolumeProfile _profile;
        public int Assets { get; private set; }

        public EditorBackend(string root) { _root = root; }

        public static string Safe(string s)
        {
            var c = (s ?? "unnamed").ToCharArray();
            for (int i = 0; i < c.Length; i++) if (!(char.IsLetterOrDigit(c[i]) || c[i] == '_' || c[i] == '-')) c[i] = '_';
            string r = new string(c).Trim('_');
            return r.Length == 0 ? "unnamed" : r.Length > 48 ? r.Substring(0, 48) : r;
        }

        private string Folder(string sub) { string p = _root + "/" + sub; Directory.CreateDirectory(p); return p; }

        private WorldStudioAssetContainer Container(string folder, string name)
        {
            WorldStudioAssetContainer c;
            if (_containers.TryGetValue(name, out c)) return c;
            c = ScriptableObject.CreateInstance<WorldStudioAssetContainer>();
            AssetDatabase.CreateAsset(c, Folder(folder) + "/" + name + ".asset");
            return _containers[name] = c;
        }

        public void Own(Object asset, string folder, string name)
        {
            asset.name = name; Assets++;
            if (asset is Mesh) { AssetDatabase.AddObjectToAsset(asset, Container("Meshes", "Meshes")); return; }
            if (asset is Sprite || asset is TileBase || (asset is Texture2D && name.StartsWith("tex_"))) { AssetDatabase.AddObjectToAsset(asset, Container("Materials", "Tiles")); return; }
            if (asset is VolumeComponent) { asset.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy; AssetDatabase.AddObjectToAsset(asset, _profile); return; }
            if (asset is VolumeProfile) _profile = (VolumeProfile)asset;
            string ext = asset is Material ? ".mat" : asset is TerrainLayer ? ".terrainlayer" : ".asset";
            AssetDatabase.CreateAsset(asset, AssetDatabase.GenerateUniqueAssetPath(Folder(folder) + "/" + Safe(name) + ext));
        }

        public GameObject MakeTemplate(GameObject source, string name, Transform root)
        {
            string path = AssetDatabase.GenerateUniqueAssetPath(Folder("Prefabs") + "/" + Safe(name) + ".prefab");
            var p = PrefabUtility.SaveAsPrefabAsset(source, path);
            Object.DestroyImmediate(source);
            if (p == null) throw new System.InvalidOperationException("Could not save prefab " + path);
            Assets++;
            return p;
        }

        public GameObject Spawn(GameObject template, Transform parent)
        {
            return PrefabUtility.IsPartOfPrefabAsset(template) ? (GameObject)PrefabUtility.InstantiatePrefab(template, parent) : Object.Instantiate(template, parent, false);
        }

        public void Finished(GameObject instance)
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(instance)) return;
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
        }
    }
}
