using Jump_Bruteforcer.UI;

namespace Jump_Bruteforcer;

// Capture the phase once. The UI chooses a language when it samples the worker.
internal sealed record SearchPhase(string Key, int Step = 0, string Stage = "", params object?[] Arguments)
{
    public string Label(TextCatalog text)
    {
        string name = Arguments.Length == 0 ? text[Key] : text.Format(Key, Arguments);
        return Step == 0 ? name : $"{Step:00} · {Search.StageName(text, Stage)} / {name}";
    }
}

// The worker updates a snapshot. The UI samples it on its own clock, even on large searches.
internal sealed class SearchMonitor(CancellationToken cancellation)
{
    internal volatile PhaseTrail? WallPrefix;
    internal volatile Advice? Suggestion;
    private volatile SearchPhase phase = new("Progress.Prepare");
    private volatile int visited;
    private int offset;
    private int step;
    private string stage = "";
    public void SetStage(int number, string name, int used)
    {
        offset = used;
        step = number;
        stage = name;
        Begin("Progress.Prepare");
    }
    public SearchPhase Phase => phase;
    public int Visited => visited;
    public CancellationToken Cancellation => cancellation;

    public void Begin(string key, int initial = 0, params object?[] arguments)
    {
        Check(initial);
        phase = new(key, step, stage, arguments);
    }

    public void Check(int count)
    {
        cancellation.ThrowIfCancellationRequested();
        visited = offset + count;
    }
}
