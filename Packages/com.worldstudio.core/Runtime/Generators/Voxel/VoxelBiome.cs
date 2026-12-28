using System;

namespace WorldStudio.Core
{
    /// <summary>Terrain and planting parameters of a voxel biome. Heights in voxels relative to the sea level.</summary>
    public sealed class VoxelBiome
    {
        public string Name;
        public double Base, Hills, Ridges, Overhang;
        /// <summary>How deep basins cut into it (they become lakes).</summary>
        public double Lakes;
        /// <summary>Chance of a tree per 4x4 cell inside a grove.</summary>
        public double Trees;
        /// <summary>oak | pine | cactus</summary>
        public string Tree = "oak";
        public byte Top = VoxelPalette.Grass, Filler = VoxelPalette.Dirt;

        /// <summary>Known names: plains, forest, snow, desert, swamp, mountains. Others are matched by keyword and keep their name.</summary>
        public static VoxelBiome For(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            Func<string, bool> has = k => n.IndexOf(k, StringComparison.Ordinal) >= 0;
            if (has("snow") || has("ice") || has("tundra") || has("frost") || has("frozen") || has("winter"))
                return new VoxelBiome { Name = name, Base = 9, Hills = 5, Ridges = 15, Overhang = 3, Lakes = 3, Trees = 0.40, Tree = "pine", Top = VoxelPalette.Snow };
            if (has("desert") || has("sand") || has("beach") || has("dune"))
                return new VoxelBiome { Name = name, Base = 5, Hills = 5, Ridges = 2, Overhang = 1, Lakes = 3, Trees = 0.16, Tree = "cactus", Top = VoxelPalette.Sand, Filler = VoxelPalette.Sandstone };
            if (has("swamp") || has("marsh") || has("bog"))
                return new VoxelBiome { Name = name, Base = 1.6, Hills = 2, Ridges = 0, Overhang = 0.5, Lakes = 2, Trees = 0.45, Top = VoxelPalette.ForestGrass, Filler = VoxelPalette.Mud };
            if (has("mountain") || has("rock") || has("volcan") || has("highland") || has("cliff"))
                return new VoxelBiome { Name = name, Base = 9, Hills = 5, Ridges = 20, Overhang = 4, Lakes = 0, Trees = 0.14, Tree = "pine", Top = VoxelPalette.Stone, Filler = VoxelPalette.Stone };
            if (has("forest") || has("jungle") || has("wood") || has("taiga"))
                return new VoxelBiome { Name = name, Base = 5.5, Hills = 7, Ridges = 2, Overhang = 1.5, Lakes = 5, Trees = 0.95, Tree = has("taiga") ? "pine" : "oak", Top = VoxelPalette.ForestGrass };
            return new VoxelBiome { Name = name, Base = 3.5, Hills = 3.5, Ridges = 0, Overhang = 0.5, Lakes = 5.5, Trees = 0.10 };
        }
    }
}
