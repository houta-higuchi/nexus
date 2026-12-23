using Microsoft.Extensions.Options;

namespace Nexus.DataProtection.Configuration;

public sealed class NexusDataProtectionOptions
{
    private string? _keyDirectory;
    private string? _keyCertificate;
    private string? _keyCertificatePassword;

    public NexusDataProtectionOptions()
    {
    }

    public string? KeyDirectory
    {
        get { return _keyDirectory; }
        set { _keyDirectory = value; }
    }

    public string? KeyCertificate
    {
        get { return _keyCertificate; }
        set { _keyCertificate = value; }
    }

    public string? KeyCertificatePassword
    {
        get { return _keyCertificatePassword; }
        set { _keyCertificatePassword = value; }
    }

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(KeyDirectory)) throw Invalid("Missing KeyDirectory.");
        if (string.IsNullOrWhiteSpace(KeyCertificate)) throw Invalid("Missing KeyCertificate.");
        if (string.IsNullOrWhiteSpace(KeyCertificatePassword)) throw Invalid("Missing KeyCertificatePassword.");
    }

    internal static OptionsValidationException Invalid(string error) =>
        new OptionsValidationException(string.Empty, typeof(NexusDataProtectionOptions), [error]);
}
