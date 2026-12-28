using System.Diagnostics;
using Newtonsoft.Json.Linq;
using WorldStudio.Core;

namespace WorldStudio.Cli;

using Json = WorldStudio.Core.Json; // the schema package has a Json namespace

/// <summary>
/// File-based jobs: Workspace/Jobs/&lt;id&gt;/job.json. The worker is a detached process, so a job outlives the CLI call or MCP session that started it.
/// Finished candidates are checkpointed; resume skips them, retry starts over.
/// </summary>
public sealed class JobStore(Studio st)
{
    public static readonly string[] Kinds = ["generate", "graybox", "export_unity"];
    private string Dir(string id) { if (id == null || !System.Text.RegularExpressions.Regex.IsMatch(id, "^job_[a-z0-9_]+$")) throw new UserException($"'{id}' is not a job id."); return Path.Combine(st.Workspace, "Jobs", id); }
    private string FileOf(string id) => Path.Combine(Dir(id), "job.json");
    private void Save(JobRecord j) => Studio.WriteAtomic(FileOf(j.JobId), Json.Write(j));
    private static string Now => DateTime.UtcNow.ToString("O");

    /// <summary>Serialises state changes between processes.</summary>
    private T Locked<T>(string id, Func<T> f)
    {
        var p = Path.Combine(Dir(id), "lock"); if (!Directory.Exists(Dir(id))) throw new UserException($"Job '{id}' not found.");
        for (int i = 0; ; i++)
        {
            FileStream s; try { s = new FileStream(p, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); } catch (IOException) when (i < 200) { Thread.Sleep(25); continue; }
            using (s) return f();
        }
    }

    private JobRecord Raw(string id) { var f = FileOf(id); if (!File.Exists(f)) throw new UserException($"Job '{id}' not found."); for (int i = 0; ; i++) try { return Json.Read<JobRecord>(File.ReadAllText(f)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException && i < 40) { Thread.Sleep(25); } }

    public JobRecord Get(string id)
    {
        var j = Raw(id); if (j.Status is "running" or "queued" && Dead(j)) return Locked(id, () => { var k = Raw(id); if (k.Status is "running" or "queued" && Dead(k)) { k.Status = "interrupted"; k.FinishedAt = Now; k.Error = "The worker process is gone. Use resume to continue or retry to start over."; Save(k); } return k; }); return j;
    }

    private static bool Dead(JobRecord j)
    {
        if (j.Pid == 0) return DateTime.UtcNow - DateTime.Parse(j.StartedAt ?? j.CreatedAt, null, System.Globalization.DateTimeStyles.RoundtripKind) > TimeSpan.FromSeconds(60);
        try { using var p = Process.GetProcessById(j.Pid); return p.HasExited || p.StartTime.ToUniversalTime().ToString("O") != j.PidStartedAt; } catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return true; }
    }

    public List<JobRecord> List() { var d = Path.Combine(st.Workspace, "Jobs"); return Directory.Exists(d) ? Directory.GetDirectories(d).Where(x => File.Exists(Path.Combine(x, "job.json"))).Select(x => Get(Path.GetFileName(x))).OrderByDescending(j => j.CreatedAt, StringComparer.Ordinal).ToList() : []; }

    public JobRecord Submit(string kind, JObject request)
    {
        if (!Kinds.Contains(kind)) throw new UserException($"Unknown job kind '{kind}'. Options: {string.Join(", ", Kinds)}");
        var id = $"job_{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid().ToString("N")[..6]}"; Directory.CreateDirectory(Dir(id));
        var j = new JobRecord { JobId = id, Kind = kind, CreatedAt = Now, Request = request, Attempt = 1 }; Save(j); Spawn(id); return j;
    }

    public JobRecord Cancel(string id) => Locked(id, () =>
    {
        var j = Raw(id); if (j.Status is "succeeded" or "failed" or "cancelled") return j; File.WriteAllText(Path.Combine(Dir(id), "cancel"), Now);
        if (j.Status == "interrupted" || Dead(j)) { j.Status = "cancelled"; j.FinishedAt = Now; Save(j); } return j;
    });

    /// <summary>keep = resume: finished candidates are reused.</summary>
    public JobRecord Restart(string id, bool keep)
    {
        Get(id); var max = int.Parse(st.Setting("jobs.max_attempts", "5"));
        var r = Locked(id, () =>
        {
            var j = Raw(id); if (j.Status is "running" or "queued") throw new UserException($"Job is {j.Status}; cancel it first."); if (j.Status == "succeeded" && keep) throw new UserException("Job already succeeded; nothing to resume.");
            if (j.Attempt >= max) throw new UserException($"Attempt limit ({max}) reached. Submit a new job or raise jobs.max_attempts.");
            File.Delete(Path.Combine(Dir(id), "cancel")); if (!keep) File.Delete(Path.Combine(Dir(id), "candidates.jsonl"));
            j.Status = "queued"; j.Attempt++; j.Error = null; j.Result = null; j.Pid = 0; j.PidStartedAt = null; j.StartedAt = Now; j.FinishedAt = null; j.Progress = 0; j.Stage = null; Save(j); return j;
        });
        Spawn(id); return r;
    }

    private void Spawn(string id)
    {
        var exe = Environment.ProcessPath; var dll = Path.Combine(AppContext.BaseDirectory, "worldstudio.dll"); bool host = Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase); if (!host && !Path.GetFileNameWithoutExtension(exe).Equals("worldstudio", StringComparison.OrdinalIgnoreCase)) { exe = "dotnet"; host = true; }
        // shell execute on Windows: the worker must not inherit our pipes, or the caller would wait for it
        var i = new ProcessStartInfo(exe) { UseShellExecute = OperatingSystem.IsWindows(), WindowStyle = ProcessWindowStyle.Hidden, CreateNoWindow = true, WorkingDirectory = st.Root };
        if (!OperatingSystem.IsWindows()) { i.RedirectStandardInput = i.RedirectStandardOutput = i.RedirectStandardError = true; }
        if (host) i.ArgumentList.Add(dll); foreach (var a in new[] { "job-worker", id, "--root", st.Root }) i.ArgumentList.Add(a);
        using var p = Process.Start(i);
    }

    /// <summary>Runs in the worker process.</summary>
    public int Work(string id)
    {
        Console.SetOut(TextWriter.Null); Console.SetError(TextWriter.Null); var me = Process.GetCurrentProcess(); var dir = Dir(id);
        var j = Locked(id, () => { var k = Raw(id); if (k.Status != "queued") return null; k.Status = "running"; k.Pid = me.Id; k.PidStartedAt = me.StartTime.ToUniversalTime().ToString("O"); k.StartedAt = Now; Save(k); return k; }); if (j == null) return 1;
        using var cts = new CancellationTokenSource(); var cancel = Path.Combine(dir, "cancel"); using var poll = new Timer(_ => { if (File.Exists(cancel)) try { cts.Cancel(); } catch (ObjectDisposedException) { } }, null, 0, 250);
        var last = Stopwatch.StartNew(); void Progress(string stage, double p) { lock (cts) { if (j.Status != "running" || (stage == j.Stage && last.ElapsedMilliseconds < 300 && p < 1)) return; j.Stage = stage; j.Progress = Math.Round(p, 3); last.Restart(); Save(j); } }
        void End(string status, string error, JObject result) { lock (cts) Locked(id, () => { j.Status = status; j.Error = error; j.Result = result; j.FinishedAt = Now; if (status == "succeeded") j.Progress = 1; Save(j); return 0; }); st.Log("job", $"{id} {status} {error}"); Adapters.Publish(st, new JObject { ["event"] = "job_finished", ["job_id"] = id, ["status"] = status, ["result"] = result }); }
        try
        {
            var api = new StudioApi(st); JObject res;
            if (j.Kind == "export_unity") res = JObject.Parse(Json.WriteCompact(new UnityExport(st).Run((string)j.Request["input"], (bool?)j.Request["overwrite"] ?? false, Progress, cts.Token)));
            else
            {
                var spec = SpecLoader.FromJson(st, j.Request["spec"].ToString()); var ck = Path.Combine(dir, "candidates.jsonl"); var prior = ReadCheckpoint(ck, StudioPipeline.SpecHash(spec));
                if (j.Kind == "graybox") res = api.Summary(api.Graybox(spec, id, Progress, cts.Token));
                else { var head = StudioPipeline.SpecHash(spec) + " "; res = api.Summary(api.Generate(spec, id, Progress, cts.Token, prior, c => File.AppendAllText(ck, head + Json.WriteCompact(c) + "\n"))); res["resumed_candidates"] = prior.Count; }
            }
            End("succeeded", null, res); return 0;
        }
        catch (OperationCanceledException) { End("cancelled", null, null); return 3; }
        catch (Exception e) { st.Log("job", $"{id} {e}"); End("failed", e is UserException or SpecException or GenerationException ? e.Message : e.GetType().Name + ": " + e.Message, null); return 1; }
    }

    private static List<CandidateSummary> ReadCheckpoint(string f, string hash)
    {
        var l = new List<CandidateSummary>(); if (!File.Exists(f)) return l;
        foreach (var line in File.ReadAllLines(f)) if (line.StartsWith(hash + " ")) try { l.Add(Json.Read<CandidateSummary>(line[(hash.Length + 1)..])); } catch (Newtonsoft.Json.JsonException) { } // a torn last line
        return l;
    }
}
