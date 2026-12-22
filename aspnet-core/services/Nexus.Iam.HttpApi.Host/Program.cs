using Volo.Abp.AspNetCore;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.Iam.HttpApi.Host;

[DependsOn(typeof(AbpAspNetCoreModule), typeof(AbpAutofacModule), typeof(IamModule))]
public class IamHostModule : AbpModule { }

public static class IamHost
{
    public static async Task Main(string[] args)
    {
        await using var app = await CreateAsync(args);
        await app.RunAsync();
    }

    public static async Task<WebApplication> CreateAsync(string[] args, IConfiguration? configuration = null,
        Action<IWebHostBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        if (configuration != null) builder.Configuration.AddConfiguration(configuration);
        builder.Host.UseAutofac();
        builder.Services.AddHostedService<AuditCleanup>();
        builder.Services.AddHttpClient("Issuer", client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        configure?.Invoke(builder.WebHost);
        await builder.AddApplicationAsync<IamHostModule>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        app.Use(async (ctx, next) =>
        {
            var id = Guid.NewGuid().ToString("N");
            ctx.Response.Headers["X-Correlation-Id"] = id;
            using var correlation = ctx.RequestServices.GetRequiredService<Volo.Abp.Tracing.ICorrelationIdProvider>().Change(id);
            await next();
        });
        app.MapRegistration();
        app.MapAdmin("/api/iam/audit", "IAM.Audit").MapGet("", async (SecurityHistory history,
            string? requestId, int? page, CancellationToken ct) =>
        {
            if (requestId?.Length > 64 || page is < 1 or > int.MaxValue / 20) return Results.BadRequest();
            return Results.Ok(await history.ListAsync(requestId, page ?? 1, ct));
        });
        var users = app.MapAdmin("/api/iam/users", "IAM.Users");
        users.MapGet("", async (UserAdministration service, string? userName, int? page, int? pageSize,
            CancellationToken ct) =>
        {
            var number = page ?? 1;
            var size = pageSize ?? 20;
            if (size is < 1 or > 100 || number < 1 || number > int.MaxValue / size || userName?.Length > 256)
                return Results.BadRequest();
            return Results.Ok(await service.ListAsync(userName, number, size, ct));
        });
        users.MapPost("", async (UserAdministration service, NewUser input, CancellationToken ct) =>
            Respond(await service.SaveAsync(null, input, input.Password, ct)));
        users.MapPut("/{id:guid}", async (UserAdministration service, Guid id, UserProfile input, CancellationToken ct) =>
            Respond(await service.SaveAsync(id, input, null, ct)));
        users.MapPut("/{id:guid}/active", async (UserAdministration service, Guid id, Activation input, CancellationToken ct) =>
            Respond(await service.ChangeStatusAsync(id, input.IsActive, ct)));
        users.MapPut("/{id:guid}/unlock", async (UserAdministration service, Guid id, CancellationToken ct) =>
            Respond(await service.UnlockAsync(id, ct)));
        users.MapPut("/{id:guid}/password", async (UserAdministration service, Guid id, PasswordReset input, CancellationToken ct) =>
            Respond(await service.ResetPasswordAsync(id, input.Password, ct)));
        users.MapDelete("/{id:guid}", async (UserAdministration service, Guid id, CancellationToken ct) =>
            Respond(await service.DeleteAsync(id, ct)));
        users.MapPost("/{id:guid}/force-logout", async (UserAdministration service, Guid id, CancellationToken ct) =>
            Respond(await service.ForceLogoutAsync(id, ct))).WithMetadata(new DeniedAudit("ForceLogoutDenied"));
        app.MapAdmin("/api/iam/sessions", "IAM.Sessions")
            .MapGet("", async (SessionService service, int? page, CancellationToken ct) =>
                page is < 1 or > int.MaxValue / 20 ? Results.BadRequest() :
                    Results.Ok(await service.OnlineAsync(null, null, page ?? 1, ct)))
            .WithMetadata(new DeniedAudit("SessionQueryDenied"));
        var roles = app.MapAdmin("/api/iam/roles", "IAM.Roles");
        roles.MapGet("", async (RoleAdministration service, int? page, CancellationToken ct) =>
            page is < 1 or > int.MaxValue / 50 ? Results.BadRequest() : Results.Ok(await service.ListAsync(page ?? 1, ct)));
        roles.MapGet("/permissions", async (RoleAdministration service, int? page, CancellationToken ct) =>
            page is < 1 or > int.MaxValue / 50 ? Results.BadRequest() : Results.Ok(await service.AvailableAsync(page ?? 1, ct)));
        roles.MapPost("", async (RoleAdministration service, RoleInput input, CancellationToken ct) =>
            RoleResponse(await service.SaveAsync(null, input, ct)));
        roles.MapPut("/{id:guid}", async (RoleAdministration service, Guid id, RoleInput input, CancellationToken ct) =>
            RoleResponse(await service.SaveAsync(id, input, ct)));
        roles.MapDelete("/{id:guid}", async (RoleAdministration service, Guid id, CancellationToken ct) =>
            RoleResponse(await service.DeleteAsync(id, ct)));
        app.MapAdmin("/api/iam/users/{id:guid}/roles", "IAM.Users", "IAM.Roles")
            .MapPut("", async (RoleAdministration service, Guid id, Membership input, CancellationToken ct) =>
                Respond(await service.AssignAsync(id, input.Roles, ct)));
        return app;
    }

    private sealed record PasswordReset(string? Password);
    private sealed record Membership(string[]? Roles);
    private sealed record Activation([property: System.Text.Json.Serialization.JsonRequired] bool IsActive);

    private static IResult RoleResponse(UserResult result) => result switch
    {
        UserResult.Duplicate => AdminErrors.Conflict(AdminErrors.DuplicateRole),
        UserResult.LastAdministrator => AdminErrors.Conflict(AdminErrors.ProtectedRole),
        UserResult.Invalid => AdminErrors.BadRequest(AdminErrors.InvalidRole),
        _ => Respond(result)
    };

    private static IResult Respond(UserResult result) => result switch
    {
        UserResult.Saved => Results.NoContent(),
        UserResult.Missing => Results.NotFound(),
        UserResult.LastAdministrator => AdminErrors.Conflict(AdminErrors.LastAdministrator),
        UserResult.Duplicate => AdminErrors.Conflict(AdminErrors.DuplicateUser),
        _ => AdminErrors.BadRequest(AdminErrors.InvalidUser)
    };
}
