using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;
using AuthHost = Nexus.AuthServer.AuthServer;
using GatewayHost = Nexus.WebGateway.WebGateway;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class DataProtectionTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    private readonly string _password = Guid.NewGuid().ToString("N");

    public DataProtectionTests()
    {
    }

    [Fact]
    public async Task Hosts_read_legacy_tickets_only_in_the_original_applicationAsync()
    {
        await using var environment = new TestEnvironment();
        var settings = environment.Settings;
        var file = Path.Combine(_root.FullName, "keys.pfx");
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var now = DateTimeOffset.UtcNow;
        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        await System.IO.File.WriteAllBytesAsync(file, certificate.Export(X509ContentType.Pfx, _password));
        var directory = _root.CreateSubdirectory("ring");
        settings["KeyDirectory"] = directory.FullName;
        foreach (var key in new[] { "KeyCertificate", "EncryptionCertificate", "SigningCertificate" })
        {
            settings[key] = file;
            settings[key + "Password"] = _password;
        }
        settings["Issuer"] = "https://auth.example.org/";
        settings["ConnectionStrings:Default"] = "Host=127.0.0.1;Port=1;Database=test";
        settings["ConnectionStrings:Redis"] = "127.0.0.1:1,connectRetry=0,connectTimeout=500";

        // Deliberately reuse the same key ring and purpose to test application isolation alone.
        var services = new ServiceCollection();
        services.AddDataProtection().SetApplicationName("Nexus.WebGateway.IAM")
            .PersistKeysToFileSystem(directory).ProtectKeysWithCertificate(certificate);
        byte[] previous;
        var identity = new ClaimsIdentity([new Claim("sid", Guid.NewGuid().ToString())], "session");
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), "session");
        using (var legacy = services.BuildServiceProvider())
            previous = BffProtector(legacy).Protect(TicketSerializer.Default.Serialize(ticket));

        var first = await StartGatewayAsync(environment, "IAM");
        var current = BffProtector(first.Services);
        Assert.Equal(identity.FindFirst("sid")!.Value,
            TicketSerializer.Default.Deserialize(current.Unprotect(previous))?.Principal.FindFirst("sid")?.Value);
        var renewed = current.Protect(TicketSerializer.Default.Serialize(ticket));
        var replica = await StartGatewayAsync(environment, "IAM");
        Assert.Equal(current.Unprotect(previous), BffProtector(replica.Services).Unprotect(renewed));

        var other = await StartGatewayAsync(environment, "File");
        Assert.Throws<CryptographicException>(() => BffProtector(other.Services).Unprotect(previous));
        var auth = await AuthHost.CreateAsync(["--environment=Production"], settings, web => web.UseTestServer());
        await environment.StartHostAsync(auth);
        Assert.Throws<CryptographicException>(() => BffProtector(auth.Services).Unprotect(previous));

        var login = new ServiceCollection();
        login.AddDataProtection().SetApplicationName("Nexus.AuthServer")
            .PersistKeysToFileSystem(directory).ProtectKeysWithCertificate(certificate);
        login.AddAuthentication().AddCookie("Nexus.Login");
        using var original = login.BuildServiceProvider();
        var cookie = LoginFormat(original).Protect(new AuthenticationTicket(ticket.Principal, "Nexus.Login"));
        Assert.Equal(identity.FindFirst("sid")!.Value,
            LoginFormat(auth.Services).Unprotect(cookie)?.Principal.FindFirst("sid")?.Value);
    }

    [Fact]
    public async Task Testing_hosts_can_share_memory_keys_without_touching_the_deployment_directoryAsync()
    {
        await using var environment = new TestEnvironment();
        var settings = environment.Settings;
        settings["KeyDirectory"] = Path.Combine(_root.FullName, "production");
        settings["Issuer"] = "https://auth.example.org/";
        settings["ConnectionStrings:Redis"] = "127.0.0.1:1,connectRetry=0,connectTimeout=500";
        var keys = new EphemeralDataProtectionProvider();
        var first = await StartGatewayAsync(environment, "IAM", keys);
        var replica = await StartGatewayAsync(environment, "IAM", keys);
        var other = await StartGatewayAsync(environment, "File", keys);
        var data = BffProtector(first.Services).Protect("ticket");
        Assert.Equal("ticket", BffProtector(replica.Services).Unprotect(data));
        Assert.Throws<CryptographicException>(() => BffProtector(other.Services).Unprotect(data));

        var auth = await AuthHost.CreateAsync(["--environment=Testing"], settings, web => web.UseTestServer());
        await environment.StartHostAsync(auth);
        Assert.Throws<CryptographicException>(() => BffProtector(auth.Services).Unprotect(data));
        Assert.Empty(_root.EnumerateFileSystemInfos());
    }

    private static async Task<WebApplication> StartGatewayAsync(TestEnvironment environment, string site,
        EphemeralDataProtectionProvider? keys = null)
    {
        var settings = new ConfigurationBuilder().AddConfiguration(environment.Settings)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Site"] = site,
                [site + ":Home"] = $"https://{site}.example.org/",
                [site + ":Secret"] = Guid.NewGuid().ToString("N")
            }).Build();
        var mode = keys == null ? "Production" : "Testing";
        var gateway = await GatewayHost.CreateAsync(["--environment=" + mode], settings, web =>
        {
            web.UseTestServer();
            if (keys != null) web.ConfigureServices(services => services.AddSingleton(keys));
        });
        await environment.StartHostAsync(gateway);
        return gateway;
    }

    private static IDataProtector BffProtector(IServiceProvider services) =>
        services.GetRequiredService<IDataProtectionProvider>().CreateProtector("Nexus.Bff.Ticket", "iam-web");

    private static ISecureDataFormat<AuthenticationTicket> LoginFormat(IServiceProvider services) =>
        services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get("Nexus.Login").TicketDataFormat;

    public void Dispose()
    {
        _root.Delete(true);
    }
}
