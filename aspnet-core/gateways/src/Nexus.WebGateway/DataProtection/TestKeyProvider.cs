using Microsoft.AspNetCore.DataProtection;

namespace Nexus.WebGateway.DataProtection;

// A test can supply a shared provider for replicas of the same gateway.
internal sealed class TestKeyProvider : IDataProtectionProvider
{
    public TestKeyProvider(EphemeralDataProtectionProvider? shared = null)
    {
        provider = shared ?? new EphemeralDataProtectionProvider();
    }

    private readonly IDataProtectionProvider provider;

    public IDataProtector CreateProtector(string purpose) => provider.CreateProtector(purpose);
}
