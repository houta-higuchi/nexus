using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;
using Nexus.HttpClients.Correlation;

namespace Nexus.HttpClients.Requests;

// 会话校验的服务证书不能参与 OIDC 授权码兑换或第三方请求。
public sealed class IssuerTransport : DelegatingHandler
{
    private readonly Uri issuer;
    private readonly X509Certificate2 certificate;
    private readonly HttpMessageInvoker session;

    private IssuerTransport(Uri issuer, X509Certificate2 certificate) : base(CreateHandler())
    {
        this.issuer = issuer;
        this.certificate = certificate;
        var handler = CreateHandler();
        handler.SslOptions.ClientCertificates = [certificate];
        session = new HttpMessageInvoker(handler);
    }

    public static HttpMessageHandler Create(IConfiguration configuration)
    {
        var settings = configuration.GetSection("Nexus:HttpClients:Issuer");
        if (settings["ClientCertificate"] is not { } path) return CreateHandler();
        var issuer = new Uri(configuration["Issuer"]!);
        return new IssuerTransport(issuer,
            X509CertificateLoader.LoadPkcs12FromFile(path, settings["ClientCertificatePassword"]));
    }

    private static SocketsHttpHandler CreateHandler() => new SocketsHttpHandler
    {
        ActivityHeadersPropagator = null,
        AllowAutoRedirect = false,
        UseCookies = false
    };

    private bool IsSession(HttpRequestMessage request) =>
        TrustedCorrelation.MatchesOrigin(request, issuer) && request.RequestUri!.AbsolutePath == "/auth/session";

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        IsSession(request) ? session.SendAsync(request, cancellationToken) : base.SendAsync(request, cancellationToken);

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
        IsSession(request) ? session.Send(request, cancellationToken) : base.Send(request, cancellationToken);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            session.Dispose();
            certificate.Dispose();
        }
        base.Dispose(disposing);
    }
}
