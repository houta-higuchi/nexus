using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.TestBase.Logging;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class StatisticsBrowserTests
{
    public StatisticsBrowserTests()
    {
    }

    [AiBrowserFact]
    public async Task Statistics_pin_versions_across_pages_and_recheck_every_input_before_deliveryAsync()
    {
        await using var site = new AiBrowserFixture("Assistant", "Statistics");
        await site.StartStatisticsAsync();
        await using var context = await site.NewContextAsync();
        var page = await site.LoginAsync(context, "alice");
        using var log = new CapturedLogs();
        site.CaptureFileAudit(log);

        var first = await site.TemperatureAsync(page, site.PublishTemperatureAsync);
        Assert.Equal(2, first.GetProperty("overallExceeded").GetInt32());
        var snapshot = site.AssertComplete(first, updated: false);
        await site.VerifyStatisticsAuditAsync(log);
        var next = await site.TemperatureAsync(page);
        Assert.Equal(3, next.GetProperty("overallExceeded").GetInt32());
        Assert.NotEqual(snapshot, site.AssertComplete(next, updated: true));
        Assert.True(next.GetProperty("cutoff").GetInt64() > first.GetProperty("cutoff").GetInt64());

        await CheckDenialsAsync(site, page, log);
        await CheckPartialAndExpiryAsync(site, page);
        await site.RevokeStatisticsUserAsync();
        var arrivals = site.Count(AiBrowserFixture.TemperaturePath);
        Assert.True(arrivals > 0);
        await site.TemperatureAsync(page, expected: 403);
        Assert.Equal(arrivals, site.Count(AiBrowserFixture.TemperaturePath));
        await site.AssertStatisticsDirectDeniedAsync();
    }

    private static async Task CheckDenialsAsync(AiBrowserFixture site, IPage page, CapturedLogs log)
    {
        await site.TemperatureAsync(page, expected: 400, body: """{"rule":"custom"}""");
        site.AssertStatisticsReads(pages: 0, inputs: 0);
        await using var other = await site.NewContextAsync();
        var bob = await site.LoginAsync(other, "bob");
        await site.TemperatureAsync(bob, expected: 404);
        site.AssertStatisticsReads(pages: 0, inputs: 0);

        await site.TemperatureAsync(page, site.RevokeStatisticsMachineAsync, "issued", 403);
        site.AssertStatisticsReads(pages: 0, inputs: 0);
        await site.VerifyStatisticsAuditAsync(log, denied: true);
        await site.RestoreStatisticsMachineAsync();

        await site.TemperatureAsync(page, site.RevokeFirstInputAsync, "input", 404);
        site.AssertStatisticsReads(pages: 1, inputs: 1);
        site.RestoreFirstInput();
        await site.TemperatureAsync(page, site.RevokeFirstInputAsync, "deliver", 404);
        site.AssertStatisticsReads(pages: 2, inputs: 2);
        site.RestoreFirstInput();

        await site.TemperatureAsync(page, site.DisableStatisticsExecutorAsync, "deliver", 503);
        site.AssertStatisticsReads(pages: 2, inputs: 2);
        site.RestoreStatisticsExecutor();
    }

    private static async Task CheckPartialAndExpiryAsync(AiBrowserFixture site, IPage page)
    {
        var missing = await site.TemperatureAsync(page, fault: "missing");
        AssertPartial(missing, "incomplete-manifest", new { matched = 2, duplicates = 1,
            total = 2, unique = 1, success = 1, failed = 0, excluded = 0, missing = 1, ratio = 0.5 });
        site.AssertStatisticsReads(pages: 2, inputs: 1);
        await site.PublishMissingMeasurementAsync();
        var failed = await site.TemperatureAsync(page);
        AssertPartial(failed, "missing-input", new { matched = 3, duplicates = 1,
            total = 2, unique = 2, success = 1, failed = 1, excluded = 0, missing = 0, ratio = 0.5 });
        Assert.Equal("failed", failed.GetProperty("inputs")[1].GetProperty("status").GetString());
        await site.TemperatureAsync(page, site.ExpireSnapshotAsync, "input", 409);
        site.AssertStatisticsReads(pages: 1, inputs: 1);
    }

    private static void AssertPartial(JsonElement result, string reason, object coverage)
    {
        Assert.Equal("partial", result.GetProperty("status").GetString());
        Assert.Equal(reason, result.GetProperty("reason").GetString());
        Assert.False(result.TryGetProperty("overallExceeded", out _));
        Assert.Equal(1, result.GetProperty("observedExceeded").GetInt32());
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(coverage), result.GetProperty("coverage")), result.GetProperty("coverage").ToString());
    }
}
