using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexus.AspNetCore.Hosting;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Integration.TestBase.Observability;
using Nexus.Observability.Extensions;
using Xunit;

namespace Nexus.HttpApi.Tests.Tracing;

public sealed class RequestLogTests
{
    public RequestLogTests()
    {
    }

    [Fact]
    public async Task Response_ids_resolve_to_safe_request_logs_and_only_their_own_failuresAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        var requests = new Dictionary<string, (int Status, string? Exception)>();
        await using (var environment = new TestEnvironment())
        {
            receiver.Configure(environment.Settings, "nexus-notes");
            var app = await NexusApplication.CreateAsync<NexusHttpApiTestsModule>([], environment.Settings,
                web => web.UseTestServer().ConfigureServices(services =>
                    services.ConfigureNexusTelemetry(policy => policy.AllowLog("Reading {Parameter}"))));
            app.MapGet("/entry/{id}", IResult (HttpContext context) =>
            {
                using var scope = app.Logger.BeginScope("Account {Account}", "private-scope");
                app.Logger.LogInformation("Reading {Parameter}", "private-parameter");
                app.Logger.LogInformation("private-body");
                return context.Request.RouteValues["id"] switch
                {
                    "private-ok" => Results.Ok(),
                    "private-denied" => Results.StatusCode(403),
                    _ => throw new InvalidOperationException("private-message", new Exception("private-inner"))
                };
            });
            app.MapGet("/cancel", IResult (HttpContext context) =>
            {
                context.RequestAborted = new CancellationToken(true);
                throw new OperationCanceledException(context.RequestAborted);
            });
            await environment.StartHostAsync(app);
            using var client = app.GetTestClient();
            client.DefaultRequestHeaders.Add("Cookie", "ticket=private-cookie");
            client.DefaultRequestHeaders.Add("Authorization", "Bearer private-token");
            await CheckAsync("/entry/private-ok", 200);
            await CheckAsync("/entry/private-denied", 403);
            await CheckAsync("/entry/private-error", 500, nameof(InvalidOperationException));
            await CheckAsync("/api/app/note/4", 500, nameof(InvalidOperationException));
            await CheckAsync("/api/app/note/5", 503, nameof(HttpRequestException));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync("/cancel"));

            async Task CheckAsync(string path, int status, string? exception = null)
            {
                using var response = await client.GetAsync(path + "?secret=private-query");
                Assert.Equal(status, (int)response.StatusCode);
                requests.Add(Assert.Single(response.Headers.GetValues("X-Correlation-Id")), (status, exception));
                var content = await response.Content.ReadAsStringAsync();
                Assert.DoesNotContain("private-", content);
                if (status >= 500) Assert.Contains("\"error\"", content);
            }
        }
        Assert.All(receiver.Payloads, bytes => Assert.DoesNotContain("private-", Encoding.UTF8.GetString(bytes)));
        Assert.Equal(3, receiver.Records.Count(record => record.Body.Text == "Reading {Parameter}"));
        foreach (var (id, (status, exception)) in requests)
        {
            var logs = receiver.Records.Where(record =>
                record.Attributes.Any(a => a.Key == "CorrelationId" && a.Value.Text == id)).ToArray();
            var summary = Assert.Single(logs, record => record.SeverityNumber == 9);
            var fields = summary.Attributes.ToDictionary(a => a.Key, a => a.Value);
            Assert.Equal(status, fields["StatusCode"].Integer);
            Assert.Equal("GET", fields["Method"].Text);
            Assert.Contains("{id}", fields["Route"].Text);
            Assert.True(fields["ElapsedMs"].Number >= 0);
            var server = Assert.Single(receiver.Spans, span => span.SpanId == summary.SpanId && span.Name == "http.server");
            Assert.Equal(server.TraceId, summary.TraceId);
            if (exception == null) continue;
            var failure = Assert.Single(logs, record => record.SeverityNumber == 17);
            Assert.Equal(summary.TraceId, failure.TraceId);
            Assert.Equal(summary.SpanId, failure.SpanId);
            var details = failure.Attributes.ToDictionary(a => a.Key, a => a.Value);
            Assert.Equal(exception, details["ExceptionType"].Text);
            Assert.Equal(status == 500 ? "InternalError" : "Unavailable", details["ErrorCode"].Text);
            Assert.Contains("Nexus.HttpApi.Tests.", details["SafeStack"].Text);
            Assert.DoesNotContain(".cs", details["SafeStack"].Text);
        }
        Assert.Equal(3, receiver.Records.Count(record => record.SeverityNumber >= 17));
    }
}
