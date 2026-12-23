using Microsoft.Extensions.Logging;
using Nexus.TestBase.Logging;
using Xunit;

namespace Nexus.TestBase.Tests.Logging;

public sealed class CapturedLogsTests
{
    public CapturedLogsTests()
    {
    }

    [Fact]
    public void Captures_scopes_exceptions_and_typed_fields()
    {
        using var logs = new CapturedLogs();
        var logger = logs.CreateLogger("test");
        using (logger.BeginScope("Scope {Id}", 3))
            logger.LogWarning(new InvalidOperationException("problem"), "Status {Code}", 503);
        Assert.Contains("Scope 3", logs.Messages);
        Assert.Contains(logs.Messages, line => line.Contains("Status 503") && line.Contains("problem"));
        var fields = Assert.Single(logs.Records);
        Assert.Equal(503, fields.ToDictionary()["Code"]);
    }
}
