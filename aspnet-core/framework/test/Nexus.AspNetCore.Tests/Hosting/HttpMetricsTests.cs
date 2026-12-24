using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Nexus.AspNetCore.Hosting;
using Nexus.HttpClients.Requests;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Integration.TestBase.Observability;
using Nexus.Observability.Protocol;
using Volo.Abp.Security.Claims;
using Xunit;

namespace Nexus.AspNetCore.Tests.Hosting;

public sealed class HttpMetricsTests
{
    public HttpMetricsTests()
    {
    }

    [Theory]
    [InlineData("1", 1000)]
    [InlineData("0", 0)]
    public async Task Replicas_keep_all_requests_and_the_same_buckets_when_sampling_changesAsync(
        string sampling, int expectedSpans)
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        await using (var fixture = new TestEnvironment())
        {
            receiver.Configure(fixture.Settings, "nexus-iam-api");
            fixture.Settings["Nexus:Observability:Tracing:SamplingRatio"] = sampling;
            fixture.Settings["Nexus:Observability:Logging:Enabled"] = "false";
            fixture.Settings["Logging:LogLevel:Default"] = "Warning";
            await ReplayAsync(980, 20, 200);
            await ReplayAsync(20, 800, 503);

            async Task ReplayAsync(int count, int milliseconds, int status)
            {
                var clock = new RequestClock();
                var app = await NexusApplication.CreateAsync<NexusAspNetCoreTestsModule>([], fixture.Settings,
                    web => web.UseTestServer().ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
                app.MapGet("/users/{id}", () =>
                {
                    clock.Advance(milliseconds);
                    return Results.StatusCode(status);
                });
                await fixture.StartHostAsync(app);
                using var client = app.GetTestClient();
                for (var i = 0; i < count; ++i)
                {
                    using var response = await client.GetAsync($"/users/{i}");
                    Assert.Equal(status, (int)response.StatusCode);
                }
            }
        }

        var replicas = receiver.Metrics.GroupBy(r => Tag(r.Resource.Attributes, "service.instance.id"))
            .Select(group => group.SelectMany(r => r.Scopes).SelectMany(s => s.Metrics).ToArray()).ToArray();
        Assert.Equal(2, replicas.Length);
        var counts = new Dictionary<string, long>();
        var totalSeconds = 0d;
        foreach (var metrics in replicas)
        {
            var requests = metrics.Last(m => m.Name == "nexus.http.server.requests");
            var count = Assert.Single(requests.Sum.Points);
            Assert.Equal("/users/{id}", Tag(count.Attributes, "http.route"));
            counts.Add(Tag(count.Attributes, "nexus.http.result"), count.Integer);
            var duration = metrics.Last(m => m.Name == "http.server.request.duration");
            Assert.Equal("s", duration.Unit);
            var point = Assert.Single(duration.Histogram.Points);
            Assert.Equal(count.Attributes, point.Attributes);
            Assert.Equal((ulong)count.Integer, point.Count);
            Assert.Equal(new double[] { .005, .01, .025, .05, .1, .25, .5, 1, 2, 5, 10, 30, 60 }, point.Bounds);
            totalSeconds += point.Sum;
            Assert.Equal(point.Count, point.BucketCounts[count.Integer == 980 ? 2 : 7]);
        }
        Assert.Equal(35.6, totalSeconds, 8);
        Assert.Equal(1000, counts.Values.Sum());
        Assert.Equal(.02, (double)counts["error"] / counts.Values.Sum());
        Assert.Equal(expectedSpans, receiver.Spans.Count(s => s.Name == "http.server"));
        await OtlpReplay.SendAsync(receiver, $"replicas-{sampling}");
    }

    [Fact]
    public async Task Sites_count_each_outcome_once_without_mixing_dependencies_or_identity_valuesAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        using var files = new PhysicalFileProvider(AppContext.BaseDirectory);
        await using (var fixture = new TestEnvironment())
        {
            foreach (var site in new[] { "nexus-iam-gateway", "nexus-file-gateway" })
                await SendGatewayRequestsAsync(receiver, fixture, files, site);
            await SendApiRequestsAsync(receiver, fixture);
        }

        Assert.All(receiver.Payloads, bytes => Assert.DoesNotContain("private-", Encoding.UTF8.GetString(bytes)));
        var faults = receiver.Records.Where(r => r.SeverityNumber == 17).ToArray();
        Assert.Equal(2, faults.Length);
        var late = Assert.Single(faults, r => r.Attributes.Any(a => a.Key == "StatusCode" && a.Value.Integer == 200));
        var span = Assert.Single(receiver.Spans, s => s.SpanId == late.SpanId);
        Assert.Equal(2, span.Status.Code);
        Assert.Contains(span.Attributes, a => a.Key == "http.response.status_code" && a.Value.Integer == 200);
        foreach (var site in new[] { "nexus-iam-gateway", "nexus-file-gateway" })
        {
            var gateway = Counts(site, "server");
            Assert.Equal(1, gateway[("/api/{**path}", "success")]);
            Assert.Equal(2, gateway[("unmatched", "not_found")]);
            Assert.Equal(1, gateway[("static", "success")]);
            Assert.Equal(3, gateway.Count);
        }
        var server = Counts("nexus-iam-api", "server");
        Assert.Equal(1, server[("probe", "success")]);
        const string route = "/api/users/{id}";
        Assert.Equal(3, server[(route, "success")]);
        Assert.Equal(3, server[(route, "error")]);
        Assert.Equal(2, server[(route, "validation")]);
        foreach (var result in new[] { "unauthorized", "forbidden", "not_found", "rate_limited", "cancelled", "client_error" })
            Assert.Equal(1, server[(route, result)]);
        Assert.Equal(15, server.Values.Sum());
        var outbound = Counts("nexus-iam-api", "client");
        Assert.Equal(1, outbound[("http.logout", "error")]);
        Assert.Equal(1, outbound[("http.logout", "timeout")]);
        Assert.Equal(2, outbound.Count);
        await OtlpReplay.SendAsync(receiver);

        Dictionary<(string, string), long> Counts(string service, string side)
        {
            var metrics = receiver.Metrics.Where(r => Tag(r.Resource.Attributes, "service.name") == service)
                .SelectMany(r => r.Scopes).SelectMany(s => s.Metrics).ToArray();
            var label = side == "server" ? "http.route" : "nexus.http.operation";
            var counts = metrics.Last(m => m.Name == $"nexus.http.{side}.requests").Sum.Points;
            var durations = metrics.Last(m => m.Name == $"http.{side}.request.duration").Histogram.Points;
            Assert.Equal(counts.Count, durations.Count);
            foreach (var count in counts)
            {
                Assert.Equal(3, count.Attributes.Count);
                Assert.Equal(side == "server" ? "GET" : "POST", Tag(count.Attributes, "http.request.method"));
                var duration = Assert.Single(durations, d => d.Attributes.Equals(count.Attributes));
                Assert.Equal((ulong)count.Integer, duration.Count);
            }
            return counts.ToDictionary(p => (Tag(p.Attributes, label), Tag(p.Attributes, "nexus.http.result")), p => p.Integer);
        }
    }

    private static async Task SendGatewayRequestsAsync(OtlpReceiver receiver, TestEnvironment fixture,
        IFileProvider files, string site)
    {
        receiver.Configure(fixture.Settings, site);
        var gateway = await NexusApplication.CreateAsync<ObservabilityTests.SpecialModule>([], fixture.Settings,
            web => web.UseTestServer());
        gateway.UseStaticFiles(new StaticFileOptions { FileProvider = files });
        gateway.MapGet("/api/{**path}", () => Results.Ok());
        await fixture.StartHostAsync(gateway);
        using var browser = gateway.GetTestClient();
        await browser.GetStringAsync("/api/users/private-user");
        await browser.GetStringAsync("/Nexus.AspNetCore.Tests.deps.json");
        foreach (var id in new[] { "private-a", "private-b" })
        {
            using var missing = await browser.GetAsync("/" + id);
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }
    }

    private static async Task SendApiRequestsAsync(OtlpReceiver receiver, TestEnvironment fixture)
    {
        receiver.Configure(fixture.Settings, "nexus-iam-api");
        fixture.Settings["Nexus:Observability:Tracing:SamplingRatio"] = "1";
        var api = await NexusApplication.CreateAsync<NexusAspNetCoreTestsModule>([], fixture.Settings,
            web => web.UseTestServer());
        using var callback = new HttpClient(new HttpTraceHandler("http.logout", () => null)
        {
            InnerHandler = new Callback()
        });
        api.MapGet("/api/users/{id}", async Task<IResult> (HttpContext context) =>
        {
            var id = (string)context.Request.RouteValues["id"]!;
            context.User.AddIdentity(new ClaimsIdentity([
                new Claim(AbpClaimTypes.UserId, id), new Claim(AbpClaimTypes.TenantId, "tenant-" + id)
            ]));
            switch (id)
            {
                case "throw":
                    throw new InvalidOperationException("private-fault");
                case "late":
                    await context.Response.WriteAsync("partial", context.RequestAborted);
                    throw new InvalidOperationException("private-late");
                case "cancel":
                    context.RequestAborted = new CancellationToken(true);
                    throw new OperationCanceledException(context.RequestAborted);
                case "logout":
                    using (var failure = await callback.PostAsync("https://example.test/private-path", null))
                        Assert.Equal(HttpStatusCode.ServiceUnavailable, failure.StatusCode);
                    using (var timeout = new HttpRequestMessage(HttpMethod.Post, "https://example.test/timeout"))
                        Assert.Throws<TimeoutException>(() => callback.Send(timeout));
                    return Results.NoContent();
                default:
                    return Results.StatusCode(int.TryParse(id, out var code) ? code : 200);
            }
        });
        await fixture.StartHostAsync(api);
        using var client = api.GetTestClient();
        await client.GetStringAsync("/health");
        foreach (var status in new[] { 401, 403, 400, 422, 404, 429, 409, 503 })
            await RequestAsync(status.ToString(), status);
        await RequestAsync("throw", 500);
        await RequestAsync("logout", 204);
        await RequestAsync("private-first", 200);
        await RequestAsync("private-second", 200);
        Assert.NotNull(await Record.ExceptionAsync(() => client.GetAsync("/api/users/late")));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync("/api/users/cancel"));

        async Task RequestAsync(string id, int expected)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/users/{id}?token=private-query");
            request.Headers.Add("Cookie", "session=private-session-" + id);
            request.Headers.Add("X-Correlation-Id", Guid.NewGuid().ToString("N"));
            using var response = await client.SendAsync(request);
            Assert.Equal(expected, (int)response.StatusCode);
        }
    }

    private sealed class Callback : HttpMessageHandler
    {
        public Callback()
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new TimeoutException();
    }

    private static string Tag(IEnumerable<AttributeValue> attributes, string key) =>
        Assert.Single(attributes, a => a.Key == key).Value.Text;

    private sealed class RequestClock : TimeProvider
    {
        private long ticks;

        public RequestClock()
        {
        }

        public override long TimestampFrequency { get { return TimeSpan.TicksPerSecond; } }
        public override long GetTimestamp() => ticks;
        public void Advance(int milliseconds) => ticks += TimeSpan.FromMilliseconds(milliseconds).Ticks;
    }
}
