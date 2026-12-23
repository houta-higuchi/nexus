namespace Nexus.AspNetCore.Options;

internal sealed class TrustedClientOptions
{
    internal const string Key = "Nexus:Web:TrustedClientCertificateSha256";
    private string? fingerprint;

    public TrustedClientOptions()
    {
    }

    public string? Fingerprint
    {
        get { return fingerprint; }
        set { fingerprint = value; }
    }
}
