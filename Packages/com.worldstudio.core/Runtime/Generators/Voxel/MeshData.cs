using System.Collections.Generic;

namespace WorldStudio.Core
{
    public enum VoxelLayer { Solid, Water }

    /// <summary>
    /// Engine-neutral triangle mesh in world metres. Front faces are clockwise when seen from outside in a left-handed Y-up
    /// engine (Unity), i.e. cross(b - a, c - a) points outward. Right-handed targets must flip the winding.
    /// </summary>
    public sealed class MeshData
    {
        /// <summary>x,y,z per vertex.</summary>
        public double[] Vertices = new double[0];
        /// <summary>x,y,z per vertex, unit length.</summary>
        public double[] Normals = new double[0];
        public int[] Triangles = new int[0];
        /// <summary>Palette index per vertex (look up a colour with <see cref="VoxelPalette.Color"/>).</summary>
        public int[] VertexPalette = new int[0];
        /// <summary>Palette index per triangle, for one submesh per material.</summary>
        public int[] TrianglePalette = new int[0];
        public int VertexCount { get { return Vertices.Length / 3; } }
        public int TriangleCount { get { return Triangles.Length / 3; } }
        public Vec3 Vertex(int i) { return new Vec3(Vertices[3 * i], Vertices[3 * i + 1], Vertices[3 * i + 2]); }
        public Vec3 Normal(int i) { return new Vec3(Normals[3 * i], Normals[3 * i + 1], Normals[3 * i + 2]); }

        internal sealed class Builder
        {
            public readonly List<double> V = new List<double>(), N = new List<double>();
            public readonly List<int> T = new List<int>(), VP = new List<int>(), TP = new List<int>();
            public int Add(double x, double y, double z, double nx, double ny, double nz, int palette)
            {
                V.Add(x); V.Add(y); V.Add(z); N.Add(nx); N.Add(ny); N.Add(nz); VP.Add(palette);
                return VP.Count - 1;
            }
            public void Tri(int a, int b, int c, int palette) { T.Add(a); T.Add(b); T.Add(c); TP.Add(palette); }
            public MeshData Build()
            { return new MeshData { Vertices = V.ToArray(), Normals = N.ToArray(), Triangles = T.ToArray(), VertexPalette = VP.ToArray(), TrianglePalette = TP.ToArray() }; }
        }
    }
}
