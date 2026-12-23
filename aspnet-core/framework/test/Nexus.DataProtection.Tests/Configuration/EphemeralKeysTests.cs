using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nexus.DataProtection.Configuration;
using Xunit;

namespace Nexus.DataProtection.Tests.Configuration;

public class EphemeralKeysTests
{
    public EphemeralKeysTests()
    {
    }

    [Fact]
    public void Testing_replicas_only_share_keys_within_an_application_and_leave_no_files()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var shared = new EphemeralDataProtectionProvider();
            using var first = Build("site-a", root, shared);
            using var replica = Build("site-a", root, shared);
            using var other = Build("site-b", root, shared);
            using var independent = Build("site-a", root);
            var data = Protector(first).Protect("ticket");
            Assert.Equal("ticket", Protector(replica).Unprotect(data));
            Assert.Throws<CryptographicException>(() => Protector(other).Unprotect(data));
            Assert.Throws<CryptographicException>(() => Protector(independent).Unprotect(data));
            Assert.Empty(root.EnumerateFileSystemInfos());
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static IHost Build(string application, DirectoryInfo root, EphemeralDataProtectionProvider? keys = null)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.Configuration["KeyDirectory"] = Path.Combine(root.FullName, "production");
        if (keys != null) builder.Services.AddSingleton(keys);
        builder.AddNexusDataProtection(application);
        return builder.Build();
    }

    private static IDataProtector Protector(IHost host) =>
        host.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("ticket");
}
