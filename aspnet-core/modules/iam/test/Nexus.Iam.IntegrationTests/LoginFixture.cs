using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Xunit;

public static class LoginFixture
{
    public static Task CreateReaderAsync(IConfiguration settings, string password) =>
        BootstrapTests.InspectAsync(settings, async services =>
        {
            var users = services.GetRequiredService<IdentityUserManager>();
            var roles = services.GetRequiredService<IdentityRoleManager>();
            var reader = new IdentityUser(Guid.NewGuid(), "reader", "reader@example.org");
            Assert.True((await roles.CreateAsync(new IdentityRole(Guid.NewGuid(), "Reader"))).Succeeded);
            Assert.True((await users.CreateAsync(reader, password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(reader, "Reader")).Succeeded);
            await services.GetRequiredService<IPermissionDataSeeder>().SeedAsync("R", "Reader", ["IAM.Access"]);
        });
}
