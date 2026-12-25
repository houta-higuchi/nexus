using System.Diagnostics.Metrics;
using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Net.Http.Json;
using Nexus.HttpClients.Authorization;
using Nexus.HttpClients.Configuration;
using Nexus.TestBase.Logging;
using Xunit;

namespace Nexus.HttpClients.Tests.Requests;

public sealed class OutboundTests
{
    public OutboundTests()
    {
    }

    [Fact]
    public async Task Factory_report_requires_a_service_decision_bound_to_the_verified_sourceAsync()
    {
        var first = Guid.NewGuid();
        using var client = new HttpClient(new Remote((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    schemaVersion = "1.0", decisionId = "decision", revision = "r1", snapshot = "snapshot",
                    stage = "service", api = "Report.Send", operation = "Report.Send", plans = Array.Empty<object>()
                })
            }))) { BaseAddress = new Uri("https://iam.example.org/") };
        Task<int> ReportAsync(Guid? registered) => MachineAuthorization.AuthorizeReportAsync(client,
            new string('x', 32), "proof", "Quality", "Report.Send", "Report.Send", "r1", first, "sensor-1",
            (_, _) => Task.FromResult(registered), default);
        Assert.Equal(403, await ReportAsync(null));
        Assert.Equal(403, await ReportAsync(Guid.NewGuid()));
        Assert.Equal(503, await ReportAsync(first));
    }

    [Fact]
    public async Task Third_party_receives_no_trace_headers_even_with_an_active_requestAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddNexusHttpClient("logout", TimeSpan.FromSeconds(10));
        await using var server = builder.Build();
        server.MapGet("/logout", (HttpContext context) => string.Join(",", context.Request.Headers.Keys));
        await server.StartAsync();
        using var parent = new Activity("internal").SetIdFormat(ActivityIdFormat.W3C).Start();
        parent.AddBaggage("key", "private");
        using var client = server.Services.GetRequiredService<IHttpClientFactory>().CreateClient("logout");
        var contextHeaders = new[] { "traceparent", "tracestate", "baggage", "Correlation-Context", "Request-Id" };
        foreach (var name in contextHeaders) client.DefaultRequestHeaders.Add(name, "spoofed");
        var received = await client.GetStringAsync(server.Urls.Single() + "/logout");
        foreach (var name in contextHeaders)
            Assert.DoesNotContain(name, received, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Failed_logout_is_sent_once_without_ambient_headersAsync()
    {
        var attempts = 0;
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationManager());
        services.AddNexusHttpClient("logout", TimeSpan.FromSeconds(4))
            .ConfigurePrimaryHttpMessageHandler(() => new Remote((request, _) =>
            {
                attempts++;
                Assert.Null(request.Headers.Authorization);
                Assert.Null(request.Headers.ProxyAuthorization);
                Assert.False(request.Headers.Contains("Cookie"));
                Assert.False(request.Headers.Contains("X-Correlation-Id"));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }));
        using var provider = services.BuildServiceProvider();
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("logout");
        client.DefaultRequestHeaders.Authorization = new("Bearer", "private");
        client.DefaultRequestHeaders.ProxyAuthorization = new("Basic", "private");
        client.DefaultRequestHeaders.Add("Cookie", "session=private");
        client.DefaultRequestHeaders.Add("X-Correlation-Id", "forged");
        using var response = await client.PostAsync("https://client.example/logout", new StringContent("private"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(1, attempts);
    }

    [Theory]
    [InlineData("https://Sso.example:443/auth/session", null, true)]
    [InlineData("http://sso.example/auth/session", null, false)]
    [InlineData("https://sso.example:444/auth/session", null, false)]
    [InlineData("https://sso.example.other/auth/session", null, false)]
    [InlineData("https://sso.example/auth/session", "other.example", false)]
    [InlineData("https://user@sso.example/auth/session", null, false)]
    public async Task Only_the_trusted_origin_receives_the_current_id_and_explicit_tokenAsync(
        string target, string? host, bool trusted)
    {
        var current = Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationManager());
        services.AddNexusHttpClient("Issuer", TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new Remote((request, _) =>
            {
                Assert.Equal(trusted ? "secret" : null, request.Headers.Authorization?.Parameter);
                Assert.False(request.Headers.Contains("Cookie"));
                if (trusted)
                    Assert.Equal(current, Assert.Single(request.Headers.GetValues("X-Correlation-Id")));
                else
                    Assert.False(request.Headers.Contains("X-Correlation-Id"));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }));
        services.Configure<NexusHttpClientOptions>("Issuer", options =>
            options.TrustOrigin(new Uri("https://sso.example/"), () => current));
        using var provider = services.BuildServiceProvider();
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("Issuer");
        for (var i = 0; i < 2; i++)
        {
            current = Guid.NewGuid().ToString("N");
            using var request = new HttpRequestMessage(HttpMethod.Get, target);
            request.Headers.Host = host;
            request.Headers.Authorization = new("Bearer", "secret");
            request.Headers.Add("Cookie", "session=private");
            request.Headers.Add("X-Correlation-Id", new[] { "forged", "duplicate" });
            using var response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task Cancellation_reaches_the_remote_without_sensitive_logsAsync()
    {
        using var cancellation = new CancellationTokenSource();
        var logs = new CapturedLogs();
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
        services.AddSingleton<IConfiguration>(new ConfigurationManager());
        services.AddNexusHttpClient("probe", TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new Remote((_, token) =>
            {
                cancellation.Cancel();
                Assert.True(token.IsCancellationRequested);
                throw new OperationCanceledException("private-exception", token);
            }));
        using var provider = services.BuildServiceProvider();
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("probe");
        client.DefaultRequestHeaders.Add("X-Api-Key", "private-key");
        using var content = new StringContent("private-body");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.PostAsync("https://client.example/private-path?q=private-query", content, cancellation.Token));
        Assert.Contains(logs.Messages, line => line.Contains("POST"));
        Assert.DoesNotContain(logs.Messages, line => line.Contains("private"));
    }

    [Fact]
    public async Task Named_client_reports_elapsed_timeout_separately_from_caller_cancellationAsync()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationManager());
        services.AddNexusHttpClient("probe", TimeSpan.FromMilliseconds(250), bufferResponse: true)
            .ConfigurePrimaryHttpMessageHandler(() => new Remote(async (request, token) =>
            {
                if (request.RequestUri!.AbsolutePath != "/success") await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return new HttpResponseMessage();
            }));
        using var provider = services.BuildServiceProvider();
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("probe");
        var outcomes = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meter) =>
        {
            if (instrument.Name == "nexus.http.client.requests") meter.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            foreach (var tag in tags)
                if (tag.Key == "nexus.http.result") outcomes.Enqueue((string)tag.Value!);
        });
        listener.Start();
        const string endpoint = "https://service.example/";
        using var success = await client.GetAsync(endpoint + "success");
        Assert.True(success.IsSuccessStatusCode);
        var timeout = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync(endpoint));
        Assert.IsType<TimeoutException>(timeout.InnerException);
        using var caller = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync(endpoint, caller.Token));
        Assert.Equal(new[] { "success", "timeout", "cancelled" }, outcomes);
    }

    private sealed class Remote : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> receive;

        public Remote(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> receive)
        {
            this.receive = receive;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            receive(request, ct);
    }
}
