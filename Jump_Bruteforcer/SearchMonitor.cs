namespace Jump_Bruteforcer;

// The worker updates a snapshot. The UI samples it on its own clock, even on large searches.
internal sealed class SearchMonitor(CancellationToken cancellation)
{
    private volatile string phase = "Preparing map";
    private volatile int visited;
    public string Phase => phase;
    public int Visited => visited;
    public CancellationToken Cancellation => cancellation;

    public void Begin(string name, int initial = 0)
    {
        Check(initial);
        phase = name;
    }

    public void Check(int count)
    {
        cancellation.ThrowIfCancellationRequested();
        visited = count;
    }
}
