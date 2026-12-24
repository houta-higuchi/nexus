using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging.Abstractions;
using Nexus.Agent.TestBase.Execution;
using Nexus.Agent.TestBase.Hosting;
using Nexus.Integration.TestBase.Observability;
using Xunit;

namespace Nexus.Agent.Tests.Execution;

public sealed class ExecutionTests
{
    public ExecutionTests()
    {
    }

    [Fact]
    public async Task Parallel_tools_and_retry_do_not_add_roundsAsync()
    {
        var spans = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Nexus.Agent",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = spans.Enqueue
        };
        ActivitySource.AddActivityListener(listener);
        var measurements = new ConcurrentQueue<(string Name, long Value)>();
        using var meter = new MeterListener();
        meter.InstrumentPublished = (instrument, target) =>
        {
            if (instrument.Meter.Name == "Nexus.Agent") target.EnableMeasurementEvents(instrument);
        };
        meter.SetMeasurementEventCallback<long>((item, value, _, _) => measurements.Enqueue((item.Name, value)));
        meter.Start();

        // Both tools must reach the transport before either can complete.
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        async Task<string> InvokeAsync(string tool, string input, CancellationToken token)
        {
            if (Interlocked.Increment(ref calls) == 2) ready.SetResult();
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(3), token);
            return tool;
        }
        var agent = new KnowledgeAgent(InvokeAsync, NullLogger<KnowledgeAgent>.Instance);
        Assert.Equal("sentinel-answer", await agent.RunAsync("sentinel-question", "normal", CancellationToken.None));

        Assert.Equal(2, calls);
        Assert.Single(spans, span => span.DisplayName == "invoke_agent knowledge");
        var rounds = spans.Where(span => span.DisplayName == "decision").ToArray();
        Assert.Equal(3, rounds.Length);
        Assert.Equal(2, spans.Count(span => span.DisplayName.StartsWith("execute_tool ") && span.Parent == rounds[0]));
        var models = spans.Where(span => span.DisplayName == "chat nexus-chat").ToArray();
        Assert.Equal(4, models.Length);
        Assert.Equal([1, 2, 1], rounds.Select(round => models.Count(model => model.Parent == round)));
        Assert.Single(models, model => model.Status == ActivityStatusCode.Error && model.Parent == rounds[1]);
        Assert.Equal(3, Assert.Single(measurements, item => item.Name == "nexus.ai.agent.iterations").Value);
        Assert.Equal(4, measurements.Where(item => item.Name == "nexus.ai.model.attempts").Sum(item => item.Value));
        Assert.Equal(1, measurements.Where(item => item.Name == "nexus.ai.model.retries").Sum(item => item.Value));
        Assert.Equal(2, measurements.Where(item => item.Name == "nexus.ai.tool.calls").Sum(item => item.Value));
    }

    [Theory]
    [InlineData("normal", "success", 3)]
    [InlineData("failure", "failure", 1)]
    [InlineData("cancelled", "cancelled", 1)]
    [InlineData("limit", "limit", 2)]
    [InlineData("child", "success", 3)]
    public async Task Each_run_observes_its_entered_rounds_onceAsync(string scenario, string outcome, int rounds)
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        var response = await AgentWorkload.ReplayAsync(["--Scenario", scenario],
            configuration => receiver.Configure(configuration, "nexus-agent"));
        Assert.Equal(outcome == "success" ? "sentinel-answer" : outcome, response);

        var root = Assert.Single(receiver.Spans, s => s.Name == "invoke_agent knowledge");
        Assert.Contains(root.Attributes, a => a.Key == "nexus.ai.outcome" && a.Value.Text == outcome);
        Assert.Contains(root.Attributes, a => a.Key == "nexus.ai.iterations" && a.Value.Integer == rounds);
        Assert.Equal(rounds, receiver.Spans.Count(s => s.Name == "decision" && s.ParentSpanId == root.SpanId));
        var metric = receiver.Instruments.Last(m => m.Name == "nexus.ai.agent.iterations");
        Assert.Equal("{iteration}", metric.Unit);
        var points = metric.Histogram.Points;
        Assert.Equal(scenario == "child" ? 2 : 1, points.Count);
        Assert.All(points, point => Assert.Equal(1UL, point.Count));
        var parent = Assert.Single(points, p => p.Attributes.Any(a => a.Key == "gen_ai.agent.name" && a.Value.Text == "knowledge"));
        Assert.Equal(rounds, parent.Sum);
        Assert.Contains(parent.Attributes, a => a.Key == "nexus.ai.outcome" && a.Value.Text == outcome);
        if (scenario == "child")
        {
            var child = Assert.Single(receiver.Spans, s => s.Name == "invoke_agent reviewer");
            Assert.Equal(root.TraceId, child.TraceId);
            Assert.Equal(root.SpanId, child.ParentSpanId);
            var sample = Assert.Single(points, p => p.Attributes.Any(a => a.Key == "gen_ai.agent.name" && a.Value.Text == "reviewer"));
            Assert.Equal(1, sample.Sum);
        }
    }

    [Theory]
    [InlineData("normal", "1")]
    [InlineData("normal", "0")]
    [InlineData("unknown", "1")]
    public async Task Usage_is_independent_of_sampling_and_content_is_privateAsync(string scenario, string ratio)
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        var answer = await AgentWorkload.ReplayAsync(["--Scenario", scenario], configuration =>
        {
            receiver.Configure(configuration, "nexus-agent");
            configuration["Nexus:Observability:Tracing:SamplingRatio"] = ratio;
        });
        Assert.Equal("sentinel-answer", answer);
        Assert.All(receiver.Payloads, data => Assert.DoesNotContain("sentinel-", System.Text.Encoding.UTF8.GetString(data)));
        var log = Assert.Single(receiver.Records, r => r.Body.Text == "Agent completed {nexus.ai.outcome}");
        long Total(string metric) => receiver.Instruments.Last(m => m.Name == "nexus.ai." + metric).Sum.Points.Sum(p => p.Integer);
        Assert.Equal(4, Total("model.attempts"));
        Assert.Equal(1, Total("model.retries"));
        Assert.Equal(2, Total("tool.calls"));
        Assert.Equal(scenario == "unknown" ? 4 : 1, Total("usage.unknown"));
        if (scenario == "unknown")
            Assert.DoesNotContain(receiver.Instruments, metric => metric.Name == "nexus.ai.tokens");
        else
        {
            var tokens = receiver.Instruments.Last(m => m.Name == "nexus.ai.tokens").Sum.Points.ToDictionary(
                p => p.Attributes.Single(a => a.Key == "nexus.ai.token.type").Value.Text, p => p.Integer);
            Assert.Equal(360, tokens["input"]);
            Assert.Equal(90, tokens["output"]);
            Assert.Equal(60, tokens["cache_read"]);
        }
        if (ratio == "0")
        {
            Assert.Empty(receiver.Spans);
            return;
        }
        var root = Assert.Single(receiver.Spans, s => s.Name == "invoke_agent knowledge");
        Assert.Equal(root.TraceId, log.TraceId);
        Assert.Equal(root.SpanId, log.SpanId);
        Assert.All(receiver.Spans, span => Assert.Equal(root.TraceId, span.TraceId));
        Assert.Contains(receiver.Spans, span => span.Name == "http.server" && span.SpanId == root.ParentSpanId);
        var retrieval = Assert.Single(receiver.Spans, span => span.Name == "retrieval knowledge");
        Assert.Equal(root.SpanId, retrieval.ParentSpanId);
        Assert.Contains(retrieval.Attributes, a => a.Key == "nexus.ai.candidates" && a.Value.Integer == 5);
        var tools = receiver.Spans.Where(span => span.Name.StartsWith("execute_tool ")).ToList();
        Assert.Equal(2, tools.Count);
        foreach (var tool in tools)
        {
            var call = Assert.Single(receiver.Spans, s => s.Name == "http.client" && s.ParentSpanId == tool.SpanId);
            Assert.Single(receiver.Spans, s => s.Name == "http.server" && s.ParentSpanId == call.SpanId);
        }
        var models = receiver.Spans.Where(span => span.Name == "chat nexus-chat").ToList();
        Assert.Equal(4, models.Count);
        Assert.Single(models, span => span.Status?.Code == 2);
        foreach (var span in models)
        {
            var tags = span.Attributes.ToDictionary(a => a.Key, a => a.Value);
            Assert.Equal("chat", tags["gen_ai.operation.name"].Text);
            if (span.Status?.Code != 2)
            {
                Assert.Equal("nexus-chat-v1", tags["gen_ai.response.model"].Text);
                Assert.True(tags["gen_ai.response.time_to_first_chunk"].Number > 0);
            }
            if (scenario == "unknown" || span.Status?.Code == 2)
            {
                Assert.Equal("unknown", tags["nexus.ai.usage"].Text);
                Assert.DoesNotContain(tags.Keys, key => key.StartsWith("gen_ai.usage."));
            }
        }
    }
}
