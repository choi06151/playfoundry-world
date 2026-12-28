using System.IO;
using UnityEditor;

namespace WorldStudio.UnityAdapter.EditorTools
{
    internal static class CorePipelineEditor
    {
        [InitializeOnLoadMethod]
        private static void Bind()
        {
            // The project may live inside a studio: use the nearest Profiles folder above it.
            for (var d = Directory.GetParent(UnityEngine.Application.dataPath); d != null && CorePipeline.ProfilesFolder == null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "Profiles", "Player"))) CorePipeline.ProfilesFolder = Path.Combine(d.FullName, "Profiles");
            CorePipeline.Bind();
        }
    }
}
