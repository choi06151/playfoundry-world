using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldStudio.UnityAdapter
{
    /// <summary>Facts about a built level. On the root object.</summary>
    public sealed class WorldStudioLevelInfo : MonoBehaviour
    {
        public string levelName, mapType, theme, artStyle, generatorId, generatorVersion, contentHash;
        public long seed;
        public Vector3 spawn, goal;
        public Bounds bounds;
        /// <summary>The map this level was built from (set by the exporter).</summary>
        public TextAsset map;
    }
}
