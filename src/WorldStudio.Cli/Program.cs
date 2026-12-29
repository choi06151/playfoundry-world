using System.Text;
using Newtonsoft.Json.Linq;
using WorldStudio.Cli;
using WorldStudio.Core;

Console.OutputEncoding = new UTF8Encoding(false);
return await Cli.Main(args);

namespace WorldStudio.Cli
{
    using Json = WorldStudio.Core.Json;

    internal sealed class Args
    {
        public string Command; public readonly List<string> Rest = []; public readonly Dictionary<string, string> Opt = new();
        private static readonly HashSet<string> Flags = ["json", "write", "overwrite", "detach", "resume", "submit", "no-playtest", "help"];
        public static Args Parse(string[] a)
        {
            var r = new Args();
            for (int i = 0; i < a.Length; i++)
                if (a[i].StartsWith("--")) { var k = a[i][2..]; string v = null; int eq = k.IndexOf('='); if (eq > 0) { v = k[(eq + 1)..]; k = k[..eq]; } else if (!Flags.Contains(k)) { if (i + 1 >= a.Length) throw new UserException($"--{k} needs a value"); v = a[++i]; } r.Opt[k] = v ?? "true"; }
                else if (r.Command == null) r.Command = a[i]; else r.Rest.Add(a[i]);
            return r;
        }
        public bool Has(string k) => Opt.ContainsKey(k);
        public string Get(string k, string d = null) => Opt.GetValueOrDefault(k, d);
        public string Need(string k) => Opt.TryGetValue(k, out var v) ? v : Rest.Count > 0 && k is "input" or "id" && Rest.Count > 0 ? Rest[^1] : throw new UserException($"'{Command}' needs --{k}");
        public void Allow(params string[] keys) { foreach (var k in Opt.Keys) if (!keys.Contains(k) && k is not ("json" or "root" or "help")) throw new UserException($"Unknown option --{k} for '{Command}'. Options: {string.Join(", ", keys.Select(x => "--" + x))}"); }
        public long? Long(string k) => Has(k) ? long.TryParse(Opt[k], out var v) ? v : throw new UserException($"--{k} must be a whole number") : null;
    }

    public static class Cli
    {
        private const string Help = """
            worldstudio <command> [options]      (--json for machine-readable output, --root <folder> to pick the studio)

              doctor                                        check the installation
              generate --spec <file|template> [--seed N] [--candidates N] [--detach]
              generate --type <map_type> [--seed N]         defaults for a map type
              generate --text "<brief>"                     keyword reading of a brief (an agent should write a spec instead)
              graybox  --spec <file>                        structure and gameplay only
              evaluate --input <folder|map_data.json> [--spec <file>] [--no-playtest] [--write]
              playtest --input <folder|map_data.json> [--write]
              decorate --input <...> [--style <profile>] [--look plain|stylized|cartoon]    new artifact with another environment
              repair   --input <...>                        new artifact with automatic repairs
              compare  --input <folder of maps> [--spec <file>]
              preview  --input <...> [--out file.png] [--view overview|look]    look: pictures of a stylized map into folder --out, no engine needed
              export   --engine unity --input <...> [--overwrite] [--detach]
              export   --engine unreal|blender --input <...>
              spec     --text "<brief>" [--out file.json]   draft a spec and list its assumptions
              validate-spec --spec <file>
              requests --input <...> [--submit]             assets that are missing, for an art pipeline
              jobs     list | status <id> | cancel <id> | retry <id> | resume <id>
              list     artifacts | templates | profiles | generators
              algo     <name|list> [--seed N] [--variant v] [--out basename]   run one algorithm alone
              agents   run --brief "<text>" [--runner claude|rules] [--rounds N] [--budget-usd X]
              agents   status <run id> | roles
              schemas  [--write]                            print or write JSON Schemas
              mcp      [--mode readonly|generate|full]      serve over MCP (stdio)
              manifest                                      print STUDIO_MANIFEST.json

            Exit codes: 0 ok, 1 result rejected by QA or failed, 2 bad input, 3 cancelled.
            """;

        public static async Task<int> Main(string[] argv)
        {
            Args a; try { a = Args.Parse(argv); } catch (UserException e) { Console.Error.WriteLine(e.Message); return 2; }
            if (a.Command is null or "help" || a.Has("help")) { Console.WriteLine(Help); return 0; }
            using var cts = new CancellationTokenSource(); Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
            try
            {
                var st = Studio.Open(a.Get("root"));
                if (a.Command == "job-worker") return new JobStore(st).Work(a.Rest[0]);
                if (a.Command == "mcp") { a.Allow("mode"); return await McpHost.Run(st, a.Get("mode", "generate")); }
                return Dispatch(st, a, cts.Token);
            }
            catch (OperationCanceledException) { Console.Error.WriteLine("Cancelled."); return 3; }
            catch (Exception e) when (e is UserException or SpecException) { if (a.Has("json")) Console.WriteLine(new JObject { ["ok"] = false, ["error"] = e.Message }.ToString()); else Console.Error.WriteLine(e.Message); return 2; }
            catch (GenerationException e) { Console.Error.WriteLine("Generation failed: " + e.Message); return 1; }
        }

        private static LevelSpec Spec(Studio st, Args a)
        {
            LevelSpec s;
            if (a.Has("spec")) s = SpecLoader.FromFile(st, a.Get("spec"));
            else if (a.Has("text")) { var d = SpecLoader.FromText(st, a.Get("text")); s = SpecLoader.Resolve(st, d.Spec); foreach (var x in d.Assumptions) Console.Error.WriteLine("assumed: " + x); }
            else if (a.Has("type")) { var t = a.Get("type") switch { "voxel" => MapTypes.Voxel, "terrain" or "natural" => MapTypes.Terrain, "tilemap" => MapTypes.TilemapDungeon, "platformer" => MapTypes.Platformer2D, "arena" => MapTypes.CombatArena, "boss" => MapTypes.BossArena, "cube" => MapTypes.CubeWorld, var x => x }; var f = SpecLoader.FindTemplate(st, t); s = f != null ? SpecLoader.FromFile(st, f) : SpecLoader.Resolve(st, new LevelSpec { MapType = t, LevelName = t }); }
            else throw new UserException($"'{a.Command}' needs --spec, --type or --text");
            if (a.Has("seed")) s.Seed = a.Long("seed").Value; if (a.Has("candidates")) s.Generation.CandidateCount = (int)a.Long("candidates").Value; if (a.Has("name")) s.LevelName = a.Get("name"); return SpecLoader.Resolve(st, s);
        }

        private static void Progress(string stage, double p) { if (!Console.IsErrorRedirected) Console.Error.Write($"\r{stage,-12} {p * 100,3:0}%   "); if (p >= 1 && !Console.IsErrorRedirected) Console.Error.WriteLine(); }

        private static int Print(Args a, JObject o, int code = 0)
        {
            if (a.Has("json")) { Console.WriteLine(o.ToString()); return code; }
            foreach (var p in o.Properties()) if (p.Value is JArray arr) { if (arr.Count > 0) { Console.WriteLine(p.Name + ":"); foreach (var x in arr) Console.WriteLine("  - " + (x is JObject xo ? string.Join("  ", xo.Properties().Where(q => q.Value is JValue v && v.Value != null).Select(q => q.Name + "=" + q.Value)) : x.ToString())); } } else if (p.Value.Type != JTokenType.Null) Console.WriteLine($"{p.Name}: {(p.Value is JObject ? p.Value.ToString(Newtonsoft.Json.Formatting.None) : p.Value)}");
            return code;
        }

        private static JObject Verdict(PipelineResult r) => new() { ["accepted"] = r.Success, ["message"] = r.Message, ["score"] = r.Score.Total, ["score_before_gate"] = r.Score.WeightedBeforeGate, ["metrics"] = JObject.FromObject(r.Score.Metrics), ["problems"] = new JArray(r.Qa.Checks.Where(c => c.Status != "pass").Select(c => $"{c.Status}: {c.Id}: {c.Message}")), ["playtest"] = r.Playtest == null ? null : new JArray(r.Playtest.Runs.Select(p => new JObject { ["bot"] = p.Bot, ["success"] = p.Success, ["seconds"] = Math.Round(p.Seconds, 1), ["distance"] = Math.Round(p.Distance, 1), ["stuck"] = p.StuckEvents, ["failure"] = p.Failure })) };

        private static int Dispatch(Studio st, Args a, CancellationToken cancel)
        {
            var api = new StudioApi(st); var jobs = new JobStore(st);
            switch (a.Command)
            {
                case "doctor": { a.Allow(); var r = Doctor.Run(st); return Print(a, r, (bool)r["ok"] ? 0 : 1); }
                case "generate":
                case "graybox":
                    {
                        a.Allow("spec", "type", "text", "seed", "candidates", "name", "detach", "out"); var s = Spec(st, a);
                        if (a.Has("detach")) return Print(a, JObject.Parse(Json.WriteCompact(jobs.Submit(a.Command, new JObject { ["spec"] = JObject.Parse(Json.WriteCompact(s)) }))));
                        var o = a.Command == "generate" ? api.Generate(s, null, Progress, cancel, outRoot: a.Get("out")) : api.Graybox(s, null, Progress, cancel, a.Get("out")); return Print(a, api.Summary(o), o.Result.Success ? 0 : 1);
                    }
                case "evaluate":
                case "playtest":
                    {
                        a.Allow("input", "spec", "no-playtest", "write"); var l = ArtifactStore.Load(st, a.Need("input"), a.Get("spec")); var r = api.Evaluate(l, !a.Has("no-playtest"));
                        if (a.Has("write")) { if (l.Folder == null) throw new UserException("--write needs an output folder as input."); if (a.Command == "evaluate") Studio.WriteAtomic(Path.Combine(l.Folder, "QA/evaluation.json"), Json.Write(new { r.Qa, r.Score })); if (r.Playtest != null) { Studio.WriteAtomic(Path.Combine(l.Folder, "QA/playtest_report.json"), Json.Write(r.Playtest)); File.WriteAllBytes(Path.Combine(l.Folder, "Preview/playtest.png"), PreviewRenderer.Render(l.Map, r.Playtest)); } }
                        if (a.Command == "playtest") return Print(a, new JObject { ["passed"] = r.Playtest.Passed, ["player_source"] = r.Playtest.PlayerSource, ["runs"] = Verdict(r)["playtest"] }, r.Playtest.Passed ? 0 : 1);
                        return Print(a, Verdict(r), r.Success ? 0 : 1);
                    }
                case "decorate": { a.Allow("input", "spec", "style", "look"); var o = api.Decorate(ArtifactStore.Load(st, a.Need("input"), a.Get("spec")), a.Get("style"), look: a.Get("look")); return Print(a, api.Summary(o), o.Result.Success ? 0 : 1); }
                case "repair": { a.Allow("input", "spec"); var o = api.Repair(ArtifactStore.Load(st, a.Need("input"), a.Get("spec"))); return Print(a, api.Summary(o), o.Result.Success ? 0 : 1); }
                case "compare": { a.Allow("input", "spec", "out"); var c = api.Compare(a.Need("input"), a.Get("spec")); var f = a.Get("out", Path.Combine(a.Need("input"), "comparison.html")); Studio.WriteAtomic(f, c.html); c.json["page"] = st.Rel(Path.GetFullPath(f)); return Print(a, c.json); }
                case "preview": { a.Allow("input", "out", "view"); var l = ArtifactStore.Load(st, a.Need("input")); if (a.Get("view", "overview") is var view && view is not ("overview" or "look")) throw new UserException("--view must be overview or look."); if (view == "look") return Print(a, LookPictures(st, l, a.Get("out"))); var f = a.Get("out", l.Folder != null ? Path.Combine(l.Folder, "Preview/overview.png") : Path.ChangeExtension(l.MapPath, ".png")); Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(f))); File.WriteAllBytes(f, PreviewRenderer.Render(l.Map)); return Print(a, new JObject { ["preview"] = st.Rel(Path.GetFullPath(f)) }); }
                case "export":
                    {
                        a.Allow("engine", "input", "overwrite", "detach"); var input = a.Need("input"); switch (a.Get("engine", "unity"))
                        {
                            case "unity": if (a.Has("detach")) return Print(a, JObject.Parse(Json.WriteCompact(jobs.Submit("export_unity", new JObject { ["input"] = input, ["overwrite"] = a.Has("overwrite") })))); return Print(a, new UnityExport(st).Run(input, a.Has("overwrite"), Progress, cancel));
                            case "unreal": { var r = ScriptExport.Unreal(st, input); return Print(a, r, (bool?)r["success"] == true ? 0 : 1); }
                            case "blender": return Print(a, ScriptExport.Blender(st, input));
                            default: throw new UserException("--engine must be unity, unreal or blender");
                        }
                    }
                case "spec":
                    {
                        a.Allow("text", "out"); var d = SpecLoader.FromText(st, a.Need("text")); var text = Json.Write(d.Spec); var err = SchemaTools.Validate("level_spec", text); if (err.Count > 0) throw new UserException(string.Join("; ", err)); SpecLoader.Resolve(st, d.Spec);
                        if (a.Has("out")) { if (File.Exists(a.Get("out"))) throw new UserException($"{a.Get("out")} exists; choose another name."); Studio.WriteAtomic(a.Get("out"), text); } return Print(a, new JObject { ["assumptions"] = JArray.FromObject(d.Assumptions), ["spec"] = JObject.Parse(text), ["file"] = a.Get("out") });
                    }
                case "validate-spec": { a.Allow("spec"); var s = SpecLoader.FromFile(st, a.Need("spec")); return Print(a, new JObject { ["ok"] = true, ["generator"] = Generators.For(s).Id, ["style"] = Styles.Resolve(s).Id, ["spec_hash"] = StudioPipeline.SpecHash(s) }); }
                case "requests": { a.Allow("input", "submit"); var l = ArtifactStore.Load(st, a.Need("input")); var q = Assets.Requests(st, l.Map, l.Spec); var o = new JObject { ["requests"] = JArray.Parse(Json.WriteCompact(q)) }; if (a.Has("submit")) o["submitted"] = (Adapters.AssetSource(st) ?? throw new UserException("No asset source configured (adapters.art_studio.root).")).Submit(q); return Print(a, o); }
                case "jobs":
                    {
                        a.Allow(); var sub = a.Rest.FirstOrDefault() ?? "list"; if (sub == "list") return Print(a, new JObject { ["jobs"] = new JArray(jobs.List().Select(j => new JObject { ["job_id"] = j.JobId, ["kind"] = j.Kind, ["status"] = j.Status, ["stage"] = j.Stage, ["progress"] = j.Progress, ["attempt"] = j.Attempt, ["error"] = j.Error })) });
                        if (a.Rest.Count < 2) throw new UserException($"jobs {sub} needs a job id"); var id = a.Rest[1]; var r = sub switch { "status" => jobs.Get(id), "cancel" => jobs.Cancel(id), "retry" => jobs.Restart(id, false), "resume" => jobs.Restart(id, true), _ => throw new UserException("jobs list|status|cancel|retry|resume") }; return Print(a, JObject.Parse(Json.WriteCompact(r)), r.Status == "failed" ? 1 : 0);
                    }
                case "list": a.Allow(); return Print(a, Catalogue(st, a.Rest.FirstOrDefault() ?? "artifacts"));
                case "schemas":
                    {
                        a.Allow("write"); if (a.Has("write")) { foreach (var s in SchemaTools.All) Studio.WriteAtomic(Path.Combine(st.Schemas, s.file + ".schema.json"), SchemaTools.Generate(s.file)); return Print(a, new JObject { ["written"] = SchemaTools.All.Length, ["folder"] = st.Rel(st.Schemas) }); }
                        Console.WriteLine(new JObject(SchemaTools.All.Select(s => new JProperty(s.file, JObject.Parse(SchemaTools.Generate(s.file))))).ToString()); return 0;
                    }
                case "algo":
                    {
                        a.Allow("seed", "out", "variant"); var n = a.Rest.FirstOrDefault() ?? "list"; if (n == "list") return Print(a, new JObject { ["algorithms"] = JArray.FromObject(AlgoLab.Names) }); var o = a.Get("out", Path.Combine(st.Workspace, "Lab", n)); Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(o))); return Print(a, AlgoLab.Run(n, a.Long("seed") ?? 1, o, a.Get("variant")));
                    }
                case "agents": { a.Allow("brief", "spec", "runner", "rounds", "budget-usd", "seed", "resume-run"); return Print(a, AgentCli.Run(st, a.Rest, a.Opt, cancel)); }
                case "dump-builtins":
                    { a.Allow(); foreach (var s in Styles.BuiltIn()) Studio.WriteAtomic(Path.Combine(st.Profiles, "ArtStyle", s.Id + ".json"), Json.Write(s)); return 0; }
                case "manifest": Console.WriteLine(Studio.ReadText(Path.Combine(st.Root, "STUDIO_MANIFEST.json"))); return 0;
                default: throw new UserException($"Unknown command '{a.Command}'. Run 'worldstudio help'.");
            }
        }

        /// <summary>Pictures of a stylized map without an engine: start, middle of the route, boss or landmark.</summary>
        private static JObject LookPictures(Studio st, LoadedLevel l, string dir)
        {
            dir ??= l.Folder != null ? Path.Combine(l.Folder, "Preview") : Path.GetDirectoryName(Path.GetFullPath(l.MapPath)); Directory.CreateDirectory(dir); var files = new JArray(); int i = 0;
            try { foreach (var t in LookPreview.Targets(l.Map)) { var f = Path.Combine(dir, $"look_{++i}.png"); File.WriteAllBytes(f, LookPreview.Render(l.Map, t)); files.Add(st.Rel(Path.GetFullPath(f))); } } catch (SpecException e) { throw new UserException(e.Message); }
            return new JObject { ["look"] = l.Map.Look.Id, ["previews"] = files, ["note"] = "Drawn without an engine: placements are stand-ins. Judge colour, silhouette and shape here, the final picture in Unity." };
        }

        public static JObject Catalogue(Studio st, string what)
        {
            string[] Files(string d) => Directory.Exists(d) ? Directory.GetFiles(d, "*.json", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).ToArray() : [];
            return what switch
            {
                "artifacts" => new JObject { ["artifacts"] = new JArray(ArtifactStore.List(st).Select(x => new JObject { ["artifact_id"] = x.ArtifactId, ["name"] = x.Name, ["version"] = x.Version, ["qa_status"] = x.QaStatus, ["score"] = x.Score, ["path"] = x.Path, ["updated_at"] = x.UpdatedAt })) },
                "templates" => new JObject { ["templates"] = new JArray(Files(Path.Combine(st.Templates, "Specs")).Select(f => { var o = JObject.Parse(File.ReadAllText(f)); return new JObject { ["id"] = Path.GetFileNameWithoutExtension(f), ["map_type"] = o["map_type"], ["level_name"] = o["level_name"] }; })) },
                "profiles" => new JObject { ["profiles"] = new JArray(Files(st.Profiles).Select(f => st.Rel(f))) },
                "generators" => new JObject { ["generators"] = new JArray(Generators.List().Select(g => new JObject { ["id"] = g.Id, ["version"] = g.Version, ["map_types"] = string.Join(", ", g.MapTypes) })) },
                _ => throw new UserException("list artifacts|templates|profiles|generators")
            };
        }
    }

    /// <summary>Adapters that are scripts for the tool's own Python.</summary>
    public static class ScriptExport
    {
        public static JObject Blender(Studio st, string input)
        {
            var l = ArtifactStore.Load(st, input); if (l.Folder == null) throw new UserException("Blender export needs an output folder."); var exe = Doctor.Tool(st, "blender", "blender", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Blender Foundation"), "blender.exe") ?? throw new UserException("Blender not found. Set tools.blender.");
            var outf = Path.Combine(l.Folder, "Environment", ArtifactStore.SafeName(l.Map.LevelName) + ".glb"); var r = Doctor.Exec(exe, ["--background", "--factory-startup", "--python-exit-code", "1", "--python", Path.Combine(st.Root, "Adapters/Blender/map_to_glb.py"), "--", l.MapPath, outf], TimeSpan.FromMinutes(10));
            if (r.code != 0 || !File.Exists(outf)) { st.Log("blender", r.output); throw new UserException("Blender failed:\n" + string.Join("\n", r.output.Split('\n').TakeLast(8))); } if (l.Artifact != null) { l.Artifact.Version++; l.Artifact.UpdatedAt = DateTime.UtcNow.ToString("O"); ArtifactStore.Seal(l.Folder, l.Artifact); }
            return new JObject { ["success"] = true, ["file"] = st.Rel(outf), ["bytes"] = new FileInfo(outf).Length };
        }

        public static JObject Unreal(Studio st, string input)
        {
            var l = ArtifactStore.Load(st, input); var project = st.Setting("unreal.project"); var script = Path.Combine(st.Root, "Adapters/Unreal/import_map.py");
            if (string.IsNullOrEmpty(project)) return new JObject { ["success"] = false, ["message"] = "Set unreal.project to a .uproject with the Python plugin, or run the script inside the editor.", ["script"] = st.Rel(script), ["map"] = l.MapPath };
            var exe = Doctor.Tool(st, "unreal", "UnrealEditor-Cmd", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Epic Games"), "UnrealEditor-Cmd.exe") ?? throw new UserException("Unreal not found. Set tools.unreal."); var res = Path.Combine(st.Workspace, "Export", "unreal_result.json"); Directory.CreateDirectory(Path.GetDirectoryName(res)); File.Delete(res);
            // -script= is one token for Unreal: paths go through the environment so that spaces survive
            Environment.SetEnvironmentVariable("WORLDSTUDIO_MAP", l.MapPath); Environment.SetEnvironmentVariable("WORLDSTUDIO_RESULT", res); var r = Doctor.Exec(exe, [st.Resolve(project), "-run=pythonscript", "-script=" + script.Replace('\\', '/'), "-unattended", "-nosplash", "-nullrhi", "-stdout"], TimeSpan.FromMinutes(20)); st.Log("unreal", r.output[^Math.Min(r.output.Length, 20000)..]);
            if (!File.Exists(res)) throw new UserException($"Unreal exited with code {r.code} without a result; see {st.Rel(st.Logs)}."); return JObject.Parse(File.ReadAllText(res));
        }
    }
}
