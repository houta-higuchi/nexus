using Nexus.HttpClients.Requests;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;
using Nexus.HttpClients.Correlation;
using Volo.Abp.Tracing;
using Yarp.ReverseProxy.Forwarder;

namespace Nexus.WebGateway.Routing;

internal sealed class ApiForwarderFactory : ForwarderHttpClientFactory, IDisposable
{
    private readonly Uri origin;
    private readonly ICorrelationIdProvider correlations;
    private readonly IOptionsFactory<SslClientAuthenticationOptions> tls;
    private readonly X509Certificate2? certificate;

    public ApiForwarderFactory(IConfiguration configuration, ICorrelationIdProvider correlations,
        IOptionsFactory<SslClientAuthenticationOptions> tls)
    {
        this.correlations = correlations;
        this.tls = tls;
        var site = configuration.GetSection(configuration["Site"] ?? "IAM");
        origin = new Uri(site["Api"]!);
        if (site["ApiClientCertificate"] is { } path)
            certificate = X509CertificateLoader.LoadPkcs12FromFile(path, site["ApiClientCertificatePassword"]);
    }

    protected override void ConfigureHandler(ForwarderHttpClientContext context, SocketsHttpHandler handler)
    {
        base.ConfigureHandler(context, handler);
        handler.ActivityHeadersPropagator = null;
        if (certificate == null) return;
        handler.SslOptions = tls.Create("Nexus.Bff.Api");
        handler.SslOptions.ClientCertificates = [certificate];
    }

    protected override HttpMessageHandler WrapHandler(ForwarderHttpClientContext context, HttpMessageHandler handler) =>
        new HttpTraceHandler("http.proxy", () => origin)
        {
            InnerHandler = new CorrelationHandler(base.WrapHandler(context, handler), origin, correlations)
        };

    public void Dispose() => certificate?.Dispose();

    private sealed class CorrelationHandler : DelegatingHandler
    {
        private readonly Uri origin;
        private readonly ICorrelationIdProvider correlations;

        public CorrelationHandler(HttpMessageHandler inner, Uri origin, ICorrelationIdProvider correlations) : base(inner)
        {
            this.origin = origin;
            this.correlations = correlations;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            TrustedCorrelation.Write(request, origin, correlations.Get());
            return base.SendAsync(request, cancellationToken);
        }
    }
}
