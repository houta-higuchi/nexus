using Microsoft.Extensions.DependencyInjection;

namespace Nexus.HttpClients.Configuration;

public static class AuthorizationClientExtensions
{
    public static void AddAuthorizationClient<T>(this IServiceCollection services, string name, string? address)
        where T : class
    {
        var origin = address == null ? null : new Uri(address);
        if (origin != null && (origin.Scheme != "https" || origin.UserInfo + origin.Query + origin.Fragment != "" ||
            origin.AbsolutePath != "/")) throw new InvalidOperationException("Authorization requires a trusted HTTPS origin.");
        services.AddNexusHttpClient(name, TimeSpan.FromSeconds(10), bufferResponse: true)
            .ConfigureHttpClient(client => client.BaseAddress = origin)
            .AddTypedClient<T>();
        services.Configure<NexusHttpClientOptions>(name, options => options.TrustOrigin(origin, () => null));
    }
}
