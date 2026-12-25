using Nexus.File.Errors;
using Nexus.File.Storage;
using Volo.Abp;
using Xunit;

namespace Nexus.File.Domain.Tests.Storage;

public sealed class StorageInstanceTests
{
    public StorageInstanceTests()
    {
    }

    [Fact]
    public void Reads_survive_draining_and_read_only_until_disabled()
    {
        var storage = new StorageInstance(Guid.NewGuid(), "File:DiskRoot");
        storage.RequireReadable();
        storage.ChangeStatus("Draining", false);
        storage.RequireReadable();
        storage.ChangeStatus("ReadOnly", false);
        storage.RequireReadable();
        Assert.Throws<BusinessException>(storage.RequireWritable);
        storage.ChangeStatus("Disabled", false);
        Assert.Equal(UploadErrorCodes.UploadUnavailable, Assert.Throws<BusinessException>(storage.RequireReadable).Code);
    }
}
