using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldStudio.UnityAdapter
{
    /// <summary>Slot of a cube world, kept so that game code can move contents between slots.</summary>
    public sealed class WorldStudioCubeSlot : MonoBehaviour
    {
        public string slotId, biome;
        public int face, u, v;
        public int[] sockets;
        public string[] neighbors;
        public bool hasCoreGate;
    }
}
