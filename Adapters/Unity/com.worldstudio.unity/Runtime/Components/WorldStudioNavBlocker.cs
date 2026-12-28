using UnityEngine;

namespace WorldStudio.UnityAdapter
{
    /// <summary>Marks space the NavMesh must not cover without needing a collider: the mesh of this object (water surfaces) or the listed boxes (water volumes).</summary>
    public sealed class WorldStudioNavBlocker : MonoBehaviour
    {
        /// <summary>Local boxes, centre and size in pairs. Empty = use the MeshFilter's mesh.</summary>
        [HideInInspector] public Vector3[] boxes;
    }
}
