using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

public static class LoginFixture
{
    public static Task CreateReaderAsync(IConfiguration settings, string password) =>
        Inspection.RunAsync<IdentityFixture>(settings, async services =>
        {
            var users = services.Users;
            var roles = services.Roles;
            var reader = new IdentityUser(Guid.NewGuid(), "reader", "reader@example.org");
            Assert.True((await roles.CreateAsync(new IdentityRole(Guid.NewGuid(), "Reader"))).Succeeded);
            Assert.True((await users.CreateAsync(reader, password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(reader, "Reader")).Succeeded);
            await services.Permissions.SeedAsync("R", "Reader", ["IAM.Access"]);
        });
}
