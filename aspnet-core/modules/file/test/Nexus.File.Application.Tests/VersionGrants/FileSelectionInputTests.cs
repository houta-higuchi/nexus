using Nexus.File.VersionGrants;
using Xunit;

namespace Nexus.File.Application.Tests.VersionGrants;

public sealed class FileSelectionInputTests
{
    public FileSelectionInputTests()
    {
    }

    [Fact]
    public void Launch_keeps_one_to_ten_distinct_file_version_pairs_in_first_seen_order()
    {
        var manual = Guid.NewGuid();
        static FileChoiceInput Fixed(Guid file, Guid version) =>
            new FileChoiceInput { FileId = file, VersionId = version, Selection = "fixed" };
        static FileSelectionInput Select(params FileChoiceInput[] items) =>
            new FileSelectionInput { RequestId = Guid.NewGuid(), Items = items };

        var v2 = Fixed(manual, Guid.NewGuid());
        var v3 = Fixed(manual, Guid.NewGuid());
        var other = Fixed(Guid.NewGuid(), v2.VersionId);
        Assert.Equal([v2], Select(v2, Fixed(manual, v2.VersionId)).Versions());
        FileChoiceInput[] ten = [v3, other, v2, .. Enumerable.Range(1, 7).Select(_ => Fixed(Guid.NewGuid(), Guid.NewGuid()))];
        Assert.Equal(ten, Select([v3, other, v3, .. ten.Skip(2), v2]).Versions());
        Assert.Equal(400, Assert.Throws<VersionGrantFailure>(() => Select().Versions()).Status);
        Assert.Equal(400, Assert.Throws<VersionGrantFailure>(() => Select(v2, Fixed(manual, Guid.Empty)).Versions()).Status);
        Assert.Equal(400, Assert.Throws<VersionGrantFailure>(() => Select([.. ten, Fixed(manual, Guid.NewGuid())]).Versions()).Status);
    }
}
