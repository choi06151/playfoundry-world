using System.Text;
using Newtonsoft.Json.Linq;
using WorldStudio.Core;

namespace WorldStudio.Cli;

using Json = WorldStudio.Core.Json; // the schema package has a Json namespace

/// <summary>User-correctable problem: printed without a stack trace, exit code 2.</summary>
public sealed class UserException(string message) : Exception(message);

/// <summary>Paths and settings. Nothing is hard-coded: root is discovered, everything else comes from worldstudio.json, worldstudio.local.json or WORLDSTUDIO_* variables.</summary>
public sealed class Studio
{
    public string Root { get; }
    public JObject Config { get; }
    public string Workspace => Dir("workspace", "Workspace");
    public string Output => Dir("output", "Output");
    public string Logs => Dir("logs", "Logs");
    public string Profiles => Dir("profiles", "Profiles");
    public string Templates => Dir("templates", "Templates");
    public string Schemas => Dir("schemas", "Schemas");
    private static readonly object LogLock = new();

    private Studio(string root)
    {
        Root = root;
        Config = new JObject();
        foreach (var name in new[] { "worldstudio.json", "worldstudio.local.json" })
        {
            var f = Path.Combine(root, name);
            if (File.Exists(f)) Config.Merge(Json.Parse(File.ReadAllText(f)), new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
        }
    }

    public static Studio Open(string explicitRoot = null)
    {
        var r = explicitRoot ?? Environment.GetEnvironmentVariable("WORLDSTUDIO_HOME");
        if (r != null) return Directory.Exists(r) ? new Studio(Path.GetFullPath(r)) : throw new UserException($"Studio root '{r}' does not exist.");
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "STUDIO_MANIFEST.json"))) return new Studio(d.FullName);
        throw new UserException("Studio root not found. Run inside the studio folder or set WORLDSTUDIO_HOME.");
    }

    public string Setting(string path, string fallback = null)
    {
        var env = Environment.GetEnvironmentVariable("WORLDSTUDIO_" + path.Replace('.', '_').ToUpperInvariant());
        if (!string.IsNullOrEmpty(env)) return env;
        var t = Config.SelectToken(path);
        return t == null || t.Type == JTokenType.Null ? fallback : t.ToString();
    }

    private string Dir(string key, string def) => Resolve(Setting("paths." + key, def));
    public string Resolve(string p) => Path.GetFullPath(Path.IsPathRooted(p) ? p : Path.Combine(Root, p));
    /// <summary>Path relative to the studio root with forward slashes when inside it, so manifests can be moved.</summary>
    public string Rel(string p) { var r = Path.GetRelativePath(Root, p); return (r.StartsWith("..") ? p : r).Replace('\\', '/'); }

    public void Log(string source, string message)
    {
        Directory.CreateDirectory(Logs);
        lock (LogLock) File.AppendAllText(Path.Combine(Logs, $"worldstudio-{DateTime.UtcNow:yyyyMMdd}.log"), $"{DateTime.UtcNow:O} [{source}] {message}\n");
    }

    public static void WriteAtomic(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        var tmp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        for (int i = 0; ; i++)
            try { File.Move(tmp, path, true); return; }
            catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && i < 20) { Thread.Sleep(25); } // a reader may hold the file briefly
    }

    public static string ReadText(string path)
    {
        if (!File.Exists(path)) throw new UserException($"File not found: {path}");
        return File.ReadAllText(path);
    }
}
