namespace Nexus.AspNetCore.Options;

internal sealed class TrustedClientOptions
{
    internal const string Key = "Nexus:Web:TrustedClientCertificateSha256";
    internal const string TraceKey = "Nexus:Web:TrustedTraceClientCertificates";
    private string? fingerprint;
    private string[] tracePeers = Array.Empty<string>();

    public string[] TracePeers
    {
        get { return tracePeers; }
        set { tracePeers = value; }
    }

    public TrustedClientOptions()
    {
    }

    public string? Fingerprint
    {
        get { return fingerprint; }
        set { fingerprint = value; }
    }
}
