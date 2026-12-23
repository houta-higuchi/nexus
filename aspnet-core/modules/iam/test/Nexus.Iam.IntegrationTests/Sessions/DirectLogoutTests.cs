using System.Security.Claims;
using Nexus.Iam.IntegrationTests.Fixtures;
using Volo.Abp.Authorization;
using Volo.Abp.Security.Claims;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Sessions;

public class DirectLogoutTests
{
    public DirectLogoutTests()
    {
    }

    [Fact]
    public async Task Denial_survives_rollback_and_success_is_recorded_only_on_commitAsync()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        Guid actor = default;
        Guid target = default;
        Task LogoutAsync(bool rollback) =>
            Inspection.RunAsync<ManagementFixture>(fixture.Settings, async services =>
            {
                actor = (await services.Users.FindByNameAsync("reader"))!.Id;
                target = (await services.Users.FindByNameAsync("admin"))!.Id;
                using var principal = services.Principals.Change(new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(AbpClaimTypes.UserId, actor.ToString()), new Claim(AbpClaimTypes.UserName, "reader")], "Test")));
                await services.UserService.ForceLogoutAsync(target);
                if (rollback) throw new OperationCanceledException();
            });

        await Assert.ThrowsAsync<AbpAuthorizationException>(() => LogoutAsync(false));
        await fixture.GrantAsync("IAM.Users");
        await Assert.ThrowsAsync<OperationCanceledException>(() => LogoutAsync(true));
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var events = await services.Logs.GetListAsync();
            var denial = Assert.Single(events, e => e.Action == "ForceLogoutDenied");
            Assert.Equal(actor, denial.UserId);
            Assert.Equal(target.ToString(), denial.UserName);
            Assert.DoesNotContain(events, e => e.Action == "ForceLogout");
        });

        await LogoutAsync(false);
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var events = await services.Logs.GetListAsync();
            var success = Assert.Single(events, e => e.Action == "ForceLogout");
            Assert.Equal(actor, success.UserId);
            Assert.Equal("admin", success.UserName);
            Assert.Single(events, e => e.Action == "ForceLogoutDenied");
        });
    }
}
