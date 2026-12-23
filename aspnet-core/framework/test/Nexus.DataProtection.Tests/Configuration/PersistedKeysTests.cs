using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.DataProtection.Configuration;
using Xunit;

namespace Nexus.DataProtection.Tests.Configuration;

public class PersistedKeysTests
{
    public PersistedKeysTests()
    {
    }

    [Fact]
    public async Task Configuration_and_code_overrides_reopen_the_protected_ring_without_logging_the_password()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(root.FullName, "private.pfx");
            var ring = Path.Combine(root.FullName, "ring");
            var password = Guid.NewGuid().ToString("N");
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var now = DateTimeOffset.UtcNow;
            using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
            await File.WriteAllBytesAsync(file, certificate.Export(X509ContentType.Pfx, password));
            var logs = new CaptureLogs();

            IHost Build(string supplied)
            {
                var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
                builder.Logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs);
                builder.Configuration["KeyDirectory"] = ring;
                builder.Configuration["KeyCertificate"] = "missing.pfx";
                builder.Configuration["Nexus:DataProtection:KeyCertificate"] = file;
                builder.Configuration["Nexus:DataProtection:KeyCertificatePassword"] = "overridden";
                builder.AddNexusDataProtection("test", options => options.KeyCertificatePassword = supplied);
                return builder.Build();
            }

            var error = Assert.Throws<OptionsValidationException>(() => Build(password + "-wrong"));
            Assert.DoesNotContain(password, error.ToString());
            Assert.DoesNotContain(file, error.ToString());

            string data;
            using (var first = Build(password))
                data = first.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("ticket");
            var key = Assert.Single(Directory.EnumerateFiles(ring, "key-*.xml"));
            Assert.Contains("encryptedSecret", await File.ReadAllTextAsync(key));
            using var second = Build(password);
            var protector = second.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test");
            Assert.Equal("ticket", protector.Unprotect(data));
            Assert.NotEmpty(logs.Messages);
            Assert.DoesNotContain(logs.Messages, line => line.Contains(password));
        }
        finally
        {
            root.Delete(true);
        }
    }

    private sealed class CaptureLogs : ILoggerProvider, ILogger
    {
        public readonly List<string> Messages = new List<string>();

        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception) + exception);

        public void Dispose()
        {
        }
    }
}
