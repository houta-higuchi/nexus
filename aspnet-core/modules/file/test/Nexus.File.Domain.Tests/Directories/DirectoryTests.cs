using Nexus.File.Directories;
using Nexus.File.Files;
using Volo.Abp;
using Xunit;

namespace Nexus.File.Domain.Tests.Directories;

public sealed class DirectoryTests
{
    public DirectoryTests()
    {
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Names_are_exact_within_the_same_parent_only(bool root)
    {
        Guid? parent = root ? null : Guid.NewGuid();
        var directory = new VirtualDirectory(Guid.NewGuid(), parent, "ABC");
        directory.RequireAvailable(new VirtualDirectory(Guid.NewGuid(), parent, "abc"));
        directory.RequireAvailable(new VirtualDirectory(Guid.NewGuid(), Guid.NewGuid(), "ABC"));
        directory.RequireAvailable(directory);
        Assert.Throws<BusinessException>(() =>
            directory.RequireAvailable(new VirtualDirectory(Guid.NewGuid(), parent, "ABC")));

        var first = new StoredFile(Guid.NewGuid(), "ABC", null, "{}", Guid.NewGuid());
        var other = new StoredFile(Guid.NewGuid(), "ABC", null, "{}", Guid.NewGuid());
        Assert.Equal(first.Name, other.Name);
        Assert.NotEqual(first.Id, other.Id);
    }

    [Fact]
    public void Moving_to_self_or_below_a_descendant_preserves_the_original_location()
    {
        var folder = new VirtualDirectory(Guid.NewGuid(), null, "Reports");
        var child = Guid.NewGuid();
        Assert.Throws<BusinessException>(() => folder.Relocate([folder.Id], "bad"));
        Assert.Throws<BusinessException>(() => folder.Relocate([folder.Id, child], "bad"));
        Assert.Null(folder.ParentId);
        Assert.Equal("Reports", folder.Name);
        folder.Relocate([child], "ok");
        Assert.Equal(child, folder.ParentId);
    }
}
