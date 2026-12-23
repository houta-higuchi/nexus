using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Services;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.TestBase.Fixtures;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Validation;
using Xunit;

namespace Nexus.Application.Tests.Labels;

public class LabelServiceTests
{
    public LabelServiceTests()
    {
    }

    [Fact]
    public Task Each_operation_requires_authorization_even_on_direct_calls()
    {
        return ModuleFixture.RunAsync<NexusApplicationTestsModule>(async services =>
        {
            var labels = services.GetRequiredService<ILabelAppService>();
            var id = Guid.NewGuid();
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => labels.GetAsync(id));
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => labels.GetListAsync(new LabelListInput()));
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => labels.CreateAsync(new CreateLabelInput("Ink")));
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => labels.UpdateAsync(id, new RenameLabelInput("Pen")));
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => labels.DeleteAsync(id));

            Assert.False(typeof(ILabelAppService).IsAssignableFrom(typeof(LabelDirectoryAppService)));
            Assert.DoesNotContain(typeof(LabelDirectoryAppService).GetMethods(),
                method => method.Name is "CreateAsync" or "UpdateAsync" or "DeleteAsync");
        });
    }

    [Fact]
    public Task Direct_calls_validate_named_inputs_before_querying_or_writing()
    {
        return ModuleFixture.RunAsync<NexusApplicationTestsModule>(async services =>
        {
            var labels = services.GetRequiredService<ILabelAppService>();
            var directory = services.GetRequiredService<ILabelDirectoryAppService>();
            services.GetRequiredService<HashSet<NexusOperation>>().UnionWith(Enum.GetValues<NexusOperation>());
            var request = new LabelListInput { Sorting = "Name, InternalNote" };
            await Assert.ThrowsAsync<AbpValidationException>(() => directory.GetListAsync(request));
            await Assert.ThrowsAsync<AbpValidationException>(() => labels.CreateAsync(new CreateLabelInput(" ")));
            await Assert.ThrowsAsync<AbpValidationException>(() =>
                labels.UpdateAsync(Guid.NewGuid(), new RenameLabelInput(" ")));
        });
    }

    [Fact]
    public async Task Domain_writes_are_visible_through_scoped_read_only_projectionsAsync()
    {
        await using var environment = new TestEnvironment();
        await environment.StartPostgreSqlAsync();
        await ModuleFixture.RunAsync<NexusApplicationTestsModule>(async services =>
        {
            await services.GetRequiredService<LabelDbContext>().Database.EnsureCreatedAsync();
            var labels = services.GetRequiredService<ILabelAppService>();
            var directory = services.GetRequiredService<ILabelDirectoryAppService>();
            var permissions = services.GetRequiredService<HashSet<NexusOperation>>();
            permissions.UnionWith(Enum.GetValues<NexusOperation>());
            var first = await labels.CreateAsync(new CreateLabelInput(" Ink "));
            var second = await labels.CreateAsync(new CreateLabelInput("Ink"));
            var hidden = await labels.CreateAsync(new CreateLabelInput("Hidden"));
            await labels.CreateAsync(new CreateLabelInput("Pen"));
            Assert.Equal("Ink", first.Name);

            var commands = services.GetRequiredService<List<string>>();
            commands.Clear();
            var request = new LabelListInput { Prefix = "I", Sorting = "Name", PageSize = 1, Page = 2 };
            var page = await directory.GetListAsync(request);
            Assert.Equal(2, page.Total);
            Assert.Equal(new[] { first.Id, second.Id }.Max(), Assert.Single(page.Items).Id);
            Assert.Equal("Ink", (await directory.GetAsync(first.Id)).Name);
            Assert.Contains(commands, sql => sql.Contains("LIMIT") && sql.Contains("OFFSET") &&
                sql.Contains("ORDER BY") && sql.Contains("WHERE"));
            Assert.All(commands, sql =>
            {
                Assert.Contains("SELECT", sql);
                Assert.DoesNotContain("InternalNote", sql);
            });

            await Assert.ThrowsAsync<EntityNotFoundException>(() => directory.GetAsync(hidden.Id));
            Assert.Equal(3, (await directory.GetListAsync(new LabelListInput())).Total);
            permissions.Remove(NexusOperation.Update);
            await Assert.ThrowsAsync<AbpAuthorizationException>(() =>
                labels.UpdateAsync(first.Id, new RenameLabelInput("Denied")));
            Assert.Equal("Ink", (await labels.GetAsync(first.Id)).Name);
            permissions.Add(NexusOperation.Update);
            var renamed = await labels.UpdateAsync(first.Id, new RenameLabelInput(" Pen "));
            Assert.Equal("Pen", renamed.Name);
            Assert.Equal("Pen", (await directory.GetAsync(first.Id)).Name);
            await labels.DeleteAsync(first.Id);
            await Assert.ThrowsAsync<EntityNotFoundException>(() => directory.GetAsync(first.Id));
        }, environment.Settings);
    }
}
