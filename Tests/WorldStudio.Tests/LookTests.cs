using System;
using System.Collections.Generic;
using System.Linq;
using WorldStudio.Cli;
using WorldStudio.Core;
using Xunit;

namespace WorldStudio.Tests
{
    using Json = WorldStudio.Core.Json;

    public class LookTests
    {
        private static MapData Map(string template, long seed, string look) { var s = T.Spec(template, seed); s.Environment.Look = look; return T.Decorated(s); }

        [Theory] [InlineData("dungeon", 1)] [InlineData("dungeon", 7)] [InlineData("dungeon", 2024)] [InlineData("cave", 3)] [InlineData("cave", 11)] [InlineData("combat_arena", 5)] [InlineData("boss_arena", 9)] [InlineData("dark_fantasy_roguelite", 4)] [InlineData("parkour", 2)] [InlineData("parkour", 8)]
        public void DressingStaysOutOfTheWayAndIsRepeatable(string template, long seed)
        {
            foreach (var look in new[] { "stylized", "cartoon" })
            {
                var m = Map(template, seed, look); var a = Dresser.Build(m); var b = Dresser.Build(m.Clone()); Assert.True(a.Pieces.Count > 20, template + ": " + a.Pieces.Count + " pieces"); Assert.Empty(Dresser.Problems(m, a));
                Assert.Equal(a.Pieces.Select(p => (p.Rule, p.Center, p.Size, p.Yaw, p.Shade)), b.Pieces.Select(p => (p.Rule, p.Center, p.Size, p.Yaw, p.Shade))); Assert.True(a.Triangles <= m.Look.DressingTriangles);
            }
        }

        [Fact] public void DressingInTheWayIsFound()
        {
            var m = Map("dungeon", 1, "stylized"); var d = Dresser.Build(m); var room = m.Graph.Nodes[0]; int i = Enumerable.Range(0, m.Grid.Cells.Length).First(k => m.Grid.Cells[k] == CellType.Floor && m.Grid.Room[k] == 0);
            var at = m.Grid.World(i % m.Grid.Width, i / m.Grid.Width); d.Pieces.Add(new DressPiece { Rule = "face", Slot = "wall", Center = at + new Vec3(0, 0.5, 0), Size = new Vec3(0.6, 0.6, 0.6) }); Assert.Contains(Dresser.Problems(m, d), p => p.Contains("inside the walkable cell"));
            m.Look.DressingTriangles = 100; Assert.Contains(Dresser.Problems(m, d), p => p.Contains("limit 100"));
        }

        [Fact] public void TooManyStonesAreLeftOutInOrder()
        {
            var m = Map("dungeon", 1, "stylized"); int all = Dresser.Build(m).Triangles; m.Look.DressingTriangles = all / 2; var d = Dresser.Build(m); Assert.True(d.Triangles <= all / 2); Assert.Equal("face", d.Dropped[0]); Assert.DoesNotContain(d.Pieces, p => p.Rule == "face"); Assert.Contains(d.Pieces, p => p.Rule == "frame");
        }

        [Fact] public void TheLookChangesNothingThePlayerTouches()
        {
            var plain = Map("dungeon", 12, null); Assert.Null(plain.Look); Assert.DoesNotContain("\"look\"", Json.WriteCompact(plain));
            foreach (var look in new[] { "stylized", "cartoon" })
            {
                var m = Map("dungeon", 12, look); Assert.Equal(look, m.Look.Id); Assert.Equal(Json.WriteCompact(plain.Graybox), Json.WriteCompact(m.Graybox)); Assert.Equal(Json.WriteCompact(plain.Placements), Json.WriteCompact(m.Placements)); Assert.Equal(Json.WriteCompact(plain.Lighting.Lights), Json.WriteCompact(m.Lighting.Lights));
            }
        }

        [Fact] public void EveryStyleProfileGivesAReadablePalette()
        {
            foreach (var s in Styles.BuiltIn()) foreach (double strength in new[] { 0.7, 1.0 }) Assert.Empty(LookColors.Problems(LookColors.Grade(s.Palette, strength)));
            Assert.Empty(LookColors.Problems(LookColors.Grade(null, 1)));
            var muddy = new Dictionary<string, double[]> { ["floor"] = new[] { 0.20, 0.19, 0.19 }, ["wall"] = new[] { 0.17, 0.17, 0.18 }, ["pillar"] = new[] { 0.21, 0.20, 0.22 }, ["trim"] = new[] { 0.3, 0.26, 0.19 }, ["accent"] = new[] { 0.3, 0.27, 0.26 } };
            var p = LookColors.Problems(muddy); Assert.Contains(p, x => x.Contains("too close in brightness")); Assert.Contains(p, x => x.Contains("accent is too grey")); muddy.Remove("trim"); Assert.Contains(LookColors.Problems(muddy), x => x.Contains("trim is missing"));
        }

        [Fact] public void QaReportsTheLook()
        {
            var s = T.Spec("dungeon", 3); s.Environment.Look = "stylized"; var m = T.Decorated(s); var q = MapValidator.Run(m, s, false); Assert.Equal("pass", q.Checks.Single(c => c.Id == "look.dressing_clear").Status); Assert.Equal("pass", q.Checks.Single(c => c.Id == "look.colors").Status);
            m.Look.Colors["floor"] = m.Look.Colors["wall"]; Assert.NotEqual("pass", MapValidator.Run(m, s, false).Checks.Single(c => c.Id == "look.colors").Status);
        }

        [Fact] public void LooksAreNamedInBriefsAndSpecs()
        {
            var st = T.Studio(); Assert.Equal("cartoon", SpecLoader.FromText(st, "카툰 느낌의 던전").Spec.Environment.Look); Assert.Equal("stylized", SpecLoader.FromText(st, "스타일라이즈드 던전, 방 8개").Spec.Environment.Look); Assert.Null(SpecLoader.FromText(st, "다크 판타지 던전").Spec.Environment.Look);
            var real = SpecLoader.FromText(st, "실사 던전"); Assert.Null(real.Spec.Environment.Look); Assert.Contains(real.Assumptions, a => a.Contains("SCENES.md"));
            Assert.Contains("cannot be drawn that way yet", Assert.Throws<SpecException>(() => Map("dungeon", 1, "realistic")).Message); Assert.Contains("plain, stylized, cartoon", Assert.Throws<SpecException>(() => Map("dungeon", 1, "sketch")).Message);
        }

        [Fact] public void AStyleProfileCanCarryALook()
        {
            var s = T.Spec("dungeon", 1); var p = new StyleProfile { Look = new LookSetup { Id = "stylized", ShadeBands = 4 } }; var l = Looks.Resolve(s, p); Assert.Equal(4, l.ShadeBands); Assert.NotSame(p.Look, l); Assert.Empty(p.Look.Colors); Assert.NotEmpty(l.Colors);
            s.Environment.Look = "plain"; Assert.Null(Looks.Resolve(s, p)); s.Environment.Look = "cartoon"; Assert.Equal("cartoon", Looks.Resolve(s, p).Id);
            s.Environment.Look = null; s.ArtStyle = "bright_cartoon"; Assert.Equal("cartoon", Looks.Resolve(s, new StyleProfile()).Id); s.ArtStyle = "stylized_dark_fantasy"; Assert.Null(Looks.Resolve(s, new StyleProfile()));
        }

        /// <summary>Every edge belongs to exactly two triangles, and all of them look outwards.</summary>
        private static void Solid(SoftMesh m, string name)
        {
            (long, long, long) K(Vec3 v) => ((long)Math.Round(v.X * 1e5), (long)Math.Round(v.Y * 1e5), (long)Math.Round(v.Z * 1e5)); var edges = new Dictionary<((long, long, long), (long, long, long)), int>(); double volume = 0;
            for (int i = 0; i < m.I.Count; i += 3)
            {
                Vec3 a = m.V[m.I[i]], b = m.V[m.I[i + 1]], c = m.V[m.I[i + 2]]; volume += (a.X * (b.Y * c.Z - b.Z * c.Y) - a.Y * (b.X * c.Z - b.Z * c.X) + a.Z * (b.X * c.Y - b.Y * c.X)) / 6;
                foreach (var (p, q) in new[] { (a, b), (b, c), (c, a) }) { var e = (K(p), K(q)); edges[e] = edges.GetValueOrDefault(e) + 1; }
            }
            Assert.True(volume > 0, name + ": faces look inwards"); foreach (var e in edges) { Assert.Equal(1, e.Value); Assert.True(edges.ContainsKey((e.Key.Item2, e.Key.Item1)), name + ": open edge"); }
            Assert.All(m.N, n => Assert.InRange(n.Length(), 0.999, 1.001));
        }

        [Fact] public void SoftShapesAreClosed()
        {
            foreach (var taper in new[] { -0.1, 0, 0.2 }) { var m = SoftMesh.Block(new Vec3(1, 0.4, 0.6), 0.05, taper); Solid(m, "block"); Assert.Equal(SoftMesh.BlockTriangles, m.Triangles); }
            for (int s = 0; s < 20; s++) Solid(SoftMesh.Block(new Vec3(0.9, 0.3, 0.2), 0.03, 0.05, 0.02, new Rng(s)), "crooked block");
            Solid(SoftMesh.Turned(0.4, 0.3, 1, 16, 0.2), "barrel"); Solid(SoftMesh.Turned(0.4, 0, 1, 16), "cone"); Solid(SoftMesh.Turned(0, 0.4, 1, 16), "keel"); Solid(SoftMesh.Ball(new Vec3(0.5, 0.3, 0.4), 16, 10), "ball");
            var box = SoftMesh.Block(new Vec3(1, 2, 3), 0.1); Assert.Equal(0.5, box.V.Max(v => v.X), 6); Assert.Equal(1, box.V.Max(v => v.Y), 6); Assert.Equal(1.5, box.V.Max(v => v.Z), 6);
        }

        [Fact] public void LightStepsAreFlatBetweenEdges()
        {
            Assert.Equal(0, LookPreview.Bands(0, 3, 0.1), 9); Assert.Equal(1, LookPreview.Bands(1, 3, 0.1), 9); Assert.Equal(LookPreview.Bands(0.36, 3, 0.06), LookPreview.Bands(0.45, 3, 0.06), 9); double last = 0; for (double v = 0; v <= 1; v += 0.01) { double b = LookPreview.Bands(v, 2, 0.5); Assert.True(b >= last - 1e-9); last = b; }
        }

        [Fact] public void ThePreviewNeedsALookAndDrawsSomething()
        {
            Assert.Throws<SpecException>(() => LookPreview.Render(Map("combat_arena", 1, null), new Vec3(), 160, 90)); var m = Map("combat_arena", 1, "cartoon"); var a = LookPreview.Render(m, m.Spawn, 320, 180);
            Assert.Equal(a, LookPreview.Render(m, m.Spawn, 320, 180)); Assert.True(a.Length > 8000, a.Length + " bytes: nearly empty picture"); Assert.Throws<SpecException>(() => LookPreview.Render(Map("natural_terrain", 1, "stylized"), new Vec3()));
        }
    }
}
