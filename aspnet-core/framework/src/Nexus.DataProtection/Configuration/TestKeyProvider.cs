using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace Nexus.DataProtection.Configuration;

internal sealed class TestKeyProvider : IDataProtectionProvider
{
    private readonly IDataProtector _application;

    public TestKeyProvider(IOptions<DataProtectionOptions> options, EphemeralDataProtectionProvider? shared = null)
    {
        var keys = shared ?? new EphemeralDataProtectionProvider();
        _application = keys.CreateProtector(options.Value.ApplicationDiscriminator!);
    }

    public IDataProtector CreateProtector(string purpose) => _application.CreateProtector(purpose);
}
