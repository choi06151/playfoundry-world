using System.Diagnostics;
using System.Runtime.InteropServices;
using Newtonsoft.Json.Linq;
using WorldStudio.Core;

namespace WorldStudio.Cli;

public static class Doctor
{
    public static JObject Run(Studio st)
    {
        var checks = new JArray(); void Add(string id, string status, string msg) => checks.Add(new JObject { ["id"] = id, ["status"] = status, ["message"] = msg });
        Add("runtime", "ok", $"{RuntimeInformation.FrameworkDescription}, {RuntimeInformation.OSDescription}, {Environment.ProcessorCount} threads");
        Add("generators", "ok", string.Join(", ", Generators.List().Select(g => g.Id)));
        try { var spec = SpecLoader.Resolve(st, new LevelSpec { LevelName = "doctor", Layout = { RoomCount = 6, ShopCount = 0, SecretRoomCount = 0, LockCount = 0 }, Generation = { CandidateCount = 1, TopK = 1 } }); var r = StudioPipeline.Run(spec); Add("self_test", r.Map != null ? "ok" : "fail", r.Message); } catch (Exception e) { Add("self_test", "fail", e.Message); }
        foreach (var s in SchemaTools.All) { var f = Path.Combine(st.Schemas, s.file + ".schema.json"); if (!File.Exists(f) || File.ReadAllText(f).Replace("\r\n", "\n") != SchemaTools.Generate(s.file)) Add("schema." + s.file, "warn", "file is missing or outdated: run 'worldstudio schemas --write'"); }
        foreach (var (id, dir) in new[] { ("output", st.Output), ("workspace", st.Workspace) }) try { Directory.CreateDirectory(dir); var t = Path.Combine(dir, ".write_test"); File.WriteAllText(t, ""); File.Delete(t); var free = new DriveInfo(Path.GetPathRoot(dir)).AvailableFreeSpace / 1e9; Add(id, free < 2 ? "warn" : "ok", $"{st.Rel(dir)}, {free:0.0} GB free"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Add(id, "fail", e.Message); }
        var u = new UnityExport(st); var exe = u.Editor(); Add("unity", exe != null ? "ok" : "optional", exe ?? "Unity 6 not found; everything except 'export --engine unity' works"); if (exe != null) Add("unity_project", Directory.Exists(Path.Combine(u.Project, "Assets")) ? u.ProjectOpen() ? "warn" : "ok" : "warn", st.Rel(u.Project) + (u.ProjectOpen() ? " is open in an editor: batch export is blocked" : ""));
        var bl = Tool(st, "blender", "blender", OperatingSystem.IsWindows() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Blender Foundation") : null, "blender.exe"); Add("blender", bl != null ? "ok" : "optional", bl ?? "not found; only the modular kit generator needs it");
        var ue = Tool(st, "unreal", "UnrealEditor-Cmd", OperatingSystem.IsWindows() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Epic Games") : null, "UnrealEditor-Cmd.exe"); Add("unreal", ue != null ? "ok" : "optional", ue ?? "not found; only the Unreal importer needs it");
        var cl = Tool(st, "claude", "claude", null, null); Add("claude", cl != null ? "ok" : "optional", cl ?? "not found; only 'agents run --runner claude' needs it");
        var a = Adapters.AssetSource(st); if (a == null) Add("adapter.art_studio", "optional", "not configured; built-in primitives are used"); else { var p = a.Probe(); Add("adapter.art_studio", p.ok ? "ok" : "warn", p.message); }
        var re = Adapters.Research(st); if (re == null) Add("adapter.research_lab", "optional", "not configured; profiles in Profiles/Player are used"); else { var p = re.Probe(); Add("adapter.research_lab", p.ok ? "ok" : "warn", p.message); }
        return new JObject { ["ok"] = !checks.Any(c => (string)c["status"] == "fail"), ["root"] = st.Root, ["version"] = StudioPipeline.Version, ["checks"] = checks };
    }

    /// <summary>Config, then PATH, then the vendor's install folder.</summary>
    public static string Tool(Studio st, string key, string cmd, string vendorDir, string file)
    {
        var s = st.Setting("tools." + key); if (!string.IsNullOrEmpty(s)) return File.Exists(s) ? s : null;
        foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)) foreach (var n in new[] { cmd, cmd + ".exe" }) try { var f = Path.Combine(d, n); if (d != "" && File.Exists(f)) return f; } catch (ArgumentException) { }
        if (vendorDir != null && Directory.Exists(vendorDir)) return Directory.EnumerateFiles(vendorDir, file, new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 5, IgnoreInaccessible = true }).OrderByDescending(f => f, StringComparer.Ordinal).FirstOrDefault(); return null;
    }

    public static (int code, string output) Exec(string exe, IEnumerable<string> args, TimeSpan limit)
    {
        var i = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true }; foreach (var a in args) i.ArgumentList.Add(a); using var p = Process.Start(i); var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(limit)) { p.Kill(true); throw new UserException($"{Path.GetFileName(exe)} did not finish within {limit.TotalMinutes:0} minutes."); } return (p.ExitCode, o.Result + e.Result);
    }
}
