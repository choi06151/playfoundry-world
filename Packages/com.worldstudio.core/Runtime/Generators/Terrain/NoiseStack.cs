using System;
using WorldStudio.Core.ThirdParty;

namespace WorldStudio.Core
{
    /// <summary>
    /// Named, seeded fractal noises on top of FastNoiseLiteD. Input in metres, <c>wavelength</c> is the size of the
    /// largest feature in metres. Instances are immutable after creation and therefore safe to share.
    /// </summary>
    public sealed class NoiseStack
    {
        private readonly FastNoiseLiteD _n;
        private readonly FastNoiseLiteD _warp;

        private NoiseStack(FastNoiseLiteD n, FastNoiseLiteD warp) { _n = n; _warp = warp; }

        public static int SeedOf(ulong seed, string name) { return (int)(Hash.Combine(seed, Hash.Fnv64(name)) & 0x3fffffff); }

        private static FastNoiseLiteD Make(ulong seed, string name, FastNoiseLiteD.NoiseType type, double wavelength, FastNoiseLiteD.FractalType fractal, int octaves, double gain)
        {
            var n = new FastNoiseLiteD(SeedOf(seed, name));
            n.SetNoiseType(type);
            n.SetFrequency(1.0 / wavelength);
            n.SetFractalType(octaves > 1 || fractal == FastNoiseLiteD.FractalType.Ridged ? fractal : FastNoiseLiteD.FractalType.None);
            n.SetFractalOctaves(octaves);
            n.SetFractalGain(gain);
            return n;
        }

        public static NoiseStack Perlin(ulong seed, string name, double wavelength, int octaves = 4, double gain = 0.5)
        { return new NoiseStack(Make(seed, name, FastNoiseLiteD.NoiseType.Perlin, wavelength, FastNoiseLiteD.FractalType.FBm, octaves, gain), null); }

        public static NoiseStack Simplex(ulong seed, string name, double wavelength, int octaves = 4, double gain = 0.5)
        { return new NoiseStack(Make(seed, name, FastNoiseLiteD.NoiseType.OpenSimplex2, wavelength, FastNoiseLiteD.FractalType.FBm, octaves, gain), null); }

        /// <summary>Sharp crests at +1, broad valleys towards -1.</summary>
        public static NoiseStack Ridged(ulong seed, string name, double wavelength, int octaves = 5, double gain = 0.5)
        { return new NoiseStack(Make(seed, name, FastNoiseLiteD.NoiseType.OpenSimplex2, wavelength, FastNoiseLiteD.FractalType.Ridged, octaves, gain), null); }

        public static NoiseStack Cellular(ulong seed, string name, double wavelength)
        { return new NoiseStack(Make(seed, name, FastNoiseLiteD.NoiseType.Cellular, wavelength, FastNoiseLiteD.FractalType.None, 1, 0.5), null); }

        /// <summary>Same noise with its input displaced by up to <paramref name="amplitude"/> metres.</summary>
        public NoiseStack Warped(ulong seed, string name, double wavelength, double amplitude, int octaves = 3)
        {
            var w = new FastNoiseLiteD(SeedOf(seed, name));
            w.SetDomainWarpType(FastNoiseLiteD.DomainWarpType.OpenSimplex2);
            w.SetFrequency(1.0 / wavelength);
            w.SetDomainWarpAmp(amplitude);
            w.SetFractalType(FastNoiseLiteD.FractalType.DomainWarpProgressive);
            w.SetFractalOctaves(octaves);
            return new NoiseStack(_n, w);
        }

        /// <summary>About -1..1.</summary>
        public double At(double x, double y)
        {
            if (_warp != null) _warp.DomainWarp(ref x, ref y);
            return _n.GetNoise(x, y);
        }

        public double At(double x, double y, double z)
        {
            if (_warp != null) _warp.DomainWarp(ref x, ref y, ref z);
            return _n.GetNoise(x, y, z);
        }

        /// <summary>0..1.</summary>
        public double At01(double x, double y) { return Num.Clamp01(At(x, y) * 0.5 + 0.5); }
    }
}
