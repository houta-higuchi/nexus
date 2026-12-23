using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexus.HttpClients.Configuration;
using Xunit;

namespace Nexus.HttpClients.Tests.Requests;

public sealed class OutboundTests
{
    [Fact]
    public async Task Failed_logout_is_sent_once_without_ambient_headers()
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
    public async Task Only_the_trusted_origin_receives_the_current_id_and_explicit_token(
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
    public async Task Cancellation_reaches_the_remote_without_sensitive_logs()
    {
        using var cancellation = new CancellationTokenSource();
        var logs = new CaptureLogs();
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

    private sealed class CaptureLogs : ILoggerProvider, ILogger
    {
        public readonly List<string> Messages = new List<string>();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            Messages.Add(state.ToString()!);
            return null;
        }

        public bool IsEnabled(LogLevel level) => true;

        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception) + exception);

        public void Dispose()
        {
        }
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
