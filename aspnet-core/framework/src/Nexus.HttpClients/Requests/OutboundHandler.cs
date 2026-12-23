using Microsoft.Extensions.Logging;
using Nexus.HttpClients.Configuration;
using Nexus.HttpClients.Correlation;

namespace Nexus.HttpClients.Requests;

internal sealed class OutboundHandler : DelegatingHandler
{
    private readonly Func<NexusHttpClientOptions> settings;
    private readonly ILogger logger;

    public OutboundHandler(Func<NexusHttpClientOptions> settings, ILogger logger)
    {
        this.settings = settings;
        this.logger = logger;
    }

    private void Prepare(HttpRequestMessage request)
    {
        logger.LogInformation("Sending HTTP {Method}", request.Method.Method);
        request.Headers.Remove("Cookie");
        request.Headers.Remove("Proxy-Authorization");
        var options = settings();
        if (!TrustedCorrelation.MatchesOrigin(request, options.TrustedOrigin))
            request.Headers.Remove("Authorization");
        TrustedCorrelation.Write(request, options.TrustedOrigin, options.GetCorrelationId());
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Prepare(request);
        return base.SendAsync(request, cancellationToken);
    }

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Prepare(request);
        return base.Send(request, cancellationToken);
    }
}
