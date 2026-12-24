using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nexus.Integration.TestBase.Observability;
using Nexus.Observability.Extensions;
using Xunit;

namespace Nexus.Observability.Tests.Export;

public sealed class ExportTests
{
    public ExportTests()
    {
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Native_signals_share_identity_and_export_only_approved_fieldsAsync(bool grpc)
    {
        await using var receiver = await OtlpReceiver.StartAsync(grpc);
        var builder = Host.CreateApplicationBuilder();
        receiver.Configure(builder.Configuration, "nexus-worker");
        builder.Services.ConfigureNexusTelemetry(policy =>
        {
            policy.AllowOperation("sample.process");
            policy.AllowLog("Processed {result}");
            policy.AllowMetric("nexus.sample.processed", "", ["result"]);
            policy.AllowAttribute("result", value => value is "success" or "failure");
        });
        builder.Services.AddNexusObservability(builder.Configuration, "Testing");
        builder.Services.AddNexusObservability(builder.Configuration, "Ignored");
        using (var host = builder.Build())
        {
            await host.StartAsync();
            using var source = new ActivitySource("Nexus.Sample", "secret-version");
            using var meter = new Meter("Nexus.Sample", "secret-meter");
            using (var activity = source.StartActivity("sample.process"))
            {
                Assert.NotNull(activity);
                activity.SetTag("result", "success").SetTag("password", "secret-password");
                activity.AddEvent(new ActivityEvent("secret-event"));
                activity.SetStatus(ActivityStatusCode.Error, "secret-status");
                var counter = meter.CreateCounter<long>("nexus.sample.processed", description: "secret-description");
                for (var n = 0; n < 100; n++)
                    counter.Add(1, new("result", "success"), new("user.id", "secret-label" + n));
                meter.CreateCounter<long>("secret-name").Add(1);
                var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Nexus.Sample");
                logger.LogInformation("Processed {result}", "success");
                logger.LogWarning(new Exception("secret-exception"), "secret-body {Password}", "secret-parameter");
            }
            using (source.StartActivity("secret-operation")) { }
            await receiver.WaitAsync(() => receiver.Spans.Any() && receiver.Records.Any() && receiver.Instruments.Any());
            await host.StopAsync();
        }
        var span = Assert.Single(receiver.Spans, s => s.Name == "sample.process");
        Assert.Contains(span.Attributes, a => a.Key == "result" && a.Value.Text == "success");
        var record = Assert.Single(receiver.Records, l => l.Body.Text == "Processed {result}");
        Assert.Equal(span.TraceId, record.TraceId);
        Assert.Equal(span.SpanId, record.SpanId);
        Assert.Contains(record.Attributes, a => a.Key == "result" && a.Value.Text == "success");
        var metric = receiver.Instruments.Last(m => m.Name == "nexus.sample.processed");
        var point = Assert.Single(metric.Sum.Points);
        Assert.Equal(100, point.Integer);
        Assert.Equal("result", Assert.Single(point.Attributes).Key);
        var resources = receiver.Traces.Select(r => r.Resource).Concat(receiver.Metrics.Select(r => r.Resource))
            .Concat(receiver.Logs.Select(r => r.Resource)).Select(r => r.Attributes.ToDictionary(a => a.Key, a => a.Value.Text));
        Assert.All(resources, attributes =>
        {
            Assert.Equal("nexus", attributes["service.namespace"]);
            Assert.Equal("nexus-worker", attributes["service.name"]);
            Assert.Equal("Testing", attributes["deployment.environment.name"]);
            Assert.NotEmpty(attributes["service.version"]);
            Assert.True(Guid.TryParse(attributes["service.instance.id"], out _));
        });
        Assert.Single(resources.Select(r => r["service.instance.id"]).Distinct());
        Assert.All(receiver.Payloads, bytes => Assert.DoesNotContain("secret-", Encoding.UTF8.GetString(bytes)));
    }

    [Theory]
    [InlineData("Tracing:Enabled", "false", false, true, true)]
    [InlineData("Tracing:SamplingRatio", "0", false, true, true)]
    [InlineData("Metrics:Enabled", "false", true, false, true)]
    [InlineData("Logging:Enabled", "false", true, true, false)]
    [InlineData("Logging:MinimumLevel", "Warning", true, true, false)]
    public async Task Signals_can_be_controlled_independentlyAsync(string key, string value,
        bool traces, bool metrics, bool logs)
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        var builder = Host.CreateApplicationBuilder();
        receiver.Configure(builder.Configuration, "nexus-worker");
        builder.Configuration["Nexus:Observability:" + key] = value;
        builder.Services.AddNexusObservability(builder.Configuration);
        builder.Services.ConfigureNexusTelemetry(policy =>
        {
            policy.AllowOperation("sample.process");
            policy.AllowLog("Completed");
            policy.AllowMetric("nexus.sample.processed", "", []);
        });
        using var meter = new Meter("Nexus.Sample");
        using var source = new ActivitySource("Nexus.Sample");
        using (var host = builder.Build())
        {
            await host.StartAsync();
            using (source.StartActivity("sample.process"))
            {
                meter.CreateCounter<int>("nexus.sample.processed").Add(1);
                host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Nexus.Sample").LogInformation("Completed");
            }
            await host.StopAsync();
        }
        Assert.Equal(traces, receiver.Spans.Any());
        Assert.Equal(metrics, receiver.Instruments.Any());
        Assert.Equal(logs, receiver.Records.Any());
    }

    [Fact]
    public async Task No_opt_in_preserves_console_output_without_contacting_the_receiverAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["Nexus:Observability:Otlp:Endpoint"] = receiver.Endpoint;
        builder.Services.AddNexusObservability(builder.Configuration);
        var previous = Console.Out;
        using var output = new StringWriter();
        try
        {
            Console.SetOut(output);
            using var host = builder.Build();
            await host.StartAsync();
            host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Nexus.Sample").LogWarning("Offline warning");
            await host.StopAsync();
        }
        finally
        {
            Console.SetOut(previous);
        }
        Assert.Contains("Offline warning", output.ToString());
        Assert.Empty(receiver.Payloads);
    }
}
