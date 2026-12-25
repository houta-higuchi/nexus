using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Tags;
using Nexus.TestBase.Fixtures;
using Volo.Abp.ObjectMapping;
using Xunit;

namespace Nexus.File.Application.Tests.Bootstrap;

public sealed class ApplicationTests
{
    public ApplicationTests()
    {
    }

    [Theory]
    [InlineData(typeof(Archives.IArchiveRuleAppService))]
    [InlineData(typeof(Directories.IDirectoryAppService))]
    [InlineData(typeof(Storage.IStorageAppService))]
    public void Create_and_update_have_independent_contracts(Type service)
    {
        var create = service.GetMethod("CreateAsync")!.GetParameters()[0].ParameterType;
        var update = service.GetMethod("UpdateAsync")!.GetParameters()[1].ParameterType;
        Assert.NotEqual(create, update);
        if (service == typeof(Archives.IArchiveRuleAppService))
        {
            Assert.Null(create.GetProperty("Revision"));
            Assert.NotNull(update.GetProperty("Revision"));
        }
    }

    [Fact]
    public Task Application_resolves_its_mapper_without_http_or_a_database() =>
        ModuleFixture.RunAsync<NexusFileApplicationTestsModule>(services =>
        {
            var mapper = services.GetRequiredService<IObjectMapper<NexusFileApplicationModule>>();
            var category = new Tag(Guid.NewGuid(), "工单", "Category");
            var child = new TagValue(Guid.NewGuid(), category, "A/B");
            category.Update(null, false);
            var tag = mapper.Map<Tag, TagDto>(category);
            var value = mapper.Map<TagValue, TagValueDto>(child);
            Assert.Equal((category.Id, "工单", "Category", false), (tag.Id, tag.Name, tag.Type, tag.IsEnabled));
            Assert.Equal((child.Id, category.Id, "A/B", true), (value.Id, value.TagId, value.Value, value.IsEnabled));
            return Task.CompletedTask;
        });
}
