using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WorldStudio.UnityAdapter.EditorTools
{
    /// <summary>Creates and assigns a URP configuration. Only runs when asked: it changes project-wide settings.</summary>
    public static class ProjectSetup
    {
        public const string Folder = "Assets/WorldStudio.Settings";

        [MenuItem("World Studio/Set Up URP Project")]
        private static void Menu()
        {
            if (GraphicsSettings.defaultRenderPipeline != null) { EditorUtility.DisplayDialog("World Studio", "A render pipeline is already assigned: " + GraphicsSettings.defaultRenderPipeline.name + ". Nothing was changed.", "OK"); return; }
            if (EditorUtility.DisplayDialog("World Studio", "Creates a URP asset in " + Folder + ", assigns it to Graphics and all Quality levels and switches to linear colour space.", "Set up", "Cancel")) EnsureUrp();
        }

        /// <summary>-executeMethod entry.</summary>
        public static void Run()
        {
            try { Debug.Log("[World Studio] URP asset: " + EnsureUrp()); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        public static string EnsureUrp()
        {
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset) return AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline);
            if (GraphicsSettings.defaultRenderPipeline != null) throw new InvalidOperationException("The project uses another render pipeline: " + GraphicsSettings.defaultRenderPipeline.name);
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();

            // The renderer has to be an asset before the pipeline asset refers to it.
            var rd = ScriptableObject.CreateInstance<UniversalRendererData>();
            rd.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            AssetDatabase.CreateAsset(rd, Folder + "/WS_Renderer.asset");
            ResourceReloader.ReloadAllNullIn(rd, UniversalRenderPipelineAsset.packagePath);
            rd.renderingMode = RenderingMode.ForwardPlus; // rooms are merged meshes lit by many torches: no per-object light limit
            var ao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
            ao.name = "SSAO";
            AssetDatabase.AddObjectToAsset(ao, rd);
            var so = new SerializedObject(rd);
            long id; string guid;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ao, out guid, out id);
            var f = so.FindProperty("m_RendererFeatures"); f.arraySize = 1; f.GetArrayElementAtIndex(0).objectReferenceValue = ao;
            var m = so.FindProperty("m_RendererFeatureMap"); m.arraySize = 1; m.GetArrayElementAtIndex(0).longValue = id;
            so.ApplyModifiedPropertiesWithoutUndo();
            var sao = new SerializedObject(ao);
            Set(sao, "m_Settings.Intensity", 1.6f); Set(sao, "m_Settings.Radius", 0.35f); Set(sao, "m_Settings.DirectLightingStrength", 0.35f);
            sao.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rd);

            var urp = UniversalRenderPipelineAsset.Create(rd);
            AssetDatabase.CreateAsset(urp, Folder + "/WS_URP.asset");
            urp.shadowDistance = 90; urp.shadowCascadeCount = 4; urp.msaaSampleCount = 4; urp.supportsHDR = true;
            var us = new SerializedObject(urp);
            Set(us, "m_SoftShadowsSupported", true); Set(us, "m_AdditionalLightShadowsSupported", true); Set(us, "m_MainLightShadowmapResolution", 4096);
            us.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urp);

            GraphicsSettings.defaultRenderPipeline = urp;
            int keep = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = urp; }
            QualitySettings.SetQualityLevel(keep, false);
            PlayerSettings.colorSpace = ColorSpace.Linear;
            AssetDatabase.SaveAssets();
            return AssetDatabase.GetAssetPath(urp);
        }

        private static void Set(SerializedObject o, string path, object v)
        {
            var p = o.FindProperty(path);
            if (p == null) { Debug.LogWarning("[World Studio] URP setting not found: " + path); return; }
            if (v is bool) p.boolValue = (bool)v; else if (v is float) p.floatValue = (float)v; else p.intValue = (int)v;
        }
    }
}
