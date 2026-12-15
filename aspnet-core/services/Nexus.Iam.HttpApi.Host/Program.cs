using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nexus.Iam;
using Nexus.Iam.Apps;
using Nexus.Iam.Auth;
using Nexus.Iam.Configuration;
using Nexus.Iam.Controllers;
using Nexus.Iam.EntityFrameworkCore;
using Nexus.Iam.OAuth;
using Nexus.Iam.Revocation;
using Nexus.Iam.Security;
using Nexus.Iam.Seed;
using Nexus.Iam.Users;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Autofac;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Modularity;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseAutofac();

var iamOptions = new IamOptions();
builder.Configuration.GetSection("Iam").Bind(iamOptions);
var iamOptionsValidation = IamOptionsValidator.Validate(
    iamOptions,
    builder.Environment.EnvironmentName);
if (!iamOptionsValidation.IsValid)
{
    throw new InvalidOperationException(
        "IAM configuration validation failed: "
        + string.Join("; ", iamOptionsValidation.Errors.Select(error => error.Message)));
}

builder.Services.Configure<IamOptions>(builder.Configuration.GetSection("Iam"));
builder.Services.AddScoped<IIamDataSeeder, IamDataSeeder>();
builder.Services.AddScoped<IAuthLoginService, AuthLoginService>();
builder.Services.AddScoped<IAuthLogoutService, AuthLogoutService>();
builder.Services.AddScoped<ISsoSessionService, SsoSessionService>();
builder.Services.AddScoped<IOAuthAuthorizeService, OAuthAuthorizeService>();
builder.Services.AddScoped<IOAuthTokenService, OAuthTokenService>();
builder.Services.AddScoped<IAccessTokenAuthenticationService, OAuthAccessTokenAuthenticationService>();
builder.Services.AddScoped<IAuthorizationCodeConsumptionService, EfCoreAuthorizationCodeConsumptionService>();
builder.Services.AddScoped<IUserManagementService, UserManagementService>();
builder.Services.AddScoped<IAppManagementService, AppManagementService>();

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = IamBearerAuthenticationDefaults.SchemeName;
    options.DefaultChallengeScheme = IamBearerAuthenticationDefaults.SchemeName;
})
.AddScheme<AuthenticationSchemeOptions, IamBearerAuthenticationHandler>(
    IamBearerAuthenticationDefaults.SchemeName,
    _ => { });
builder.Services.AddAuthorization();

builder.Services.AddControllers()
    .AddApplicationPart(typeof(AuthController).Assembly);

var configuredUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
if (string.IsNullOrWhiteSpace(configuredUrls))
{
    configuredUrls = builder.Configuration["Urls"];
}

if (string.IsNullOrWhiteSpace(configuredUrls))
{
    configuredUrls = "http://localhost:5000";
}

builder.WebHost.UseUrls(configuredUrls);

var configuredDatabasePath = builder.Configuration["Iam:Database:Path"];
if (string.IsNullOrWhiteSpace(configuredDatabasePath))
{
    configuredDatabasePath = "data/nexus-iam.db";
}

var databasePath = Path.IsPathRooted(configuredDatabasePath)
    ? configuredDatabasePath
    : Path.Combine(builder.Environment.ContentRootPath, configuredDatabasePath);

var databaseDirectory = Path.GetDirectoryName(databasePath);
if (!string.IsNullOrWhiteSpace(databaseDirectory))
{
    Directory.CreateDirectory(databaseDirectory);
}

var connectionString = new SqliteConnectionStringBuilder
{
    DataSource = databasePath,
    ForeignKeys = true
}.ToString();

builder.Configuration["Iam:Database:ConnectionString"] = connectionString;

await builder.AddApplicationAsync<IamHttpApiHostModule>();

var app = builder.Build();

await app.InitializeApplicationAsync();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<IamDbContext>();
    await dbContext.Database.MigrateAsync();

    var seeder = scope.ServiceProvider.GetRequiredService<IIamDataSeeder>();
    await seeder.SeedAsync();
}

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

await app.RunAsync();

public partial class Program
{
}

namespace Nexus.Iam
{
    [DependsOn(
        typeof(AbpAutofacModule),
        typeof(AbpAspNetCoreMvcModule),
        typeof(IamHttpApiModule),
        typeof(IamEntityFrameworkCoreModule))]
    public class IamHttpApiHostModule : AbpModule
    {
        public override void ConfigureServices(ServiceConfigurationContext context)
        {
            var configuration = context.Services.GetConfiguration();

            Configure<AbpDbContextOptions>(options =>
            {
                options.Configure<IamDbContext>(dbContextOptions =>
                {
                    dbContextOptions.DbContextOptions.UseSqlite(
                        configuration["Iam:Database:ConnectionString"]);
                });
            });
        }
    }
}

namespace Nexus.Iam.OAuth
{
    /// <summary>
    /// EF Core backed conditional consume for authorization codes. The single
    /// UPDATE ... WHERE ConsumedAt IS NULL statement runs inside the caller's
    /// database transaction; zero affected rows signals a concurrent replay.
    /// </summary>
    public class EfCoreAuthorizationCodeConsumptionService : IAuthorizationCodeConsumptionService
    {
        private readonly IDbContextProvider<IamDbContext> _dbContextProvider;

        public EfCoreAuthorizationCodeConsumptionService(
            IDbContextProvider<IamDbContext> dbContextProvider)
        {
            _dbContextProvider = dbContextProvider;
        }

        public async Task<bool> TryConsumeAsync(
            Guid authorizationCodeId,
            DateTime consumedAt,
            CancellationToken cancellationToken = default)
        {
            var dbContext = await _dbContextProvider.GetDbContextAsync();
            var affectedRows = await dbContext.AuthorizationCodes
                .Where(code => code.Id == authorizationCodeId && code.ConsumedAt == null)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(code => code.ConsumedAt, consumedAt),
                    cancellationToken);

            return affectedRows > 0;
        }
    }
}
