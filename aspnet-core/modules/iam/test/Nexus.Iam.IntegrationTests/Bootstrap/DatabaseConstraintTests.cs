using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.Applications;
using Nexus.Iam.Authorization;
using Nexus.Iam.EntityFrameworkCore;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Sessions;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.TestBase.Fixtures;
using Npgsql;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Volo.Abp;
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
            AssertDuplicate(conflict);
        }

        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, async services =>
        {
            var user = await services.Users.FindByNameAsync("alice");
            Assert.NotNull(user);
            Assert.True((await services.Users.DeleteAsync(user)).Succeeded);
        });
        await InsertAsync("ALICE", "ALICE@example.org", "13000000000");
    }

    private static void AssertDuplicate(BusinessException conflict)
    {
        Assert.Equal("Nexus.Iam:DuplicateRecord", conflict.Code);
        var update = Assert.IsType<DbUpdateException>(conflict.InnerException);
        Assert.Equal("23505", Assert.IsType<PostgresException>(update.InnerException).SqlState);
    }

    [Fact]
    public Task Identity_keeps_the_original_unique_failure_and_passes_other_failures_through() =>
        RunWithDatabaseAsync(async services =>
        {
            var units = services.GetRequiredService<IUnitOfWorkManager>();
            var provider = services.GetRequiredService<IDbContextProvider<IdentityDbContext>>();
            async Task InsertAsync(string name)
            {
                using var unit = units.Begin(isTransactional: true);
                var db = await provider.GetDbContextAsync();
                db.Add(new IdentityUser(Guid.NewGuid(), name, $"{Guid.NewGuid():N}@example.org"));
                await unit.CompleteAsync();
            }

            await InsertAsync("reader");
            AssertDuplicate(await Assert.ThrowsAsync<BusinessException>(() => InsertAsync("reader")));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => InsertAsync(new string('a', 257)));
            Assert.Equal("22001", Assert.IsType<PostgresException>(error.InnerException).SqlState);
        });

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

    [Fact]
    public Task Soft_delete_and_tenant_filters_restore_after_normal_and_exceptional_exit() =>
        RunWithDatabaseAsync(async services =>
        {
            var filters = services.GetRequiredService<IDataFilter>();
            var tenant = services.GetRequiredService<ICurrentTenant>();
            var units = services.GetRequiredService<IUnitOfWorkManager>();
            var provider = services.GetRequiredService<IDbContextProvider<IamDbContext>>();
            var otherTenant = Guid.NewGuid();
            var removed = new IdentityUser(Guid.NewGuid(), "removed", "removed@example.org");
            var foreign = new IdentityUser(Guid.NewGuid(), "foreign", "foreign@example.org", otherTenant);
            using (var write = units.Begin(isTransactional: true))
            {
                var db = await provider.GetDbContextAsync();
                db.AddRange(removed, foreign);
                await db.SaveChangesAsync();
                db.Remove(removed);
                await write.CompleteAsync();
            }

            using var read = units.Begin(isTransactional: false);
            var identity = services.GetRequiredService<IDbContextProvider<IdentityDbContext>>();
            var contexts = new DbContext[] { await identity.GetDbContextAsync(), await provider.GetDbContextAsync() };
            foreach (var db in contexts)
            {
                var users = db.Set<IdentityUser>().AsNoTracking()
                    .Where(u => u.Id == removed.Id || u.Id == foreign.Id);
                Assert.Empty(await users.ToListAsync());
                using (filters.Disable<ISoftDelete>())
                    Assert.True((await users.SingleAsync()).IsDeleted);
                Assert.Empty(await users.ToListAsync());

                await Assert.ThrowsAsync<OperationCanceledException>(async () =>
                {
                    using var allTenants = filters.Disable<IMultiTenant>();
                    Assert.Equal(foreign.Id, (await users.SingleAsync()).Id);
                    throw new OperationCanceledException();
                });
                Assert.Empty(await users.ToListAsync());
                using (tenant.Change(otherTenant))
                    Assert.Equal(foreign.Id, (await users.SingleAsync()).Id);
                Assert.Empty(await users.ToListAsync());
            }
            await read.CompleteAsync();
        });

    [Fact]
    public Task Ending_sessions_in_bulk_respects_owner_exclusion_prior_end_and_transaction_rollback() =>
        RunWithDatabaseAsync(async services =>
        {
            var units = services.GetRequiredService<IUnitOfWorkManager>();
            var sessions = services.GetRequiredService<ISessionRepository>();
            var owner = Guid.NewGuid();
            var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
            var earlier = now.AddMinutes(-1);
            UnifiedSession NewSession(Guid user, DateTimeOffset? ended = null) =>
                new UnifiedSession(Guid.NewGuid(), user, earlier, earlier, ended);
            var first = NewSession(owner);
            var second = NewSession(owner);
            var current = NewSession(owner);
            var other = NewSession(Guid.NewGuid());
            var ended = NewSession(owner, earlier);
            using (var create = units.Begin(isTransactional: true))
            {
                foreach (var session in new[] { first, second, current, other, ended })
                    await sessions.AddAsync(session);
                await create.CompleteAsync();
            }

            using (var failed = units.Begin(isTransactional: true))
            {
                var tracked = await sessions.LockAsync(first.Id, default);
                Assert.NotNull(tracked);
                Assert.Equal(2, await sessions.EndAsync(owner, null, current.Id, now, default));
                Assert.Null(tracked.EndedAt);
                Assert.Equal(0, await sessions.EndAsync(owner, null, current.Id, now, default));
                await failed.RollbackAsync();
            }

            using (var retry = units.Begin(isTransactional: true))
            {
                Assert.Equal(1, await sessions.EndAsync(owner, first.Id, null, now, default));
                Assert.Equal(1, await sessions.EndAsync(owner, null, current.Id, now, default));
                await retry.CompleteAsync();
            }

            using var check = units.Begin(isTransactional: true);
            Assert.Equal(now, (await sessions.LockAsync(first.Id, default))!.EndedAt);
            Assert.Equal(now, (await sessions.LockAsync(second.Id, default))!.EndedAt);
            Assert.Equal(earlier, (await sessions.LockAsync(ended.Id, default))!.EndedAt);
            Assert.Null((await sessions.LockAsync(current.Id, default))!.EndedAt);
            Assert.Null((await sessions.LockAsync(other.Id, default))!.EndedAt);
            await check.CompleteAsync();
        });

    [Fact]
    public Task File_qa_concurrent_delegations_do_not_conflict_when_removing_the_same_expired_call() =>
        RunWithDatabaseAsync(async services =>
        {
            var units = services.GetRequiredService<IUnitOfWorkManager>();
            var provider = services.GetRequiredService<IDbContextProvider<IamDbContext>>();
            var calls = services.GetRequiredService<IFileQaCallRepository>();
            var now = DateTimeOffset.UtcNow;
            var expires = now.AddMinutes(1);
            var expired = Guid.NewGuid();
            var first = Guid.NewGuid();
            var second = Guid.NewGuid();
            var chain = Guid.NewGuid();
            var other = Guid.NewGuid();
            using (var seed = units.Begin(isTransactional: true))
            {
                Assert.True(await calls.IssueAsync(expired, chain, now, now.AddMinutes(-1), default));
                await seed.CompleteAsync();
            }

            // Both requests take their authorization snapshot before either one removes the expired row.
            var options = new AbpUnitOfWorkOptions { IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead };
            using (var firstRequest = units.Begin(options, requiresNew: true))
            {
                var db = await provider.GetDbContextAsync();
                Assert.True(await db.Set<FileQaCall>().AnyAsync(x => x.Id == expired));
                Assert.False(await calls.ConsumeAsync(expired, chain, now, default));
                using (var otherRequest = units.Begin(options, requiresNew: true))
                {
                    Assert.True(await calls.IssueAsync(second, other, expires, now, default));
                    await otherRequest.CompleteAsync();
                }
                Assert.True(await calls.IssueAsync(first, chain, expires, now, default));
                await firstRequest.CompleteAsync();
            }

            using var verify = units.Begin(isTransactional: true);
            var read = await provider.GetDbContextAsync();
            Assert.False(await read.Set<FileQaCall>().AnyAsync(x => x.Id == expired));
            Assert.False(await calls.IssueAsync(first, other, expires, now, default));
            Assert.False(await calls.ConsumeAsync(first, other, now, default));
            Assert.True(await calls.ConsumeAsync(first, chain, now, default));
            Assert.False(await calls.ConsumeAsync(first, chain, now, default));
            Assert.True(await calls.ConsumeAsync(second, other, now, default));
            await verify.CompleteAsync();
        });

    private static async Task RunWithDatabaseAsync(Func<IServiceProvider, Task> inspect)
    {
        await using var environment = new TestEnvironment();
        await environment.StartPostgreSqlAsync();
        await ModuleFixture.RunAsync<NexusIamIntegrationTestsModule>(async services =>
        {
            var db = services.GetRequiredService<IamDbContext>();
            await db.Database.MigrateAsync();
            await inspect(services);
        }, environment.Settings);
    }
}
