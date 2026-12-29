using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    /// <summary>
    /// How a finished map is drawn. Null in a map = the plain look. The look never changes where anything stands: the same checked map can be
    /// drawn plain, stylized or cartoon. "cartoon" is the stylized look with hard light steps and outlines, not a second pipeline.
    /// </summary>
    public sealed class LookSetup
    {
        /// <summary>stylized | cartoon</summary>
        public string Id { get; set; }
        /// <summary>Steps of light between shadow and full light.</summary>
        public int ShadeBands { get; set; } = 3;
        /// <summary>0 = hard step, 1 = the steps melt into a smooth ramp.</summary>
        public double BandSoftness { get; set; } = 0.55;
        /// <summary>Colour of shadowed surfaces, linear RGB. Shadows are tinted, never black.</summary>
        public double[] ShadowTint { get; set; } = { 0.36, 0.36, 0.62 };
        public double Rim { get; set; } = 0.35;
        /// <summary>How much darker the foot of a wall or prop is than its top.</summary>
        public double Gradient { get; set; } = 0.35;
        /// <summary>Outline width in thousandths of the picture height. 0 = none.</summary>
        public double Outline { get; set; }
        /// <summary>Strength of painted surface patches. Fine grain is never used.</summary>
        public double Pattern { get; set; } = 0.45;
        /// <summary>0 = straight and even, 1 = thick, tapered and crooked shapes.</summary>
        public double Exaggeration { get; set; } = 0.6;
        /// <summary>Upper limit for the triangles of the dressing.</summary>
        public int DressingTriangles { get; set; } = 600000;
        /// <summary>Linear RGB of floor, wall, pillar, trim, accent; derived from the style profile.</summary>
        public SortedDictionary<string, double[]> Colors { get; set; } = new SortedDictionary<string, double[]>(StringComparer.Ordinal);
    }

    public static class Looks
    {
        public const string Stylized = "stylized", Cartoon = "cartoon", Plain = "plain";
        public static readonly string[] All = { Plain, Stylized, Cartoon };

        /// <summary>An art_style with one of these means the cartoon look even when look is not set. "stylized_..." names a palette and stays plain.</summary>
        private static readonly string[] ToonWords = { "cartoon", "toon", "cel_shad", "cel-shad", "cel shad", "\uce74\ud230" };

        public static LookSetup Preset(string id)
        {
            switch (id)
            {
                case Stylized: return new LookSetup { Id = Stylized };
                case Cartoon: return new LookSetup { Id = Cartoon, ShadeBands = 2, BandSoftness = 0.06, ShadowTint = new[] { 0.42, 0.40, 0.70 }, Rim = 0.5, Gradient = 0.18, Outline = 4, Pattern = 0.2, Exaggeration = 0.9 };
                default: throw new SpecException("environment.look '" + id + "' is not one of " + string.Join(", ", All) + (id == "realistic" ? ". Realistic places are built from scans (Docs/Guides/SCENES.md); generated maps cannot be drawn that way yet." : "."));
            }
        }

        /// <summary>The look asked for in the spec, else the one of the style profile, else cartoon when the art style says so, else null (plain).</summary>
        public static LookSetup Resolve(LevelSpec spec, StyleProfile style)
        {
            string id = spec.Environment.Look; LookSetup l;
            if (id == Plain) return null;
            if (!string.IsNullOrEmpty(id)) l = Preset(id);
            else if (style.Look != null) l = Json.Read<LookSetup>(Json.WriteCompact(style.Look));
            else if (ToonWords.Any(w => (spec.ArtStyle ?? "").ToLowerInvariant().Contains(w))) l = Preset(Cartoon);
            else return null;
            if (l.Colors == null || l.Colors.Count == 0) l.Colors = LookColors.Grade(style.Palette, l.Id == Cartoon ? 1 : 0.7);
            return l;
        }

        /// <summary>Lighting that belongs to the look: clear colours, little haze, less flat fill light. Brightness, time of day and lights stay.</summary>
        public static void Light(LookSetup look, LightingSetup l)
        {
            bool toon = look.Id == Cartoon; l.Saturation = Math.Max(l.Saturation, toon ? 22 : 14); l.Contrast = Math.Max(l.Contrast, 12); l.Vignette = Math.Min(l.Vignette, 0.15); l.Bloom = Math.Min(l.Bloom, toon ? 0.25 : 0.5);
            l.FogDensity = Num.R(l.FogDensity * 0.5, 5); l.SunIntensity = Num.R(Math.Max(l.SunIntensity, 0.8), 3); for (int i = 0; i < 3; i++) l.AmbientColor[i] = Num.R(l.AmbientColor[i] * 0.8);
            // a strongly tinted sun turns the opposite hue grey: pull it halfway to warm white and leave the mood to shadows and lamps
            double[] white = { 1.0, 0.94, 0.84 }; double top = Math.Max(l.SunColor[0], Math.Max(l.SunColor[1], l.SunColor[2])); for (int i = 0; i < 3; i++) l.SunColor[i] = Num.R(l.SunColor[i] * 0.4 + white[i] * top * 0.6);
        }
    }

    /// <summary>
    /// Turns the muted colours of a style profile into a small, clear palette: warm floors against cool walls, a value gap the player can read
    /// from far away, and one accent that nothing else comes close to.
    /// </summary>
    public static class LookColors
    {
        /// <summary>The floor is at least this many times as bright as the walls (or the other way round).</summary>
        public const double MinValueRatio = 1.5;
        public const double MinAccentSaturation = 0.55;

        public static double Luminance(double[] c) { return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]; }
        public static double Saturation(double[] c) { double hi = Math.Max(c[0], Math.Max(c[1], c[2])), lo = Math.Min(c[0], Math.Min(c[1], c[2])); return hi < 1e-9 ? 0 : (hi - lo) / hi; }

        private static double[] Get(IDictionary<string, double[]> p, string k, double[] def) { double[] c; return p != null && p.TryGetValue(k, out c) && c != null && c.Length >= 3 ? c : def; }

        /// <summary>Same brightness as asked for, own hue pushed towards <paramref name="hue"/>, at least <paramref name="sat"/> saturated.</summary>
        private static double[] Paint(double[] own, double[] hue, double toHue, double sat, double luminance)
        {
            var c = new double[3]; double lo = Math.Max(1e-6, Luminance(own)), lh = Luminance(hue);
            for (int i = 0; i < 3; i++) c[i] = own[i] / lo * (1 - toHue) + hue[i] / lh * toHue;
            for (int round = 0; round < 12 && Saturation(c) < sat; round++) for (int i = 0; i < 3; i++) c[i] = Math.Max(0, 1 + (c[i] - 1) * 1.25); // around brightness 1
            double k = luminance / Math.Max(1e-6, Luminance(c));
            for (int i = 0; i < 3; i++) c[i] = Num.R(Math.Min(0.95, c[i] * k), 4);
            return c;
        }

        /// <param name="strength">0..1, how far the colours leave the realistic profile.</param>
        public static SortedDictionary<string, double[]> Grade(IDictionary<string, double[]> palette, double strength)
        {
            double[] warm = { 1.0, 0.72, 0.42 }, cool = { 0.42, 0.55, 1.0 };
            double[] floor = Get(palette, "floor", new[] { 0.45, 0.45, 0.47 }), wall = Get(palette, "wall", new[] { 0.3, 0.32, 0.36 }), pillar = Get(palette, "pillar", wall), trim = Get(palette, "trim", floor), accent = Get(palette, "accent", new[] { 0.9, 0.5, 0.1 });
            // Dark profiles are lifted: a stylized night is coloured, not black.
            Func<double, double> lift = v => 0.10 + 0.80 * v; double lf = lift(Luminance(floor)), lw = lift(Luminance(wall)), gap = MinValueRatio + 0.25 * strength;
            if (lf >= lw) { if (lf < lw * gap) { double m = Math.Sqrt(lf * lw), q = Math.Sqrt(gap); lf = m * q; lw = m / q; } }
            else if (lw < lf * gap) { double m = Math.Sqrt(lf * lw), q = Math.Sqrt(gap); lw = m * q; lf = m / q; }
            double lp = Math.Sqrt(lf * lw), lt = Math.Min(0.75, Math.Max(lf, lw) * 1.35), t = 0.25 + 0.25 * strength, s = 0.36 + 0.14 * strength;
            var r = new SortedDictionary<string, double[]>(StringComparer.Ordinal);
            r["floor"] = Paint(floor, warm, t, s, lf); r["wall"] = Paint(wall, cool, t * 0.7, s * 0.65, lw); r["pillar"] = Paint(pillar, cool, t * 0.4, s * 0.6, lp); r["trim"] = Paint(trim, warm, t, s, lt);
            r["accent"] = Paint(accent, accent, 0, 0.82, Math.Max(0.18, lift(Luminance(accent)) * 0.8));
            return r;
        }

        /// <summary>What is wrong with a palette; empty = fine.</summary>
        public static List<string> Problems(IDictionary<string, double[]> c)
        {
            var bad = new List<string>();
            foreach (string k in new[] { "floor", "wall", "pillar", "trim", "accent" })
                if (!c.ContainsKey(k) || c[k] == null || c[k].Length < 3 || c[k].Any(v => double.IsNaN(v) || v < 0 || v > 1)) { bad.Add(k + " is missing or outside 0..1"); }
            if (bad.Count > 0) return bad;
            double a = Luminance(c["floor"]), b = Luminance(c["wall"]), ratio = Math.Max(a, b) / Math.Max(1e-6, Math.Min(a, b));
            if (ratio < MinValueRatio) bad.Add("floor and wall are too close in brightness: ratio " + Num.R(ratio, 2) + ", needs " + MinValueRatio);
            if (Saturation(c["accent"]) < MinAccentSaturation) bad.Add("accent is too grey: saturation " + Num.R(Saturation(c["accent"]), 2) + ", needs " + MinAccentSaturation);
            foreach (string k in new[] { "floor", "wall" }) if (Saturation(c[k]) >= Saturation(c["accent"])) bad.Add(k + " is as colourful as the accent, so nothing stands out");
            if (Math.Min(a, b) < 0.03) bad.Add("the darkest large surface is nearly black");
            return bad;
        }
    }
}
