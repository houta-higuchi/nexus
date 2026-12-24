using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.HttpClients.Requests;

namespace Nexus.HttpClients.Configuration;

public static class HttpClientServiceCollectionExtensions
{
    public static IHttpClientBuilder AddNexusHttpClient(this IServiceCollection services, string name, TimeSpan timeout,
        string operation = "http.client", bool bufferResponse = false)
    {
        services.AddOptions<NexusHttpClientOptions>(name)
            .Configure(options => options.Timeout = timeout)
            .BindConfiguration($"Nexus:HttpClients:{name}")
            .Validate(options => options.Timeout > TimeSpan.Zero && options.Timeout.TotalMilliseconds <= int.MaxValue,
                $"Nexus:HttpClients:{name}:Timeout must be positive and at most {int.MaxValue} milliseconds.")
            .ValidateOnStart();

        services.AddOptions<HttpClientFactoryOptions>(name)
            .Configure<IOptionsMonitor<NexusHttpClientOptions>, ILoggerFactory>((factory, settings, logs) =>
            {
                factory.HttpClientActions.Add(client => client.Timeout = bufferResponse
                    ? Timeout.InfiniteTimeSpan : settings.Get(name).Timeout);
                factory.HttpMessageHandlerBuilderActions.Add(builder =>
                    builder.AdditionalHandlers.Add(new HttpTraceHandler(operation,
                        () => settings.Get(name).TrustedOrigin, bufferResponse ? () => settings.Get(name).Timeout : null)));
                factory.HttpMessageHandlerBuilderActions.Add(builder =>
                    builder.AdditionalHandlers.Add(new OutboundHandler(() => settings.Get(name),
                        logs.CreateLogger($"Nexus.HttpClients.{name}"))));
            });

        return services.AddHttpClient(name)
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                ActivityHeadersPropagator = null,
                AllowAutoRedirect = false,
                UseCookies = false
            });
    }
}
