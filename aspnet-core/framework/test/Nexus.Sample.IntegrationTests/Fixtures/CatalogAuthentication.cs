using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp.Security.Claims;

namespace Nexus.Sample.IntegrationTests.Fixtures;

internal sealed class CatalogAuthentication : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public static readonly Guid EditorId = Guid.Parse("53b42df5-97ec-48e4-9a24-25f82df97694");

    public CatalogAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger, UrlEncoder encoder) : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var (id, role) = Request.Headers.Authorization.ToString() switch
        {
            "Test editor" => (EditorId, "editor"),
            "Test reader" => (Guid.Parse("cd689bf3-d8cf-40f7-a833-b1e5510db451"), "reader"),
            _ => (Guid.Empty, null)
        };
        if (role == null) return Task.FromResult(AuthenticateResult.NoResult());
        var identity = new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, id.ToString()),
            new Claim(AbpClaimTypes.Role, role)], Scheme.Name);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
