namespace FallIsLife.World
{
    /// <summary>
    /// Platform-stable hashing for level generation. Never use string.GetHashCode or UnityEngine.Random here:
    /// pinned seeds must produce the same layout on every machine and every run.
    /// </summary>
    public static class StableHash
    {
        private const uint FnvOffset = 2166136261u;
        private const uint FnvPrime = 16777619u;
        private const uint MixA = 0x85EBCA6Bu;
        private const uint MixB = 0xC2B2AE35u;
        private const float UintToUnit = 1f / 4294967296f;

        /// <summary>FNV-1a hash of a string.</summary>
        public static uint Hash(string text)
        {
            uint hash = FnvOffset;
            if (text == null)
            {
                return hash;
            }
            foreach (char character in text)
            {
                hash ^= character;
                hash *= FnvPrime;
            }
            return hash;
        }

        /// <summary>Combines integers into one well-mixed hash.</summary>
        public static uint Hash(int a, int b, int c)
        {
            uint hash = FnvOffset;
            hash = (hash ^ (uint)a) * FnvPrime;
            hash = (hash ^ (uint)b) * FnvPrime;
            hash = (hash ^ (uint)c) * FnvPrime;
            return Mix(hash);
        }

        /// <summary>Returns a value in [0, 1) for three integers.</summary>
        public static float Hash01(int a, int b, int c) => Hash(a, b, c) * UintToUnit;

        private static uint Mix(uint hash)
        {
            hash ^= hash >> 16;
            hash *= MixA;
            hash ^= hash >> 13;
            hash *= MixB;
            hash ^= hash >> 16;
            return hash;
        }
    }
}
