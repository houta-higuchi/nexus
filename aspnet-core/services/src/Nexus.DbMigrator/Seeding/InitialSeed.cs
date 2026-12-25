using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Nexus.Iam.Applications;
using Nexus.Iam.EntityFrameworkCore;
using Nexus.Iam.Permissions;
using Nexus.Iam.Users;
using OpenIddict.Abstractions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Nexus.DbMigrator.Seeding;

public sealed class InitialSeed : IDataSeedContributor, ITransientDependency
{
    private readonly IConfiguration configuration;
    private readonly Volo.Abp.EntityFrameworkCore.IDbContextProvider<IamDbContext> provider;
    private readonly IdentityUserManager users;
    private readonly IdentityRoleManager roles;
    private readonly IGuidGenerator ids;
    private readonly IPermissionDataSeeder grants;
    private readonly IOpenIddictApplicationManager clients;

    public InitialSeed(
        IConfiguration configuration,
        Volo.Abp.EntityFrameworkCore.IDbContextProvider<IamDbContext> provider,
        IdentityUserManager users,
        IdentityRoleManager roles,
        IGuidGenerator ids,
        IPermissionDataSeeder grants,
        IOpenIddictApplicationManager clients)
    {
        this.configuration = configuration;
        this.provider = provider;
        this.users = users;
        this.roles = roles;
        this.ids = ids;
        this.grants = grants;
        this.clients = clients;
    }

    private const string Administrator = AdministratorGuard.Role;

    private string Required(string key) => !string.IsNullOrWhiteSpace(configuration[key])
        ? configuration[key]! : throw new InvalidOperationException($"Required setting {key}");

    public async Task SeedAsync(DataSeedContext context)
    {
        var db = await provider.GetDbContextAsync();
        // The protected role survives handover, even if the bootstrap account was renamed or deleted.
        if (await roles.FindByNameAsync(Administrator) == null && await users.FindByNameAsync("admin") == null)
        {
            (await roles.CreateAsync(new IdentityRole(ids.Create(), Administrator))).CheckErrors();
            var admin = new IdentityUser(ids.Create(), "admin", "admin@example.invalid")
                { Name = "admin" };
            admin.SetShouldChangePasswordOnNextLogin(true);
            var password = Required("AdminPassword");
            if (password.Length is < 15 or > 128)
                throw new InvalidOperationException("Invalid AdminPassword length");
            (await users.CreateAsync(admin, password)).CheckErrors();
            (await users.AddToRoleAsync(admin, Administrator)).CheckErrors();
            // Keep the original grants explicit. Publishing a new permission must never assign it.
            await grants.SeedAsync("R", Administrator,
            [
                IamPermissions.IamAccess, IamPermissions.Users, IamPermissions.Roles,
                IamPermissions.Applications, IamPermissions.Clients, IamPermissions.Sessions,
                IamPermissions.Audit, IamPermissions.FileAccess, IamPermissions.FileWorkbench
            ]);
        }

        foreach (var code in new[] { "IAM", "File" })
        {
            var id = code.ToLowerInvariant() + "-web";
            if (await db.Applications.FindAsync(code) != null) continue;
            var home = new Uri(Required(code + ":Home"));
            if (home.Scheme != "https" || home.AbsolutePath != "/" || home.Query + home.Fragment + home.UserInfo != "")
                throw new InvalidOperationException($"Invalid HTTPS origin for {code}");
            db.Applications.Add(new BusinessApplication(code, code, home.AbsoluteUri, true));
            await clients.CreateAsync(new OpenIddictApplicationDescriptor
            {
                ClientId = id, DisplayName = code, ClientSecret = Required(code + ":Secret"),
                ClientType = ClientTypes.Confidential, ConsentType = ConsentTypes.Implicit,
                RedirectUris = { new Uri(home, "/bff/callback") },
                PostLogoutRedirectUris = { home },
                Properties = { ["application"] = System.Text.Json.JsonSerializer.SerializeToElement(code) },
                Permissions = { Permissions.Endpoints.Authorization, Permissions.Endpoints.Token,
                    Permissions.Endpoints.EndSession, Permissions.GrantTypes.AuthorizationCode,
                    Permissions.GrantTypes.RefreshToken, Permissions.ResponseTypes.Code },
                Requirements = { Requirements.Features.ProofKeyForCodeExchange }
            });
        }
        await db.SaveChangesAsync();
    }
}
