using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Volo.Abp.Security.Claims;

namespace Nexus.Iam.HttpApi.Authorization;

internal sealed class AdminSession
{
    private readonly IConfiguration configuration;
    private readonly IHttpClientFactory clients;

    public AdminSession(IConfiguration configuration, IHttpClientFactory clients)
    {
        this.configuration = configuration;
        this.clients = clients;
    }

    public async Task<int> AuthenticateAsync(HttpContext http, string? authorization, string application = "IAM")
    {
        var ct = http.RequestAborted;
        if (!AuthenticationHeaderValue.TryParse(authorization, out var token)
            || !token.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || token.Parameter == null)
            return 401;
        if (!Uri.TryCreate(configuration["Issuer"], UriKind.Absolute, out var issuer) || issuer.Scheme != "https")
            return 503;

        Session? session;
        try
        {
            using var client = clients.CreateClient("Issuer");
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(issuer, "auth/session?application=" + Uri.EscapeDataString(application)));
            request.Headers.Authorization = token;
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return (int)response.StatusCode switch { 401 => 401, 403 => 403, _ => 503 };
            session = await response.Content.ReadFromJsonAsync<Session>(ct);
            if (session == null || session.Sub == Guid.Empty || string.IsNullOrWhiteSpace(session.UserName)) return 503;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException)
        {
            http.Features.Set<IExceptionHandlerFeature>(new ExceptionHandlerFeature { Error = e });
            return 503;
        }

        http.User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(AbpClaimTypes.UserId, session.Sub.ToString()),
            new Claim(AbpClaimTypes.UserName, session.UserName)
        ], "Bearer"));
        return 200;
    }

    private sealed class Session
    {
        private readonly Guid _sub;
        private readonly string _userName;

        public Session(Guid sub, string userName)
        {
            _sub = sub;
            _userName = userName;
        }

        public Guid Sub
        {
            get { return _sub; }
        }

        public string UserName
        {
            get { return _userName; }
        }
    }
}
