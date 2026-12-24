using Nexus.File.Tasks;
using Xunit;

namespace Nexus.File.Domain.Tests.Tasks;

public sealed class RetryTests
{
    public RetryTests()
    {
    }

    [Fact]
    public void Only_transient_background_failures_retry_up_to_five_times()
    {
        var archive = new FileTask(Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(new double?[] { 10, 30, 120, 600, 1800, null },
            Enumerable.Range(0, 6).Select(count => archive.RetryDelay(count, true)?.TotalSeconds));
        Assert.Null(archive.RetryDelay(0, false));
        var upload = new FileTask(Guid.NewGuid(), Guid.NewGuid(), FileTaskGroup.UploadMerge);
        Assert.Null(upload.RetryDelay(0, true));
    }
}
