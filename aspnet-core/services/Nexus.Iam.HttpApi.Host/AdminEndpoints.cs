using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Security.Claims;
using System.Text.Json;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Volo.Abp.Identity;

namespace Nexus.Iam.HttpApi.Host;

internal sealed record DeniedAudit(string Action);

internal static class AdminEndpoints
{
    private sealed record Session(Guid Sub, string UserName);

    internal static RouteGroupBuilder MapAdmin(this WebApplication app, string path, params string[] permissions)
    {
        return app.MapGroup(path).AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var services = http.RequestServices;
            var ct = http.RequestAborted;
            http.Response.Headers.CacheControl = "no-store";
            if (!AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var token)
                || !token.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || token.Parameter == null)
                return Results.Unauthorized();
            if (!Uri.TryCreate(app.Configuration["Issuer"], UriKind.Absolute, out var issuer) || issuer.Scheme != "https")
                return Results.StatusCode(503);

            Session? session;
            try
            {
                using var client = services.GetRequiredService<IHttpClientFactory>().CreateClient("Issuer");
                using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(issuer, "auth/session?application=IAM"));
                request.Headers.Authorization = token;
                using var response = await client.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                    return Results.StatusCode((int)response.StatusCode switch { 401 => 401, 403 => 403, _ => 503 });
                session = await response.Content.ReadFromJsonAsync<Session>(ct);
                if (session == null || session.Sub == Guid.Empty) return Results.Unauthorized();
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException)
            {
                return Results.StatusCode(503);
            }

            http.User = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(AbpClaimTypes.UserId, session.Sub.ToString()),
                new Claim(AbpClaimTypes.UserName, session.UserName)
            ], "Bearer"));
            using var principal = services.GetRequiredService<ICurrentPrincipalAccessor>().Change(http.User);
            using var unit = services.GetRequiredService<IUnitOfWorkManager>()
                .Begin(isTransactional: !HttpMethods.IsGet(http.Request.Method));
            var effective = await services.GetRequiredService<AdminAccess>().PermissionsAsync(session.Sub, "IAM", ct);
            if (!permissions.All(effective.Contains))
            {
                if (http.GetEndpoint()?.Metadata.GetMetadata<DeniedAudit>() is { } denied)
                {
                    await services.GetRequiredService<IdentitySecurityLogManager>().SaveAsync(new IdentitySecurityLogContext
                    {
                        Identity = "Nexus", ClientId = "IAM", Action = denied.Action,
                        UserName = http.Request.RouteValues["id"]?.ToString() ?? session.UserName
                    });
                    await unit.CompleteAsync(ct);
                }
                return Results.StatusCode(403);
            }
            try
            {
                var result = await next(context);
                if (result is not IStatusCodeHttpResult { StatusCode: >= 400 })
                    await unit.CompleteAsync(ct);
                return result;
            }
            catch (Volo.Abp.BusinessException e) when (e.Code?.StartsWith("Nexus.Iam:", StringComparison.Ordinal) == true)
            {
                return AdminErrors.ConflictResponse(e.Code);
            }
            catch (Volo.Abp.Authorization.AbpAuthorizationException)
            {
                return Results.StatusCode(403);
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                return AdminErrors.ConflictResponse(AdminErrors.DuplicateRecord);
            }
            catch (Volo.Abp.Data.AbpDbConcurrencyException)
            {
                return AdminErrors.ConflictResponse(AdminErrors.ConcurrencyConflict);
            }
        });
    }
}
