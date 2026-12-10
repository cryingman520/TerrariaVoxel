using System;

namespace TerrariaVoxel_Dev.Engine.World
{
    /// <summary>java.util.Random-compatible LCG (same algorithm Minecraft uses for legacy world gen).</summary>
    public sealed class JavaRandom
    {
        private long _seed;

        public JavaRandom(long seed) => SetSeed(seed);
        public void SetSeed(long seed) => _seed = (seed ^ 0x5DEECE66DL) & ((1L << 48) - 1);

        private int Next(int bits)
        {
            _seed = (_seed * 0x5DEECE66DL + 0xBL) & ((1L << 48) - 1);
            return (int)((ulong)_seed >> (48 - bits));
        }

        public int NextInt() => Next(32);

        public int NextInt(int bound)
        {
            if (bound <= 0) return 0;
            if ((bound & -bound) == bound) return (int)((bound * (long)Next(31)) >> 31);
            int bits, val;
            do
            {
                bits = Next(31);
                val = bits % bound;
            } while (bits - val + (bound - 1) < 0);
            return val;
        }

        public long NextLong() => ((long)Next(32) << 32) + Next(32);
        public float NextFloat() => Next(24) / (float)(1 << 24);
        public double NextDouble() => (((long)Next(26) << 27) + Next(27)) * (1.0 / (1L << 53));
        public bool NextBool() => Next(1) != 0;

        /// <summary>Per-chunk decoration seed as in Java's WorldgenRandom.setDecorationSeed-style mixing.</summary>
        public static long ChunkSeed(long worldSeed, int cx, int cz, long salt = 0)
        {
            var r = new JavaRandom(worldSeed);
            long a = r.NextLong() | 1L, b = r.NextLong() | 1L;
            return (cx * a + cz * b) ^ worldSeed ^ salt;
        }
    }

    /// <summary>Ken Perlin's improved noise, as used by Minecraft's ImprovedNoise.</summary>
    public sealed class ImprovedNoise
    {
        private readonly byte[] _p = new byte[512];
        private readonly double _xo, _yo, _zo;

        public ImprovedNoise(JavaRandom random)
        {
            _xo = random.NextDouble() * 256.0;
            _yo = random.NextDouble() * 256.0;
            _zo = random.NextDouble() * 256.0;
            for (int i = 0; i < 256; i++) _p[i] = (byte)i;
            for (int i = 0; i < 256; i++)
            {
                int j = random.NextInt(256 - i);
                byte t = _p[i];
                _p[i] = _p[i + j];
                _p[i + j] = t;
            }
            for (int i = 0; i < 256; i++) _p[i + 256] = _p[i];
        }

        private static double Fade(double t) => t * t * t * (t * (t * 6 - 15) + 10);
        private static double Lerp(double t, double a, double b) => a + t * (b - a);

        private static double Grad(int hash, double x, double y, double z)
        {
            int h = hash & 15;
            double u = h < 8 ? x : y;
            double v = h < 4 ? y : (h == 12 || h == 14 ? x : z);
            return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
        }

        /// <summary>Roughly in [-1, 1].</summary>
        public double Sample(double x, double y, double z)
        {
            x += _xo; y += _yo; z += _zo;
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), zi = (int)Math.Floor(z);
            x -= xi; y -= yi; z -= zi;
            int X = xi & 255, Y = yi & 255, Z = zi & 255;
            double u = Fade(x), v = Fade(y), w = Fade(z);
            int A = _p[X] + Y, AA = _p[A] + Z, AB = _p[A + 1] + Z;
            int Bq = _p[X + 1] + Y, BA = _p[Bq] + Z, BB = _p[Bq + 1] + Z;
            return Lerp(w,
                Lerp(v, Lerp(u, Grad(_p[AA], x, y, z), Grad(_p[BA], x - 1, y, z)),
                        Lerp(u, Grad(_p[AB], x, y - 1, z), Grad(_p[BB], x - 1, y - 1, z))),
                Lerp(v, Lerp(u, Grad(_p[AA + 1], x, y, z - 1), Grad(_p[BA + 1], x - 1, y, z - 1)),
                        Lerp(u, Grad(_p[AB + 1], x, y - 1, z - 1), Grad(_p[BB + 1], x - 1, y - 1, z - 1))));
        }
    }

    /// <summary>Sum of octaves; frequency doubles and amplitude halves per octave (Minecraft PerlinNoise).</summary>
    public sealed class OctaveNoise
    {
        private readonly ImprovedNoise[] _octaves;

        public OctaveNoise(JavaRandom random, int octaves)
        {
            _octaves = new ImprovedNoise[octaves];
            for (int i = 0; i < octaves; i++) _octaves[i] = new ImprovedNoise(random);
        }

        /// <summary>Normalised to roughly [-1, 1].</summary>
        public double Sample(double x, double y, double z)
        {
            double sum = 0, amp = 1, freq = 1, norm = 0;
            foreach (var o in _octaves)
            {
                sum += o.Sample(x * freq, y * freq, z * freq) * amp;
                norm += amp;
                amp *= 0.5;
                freq *= 2.0;
            }
            return sum / norm;
        }

        public double Sample2(double x, double z) => Sample(x, 0.0, z);
    }

    public static class Hash
    {
        public static uint Mix(int x, int y, int z, long seed)
        {
            unchecked
            {
                ulong h = (ulong)seed * 0x9E3779B97F4A7C15UL;
                h ^= (ulong)(uint)x * 0xBF58476D1CE4E5B9UL;
                h = (h ^ (h >> 31)) * 0x94D049BB133111EBUL;
                h ^= (ulong)(uint)y * 0x9E3779B97F4A7C15UL;
                h = (h ^ (h >> 29)) * 0xBF58476D1CE4E5B9UL;
                h ^= (ulong)(uint)z * 0x94D049BB133111EBUL;
                h ^= h >> 32;
                return (uint)h;
            }
        }

        public static float Rand(int x, int y, int z, long seed) => (Mix(x, y, z, seed) & 0xFFFFFF) / 16777216f;
    }
}
