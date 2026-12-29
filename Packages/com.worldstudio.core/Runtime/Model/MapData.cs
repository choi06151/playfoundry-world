using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace WorldStudio.Core
{
    /// <summary>
    /// Engine-neutral, editable result. Adapters (Unity, Unreal, ...) only ever read this.
    /// Contains no timestamps or paths, so equal input gives byte-equal JSON; provenance lives in the artifact manifest.
    /// </summary>
    public sealed class MapData
    {
        public const string CurrentFormat = "1.0";
        public string Format { get; set; } = "worldstudio.map";
        public string FormatVersion { get; set; } = CurrentFormat;
        /// <summary>"metres, y_up, left_handed". Adapters convert.</summary>
        public string Coordinates { get; set; } = "metres,y_up,left_handed";
        public string LevelName { get; set; }
        public string MapType { get; set; }
        public string Theme { get; set; }
        public string ArtStyle { get; set; }
        public long Seed { get; set; }
        public GeneratorInfo Generator { get; set; } = new GeneratorInfo();
        public PlayerProfile Player { get; set; } = new PlayerProfile();
        public CameraProfile Camera { get; set; } = new CameraProfile();
        public Vec3 BoundsMin { get; set; }
        public Vec3 BoundsMax { get; set; }
        public Vec3 Spawn { get; set; }
        public Vec3 Goal { get; set; }
        public LayoutGraph Graph { get; set; } = new LayoutGraph();
        /// <summary>Cell grid (dungeons, arenas, caves, 2D tilemaps).</summary>
        public GridData Grid { get; set; }
        /// <summary>Terrain.</summary>
        public HeightField Terrain { get; set; }
        public VoxelData Voxels { get; set; }
        /// <summary>Free-standing platforms (parkour, 2D platformer).</summary>
        public List<Platform> Platforms { get; set; }
        public CubeWorldData CubeWorld { get; set; }
        /// <summary>Solid boxes that make up the collidable graybox. Derived from the layout; regenerate rather than hand-edit.</summary>
        public List<GrayBox> Graybox { get; set; } = new List<GrayBox>();
        public List<Placement> Placements { get; set; } = new List<Placement>();
        public List<Encounter> Encounters { get; set; } = new List<Encounter>();
        public List<PuzzleDef> Puzzles { get; set; } = new List<PuzzleDef>();
        public LightingSetup Lighting { get; set; }
        /// <summary>How adapters draw the map. Null = plain. Shapes that go with it come from <see cref="Dresser"/>.</summary>
        public LookSetup Look { get; set; }
        /// <summary>Measured facts about the map (not scores).</summary>
        public SortedDictionary<string, double> Stats { get; set; } = new SortedDictionary<string, double>(StringComparer.Ordinal);
        /// <summary>Automatic design decisions and repairs, in order.</summary>
        public List<string> History { get; set; } = new List<string>();

        public string ContentHash() { return Hash.Sha256(Json.WriteCompact(this)); }
        public MapData Clone() { return Json.Read<MapData>(Json.WriteCompact(this)); }

        /// <summary>Adds a placement with a stable sequential id ("enemy_003").</summary>
        public Placement Place(string kind, string type, Vec3 pos, double yaw = 0, string room = null)
        {
            int n = 0;
            foreach (var q in Placements) if (q.Kind == kind) n++;
            string id;
            do { id = kind + "_" + n.ToString("000"); n++; } while (Placements.Exists(q => q.Id == id));
            var p = new Placement { Id = id, Kind = kind, Type = type, Position = pos.Rounded(), Yaw = Num.R(yaw, 2), Room = room };
            Placements.Add(p);
            return p;
        }
    }

    public sealed class GeneratorInfo
    {
        public string Id { get; set; }
        public string Version { get; set; }
        /// <summary>Content hash of the resolved spec (seed included).</summary>
        public string SpecHash { get; set; }
        public int CandidateIndex { get; set; }
    }

    public static class Roles
    {
        public const string Start = "start", Combat = "combat", Elite = "elite", Explore = "explore", Puzzle = "puzzle", Shop = "shop",
            Treasure = "treasure", Secret = "secret", Rest = "rest", Key = "key", Boss = "boss", Goal = "goal", Section = "section", Landmark = "landmark";
    }

    public sealed class LayoutGraph
    {
        public List<GraphNode> Nodes { get; set; } = new List<GraphNode>();
        public List<GraphEdge> Edges { get; set; } = new List<GraphEdge>();
        /// <summary>Ids from start to goal.</summary>
        public List<string> CriticalPath { get; set; } = new List<string>();

        public GraphNode Node(string id) { return Nodes.Find(n => n.Id == id); }
        public GraphNode First(string role) { return Nodes.Find(n => n.Role == role); }
        public IEnumerable<GraphEdge> EdgesOf(string id)
        {
            foreach (var e in Edges) if (e.From == id || e.To == id) yield return e;
        }
    }

    public sealed class GraphNode
    {
        public string Id { get; set; }
        /// <summary>One of <see cref="Roles"/>.</summary>
        public string Role { get; set; }
        public bool Critical { get; set; }
        /// <summary>Edges from start.</summary>
        public int Depth { get; set; }
        /// <summary>0..1 along the level.</summary>
        public double Progress { get; set; }
        /// <summary>Target intensity 0..1 from the difficulty curve.</summary>
        public double Intensity { get; set; }
        /// <summary>Grid cells, for grid maps.</summary>
        public RectI Rect { get; set; }
        /// <summary>World position of the floor centre.</summary>
        public Vec3 Center { get; set; }
        public double Area { get; set; }
        public string Notes { get; set; }
    }

    public sealed class GraphEdge
    {
        public string Id { get; set; }
        public string From { get; set; }
        public string To { get; set; }
        /// <summary>corridor | door | secret | locked | jump | dash | double_jump | seam</summary>
        public string Kind { get; set; } = "corridor";
        /// <summary>Item id needed to pass, or null.</summary>
        public string Requires { get; set; }
        public bool Critical { get; set; }
        /// <summary>True when added to close a cycle.</summary>
        public bool Loop { get; set; }
        /// <summary>Centre line in world space.</summary>
        public List<Vec3> Path { get; set; }
        public double Length { get; set; }
    }

    public static class CellType
    {
        public const int Void = 0, Floor = 1, Wall = 2, Door = 3, Hazard = 4, Water = 5, OneWay = 6, Ladder = 7, Pillar = 8;
        public static bool IsOpen(int c) { return c == Floor || c == Door || c == Hazard; }
    }

    /// <summary>Row-major grid: index = y * width + x. plane "xz": y is world Z. plane "xy": y is world Y (side view).</summary>
    public sealed class GridData
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public double CellSize { get; set; } = 1;
        /// <summary>World position of the corner of cell (0,0).</summary>
        public Vec3 Origin { get; set; }
        public string Plane { get; set; } = "xz";
        /// <summary>Metres per unit of <see cref="Level"/>.</summary>
        public double LevelStep { get; set; } = 0.25;
        /// <summary><see cref="CellType"/></summary>
        public int[] Cells { get; set; }
        /// <summary>Index into graph.nodes, -1 outside rooms.</summary>
        public int[] Room { get; set; }
        /// <summary>Floor level in steps (null = flat).</summary>
        public int[] Level { get; set; }
        /// <summary>Resolved visual tile (index into tile_names), -1 = none.</summary>
        public int[] Tiles { get; set; }
        public List<string> TileNames { get; set; }
        /// <summary>Doorways, with the graph edge they belong to.</summary>
        public List<DoorCell> Doors { get; set; } = new List<DoorCell>();

        public GridData() { }
        public GridData(int w, int h, double cellSize)
        {
            Width = w; Height = h; CellSize = cellSize;
            Cells = new int[w * h];
            Room = new int[w * h];
            for (int i = 0; i < Room.Length; i++) Room[i] = -1;
        }
        public int Idx(int x, int y) { return y * Width + x; }
        public bool In(int x, int y) { return x >= 0 && y >= 0 && x < Width && y < Height; }
        public int At(int x, int y) { return In(x, y) ? Cells[y * Width + x] : CellType.Void; }
        public bool Open(int x, int y) { return CellType.IsOpen(At(x, y)); }
        public double FloorY(int x, int y) { return Level != null && In(x, y) ? Origin.Y + Level[y * Width + x] * LevelStep : Origin.Y; }
        /// <summary>World position of the cell's floor centre.</summary>
        public Vec3 World(int x, int y)
        {
            if (Plane == "xy") return new Vec3(Origin.X + (x + 0.5) * CellSize, Origin.Y + y * CellSize, Origin.Z);
            return new Vec3(Origin.X + (x + 0.5) * CellSize, FloorY(x, y), Origin.Z + (y + 0.5) * CellSize);
        }
        public Cell CellAt(Vec3 p)
        {
            double v = Plane == "xy" ? p.Y - Origin.Y + 1e-6 : p.Z - Origin.Z;
            return new Cell((int)Math.Floor((p.X - Origin.X) / CellSize), (int)Math.Floor(v / CellSize));
        }
    }

    public sealed class DoorCell
    {
        public int X { get; set; }
        public int Y { get; set; }
        public string Edge { get; set; }
        public string Requires { get; set; }
        /// <summary>door | locked | secret | gate (closes during an encounter)</summary>
        public string Kind { get; set; } = "door";
    }

    /// <summary>Square height field. Sample (x,z) index = z * resolution + x; world = origin + x*spacing.</summary>
    public sealed class HeightField
    {
        public int Resolution { get; set; }
        public double Spacing { get; set; }
        public double MaxHeight { get; set; }
        public double WaterLevel { get; set; }
        public Vec3 Origin { get; set; }
        /// <summary>Metres above origin.y, rounded to 1 mm.</summary>
        public double[] Heights { get; set; }
        /// <summary>Index into biome_names per sample.</summary>
        public int[] Biomes { get; set; }
        public List<string> BiomeNames { get; set; }
        /// <summary>1 = authored trail.</summary>
        public int[] Trail { get; set; }
        /// <summary>1 = river bed.</summary>
        public int[] River { get; set; }

        public double At(int x, int z) { return Heights[Num.Clamp(z, 0, Resolution - 1) * Resolution + Num.Clamp(x, 0, Resolution - 1)]; }
        /// <summary>Bilinear height at a world position.</summary>
        public double Sample(double wx, double wz)
        {
            double fx = Num.Clamp((wx - Origin.X) / Spacing, 0, Resolution - 1.0001), fz = Num.Clamp((wz - Origin.Z) / Spacing, 0, Resolution - 1.0001);
            int x = (int)fx, z = (int)fz;
            double tx = fx - x, tz = fz - z;
            return Origin.Y + Num.Lerp(Num.Lerp(At(x, z), At(x + 1, z), tx), Num.Lerp(At(x, z + 1), At(x + 1, z + 1), tx), tz);
        }
        /// <summary>Steepest slope at a sample in degrees (central differences).</summary>
        public double SlopeDegrees(int x, int z)
        {
            double dx = (At(x + 1, z) - At(x - 1, z)) / (2 * Spacing), dz = (At(x, z + 1) - At(x, z - 1)) / (2 * Spacing);
            return Math.Atan(Math.Sqrt(dx * dx + dz * dz)) * 180 / Math.PI;
        }
    }

    public sealed class VoxelData
    {
        public int ChunkSize { get; set; }
        public int ChunksX { get; set; }
        public int ChunksY { get; set; }
        public int ChunksZ { get; set; }
        public double VoxelSize { get; set; }
        public Vec3 Origin { get; set; }
        public int SeaLevel { get; set; }
        /// <summary>palette[0] is always "air".</summary>
        public List<string> Palette { get; set; } = new List<string>();
        public List<VoxelChunk> Chunks { get; set; } = new List<VoxelChunk>();
        public List<string> BiomeNames { get; set; }
        /// <summary>Per column, index = z * (chunks_x*chunk_size) + x.</summary>
        public int[] ColumnBiome { get; set; }
        /// <summary>greedy | marching_cubes | naive: how adapters should mesh it.</summary>
        public string Mesher { get; set; } = "greedy";

        public int SizeX() { return ChunksX * ChunkSize; }
        public int SizeY() { return ChunksY * ChunkSize; }
        public int SizeZ() { return ChunksZ * ChunkSize; }
    }

    public sealed class VoxelChunk
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Z { get; set; }
        /// <summary>Run-length pairs [count, palette, count, palette, ...] in x, then z, then y order.</summary>
        public int[] Rle { get; set; }
    }

    public sealed class Platform
    {
        public string Id { get; set; }
        /// <summary>Centre of the top surface.</summary>
        public Vec3 Top { get; set; }
        public Vec3 Size { get; set; }
        /// <summary>start | static | checkpoint | goal | optional</summary>
        public string Kind { get; set; } = "static";
        public int Section { get; set; }
        /// <summary>jump | double_jump | dash_jump: what the designer intended for reaching it from the previous one.</summary>
        public string Technique { get; set; }
    }

    public sealed class GrayBox
    {
        /// <summary>floor | wall | pillar | platform | stair | door | ceiling | cover</summary>
        public string Kind { get; set; }
        public Vec3 Center { get; set; }
        public Vec3 Size { get; set; }
        public double Yaw { get; set; }
        public string Room { get; set; }
        /// <summary>For doors: the graph edge.</summary>
        public string Edge { get; set; }
    }

    public static class Kinds
    {
        public const string PlayerSpawn = "player_spawn", Enemy = "enemy", Boss = "boss", Npc = "npc", Treasure = "treasure", Shop = "shop",
            Checkpoint = "checkpoint", SavePoint = "save_point", Quest = "quest", Portal = "portal", Puzzle = "puzzle", Trap = "trap",
            Resource = "resource", Interactive = "interactive", Key = "key", Prop = "prop", Vegetation = "vegetation", Landmark = "landmark",
            Light = "light", Goal = "goal", Decal = "decal";
        public static bool IsDecoration(string k) { return k == Prop || k == Vegetation || k == Landmark || k == Light || k == Decal; }
    }

    public sealed class Placement
    {
        public string Id { get; set; }
        /// <summary>One of <see cref="Kinds"/>.</summary>
        public string Kind { get; set; }
        /// <summary>Asset / archetype id, e.g. "skeleton_melee", "pillar_broken".</summary>
        public string Type { get; set; }
        public Vec3 Position { get; set; }
        public double Yaw { get; set; }
        public double Scale { get; set; } = 1;
        public string Room { get; set; }
        /// <summary>Footprint radius in metres; used for collision when <see cref="Blocks"/>.</summary>
        public double Radius { get; set; }
        public double Height { get; set; }
        public bool Blocks { get; set; }
        /// <summary>Encounter, puzzle or item this belongs to.</summary>
        public string Ref { get; set; }
        /// <summary>Free numeric parameters (reward tier, light range, ...).</summary>
        public SortedDictionary<string, double> Params { get; set; }
        public string Notes { get; set; }
    }

    public sealed class Encounter
    {
        public string Id { get; set; }
        public string Room { get; set; }
        /// <summary>combat | elite | boss</summary>
        public string Kind { get; set; } = "combat";
        public double ThreatBudget { get; set; }
        public double Threat { get; set; }
        public int Waves { get; set; } = 1;
        /// <summary>room_entered | proximity</summary>
        public string StartCondition { get; set; } = "room_entered";
        /// <summary>all_defeated | boss_defeated</summary>
        public string EndCondition { get; set; } = "all_defeated";
        public bool LocksDoors { get; set; }
        /// <summary>Placement ids.</summary>
        public List<string> Enemies { get; set; } = new List<string>();
        /// <summary>Static estimate, not a measurement.</summary>
        public double EstimatedSeconds { get; set; }
        public List<BossAttack> Attacks { get; set; }
    }

    /// <summary>Boolean state machine puzzle: bit i of the state is variable i. Solvable and softlock-free by exhaustive search.</summary>
    public sealed class PuzzleDef
    {
        public string Id { get; set; }
        /// <summary>lever_toggle | sequence | key_chain</summary>
        public string Type { get; set; }
        public string Room { get; set; }
        public List<string> Variables { get; set; } = new List<string>();
        public int Initial { get; set; }
        public int GoalMask { get; set; }
        public int GoalValue { get; set; }
        public List<PuzzleAction> Actions { get; set; } = new List<PuzzleAction>();
        /// <summary>Shortest solution found by the solver (action ids).</summary>
        public List<string> Solution { get; set; } = new List<string>();
        /// <summary>Reward or edge opened.</summary>
        public string Unlocks { get; set; }
    }

    public sealed class PuzzleAction
    {
        public string Id { get; set; }
        /// <summary>Placement the player interacts with.</summary>
        public string Placement { get; set; }
        /// <summary>Allowed when (state &amp; require_mask) == require_value.</summary>
        public int RequireMask { get; set; }
        public int RequireValue { get; set; }
        public int SetMask { get; set; }
        public int ClearMask { get; set; }
        public int ToggleMask { get; set; }
    }

    public sealed class LightingSetup
    {
        public string TimeOfDay { get; set; }
        public string Weather { get; set; }
        /// <summary>Linear RGB 0..1.</summary>
        public double[] AmbientColor { get; set; }
        public double[] SunColor { get; set; }
        public double SunIntensity { get; set; }
        public double SunPitch { get; set; }
        public double SunYaw { get; set; }
        public double[] FogColor { get; set; }
        public double FogDensity { get; set; }
        public double Exposure { get; set; }
        public double Bloom { get; set; }
        public double Vignette { get; set; }
        public double Saturation { get; set; }
        public double Contrast { get; set; }
        public List<LightDef> Lights { get; set; } = new List<LightDef>();
    }

    public sealed class LightDef
    {
        public string Id { get; set; }
        /// <summary>path | landmark | reward | danger | ambient</summary>
        public string Purpose { get; set; }
        public Vec3 Position { get; set; }
        public double[] Color { get; set; }
        public double Intensity { get; set; }
        public double Range { get; set; }
        public bool Shadows { get; set; }
        public string Room { get; set; }
    }

    public sealed class CubeWorldData
    {
        public int SlotsPerFace { get; set; }
        public double SlotSize { get; set; }
        public List<CubeSlot> Slots { get; set; } = new List<CubeSlot>();
        public List<string> Moves { get; set; } = new List<string>();
        /// <summary>Fraction of slot borders whose path sockets match.</summary>
        public double Stability { get; set; }
        public string EnvironmentState { get; set; }
        public bool CoreOpen { get; set; }
        public double CoreThreshold { get; set; }
    }

    public sealed class CubeSlot
    {
        public string Id { get; set; }
        /// <summary>0:+Y 1:-Y 2:+X 3:-X 4:+Z 5:-Z</summary>
        public int Face { get; set; }
        public int U { get; set; }
        public int V { get; set; }
        public string Biome { get; set; }
        /// <summary>Paths leaving through each side: +u, +v, -u, -v (1 = path).</summary>
        public int[] Sockets { get; set; }
        /// <summary>Slot ids across each side; geometry is fixed, content moves.</summary>
        public string[] Neighbors { get; set; }
        /// <summary>1 where both sides have a path.</summary>
        public int[] Linked { get; set; }
        public Vec3 Position { get; set; }
        public Vec3 Normal { get; set; }
        public bool HasCoreGate { get; set; }
    }
}
