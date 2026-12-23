namespace Nexus.HttpClients.Configuration;

public sealed class NexusHttpClientOptions
{
    private TimeSpan timeout;
    private Uri? trustedOrigin;
    private Func<string?>? currentId;

    public NexusHttpClientOptions()
    {
    }

    public TimeSpan Timeout
    {
        get { return timeout; }
        set { timeout = value; }
    }

    public void TrustOrigin(Uri? origin, Func<string?> getCorrelationId)
    {
        trustedOrigin = origin;
        currentId = getCorrelationId;
    }

    internal Uri? TrustedOrigin
    {
        get { return trustedOrigin; }
    }

    internal string? GetCorrelationId() => currentId?.Invoke();
}
