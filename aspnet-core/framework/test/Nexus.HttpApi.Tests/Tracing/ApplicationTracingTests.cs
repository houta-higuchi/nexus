using System.Diagnostics;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexus.AspNetCore.Hosting;
using Nexus.HttpApi.Tests.Catalog;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Integration.TestBase.Observability;
using Nexus.Observability.Extensions;
using Nexus.Observability.Protocol;
using Xunit;

namespace Nexus.HttpApi.Tests.Tracing;

public sealed class ApplicationTracingTests
{
    public ApplicationTracingTests()
    {
    }

    [Fact]
    public async Task Http_and_local_calls_each_export_one_service_spanAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        await using (var environment = new TestEnvironment())
        {
            receiver.Configure(environment.Settings, "nexus-notes");
            var app = await NexusApplication.CreateAsync<NexusHttpApiTestsModule>([], environment.Settings,
                web => web.UseTestServer());
            await environment.StartHostAsync(app);
            using var client = app.GetTestClient();
            Assert.Equal(21, (await client.GetFromJsonAsync<TopicDto>("/api/app/note/21"))!.Id);
            await using var scope = app.Services.CreateAsyncScope();
            var notes = scope.ServiceProvider.GetRequiredService<INoteAppService>();
            Assert.Equal(22, (await notes.GetAsync(22)).Id);
        }

        var calls = receiver.Spans.Where(span => span.Name == "NoteAppService.GetAsync").ToArray();
        Assert.Equal(2, calls.Length);
        Assert.NotEqual(calls[0].TraceId, calls[1].TraceId);
        Assert.All(calls, span => Assert.Equal(1, span.Status.Code));
        var request = Assert.Single(receiver.Spans, s => s.Name == "http.server");
        Assert.Equal(request.SpanId, Assert.Single(calls, s => s.TraceId == request.TraceId).ParentSpanId);
    }

    [Fact]
    public async Task Async_nested_calls_preserve_duration_and_restore_the_parent_after_failureAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        await using (var environment = new TestEnvironment())
        {
            receiver.Configure(environment.Settings, "nexus-notes");
            var app = await NexusApplication.CreateAsync<NexusHttpApiTestsModule>([], environment.Settings,
                web => web.UseTestServer().ConfigureServices(services =>
                    services.ConfigureNexusTelemetry(policy => policy.AllowOperation("catalog.read"))));
            await environment.StartHostAsync(app);
            await using var scope = app.Services.CreateAsyncScope();
            var notes = scope.ServiceProvider.GetRequiredService<INoteAppService>();
            var parent = Activity.Current;
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                notes.CreateAsync(new CreateNoteInput { Quantity = 4 }));
            Assert.Equal("private-topic", error.Message);
            Assert.Same(parent, Activity.Current);
            Assert.Equal(43, (await notes.CreateAsync(new CreateNoteInput { Quantity = 43 })).Id);
            Assert.Same(parent, Activity.Current);
        }

        var traces = receiver.Spans.GroupBy(s => s.TraceId).ToArray();
        Assert.Equal(2, traces.Length);
        foreach (var trace in traces)
        {
            var outer = Assert.Single(trace, s => s.Name == "NoteAppService.CreateAsync");
            var inner = Assert.Single(trace, s => s.Name == "TopicAppService.GetAsync");
            var step = Assert.Single(trace, s => s.Name == "catalog.read");
            Assert.Equal(outer.SpanId, inner.ParentSpanId);
            Assert.Equal(inner.SpanId, step.ParentSpanId);
            Assert.True(outer.Start <= inner.Start && inner.Start <= step.Start);
            Assert.True(outer.End >= inner.End && inner.End >= step.End);
            Assert.True(step.End - step.Start >= 10_000_000);
            var success = step.Status?.Code == 1;
            foreach (var service in new[] { outer, inner })
            {
                Assert.Equal(success ? 1 : 2, service.Status?.Code);
                Assert.Equal(success ? "success" : "failure", Outcome(service));
            }
        }
        Assert.Single(receiver.Spans, s => s.Name == "catalog.read" && s.Status?.Code == 1);
    }

    [Fact]
    public async Task Concurrent_hosts_preserve_manual_steps_and_denials_when_interception_is_disabledAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        await using (var environment = new TestEnvironment())
        {
            using var enabled = await StartAsync("nexus-enabled", true);
            using var disabled = await StartAsync("nexus-disabled", false);
            await Task.WhenAll(ExerciseAsync(enabled), ExerciseAsync(disabled));

            async Task<HttpClient> StartAsync(string name, bool enabled)
            {
                receiver.Configure(environment.Settings, name);
                environment.Settings["Nexus:Observability:Tracing:ApplicationServices"] = enabled.ToString();
                var app = await NexusApplication.CreateAsync<NexusHttpApiTestsModule>([], environment.Settings,
                    web => web.UseTestServer().ConfigureServices(services =>
                        services.ConfigureNexusTelemetry(policy => policy.AllowOperation("catalog.read"))));
                await environment.StartHostAsync(app);
                return app.GetTestClient();
            }

            static async Task ExerciseAsync(HttpClient client)
            {
                client.DefaultRequestHeaders.Add("Authorization", "Test reader");
                using var denied = await client.GetAsync("/api/app/note/6");
                Assert.Equal(403, (int)denied.StatusCode);
                using var created = await client.PostAsJsonAsync("/api/app/note", new { quantity = 24 });
                created.EnsureSuccessStatusCode();
                Assert.Equal(24, (await created.Content.ReadFromJsonAsync<TopicDto>())!.Id);
            }
        }

        OtlpSpan[] Calls(string name) => receiver.Traces
            .Where(r => r.Resource.Attributes.Any(a => a.Key == "service.name" && a.Value.Text == name))
            .SelectMany(r => r.Scopes).SelectMany(s => s.Spans).ToArray();
        var on = Calls("nexus-enabled");
        var off = Calls("nexus-disabled");
        var manual = Assert.Single(off, s => s.Name == "catalog.read");
        Assert.Equal(Assert.Single(off, s => s.Name == "http.server" && s.TraceId == manual.TraceId).SpanId,
            manual.ParentSpanId);
        Assert.DoesNotContain(off, s => s.Name.Contains("AppService."));
        var refused = Assert.Single(on, s => s.Name == "NoteAppService.GetAsync");
        Assert.Equal("denied", Outcome(refused));
        Assert.NotEqual(2, refused.Status?.Code);
        var outer = Assert.Single(on, s => s.Name == "NoteAppService.CreateAsync");
        var inner = Assert.Single(on, s => s.Name == "TopicAppService.GetAsync");
        Assert.Equal(Assert.Single(on, s => s.Name == "http.server" && s.TraceId == outer.TraceId).SpanId,
            outer.ParentSpanId);
        Assert.Equal(outer.SpanId, inner.ParentSpanId);
        Assert.Equal(inner.SpanId, Assert.Single(on, s => s.Name == "catalog.read").ParentSpanId);
    }

    private static string Outcome(OtlpSpan span) =>
        Assert.Single(span.Attributes, a => a.Key == "nexus.application.outcome").Value.Text;
}
