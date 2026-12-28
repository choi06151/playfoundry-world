using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>
    /// Deterministic PCG32 generator. Never use System.Random or UnityEngine.Random in generators:
    /// their sequences are not guaranteed across runtimes.
    /// Use <see cref="Fork"/> to give each stage its own stream so that editing one stage does not shift the others.
    /// </summary>
    public sealed class Rng
    {
        private ulong _state;
        private readonly ulong _inc;
        private readonly ulong _seed;

        public Rng(ulong seed, ulong stream = 0xda3e39cb94b95bdbUL)
        {
            _seed = seed;
            _inc = (stream << 1) | 1UL;
            _state = 0;
            NextUInt();
            _state += Hash.Mix(seed);
            NextUInt();
        }

        public Rng(long seed) : this(unchecked((ulong)seed)) { }

        /// <summary>Independent stream derived from the original seed and a name (not from the current position).</summary>
        public Rng Fork(string name) { return new Rng(_seed, Hash.Fnv64(name)); }
        public Rng Fork(string name, int index) { return new Rng(Hash.Combine(_seed, (ulong)(uint)index), Hash.Fnv64(name)); }

        public uint NextUInt()
        {
            unchecked
            {
                ulong old = _state;
                _state = old * 6364136223846793005UL + _inc;
                uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
                int rot = (int)(old >> 59);
                return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
            }
        }

        /// <summary>Uniform double in [0,1).</summary>
        public double Next() { return NextUInt() / 4294967296.0; }
        public double Range(double min, double max) { return min + (max - min) * Next(); }

        /// <summary>Uniform int in [min, maxExclusive), unbiased.</summary>
        public int Range(int min, int maxExclusive)
        {
            if (maxExclusive <= min) return min;
            uint span = (uint)(maxExclusive - min);
            uint limit = uint.MaxValue - uint.MaxValue % span;
            uint r;
            do { r = NextUInt(); } while (r >= limit);
            return min + (int)(r % span);
        }

        public int RangeInclusive(int min, int max) { return Range(min, max + 1); }
        public bool Chance(double p) { return Next() < p; }
        public T Pick<T>(IReadOnlyList<T> items) { return items[Range(0, items.Count)]; }

        public void Shuffle<T>(IList<T> items)
        {
            for (int i = items.Count - 1; i > 0; i--)
            {
                int j = Range(0, i + 1);
                T t = items[i]; items[i] = items[j]; items[j] = t;
            }
        }

        public int WeightedIndex(IReadOnlyList<double> weights)
        {
            double total = 0;
            for (int i = 0; i < weights.Count; i++) total += Math.Max(0, weights[i]);
            if (total <= 0) return -1;
            double r = Next() * total;
            for (int i = 0; i < weights.Count; i++)
            {
                double w = Math.Max(0, weights[i]);
                if (w <= 0) continue;
                r -= w;
                if (r < 0) return i;
            }
            for (int i = weights.Count - 1; i >= 0; i--) if (weights[i] > 0) return i;
            return -1;
        }
    }

    public static class Hash
    {
        public static ulong Fnv64(string s)
        {
            unchecked
            {
                ulong h = 14695981039346656037UL;
                foreach (char c in s)
                {
                    h = (h ^ (byte)(c & 0xff)) * 1099511628211UL;
                    h = (h ^ (byte)(c >> 8)) * 1099511628211UL;
                }
                return h;
            }
        }

        public static ulong Mix(ulong z)
        {
            unchecked
            {
                z += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        public static ulong Combine(ulong a, ulong b) { return Mix(a ^ Mix(b)); }

        /// <summary>Seed of candidate i. Candidate 0 keeps the user's seed so a single-candidate run is what the user asked for.</summary>
        public static long CandidateSeed(long seed, int index)
        {
            return index == 0 ? seed : (long)(Combine((ulong)seed, (ulong)index) & 0x7fffffffUL);
        }

        public static string Sha256(string text) { return Sha256(System.Text.Encoding.UTF8.GetBytes(text)); }

        public static string Sha256(byte[] data)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] h = sha.ComputeHash(data);
                var sb = new System.Text.StringBuilder(64);
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
