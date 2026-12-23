namespace Nexus.HttpClients.Requests;

public static class DependencyFailure
{
    public static bool IsUnavailable(Exception error, CancellationToken requestAborted) =>
        !requestAborted.IsCancellationRequested &&
        error is HttpRequestException or TimeoutException or TaskCanceledException { InnerException: TimeoutException };
}
