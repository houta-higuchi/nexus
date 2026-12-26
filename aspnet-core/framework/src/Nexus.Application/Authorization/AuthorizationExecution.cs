namespace Nexus.Application.Authorization;

public sealed class AuthorizationExecution<TSnapshot> where TSnapshot : class
{
    private readonly AsyncLocal<Frame?> current = new AsyncLocal<Frame?>();

    public AuthorizationExecution()
    {
    }

    public TSnapshot? Current
    {
        get { return current.Value?.Snapshot; }
    }

    public async Task<TResult> RunAsync<TResult>(TSnapshot snapshot, Func<Task<TResult>> action)
    {
        var previous = current.Value;
        var frame = new Frame(snapshot);
        current.Value = frame;
        try
        {
            return await action();
        }
        finally
        {
            // A child ExecutionContext may still point to this frame after the request exits.
            frame.Snapshot = null;
            current.Value = previous;
        }
    }

    private sealed class Frame
    {
        public volatile TSnapshot? Snapshot;

        public Frame(TSnapshot snapshot)
        {
            Snapshot = snapshot;
        }
    }
}
