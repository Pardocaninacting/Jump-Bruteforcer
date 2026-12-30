using System.Diagnostics;
using Jump_Bruteforcer.UI;

namespace Jump_Bruteforcer;

internal sealed record AutoPolicy(
    int First = 1_000_000, int Compact = 32_000_000, int Swap = 48_000_000,
    int Weighted = 4_000_000, int Fine = 12_000_000,
    bool FloatFallback = true, bool SetupNudge = true, bool FloatOnly = false, bool Refine = true, bool Shorten = true,
    bool Replan = false, int ReplanLimit = 600_000, bool ScreenTurns = true, bool Adaptive = true)
{
    public int Total => checked(First + Compact + Swap + Weighted + Fine);
}

// Each attempt starts at the same input state. Never feed the rounded state
// of one pass into a different precision, or copy an unverified partial path.
public partial class Search
{
    internal string AutoStage { get; private set; } = "";
    internal bool AlsoReplays { get; private set; }
    internal string AutoLog { get; private set; } = "";
    internal int AutoPassCount { get; private set; }
    internal int AutoVisited { get; private set; }
    internal bool AutoIncomplete { get; private set; }

    private bool refineAuto, shortenAuto, adaptiveAuto;
    private int priorVisits;
    internal int BeforeAdaptiveFrames { get; private set; }
    internal int BeforeAdaptiveActions { get; private set; }
    internal int AdaptiveSteps { get; private set; }
    internal int AdaptivePasses { get; private set; }
    internal TimeSpan AdaptiveElapsed { get; private set; }
    private int replanLimit;
    private bool screenTurns;
    internal int SkippedForTime { get; private set; }
    internal int SkippedForTurn { get; private set; }
    internal int SkippedForPhase { get; private set; }
    internal int SkippedForFlight { get; private set; }
    internal int SkippedForLanding { get; private set; }
    internal int SkippedForAscent { get; private set; }
    internal int SkippedForDescent { get; private set; }
    internal int SkippedTurns => SkippedForTime + SkippedForTurn + SkippedForPhase + SkippedForFlight + SkippedForLanding + SkippedForAscent + SkippedForDescent;
    internal int FoldsFound { get; private set; }
    internal int FoldsTried { get; private set; }
    internal int ReplanStates { get; private set; }
    internal int ReplanStart { get; private set; }
    internal int ReplanReturn { get; private set; }
    internal int ReplanArrival { get; private set; }
    internal bool RebuiltEnding { get; private set; }
    internal int BeforeReplanFrames { get; private set; }
    internal int BeforeReplanActions { get; private set; }
    internal TimeSpan ReplanElapsed { get; private set; }
    internal int OriginalFrames { get; private set; }
    internal int FixedActions { get; private set; }
    internal int ShortenSteps { get; private set; }
    internal int Shortcuts { get; private set; }
    internal TimeSpan ShortenElapsed { get; private set; }
    internal int OriginalActions { get; private set; }
    internal int RefineSteps { get; private set; }
    internal TimeSpan RefineElapsed { get; private set; }

    private void RefineAutoInputs(int visited)
    {
        // Consume the already simplified candidate before recording its macro,
        // points, apple timings and trace, so all outputs have a single source.
        var timer = Stopwatch.GetTimestamp();
        Monitor?.Begin("Refining inputs", visited);
        OriginalActions = InputSimplifier.Measure(lastInputs).Actions;
        var root = Root();
        var other = UseFloat32 ? PhysicsMode.Double : PhysicsMode.Float32;
        var otherRoot = root.State with { Y = other.Store(StartY), VSpeed = other.Store(StartingVSpeed) };
        if (lastInputs.Count > LaunchFrames && OriginalActions >= 3)
        {
            var editor = new RouteRefiner(lastInputs, root.State, otherRoot, CollisionMap, goal,
                Physics, LaunchFrames, Monitor?.Cancellation ?? default);
            var result = editor.Run();
            RefineSteps = editor.Steps;
            if (!result.SequenceEqual(lastInputs) && result.Count == lastInputs.Count &&
                InputSimplifier.Measure(result).Actions <= OriginalActions && ReachesGoal(result))
                SetSolution(root, result);
        }
        RefineElapsed = Stopwatch.GetElapsedTime(timer);
        OriginalFrames = lastInputs.Count;
        FixedActions = InputSimplifier.Measure(lastInputs).Actions;
        if (!shortenAuto || OriginalFrames <= LaunchFrames + 1) return;

        timer = Stopwatch.GetTimestamp();
        Monitor?.Begin("Shortening route", visited);
        var shortener = new RouteShortener(lastInputs, root.State, otherRoot, CollisionMap, goal,
            Physics, LaunchFrames, Monitor?.Cancellation ?? default);
        var shorter = shortener.Run();
        ShortenSteps = shortener.Steps;
        if (shorter.Count < OriginalFrames && InputSimplifier.Measure(shorter).Actions <= FixedActions &&
            ReachesGoal(shorter))
        {
            SetSolution(root, shorter);
            Shortcuts = shortener.Cuts;
        }
        ShortenElapsed = Stopwatch.GetElapsedTime(timer);
        if (replanLimit > 0) CheckLongDetours(root, otherRoot, visited);

        BeforeAdaptiveFrames = lastInputs.Count;
        BeforeAdaptiveActions = InputSimplifier.Measure(lastInputs).Actions;
        if (!adaptiveAuto || BeforeAdaptiveFrames <= LaunchFrames + 1) return;

        timer = Stopwatch.GetTimestamp();
        Monitor?.Begin("Optimizing local inputs", visited);
        var extra = RouteShortener.Repeat(lastInputs, root.State, otherRoot, CollisionMap, goal,
            Physics, LaunchFrames, priorVisits + visited, Monitor?.Cancellation ?? default);
        AdaptiveSteps = extra.Steps;
        AdaptivePasses = extra.Passes;
        if (extra.Changed && ReachesGoal(extra.Inputs)) SetSolution(root, extra.Inputs);
        AdaptiveElapsed = Stopwatch.GetElapsedTime(timer);
    }

    private void CheckLongDetours(PlayerNode root, State otherRoot, int visited)
    {
        var timer = Stopwatch.GetTimestamp();
        Monitor?.Begin("Checking long detours", visited);
        BeforeReplanFrames = lastInputs.Count;
        BeforeReplanActions = InputSimplifier.Measure(lastInputs).Actions;
        if (lastInputs.Count > 80)
        {
            var planner = new RouteShortener(lastInputs, root.State, otherRoot, CollisionMap, goal,
                Physics, LaunchFrames, Monitor?.Cancellation ?? default);
            var replacement = planner.Replan(replanLimit, screenTurns);
            SkippedForTime = planner.SkippedForTime;
            SkippedForTurn = planner.SkippedForTurn;
            SkippedForPhase = planner.SkippedForPhase;
            SkippedForFlight = planner.SkippedForFlight;
            SkippedForLanding = planner.SkippedForLanding;
            SkippedForAscent = planner.SkippedForAscent;
            SkippedForDescent = planner.SkippedForDescent;
            FoldsFound = planner.DetourCandidates;
            FoldsTried = planner.DetourAttempts;
            ReplanStates = planner.DetourStates;
            if (replacement.Count < BeforeReplanFrames &&
                InputSimplifier.Measure(replacement).Actions <= BeforeReplanActions && ReachesGoal(replacement))
            {
                SetSolution(root, replacement);
                ReplanStart = planner.DetourStart;
                ReplanReturn = planner.DetourReturn;
                ReplanArrival = planner.DetourArrival;
                RebuiltEnding = planner.TailRebuilt;
            }
        }
        ReplanElapsed = Stopwatch.GetElapsedTime(timer);
    }

    internal static Search RunAuto((int X, double Y) start, (int X, int Y) goal,
        CollisionMap map, double speed, int tick, AutoPolicy policy, SearchMonitor monitor)
    {
        var watch = Stopwatch.StartNew();
        List<string> log = new();
        int used = 0;
        bool previousNudge = Player.AllowNudge, incomplete = false;
        var token = monitor.Cancellation;
        Search run = null!;
        string stage = "";
        Search CreateRun() => new Search(start, goal, map)
            {
                StartingVSpeed = speed, AppleStart = tick, Monitor = monitor, refineAuto = policy.Refine,
                shortenAuto = policy.Refine && policy.Shorten,
                adaptiveAuto = policy.Adaptive, priorVisits = used,
                screenTurns = policy.ScreenTurns,
                replanLimit = policy.Replan && policy.Refine && policy.Shorten ? policy.ReplanLimit : 0
            };

        bool Try(int step, string name, int limit, StateGrid grid, int weight, bool precision = false)
        {
            token.ThrowIfCancellationRequested();
            stage = name;
            monitor.SetStage($"{step:00} · {name}", used);
            run = CreateRun();
            SearchSetup.Apply(run, precision ? SearchPreset.Precision : SearchPreset.Standard);
            if (policy.FloatOnly) run.UseFloat32 = true;
            if (precision)
            {
                run.PrecisionBudget = limit;
                run.AllowNudge = run.SetupOnly && policy.SetupNudge;
            }
            else run.Tuning = run.Tuning with { Primary = grid, SingleLimit = limit, Weight = weight };

            var result = run.RunAStar(0);
            token.ThrowIfCancellationRequested();
            used += result.Visited;
            incomplete |= run.BudgetReached;
            string status = result.Success ? "solved" : run.BudgetReached ? "limit" : result.Visited == 0 ? "unreachable" : "exhausted";
            log.Add($"{stage,-12} {result.Visited,10:N0}  {status}");
            return result.Success;
        }

        Search Finish()
        {
            run.AutoStage = stage;
            run.AutoPassCount = log.Count;
            run.AutoVisited = used;
            run.AutoIncomplete = incomplete && run.Candidates.Count == 0;
            run.AutoLog = string.Join("\n", log);
            run.NodesVisited = used.ToString();
            run.SearchElapsed = watch.Elapsed;
            run.TimeTaken = watch.Elapsed.ToString(@"dd\:hh\:mm\:ss\.ff");
            if (run.Candidates.Count > 0)
            {
                var other = new Search(start, goal, run.CollisionMap)
                {
                    StartingVSpeed = speed, AppleStart = tick, Monitor = monitor, UseFloat32 = !run.UseFloat32
                };
                run.AlsoReplays = other.ReachesGoal(run.Candidates[0].Inputs);
                string details = "";
                string summary = $"Auto · {stage} · {run.Physics}\n" +
                    (run.AlsoReplays ? "Verified in Double and Float32" : $"Verified in {run.Physics} only");
                if (run.refineAuto)
                {
                    var route = run.Candidates[0];
                    summary += $"\nActions {run.OriginalActions} → {route.Effort.Actions}";
                    if (run.shortenAuto)
                    {
                        int saved = run.OriginalFrames - route.Frames;
                        summary += $"\nSaved {saved} {(saved == 1 ? "frame" : "frames")}";
                    }
                    details += $"\nRefine {run.RefineElapsed.TotalMilliseconds:0.0} ms";
                    if (run.shortenAuto)
                        details += $"  ·  Shorten {run.ShortenElapsed.TotalMilliseconds:0.0} ms";
                    if (run.AdaptivePasses > 0)
                    {
                        int fewer = run.BeforeAdaptiveActions - route.Effort.Actions;
                        int faster = run.BeforeAdaptiveFrames - route.Frames;
                        var gains = new List<string>(2);
                        if (fewer > 0) gains.Add($"{fewer} fewer " + (fewer == 1 ? "action" : "actions"));
                        if (faster > 0) gains.Add($"{faster}f saved");
                        details += $"\nAdaptive · {run.AdaptiveElapsed.TotalMilliseconds:0.0} ms  ·  " +
                            (gains.Count == 0 ? "No change" : string.Join(" · ", gains));
                    }
                    if (run.replanLimit > 0)
                    {
                        int saved = run.BeforeReplanFrames - run.BeforeAdaptiveFrames;
                        details += $"\nReplan {run.ReplanStates:N0} states  ·  {run.ReplanElapsed.TotalMilliseconds:0.0} ms";
                        details += saved > 0
                            ? $"\nDetour {run.BeforeReplanFrames} → {run.BeforeAdaptiveFrames} frames" +
                              $"  ·  from F{run.ReplanStart:D3}"
                            : run.FoldsTried == 0 && run.SkippedTurns == 0 ? "\nNo long detour selected" : "\nNo shorter detour found";
                        if (run.SkippedTurns > 0)
                        {
                            var reasons = new List<string>();
                            if (run.SkippedForTime > 0) reasons.Add($"timing {run.SkippedForTime}");
                            if (run.SkippedForTurn > 0) reasons.Add($"platforms {run.SkippedForTurn}");
                            if (run.SkippedForPhase > 0) reasons.Add($"XA {run.SkippedForPhase}");
                            if (run.SkippedForFlight > 0) reasons.Add($"flight {run.SkippedForFlight}");
                            if (run.SkippedForLanding > 0) reasons.Add($"landing {run.SkippedForLanding}");
                            if (run.SkippedForDescent > 0) reasons.Add($"descent {run.SkippedForDescent}");
                            if (run.SkippedForAscent > 0) reasons.Add($"ascent {run.SkippedForAscent}");
                            details += "\nSkipped · " + string.Join(" · ", reasons);
                        }
                    }
                }
                run.Strat = run.Strat.Insert(run.Strat.IndexOf('\n') + 1, summary + "\n")
                    + "\n\nAuto search · states\n" + run.AutoLog
                    + (details.Length > 0 ? "\n\nRoute refinement" + details : "");
            }
            else
            {
                string reason = used == 0 ? "No path in the distance map. Check the endpoints and physics."
                    : incomplete ? "Search incomplete · see pass log" : "No route found in the tested grids.";
                run.Strat = reason + "\n\n" + run.AutoLog;
            }
            return run;
        }

        try
        {
            if (Try(1, "Standard", policy.First, StateGrid.Normal, 1) || used == 0) return Finish();
            // Only try coarser keys when the ordinary queue still had work.
            bool firstLimited = run.BudgetReached;
            if (firstLimited)
            {
                if (Try(2, "Grid 3/4", policy.Compact, new(3, 4), 2)) return Finish();
                if (Try(3, "Grid 4/3", policy.Swap, new(4, 3), 2)) return Finish();
            }
            if (policy.FloatFallback || policy.FloatOnly)
            {
                if (Try(4, "Precision", policy.Weighted, StateGrid.Normal, 3, true)) return Finish();
            }
            else if (Try(4, "Weight 3", policy.Weighted, StateGrid.Normal, 3)) return Finish();
            if (Try(5, policy.FloatOnly ? "Fine Float32" : "Fine Double", policy.Fine, StateGrid.Fine, 3)) return Finish();
            // Reuse the unused state allowance if the first queue was cut short.
            // A restart with an equal or smaller cap would only repeat the same work.
            int rest = policy.Total - used;
            if (firstLimited && rest > policy.First)
                Try(6, "Standard+", rest, StateGrid.Normal, 1);
            // Spend only the unused allowance. Ordinary successes never pay for layout analysis.
            if (run.Candidates.Count == 0 && !policy.FloatOnly && used < policy.Total && speed == 0)
            {
                var planner = new PrecisionCourse(map, goal, monitor, policy.Total - used);
                var initial = new PlayerNode(start.X, start.Y, speed).State;
                if (planner.Prepare(initial))
                {
                    stage = "Sections";
                    monitor.SetStage($"07 · {stage}", used);
                    Player.AllowNudge = false;
                    var inputs = planner.Solve(initial);
                    int n = planner.Visited;
                    bool solved = inputs != null && planner.Verified(initial, inputs);
                    if (solved)
                    {
                        run = CreateRun();
                        SearchSetup.Apply(run, SearchPreset.Standard);
                        run.FloodFill();
                        if (planner.Visits is { } counts)
                        {
                            for (int i = 0; i < counts.Length; i++)
                                run.pixelInfo[i] |= counts[i] * CounterStep;
                        }
                        var rootNode = run.Root();
                        var simple = run.SimplifyInputs(inputs!, 1, exactEnd: true);
                        if (!planner.Verified(initial, simple)) simple = inputs!;
                        run.SetSolution(rootNode, simple);
                        if (run.refineAuto) run.RefineAutoInputs(n);
                        // Postprocessing may have removed the initial wait. Keep only a dual replay.
                        if (!planner.Verified(initial, run.lastInputs))
                        {
                            run.SetSolution(rootNode, simple);
                            run.refineAuto = false;
                        }
                        run.CollectCandidates(new SearchResult(run.Strat, run.Macro, true, n));
                        SearchOutput.WriteStates(rootNode, run.Candidates[0].Inputs, map);
                    }
                    used += n;
                    incomplete |= !solved;
                    log.Add($"{stage,-12} {n,10:N0}  {(solved ? "solved" : "incomplete")}");
                }
            }
            return Finish();
        }
        catch
        {
            Player.AllowNudge = previousNudge;
            throw;
        }
    }
}
