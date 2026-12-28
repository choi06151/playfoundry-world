using System.Diagnostics;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using WorldStudio.Core;

namespace WorldStudio.Cli;

using Json = WorldStudio.Core.Json; // the schema package has a Json namespace

/// <summary>Runs the Unity adapter in batch mode. Only starts and stops its own Unity process.</summary>
public sealed class UnityExport(Studio st)
{
    public string Project => st.Resolve(st.Setting("unity.project", "UnityTestProject"));

    public string Editor()
    {
        var set = st.Setting("unity.editor"); if (!string.IsNullOrEmpty(set)) return File.Exists(set) ? set : null;
        var pv = Path.Combine(Project, "ProjectSettings", "ProjectVersion.txt"); var want = File.Exists(pv) ? Regex.Match(File.ReadAllText(pv), @"m_EditorVersion:\s*(\S+)").Groups[1].Value : null;
        var hubs = new List<string>(); if (OperatingSystem.IsWindows()) { hubs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Unity", "Hub", "Editor")); } else if (OperatingSystem.IsMacOS()) hubs.Add("/Applications/Unity/Hub/Editor"); else hubs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Unity", "Hub", "Editor"));
        string Exe(string v) => OperatingSystem.IsWindows() ? Path.Combine(v, "Editor", "Unity.exe") : OperatingSystem.IsMacOS() ? Path.Combine(v, "Unity.app/Contents/MacOS/Unity") : Path.Combine(v, "Editor", "Unity");
        var all = hubs.Where(Directory.Exists).SelectMany(Directory.GetDirectories).Where(v => File.Exists(Exe(v))).ToList();
        return all.Where(v => Path.GetFileName(v) == want).Select(Exe).FirstOrDefault() ?? all.Where(v => Path.GetFileName(v).StartsWith("6000.")).OrderByDescending(v => v, StringComparer.Ordinal).Select(Exe).FirstOrDefault();
    }

    public bool ProjectOpen()
    {
        var f = Path.Combine(Project, "Temp", "UnityLockfile"); if (!File.Exists(f)) return false;
        try { using var s = new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None); return false; } catch (IOException) { return true; } catch (UnauthorizedAccessException) { return true; }
    }

    public JObject Batch(string method, string[] args, string result, Action<string, double> progress, CancellationToken cancel)
    {
        var exe = Editor() ?? throw new UserException("Unity 6 editor not found. Set unity.editor in worldstudio.local.json."); if (!Directory.Exists(Path.Combine(Project, "Assets"))) throw new UserException($"Unity project not found: {Project}. Set unity.project.");
        if (ProjectOpen()) throw new UserException($"{Project} is open in a Unity editor. Close it, or use the World Studio window inside that editor.");
        var log = Path.Combine(st.Logs, $"unity-{DateTime.UtcNow:yyyyMMddHHmmss}.log"); Directory.CreateDirectory(st.Logs); Directory.CreateDirectory(Path.GetDirectoryName(result)); File.Delete(result);
        var i = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var a in new[] { "-batchmode", "-projectPath", Project, "-executeMethod", "WorldStudio.UnityAdapter.EditorTools." + method, "-logFile", log, "-worldstudioResult", result }.Concat(args)) i.ArgumentList.Add(a);
        progress?.Invoke("unity", 0.1); using var p = Process.Start(i); p.OutputDataReceived += (_, _) => { }; p.ErrorDataReceived += (_, _) => { }; p.BeginOutputReadLine(); p.BeginErrorReadLine();
        var limit = TimeSpan.FromMinutes(double.Parse(st.Setting("unity.timeout_minutes", "20"), System.Globalization.CultureInfo.InvariantCulture)); var sw = Stopwatch.StartNew();
        while (!p.WaitForExit(500)) { if (cancel.IsCancellationRequested || sw.Elapsed > limit) { p.Kill(true); p.WaitForExit(); cancel.ThrowIfCancellationRequested(); throw new UserException($"Unity did not finish within {limit.TotalMinutes:0} minutes. Log: {st.Rel(log)}"); } }
        if (!File.Exists(result)) { var tail = File.Exists(log) ? string.Join("\n", File.ReadLines(log).Where(l => l.Contains("error CS") || l.Contains("Exception") || l.Contains("Aborting") || l.Contains("license", StringComparison.OrdinalIgnoreCase)).TakeLast(8)) : ""; throw new UserException($"Unity exited with code {p.ExitCode} without a result. Log: {st.Rel(log)}\n{tail}"); }
        var o = Json.Parse(File.ReadAllText(result)); o["log"] = st.Rel(log); o["total_seconds"] = Math.Round(sw.Elapsed.TotalSeconds, 1); return o;
    }

    public JObject Run(string input, bool overwrite, Action<string, double> progress = null, CancellationToken cancel = default)
    {
        var l = ArtifactStore.Load(st, input); var tmp = Path.Combine(st.Workspace, "Export", Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(tmp);
        var name = ArtifactStore.SafeName(l.Map.LevelName); var package = Path.Combine(tmp, name + ".unitypackage"); var shots = Path.Combine(tmp, "shots"); var args = new List<string> { "-worldstudioMap", l.MapPath, "-worldstudioPackage", package, "-worldstudioShots", shots }; if (overwrite) args.Add("-worldstudioOverwrite");
        var catalog = l.Spec == null ? null : Assets.Load(st, l.Spec);
        if (catalog?.Assets.Count > 0)
        {
            // relative paths mean: relative to the catalogue file, or to the studio
            var given = l.Spec.Environment.AssetCatalog; var home = string.IsNullOrEmpty(given) ? st.Root : Directory.Exists(st.Resolve(given)) ? st.Resolve(given) : Path.GetDirectoryName(st.Resolve(given));
            foreach (var a in catalog.Assets) if (!Path.IsPathFullyQualified(a.Path) && !a.Path.StartsWith("Assets/") && !a.Path.StartsWith("Packages/")) a.Path = File.Exists(Path.Combine(home, a.Path)) ? Path.GetFullPath(Path.Combine(home, a.Path)) : st.Resolve(a.Path);
            var cf = Path.Combine(tmp, "asset_catalog.json"); File.WriteAllText(cf, Json.Write(catalog)); args.AddRange(["-worldstudioCatalog", cf]);
        }
        try
        {
            var r = Batch("BatchExport.Run", args.ToArray(), Path.Combine(tmp, "result.json"), progress, cancel); r["unity_project"] = st.Rel(Project);
            if (l.Folder != null)
            {
                Studio.WriteAtomic(Path.Combine(l.Folder, "QA", "engine_report.json"), r.ToString());
                if (File.Exists(package)) { Directory.CreateDirectory(Path.Combine(l.Folder, "Scenes")); File.Copy(package, Path.Combine(l.Folder, "Scenes", name + ".unitypackage"), true); r["package"] = st.Rel(Path.Combine(l.Folder, "Scenes", name + ".unitypackage")); }
                var made = Path.Combine(Project, ((string)r["folder"] ?? "").Replace('/', Path.DirectorySeparatorChar), "Prefabs");
                if (r["folder"] != null && Directory.Exists(made))
                {
                    // the prefabs themselves need Unity's meta files, so they travel inside the package
                    var used = l.Map.Placements.GroupBy(p => p.Kind == p.Type ? p.Type : p.Kind + "_" + p.Type).ToDictionary(g => g.Key, g => g.Count());
                    var list = new JArray(Directory.GetFiles(made, "*.prefab").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.Ordinal).Select(n => new JObject { ["name"] = n, ["asset_path"] = r["folder"] + "/Prefabs/" + n + ".prefab", ["placements"] = used.TryGetValue(n, out var c) ? c : 0 }));
                    Studio.WriteAtomic(Path.Combine(l.Folder, "Prefabs", "index.json"), new JObject { ["package"] = "Scenes/" + name + ".unitypackage", ["prefabs"] = list }.ToString());
                }
                if (Directory.Exists(shots)) { var d = Path.Combine(l.Folder, "Preview", "Unity"); Directory.CreateDirectory(d); foreach (var f in Directory.GetFiles(shots, "*.png")) File.Copy(f, Path.Combine(d, Path.GetFileName(f)), true); r["screenshots"] = new JArray(Directory.GetFiles(d, "*.png").Select(st.Rel)); }
                if (l.Artifact != null) { l.Artifact.Version++; l.Artifact.UpdatedAt = DateTime.UtcNow.ToString("O"); ArtifactStore.Seal(l.Folder, l.Artifact); }
            }
            if ((bool?)r["success"] != true) throw new UserException("Unity export failed: " + r["error"] + ". Log: " + r["log"]); progress?.Invoke("unity", 1); return r;
        }
        finally { try { Directory.Delete(tmp, true); } catch (IOException) { } }
    }
}
