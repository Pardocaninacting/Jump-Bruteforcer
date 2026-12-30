using System.Diagnostics;
using Jump_Bruteforcer.UI;

namespace Jump_Bruteforcer;

internal sealed record AutoPolicy(
    int First = 1_000_000, int Compact = 32_000_000, int Swap = 48_000_000,
    int Weighted = 4_000_000, int Fine = 12_000_000,
    bool FloatFallback = true, bool SetupNudge = true, bool FloatOnly = false, bool Refine = true, bool Shorten = true,
    bool Replan = false, int ReplanLimit = 600_000, bool ScreenTurns = true, bool Adaptive = true,
    RescueMode Rescue = RescueMode.Late, bool FloorLoops = true, Waypoint? Via = null, Guidance Guide = Guidance.Off)
{
    public int Total => checked(First + Compact + Swap + Weighted + Fine);
}

// Each route starts at the original input state. Never feed the rounded state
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
        Monitor?.Begin("Progress.Refine", visited);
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
        Monitor?.Begin("Progress.Shorten", visited);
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
        Monitor?.Begin("Progress.Adaptive", visited);
        var extra = RouteShortener.Repeat(lastInputs, root.State, otherRoot, CollisionMap, goal,
            Physics, LaunchFrames, priorVisits + visited, Monitor?.Cancellation ?? default);
        AdaptiveSteps = extra.Steps;
        AdaptivePasses = extra.Passes;
        if (extra.Changed && ReachesGoal(extra.Inputs)) SetSolution(root, extra.Inputs);
        if (allowLoops) TrimReturns(root, otherRoot, visited);
        AdaptiveElapsed = Stopwatch.GetElapsedTime(timer);
    }

    private void CheckLongDetours(PlayerNode root, State otherRoot, int visited)
    {
        var timer = Stopwatch.GetTimestamp();
        Monitor?.Begin("Progress.Detours", visited);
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

    private readonly record struct PassRecord(string Stage, int States, string Status);
    private IReadOnlyList<PassRecord> passes = [];

    internal static string StageName(TextCatalog text, string stage) => stage switch
    {
        "XA probe" => text["Suggest.Probe"],
        "XA try" => text["Suggest.Try"],
        "Via" => text["Via.Name"],
        "Standard" => text["Preset.Standard"],
        "Grid 3/4" => text["Pass.Grid34"],
        "Grid 4/3" => text["Pass.Grid43"],
        "Precision" => text["Preset.Precision"],
        "Weight 3" => text["Pass.Weight"],
        "Fine Float32" => text["Pass.FineFloat"],
        "Fine Double" => text["Auto.FineDouble"],
        "Standard+" => text["Pass.Restart"],
        "Sections" => text["Pass.Sections"],
        "Recovery" => text["Pass.Recovery"],
        "Adaptive grid" => text["Pass.NewGrid"],
        "Landings" => text["Pass.Landings"],
        "Local retry" => text["Pass.Local"],
        "Setup retry" => text["Pass.Setup"],
        _ => stage
    };

    private string FormatPasses(TextCatalog text) => string.Join("\n", passes.Select(p =>
        $"{StageName(text, p.Stage),-12} {p.States,10:N0}  {text[p.Status]}"));

    // Diagnostics and benchmarks keep their stable English trace.
    // The view formats the same pass records without rerunning anything.
    internal string FormatAutoResult(TextCatalog text, string strategy)
    {
        if (Candidates.Count == 0)
        {
            if(ViaMark!=null)return ViaFailure(text)+"\n\n"+FormatPasses(text);
            string reason = AutoVisited == 0 ? "Report.Blocked" :
                AutoIncomplete ? "Report.Incomplete" : "Report.NotFound";
            return text[reason] + (Advice is { Pick:null, Reason:"mixed" or "no-floor" or "cap" } ? text["Suggest.None"]:"") + "\n\n" + FormatPasses(text);
        }
        string details = "";
        string summary = text.Format("Report.Mode", StageName(text, AutoStage), Physics) +
            (AlsoReplays ? text["Report.Verified"] : text.Format("Report.Only", Physics));
        if(CheckedExisting)summary+=text["Via.Prior"];
        if(ViaMark!=null)summary+=text.Format("Via.Found",ViaFrame,ViaState.X,ViaState.Y.ToString("R"),ViaState.X%3);
        if (LandingWaits>0) summary+=text.Format("Report.Waits",LandingWaits);
        if (AutoStage == "Setup retry") summary += text["Report.SetupTap"];
        if (refineAuto)
        {
            var route = Candidates[0];
            summary += text.Format("Report.Actions", OriginalActions, route.Effort.Actions);
            if (shortenAuto)
            {
                int saved = OriginalFrames - route.Frames;
                if (saved>=0) summary += text.Format(saved == 1 ? "Report.SavedOne" : "Report.Saved", saved);
            }
            details += text.Format("Report.Refine", RefineElapsed.TotalMilliseconds);
            if (shortenAuto)
                details += text.Format("Report.Shorten", ShortenElapsed.TotalMilliseconds);
            if (AdaptivePasses > 0)
            {
                int fewer = BeforeAdaptiveActions - route.Effort.Actions;
                int faster = BeforeAdaptiveFrames - route.Frames;
                var gains = new List<string>(2);
                if (fewer > 0) gains.Add(text.Format(fewer == 1 ? "Report.LessOne" : "Report.Less", fewer));
                if (faster > 0) gains.Add(text.Format("Report.Faster", faster));
                details += text.Format("Report.Adaptive", AdaptiveElapsed.TotalMilliseconds) +
                    (gains.Count == 0 ? text["Report.Unchanged"] : string.Join(" · ", gains));
            }
            if (replanLimit > 0)
            {
                int saved = BeforeReplanFrames - BeforeAdaptiveFrames;
                details += text.Format("Report.Replan", ReplanStates, ReplanElapsed.TotalMilliseconds);
                details += saved > 0
                    ? text.Format("Report.Detour", BeforeReplanFrames, BeforeAdaptiveFrames) +
                      text.Format("Report.From", ReplanStart)
                    : FoldsTried == 0 && SkippedTurns == 0 ? text["Report.NoDetour"] : text["Report.NoShorter"];
                if (SkippedTurns > 0)
                {
                    var reasons = new List<string>();
                    if (SkippedForTime > 0) reasons.Add(text.Format("Report.Timing", SkippedForTime));
                    if (SkippedForTurn > 0) reasons.Add(text.Format("Report.Platform", SkippedForTurn));
                    if (SkippedForPhase > 0) reasons.Add(text.Format("Report.XA", SkippedForPhase));
                    if (SkippedForFlight > 0) reasons.Add(text.Format("Report.Flight", SkippedForFlight));
                    if (SkippedForLanding > 0) reasons.Add(text.Format("Report.Landing", SkippedForLanding));
                    if (SkippedForDescent > 0) reasons.Add(text.Format("Report.Descent", SkippedForDescent));
                    if (SkippedForAscent > 0) reasons.Add(text.Format("Report.Ascent", SkippedForAscent));
                    details += text["Report.Skipped"] + string.Join(" · ", reasons);
                }
            }
        }
        return strategy.Insert(strategy.IndexOf('\n') + 1, summary + "\n")
            + text["Report.Log"] + FormatPasses(text)
            + (details.Length > 0 ? text["Report.Edits"] + details : "");
    }

    internal static Search RunAuto((int X, double Y) start, (int X, int Y) goal,
        CollisionMap map, double speed, int tick, AutoPolicy policy, SearchMonitor monitor)
    {
        if(policy.Via is {} mark)return RunGuided(start,goal,map,speed,tick,policy,mark,monitor);
        var watch = Stopwatch.StartNew();
        List<PassRecord> log = new();
        int used = 0;
        bool previousNudge = Player.AllowNudge, incomplete = false;
        var token = monitor.Cancellation;
        Search run = null!;
        string stage = "";
        Advice? advice=null;
        Search CreateRun() => new Search(start, goal, map)
            {
                StartingVSpeed = speed, AppleStart = tick, Monitor = monitor, refineAuto = policy.Refine,
                shortenAuto = policy.Refine && policy.Shorten,
                adaptiveAuto = policy.Adaptive, allowLoops = policy.FloorLoops, priorVisits = used,
                screenTurns = policy.ScreenTurns,
                replanLimit = policy.Replan && policy.Refine && policy.Shorten ? policy.ReplanLimit : 0
            };

        int AddedSteps()=> (advice?.States>0?1:0)+(advice?.Attempted==true?1:0);
        bool Try(int step, string name, int limit, StateGrid grid, int weight, bool precision = false)
        {
            token.ThrowIfCancellationRequested();
            stage = name;
            monitor.SetStage(step+AddedSteps(), name, used);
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
            string status = result.Success ? "Pass.Solved" : run.BudgetReached ? "Pass.Limit" : result.Visited == 0 ? "Pass.Unreachable" : "Pass.Exhausted";
            log.Add(new(stage, result.Visited, status));
            return result.Success;
        }

        Search Finish()
        {
            run.AutoStage = stage;
            run.AutoPassCount = log.Count;
            run.AutoVisited = used;
            run.AutoIncomplete = incomplete && run.Candidates.Count == 0;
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
            }
            run.passes = log;
            run.Attach(advice);
            run.AutoLog = run.FormatPasses(TextCatalog.English);
            run.Strat = run.FormatAutoResult(TextCatalog.English, run.Strat);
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
                if(policy.Guide!=Guidance.Off && Recommend(run,start,goal,map,speed,tick,policy,monitor,ref used,log,out advice) is {} guided)
                {
                    guided.SearchElapsed=watch.Elapsed;
                    guided.TimeTaken=watch.Elapsed.ToString(@"dd\:hh\:mm\:ss\.ff");
                    return guided;
                }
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
                    monitor.SetStage(7+AddedSteps(), stage, used);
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
                    log.Add(new(stage, n, solved ? "Pass.Solved" : "Pass.Incomplete"));
                }
            }
            if (run.Candidates.Count==0 && policy.Rescue!=RescueMode.Off && used<policy.Total &&
                speed==0 && !map.HasApples && !map.HasVines && !map.JtoolPhysics && map.Platforms.Count==0)
            {
                var normal=log.Last(v=>v.Stage is "Standard" or "Standard+");
                bool capped=log.Any(v=>v.Stage.StartsWith("Fine ",StringComparison.Ordinal) && v.Status=="Pass.Limit");
                bool taps=policy.SetupNudge && policy.FloatFallback && (policy.Rescue is RescueMode.Full or RescueMode.Late);
                monitor.SetStage(8+AddedSteps(),"Recovery",used);
                var recovery=new Rescue(map,goal,run.GoalDistance,monitor,policy.Total-used);
                PhysicsMode mode=policy.FloatOnly ? PhysicsMode.Float32 : PhysicsMode.Double;
                var origin=new PlayerNode(start.X,start.Y,speed,physics:mode).State;
                Player.AllowNudge=taps;
                var answer=recovery.Solve(origin,mode,normal.States,capped,policy.Rescue,taps);
                token.ThrowIfCancellationRequested();
                int n=recovery.Used;
                if(n>0)
                {
                    stage=answer?.Method ?? "Recovery";
                    run=CreateRun();
                    SearchSetup.Apply(run,SearchPreset.Standard);
                    run.UseFloat32=answer?.Mode==PhysicsMode.Float32 || policy.FloatOnly;
                    if(answer is {Protected:>0})
                    {
                        run.AlignLaunch=true;
                        run.SetupOnly=true;
                        run.AllowNudge=true;
                        run.LaunchFrames=answer.Protected;
                    }
                    run.FloodFill();
                    if(recovery.Visits is { } heat)
                    {
                        for(int i=0;i<heat.Length;i++) run.pixelInfo[i]|=heat[i]*CounterStep;
                        VisualizeSearch.CountStates(new BucketQueue(),run.ExtractCounts());
                    }
                    VisualizeSearch.HeuristicMap(run.GoalDistance);
                    bool solved=false;
                    if(answer!=null && run.ReachesGoal(answer.Keys))
                    {
                        var root=run.Root();
                        run.SetSolution(root,run.SimplifyInputs(answer.Keys,run.LaunchFrames));
                        if(run.refineAuto) run.RefineAutoInputs(n);
                        if(!run.ReachesGoal(run.lastInputs) ||
                            !run.lastInputs.Take(answer.Protected).SequenceEqual(answer.Keys.Take(answer.Protected)) ||
                            run.lastInputs.Skip(answer.Protected).Any(k=>(k&(Input.NudgeLeft|Input.NudgeRight))!=0))
                        {
                            run.SetSolution(root,answer.Keys);
                            run.refineAuto=false;
                        }
                        if (answer.Method=="Landings") run.ResolveTouchdowns(root);
                        run.CollectCandidates(new SearchResult(run.Strat,run.Macro,true,n));
                        solved=run.Candidates.Count==1;
                        if(solved) SearchOutput.WriteStates(root,run.Candidates[0].Inputs,map);
                    }
                    used+=n;
                    incomplete|=!solved;
                    log.Add(new(stage,n,solved ? "Pass.Solved" : "Pass.Incomplete"));
                }
                else Player.AllowNudge=false;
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
