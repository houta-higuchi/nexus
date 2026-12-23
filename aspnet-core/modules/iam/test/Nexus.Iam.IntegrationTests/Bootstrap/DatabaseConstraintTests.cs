using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.Applications;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.TestBase.Fixtures;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Volo.Abp.Uow;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Bootstrap;

public class DatabaseConstraintTests
{
    public DatabaseConstraintTests()
    {
    }

    [Fact]
    public async Task Only_live_users_reserve_their_name_email_and_phone_number()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();

        Task InsertAsync(string login, string email, string phone) =>
            Inspection.RunAsync<IdentityFixture>(fixture.Settings, async services =>
            {
                var db = await services.Contexts.GetDbContextAsync();
                var user = new IdentityUser(Guid.NewGuid(), login, email);
                user.SetPhoneNumber(phone, false);
                db.Add(user);
            });

        await InsertAsync("alice", "alice@example.org", "13000000000");
        foreach (var attempt in new[]
        {
            ("ALICE", "bob@example.org", "13000000001"),
            ("bob", "ALICE@example.org", "13000000001"),
            ("bob", "bob@example.org", "13000000000")
        })
        {
            var (login, email, phone) = attempt;
            var conflict = await Assert.ThrowsAsync<BusinessException>(() => InsertAsync(login, email, phone));
            Assert.Equal("Nexus.Iam:DuplicateRecord", conflict.Code);
        }

        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, async services =>
        {
            var user = await services.Users.FindByNameAsync("alice");
            Assert.NotNull(user);
            Assert.True((await services.Users.DeleteAsync(user)).Succeeded);
        });
        await InsertAsync("ALICE", "ALICE@example.org", "13000000000");
    }

    [Fact]
    public async Task A_stale_application_write_is_rejected_after_any_registration_field_changes()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await ModuleFixture.RunAsync<NexusIamIntegrationTestsModule>(async services =>
        {
            var units = services.GetRequiredService<IUnitOfWorkManager>();
            var applications = services.GetRequiredService<IApplicationRepository>();
            foreach (var updated in new[]
            {
                new BusinessApplication("File", "Files", "https://file.example.org/", true),
                new BusinessApplication("File", "Files", "https://files.example.org/", true),
                new BusinessApplication("File", "Files", "https://files.example.org/", true, "/files.svg"),
                new BusinessApplication("File", "Files", "https://files.example.org/", false, "/files.svg")
            })
            {
                using var stale = units.Begin(isTransactional: true);
                var original = await applications.FindAsync("File", default);
                Assert.NotNull(original);
                using (var winner = units.Begin(requiresNew: true, isTransactional: true))
                {
                    var current = await applications.FindAsync("File", default);
                    Assert.Equal(original, current);
                    await applications.SaveAsync(current, updated);
                    await winner.CompleteAsync();
                }
                await applications.SaveAsync(original, new BusinessApplication("File", "Stale", original.Home,
                    original.Enabled, original.Icon));
                await Assert.ThrowsAsync<AbpDbConcurrencyException>(() => stale.CompleteAsync());
            }
        }, fixture.Settings);
    }
}
