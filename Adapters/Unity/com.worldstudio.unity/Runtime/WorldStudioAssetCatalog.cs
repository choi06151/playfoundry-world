using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldStudio.UnityAdapter
{
    /// <summary>Maps placement types to the project's own prefabs. Anything not listed uses the built-in primitives.</summary>
    [CreateAssetMenu(menuName = "World Studio/Asset Catalog", fileName = "AssetCatalog")]
    public sealed class WorldStudioAssetCatalog : ScriptableObject, IAssetResolver
    {
        [Serializable]
        public struct Entry
        {
            [Tooltip("Placement kind, e.g. enemy, prop, vegetation. Empty = any.")] public string kind;
            [Tooltip("Placement type, e.g. tree_oak. A trailing * matches a prefix. Empty = any type of this kind.")] public string type;
            public GameObject prefab;
            [Tooltip("0 = 1")] public float scale;
        }
        public List<Entry> entries = new List<Entry>();

        /// <summary>Most specific entry wins: exact type, then longest prefix, then kind only. Ties: first in the list.</summary>
        public GameObject Resolve(AssetRequest r, out float scale)
        {
            int best = -1, score = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e.prefab == null || (!string.IsNullOrEmpty(e.kind) && e.kind != r.Kind)) continue;
                int s;
                if (string.IsNullOrEmpty(e.type)) s = string.IsNullOrEmpty(e.kind) ? 0 : 1;
                else if (e.type == r.Type) s = 10000;
                else if (e.type.EndsWith("*") && (r.Type ?? "").StartsWith(e.type.Substring(0, e.type.Length - 1), StringComparison.Ordinal)) s = 10 + e.type.Length;
                else continue;
                if (s > score) { score = s; best = i; }
            }
            scale = best < 0 ? 1 : entries[best].scale;
            return best < 0 ? null : entries[best].prefab;
        }
    }
}
