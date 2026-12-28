using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Jump_Bruteforcer
{
    internal readonly record struct VineDistances(
        VineDistance LeftFacingRight,
        VineDistance LeftFacingLeft,
        VineDistance RightFacingRight,
        VineDistance RightFacingLeft)
    {
        public VineDistance Left(bool facingRight) => facingRight ? LeftFacingRight : LeftFacingLeft;
        public VineDistance Right(bool facingRight) => facingRight ? RightFacingRight : RightFacingLeft;
    }

    public class CollisionMap
    {
        private const int VineVariantCount = 4;
        private const int PixelCount = Map.WIDTH * Map.MaskHeight;

        // Time-independent obstacles for the distance tables. A pixel that
        // opens during either half-cycle must remain reachable in the bound.
        public CollisionType[,] Collision { get; init; }
        public List<Object> Platforms { get; init; }

        /// <summary>
        /// True when the map contains at least one vine pixel. FacingRight is only
        /// observable through the vine distance lookups, so a map without vines can
        /// leave it out of the search key.
        /// </summary>
        public bool HasVines { get; private init; }
        public bool JtoolPhysics { get; private set; }
        public bool JtoolVines => JtoolPhysics && HasVines;
        internal int InvertedOffset => JtoolPhysics ? 4 : 3;
        private int ProbeHeight => JtoolPhysics ? Map.MaskHeight : Map.HEIGHT;

        // Share the read-only geometry. A replay or a second search may still
        // need the original vine rules for exactly the same map.
        public CollisionMap WithJtoolVines(bool enabled = true) => WithJtoolPhysics(enabled);

        public CollisionMap WithJtoolPhysics(bool enabled = true)
        {
            if (JtoolPhysics == enabled) return this;
            var copy = (CollisionMap)MemberwiseClone();
            copy.JtoolPhysics = enabled;
            return copy;
        }

        private readonly CollisionType[] collisionCells;
        private readonly CollisionType[]? secondCells;
        public bool HasApples => secondCells != null;
        private readonly VineDistance[] vineDistanceCells;
        public readonly HashSet<(int x, int y)> goalPixels;
        internal IReadOnlyDictionary<(int, int), Object?>? WarpOwners { get; init; }

        // Never swap exits while simplifying. Without unambiguous object
        // identity (including hand-built collision maps), keep the exact pixel.
        internal bool SameWarp(State original, State candidate)
        {
            var a = (original.X, Row: WarpRow(original));
            var b = (candidate.X, Row: WarpRow(candidate));
            if (a == b) return onWarp(a.X, a.Row);
            return WarpOwners != null && WarpOwners.TryGetValue(a, out var owner) && owner != null &&
                WarpOwners.TryGetValue(b, out var other) && ReferenceEquals(owner, other);
        }

        public CollisionMap(CollisionType[,]? Collision, List<Object>? Platforms, VineDistance[,,] vineDistances)
            : this(Collision, Platforms, vineDistances, null) { }

        internal CollisionMap(CollisionType[,]? Collision, List<Object>? Platforms, VineDistance[,,] vineDistances, byte[]? apples)
        {
            this.Collision = Collision ?? new CollisionType[Map.WIDTH, Map.HEIGHT];
            this.Platforms = Platforms ?? new List<Object>();
            collisionCells = new CollisionType[PixelCount];
            if (apples != null) secondCells = new CollisionType[PixelCount];
            vineDistanceCells = new VineDistance[PixelCount * VineVariantCount];
            this.goalPixels = new();
            for (int y = 0; y < this.Collision.GetLength(1); y++)
            {
                for (int x = 0; x < Map.WIDTH; x++)
                {
                    int pixelIndex = PixelIndex(x, y);
                    CollisionType collision = this.Collision[x, y];
                    collisionCells[pixelIndex] = collision;
                    if (apples != null)
                    {
                        byte mask = apples[pixelIndex];
                        secondCells![pixelIndex] = collision;
                        if ((mask & 1) != 0) collisionCells[pixelIndex] |= CollisionType.Killer;
                        if ((mask & 2) != 0) secondCells[pixelIndex] |= CollisionType.Killer;
                        if (mask == 3) this.Collision[x, y] |= CollisionType.Killer;
                    }
                    if (y < Map.HEIGHT && (collision & CollisionType.Warp) != CollisionType.None)
                    {
                        goalPixels.Add((x, y));
                    }

                    int vineIndex = pixelIndex * VineVariantCount;
                    for (int variant = 0; variant < VineVariantCount; variant++)
                    {
                        VineDistance distance = vineDistances[x, y, variant];
                        vineDistanceCells[vineIndex + variant] = distance;
                        if (distance != VineDistance.FAR)
                        {
                            HasVines = true;
                        }
                    }

                }
            }

        }
        internal bool ReachesGoal(int x, int row, (int x, int y) goal) =>
            (Math.Abs(x - goal.x) <= 1 && row == goal.y) || onWarp(x, row);

        // A manually selected coordinate describes the origin. A warp checks the mask.
        private int WarpRow(in State state) => state.RoundedY +
            (JtoolPhysics && (state.Flags & Bools.ParentInvertedGravity) != 0 ? 4 : 0);

        internal bool OnWarp(in State state) => onWarp(state.X, WarpRow(state));
        internal bool ReachesGoal(in State state, (int x, int y) goal) =>
            (Math.Abs(state.X - goal.x) <= 1 && state.RoundedY == goal.y) || OnWarp(state);

        public bool onWarp(int x, double y)
        {
            int yRounded = (int)Math.Round(y);
            return (uint)x < Map.WIDTH && (uint)yRounded < ProbeHeight &&
                (collisionCells[PixelIndex(x, yRounded)] & CollisionType.Warp) != CollisionType.None;
        }
        public VineDistance GetVineDistance(int x, double y, ObjectType vine, bool facingRight)        {
            var distances = GetVineDistances(x, y);
            return vine == ObjectType.VineRight ? distances.Right(facingRight) : distances.Left(facingRight);
        }

        internal VineDistances GetVineDistances(int x, double y)        {
            int yRounded = (int)Math.Round(y);
            if ((uint)x >= Map.WIDTH || (uint)yRounded >= ProbeHeight)
            {
                return default;
            }

            int index = PixelIndex(x, yRounded) * VineVariantCount;
            if (JtoolVines)
            {
                // GMS distance_to_object <= 1 excludes the four diagonal corners.
                // Turning the drawn player does not mirror its collision mask.
                var left = Contact(vineDistanceCells[index + (int)VineArrayIdx.VINELEFTFACINGRIGHT]);
                var right = Contact(vineDistanceCells[index + (int)VineArrayIdx.VINERIGHTFACINGRIGHT]);
                return new VineDistances(left, left, right, right);
            }
            return new VineDistances(
                vineDistanceCells[index + (int)VineArrayIdx.VINELEFTFACINGRIGHT],
                vineDistanceCells[index + (int)VineArrayIdx.VINELEFTFACINGLEFT],
                vineDistanceCells[index + (int)VineArrayIdx.VINERIGHTFACINGRIGHT],
                vineDistanceCells[index + (int)VineArrayIdx.VINERIGHTFACINGLEFT]);

            static VineDistance Contact(VineDistance d) => d == VineDistance.CORNER ? VineDistance.FAR : d;
        }

        // A held direction only matters if it could suppress a fresh press
        // on the very next step. Keep the jump latch across the entire flight.
        internal Input VineKeys(int x, double y, Bools flags, Input held)
        {
            if ((held & (Input.Left | Input.Right)) == 0) return held;
            var vines = GetVineDistances(x, y + ((flags & Bools.ParentInvertedGravity) != 0 ? InvertedOffset : 0));
            if (vines.LeftFacingRight == VineDistance.FAR) held &= ~Input.Right;
            if (vines.RightFacingRight == VineDistance.FAR) held &= ~Input.Left;
            return held;
        }

        /// <summary>Raw vine distance for one pixel and variant, used to build the search row masks.</summary>
        internal VineDistance VineDistanceAt(int x, int y, int variant)
        {
            if ((uint)x >= Map.WIDTH || (uint)y >= Map.HEIGHT) return VineDistance.FAR;
            return vineDistanceCells[PixelIndex(x, y) * VineVariantCount + variant];
        }

        public CollisionMap(Dictionary<(int, int), CollisionType>? Collision, List<Object>? Platforms)        {
            this.Collision = new CollisionType[Map.WIDTH, Map.HEIGHT];
            collisionCells = new CollisionType[PixelCount];
            if (Collision != null)
            {
                foreach (var kvp in Collision)
                {
                    (int x, int y) = kvp.Key;
                    this.Collision[x, y] = kvp.Value;
                    collisionCells[PixelIndex(x, y)] = kvp.Value;
                }
            }
            vineDistanceCells = new VineDistance[PixelCount * VineVariantCount];
            this.Platforms = Platforms ?? new List<Object>();
            this.goalPixels = new();
            if (Collision != null)
            {
                foreach (var kvp in Collision)
                {
                    if ((kvp.Value & CollisionType.Warp) != CollisionType.None)
                    {
                        goalPixels.Add(kvp.Key);
                    }
                }
            }
        }
        public static int UnsetAllBitsExceptMSB(int x)
        {
            x |= x >> 16;
            x |= x >> 8;
            x |= x >> 4;
            x |= x >> 2;
            x |= x >> 1;
            x ^= x >> 1;
            return x;
        }

        public CollisionType GetHighestPriorityCollisionType(int x, double y, bool invertedGrav, byte appleTick = 0)
        {
            return HighestPriority(GetCollisionTypes(x, y, invertedGrav, appleTick));
        }

        internal CollisionType HighestPriority(CollisionType types)
        {
            if (JtoolPhysics && (types & (CollisionType.Solid | CollisionType.Platform)) == CollisionType.Platform)
                return CollisionType.Platform;
            return (CollisionType)UnsetAllBitsExceptMSB((int)types);
        }

        // Ground, platform and vine probes only inspect time-independent bits.
        // The default view also represents tick zero for existing callers.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public CollisionType GetCollisionTypes(int x, double y, bool invertedGrav) =>
            ReadCell(collisionCells, x, y, invertedGrav);

        public CollisionType GetCollisionTypes(int x, double y, bool invertedGrav, byte appleTick) =>
            ReadCell(secondCells != null && AppleClock.IsB(appleTick) ? secondCells : collisionCells, x, y, invertedGrav);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal CollisionType GetCollisionTypes<TTiming>(int x, double y, bool invertedGrav, byte tick)
            where TTiming : struct, IMapTiming =>
            TTiming.HasApples ? GetCollisionTypes(x, y, invertedGrav, tick) : GetCollisionTypes(x, y, invertedGrav);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private CollisionType ReadCell(CollisionType[] cells, int x, double y, bool invertedGrav)
        {
            int yRounded = (int)Math.Round(y + (invertedGrav ? InvertedOffset : 0));
            if ((uint)x >= Map.WIDTH || (uint)yRounded >= ProbeHeight) return CollisionType.None;
            return cells[PixelIndex(x, yRounded)];
        }

        // A goal can be reached later, when a moving apple has changed sprites.
        internal CollisionType GoalCollisions(int x, int row, byte tick)
        {
            if ((uint)x >= Map.WIDTH || (uint)row >= Map.HEIGHT) return CollisionType.None;
            return HasApples && tick < AppleClock.Period ? Collision[x, row] : GetCollisionTypes(x, row, false, tick);
        }

        // For skipping collision checks only when a pixel is always empty.
        internal CollisionType PossibleCollisions(int x, int row)
        {
            int i = PixelIndex(x, row);
            return collisionCells[i] | (secondCells?[i] ?? CollisionType.None);
        }

        private static int PixelIndex(int x, int y) => y * Map.WIDTH + x;

        /// <summary>
        /// gets the lowest instance number platform at coordinate (x, y) with an instance number greater than or equal to minInstanceNum
        /// </summary>
        /// <param name="x"></param>
        /// <param name="y"></param>
        /// <param name="minInstanceNum"></param>
        /// <returns></returns>
        public Object? GetCollidingPlatform(int x, int y, int minInstanceNum)
        {
            Object? result = null;
            int lowestInstanceNum = int.MaxValue;
            foreach (Object platform in Platforms)
            {
                if (platform.instanceNum >= minInstanceNum &&
                    platform.instanceNum < lowestInstanceNum &&
                    platform.bbox?.Contains(x, y) == true)
                {
                    result = platform;
                    lowestInstanceNum = platform.instanceNum;
                }
            }

            return result;
        }
        public Object? GetCollidingPlatform(int x, double y, int minInstanceNum)
        {
            return GetCollidingPlatform(x, (int)Math.Round(y), minInstanceNum);
        }
    }
}
