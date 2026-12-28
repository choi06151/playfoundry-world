using System;
using System.IO;
using System.IO.Compression;

namespace WorldStudio.Core
{
    /// <summary>Tiny RGB canvas with a PNG encoder, so previews need neither a GPU nor an image library.</summary>
    public sealed class Raster
    {
        public readonly int W, H; private readonly byte[] _p;
        public Raster(int w, int h, double r = 0.06, double g = 0.065, double b = 0.08) { W = w; H = h; _p = new byte[w * h * 3]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) Set(x, y, r, g, b); }
        private static byte B(double v) { return (byte)Num.Clamp(v * 255 + 0.5, 0, 255); }
        public void Set(int x, int y, double r, double g, double b) { if (x < 0 || y < 0 || x >= W || y >= H) return; int i = (y * W + x) * 3; _p[i] = B(r); _p[i + 1] = B(g); _p[i + 2] = B(b); }
        public void Blend(int x, int y, double[] c, double a) { if (x < 0 || y < 0 || x >= W || y >= H) return; int i = (y * W + x) * 3; for (int k = 0; k < 3; k++) _p[i + k] = B(_p[i + k] / 255.0 * (1 - a) + c[k] * a); }
        public void Rect(double x0, double y0, double x1, double y1, double[] c, double a = 1) { for (int y = (int)Math.Floor(Math.Min(y0, y1)); y < Math.Ceiling(Math.Max(y0, y1)); y++) for (int x = (int)Math.Floor(Math.Min(x0, x1)); x < Math.Ceiling(Math.Max(x0, x1)); x++) Blend(x, y, c, a); }
        public void Disc(double cx, double cy, double r, double[] c, double a = 1) { for (int y = (int)(cy - r - 1); y <= cy + r + 1; y++) for (int x = (int)(cx - r - 1); x <= cx + r + 1; x++) { double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)); double k = Num.Clamp01(r - d + 0.5); if (k > 0) Blend(x, y, c, a * k); } }
        public void Line(double x0, double y0, double x1, double y1, double w, double[] c, double a = 1) { double d = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)); int n = Math.Max(1, (int)(d / 0.7)); for (int i = 0; i <= n; i++) Disc(x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n, w / 2, c, a); }
        public byte[] Png()
        {
            var raw = new byte[(W * 3 + 1) * H]; for (int y = 0; y < H; y++) Buffer.BlockCopy(_p, y * W * 3, raw, y * (W * 3 + 1) + 1, W * 3);
            using (var ms = new MemoryStream())
            {
                ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8); var h = new byte[13]; Be(h, 0, (uint)W); Be(h, 4, (uint)H); h[8] = 8; h[9] = 2; Chunk(ms, "IHDR", h);
                using (var z = new MemoryStream()) { z.WriteByte(0x78); z.WriteByte(0x9C); using (var d = new DeflateStream(z, CompressionLevel.Optimal, true)) d.Write(raw, 0, raw.Length); uint a = 1, b = 0; foreach (byte v in raw) { a = (a + v) % 65521; b = (b + a) % 65521; } var ad = new byte[4]; Be(ad, 0, (b << 16) | a); z.Write(ad, 0, 4); Chunk(ms, "IDAT", z.ToArray()); }
                Chunk(ms, "IEND", new byte[0]); return ms.ToArray();
            }
        }
        private static void Be(byte[] a, int i, uint v) { a[i] = (byte)(v >> 24); a[i + 1] = (byte)(v >> 16); a[i + 2] = (byte)(v >> 8); a[i + 3] = (byte)v; }
        private static readonly uint[] Crc = Table(); private static uint[] Table() { var t = new uint[256]; for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; t[n] = c; } return t; }
        private static void Chunk(Stream s, string type, byte[] d) { var b = new byte[4]; Be(b, 0, (uint)d.Length); s.Write(b, 0, 4); var t = System.Text.Encoding.ASCII.GetBytes(type); s.Write(t, 0, 4); s.Write(d, 0, d.Length); uint c = 0xFFFFFFFF; foreach (byte v in t) c = Crc[(c ^ v) & 0xFF] ^ (c >> 8); foreach (byte v in d) c = Crc[(c ^ v) & 0xFF] ^ (c >> 8); Be(b, 0, c ^ 0xFFFFFFFF); s.Write(b, 0, 4); }
    }
}
