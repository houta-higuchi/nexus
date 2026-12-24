using System.Security.Cryptography.X509Certificates;
using Nexus.HttpClients.Correlation;

namespace Nexus.HttpClients.Requests;

// 证书连接池仅用于宿主选定的同源 HTTPS 请求。
public sealed class ClientCertificateTransport : DelegatingHandler
{
    private readonly Uri origin;
    private readonly Func<Uri, bool> matches;
    private readonly X509Certificate2 certificate;
    private readonly HttpMessageInvoker authenticated;

    private ClientCertificateTransport(Uri origin, Func<Uri, bool> matches, X509Certificate2 certificate) : base(CreateHandler())
    {
        this.origin = origin;
        this.matches = matches;
        this.certificate = certificate;
        var handler = CreateHandler();
        handler.SslOptions.ClientCertificates = [certificate];
        authenticated = new HttpMessageInvoker(handler);
    }

    public static HttpMessageHandler Create(Uri? origin, Func<Uri, bool> matches, string? path, string? password)
    {
        if (path == null) return CreateHandler();
        ArgumentNullException.ThrowIfNull(origin);
        return new ClientCertificateTransport(origin, matches,
            X509CertificateLoader.LoadPkcs12FromFile(path, password));
    }

    private static SocketsHttpHandler CreateHandler() => new SocketsHttpHandler
    {
        ActivityHeadersPropagator = null,
        AllowAutoRedirect = false,
        UseCookies = false
    };

    private bool UseCertificate(HttpRequestMessage request) =>
        TrustedCorrelation.MatchesOrigin(request, origin) && matches(request.RequestUri!);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        UseCertificate(request) ? authenticated.SendAsync(request, cancellationToken) : base.SendAsync(request, cancellationToken);

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
        UseCertificate(request) ? authenticated.Send(request, cancellationToken) : base.Send(request, cancellationToken);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            authenticated.Dispose();
            certificate.Dispose();
        }
        base.Dispose(disposing);
    }
}
