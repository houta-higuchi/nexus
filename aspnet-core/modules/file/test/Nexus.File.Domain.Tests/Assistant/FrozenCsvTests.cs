using System.Text.Json;
using Nexus.File.Assistant;
using Xunit;

namespace Nexus.File.Domain.Tests.Assistant;

public sealed class FrozenCsvTests
{
    public FrozenCsvTests()
    {
    }

    [Fact]
    public void Only_sorted_unique_files_and_distinct_directory_hits_form_a_complete_snapshot()
    {
        var primary = Guid.NewGuid();
        var secondary = Guid.NewGuid();
        var first = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("f0000000-0000-0000-0000-000000000002");
        FrozenCsv Row(Guid file, params Guid[] directories) =>
            JsonSerializer.SerializeToElement(new { FileId = file, VersionId = Guid.NewGuid(), Directories = directories })
                .Deserialize<FrozenCsv>()!;

        Assert.True(FrozenCsv.IsComplete([]));
        Assert.True(FrozenCsv.IsComplete([Row(first, primary, secondary), Row(second, secondary)]));
        Assert.False(FrozenCsv.IsComplete([Row(second, primary), Row(first, primary)]));
        Assert.False(FrozenCsv.IsComplete([Row(first, primary), Row(first, secondary)]));
        Assert.False(FrozenCsv.IsComplete([Row(first, primary, primary)]));
        Assert.False(FrozenCsv.IsComplete([Row(first)]));
        Assert.False(FrozenCsv.IsComplete([Row(Guid.Empty, primary)]));
    }
}
