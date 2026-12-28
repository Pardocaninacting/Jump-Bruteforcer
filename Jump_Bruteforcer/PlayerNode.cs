using System.Windows.Media;
using System.Text.Json;
using System.Collections.Immutable;
using System.Windows;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace Jump_Bruteforcer
{
    [Flags]
    public enum Bools: byte
    {
        None = 0,
        CanDJump = 1,
        OnPlatform = 2,
        FacingRight = 4,
        InvertedGravity = 8,
        ParentInvertedGravity = 16,
        // Search only flag: the jump key is currently up. It is maintained by the
        // search when it is asked to avoid the cactus technique, and left at None
        // by everything else.
        JumpReleased = 32
    }
    [StructLayout(LayoutKind.Auto)]
    public readonly record struct State 
    {

        public int X { get; init; }
        public double Y { get; init; }
        public double VSpeed { get; init; }
        // Keep flags, apple counter and vine keys together through queue transfers. This keeps
        // State at four fields so the JIT can promote its fields to registers.
        internal int PackedFlags { get; init; }
        public Bools Flags
        {
            get => (Bools)(byte)PackedFlags;
            init => PackedFlags = (PackedFlags & ~0xff) | (byte)value;
        }
        // Counter used for the next collision event, independent of search cost.
        public byte AppleTick
        {
            get => (byte)((PackedFlags >> 8) & 31);
            init => PackedFlags = (PackedFlags & ~0x1f00) | ((value & 31) << 8);
        }
        internal Input VineInput
        {
            get => (Input)((PackedFlags >> 13) & 7);
            init => PackedFlags = (PackedFlags & ~0xe000) | (((int)value & 7) << 13);
        }
        // The queue packs X into ten bits. The remaining 22 hold flags (8),
        // apple tick (5), held keys (3) and signed horizontal speed (6).
        internal int VineSpeed
        {
            get => PackedFlags >> 16;
            init => PackedFlags = (PackedFlags & 0xffff) | (value << 16);
        }
        public int RoundedY { get { return (int)Math.Round(Y); } }




    }

    public readonly record struct NeighborCandidate(State State, Input Input, ulong Key);

    public class PlayerNode : IEquatable<PlayerNode>
    {
        public static bool ShareHorizontal = true;
        /// <summary>
        /// Seed used to shuffle the order the successors of a state are generated in. Zero keeps the
        /// order deterministic. The shuffle only changes which of the equally good parents claims a
        /// state first, so the frame count of the solution is unchanged; it is what makes running
        /// the same search again return a different one of the equally short solutions.
        /// </summary>
        public static int RerollSeed = 0;

        /// <summary>Fisher-Yates over the first count candidates, with an xorshift so a seed repeats.</summary>
        private static void Shuffle(NeighborCandidate[] neighbors, int count, int seed)
        {
            uint state = (uint)seed * 2654435761u + 1u;
            for (int i = count - 1; i > 0; i--)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                int j = (int)(state % (uint)(i + 1));
                (neighbors[i], neighbors[j]) = (neighbors[j], neighbors[i]);
            }
        }
        public static bool DisableFacingNormalization = false;
        const int epsilon = 10;
        // Four vertical groups times three horizontal choices times three nudge states (none/A/D).
        public const int MaxNeighborCount = 36;
        public State State { get; set; }
        public int NodeIndex { get; set; }
        public uint PathCost { get; set; }

        public static readonly ImmutableArray<Input> inputs = ImmutableArray.Create(Input.Neutral, Input.Left, Input.Right);
        public static readonly ImmutableArray<Input> inputsJump = ImmutableArray.Create(Input.Jump, Input.Left | Input.Jump, Input.Right | Input.Jump, Input.Jump | Input.Release, Input.Left | Input.Jump | Input.Release, Input.Right | Input.Jump | Input.Release);
        public static readonly ImmutableArray<Input> inputsRelease = ImmutableArray.Create(Input.Release, Input.Left | Input.Release, Input.Right | Input.Release);
        public PhysicsMode Physics { get; }
        public PlayerNode(int x, double y, double vSpeed, Bools flags = Bools.CanDJump | Bools.FacingRight, Input? action = null, int nodeIndex = 0, PhysicsMode physics = PhysicsMode.Double)
            : this(new State { X = x, Y = physics.Store(y), VSpeed = physics.Store(vSpeed), Flags = flags }, physics)
        {
            NodeIndex = nodeIndex;
        }

        public PlayerNode(State state, PhysicsMode physics = PhysicsMode.Double)
        {
            Physics = physics;
            State = state;
            PathCost = uint.MaxValue;
        }

        public bool IsGoal((int x, int y) goal) => Math.Abs(State.X - goal.x) <= 1 & State.RoundedY == goal.y;








        /// <summary>
        /// creates the set of all unique states that can be reached in one frame from the current state with arbitrary inputs.
        /// states with fewer inputs are favored if two states are the same. States inside playerkillers are excluded.
        /// When <paramref name="trackJumpReleased"/> is set, the jump key state is carried in the state itself and a
        /// Release input is only generated while the key is still held, which forbids the cactus technique.
        /// </summary>
        /// <returns>a Hashset of playerNodes</returns>
        public static int GetNeighborCandidates(State currentState, CollisionMap CollisionMap, NeighborCandidate[] neighbors, bool trackJumpReleased = false, bool ignoreFacing = false,
            PhysicsMode physics = PhysicsMode.Double, bool fine = false, Action? onAppleBlock = null) =>
            CollisionMap.HasApples
                ? GetNeighborCandidates<AppleMap>(currentState, CollisionMap, neighbors, trackJumpReleased, ignoreFacing, physics, fine, onAppleBlock)
                : GetNeighborCandidates<StaticMap>(currentState, CollisionMap, neighbors, trackJumpReleased, ignoreFacing, physics, fine);

        internal static int GetNeighborCandidates<TTiming>(State currentState, CollisionMap CollisionMap, NeighborCandidate[] neighbors,
            bool trackJumpReleased, bool ignoreFacing, PhysicsMode physics, bool fine = false, Action? onAppleBlock = null,
            StateGrid grid = default, bool suppressNudges = false)
            where TTiming : struct, IMapTiming
        {
            if (grid == default) grid = fine ? StateGrid.Fine : StateGrid.Normal;
            bool wide = grid.Wide;
            bool nudges = Player.AllowNudge && !suppressNudges;
            int neighborCount = 0;
            PlayerUpdateContext updateContext = Player.PrepareUpdateContext(currentState, CollisionMap);
            EmitGroups(CollisionMap, neighbors, Input.Neutral, Input.Left, Input.Right, ref neighborCount);
            //corresponds to global.grav = 1
            bool globalGravInverted = (currentState.Flags & Bools.InvertedGravity) == Bools.InvertedGravity;

            double checkOffset = globalGravInverted ? -1 : 1;
            // Releasing a jump key that is not held is what makes a cactus strat possible.
            bool jumpHeld = !trackJumpReleased || (currentState.Flags & Bools.JumpReleased) == Bools.None;
            bool onVine = CollisionMap.JtoolVines && updateContext.VineSpaceFree &&
                (updateContext.Vines.LeftFacingRight != VineDistance.FAR || updateContext.Vines.RightFacingRight != VineDistance.FAR);
            if (jumpHeld && (Math.Sign(currentState.VSpeed) == -checkOffset ||
                (onVine && (currentState.VineInput & Input.Jump) != 0)))
            {
                EmitGroups(CollisionMap, neighbors, Input.Release, Input.Left | Input.Release, Input.Right | Input.Release, ref neighborCount);
            }

            // A vine can boost on a jump press even after the air jump is spent.
            // Away from vines an otherwise inert press can wait until contact.
            if (onVine || Player.JumpCanChangeState(currentState, updateContext))
            {
                EmitGroups(CollisionMap, neighbors, Input.Jump, Input.Left | Input.Jump, Input.Right | Input.Jump, ref neighborCount);
                EmitGroups(CollisionMap, neighbors, Input.Jump | Input.Release, Input.Left | Input.Jump | Input.Release, Input.Right | Input.Jump | Input.Release, ref neighborCount);
            }

            if (RerollSeed != 0)
            {
                Shuffle(neighbors, neighborCount, RerollSeed);
            }
            return neighborCount;

            /// <summary>
            /// Emits one vertical input group, repeated for the A/D nudge when the kid stands on a
            /// block or platform. The nudge shifts the horizontal speed by one pixel, so it is a
            /// separate input bit rather than a separate state.
            /// </summary>
            void EmitGroups(CollisionMap collisionMap, NeighborCandidate[] candidates, Input middle, Input left, Input right, ref int count)
            {
                EmitGroup(collisionMap, candidates, middle, left, right, 0, ref count);
                // This is the same y + gravity probe used for the jump check.
                if (!nudges || (updateContext.JumpCollision & (CollisionType.Solid | CollisionType.Platform)) == 0)
                {
                    return;
                }

                EmitGroup(collisionMap, candidates, middle | Input.NudgeLeft, left | Input.NudgeLeft, right | Input.NudgeLeft, -1, ref count);
                EmitGroup(collisionMap, candidates, middle | Input.NudgeRight, left | Input.NudgeRight, right | Input.NudgeRight, 1, ref count);
            }

            /// <summary>
            /// The three horizontal choices of one vertical input group only differ by x, the facing
            /// bit and the collision at the destination. When the middle frame neither collided nor
            /// touched a vine, and the side destination pixels are free, the side variants are derived
            /// from the middle result instead of being simulated again. nudgeShift is the x offset the
            /// group's A/D bit adds to the middle result, 0 for the groups without a nudge.
            /// </summary>
            void EmitGroup(CollisionMap collisionMap, NeighborCandidate[] candidates, Input middle, Input left, Input right, int nudgeShift, ref int count)
            {
                if (!Player.TryUpdate<TTiming>(currentState, middle, collisionMap, updateContext,
                    out State middleResult, out bool middleCollided, physics, onAppleBlock) || !Player.IsAlive(middleResult))
                {
                    AddSimulated(collisionMap, candidates, left, ref count);
                    AddSimulated(collisionMap, candidates, right, ref count);
                    return;
                }

                // The whole group shares the same Jump/Release bits. Quantize
                // Y and V once for the middle and any free horizontal shifts.
                if (trackJumpReleased) middleResult = TrackJumpReleased(middleResult, middle);
                ulong vertical = VerticalKey(middleResult, grid, wide);
                AddCandidate(candidates, middleResult, middle, vertical, ref count);

                // After the facing flip the step re-reads the vine distances with the *new*
                // facing, so all four variants have to be clear for the result to be x independent.
                VineDistances vines = updateContext.Vines;
                bool derivable = ShareHorizontal && !middleCollided
                    && middleResult.X == currentState.X + nudgeShift
                    && vines.LeftFacingRight == VineDistance.FAR
                    && vines.LeftFacingLeft == VineDistance.FAR
                    && vines.RightFacingRight == VineDistance.FAR
                    && vines.RightFacingLeft == VineDistance.FAR;

                if (derivable && Derive(collisionMap, middleResult, -1, out State derivedLeft))
                {
                    AddCandidate(candidates, derivedLeft, left, vertical, ref count);
                }
                else
                {
                    AddSimulated(collisionMap, candidates, left, ref count);
                }

                if (derivable && Derive(collisionMap, middleResult, 1, out State derivedRight))
                {
                    AddCandidate(candidates, derivedRight, right, vertical, ref count);
                }
                else
                {
                    AddSimulated(collisionMap, candidates, right, ref count);
                }
            }

            bool Derive(CollisionMap collisionMap, in State middleResult, int sign, out State derived)
            {
                bool kidUpsidedown = (currentState.Flags & Bools.ParentInvertedGravity) == Bools.ParentInvertedGravity;
                int x = middleResult.X + sign * PhysicsParams.WALKING_SPEED;
                if ((uint)x >= Map.WIDTH ||
                    collisionMap.GetCollisionTypes<TTiming>(x, middleResult.Y, kidUpsidedown, currentState.AppleTick) != CollisionType.None)
                {
                    derived = default;
                    return false;
                }

                Bools flags = sign > 0 ? middleResult.Flags | Bools.FacingRight : middleResult.Flags & ~Bools.FacingRight;
                derived = new State { X = x, Y = middleResult.Y, VSpeed = middleResult.VSpeed, Flags = flags,
                    VineInput = collisionMap.JtoolVines
                        ? collisionMap.VineKeys(x, middleResult.Y, flags, middleResult.VineInput | (sign > 0 ? Input.Right : Input.Left))
                        : Input.Neutral,
                    AppleTick = TTiming.HasApples ? middleResult.AppleTick : (byte)0 };
                if ((derived.VineInput & (Input.Left | Input.Right)) != 0)
                    derived = derived with { VineSpeed = x - currentState.X };
                return true; // Same Y as the already checked middle result.
            }

            void AddSimulated(CollisionMap collisionMap, NeighborCandidate[] candidates, Input input, ref int count)
            {
                if (!Player.TryUpdate<TTiming>(currentState, input, collisionMap, updateContext,
                    out State state, out _, physics, onAppleBlock) || !Player.IsAlive(state))
                {
                    return;
                }
                if (trackJumpReleased) state = TrackJumpReleased(state, input);
                AddCandidate(candidates, state, input, VerticalKey(state, grid, wide), ref count);
            }

            void AddCandidate(NeighborCandidate[] candidates, in State state, Input input, ulong vertical, ref int count)
            {
                ulong key = CompleteKey(vertical, state, ignoreFacing, wide);
                for (int i = 0; i < count; i++)
                {
                    if (candidates[i].Key == key)
                    {
                        return;
                    }
                }

                candidates[count++] = new NeighborCandidate(state, input, key);
            }
        }

        /// <summary>
        /// Applies the jump key transitions of a single frame to the search state. Pressing the key arms exactly one
        /// release and releasing it disarms the key again, which mirrors the accounting used by the input formatter.
        /// </summary>
        private static State TrackJumpReleased(State state, Input input)
        {
            bool released = (state.Flags & Bools.JumpReleased) != Bools.None;
            if ((input & Input.Jump) == Input.Jump)
            {
                released = false;
            }
            if ((input & Input.Release) == Input.Release)
            {
                released = true;
            }

            Bools flags = released ? state.Flags | Bools.JumpReleased : state.Flags & ~Bools.JumpReleased;
            return flags == state.Flags ? state : state with { Flags = flags };
        }

        public IEnumerable<(PlayerNode Node, Input Input, ulong Hash)> GetNeighbors(CollisionMap CollisionMap, bool trackJumpReleased = false, bool ignoreFacing = false)
        {
            var candidates = new NeighborCandidate[MaxNeighborCount];
            int count = GetNeighborCandidates(State, CollisionMap, candidates, trackJumpReleased, ignoreFacing, Physics);
            for (int i = 0; i < count; i++)
            {
                NeighborCandidate candidate = candidates[i];
                yield return (new PlayerNode(candidate.State, Physics), candidate.Input, WithClock(candidate.Key, candidate.State.AppleTick));
            }
        }

        /// <summary>
        /// Creates the next state in the tree after applying inputs to the game starting from the current state
        /// </summary>
        /// <param name="input"></param> the inputs for the next frame
        /// <param name="CollisionMap"></param> the game field
        /// <returns>A new PlayerNode that results from running inputs on the collision map</returns>
        public PlayerNode? NewState(Input input, CollisionMap CollisionMap)
        {

            State? newState = Player.Update(State, input, CollisionMap, Physics);
            if (newState != null)
            {
                return new PlayerNode(newState.Value, Physics);
            }
            return null;
            
        }

        public bool Equals(PlayerNode? other)
        {
            if (other is null)
            {
                return false;
            }

            return State.X == other.State.X & ApproximatelyEquals(State.Y, other.State.Y) &
            ApproximatelyEquals(State.VSpeed, other.State.VSpeed) & State.PackedFlags == other.State.PackedFlags;
        }

        private static double Quantize(double a)
        {
            return Math.Round(a * epsilon);
        }
        private static bool ApproximatelyEquals(double a, double b)
        {
            return Quantize(a) == Quantize(b);
        }

        public override int GetHashCode() => Hash().GetHashCode();
        private static ulong WithClock(ulong key, byte tick) => key ^ ((ulong)tick << 47);
        public ulong Hash() => WithClock(StateKey(State), State.AppleTick);

        /// <summary>
        /// The flags that actually influence the simulation. FacingRight is only read by the
        /// vine distance lookups, so a map without vines can leave it out of the key and
        /// merge twice as many states. The real flags are still used by the physics.
        /// </summary>
        public static Bools NormalizeFlags(Bools flags, bool ignoreFacing) =>
            ignoreFacing ? flags & ~Bools.FacingRight : flags;

        // Spatial key only. Timed searches pair it with AppleTick in VisitedStateSet.
        // Siblings generated by a single step always share the same clock.
        public static ulong StateKey(State state) => StateKey(state, ignoreFacing: false);

        public static ulong StateKey(State state, bool ignoreFacing, bool fine = false) =>
            StateKey(state, ignoreFacing, fine ? StateGrid.Fine : StateGrid.Normal);

        internal static ulong StateKey(in State state, bool ignoreFacing, StateGrid grid) =>
            CompleteKey(VerticalKey(state, grid, grid.Wide), state, ignoreFacing, grid.Wide);

        internal static ulong CompleteKey(ulong vertical, in State state, bool ignoreFacing, bool fine)
        {
            Debug.Assert((uint)state.X <= 0x3ff);
            ulong flags = (byte)NormalizeFlags(state.Flags, ignoreFacing);
            var held = state.VineInput;
            if ((held & (Input.Left | Input.Right)) != 0 || (fine && held != Input.Neutral))
            {
                // The high tag is disjoint from the bitmap and ordinary fine keys.
                // The widest Y field leaves 18 signed speed bits for post-step vine motion.
                Debug.Assert(Math.Abs(state.VSpeed) < 1000 && state.VineSpeed is >= -32 and < 32);
                return (1UL << 63) | ((ulong)held << 60) | ((ulong)(state.VineSpeed & 63) << 54) |
                    (flags << 48) | (vertical & 0x0000ffffffffffffUL) | (uint)state.X;
            }
            if ((held & Input.Jump) != 0) flags |= 64;
            return vertical | (uint)state.X | (flags << (fine ? 57 : 55));
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private static ulong VerticalKey(in State state, StateGrid grid, bool wide)
        {
            uint y = (uint)(int)Math.Round(state.Y * grid.Y);
            uint v = unchecked((uint)(int)Math.Round(state.VSpeed * grid.VY));
            // The bitmap reads the original 13-bit Y field. Wide grids use a hash
            // set, leaving bits 57..62 for flags. No grids mix within a pass.
            if (!wide) return ((ulong)y << 10) | ((ulong)v << 23);
            if (grid.Y <= 50) return ((ulong)y << 10) | ((ulong)v << 25);
            // Up to 608,000 rows fit 20 bits. Preserve 27 signed bits of speed.
            return ((ulong)y << 10) | ((ulong)(v & 0x07ffffffu) << 30);
        }

        public override string ToString() => $"{{State: {JsonSerializer.Serialize(State)}}}";
    }
}
