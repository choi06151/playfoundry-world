using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    /// <summary>How a number was obtained. Reports never mix these up.</summary>
    public static class Evidence
    {
        /// <summary>Exhaustive computation on the map data.</summary>
        public const string Computed = "computed";
        /// <summary>Formula or model; reality may differ.</summary>
        public const string Estimate = "static_estimate";
        /// <summary>Studio's own movement/combat simulation, not the game.</summary>
        public const string Simulated = "simulation";
        /// <summary>Measured inside the target engine on this machine.</summary>
        public const string Engine = "engine_measured";
    }

    public sealed class QaCheck
    {
        public string Id { get; set; }
        /// <summary>structural | navigation | gameplay | visual | performance</summary>
        public string Category { get; set; }
        /// <summary>pass | warn | fail | unknown</summary>
        public string Status { get; set; }
        /// <summary>A failed hard check rejects the map whatever its score.</summary>
        public bool Hard { get; set; }
        public double? Value { get; set; }
        /// <summary>Human-readable rule, e.g. "&gt;= 0.9".</summary>
        public string Threshold { get; set; }
        public string Evidence { get; set; }
        public string Message { get; set; }
        /// <summary>Ids of rooms, placements or edges involved.</summary>
        public List<string> Subjects { get; set; }
        public Vec3? Location { get; set; }
        /// <summary>Name of the automatic repair to try, or null when only regeneration helps.</summary>
        public string Repair { get; set; }
    }

    public sealed class QaReport
    {
        public string ReportVersion { get; set; } = "1.0";
        public string MapHash { get; set; }
        public string LevelName { get; set; }
        public string MapType { get; set; }
        public long Seed { get; set; }
        public bool Passed { get; set; }
        public int HardFailures { get; set; }
        public int Warnings { get; set; }
        public List<QaCheck> Checks { get; set; } = new List<QaCheck>();

        public QaCheck Add(string category, string id, bool ok, bool hard, double? value, string threshold, string evidence, string message, string repair = null, IEnumerable<string> subjects = null, Vec3? at = null)
        {
            var c = new QaCheck { Id = id, Category = category, Status = ok ? "pass" : hard ? "fail" : "warn", Hard = hard, Value = value.HasValue ? Num.R(value.Value) : value, Threshold = threshold, Evidence = evidence, Message = message, Repair = ok ? null : repair, Location = ok ? null : at };
            if (!ok && subjects != null) c.Subjects = subjects.Take(20).ToList();
            Checks.Add(c); return c;
        }
        public void Unknown(string category, string id, bool hard, string message) { Checks.Add(new QaCheck { Id = id, Category = category, Status = "unknown", Hard = hard, Evidence = Core.Evidence.Computed, Message = message }); }
        public void Seal(MapData map)
        {
            MapHash = map.ContentHash(); LevelName = map.LevelName; MapType = map.MapType; Seed = map.Seed;
            // "unknown" on a hard rule is not a pass
            HardFailures = Checks.Count(c => c.Hard && (c.Status == "fail" || c.Status == "unknown")); Warnings = Checks.Count(c => c.Status == "warn"); Passed = HardFailures == 0;
        }
        public QaCheck Find(string id) { return Checks.Find(c => c.Id == id); }
        public double Val(string id, double fallback) { var c = Find(id); return c != null && c.Value.HasValue ? c.Value.Value : fallback; }
        public QaReport Only(string category) { var r = new QaReport { MapHash = MapHash, LevelName = LevelName, MapType = MapType, Seed = Seed, Checks = Checks.Where(c => c.Category == category).ToList() }; r.HardFailures = r.Checks.Count(c => c.Hard && c.Status != "pass"); r.Warnings = r.Checks.Count(c => c.Status == "warn"); r.Passed = r.HardFailures == 0; return r; }
    }
}
