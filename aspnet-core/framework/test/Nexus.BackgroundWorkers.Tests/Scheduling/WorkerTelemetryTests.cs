using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using Nexus.Integration.TestBase.Observability;
using Nexus.Observability.Extensions;
using Nexus.TestBase.Fixtures;
using Xunit;

namespace Nexus.BackgroundWorkers.Tests.Scheduling;

[CollectionDefinition("Worker telemetry", DisableParallelization = true)]
[Collection("Worker telemetry")]
public sealed class WorkerTelemetryTests
{
    public WorkerTelemetryTests()
    {
    }

    [Fact]
    public async Task Disabling_job_tracing_keeps_metrics_in_the_owning_hostAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        var console = Host.CreateApplicationBuilder();
        receiver.Configure(console.Configuration, "nexus-console");
        console.Services.AddNexusObservability(console.Configuration);
        using var host = console.Build();
        await host.StartAsync();
        using var settings = new ConfigurationManager();
        receiver.Configure(settings, "nexus-worker");
        settings["Nexus:Observability:Tracing:BackgroundWorkers"] = "false";
        await ModuleFixture.RunAsync<NexusBackgroundWorkersTestsModule>(async services =>
        {
            var hosted = services.GetServices<IHostedService>().ToArray();
            foreach (var service in hosted) await service.StartAsync(default);
            try
            {
                var run = await services.GetRequiredService<JobRuns>().NextAsync();
                run.Finish.SetResult();
                await receiver.WaitAsync(() => receiver.Spans.Any(s => s.Name == "test.dispose") &&
                    receiver.Instruments.Any(m => m.Name == "nexus.job.executions"));
            }
            finally
            {
                foreach (var service in hosted.Reverse()) await service.StopAsync(default);
            }
        }, settings);
        await host.StopAsync();
        Assert.DoesNotContain(receiver.Spans, s => s.Name == "worker.run");
        Assert.True(Assert.Single(receiver.Spans, s => s.Name == "test.dispose").ParentSpanId.IsEmpty);
        Assert.Equal(0, Assert.Single(receiver.Instruments.Last(m => m.Name == "nexus.job.last_result").Gauge.Points).Integer);
        var resources = receiver.Metrics.Where(r => r.Scopes.SelectMany(s => s.Metrics)
            .Any(m => m.Name == "nexus.job.executions"));
        Assert.All(resources, r => Assert.Contains(r.Resource.Attributes, a =>
            a.Key == "service.name" && a.Value.Text == "nexus-worker"));
    }

    [Fact]
    public async Task Each_run_includes_scope_disposal_and_counts_stopping_separatelyAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        using var settings = new ConfigurationManager();
        receiver.Configure(settings, "nexus-worker");
        settings["Nexus:BackgroundWorkers:ProbeJob:UseTransactionalUnitOfWork"] = "true";
        var clock = new FakeTimeProvider();
        await ModuleFixture.RunAsync<NexusBackgroundWorkersTestsModule>(async services =>
        {
            var hosted = services.GetServices<IHostedService>().ToArray();
            var runs = services.GetRequiredService<JobRuns>();
            using var ambient = new Activity("ambient").Start();
            foreach (var service in hosted) await service.StartAsync(default);
            try
            {
                var first = await runs.NextAsync();
                clock.Advance(TimeSpan.FromSeconds(2));
                first.Finish.SetResult();
                await first.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.True(first.Unit!.IsCompleted);
                await receiver.WaitAsync(() => receiver.Spans.Any(s => s.Name == "worker.run"));

                clock.Advance(TimeSpan.FromDays(1));
                var failed = await runs.NextAsync();
                clock.Advance(TimeSpan.FromDays(1));
                failed.Finish.SetException(new InvalidOperationException("secret-message"));
                var last = await runs.NextAsync();
                Assert.True(failed.Disposed.Task.IsCompletedSuccessfully);
                Assert.False(failed.Unit!.IsCompleted);
                Assert.NotEqual(failed.Unit.Id, last.Unit!.Id);
                await receiver.WaitAsync(() => receiver.Instruments.Any(m => m.Name == "process.cpu.utilization"));
            }
            finally
            {
                foreach (var service in hosted.Reverse()) await service.StopAsync(default);
            }
            await receiver.WaitAsync(() => receiver.Spans.Count(s => s.Name == "worker.run") == 3 &&
                receiver.Instruments.Any(m => m.Name == "nexus.job.executions" && m.Sum.Points.Count == 3));
        }, settings, clock);

        var roots = receiver.Spans.Where(s => s.Name == "worker.run").ToArray();
        Assert.Equal(3, roots.Select(s => s.TraceId).Distinct().Count());
        Assert.Equal(new[] { "success", "failure", "cancelled" },
            roots.Select(s => s.Attributes.Single(a => a.Key == "nexus.job.result").Value.Text));
        Assert.Equal(2, roots[1].Status.Code);
        Assert.NotEqual(2, roots[2].Status?.Code);
        foreach (var root in roots)
        {
            Assert.True(root.ParentSpanId.IsEmpty);
            Assert.Equal("ProbeJob", root.Attributes.Single(a => a.Key == "nexus.job.name").Value.Text);
            var release = Assert.Single(receiver.Spans, s => s.Name == "test.dispose" && s.ParentSpanId == root.SpanId);
            Assert.InRange(release.End, root.Start, root.End);
        }
        var counts = receiver.Instruments.Last(m => m.Name == "nexus.job.executions").Sum.Points;
        Assert.Equal(3, counts.Count);
        Assert.All(counts, point =>
        {
            Assert.Equal(1, point.Integer);
            Assert.Equal(2, point.Attributes.Count);
            Assert.Equal("ProbeJob", point.Attributes.Single(a => a.Key == "nexus.job.name").Value.Text);
        });
        var duration = receiver.Instruments.Last(m => m.Name == "nexus.job.duration").Histogram.Points;
        Assert.Equal(2, duration.Single(p => p.Attributes.Any(a => a.Value.Text == "success")).Sum);
        var lastRun = receiver.Instruments.Last(m => m.Name == "nexus.job.last_execution").Gauge.Points;
        Assert.Equal(clock.GetUtcNow().ToUnixTimeSeconds(), Assert.Single(lastRun).Integer);
        var result = receiver.Instruments.Last(m => m.Name == "nexus.job.last_result").Gauge.Points;
        Assert.Equal(2, Assert.Single(result).Integer);
        Assert.Equal(3, receiver.Records.Count(r => r.Body.Text == "Periodic job {Job} completed with {Result}"));
        var failure = Assert.Single(receiver.Records, r => r.Body.Text == "Periodic job {Job} failed with {ErrorType}");
        Assert.Equal(roots[1].SpanId, failure.SpanId);
        Assert.Equal("InvalidOperationException", failure.Attributes.Single(a => a.Key == "ErrorType").Value.Text);
        Assert.All(receiver.Payloads, bytes => Assert.DoesNotContain("secret-message", System.Text.Encoding.UTF8.GetString(bytes)));
        await OtlpReplay.SendAsync(receiver, "worker");
    }
}
