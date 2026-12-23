using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Nexus.DataProtection.Configuration;

public static class DataProtectionExtensions
{
    public static void AddNexusDataProtection(this IHostApplicationBuilder builder, string applicationName,
        Action<NexusDataProtectionOptions>? configure = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationName);
        var protection = builder.Services.AddDataProtection().SetApplicationName(applicationName);
        if (builder.Environment.IsEnvironment("Testing"))
        {
            builder.Services.AddSingleton<IDataProtectionProvider, TestKeyProvider>();
            return;
        }

        var options = new NexusDataProtectionOptions
        {
            KeyDirectory = builder.Configuration["KeyDirectory"],
            KeyCertificate = builder.Configuration["KeyCertificate"],
            KeyCertificatePassword = builder.Configuration["KeyCertificatePassword"]
        };
        builder.Configuration.GetSection("Nexus:DataProtection").Bind(options);
        configure?.Invoke(options);
        options.Validate();
        var directory = GetKeyDirectory(options.KeyDirectory!);
        var certificate = LoadCertificate(options.KeyCertificate!, options.KeyCertificatePassword!);
        protection.PersistKeysToFileSystem(directory).ProtectKeysWithCertificate(certificate);
    }

    private static DirectoryInfo GetKeyDirectory(string path)
    {
        try
        {
            return Directory.CreateDirectory(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw NexusDataProtectionOptions.Invalid("Invalid KeyDirectory.");
        }
    }

    private static X509Certificate2 LoadCertificate(string path, string password)
    {
        X509Certificate2? certificate = null;
        try
        {
            certificate = X509CertificateLoader.LoadPkcs12FromFile(path, password);
            using var rsa = certificate.GetRSAPrivateKey();
            if (rsa != null) return certificate;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException
            or ArgumentException or NotSupportedException)
        {
            // Loader errors can include deployment paths. Report only the affected setting names.
        }

        certificate?.Dispose();
        throw NexusDataProtectionOptions.Invalid("Invalid KeyCertificate or KeyCertificatePassword. An RSA private key is required.");
    }
}
