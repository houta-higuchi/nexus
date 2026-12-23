using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Nexus.TestBase.Fixtures;
using Xunit;

namespace Nexus.BackgroundWorkers.Tests.Scheduling;

public class PeriodicWorkerTests
{
    public PeriodicWorkerTests()
    {
    }

    [Fact]
    public async Task Starts_immediately_and_creates_a_fresh_scope_each_dayAsync()
    {
        var clock = new FakeTimeProvider();
        await ModuleFixture.RunAsync<NexusBackgroundWorkersTestsModule>(async services =>
        {
            var worker = Assert.Single(services.GetServices<IHostedService>());
            var runs = services.GetRequiredService<JobRuns>();
            await worker.StartAsync(default);
            var first = await runs.NextAsync();
            Assert.Equal(clock.GetUtcNow(), first.Start);
            Assert.Null(first.Unit);
            first.Finish.SetResult();
            await first.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(10));

            clock.Advance(TimeSpan.FromDays(1));
            var second = await runs.NextAsync();
            Assert.NotSame(first, second);
            Assert.Equal(first.Start.AddDays(1), second.Start);
            second.Finish.SetResult();
            await worker.StopAsync(default);
        }, clock: clock);
    }

    [Fact]
    public async Task A_failed_run_releases_its_scope_before_a_pending_tick_then_stop_cancels_the_next_runAsync()
    {
        var clock = new FakeTimeProvider();
        await ModuleFixture.RunAsync<NexusBackgroundWorkersTestsModule>(async services =>
        {
            var worker = Assert.Single(services.GetServices<IHostedService>());
            var runs = services.GetRequiredService<JobRuns>();
            await worker.StartAsync(default);
            var first = await runs.NextAsync();
            clock.Advance(TimeSpan.FromDays(1));
            first.Finish.SetException(new InvalidOperationException("secret-canary"));

            var next = await runs.NextAsync();
            Assert.True(first.Disposed.Task.IsCompletedSuccessfully);
            await worker.StopAsync(default).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(next.Disposed.Task.IsCompletedSuccessfully);
            var error = Assert.Single(services.GetFakeLogCollector().GetSnapshot(), log => log.Level == LogLevel.Error);
            Assert.Contains(nameof(ProbeJob), error.Message);
            Assert.DoesNotContain("secret-canary", error.Message);
            Assert.Null(error.Exception);
        }, clock: clock);
    }

    [Fact]
    public async Task Configured_worker_opens_an_independent_transaction_every_hourAsync()
    {
        var clock = new FakeTimeProvider();
        using var settings = new ConfigurationManager();
        settings["Nexus:BackgroundWorkers:ProbeJob:Period"] = "01:00:00";
        settings["Nexus:BackgroundWorkers:ProbeJob:UseTransactionalUnitOfWork"] = "true";
        await ModuleFixture.RunAsync<NexusBackgroundWorkersTestsModule>(async services =>
        {
            var worker = Assert.Single(services.GetServices<IHostedService>());
            var runs = services.GetRequiredService<JobRuns>();
            await worker.StartAsync(default);
            var failed = await runs.NextAsync();
            Assert.NotNull(failed.Unit);
            Assert.True(failed.Unit.Options.IsTransactional);
            failed.Finish.SetException(new InvalidOperationException());
            await failed.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(failed.Unit.IsCompleted);

            clock.Advance(TimeSpan.FromHours(1));
            var next = await runs.NextAsync();
            Assert.NotNull(next.Unit);
            Assert.NotEqual(failed.Unit.Id, next.Unit.Id);
            next.Finish.SetResult();
            await next.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(next.Unit.IsCompleted);
            await worker.StopAsync(default);
        }, settings, clock);
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("00:00:00.0001")]
    [InlineData("50.00:00:00")]
    public async Task Invalid_period_is_rejected_at_startupAsync(string period)
    {
        using var settings = new ConfigurationManager();
        const string key = "Nexus:BackgroundWorkers:ProbeJob:Period";
        settings[key] = period;

        await ModuleFixture.RunAsync<NexusBackgroundWorkersTestsModule>(services =>
        {
            var validator = services.GetRequiredService<IStartupValidator>();
            var error = Assert.Throws<OptionsValidationException>(validator.Validate);
            Assert.Contains(key, error.Message);
            return Task.CompletedTask;
        }, settings);
    }
}
