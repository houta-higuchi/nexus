using System.Text.Json;
using Nexus.File.Uploads;
using Xunit;

namespace Nexus.File.Application.Tests.Uploads;

public sealed class UploadContractTests
{
    public UploadContractTests()
    {
    }

    [Fact]
    public void First_response_and_replay_expose_the_same_utc_expiry()
    {
        var saved = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMicroseconds(123456);
        var id = Guid.NewGuid();
        UploadSessionDto Session(DateTime expiry) => new(id, "Uploading", 8388608, [], expiry);
        var first = Session(saved.AddTicks(7));
        Assert.Equal(saved, first.ExpiresAt);
        Assert.Equal(DateTimeKind.Utc, first.ExpiresAt.Kind);
        Assert.Equal(JsonSerializer.Serialize(Session(saved)), JsonSerializer.Serialize(first));
    }
}
