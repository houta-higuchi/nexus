using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.TestBase.Fixtures;
using Nexus.TestBase.Timing;
using Xunit;

namespace Nexus.TestBase.Tests.Fixtures;

public sealed class ModuleFixtureTests
{
    public ModuleFixtureTests()
    {
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedOrCancelledCallbackReleasesScopeBeforeShutdownAsync(bool cancel)
    {
        List<string>? events = null;
        Exception error = cancel ? new OperationCanceledException() : new InvalidOperationException();
        var thrown = await Assert.ThrowsAsync(error.GetType(), () =>
            ModuleFixture.RunAsync<NexusTestBaseTestsModule>(services =>
            {
                events = services.GetRequiredService<List<string>>();
                services.GetRequiredService<NexusTestBaseTestsModule.Lease>();
                throw error;
            }));
        Assert.Same(error, thrown);
        Assert.Equal(["released", "shutdown"], events);
    }

    [Fact]
    public async Task RunsCannotChangeEachOthersConfigurationAsync()
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection().Build();
        settings["Site:Name"] = "sample";
        await ModuleFixture.RunAsync<NexusTestBaseTestsModule>(services =>
        {
            services.GetRequiredService<IConfiguration>()["Site:Name"] = "changed";
            return Task.CompletedTask;
        }, settings);

        await ModuleFixture.RunAsync<NexusTestBaseTestsModule>(services =>
        {
            Assert.Equal("sample", services.GetRequiredService<IConfiguration>()["Site:Name"]);
            return Task.CompletedTask;
        }, settings);
    }

    [Fact]
    public async Task EachModuleCanAdvanceAnIndependentClockAsync()
    {
        var clock = new TestClock(DateTimeOffset.UnixEpoch);
        await ModuleFixture.RunAsync<NexusTestBaseTestsModule>(services =>
        {
            var time = services.GetRequiredService<TimeProvider>();
            Assert.Equal(DateTimeOffset.UnixEpoch, time.GetUtcNow());
            clock.Elapsed = TimeSpan.FromSeconds(1);
            Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1), time.GetUtcNow());
            return Task.CompletedTask;
        }, clock: clock);
        await ModuleFixture.RunAsync<NexusTestBaseTestsModule>(services =>
        {
            Assert.Same(TimeProvider.System, services.GetRequiredService<TimeProvider>());
            return Task.CompletedTask;
        });
    }
}
