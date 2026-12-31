using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed partial class AiBrowserFixture
{
    private bool historySearch;
    public volatile string? UnavailableOperation;

    public Task StartFileHistoryAsync()
    {
        historySearch = true;
        preview = true;
        return StartDerivationAsync();
    }

    public Task RevokeSearchFilterAsync() => PermitAsync(member, "Assistant", AssistantFeatures, searchText: false);

    public async Task RestrictHistoryReaderAsync()
    {
        await AdminAsync("roles", "POST", new { name = "Reader", permissions = new[] { "IAM.Access", "Assistant.Access" } });
        var id = (await AdminAsync("roles")).EnumerateArray().Single(row => row.GetProperty("name").GetString() == "Reader")
            .GetProperty("id").GetGuid();
        await PermitAsync(id, "Assistant", ["Assistant.FileQa.Read", "Assistant.FileQa.Search", "Assistant.FileQa.RunRead",
            "Assistant.FileQa.Events", "Assistant.FileQa.Evidence"]);
        var user = (await AdminAsync("users?userName=alice")).GetProperty("items")[0].GetProperty("id");
        await AdminAsync($"users/{user}/roles", "PUT", new { roles = new[] { "Reader" } });
    }

    private bool derivation;
    private readonly ConcurrentQueue<string> decisions = new ConcurrentQueue<string>();
    private volatile string? derivationRequest;

    private bool comparison;
    private volatile bool invalidateBeforeModel;

    public Task StartComparisonAsync()
    {
        comparison = true;
        site.IamFilter = new DerivationFilter(this);
        return StartAnswerAsync();
    }

    public void InvalidateRecordBeforeModel() => invalidateBeforeModel = true;

    public Task StartDerivationAsync()
    {
        derivation = true;
        site.IamFilter = new DerivationFilter(this);
        return StartExcerptAsync();
    }

    public Task RevokeRegenerationAsync() =>
        PermitAsync(member, "Assistant", AssistantFeatures.Except(["Assistant.FileQa.Regenerate"]).ToArray());

    public string[] Decisions() => decisions.ToArray();

    public async Task AssertDerivationAuditAsync(string action)
    {
        var requestId = derivationRequest;
        Assert.False(string.IsNullOrEmpty(requestId));
        var log = await AdminAsync("audit?requestId=" + requestId);
        Assert.Contains(log.EnumerateArray(), e => e.GetProperty("requestId").GetString() == requestId &&
            e.GetProperty("action").GetString() == action && e.GetProperty("application").GetString() == "Assistant");
    }

    // Only observe public IAM operations. Never retain credentials or question content.
    private sealed class DerivationFilter : IStartupFilter
    {
        private readonly AiBrowserFixture fixture;

        public DerivationFilter(AiBrowserFixture fixture)
        {
            this.fixture = fixture;
        }

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, resume) =>
            {
                var request = context.Request;
                if (request.Path == "/authorization/v1/file-qa-decisions" ||
                    request.Path == "/authorization/v1/file-qa-delegations")
                {
                    request.EnableBuffering();
                    using var payload = await JsonDocument.ParseAsync(request.Body, cancellationToken: context.RequestAborted);
                    request.Body.Position = 0;
                    var root = payload.RootElement;
                    if (root.TryGetProperty("entry", out var entry) || root.TryGetProperty("target", out entry))
                    {
                        var operation = entry.GetProperty("operation").GetString()!;
                        fixture.decisions.Enqueue(operation);
                        if (operation == "FileQa.Model" && fixture.invalidateBeforeModel)
                        {
                            fixture.invalidateBeforeModel = false;
                            await fixture.InvalidateDocumentAsync();
                        }
                        if (operation == fixture.UnavailableOperation)
                        {
                            context.Response.StatusCode = 503;
                            return;
                        }
                        if (operation == "FileQa.Search" || operation == "FileQa.Regenerate" || fixture.comparison && operation == "FileQa.Model")
                        {
                            context.Response.OnStarting(() =>
                            {
                                fixture.derivationRequest = context.Response.Headers["X-Correlation-Id"].ToString();
                                return Task.CompletedTask;
                            });
                        }
                    }
                }
                await resume(context);
            });
            next(app);
        };
    }
}
