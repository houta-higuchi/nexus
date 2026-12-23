namespace Nexus.HttpClients.Correlation;

public static class TrustedCorrelation
{
    public const string Header = "X-Correlation-Id";

    public static bool IsValid(string? value) =>
        value is { Length: 32 } && Guid.TryParseExact(value, "N", out var id) && id != Guid.Empty;

    public static bool Write(HttpRequestMessage request, Uri? trustedOrigin, string? correlationId)
    {
        request.Headers.Remove(Header);
        request.Content?.Headers.Remove(Header);
        if (!MatchesOrigin(request, trustedOrigin) || !IsValid(correlationId))
            return false;

        request.Headers.Add(Header, correlationId);
        return true;
    }

    internal static bool MatchesOrigin(HttpRequestMessage request, Uri? origin) =>
        origin is { IsAbsoluteUri: true, Scheme: "https", UserInfo: "" } &&
        request.RequestUri is { IsAbsoluteUri: true, Scheme: "https", UserInfo: "" } target &&
        target.Port == origin.Port &&
        string.Equals(target.IdnHost, origin.IdnHost, StringComparison.OrdinalIgnoreCase) &&
        (!request.Headers.Contains("Host") ||
            string.Equals(request.Headers.Host, target.Authority, StringComparison.OrdinalIgnoreCase));
}
