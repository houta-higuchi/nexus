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
        builder.Services.AddHttpClient("Issuer", client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        configure?.Invoke(builder.WebHost);
        await builder.AddApplicationAsync<IamHostModule>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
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
        users.MapDelete("/{id:guid}", async (UserAdministration service, Guid id, CancellationToken ct) =>
            Respond(await service.ChangeStatusAsync(id, null, ct)));
        return app;
    }

    private sealed record Activation([property: System.Text.Json.Serialization.JsonRequired] bool IsActive);

    private static IResult Respond(UserResult result) => result switch
    {
        UserResult.Saved => Results.NoContent(),
        UserResult.Missing => Results.NotFound(),
        UserResult.LastAdministrator => Results.Conflict("必须保留至少一名有效系统管理员"),
        UserResult.Duplicate => Results.Conflict("用户名、邮箱或手机号已存在"),
        _ => Results.BadRequest("请检查用户名、姓名、联系方式及密码格式")
    };
}
