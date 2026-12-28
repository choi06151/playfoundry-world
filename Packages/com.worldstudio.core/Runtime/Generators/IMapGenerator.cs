using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>
    /// Turns a resolved spec into a structural map: layout graph, geometry source (grid / terrain / voxels / platforms), spawn and goal.
    /// Must be a pure function of (spec, seed): no clock, no System.Random, no static mutable state, no file access.
    /// Gameplay content, props and lights are added by later pipeline stages.
    /// </summary>
    public interface IMapGenerator
    {
        string Id { get; }
        /// <summary>Bump whenever output for an existing seed changes.</summary>
        string Version { get; }
        IReadOnlyList<string> MapTypes { get; }
        /// <summary>Throws <see cref="GenerationException"/> when this seed cannot satisfy the spec.</summary>
        MapData Generate(LevelSpec spec, long seed);
    }

    public class GenerationException : Exception
    {
        public GenerationException(string message) : base(message) { }
    }

    /// <summary>Spec problem the caller must fix; retrying with another seed will not help.</summary>
    public sealed class SpecException : GenerationException
    {
        public SpecException(string message) : base(message) { }
    }

    public static class MapFactory
    {
        public static MapData New(LevelSpec spec, long seed, IMapGenerator g)
        {
            return new MapData
            {
                LevelName = spec.LevelName, MapType = spec.MapType, Theme = spec.Theme, ArtStyle = spec.ArtStyle, Seed = seed,
                Player = spec.PlayerProfile ?? new PlayerProfile(), Camera = spec.Camera ?? new CameraProfile(),
                Generator = new GeneratorInfo { Id = g.Id, Version = g.Version }
            };
        }
    }
}
