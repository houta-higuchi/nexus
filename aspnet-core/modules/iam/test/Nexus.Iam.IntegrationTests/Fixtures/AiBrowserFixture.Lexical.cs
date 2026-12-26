using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed partial class AiBrowserFixture
{
    private bool lexical;
    private volatile bool revokeExpansion;
    private volatile string? expansionRequest;

    public void RevokeBeforeExpansion() => revokeExpansion = true;

    public async Task AssertExpansionAuditAsync(string action)
    {
        var requestId = expansionRequest;
        Assert.False(string.IsNullOrEmpty(requestId));
        var log = await AdminAsync("audit?requestId=" + requestId);
        Assert.Contains(log.EnumerateArray(), e => e.GetProperty("requestId").GetString() == requestId &&
            e.GetProperty("action").GetString() == action && e.GetProperty("application").GetString() == "Assistant");
        expansionRequest = null;
    }

    // 仅在隔离 IAM 的真实 HTTP 入口暂停请求。管理接口撤权完成后再执行原决策。
    private sealed class ExpansionFilter : IStartupFilter
    {
        private readonly AiBrowserFixture fixture;

        public ExpansionFilter(AiBrowserFixture fixture)
        {
            this.fixture = fixture;
        }

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, resume) =>
            {
                var request = context.Request;
                if (request.Path == "/authorization/v1/file-qa-decisions")
                {
                    request.EnableBuffering();
                    using var payload = await JsonDocument.ParseAsync(request.Body, cancellationToken: context.RequestAborted);
                    request.Body.Position = 0;
                    if (payload.RootElement.TryGetProperty("entry", out var entry) &&
                        entry.GetProperty("operation").GetString() == "FileQa.Expand")
                    {
                        context.Response.OnStarting(() =>
                        {
                            fixture.expansionRequest = context.Response.Headers["X-Correlation-Id"].ToString();
                            return Task.CompletedTask;
                        });
                        if (fixture.revokeExpansion)
                        {
                            fixture.revokeExpansion = false;
                            await fixture.PermitAsync(fixture.member, "Assistant",
                                fixture.AssistantFeatures.Except(["FileQa.Expand"]).ToArray());
                        }
                    }
                }
                await resume(context);
            });
            next(app);
        };
    }

    public Task StartLexicalAsync()
    {
        site.IamFilter = new ExpansionFilter(this);
        lexical = true;
        return StartAnswerAsync();
    }
}
