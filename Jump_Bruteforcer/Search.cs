using Priority_Queue;
using Jump_Bruteforcer.Precision;
using System.Collections;
using System.Collections.ObjectModel;
using System.Text;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace Jump_Bruteforcer
{
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct SearchNode
    {
        private const int XMask = 0x3ff;
        private const int FlagsShift = 10;

        private readonly double y;
        private readonly double vSpeed;
        private readonly int packedXAndFlags;
        private readonly int nodeIndex;

        public SearchNode(State state, int nodeIndex)
        {
            Debug.Assert((uint)state.X <= XMask);
            y = state.Y;
            vSpeed = state.VSpeed;
            packedXAndFlags = state.X | (state.PackedFlags << FlagsShift);
            this.nodeIndex = nodeIndex;
        }

        public int X => packedXAndFlags & XMask;
        public double Y => y;
        public int RoundedY => (int)Math.Round(y);
        public Bools Flags => (Bools)(byte)(packedXAndFlags >> FlagsShift);
        public int NodeIndex => nodeIndex;
        public State State => new() { X = X, Y = y, VSpeed = vSpeed, PackedFlags = (ushort)(packedXAndFlags >> FlagsShift) };

        public bool IsGoal((int x, int y) goal) => Math.Abs(X - goal.x) <= 1 & RoundedY == goal.y;

        /// <summary>
        /// The heuristic contribution that goes into the priority. With a weight above one the
        /// search turns greedy: it finds a solution much faster at the cost of optimality, which
        /// is what the layered search uses to obtain an upper bound.
        /// </summary>
        internal static uint ScaledDistance(uint distance, int weight) =>
            distance == uint.MaxValue || weight == 1
                ? distance
                : (uint)Math.Min(uint.MaxValue - 1u, (ulong)distance * (ulong)weight);

        internal static uint DecodePathCost(ulong priority, uint distance, int weight) =>
            unchecked((uint)(priority >> 32) - ScaledDistance(distance, weight));
    }

    public class Search : INotifyPropertyChanged
    {
        internal SearchMonitor? Monitor { get; set; }
        private (int x, double y) start;
        private (int x, int y) goal;
        private string _strat = "";
        private bool useFloat32, retryPrecision, alignLaunch, useLayeredBfs;
        public bool CanAlignLaunch => UseFloat32 && !UseLayeredBfs && CandidateCount == 1 && StartingVSpeed == 0;
        public bool CanRetryPrecision => !UseLayeredBfs;
        public bool CanSetNudgePenalty => AllowNudge && !UseLayeredBfs;

        private void UpdateLaunchAvailability()
        {
            if (!CanAlignLaunch) AlignLaunch = false;
            OnPropertyChanged(nameof(CanAlignLaunch));
        }

        public bool AlignLaunch
        {
            get => alignLaunch;
            set
            {
                if (alignLaunch == value || (value && !CanAlignLaunch)) return;
                alignLaunch = value;
                OnPropertyChanged();
            }
        }
        public double? LaunchY { get; private set; }
        public int LaunchFrames { get; private set; }
        public bool UseFloat32
        {
            get => useFloat32;
            set
            {
                if (useFloat32 == value) return;
                useFloat32 = value;
                UpdateLaunchAvailability();
                OnPropertyChanged();
                OnPropertyChanged(nameof(EffectiveStartY));
            }
        }
        public PhysicsMode Physics => UseFloat32 ? PhysicsMode.Float32 : PhysicsMode.Double;
        public double EffectiveStartY => Physics.Store(StartY);
        public bool RetryPrecision
        {
            get => retryPrecision;
            set
            {
                if (retryPrecision == value || (value && !CanRetryPrecision)) return;
                retryPrecision = value;
                OnPropertyChanged();
            }
        }
        // Only the opt-in primary A* search shares this cap across the two resolutions.
        public int PrecisionBudget { get; set; } = 1_000_000;
        public bool Retried { get; private set; }
        public bool BudgetReached { get; private set; }
        public int FirstPassVisited { get; private set; }
        private int appleStart;
        public int AppleStart
        {
            get => appleStart;
            set
            {
                if ((uint)value > AppleClock.FixedB || appleStart == value) return;
                appleStart = value;
                OnPropertyChanged();
            }
        }
        internal byte InitialTick => CollisionMap.HasApples ? (byte)AppleStart : (byte)0;
        private PlayerNode Root() => new(new State
        {
            X = start.x, Y = EffectiveStartY, VSpeed = Physics.Store(startingVSpeed),
            Flags = RootFlags(DisableCactus), AppleTick = InitialTick
        }, Physics);

        private bool disableCactus = false;
        private int nudgePenalty = 1;
        private bool preferConcise = true;
        private bool reroll = false;
        /// <summary>
        /// Forbidden (frame, input feature) pairs used while collecting alternatives. Set only
        /// during collection, so the ordinary search never pays for the check.
        /// </summary>
        private HashSet<(int Depth, Input Mask)>? exclusions;

        /// <summary>
        /// True when the input carries every bit of one of the features forbidden at this frame.
        /// Forbidding the jump bit rather than the exact input is what makes the next search time
        /// the jump differently instead of reaching for an equivalent spelling of the same input.
        /// </summary>
        private bool IsExcluded(int depth, Input input)
        {
            if (exclusions == null)
            {
                return false;
            }
            foreach ((int at, Input mask) in exclusions)
            {
                if (at == depth && (input & mask) == mask)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Frame of the last jump press of a solution, or -1 when it never jumps.</summary>
        private static int LastJumpFrame(List<Input> inputs)
        {
            for (int i = inputs.Count - 1; i >= 0; i--)
            {
                if ((inputs[i] & Input.Jump) != Input.Neutral)
                {
                    return i;
                }
            }
            return -1;
        }
        private int candidateCount = 1;
        private int selectedCandidate = -1;
        private CollisionMap _collisionMap = new(new Dictionary<(int, int), CollisionType>(), null);
        private PointCollection playerPath = new();
        private double startingVSpeed = 0;
        private String nodesVisited = "";
        private String timeTaken = "";
        private String macro = "";
        public PointCollection PlayerPath { get { return playerPath; } set { playerPath = value; OnPropertyChanged(); } }
        public int StartX { get { return start.x; } set { start.x = value; OnPropertyChanged(); } }
        public double StartY { get { return start.y; } set { start.y = value; OnPropertyChanged(); OnPropertyChanged(nameof(EffectiveStartY)); } }
        public int GoalX { get { return goal.x; } set { goal.x = Math.Clamp(value, 0, Map.WIDTH - 1); OnPropertyChanged(); } }
        public int GoalY { get { return goal.y; } set { goal.y = Math.Clamp(value, 0, Map.HEIGHT - 1); OnPropertyChanged(); } }
        public string Strat { get { return _strat; } set { _strat = value; OnPropertyChanged(); } }
        public String NodesVisited { get { return nodesVisited; } set { nodesVisited = value; OnPropertyChanged(); } }
        public CollisionMap CollisionMap { get { return _collisionMap; } set { _collisionMap = value; } }
        public double StartingVSpeed
        {
            get => startingVSpeed;
            set
            {
                if (startingVSpeed == value) return;
                startingVSpeed = value;
                UpdateLaunchAvailability();
                OnPropertyChanged();
            }
        }
        /// <summary>Weight applied to the heuristic. 1 keeps the search optimal, higher values make it greedy.</summary>
        public int HeuristicWeight { get; set; } = 1;
        /// <summary>Collect the per pixel state counts used by the heat map (costs one random write per state).</summary>
        public static bool CollectHeatMap = true;
        /// <summary>Run the layered grouped BFS instead of the node based A*.</summary>
        public bool UseLayeredBfs
        {
            get => useLayeredBfs;
            set
            {
                if (useLayeredBfs == value) return;
                useLayeredBfs = value;
                if (!CanRetryPrecision) RetryPrecision = false;
                UpdateLaunchAvailability();
                OnPropertyChanged(nameof(CanRetryPrecision));
                OnPropertyChanged(nameof(CanSetNudgePenalty));
                OnPropertyChanged();
            }
        }
        /// <summary>Use the admissible lower bound instead of the historical flood fill heuristic.</summary>
        public bool UseAdmissibleHeuristic { get; set; } = false;
        /// <summary>Add the vertical pattern database to the heuristic.</summary>
        public bool UseVerticalBound { get; set; } = false;
        /// <summary>Let the layered search take its frame bound from a node based A* run first.</summary>
        public bool LayeredUsesAStarBound { get; set; } = true;
        /// <summary>Starting beam width of the bound pass of the layered search.</summary>
        public int BeamWidth { get; set; } = 512;
        /// <summary>Simulations performed by the last layered search.</summary>
        public long LayeredSimulations { get; private set; }
        /// <summary>Upper bound found by the beam pass, or uint.MaxValue.</summary>
        public uint LayeredUpperBound { get; private set; } = uint.MaxValue;
        public bool LayeredBeamSucceeded { get; private set; }
        /// <summary>Wall clock time of the last layered search.</summary>
        public TimeSpan LayeredElapsed { get; private set; }
        /// <summary>
        /// When set, a jump key release is only simulated while the key is still held, so the search
        /// can no longer use the cactus technique (releasing one press of the jump key more than once).
        /// </summary>
        public bool DisableCactus { get { return disableCactus; } set { disableCactus = value; OnPropertyChanged(); } }
        /// <summary>
        /// Enables the A/D nudge (d-trick): while the kid stands on a block or platform, pressing
        /// A or D shifts the horizontal speed by one pixel for that frame. Only some engines have
        /// this mechanic, so it is off by default.
        /// </summary>
        public bool AllowNudge
        {
            get => Player.AllowNudge;
            set
            {
                Player.AllowNudge = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanSetNudgePenalty));
            }
        }
        /// <summary>
        /// Extra cost of a frame that uses the A/D nudge. 0 is the fastest sequence, 1 makes an
        /// A/D frame pay for itself, 2 keeps A/D for the screens that cannot be solved without it.
        /// A nudge frame walks 4px instead of 3, so without a penalty the search spends one every
        /// frame, which no player can press. Has no effect while AllowNudge is off.
        /// </summary>
        public int NudgePenalty { get { return nudgePenalty; } set { nudgePenalty = Math.Max(0, value); OnPropertyChanged(); } }
        /// <summary>
        /// When set, Optimal mode returns the shortest solution written in the fewest input changes
        /// rather than whichever shortest solution it finds first. It never costs frames, and the
        /// notation is easier to read and to play back by hand.
        /// </summary>
        public bool PreferConcise { get { return preferConcise; } set { preferConcise = value; OnPropertyChanged(); } }
        /// <summary>
        /// Shuffle the order equally good successors are generated in, so running the same search
        /// again returns a different one of the equally short solutions. The frame count does not
        /// change: the shuffle only decides which of the parents that reach a state at the same
        /// cost claims it first.
        /// </summary>
        public bool Reroll { get { return reroll; } set { reroll = value; OnPropertyChanged(); } }
        /// <summary>
        /// How many equally short solutions to collect. One only runs the search the usual way;
        /// more reruns it with a shuffled successor order and keeps the routes that visit different
        /// positions, so the user can pick the one that is easiest to play.
        /// </summary>
        public int CandidateCount
        {
            get => candidateCount;
            set
            {
                int count = Math.Clamp(value, 1, 64);
                if (candidateCount == count) return;
                candidateCount = count;
                UpdateLaunchAvailability();
                OnPropertyChanged();
                OnPropertyChanged(nameof(CollectEqualSolutions));
            }
        }
        /// <summary>The UI switch: collect several equally short solutions instead of one.</summary>
        public bool CollectEqualSolutions
        {
            get { return candidateCount > 1; }
            set
            {
                CandidateCount = value ? 8 : 1;
                Reroll = value;
            }
        }
        /// <summary>The collected solutions, best first.</summary>
        public ObservableCollection<SolutionCandidate> Candidates { get; } = new();
        /// <summary>Which candidate the result panels show.</summary>
        public int SelectedCandidateIndex
        {
            get { return selectedCandidate; }
            set
            {
                if (value < 0 || value >= Candidates.Count || value == selectedCandidate) return;
                selectedCandidate = value;
                Show(Candidates[value]);
                OnPropertyChanged();
            }
        }
        public String TimeTaken { get { return timeTaken; } set { timeTaken = value; OnPropertyChanged(); } }
        public String Macro { get { return macro; } set { macro = value; } }
        // Numeric timings exclude map loading and result rendering/export.
        public TimeSpan FloodFillElapsed { get; private set; }
        public TimeSpan SearchElapsed { get; private set; }
        public int VisitedPlaneCount { get; private set; }
        public long VisitedBitmapBytes { get; private set; }
        public int VisitedOverflowCount { get; private set; }
        public int PathLinkCount { get; private set; }
        public long PathLinkPackedBytes { get; private set; }
        public int PathLinkWideCount { get; private set; }
        public long PathLinkWideBytes { get; private set; }
        public long PathLinkTotalBytes { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged;


        private void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string propertyName = "")
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public Search((int, double) start, (int, int) goal, CollisionMap collision)
        {
            this.start = start;
            this.goal = goal;
            CollisionMap = collision;
        }


        //inadmissable heuristic because of y position rounding
        public uint Distance(PlayerNode n)
        {
            uint packed = pixelInfo[PixelIndex(n.State.X, (int)Math.Round(n.State.Y))];
            uint distance = packed & HeuristicMask;
            return distance == HeuristicUnreachable ? uint.MaxValue : distance;
        }

        private AdmissibleDistance.Table? admissibleTable;
        /// <summary>The inputs of the last solution the node search found, kept so the layered
        /// search can compare its own solution against it.</summary>
        private List<Input> lastInputs = new();

        /// <summary>How many runs the notation of this path is written in.</summary>
        internal static int InputChanges(List<Input> inputs)
        {
            int runs = 0;
            for (int i = 0; i < inputs.Count; i++)
            {
                if (i == 0 || inputs[i] != inputs[i - 1]) runs++;
            }
            return runs;
        }

        public readonly uint[,] GoalDistance = new uint[Map.WIDTH, Map.HEIGHT];
        /// <summary>
        /// Heuristic value in the low 16 bits and the explored state counter in the high 16, packed
        /// so that the hot loop touches one cache line per discovered state instead of two.
        /// </summary>
        private readonly uint[] pixelInfo = new uint[Map.WIDTH * Map.HEIGHT];

        private const uint HeuristicMask = 0xFFFF;
        private const uint CounterStep = 1u << 16;
        private const uint HeuristicUnreachable = 0xFFFF;

        public void FloodFill()
        {
            HashSet<(int, int)> CurrentGoalPixels;
            if (goal.x + 1 == Map.WIDTH)
            {
                CurrentGoalPixels = new() { { goal }, { (goal.x - 2, goal.y) }, { (goal.x - 1, goal.y) } };
            }
            else if (goal.x - 1 < 0)
            {
                CurrentGoalPixels = new() { { goal }, { (goal.x + 2, goal.y) }, { (goal.x + 1, goal.y) } };
            }
            else
            {
                CurrentGoalPixels = new() { { goal }, { (goal.x + 1, goal.y) }, { (goal.x - 1, goal.y) } };
            }

            for (int X = 0; X < Map.WIDTH; X++)
            {
                for (int Y = 0; Y < Map.HEIGHT; Y++)
                {
                    GoalDistance[X, Y] = uint.MaxValue;
                    pixelInfo[PixelIndex(X, Y)] = HeuristicUnreachable;
                }
            }

            HashSet<(int X, int Y)> NewPositions = new(), Temp;

            foreach ((int X, int Y) GoalPos in CollisionMap.goalPixels.Union(CurrentGoalPixels))
            {
                GoalDistance[GoalPos.X, GoalPos.Y] = 0;
                pixelInfo[PixelIndex(GoalPos.X, GoalPos.Y)] = 0;
                NewPositions.Add(GoalPos);
            }

            int MaxHSpeed = PhysicsParams.WALKING_SPEED, MaxVSpeedDown = (int)Math.Ceiling(PhysicsParams.MAX_VSPEED + PhysicsParams.GRAVITY), MaxVSpeedUp = (int)Math.Abs(Math.Ceiling(PhysicsParams.SJUMP_VSPEED + PhysicsParams.GRAVITY));
            uint Distance = 1;

            while (NewPositions.Count > 0)
            {
                Monitor?.Cancellation.ThrowIfCancellationRequested();
                Temp = new HashSet<(int X, int Y)>(NewPositions);
                NewPositions.Clear();

                // floodfill
                foreach ((int X, int Y) Pos in Temp)
                {
                    int MinX = Math.Max(Pos.X - MaxHSpeed, 0),
                        MaxX = Math.Min(Pos.X + MaxHSpeed, Map.WIDTH - 1),
                        MinY = Math.Max(Pos.Y - MaxVSpeedDown, 0),
                        MaxY = Math.Min(Pos.Y + MaxVSpeedUp, Map.HEIGHT - 1);

                    for (int X = MinX; X <= MaxX; X++)
                    {
                        for (int Y = MinY; Y <= MaxY; Y++)
                        {
                            if (GoalDistance[X, Y] == uint.MaxValue && !(CollisionMap.Collision[X, Y].HasFlag(CollisionType.Killer) || CollisionMap.Collision[X, Y].HasFlag(CollisionType.Solid)))
                            {
                                GoalDistance[X, Y] = Distance;
                                pixelInfo[PixelIndex(X, Y)] = Distance;
                                NewPositions.Add((X, Y));
                            }
                        }
                    }
                }

                Distance++;
            }
        }


        public SearchResult RunAStar() => RunAStar(Reroll && CandidateCount == 1 ? Random.Shared.Next(1, int.MaxValue) : 0);

        internal SearchResult RunAStar(int seed)
        {
            Retried = BudgetReached = false;
            LaunchY = null;
            LaunchFrames = 0;
            FirstPassVisited = 0;
            Macro = "";
            PlayerPath = new();
            Monitor?.Begin("Preparing map");
            // Keep a deterministic reference when collecting alternatives.
            PlayerNode.RerollSeed = seed;
            SearchResult result;
            try
            {
                result = UseLayeredBfs ? RunLayered() : RunPrimary();
            }
            finally
            {
                // The shuffle belongs to one search, not to the process.
                PlayerNode.RerollSeed = 0;
            }
            CollectCandidates(result);
            return result.Success ? new SearchResult(Strat, Macro, true, result.Visited) : result;
        }

        /// <summary>
        /// Runs the search again with a shuffled successor order and keeps the equally short routes
        /// that visit different positions, best first. Only the first search runs when
        /// <see cref="CandidateCount"/> is one, so the usual path is untouched.
        /// </summary>
        private void CollectCandidates(SearchResult first)
        {
            Candidates.Clear();
            selectedCandidate = -1;
            if (!first.Success)
            {
                return;
            }

            // The panels keep describing the first search; the extra time it takes to look for more
            // solutions is added to it, so the reported time is the time the user actually waited.
            var primaryInputs = lastInputs;
            int frames = primaryInputs.Count;
            string firstVisited = NodesVisited;
            TimeSpan firstElapsed = SearchElapsed;
            int threshold = Math.Max(1, frames / 10);
            var seen = new HashSet<string>();
            var gathered = new List<SolutionCandidate>();
            Remember(gathered, frames, 0, threshold, seen);

            var extra = Stopwatch.StartNew();
            int misses = 0;
            for (int attempt = 1; attempt < CandidateCount * 3 && gathered.Count < CandidateCount && misses < 5; attempt++)
            {
                Monitor?.Begin($"Alternative routes · pass {attempt}");
                PlayerNode.RerollSeed = Random.Shared.Next(1, int.MaxValue);
                try
                {
                    var retry = UseLayeredBfs ? RunLayered(false) : RunNodeSearch(false, Retried, Retried ? PrecisionBudget : int.MaxValue);
                    if (!retry.Success) break;
                }
                finally
                {
                    PlayerNode.RerollSeed = 0;
                }
                // Only equally short routes count, and only when they stay apart from the ones kept.
                misses = lastInputs.Count != frames || !Remember(gathered, frames, 0, threshold, seen) ? misses + 1 : 0;
            }

            // The reroll only reorders equally short solutions, so a screen whose other routes are a
            // few frames slower would still show a single entry. Each round forbids the jump of the
            // solution just found, which forces the next search to time that jump differently: that
            // is what reaches the family of differently timed routes a screen usually has.
            const int MaxVariantFrames = 12;
            exclusions = new HashSet<(int Depth, Input Mask)>();
            try
            {
                // Only when more than one solution was asked for: the collection must not cost the
                // ordinary single solution search anything at all.
                for (int round = 0; CandidateCount > 1 && round < CandidateCount && gathered.Count < CandidateCount * 2; round++)
                {
                    Monitor?.Begin($"Jump timing · pass {round + 1}");
                    int jump = LastJumpFrame(lastInputs);
                    if (jump < 0)
                    {
                        break;
                    }
                    exclusions.Add((jump + 1, Input.Jump));
                    PlayerNode.RerollSeed = 0;
                    var retry = UseLayeredBfs ? RunLayered(false) : RunNodeSearch(false, Retried, Retried ? PrecisionBudget : int.MaxValue);
                    if (!retry.Success || lastInputs.Count - frames > MaxVariantFrames)
                    {
                        break;
                    }
                    Remember(gathered, lastInputs.Count, lastInputs.Count - frames, 1, seen);
                }
            }
            finally
            {
                exclusions = null;
                PlayerNode.RerollSeed = 0;
            }

            // The node based search claims a state for the first parent that reaches it, so it cannot
            // follow some of the routes the exclusions open up. The exhaustive sweep has no such
            // limit, and on the screens the collection is meant for one round costs about twenty
            // milliseconds, so a short time budget buys a lot of alternatives. Both passes run and
            // their results are merged: the chain above reaches a family that simply grows a pause,
            // this one reaches everything the sweep can time differently.
            if (CandidateCount > 1)
            {
                Monitor?.Begin("Alternative routes · layered search");
                var collector = new LayeredSearch(CollisionMap, start, goal, startingVSpeed, DisableCactus, UseVerticalBound, physics: Physics, appleStart: InitialTick) { Monitor = Monitor };
                var sweepWork = new LinkedList<List<(int Depth, Input Mask)>>();
                var sweepTried = new HashSet<string>();
                sweepWork.AddLast(new List<(int Depth, Input Mask)>());
                var sweepClock = Stopwatch.StartNew();
                uint sweepBound = uint.MaxValue;
                while (sweepWork.Count > 0 && sweepClock.Elapsed < TimeSpan.FromSeconds(3)
                    && gathered.Count < CandidateCount * 8)
                {
                    List<(int Depth, Input Mask)> excluded = sweepWork.Last!.Value;
                    sweepWork.RemoveLast();
                    if (!sweepTried.Add(string.Join("|", excluded.Select(e => e.Depth).OrderBy(d => d))))
                    {
                        continue;
                    }
                    collector.Exclusions = new HashSet<(int Depth, Input Mask)>(excluded);
                    List<Input>? path = collector.RunWithBound(sweepBound);
                    if (path == null || path.Count - frames > MaxVariantFrames)
                    {
                        continue;
                    }
                    if (sweepBound == uint.MaxValue)
                    {
                        sweepBound = (uint)(path.Count + MaxVariantFrames);
                    }
                    string sweepFingerprint = Fingerprint(path);
                    if (!seen.Add(sweepFingerprint))
                    {
                        continue;
                    }
                    gathered.Add(new SolutionCandidate(gathered.Count + 1, path.Count, InputChanges(path),
                        path.Count - frames, SearchOutput.GetMacro(path), Strategy(path),
                        SearchOutput.GetPathPoints(Root(), path, CollisionMap),
                        sweepFingerprint, SearchOutput.GetVerticalInputString(path, true)) { Inputs = path.ToImmutableArray() });

                    // Same branching as the pass above: the last jump goes on last so the stack pops it
                    // first and the family that grows a pause is still walked all the way down.
                    var sweepJumps = new List<int>();
                    for (int i = 0; i < path.Count && sweepJumps.Count < 2; i++)
                    {
                        if ((path[i] & Input.Jump) != Input.Neutral)
                        {
                            sweepJumps.Add(i);
                        }
                    }
                    for (int k = 0; k < sweepJumps.Count; k++)
                    {
                        int jump = k == sweepJumps.Count - 1
                            ? path.FindLastIndex(i => (i & Input.Jump) != Input.Neutral)
                            : sweepJumps[k];
                        if (jump < 0)
                        {
                            continue;
                        }
                        sweepWork.AddLast(new List<(int Depth, Input Mask)>(excluded) { (jump + 1, Input.Jump) });
                    }
                }
            }

            // Slower spellings of the shortest route: every input is held one frame longer at a time
            // and the whole thing is replayed, so only the variants that still reach the goal are
            // kept.
            if (CandidateCount > 1) Monitor?.Begin("Checking replays");
            AddTimingVariants(gathered, primaryInputs, seen);
            extra.Stop();

            // One entry per vertical structure, the fewest changes of that structure, best first.
            var groups = new Dictionary<string, SolutionCandidate>();
            foreach (SolutionCandidate candidate in gathered)
            {
                // Validate the actual exported inputs against the requested goal, before ranking.
                if (candidate.Points.Count != candidate.Frames + 1 || !ReachesGoal(candidate.Inputs)) continue;
                if (groups.TryGetValue(candidate.Structure, out SolutionCandidate? kept))
                {
                    kept.Variants++;
                    if (candidate.Runs < kept.Runs)
                    {
                        groups[candidate.Structure] = candidate;
                        candidate.Variants = kept.Variants;
                    }
                }
                else
                {
                    groups[candidate.Structure] = candidate;
                }
            }
            // The sweep can come back shorter than the search the collection started from, so the
            // cost of each entry is measured against the shortest one that was actually found.
            if (groups.Count == 0) throw new InvalidOperationException("No replay reached the requested goal or a warp.");
            int shortest = groups.Values.Min(c => c.Frames);
            foreach (SolutionCandidate candidate in groups.Values.OrderBy(c => c.Frames).ThenBy(c => c.Runs))
            {
                string strategy = candidate.Strat;
                uint valid = 0;
                if (CollisionMap.HasApples)
                {
                    // The counter is external to the macro. Test the entire final
                    // spelling, including waits and any direction simplification.
                    string note = $"Apple start · {AppleClock.Label(InitialTick)}";
                    if (InitialTick < AppleClock.Period)
                    {
                        for (byte tick = 0; tick < AppleClock.Period; tick++)
                            if (ReachesGoal(candidate.Inputs, tick)) valid |= 1u << tick;
                        note += $"\nValid start ticks · {AppleClock.Ranges(valid)}";
                    }
                    strategy = strategy.Insert(strategy.IndexOf('\n') + 1, note + "\n");
                }
                Candidates.Add(new SolutionCandidate(Candidates.Count + 1, candidate.Frames, candidate.Runs,
                    candidate.Frames - shortest, candidate.Macro, strategy, candidate.Points,
                    candidate.Fingerprint, candidate.Structure) { Variants = candidate.Variants, Inputs = candidate.Inputs, Physics = Physics,
                    AppleStart = CollisionMap.HasApples ? InitialTick : null, ValidAppleStarts = valid });
            }

            SelectedCandidateIndex = 0;
            NodesVisited = firstVisited;
            SearchElapsed = firstElapsed + extra.Elapsed;
            TimeTaken = SearchElapsed.ToString(@"dd\:hh\:mm\:ss\.ff");
        }

        /// <summary>
        /// Records the solution the last search left behind, unless its route is already there or it
        /// stays too close to one that is. Returns whether it was kept.
        /// </summary>
        private bool Remember(List<SolutionCandidate> gathered, int frames, int frameDelta, int threshold, HashSet<string> seen)
        {
            string fingerprint = Fingerprint(lastInputs);
            if (!seen.Add(fingerprint))
            {
                return false;
            }
            foreach (SolutionCandidate kept in gathered)
            {
                if (RouteDistance(kept.Fingerprint, fingerprint) < threshold)
                {
                    return false;
                }
            }
            gathered.Add(new SolutionCandidate(gathered.Count + 1, frames, InputChanges(lastInputs), frameDelta,
                Macro, Strat, PlayerPath, fingerprint, SearchOutput.GetVerticalInputString(lastInputs, true))
                { Inputs = lastInputs.ToImmutableArray() });
            return true;
        }

        /// <summary>
        /// Slower spellings of the shortest route: every input is held one frame longer at a time and
        /// the whole thing is replayed, so only the variants that still reach the goal are kept.
        /// Distances are not filtered here, the vertical structure is what separates them.
        /// </summary>
        private void AddTimingVariants(List<SolutionCandidate> gathered, List<Input> best, HashSet<string> seen)
        {
            if (CandidateCount <= 1)
            {
                // One solution was asked for, so nothing extra may run.
                return;
            }
            const int MaxExtraFrames = 8;
            int cap = CandidateCount * 3;
            int frames = best.Count;
            for (int index = 0; index < best.Count && gathered.Count < cap; index++)
            {
                for (int pad = 1; pad <= MaxExtraFrames && gathered.Count < cap; pad++)
                {
                    var variant = new List<Input>(best.Count + pad);
                    variant.AddRange(best);
                    for (int repeat = 0; repeat < pad; repeat++)
                    {
                        variant.Insert(index, best[index]);
                    }
                    if (!ReachesGoal(variant))
                    {
                        continue;
                    }
                    string fingerprint = Fingerprint(variant);
                    if (!seen.Add(fingerprint))
                    {
                        continue;
                    }
                    gathered.Add(new SolutionCandidate(gathered.Count + 1, variant.Count,
                        InputChanges(variant), variant.Count - frames, SearchOutput.GetMacro(variant),
                        Strategy(variant), SearchOutput.GetPathPoints(Root(), variant, CollisionMap),
                        fingerprint, SearchOutput.GetVerticalInputString(variant, true)) { Inputs = variant.ToImmutableArray() });
                }
            }
        }

        /// <summary>Replays the inputs and reports whether the kid finishes the screen.</summary>
        private bool ReachesGoal(IReadOnlyList<Input> inputs, byte? appleStart = null)
        {
            Monitor?.Cancellation.ThrowIfCancellationRequested();
            State current = Root().State;
            if (appleStart.HasValue) current = current with { AppleTick = appleStart.Value };
            foreach (Input input in inputs)
            {
                if (Player.Update(current, input, CollisionMap, Physics) is not State next || !Player.IsAlive(next)) return false;
                current = next;
            }
            return CollisionMap.ReachesGoal(current.X, current.RoundedY, goal);
        }

        /// <summary>
        /// Drops direction input the screen does not need, without touching the frame count: the
        /// whole solution first, which is the degenerate case of falling through open air, then one
        /// run at a time. A candidate is only taken when the screen is still finished with strictly
        /// fewer runs, so this can never make a solution worse.
        /// </summary>
        private List<Input> SimplifyDirections(List<Input> inputs)
        {
            var best = new List<Input>(inputs);
            var stripped = best.Select(i => i & ~(Input.Left | Input.Right)).ToList();
            if (InputChanges(stripped) < InputChanges(best) && ReachesGoal(stripped))
            {
                best = stripped;
            }
            bool improved = true;
            while (improved)
            {
                improved = false;
                int start = 0;
                for (int i = 1; i <= best.Count; i++)
                {
                    if (i != best.Count && best[i] == best[start]) continue;
                    var candidate = new List<Input>(best);
                    for (int frame = start; frame < i; frame++)
                    {
                        candidate[frame] &= ~(Input.Left | Input.Right);
                    }
                    if (InputChanges(candidate) < InputChanges(best) && ReachesGoal(candidate))
                    {
                        best = candidate;
                        improved = true;
                        break;
                    }
                    start = i;
                }
            }
            return best;
        }
        private static string Strategy(List<Input> inputs) =>
            $"Frames: {inputs.Count}\n\nVertical inputs:\n{SearchOutput.GetVerticalInputString(inputs, true)}\n\n" +
            $"Horizontal inputs:\n{SearchOutput.GetHorizontalInputString(inputs)}\n\nInputs per frame:\n{SearchOutput.GetInputString(inputs)}";

        /// <summary>Frames of the two routes that do not visit the same positions.</summary>
        private static int RouteDistance(string left, string right)
        {
            string[] a = left.Split(';', StringSplitOptions.RemoveEmptyEntries);
            string[] b = right.Split(';', StringSplitOptions.RemoveEmptyEntries);
            int diff = 0;
            for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
            {
                if (a[i] != b[i])
                {
                    diff++;
                }
            }
            return diff;
        }

        /// <summary>The positions the last solution visits, used to tell two routes apart.</summary>
        private string Fingerprint(List<Input> inputs)
        {
            StringBuilder sb = new();
            PlayerNode current = Root();
            sb.Append(current.State.X).Append(':').Append(UseFloat32 || Retried ? current.State.Y : current.State.RoundedY).Append(';');
            foreach (Input input in inputs)
            {
                PlayerNode? next = current.NewState(input, CollisionMap);
                if (next is null)
                {
                    break;
                }
                current = next;
                sb.Append(current.State.X).Append(':').Append(UseFloat32 || Retried ? current.State.Y : current.State.RoundedY).Append(';');
            }
            return sb.ToString();
        }

        /// <summary>Shows the panels of one candidate.</summary>
        private void Show(SolutionCandidate candidate)
        {
            Strat = candidate.Strat;
            Macro = candidate.Macro;
            PlayerPath = candidate.Points;
        }

        /// <summary>
        /// Layered grouped BFS. Optimal, and it shares one vertical simulation between every state
        /// that has the same exact vertical state, which is where most of the speedup comes from.
        /// </summary>
        public SearchResult RunLayered() => RunLayered(true);

        private SearchResult RunLayered(bool draw)
        {
            var startTime = Stopwatch.GetTimestamp();
            FloodFillElapsed = TimeSpan.Zero;
            SearchElapsed = TimeSpan.Zero;
            VisitedPlaneCount = 0;
            VisitedBitmapBytes = 0;
            VisitedOverflowCount = 0;
            PathLinkCount = 0;
            PathLinkPackedBytes = 0;
            PathLinkWideCount = 0;
            PathLinkWideBytes = 0;
            PathLinkTotalBytes = 0;
            LayeredUpperBound = uint.MaxValue;
            LayeredBeamSucceeded = false;
            LayeredSimulations = 0;

            PlayerNode root = Root();
            // The layered search uses its own admissible table; this fill only feeds the heat map.
            FloodFill();
            FloodFillElapsed = Stopwatch.GetElapsedTime(startTime);
            var layeredStart = Stopwatch.GetTimestamp();
            var layered = new LayeredSearch(CollisionMap, start, goal, startingVSpeed, DisableCactus, UseVerticalBound, PreferConcise, Physics, InitialTick) { Monitor = Monitor };
            List<Input>? inputs;
            if (LayeredUsesAStarBound)
            {
                if (draw) Monitor?.Begin("A* · finding frame limit");
                SearchResult reference = RunNodeSearch(false);
                List<Input> referenceInputs = lastInputs;
                uint bound = reference.Success ? (uint)ParseFrames(Strat) : uint.MaxValue;
                if (draw) Monitor?.Begin("Optimal · layered search");
                inputs = bound == uint.MaxValue ? null : layered.RunWithBound(bound);
                // The sweep carries a per state minimum of the input changes, but its
                // deduplication only keeps the first arrival, so it can come out more verbose than
                // the A* it was bounded by. Same frame count, so take whichever reads shorter.
                if (inputs != null && PreferConcise && referenceInputs.Count == inputs.Count
                    && InputChanges(referenceInputs) < InputChanges(inputs))
                {
                    inputs = referenceInputs;
                }
            }
            else
            {
                if (draw) Monitor?.Begin("Optimal · beam and layered search");
                inputs = layered.Run(Math.Max(1, BeamWidth));
            }
            LayeredElapsed = Stopwatch.GetElapsedTime(layeredStart);
            SearchElapsed = LayeredElapsed;
            LayeredSimulations = layered.SimulatedUpdates;
            LayeredUpperBound = layered.UpperBound;
            LayeredBeamSucceeded = layered.BeamSucceeded;
            VisitedPlaneCount = 0;
            NodesVisited = layered.VisitedStates.ToString();
            TimeTaken = LayeredElapsed.ToString(@"dd\:hh\:mm\:ss\.ff");
            if (draw)
            {
                VisualizeSearch.CountStates(layered.ClosedStates);
                VisualizeSearch.HeuristicMap(GoalDistance);
            }

            if (inputs == null)
            {
                Strat = "SEARCH FAILURE";
                return new SearchResult(Strat, "", false, layered.VisitedStates);
            }

            // Direction input the screen does not need only pads the notation, so it is dropped
            // before anything is derived from the inputs: the drawn path, the exported macro and the
            // candidate list all have to describe the solution that is actually shown.
            if (PreferConcise)
            {
                inputs = SimplifyDirections(inputs);
            }
            PointCollection points = SearchOutput.GetPathPoints(root, inputs, CollisionMap);
            PlayerPath = points;
            lastInputs = inputs;
            Macro = SearchOutput.GetMacro(inputs);
            Strat = $"Frames: {inputs.Count}\n\nVertical inputs:\n{SearchOutput.GetVerticalInputString(inputs, true)}\n\nHorizontal inputs:\n{SearchOutput.GetHorizontalInputString(inputs)}\n\nInputs per frame:\n{SearchOutput.GetInputString(inputs)}";
            return new SearchResult(Strat, Macro, true, layered.VisitedStates);
        }

        private SearchResult RunPrimary()
        {
            if (RetryPrecision && PrecisionBudget < 1) throw new ArgumentOutOfRangeException(nameof(PrecisionBudget));
            int limit = RetryPrecision ? PrecisionBudget : int.MaxValue;
            int total = 0;
            TimeSpan elapsed = TimeSpan.Zero;
            SearchResult Pass(bool fine = false, LaunchPlan? launch = null)
            {
                Monitor?.Cancellation.ThrowIfCancellationRequested();
                int remaining = limit - total;
                // A failed experimental proposal must not allow an unbounded speculative search.
                if (launch != null) remaining = Math.Min(remaining, 1_000_000);
                var result = RunNodeSearch(fine: fine, limit: remaining, previous: total, launch: launch);
                total += result.Visited;
                elapsed += SearchElapsed;
                BudgetReached = !result.Success && total >= limit;
                return result;
            }

            SearchResult Finish(SearchResult result)
            {
                SearchElapsed = elapsed;
                NodesVisited = total.ToString();
                TimeTaken = elapsed.ToString(@"dd\:hh\:mm\:ss\.ff");
                return new SearchResult(Strat, result.Macro, result.Success, total);
            }

            if (AlignLaunch && CanAlignLaunch &&
                !CollisionMap.ReachesGoal(StartX, Root().State.RoundedY, goal))
            {
                Monitor?.Begin("Scanning launch heights");
                long before = Stopwatch.GetTimestamp();
                var plan = LaunchAlignment.Find(CollisionMap, Root().State, GoalX, Monitor?.Cancellation ?? default);
                elapsed += Stopwatch.GetElapsedTime(before);
                if (plan != null)
                {
                    var aligned = Pass(launch: plan);
                    if (aligned.Success)
                    {
                        LaunchY = plan.State.Y;
                        LaunchFrames = plan.Prefix.Count;
                        return Finish(aligned);
                    }
                    if (BudgetReached) return Finish(aligned);
                }
            }

            var first = Pass();
            FirstPassVisited = first.Visited;
            if (!RetryPrecision || first.Success || BudgetReached || first.Visited == 0) return Finish(first);
            Retried = true;
            return Finish(Pass(fine: true));
        }

        private SearchResult RunNodeSearch(bool draw = true, bool fine = false, int limit = int.MaxValue,
            int previous = 0, LaunchPlan? launch = null)
        {
            if (!CollisionMap.HasApples)
                return RunPass<StaticMap>(draw, fine, limit, previous, launch, false);

            // First try one arrival per spatial key. Physics always uses the actual
            // counter. If this loses a necessary wait, reopen all 30 arrival times.
            // When no transition was blocked exclusively by one sprite there
            // is no edge that waiting for another sprite could have opened.
            bool blocked = false;
            Action? observe = InitialTick < AppleClock.Period ? () => blocked = true : null;
            var first = RunPass<AppleMap>(draw, fine, limit, previous, launch, false, observe);
            if (first.Success || !blocked || first.Visited >= limit) return first;
            var elapsed = SearchElapsed;
            var timed = RunPass<AppleMap>(draw, fine, limit - first.Visited, previous + first.Visited, launch, true);
            SearchElapsed += elapsed;
            NodesVisited = (first.Visited + timed.Visited).ToString();
            return new SearchResult(Strat, timed.Macro, timed.Success, first.Visited + timed.Visited);
        }

        private SearchResult RunPass<TTiming>(bool draw, bool fine, int limit, int previous, LaunchPlan? launch, bool timed,
            Action? onAppleBlock = null) where TTiming : struct, IMapTiming
        {
            var startTime = Stopwatch.GetTimestamp();
            SearchElapsed = TimeSpan.Zero;
            VisitedPlaneCount = 0;
            VisitedBitmapBytes = 0;
            VisitedOverflowCount = 0;
            PathLinkCount = 0;
            PathLinkPackedBytes = 0;
            PathLinkWideCount = 0;
            PathLinkWideBytes = 0;
            PathLinkTotalBytes = 0;
            // The retry has the same map and goal. Keep the lower bounds and both passes' heat.
            if (previous == 0)
            {
                FloodFill();
                FloodFillElapsed = Stopwatch.GetElapsedTime(startTime);
            }
            var searchStartTime = Stopwatch.GetTimestamp();

            bool disableCactus = DisableCactus;
            int heuristicWeight = Math.Max(1, HeuristicWeight);
            uint nudgePenalty = (uint)Math.Max(0, NudgePenalty);
            // FacingRight is invisible to the physics on a map without vines, so it is
            // left out of the deduplication key and roughly halves the state space.
            bool ignoreFacing = !CollisionMap.HasVines && !PlayerNode.DisableFacingNormalization;
            PlayerNode root = Root();

            var entry = launch?.State ?? root.State;
            root.PathCost = 0;
            int nodesVisited;


            bool admissible = UseAdmissibleHeuristic;
            if (admissible) admissibleTable = AdmissibleDistance.Build(CollisionMap, goal);
            ushort[]? verticalTable = UseVerticalBound ? VerticalBound.Build(CollisionMap, goal.y) : null;
            uint rootDistance = admissible ? AdmissibleDistance.At(admissibleTable!.Value, entry.X, entry.Y)
                : Distance(launch == null ? root : new PlayerNode(entry, Physics));
            rootDistance = Combine(rootDistance, verticalTable, entry);
            var openSet = new BucketQueue();
            if (CandidateCount > 1 && PlayerNode.RerollSeed != 0)
            {
                // Only collection retries can discard a longer route against the reference.
                openSet.Jitter = 2;
                openSet.SeedJitter(PlayerNode.RerollSeed);
            }

            var pathLinks = new PathLinkStore();
            // Frame index of every path link, needed to forbid a frame while collecting. Index 0 is
            // the root sentinel.
            List<int>? depths = exclusions == null ? null : new List<int> { 0 };
            pathLinks.ReserveRootSentinel();
            // Include every prefix input in the ordinary reconstruction chain. Replay,
            // simplification, state export and frame zero still use the original root.
            int parent = 0;
            if (launch != null)
                foreach (var input in launch.Prefix) parent = pathLinks.Add(parent, input);
            openSet.Push(new SearchNode(entry, parent), 0, rootDistance, heuristicWeight);
            var visitedStateKeys = new VisitedStateSet(fine, timed);
            var neighborCandidates = new NeighborCandidate[PlayerNode.MaxNeighborCount];

            if (rootDistance != uint.MaxValue)
            {
                if (draw) Monitor?.Begin(timed ? "A* · apple timing" : fine ? "A* · retry at 0.02" : launch != null ? "A* · aligned launch" : "A* search", previous);
                int expanded = 0;
                bool rootVisited = false;
                while (openSet.TryPop(out SearchNode v, out uint vCost))
                {
                    if ((expanded++ & 4095) == 0) Monitor?.Check(previous + visitedStateKeys.Count);
                    State vState = v.State;
                    if (CollisionMap.ReachesGoal(v.X, v.RoundedY, goal))
                    {
                        SearchElapsed = Stopwatch.GetElapsedTime(searchStartTime);
                        (List<Input> inputs, PointCollection _) = SearchOutput.GetPath(root, v.NodeIndex, pathLinks, CollisionMap);
                        TimeTaken = Stopwatch.GetElapsedTime(startTime).ToString(@"dd\:hh\:mm\:ss\.ff");
                        // Direction input the screen does not need only pads the notation, so it is
                        // dropped before the path is drawn or the macro is written.
                        if (PreferConcise)
                        {
                            inputs = SimplifyDirections(inputs);
                        }
                        PointCollection points = SearchOutput.GetPathPoints(root, inputs, CollisionMap);
                        lastInputs = inputs;
                        Macro = SearchOutput.GetMacro(inputs);
                        Strat = $"Frames: {inputs.Count}\n\nVertical inputs:\n{SearchOutput.GetVerticalInputString(inputs, true)}\n\nHorizontal inputs:\n{SearchOutput.GetHorizontalInputString(inputs)}\n\nInputs per frame:\n{SearchOutput.GetInputString(inputs)}";
                        PlayerPath = points;

                        if (draw)
                        {
                            VisualizeSearch.CountStates(openSet, ExtractCounts());
                            VisualizeSearch.HeuristicMap(GoalDistance);
                        }
                        nodesVisited = visitedStateKeys.Count;
                        NodesVisited = nodesVisited.ToString();
                        CaptureVisitedStorage(visitedStateKeys);
                        CapturePathStorage(pathLinks);

                        return new SearchResult(Strat, macro, true, nodesVisited);
                    }
                    // Keep the original goal-at-root visited count while ensuring
                    // the root is present before any of its neighbors are checked.
                    if (!rootVisited)
                    {
                        visitedStateKeys.Add(PlayerNode.StateKey(vState, ignoreFacing, fine), vState.AppleTick);
                        if (visitedStateKeys.Count >= limit) break;
                        rootVisited = true;
                    }

                    uint currentPathCost = vCost;
                    int childDepth = depths == null ? 0 : depths[v.NodeIndex] + 1;
                    int neighborCount = PlayerNode.GetNeighborCandidates<TTiming>(vState, CollisionMap, neighborCandidates,
                        disableCactus, ignoreFacing, Physics, fine, onAppleBlock);
                    for (int i = 0; i < neighborCount; i++)
                    {
                        ref readonly NeighborCandidate candidate = ref neighborCandidates[i];
                        // Collecting alternatives: this frame may not use a forbidden feature, so the
                        // solution has to time it differently. Checked before the state is claimed.
                        if (depths != null && IsExcluded(childDepth, candidate.Input))
                        {
                            continue;
                        }

                        // A state is marked discovered when it is first enqueued.
                        // Consequently the old openSet.Contains/UpdatePriority
                        // branch could never be reached for an equal state.
                        bool added = TTiming.HasApples ? visitedStateKeys.Add(candidate.Key, candidate.State.AppleTick)
                            : visitedStateKeys.AddSpatial(candidate.Key);
                        if (!added)
                        {
                            continue;
                        }

                        if (visitedStateKeys.Count >= limit) break;

                        // A nudge frame walks one pixel further than a normal one, so it has to
                        // earn that pixel back through NudgePenalty. The heuristic stays a lower
                        // bound on the cost because the cost can only grow.
                        uint newCost = currentPathCost + 1;
                        if (nudgePenalty > 0 && (candidate.Input & (Input.NudgeLeft | Input.NudgeRight)) != Input.Neutral)
                        {
                            newCost += nudgePenalty;
                        }
                        int roundedY = candidate.State.RoundedY;
                        int pixelIndex = PixelIndex(candidate.State.X, roundedY);
                        if (CollectHeatMap && (pixelInfo[pixelIndex] & 0xFFFF0000u) != 0xFFFF0000u)
                        {
                            pixelInfo[pixelIndex] += CounterStep;
                        }
                        uint distance = admissible
                            ? AdmissibleDistance.At(admissibleTable!.Value, candidate.State.X, candidate.State.Y)
                            : (pixelInfo[pixelIndex] & HeuristicMask) is var rawDistance && rawDistance == HeuristicUnreachable ? uint.MaxValue : rawDistance;
                        distance = Combine(distance, verticalTable, candidate.State);
                        int nodeIndex = pathLinks.Add(v.NodeIndex, candidate.Input);
                        depths?.Add(childDepth);
                        SearchNode w = new(candidate.State, nodeIndex);
                        openSet.Push(w, newCost, distance, heuristicWeight);
                    }
                    if (visitedStateKeys.Count >= limit) break;

                }
            }

            
            SearchElapsed = Stopwatch.GetElapsedTime(searchStartTime);
            Strat = visitedStateKeys.Count >= limit ? "State limit reached. The search is incomplete." : "SEARCH FAILURE";
            if (draw)
            {
                VisualizeSearch.CountStates(openSet, ExtractCounts());
                VisualizeSearch.HeuristicMap(GoalDistance);
            }
            nodesVisited = visitedStateKeys.Count;
            NodesVisited = nodesVisited.ToString();
            CaptureVisitedStorage(visitedStateKeys);
            CapturePathStorage(pathLinks);
            TimeTaken = Stopwatch.GetElapsedTime(startTime).ToString(@"hh\:mm\:ss\.ff");
            return new SearchResult(Strat, "", false, nodesVisited);
        }

        /// <summary>Unpacks the explored state counter for the heat map.</summary>
        private int[] ExtractCounts()
        {
            int[] counts = new int[Map.WIDTH * Map.HEIGHT];
            for (int i = 0; i < counts.Length; i++) counts[i] = (int)(pixelInfo[i] >> 16);
            return counts;
        }

        private static uint Combine(uint geometric, ushort[]? vertical, State state)
        {
            if (vertical == null || geometric == uint.MaxValue) return geometric;
            uint bound = VerticalBound.At(vertical, state.Y, state.VSpeed, (state.Flags & Bools.CanDJump) != Bools.None);
            return Math.Max(geometric, bound);
        }

        internal static int ParseFrames(string strat)        {
            const string prefix = "Frames: ";
            if (!strat.StartsWith(prefix)) return int.MaxValue;
            int end = strat.IndexOf('\n');
            string text = end < 0 ? strat.Substring(prefix.Length) : strat.Substring(prefix.Length, end - prefix.Length);
            return int.TryParse(text.Trim(), out int frames) ? frames : int.MaxValue;
        }

        private static ulong Priority(uint cost, uint timestamp) => ((ulong)cost << 32) | timestamp;
        private static int PixelIndex(int x, int y) => y * Map.WIDTH + x;

        /// <summary>
        /// The flags the player starts a screen with. When cactus is forbidden the jump key also starts
        /// released, so the first frames cannot release a key that was never pressed.
        /// </summary>
        private static Bools RootFlags(bool disableCactus) =>
            disableCactus ? Bools.CanDJump | Bools.FacingRight | Bools.JumpReleased : Bools.CanDJump | Bools.FacingRight;

        private void CaptureVisitedStorage(VisitedStateSet states)
        {
            VisitedPlaneCount = states.AllocatedPlaneCount;
            VisitedBitmapBytes = states.BitmapBytes;
            VisitedOverflowCount = states.OverflowCount;
        }

        private void CapturePathStorage(PathLinkStore links)
        {
            PathLinkCount = links.Count;
            PathLinkPackedBytes = links.PackedBytes;
            PathLinkWideCount = links.WideCount;
            PathLinkWideBytes = links.WideBytes;
            PathLinkTotalBytes = links.TotalBytes;
        }
    }
    public class SearchResult
    {
        public string InputString { get; } = string.Empty;
        public string Macro { get; } = string.Empty;
        public bool Success { get; }
        public int Visited { get; }

        public SearchResult(string inputString, string macro, bool success, int visited) => (InputString, Macro, Success, Visited) = (inputString, macro, success, visited);
        public override string ToString() => JsonSerializer.Serialize(this);
    }
}
