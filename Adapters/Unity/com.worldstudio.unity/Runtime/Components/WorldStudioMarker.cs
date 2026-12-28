using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldStudio.UnityAdapter
{
    [Serializable]
    public struct NamedValue { public string name; public double value; }

    /// <summary>Gameplay data of one placement. Game code reads this to spawn its own actors.</summary>
    public sealed class WorldStudioMarker : MonoBehaviour
    {
        public string id, kind, type, room, reference, notes;
        public float radius, height;
        public bool blocks;
        public List<NamedValue> parameters = new List<NamedValue>();

        public double Get(string name, double fallback = 0)
        {
            foreach (var p in parameters) if (p.name == name) return p.value;
            return fallback;
        }
    }
}
