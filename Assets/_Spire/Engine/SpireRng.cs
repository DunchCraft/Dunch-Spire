using System.Collections.Generic;

namespace Spire.Engine
{
    /// <summary>
    /// The only source of chance in the game (sfc32). The same seed and the same commands always give the same run.
    /// Tools/ExtractSpireData/golden.mjs runs the original web rules on the same generator to check this port against them.
    /// </summary>
    public sealed class SpireRng
    {
        public uint A, B, C, D;

        public SpireRng(uint seed)
        {
            uint s = seed;
            A = SplitMix(ref s); B = SplitMix(ref s); C = SplitMix(ref s); D = 1;
            for (int i = 0; i < 12; i++) NextUInt();
        }

        private SpireRng(uint a, uint b, uint c, uint d) { A = a; B = b; C = c; D = d; }

        public static SpireRng FromState(uint a, uint b, uint c, uint d) => new SpireRng(a, b, c, d);

        public SpireRng Clone() => new SpireRng(A, B, C, D);

        private static uint SplitMix(ref uint s)
        {
            unchecked
            {
                s += 0x9E3779B9u;
                uint z = s;
                z = (z ^ (z >> 16)) * 0x21F0AAADu;
                z = (z ^ (z >> 15)) * 0x735A2D97u;
                return z ^ (z >> 15);
            }
        }

        public uint NextUInt()
        {
            unchecked
            {
                uint t = A + B + D;
                D += 1;
                A = B ^ (B >> 9);
                B = C + (C << 3);
                C = (C << 21) | (C >> 11);
                C += t;
                return t;
            }
        }

        /// <summary>A number from 0 (included) to 1 (not included).</summary>
        public double NextDouble() => NextUInt() / 4294967296.0;

        /// <summary>A whole number from 0 to n - 1.</summary>
        public int Range(int n) => (int)(NextDouble() * n);

        public bool Chance(double p) => NextDouble() < p;

        /// <summary>A shuffled copy (Fisher-Yates from the end).</summary>
        public List<T> Shuffle<T>(IEnumerable<T> source)
        {
            var r = new List<T>(source);
            for (int i = r.Count - 1; i > 0; i--)
            {
                int j = Range(i + 1);
                (r[i], r[j]) = (r[j], r[i]);
            }
            return r;
        }
    }
}
