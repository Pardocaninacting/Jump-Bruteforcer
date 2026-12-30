using static Jump_Bruteforcer.UI.UiText;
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
        public State State => new() { X = X, Y = y, VSpeed = vSpeed, PackedFlags = packedXAndFlags >> FlagsShift };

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

    public partial class Search : INotifyPropertyChanged
    {
        internal SearchMonitor? Monitor { get; set; }
        private (int x, double y) start;
        private (int x, int y) goal;
        private string _strat = "";
        private bool useFloat32, retryPrecision, alignLaunch, useLayeredBfs;
        public bool CanAlignLaunch => UseFloat32 && !UseLayeredBfs && CandidateCount == 1 && StartingVSpeed == 0 && !CollisionMap.HasVines;
        public bool CanRetryPrecision => !UseLayeredBfs;
        public bool CanSetNudgePenalty => AllowNudge && !UseLayeredBfs;

        private void UpdateRetryAvailability()
        {
            if (!CanRetryMultiState) RetryMultiState = false;
            OnPropertyChanged(nameof(CanRetryMultiState));
        }

        private void UpdateLaunchAvailability()
        {
            if (!CanAlignLaunch) AlignLaunch = false;
            OnPropertyChanged(nameof(CanAlignLaunch));
            UpdateSetupNudges();
        }

        public bool AlignLaunch
        {
            get => alignLaunch;
            set
            {
                if (alignLaunch == value || (value && !CanAlignLaunch)) return;
                alignLaunch = value;
                UpdateSetupNudges();
                OnPropertyChanged();
            }
        }
        public double? LaunchY { get; private set; }
        public int? LaunchX { get; private set; }
        internal bool MissedLaunchColumn { get; private set; }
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
                if (value) RetryMultiState = false;
                retryPrecision = value;
                OnPropertyChanged();
            }
        }
        private bool retryMultiState;
        public bool CanRetryMultiState => !UseLayeredBfs && CandidateCount == 1;
        public bool RetryMultiState
        {
            get => retryMultiState;
            set
            {
                if (retryMultiState == value || (value && !CanRetryMultiState)) return;
                if (value) RetryPrecision = false;
                retryMultiState = value;
                OnPropertyChanged();
            }
        }
        internal int MultiStateBudget { get => Tuning.MultiLimit; set => Tuning = Tuning with { MultiLimit = value }; }
        internal int FirstPassBudget { get => Tuning.MultiFirst; set => Tuning = Tuning with { MultiFirst = value }; }

        // Only the opt-in primary A* search shares this cap across the two resolutions.
        public int PrecisionBudget { get => Tuning.PrecisionLimit; set => Tuning = Tuning with { PrecisionLimit = value }; }
        public bool Retried { get; private set; }
        public bool BudgetReached { get; private set; }
        public int FirstPassVisited { get; private set; }
        internal int LaunchVisited { get; private set; }
        internal int RetryVisited { get; private set; }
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
        private bool useJtoolPhysics;
        public CollisionMap CollisionMap
        {
            get => _collisionMap;
            set
            {
                _collisionMap = value.WithJtoolPhysics(useJtoolPhysics);
                UpdateLaunchAvailability();
            }
        }
        public bool UseJtoolVines
        {
            get => UseJtoolPhysics;
            set => UseJtoolPhysics = value;
        }
        public bool UseJtoolPhysics
        {
            get => useJtoolPhysics;
            set
            {
                if (value == useJtoolPhysics) return;
                useJtoolPhysics = value;
                _collisionMap = _collisionMap.WithJtoolPhysics(value);
                OnPropertyChanged();
            }
        }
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
        public int HeuristicWeight { get => Tuning.Weight; set => Tuning = Tuning with { Weight = value }; }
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
                UpdateRetryAvailability();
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
        public bool DisableCactus { get { return disableCactus; } set { disableCactus = value; UpdateSetupNudges(); OnPropertyChanged(); } }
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
        /// A/D frame pay for itself, 2 discourages it more strongly without excluding it.
        /// A nudge frame walks 4px instead of 3, so without a penalty the search spends one every
        /// frame, which no player can press. Has no effect while AllowNudge is off.
        /// </summary>
        public int NudgePenalty
        {
            get => nudgePenalty;
            set
            {
                nudgePenalty = Math.Max(0, value);
                OnPropertyChanged();
                OnPropertyChanged(nameof(NudgeChoice));
            }
        }

        // The simulator must still accept A/D while replaying an alignment prefix.
        // Limit which inputs the search generates, without changing replay physics.
        public bool CanNudgeSetup => AlignLaunch && !DisableCactus && !CollisionMap.HasApples;
        private bool setupOnly;
        public bool SetupOnly
        {
            get => setupOnly;
            set
            {
                if (value == setupOnly || (value && !CanNudgeSetup)) return;
                setupOnly = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(NudgeChoice));
            }
        }
        public int NudgeChoice
        {
            get => SetupOnly ? 3 : NudgePenalty;
            set
            {
                if (value == 3) SetupOnly = true;
                else if (value is >= 0 and <= 2)
                {
                    SetupOnly = false;
                    NudgePenalty = value;
                }
            }
        }

        private void UpdateSetupNudges()
        {
            if (SetupOnly && !CanNudgeSetup)
            {
                // Losing the preparation pass must never grant A/D to ordinary jumps.
                AllowNudge = false;
                SetupOnly = false;
            }
            OnPropertyChanged(nameof(CanNudgeSetup));
        }
        /// <summary>
        /// Simplify the inputs of a single A* or layered route at its existing frame count.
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
                UpdateRetryAvailability();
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
                CandidateCount = value ? Tuning.Routes : 1;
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
            useJtoolPhysics = collision.JtoolPhysics;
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
            LaunchX = null;
            MissedLaunchColumn = false;
            LaunchFrames = 0;
            LaunchVisited = FirstPassVisited = RetryVisited = 0;
            Macro = "";
            PlayerPath = new();
            Monitor?.Begin("Progress.Prepare");
            // Keep a deterministic reference when collecting alternatives.
            PlayerNode.RerollSeed = seed;
            SearchResult result;
            try
            {
                result = UseLayeredBfs ? RunLayered(true) : RunPrimary();
            }
            finally
            {
                // The shuffle belongs to one search, not to the process.
                PlayerNode.RerollSeed = 0;
            }
            if (result.Success && refineAuto) RefineAutoInputs(result.Visited);
            CollectCandidates(result);
            if (result.Success) SearchOutput.WriteStates(Root(), Candidates[0].Inputs, CollisionMap);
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
                Monitor?.Begin("Progress.Alternative", 0, attempt);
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
                    Monitor?.Begin("Progress.Jump", 0, round + 1);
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
                Monitor?.Begin("Progress.Layered");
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
                    var refined = SimplifyInputs(path, excluded: collector.Exclusions);
                    string sweepFingerprint = Fingerprint(refined);
                    if (seen.Add(sweepFingerprint))
                    {
                        gathered.Add(new SolutionCandidate(gathered.Count + 1, refined.Count, InputChanges(refined),
                            refined.Count - frames, SearchOutput.GetMacro(refined), Strategy(refined),
                            SearchOutput.GetPathPoints(Root(), refined, CollisionMap),
                            sweepFingerprint, SearchOutput.GetVerticalInputString(refined, true)) { Inputs = refined.ToImmutableArray() });
                    }

                    // Branch on the original jump times even when simplification
                    // removed a hop or two spellings converged on the same path.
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
            if (CandidateCount > 1) Monitor?.Begin("Progress.Replay");
            AddTimingVariants(gathered, primaryInputs, seen);
            extra.Stop();

            // Use the same tie-breaker for the primary route and collected alternatives.
            InputSimplifier.Effort Rank(SolutionCandidate candidate) => PreferConcise
                ? candidate.Effort : new(0, 0, candidate.Runs, 0);
            var groups = new Dictionary<string, SolutionCandidate>();
            foreach (SolutionCandidate candidate in gathered)
            {
                // Validate the actual exported inputs against the requested goal, before ranking.
                if (candidate.Points.Count != candidate.Frames + 1 ||
                    !ReachesGoal(candidate.Inputs, recordTiming: candidate)) continue;
                if (groups.TryGetValue(candidate.Structure, out SolutionCandidate? kept))
                {
                    kept.Variants++;
                    if (Rank(candidate).CompareTo(Rank(kept)) < 0)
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
            if (groups.Count == 0) throw InvalidOperation("Error.NoReplay");
            int shortest = groups.Values.Min(c => c.Frames);
            foreach (SolutionCandidate candidate in groups.Values.OrderBy(c => c.Frames).ThenBy(Rank))
            {
                uint valid = 0;
                if (CollisionMap.HasApples && InitialTick < AppleClock.Period)
                {
                    // Only certify start ticks once, after all simplification.
                    for (byte tick = 0; tick < AppleClock.Period; tick++)
                        if (ReachesGoal(candidate.Inputs, tick)) valid |= 1u << tick;
                }
                string strategy = Annotate(candidate.Strat, candidate, valid, UI.TextCatalog.English);
                Candidates.Add(new SolutionCandidate(Candidates.Count + 1, candidate.Frames, candidate.Runs,
                    candidate.Frames - shortest, candidate.Macro, strategy, candidate.Points,
                    candidate.Fingerprint, candidate.Structure) { Variants = candidate.Variants, Inputs = candidate.Inputs, Physics = Physics,
                    AppleStart = CollisionMap.HasApples ? InitialTick : null, ValidAppleStarts = valid, Timing = candidate.Timing });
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
        private bool ReachesGoal(IReadOnlyList<Input> inputs, byte? appleStart = null,
            SolutionCandidate? recordTiming = null)
        {
            Monitor?.Cancellation.ThrowIfCancellationRequested();
            State current = Root().State;
            if (appleStart.HasValue) current = current with { AppleTick = appleStart.Value };
            // Only the selected apple tick describes the route shown in the inspector.
            GoalTiming? timing = recordTiming == null ? null : GoalTiming.Observe(null, current, 0, CollisionMap, goal);
            for (int frame = 0; frame < inputs.Count; frame++)
            {
                if (Player.Update(current, inputs[frame], CollisionMap, Physics) is not State next || !Player.IsAlive(next)) return false;
                if (frame + 1 < inputs.Count && CollisionMap.OnWarp(next)) return false;
                current = next;
                if (recordTiming != null)
                    timing = GoalTiming.Observe(timing, current, frame + 1, CollisionMap, goal);
            }
            if (recordTiming != null) recordTiming.Timing = timing;
            return CollisionMap.ReachesGoal(current, goal);
        }

        private List<Input> SimplifyInputs(List<Input> inputs, int prefix = 0,
            IReadOnlySet<(int Depth, Input Mask)>? excluded = null, bool exactEnd = false)
        {
            if (!PreferConcise) return inputs;
            var simplified = InputSimplifier.Simplify(inputs, Root().State, CollisionMap, goal, Physics,
                prefix, Monitor?.Cancellation ?? default, excluded ?? exclusions, exactEnd);
            return simplified != inputs && ReachesGoal(simplified) ? simplified : inputs;
        }

        private void SetSolution(PlayerNode root, List<Input> inputs)
        {
            if(ViaMark!=null && !KeepVia(inputs))return;
            lastInputs = inputs;
            PlayerPath = SearchOutput.GetPathPoints(root, inputs, CollisionMap);
            Macro = SearchOutput.GetMacro(inputs);
            Strat = Strategy(inputs);
        }
        private string Annotate(string strategy, SolutionCandidate candidate, uint valid, UI.TextCatalog text)
        {
            if (LaunchX is int x && LaunchY is double y)
            {
                // F000 is the initial state. The last setup frame precedes the jump.
                string note = text.Format("Report.Align", LaunchFrames, x, x % PhysicsParams.WALKING_SPEED) +
                    $"Y {AlignmentSolver.FormatY(y)}\n";
                if (SetupOnly && AllowNudge)
                {
                    int frame = 0;
                    while (frame < LaunchFrames && (candidate.Inputs[frame] & (Input.NudgeLeft | Input.NudgeRight)) == 0)
                        frame++;
                    if (frame == LaunchFrames) note += text["Report.NoAD"];
                    else
                    {
                        var key = (candidate.Inputs[frame] & Input.NudgeLeft) != 0 ? "A" : "D";
                        int from = (int)candidate.Points[frame].X % PhysicsParams.WALKING_SPEED;
                        int to = (int)candidate.Points[frame + 1].X % PhysicsParams.WALKING_SPEED;
                        note += $"F{frame + 1} · {key} · XA {from} → {to}\n";
                    }
                }
                strategy = strategy.Insert(strategy.IndexOf('\n') + 1, note);
            }
            if (CollisionMap.HasApples)
            {
                var note = text.Format("Report.Apple", UI.UiText.Tick(InitialTick, text));
                if (InitialTick < AppleClock.Period) note += text.Format("Report.Ticks", AppleClock.Ranges(valid));
                strategy = strategy.Insert(strategy.IndexOf('\n') + 1, note + "\n");
            }
            return strategy;
        }

        private static string Strategy(List<Input> inputs) => Strategy(inputs, UI.TextCatalog.English);

        private static string Strategy(List<Input> inputs, UI.TextCatalog text) =>
            text.Format("Report.Vertical", inputs.Count, SearchOutput.GetVerticalInputString(inputs, true)) +
            text.Format("Report.Horizontal", SearchOutput.GetHorizontalInputString(inputs), SearchOutput.GetInputString(inputs, text));

        internal string DisplayStrategy(UI.TextCatalog text)
        {
            if (Candidates.Count == 0) return ViaMark!=null || AutoPassCount > 0 ? FormatAutoResult(text, "") : UI.SearchSetup.FailureDetails(this, text);
            if ((uint)SelectedCandidateIndex >= Candidates.Count) return "";
            var route = Candidates[SelectedCandidateIndex];
            var strategy = Annotate(Strategy(route.Inputs.ToList(), text), route, route.ValidAppleStarts, text);
            return AutoPassCount > 0 ? FormatAutoResult(text, strategy) : strategy;
        }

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
        public SearchResult RunLayered()
        {
            var result = RunLayered(true);
            if (result.Success) SearchOutput.WriteStates(Root(), lastInputs, CollisionMap);
            return result;
        }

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
            var layered = new LayeredSearch(CollisionMap, start, goal, startingVSpeed, DisableCactus, UseVerticalBound, PreferConcise, Physics, InitialTick)
                { Monitor = Monitor, Exclusions = exclusions };
            List<Input>? inputs, referenceInputs = null;
            if (LayeredUsesAStarBound)
            {
                if (draw) Monitor?.Begin("Progress.Bound");
                SearchResult reference = RunNodeSearch(false);
                referenceInputs = lastInputs;
                uint bound = reference.Success ? (uint)referenceInputs.Count : uint.MaxValue;
                if (draw) Monitor?.Begin("Progress.LayeredFrames");
                inputs = bound == uint.MaxValue ? null : layered.RunWithBound(bound);
            }
            else
            {
                if (draw) Monitor?.Begin("Progress.Beam");
                inputs = layered.Run(Math.Max(1, BeamWidth));
            }
            if (inputs != null && PreferConcise)
            {
                // A* already refined its bound. Refine the sweep too before comparing them.
                inputs = SimplifyInputs(inputs);
                if (referenceInputs?.Count == inputs.Count &&
                    InputSimplifier.Measure(referenceInputs).CompareTo(InputSimplifier.Measure(inputs)) < 0)
                    inputs = referenceInputs;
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

            SetSolution(root, inputs);
            return new SearchResult(Strat, Macro, true, layered.VisitedStates);
        }

        private SearchResult RunPrimary()
        {
            if (RetryPrecision && PrecisionBudget < 1) throw new ArgumentOutOfRangeException(nameof(PrecisionBudget));
            if (RetryMultiState && (MultiStateBudget < 2 || FirstPassBudget < 1))
                throw new ArgumentOutOfRangeException(nameof(MultiStateBudget));
            if (!Tuning.Primary.Valid || !RetryGrid.Valid || Tuning.Slots is not (1 or 2 or 4))
                throw new ArgumentOutOfRangeException(nameof(Tuning));
            int limit = StateLimit ?? int.MaxValue;
            int total = 0;
            TimeSpan elapsed = TimeSpan.Zero;
            SearchResult Pass(bool fine = false, LaunchPlan? launch = null, LaunchApproach? approach = null)
            {
                Monitor?.Cancellation.ThrowIfCancellationRequested();
                int remaining = limit - total;
                // A failed experimental proposal must not allow an unbounded speculative search.
                if (launch != null) remaining = Math.Min(remaining, 1_000_000);
                var result = approach == null
                    ? RunNodeSearch(fine: fine, limit: remaining, previous: total, launch: launch)
                    : RunPass<StaticMap>(true, false, Math.Min(remaining, 500_000), total, launch, false, approach: approach);
                total += result.Visited;
                if (launch != null || approach != null) LaunchVisited += result.Visited;
                elapsed += SearchElapsed;
                BudgetReached = !result.Success && total >= limit;
                return result;
            }

            SearchResult Finish(SearchResult result)
            {
                if (Retried) RetryVisited = total - FirstPassVisited - LaunchVisited;
                SearchElapsed = elapsed;
                NodesVisited = total.ToString();
                TimeTaken = elapsed.ToString(@"dd\:hh\:mm\:ss\.ff");
                return new SearchResult(Strat, result.Macro, result.Success, total);
            }

            if (AlignLaunch && CanAlignLaunch &&
                !CollisionMap.ReachesGoal(Root().State, goal))
            {
                Monitor?.Begin("Progress.Align");
                long before = Stopwatch.GetTimestamp();
                var token = Monitor?.Cancellation ?? default;
                var plan = LaunchAlignment.Find(CollisionMap, Root().State, GoalX, token);
                var approach = plan == null && !DisableCactus
                    ? LaunchApproach.Locate(CollisionMap, Root().State, GoalX, token) : null;
                elapsed += Stopwatch.GetElapsedTime(before);
                if (approach != null)
                {
                    var arrival = Pass(launch: LaunchApproach.WaitForFloor(CollisionMap, Root().State), approach: approach);
                    MissedLaunchColumn = approach.MissedPhase && approach.Plan == null;
                    if (arrival.Success || BudgetReached) return Finish(arrival);
                    plan = approach.Plan;
                }
                if (plan != null)
                {
                    var aligned = Pass(launch: plan);
                    if (aligned.Success)
                    {
                        LaunchX = plan.State.X;
                        LaunchY = plan.State.Y;
                        LaunchFrames = plan.Prefix.Count;
                        return Finish(aligned);
                    }
                    if (BudgetReached) return Finish(aligned);
                }
            }

            // Leave room for the second pass even on large XA rooms where a
            // normal search (including an apple-clock retry) could run for hours.
            int sharedLimit = limit;
            if (FirstLimit > 0 && total < sharedLimit - 1)
                limit = (int)Math.Min(limit - 1L, (long)total + FirstLimit);
            var first = Pass();
            FirstPassVisited = first.Visited;
            if (RetryMultiState && !first.Success && total < sharedLimit)
            {
                Retried = true;
                bool truncated = BudgetReached;
                var retry = RunMultiState(total, MultiStateBudget - total);
                total += retry.Visited;
                elapsed += SearchElapsed;
                BudgetReached = !retry.Success && (truncated || total >= MultiStateBudget);
                return Finish(retry);
            }
            if (!RetryPrecision || first.Success || total >= sharedLimit || first.Visited == 0) return Finish(first);
            bool firstTruncated = BudgetReached;
            limit = sharedLimit;
            Retried = true;
            var second = Pass(fine: true);
            if (!second.Success && firstTruncated) BudgetReached = true;
            return Finish(second);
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
            Action? onAppleBlock = null, LaunchApproach? approach = null) where TTiming : struct, IMapTiming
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

            bool disableCactus = DisableCactus || approach != null;
            int heuristicWeight = approach != null ? 3 : UseLayeredBfs ? 1 : Math.Max(1, fine ? Tuning.PrecisionWeight : HeuristicWeight);
            var grid = UseLayeredBfs || approach != null ? StateGrid.Normal : fine ? Tuning.Precision : Tuning.Primary;
            bool suppressNudges = SetupOnly || approach != null;
            uint nudgePenalty = (uint)Math.Max(0, NudgePenalty);
            // Only legacy vines use facing to select a collision mask.
            bool ignoreFacing = (!CollisionMap.HasVines || UseJtoolPhysics) && !PlayerNode.DisableFacingNormalization;
            PlayerNode root = Root();

            var entry = launch?.State ?? root.State;
            if (approach != null) entry = entry with { Flags = entry.Flags | Bools.JumpReleased };
            root.PathCost = 0;
            int nodesVisited;


            bool admissible = UseAdmissibleHeuristic;
            if (admissible) admissibleTable = AdmissibleDistance.Build(CollisionMap, goal);
            ushort[]? verticalTable = UseVerticalBound && !CollisionMap.JtoolPhysics ? VerticalBound.Build(CollisionMap, goal.y) : null;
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
            var visitedStateKeys = new VisitedStateSet(grid.Wide, timed);
            var neighborCandidates = new NeighborCandidate[PlayerNode.MaxNeighborCount];

            if (rootDistance != uint.MaxValue)
            {
                if (draw && Monitor != null)
                {
                    if (approach != null) Monitor.Begin("Progress.Approach", previous);
                    else if (timed) Monitor.Begin("Progress.Apple", previous);
                    else if (fine) Monitor.Begin("Progress.Retry", previous, grid.Label);
                    else Monitor.Begin(launch != null ? "Progress.Aligned" : "Progress.AStar", previous);
                }
                int expanded = 0;
                bool rootVisited = false;
                while (openSet.TryPop(out SearchNode v, out uint vCost))
                {
                    if ((expanded++ & 4095) == 0) Monitor?.Check(previous + visitedStateKeys.Count);
                    State vState = v.State;
                    if (CollisionMap.ReachesGoal(vState, goal))
                    {
                        List<Input> inputs = SearchOutput.GetInputs(v.NodeIndex, pathLinks);
                        inputs = SimplifyInputs(inputs, launch?.Prefix.Count ?? 0);
                        SearchElapsed = Stopwatch.GetElapsedTime(searchStartTime);
                        TimeTaken = Stopwatch.GetElapsedTime(startTime).ToString(@"dd\:hh\:mm\:ss\.ff");
                        SetSolution(root, inputs);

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
                    if (approach != null && vState.VSpeed == 0 && v.RoundedY == approach.Row &&
                        approach.Reach(CollisionMap, root.State, v, pathLinks, PreferConcise, Monitor?.Cancellation ?? default))
                        break;
                    // Keep the original goal-at-root visited count while ensuring
                    // the root is present before any of its neighbors are checked.
                    if (!rootVisited)
                    {
                        visitedStateKeys.Add(PlayerNode.StateKey(vState, ignoreFacing, grid), vState.AppleTick);
                        if (visitedStateKeys.Count >= limit) break;
                        rootVisited = true;
                    }

                    uint currentPathCost = vCost;
                    int childDepth = depths == null ? 0 : depths[v.NodeIndex] + 1;
                    int neighborCount = PlayerNode.GetNeighborCandidates<TTiming>(vState, CollisionMap, neighborCandidates,
                        disableCactus, ignoreFacing, Physics, grid: grid, onAppleBlock: onAppleBlock, suppressNudges: suppressNudges);
                    if (approach != null)
                        neighborCount = LaunchApproach.Filter(vState, neighborCandidates, neighborCount, CollisionMap);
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
