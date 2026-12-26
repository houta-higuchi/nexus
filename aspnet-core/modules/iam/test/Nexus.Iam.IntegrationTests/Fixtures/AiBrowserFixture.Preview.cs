using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed partial class AiBrowserFixture
{
    public Task RevokePreviewEntryAsync() =>
        PermitAsync(member, "Assistant", AssistantFeatures.Except(["Assistant.FileQa.Preview"]).ToArray());

    public volatile string? PreviewFault;
    public volatile int PreviewStatus;
    public int OriginalReads;

    // Only corrupt the incoming File HTTP request after the caller obtained a genuine one-use proof.
    private sealed class PreviewFilter : IStartupFilter
    {
        private readonly AiBrowserFixture fixture;

        public PreviewFilter(AiBrowserFixture fixture)
        {
            this.fixture = fixture;
        }

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, resume) =>
            {
                var request = context.Request;
                if (request.Path.Value?.EndsWith("/qa/content", StringComparison.Ordinal) == true)
                    Interlocked.Increment(ref fixture.OriginalReads);
                if (request.Path.Value is { } path && path.EndsWith("/preview/lines", StringComparison.Ordinal))
                {
                    var fault = fixture.PreviewFault;
                    fixture.PreviewFault = null;
                    context.Response.OnStarting(() =>
                    {
                        fixture.PreviewStatus = context.Response.StatusCode;
                        return Task.CompletedTask;
                    });
                    if (fault == "missing") request.Path = "/internal/file/unavailable";
                    else if (fault == "version")
                    {
                        var parts = path.Split('/');
                        parts[^3] = Guid.NewGuid().ToString();
                        request.Path = string.Join('/', parts);
                    }
                    else if (fault != null)
                    {
                        var body = Encoding.UTF8.GetBytes(fault);
                        request.Body = new MemoryStream(body);
                        request.ContentLength = body.Length;
                    }
                }
                await resume(context);
            });
            next(app);
        };
    }

    public async Task VerifyLineAuditAsync(string action)
    {
        var audit = await AdminAsync("audit");
        var matches = audit.EnumerateArray().Where(x => x.GetProperty("action").GetString() == action)
            .Select(x => JsonSerializer.Deserialize<JsonElement>(x.GetProperty("after").GetString()!))
            .Where(x => x.GetProperty("operation").GetString() == "FileRead.Lines").ToArray();
        Assert.NotEmpty(matches);
        Assert.All(matches, row =>
        {
            Assert.Equal("FileQa.DelegatePreview", row.GetProperty("sourceApi").GetString());
            Assert.Equal("preview", row.GetProperty("purpose").GetString());
        });
        if (action == "DelegatedCallAllowed")
            Assert.Contains(matches.GroupBy(x => x.GetProperty("chainId").GetString()),
                g => g.Select(x => x.GetProperty("decisionId").GetString()).Distinct().Count() == 2);
    }
}
