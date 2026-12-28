using System;

namespace WorldStudio.Core
{
    /// <summary>
    /// 2-edge Wang tiling: 16 tiles, one per combination of two edge colours. Tile index = N + 2E + 4S + 8W where a set bit is colour 1.
    /// Edges are coloured first and tiles read off them, so neighbours always agree and no search is needed.
    /// </summary>
    public static class WangTiler
    {
        public const int N = 1, E = 2, S = 4, W = 8;

        /// <summary>Random aperiodic tiling, row-major, y up.</summary>
        /// <param name="p">Probability of colour 1 on an edge.</param>
        /// <param name="border">Colour of the outer edges (0/1), or -1 for random.</param>
        public static int[] Generate(int width, int height, Rng rng, double p = 0.5, int border = -1)
        {
            // vertical[x + y*(w+1)]: edge on the west side of cell x. horizontal[x + y*w]: edge on the south side of cell y.
            var vertical = new int[(width + 1) * height];
            var horizontal = new int[width * (height + 1)];
            for (int y = 0; y < height; y++)
                for (int x = 0; x <= width; x++)
                {
                    int c = rng.Chance(p) ? 1 : 0;
                    vertical[y * (width + 1) + x] = border >= 0 && (x == 0 || x == width) ? border : c;
                }
            for (int y = 0; y <= height; y++)
                for (int x = 0; x < width; x++)
                {
                    int c = rng.Chance(p) ? 1 : 0;
                    horizontal[y * width + x] = border >= 0 && (y == 0 || y == height) ? border : c;
                }
            var tiles = new int[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    tiles[y * width + x] = horizontal[(y + 1) * width + x] * N + vertical[y * (width + 1) + x + 1] * E
                                         + horizontal[y * width + x] * S + vertical[y * (width + 1) + x] * W;
            return tiles;
        }

        /// <summary>Tile index of a cell that joins every 4-neighbour for which <paramref name="same"/> holds (roads, rivers, fences).</summary>
        public static int EdgeMask(int x, int y, Func<int, int, bool> same)
        {
            return (same(x, y + 1) ? N : 0) | (same(x + 1, y) ? E : 0) | (same(x, y - 1) ? S : 0) | (same(x - 1, y) ? W : 0);
        }

        /// <summary>True when every pair of neighbouring tiles agrees on the colour of the shared edge.</summary>
        public static bool Matches(int[] tiles, int width, int height)
        {
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int t = tiles[y * width + x];
                    if (x + 1 < width && ((t & E) != 0) != ((tiles[y * width + x + 1] & W) != 0)) return false;
                    if (y + 1 < height && ((t & N) != 0) != ((tiles[(y + 1) * width + x] & S) != 0)) return false;
                }
            return true;
        }
    }
}
