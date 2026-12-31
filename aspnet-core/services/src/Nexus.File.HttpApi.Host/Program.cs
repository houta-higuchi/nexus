using Nexus.File.Files;
using Nexus.HttpClients.Configuration;
using Nexus.HttpClients.Requests;
using Volo.Abp.Tracing;
using Nexus.Configuration.Nacos.Extensions;
using Volo.Abp.AspNetCore;
using Volo.Abp.Autofac;

namespace Nexus.File.HttpApi.Host;

public static class FileHost
{
    public static async Task Main(string[] args)
    {
        await using var app = await CreateAsync(args);
        await app.RunAsync();
    }

    public static async Task<WebApplication> CreateAsync(string[] args, IConfiguration? configuration = null,
        Action<IWebHostBuilder>? configure = null, CancellationToken cancellationToken = default)
    {
        var builder = WebApplication.CreateBuilder(args);
        if (configuration != null) builder.Configuration.AddConfiguration(configuration);
        await builder.Configuration.AddNacosAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("File")))
            throw new InvalidOperationException("Required setting ConnectionStrings:File");
        builder.Host.UseAutofac();
        Uri.TryCreate(builder.Configuration["Issuer"], UriKind.Absolute, out var issuer);
        var settings = builder.Configuration.GetSection("Nexus:HttpClients:Issuer");
        builder.Services.AddNexusHttpClient("Issuer", TimeSpan.FromSeconds(10), bufferResponse: true)
            .ConfigurePrimaryHttpMessageHandler(() => ClientCertificateTransport.Create(issuer,
                target => target.AbsolutePath == "/auth/session", settings["ClientCertificate"],
                settings["ClientCertificatePassword"]));
        builder.Services.AddOptions<NexusHttpClientOptions>("Issuer")
            .Configure<ICorrelationIdProvider>((options, correlations) =>
                options.TrustOrigin(issuer, () => correlations.Get()));
        builder.Services.AddHttpClient<KkRenderer>(client =>
        {
            client.MaxResponseContentBufferSize = KkRenderer.MaxBytes;
            client.Timeout = Timeout.InfiniteTimeSpan;
        }).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() =>
            new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false });
        builder.Services.AddAuthorizationClient<Nexus.File.Tasks.BatchAuthorization>(
            "FileAuthorization", builder.Configuration["File:Authorization:Authority"]);
        builder.Services.AddHttpClient("FileLauncher", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
            client.MaxResponseContentBufferSize = 65536;
        }).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() =>
            new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false });
        configure?.Invoke(builder.WebHost);
        await builder.AddApplicationAsync<NexusFileHttpApiHostModule>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        return app;
    }
}
