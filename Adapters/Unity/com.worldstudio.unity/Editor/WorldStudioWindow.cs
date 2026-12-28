using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter.EditorTools
{
    public sealed class WorldStudioWindow : EditorWindow
    {
        [SerializeField] private string _file, _spec, _scene, _report, _message;
        [SerializeField] private long _seed = -1;
        [SerializeField] private WorldStudioAssetCatalog _catalog;
        [SerializeField] private Vector2 _scroll;
        [SerializeField] private MessageType _level = MessageType.None;
        private JObject _params; private MapData _map; private Texture2D _preview;

        [MenuItem("Window/World Studio")]
        public static void Open() { GetWindow<WorldStudioWindow>("World Studio").minSize = new Vector2(360, 480); }

        private void OnDisable() { if (_preview != null) DestroyImmediate(_preview); }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Spec or map", string.IsNullOrEmpty(_file) ? "(none)" : Path.GetFileName(_file));
                if (GUILayout.Button("Choose...", GUILayout.Width(80))) { string f = EditorUtility.OpenFilePanel("Level spec or map", string.IsNullOrEmpty(_file) ? "" : Path.GetDirectoryName(_file), "json"); if (f.Length > 0) Guard(() => Load(f)); }
            }
            if (_params == null && !string.IsNullOrEmpty(_spec)) Guard(() => _params = Json.Parse(_spec));
            if (_params != null) Parameters();
            _catalog = (WorldStudioAssetCatalog)EditorGUILayout.ObjectField("Asset catalog", _catalog, typeof(WorldStudioAssetCatalog), false);

            using (new EditorGUI.DisabledScope(_params == null || WorldStudioHooks.Generate == null))
                if (GUILayout.Button("Generate", GUILayout.Height(28))) Guard(Generate);
            if (_params != null && WorldStudioHooks.Generate == null) EditorGUILayout.HelpBox("No generator is bound (WorldStudioHooks.Generate). Finished maps can still be built.", MessageType.Info);

            if (_map != null)
            {
                EditorGUILayout.LabelField(_map.LevelName + "  ·  " + _map.MapType + "  ·  seed " + _map.Seed, EditorStyles.boldLabel);
                if (_preview != null) { Rect r = GUILayoutUtility.GetAspectRect(1, GUILayout.MaxWidth(512)); GUI.DrawTexture(r, _preview, ScaleMode.ScaleToFit); }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Build Scene")) Guard(BuildScene);
                    using (new EditorGUI.DisabledScope(WorldStudioHooks.Validate == null)) if (GUILayout.Button("Validate")) Guard(Validate);
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(_scene) || !File.Exists(_scene))) if (GUILayout.Button("Open Scene") && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(_scene);
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(_report) || !File.Exists(_report))) if (GUILayout.Button("Open QA Report")) EditorUtility.OpenWithDefaultApp(_report);
            }
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, _level);
            EditorGUILayout.EndScrollView();
        }

        private void Parameters()
        {
            _seed = EditorGUILayout.LongField(new GUIContent("Seed", "Below zero = the seed in the spec"), _seed);
            Text("level_name", "Name"); Text("theme", "Theme"); Text("art_style", "Art style");
            Number("layout", "room_count", "Rooms", true, 1, 200); Number("layout", "branch_count", "Branches", true, 0, 50); Number("layout", "loop_count", "Loops", true, 0, 50);
            Number("gameplay", "difficulty", "Difficulty", false, 0, 1); Number("environment", "prop_density", "Prop density", false, 0, 3);
        }
        private void Text(string key, string label) { string v = (string)_params[key] ?? "", n = EditorGUILayout.DelayedTextField(label, v); if (n != v) { _params[key] = n; _spec = _params.ToString(); } }
        private void Number(string group, string key, string label, bool whole, double min, double max)
        {
            var g = _params[group] as JObject; var t = g != null ? g[key] : null;
            if (t == null) return; // only what the spec states; the generator's defaults stay its own
            double v = (double)t, n = Num.Clamp(whole ? EditorGUILayout.DelayedIntField(label, (int)v) : EditorGUILayout.DelayedDoubleField(label, v), min, max);
            if (n != v) { g[key] = whole ? (JToken)(int)n : n; _spec = _params.ToString(); }
        }

        private void Load(string file)
        {
            string text = File.ReadAllText(file); var j = Json.Parse(text);
            _file = file; _message = null; _report = null;
            if ((string)j["format"] == "worldstudio.map") { _spec = null; _params = null; Use(BatchEntry.LoadMap(file)); }
            else { _spec = text; _params = j; _seed = -1; _map = null; }
        }

        private void Use(MapData m) { _map = m; if (_preview != null) DestroyImmediate(_preview); _preview = MapPreview.Render(m); }
        private void Generate() { Use(WorldStudioHooks.GenerateOrThrow(_spec, _seed)); Say("Generated " + _map.ContentHash().Substring(0, 12) + ".", MessageType.Info); }
        private void BuildScene()
        {
            var r = MapSceneExporter.Export(_map, new ExportOptions { Assets = _catalog });
            _scene = r.ScenePath;
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<SceneAsset>(_scene));
            Say("Saved " + _scene + (r.Level.Warnings.Count > 0 ? "\n" + string.Join("\n", r.Level.Warnings) : ""), r.Level.Warnings.Count > 0 ? MessageType.Warning : MessageType.Info);
        }
        private void Validate()
        {
            Directory.CreateDirectory("Library/WorldStudio");
            _report = Path.GetFullPath("Library/WorldStudio/qa_" + _map.ContentHash().Substring(0, 12) + ".json");
            File.WriteAllText(_report, WorldStudioHooks.Validate(_map));
            Say("QA report written.", MessageType.Info);
        }
        private void Say(string s, MessageType t) { _message = s; _level = t; }
        private void Guard(Action a) { try { a(); } catch (OperationCanceledException e) { Say(e.Message, MessageType.Warning); } catch (Exception e) { Debug.LogException(e); Say(e.Message, MessageType.Error); } }
    }
}
