namespace Jump_Bruteforcer
{
    /// <summary>
    /// Sparse direct-address set for quantized search states. A plane is allocated
    /// only when a Flags/VSpeed combination is first encountered.
    /// </summary>
    internal sealed class VisitedStateSet
    {
        private const int QuantizedHeight = (Map.HEIGHT - 1) * 10 + 1;
        private const int PositionCount = Map.WIDTH * QuantizedHeight;
        private const int WordsPerPlane = (PositionCount + 63) / 64;
        private const int MinQuantizedVSpeed = -94;
        private const int MaxQuantizedVSpeed = 94;
        private const int VSpeedCount = MaxQuantizedVSpeed - MinQuantizedVSpeed + 1;
        // Five physics flags, no-cactus release state and Jtool jump hold.
        private const int FlagCount = 128;

        // Grow to include the jump latch only for maps using Jtool vines.
        private ulong[]?[] planes = new ulong[64 * VSpeedCount][];
        private HashSet<ulong>? overflow;
        private readonly HashSet<ulong>? fineKeys;
        // One bit per counter value, including arrivals on the same sprite
        // with different times remaining until the next change.
        private readonly Dictionary<ulong, uint>? clocks;

        public VisitedStateSet(bool fine = false, bool timed = false)
        {
            if (timed) clocks = new();
            else if (fine) fineKeys = new();
        }

        public int Count { get; private set; }
        public int AllocatedPlaneCount { get; private set; }
        public long BitmapBytes => (long)AllocatedPlaneCount * WordsPerPlane * sizeof(ulong);
        public int OverflowCount => overflow?.Count ?? 0;

        public void Clear()
        {
            for (int i = 0; i < planes.Length; i++)
            {
                if (planes[i] is { } plane) Array.Clear(plane);
            }
            overflow?.Clear();
            fineKeys?.Clear();
            clocks?.Clear();
            Count = 0;
        }

        public bool Add(ulong key, byte tick = 0)
        {
            if (clocks != null)
            {
                ref uint seen = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(clocks, key, out _);
                uint bit = 1u << tick;
                if ((seen & bit) != 0) return false;
                seen |= bit;
                Count++;
                return true;
            }
            return AddSpatial(key);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal bool AddSpatial(ulong key)
        {
            System.Diagnostics.Debug.Assert(clocks == null);
            if (fineKeys != null)
            {
                if (!fineKeys.Add(key)) return false;
                Count++;
                return true;
            }
            int x = (int)(key & 0x3ffUL);
            int quantizedY = (int)((key >> 10) & 0x1fffUL);
            int quantizedVSpeed = unchecked((int)(uint)(key >> 23));
            // Include the high tag so directional vine contacts go to the sparse set.
            int flags = (int)(key >> 55);

            if ((uint)x >= Map.WIDTH || (uint)quantizedY >= QuantizedHeight ||
                quantizedVSpeed < MinQuantizedVSpeed || quantizedVSpeed > MaxQuantizedVSpeed ||
                (uint)flags >= FlagCount)
            {
                return AddOverflow(key);
            }

            int planeIndex = flags * VSpeedCount + quantizedVSpeed - MinQuantizedVSpeed;
            if (planeIndex >= planes.Length) Array.Resize(ref planes, FlagCount * VSpeedCount);
            ulong[] plane = planes[planeIndex] ?? AllocatePlane(planeIndex);

            int bitIndex = quantizedY * Map.WIDTH + x;
            ref ulong word = ref plane[bitIndex >> 6];
            ulong mask = 1UL << (bitIndex & 63);
            if ((word & mask) != 0) return false;
            word |= mask;
            Count++;
            return true;
        }

        private ulong[] AllocatePlane(int index)
        {
            AllocatedPlaneCount++;
            return planes[index] = new ulong[WordsPerPlane];
        }

        private bool AddOverflow(ulong key)
        {
            overflow ??= new HashSet<ulong>();
            if (!overflow.Add(key)) return false;
            Count++;
            return true;
        }
    }
}
