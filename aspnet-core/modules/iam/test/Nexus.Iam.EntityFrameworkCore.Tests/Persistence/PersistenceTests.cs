using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.Applications;
using Nexus.Iam.Auditing;
using Nexus.Iam.EntityFrameworkCore.Applications;
using Nexus.Iam.EntityFrameworkCore.Auditing;
using Nexus.Iam.EntityFrameworkCore.Roles;
using Nexus.Iam.EntityFrameworkCore.Sessions;
using Nexus.Iam.EntityFrameworkCore.Users;
using Nexus.Iam.Roles;
using Nexus.Iam.Sessions;
using Nexus.Iam.TestBase.Fixtures;
using Nexus.Iam.Users;
using Xunit;

namespace Nexus.Iam.EntityFrameworkCore.Tests.Persistence;

public class PersistenceTests
{
    public PersistenceTests()
    {
    }

    [Fact]
    public void Model_matches_the_existing_migration_snapshot()
    {
        using var db = new DesignFactory().CreateDbContext([]);
        Assert.NotEmpty(db.Database.GetMigrations());
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public Task Repository_bindings_load_without_web_or_application_services() =>
        ModuleFixture.RunAsync<NexusIamEntityFrameworkCoreTestsModule>(services =>
        {
            Assert.IsType<SessionRepository>(services.GetRequiredService<ISessionRepository>());
            Assert.IsType<ApplicationRepository>(services.GetRequiredService<IApplicationRepository>());
            Assert.IsType<UserDirectoryRepository>(services.GetRequiredService<IUserDirectoryRepository>());
            Assert.IsType<RoleRepository>(services.GetRequiredService<IRoleRepository>());
            Assert.IsType<SecurityLogRepository>(services.GetRequiredService<ISecurityLogRepository>());
            return Task.CompletedTask;
        });
}
