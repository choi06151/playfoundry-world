using System;

namespace WorldStudio.Core
{
    /// <summary>World-space vector. Metres, Y up, left-handed (Unity convention). Adapters convert for other engines.</summary>
    public struct Vec3 : IEquatable<Vec3>
    {
        public double X, Y, Z;
        public Vec3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static Vec3 operator +(Vec3 a, Vec3 b) { return new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static Vec3 operator -(Vec3 a, Vec3 b) { return new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static Vec3 operator *(Vec3 a, double s) { return new Vec3(a.X * s, a.Y * s, a.Z * s); }
        public double Length() { return Math.Sqrt(X * X + Y * Y + Z * Z); }
        public double LengthXZ() { return Math.Sqrt(X * X + Z * Z); }
        public static double Distance(Vec3 a, Vec3 b) { return (a - b).Length(); }
        public static double DistanceXZ(Vec3 a, Vec3 b) { return (a - b).LengthXZ(); }
        /// <summary>Rounded to 0.1 mm. Apply to every value stored in MapData so output is stable across runtimes.</summary>
        public Vec3 Rounded() { return new Vec3(Num.R(X), Num.R(Y), Num.R(Z)); }
        public bool Equals(Vec3 o) { return X == o.X && Y == o.Y && Z == o.Z; }
        public override bool Equals(object obj) { return obj is Vec3 && Equals((Vec3)obj); }
        public override int GetHashCode() { return X.GetHashCode() ^ (Y.GetHashCode() << 2) ^ (Z.GetHashCode() >> 2); }
        public override string ToString() { return "(" + X + ", " + Y + ", " + Z + ")"; }
    }

    public struct Cell : IEquatable<Cell>
    {
        public int X, Y;
        public Cell(int x, int y) { X = x; Y = y; }
        public static Cell operator +(Cell a, Cell b) { return new Cell(a.X + b.X, a.Y + b.Y); }
        public bool Equals(Cell o) { return X == o.X && Y == o.Y; }
        public override bool Equals(object obj) { return obj is Cell && Equals((Cell)obj); }
        public override int GetHashCode() { return X * 73856093 ^ Y * 19349663; }
        public int Manhattan(Cell o) { return Math.Abs(X - o.X) + Math.Abs(Y - o.Y); }
        public override string ToString() { return "[" + X + "," + Y + "]"; }
    }

    public struct RectI
    {
        public int X, Y, W, H;
        public RectI(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }
        public int Right { get { return X + W; } }
        public int Top { get { return Y + H; } }
        public int CenterX { get { return X + W / 2; } }
        public int CenterY { get { return Y + H / 2; } }
        public int Area() { return W * H; }
        public bool Contains(int x, int y) { return x >= X && y >= Y && x < X + W && y < Y + H; }
        public RectI Inflate(int m) { return new RectI(X - m, Y - m, W + 2 * m, H + 2 * m); }
        public bool Overlaps(RectI o) { return X < o.Right && o.X < Right && Y < o.Top && o.Y < Top; }
    }

    public static class Num
    {
        /// <summary>Round half away from zero to 4 decimals using only exact IEEE operations (Math.Round differs between runtimes).</summary>
        public static double R(double v) { return Scale(v, 10000.0); }
        public static double R(double v, int digits)
        {
            double s = 1; for (int i = 0; i < digits; i++) s *= 10;
            return Scale(v, s);
        }
        private static double Scale(double v, double s)
        {
            double r = Math.Floor(Math.Abs(v) * s + 0.5) / s;
            return r == 0 ? 0 : v < 0 ? -r : r;
        }
        public static double Clamp(double v, double lo, double hi) { return v < lo ? lo : v > hi ? hi : v; }
        public static double Clamp01(double v) { return Clamp(v, 0, 1); }
        public static int Clamp(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }
        public static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        public static double SmoothStep(double a, double b, double x)
        {
            double t = Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }
    }

    public static class Dirs
    {
        public static readonly int[] X4 = { 1, 0, -1, 0 };
        public static readonly int[] Y4 = { 0, 1, 0, -1 };
        /// <summary>First four are orthogonal, last four diagonal.</summary>
        public static readonly int[] X8 = { 1, 0, -1, 0, 1, -1, -1, 1 };
        public static readonly int[] Y8 = { 0, 1, 0, -1, 1, 1, -1, -1 };
    }
}
