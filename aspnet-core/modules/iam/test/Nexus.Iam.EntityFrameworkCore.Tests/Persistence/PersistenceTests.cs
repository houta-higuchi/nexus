using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Nexus.Iam.Applications;
using Nexus.Iam.Auditing;
using Nexus.Iam.EntityFrameworkCore.Applications;
using Nexus.Iam.EntityFrameworkCore.Auditing;
using Nexus.Iam.EntityFrameworkCore.Roles;
using Nexus.Iam.EntityFrameworkCore.Sessions;
using Nexus.Iam.EntityFrameworkCore.Users;
using Nexus.Iam.Roles;
using Nexus.Iam.Sessions;
using Nexus.Iam.Users;
using Nexus.TestBase.Fixtures;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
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
        using var db = new IamDbContextFactory().CreateDbContext([]);
        Assert.NotEmpty(db.Database.GetMigrations());
        Assert.False(db.Database.HasPendingModelChanges());

        var application = db.Model.FindEntityType(typeof(BusinessApplication))!;
        Assert.Equal(["Enabled", "Home", "Icon", "Name"],
            application.GetProperties().Where(p => p.IsConcurrencyToken).Select(p => p.Name).Order());
        var session = db.Model.FindEntityType(typeof(UnifiedSession))!;
        Assert.Contains(session.GetIndexes(),
            index => index.Properties.Select(p => p.Name).SequenceEqual(["UserId", "EndedAt"]));
    }

    [Fact]
    public Task Offline_factory_and_runtime_select_the_same_provider_model_and_query_behavior() =>
        ModuleFixture.RunAsync<NexusIamEntityFrameworkCoreTestsModule>(services =>
        {
            using var offline = new IamDbContextFactory().CreateDbContext([]);
            var runtime = services.GetRequiredService<IamDbContext>();
            Assert.Equal(runtime.Database.ProviderName, offline.Database.ProviderName);
            Assert.Equal(runtime.Database.GenerateCreateScript(), offline.Database.GenerateCreateScript());
            Assert.Equal(runtime.Database.GetMigrations(), offline.Database.GetMigrations());
            Assert.Equal(RelationalOptionsExtension.Extract(runtime.GetService<IDbContextOptions>()).QuerySplittingBehavior,
                RelationalOptionsExtension.Extract(offline.GetService<IDbContextOptions>()).QuerySplittingBehavior);
            return Task.CompletedTask;
        });

    [Fact]
    public Task Iam_configures_its_own_contexts_without_choosing_a_provider_for_unrelated_modules() =>
        ModuleFixture.RunAsync<NexusIamEntityFrameworkCoreTestsModule>(services =>
        {
            Assert.False(services.GetRequiredService<IOptions<AbpDbContextOptions>>().Value.IsConfiguredDefault());
            Assert.True(services.GetRequiredService<IamDbContext>().Database.IsNpgsql());
            Assert.True(services.GetRequiredService<IdentityDbContext>().Database.IsNpgsql());
            Assert.True(services.GetRequiredService<OpenIddictDbContext>().Database.IsNpgsql());
            Assert.True(services.GetRequiredService<PermissionManagementDbContext>().Database.IsNpgsql());
            return Task.CompletedTask;
        });

    [Fact]
    public Task Imported_identity_and_permission_entities_keep_their_query_filters() =>
        ModuleFixture.RunAsync<NexusIamEntityFrameworkCoreTestsModule>(services =>
        {
            var filters = services.GetRequiredService<IDataFilter>();
            Assert.True(filters.IsEnabled<ISoftDelete>());
            Assert.True(filters.IsEnabled<IMultiTenant>());
            var identity = services.GetRequiredService<IdentityDbContext>();
            Assert.NotEmpty(identity.Model.FindEntityType(typeof(IdentityUser))!.GetDeclaredQueryFilters());

            var iam = services.GetRequiredService<IamDbContext>();
            foreach (var entity in new[] { typeof(IdentityUser), typeof(IdentityRole), typeof(IdentityUserRole),
                         typeof(IdentitySecurityLog), typeof(PermissionGrant) })
            {
                Assert.NotEmpty(iam.Model.FindEntityType(entity)!.GetDeclaredQueryFilters());
            }
            return Task.CompletedTask;
        });

    [Fact]
    public Task Repository_bindings_load_without_web_or_application_services() =>
        ModuleFixture.RunAsync<NexusIamEntityFrameworkCoreTestsModule>(services =>
        {
            Assert.IsType<EfCoreSessionRepository>(services.GetRequiredService<ISessionRepository>());
            Assert.IsType<EfCoreApplicationRepository>(services.GetRequiredService<IApplicationRepository>());
            Assert.IsType<EfCoreUserDirectoryRepository>(services.GetRequiredService<IUserDirectoryRepository>());
            Assert.IsType<EfCoreRoleRepository>(services.GetRequiredService<IRoleRepository>());
            Assert.IsType<EfCoreSecurityLogRepository>(services.GetRequiredService<ISecurityLogRepository>());
            return Task.CompletedTask;
        });
}
