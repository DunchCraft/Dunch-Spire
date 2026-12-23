using System;
using System.Numerics;

namespace Spire.Engine
{
    /// <summary>Number rules that differ between JavaScript and C#, so every rounding matches the original game.</summary>
    public static class JsMath
    {
        /// <summary>Halves round up (2.5 to 3, -2.5 to -2), unlike Math.Round.</summary>
        public static int Round(double x)
        {
            double f = Math.Floor(x);
            return (int)(x - f >= 0.5 ? f + 1 : f);
        }

        public static int Floor(double x) => (int)Math.Floor(x);
        public static int Ceil(double x) => (int)Math.Ceiling(x);

        /// <summary>a || b for numbers: b when a is 0.</summary>
        public static int Or(int a, int b) => a != 0 ? a : b;

        /// <summary>Number(x.toFixed(3)) for the map's 0..1 positions: rounds the exact binary value, not its decimal print.</summary>
        public static double Fixed3(double x)
        {
            if (x < 0) return -Fixed3(-x);
            if (x == 0) return 0;
            long bits = BitConverter.DoubleToInt64Bits(x);
            int exp = (int)((bits >> 52) & 0x7FF) - 1075;
            BigInteger mant = (bits & 0xFFFFFFFFFFFFFL) | 0x10000000000000L;
            if (exp >= 0) return x;
            BigInteger den = BigInteger.One << -exp;
            BigInteger n = BigInteger.DivRem(mant * 1000, den, out var rem);
            if (rem * 2 >= den) n += 1;
            return (double)n / 1000.0;
        }
    }
}
