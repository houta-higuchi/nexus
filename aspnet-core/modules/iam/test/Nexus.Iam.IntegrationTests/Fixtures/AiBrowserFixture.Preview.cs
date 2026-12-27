using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Playwright;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed partial class AiBrowserFixture
{
    public Task RevokePreviewEntryAsync() =>
        PermitAsync(member, "Assistant", AssistantFeatures.Except(["Assistant.FileQa.Preview"]).ToArray());

    public async Task<string> DownloadDirectAsync(string path)
    {
        using var client = new HttpClient(BrowserFixture.LocalHandler()) { BaseAddress = new Uri(service) };
        client.DefaultRequestHeaders.Authorization = proofs[path];
        using var response = await client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        return await response.Content.ReadAsStringAsync();
    }

    public Task RestoreDownloadCallerAsync() =>
        PermitAsync(onlineRole, "File", ["QaMetadata", "QaCheck", "QaContent", "OriginalDownload"], true);

    public Task RevokeDownloadGrantAsync(Guid version) => RevokeManualGrantAsync(version, "download");

    public async Task RevokeManualGrantAsync(Guid version, string purpose)
    {
        await using var author = await site.NewContextAsync();
        await RevokeManualGrantAsync(await GrantEditorAsync(author), version, purpose);
    }

    public async Task<IPage> GrantEditorAsync(IBrowserContext author)
    {
        var page = await author.NewPageAsync();
        page.SetDefaultTimeout(60000);
        await page.GotoAsync(FileHome);
        await page.GetByLabel("用户名").FillAsync("editor");
        await page.Locator("#password").FillAsync(site.Password);
        var profile = await page.RunAndWaitForResponseAsync(
            () => page.Locator("#password").PressAsync("Enter"), FileHome + "bff/user");
        Assert.Equal(200, profile.Status);
        return page;
    }

    public async Task RevokeManualGrantAsync(IPage page, Guid version, string purpose)
    {
        var result = await page.EvaluateAsync<int>("""
            async ([file, version, purpose]) => {
                const path = '/api/file/files/' + file;
                const sources = await fetch(path + '/versions/' + version + '/grant-sources');
                if (!sources.ok) return sources.status;
                const grant = (await sources.json()).items.find(row =>
                    row.purpose === purpose && row.principal === 'user' && row.canRevoke);
                if (!grant) return 0;
                return (await fetch(path + '/grants/' + grant.grantId,
                    {method:'DELETE', headers:{'X-Nexus-CSRF':'1'}})).status;
            }
            """, new[] { document.ToString(), version.ToString(), purpose });
        Assert.Equal(204, result);
    }

    public Task RevokeDownloadEntryAsync() =>
        PermitAsync(member, "Assistant", AssistantFeatures.Except(["Assistant.FileQa.Download"]).ToArray());

    public volatile string? DownloadFault;
    public volatile int DownloadStatus;
    public volatile string? DownloadPath;

    public volatile string? PreviewFault;
    public volatile int PreviewStatus;
    public int OriginalReads;
    public int FileQaReads;

    public Task SetLaunchTimeAsync(DateTimeOffset time) =>
        System.IO.File.WriteAllTextAsync(Path.Combine(modelDirectory!.FullName, "launch-clock"),
            JsonSerializer.Serialize(time.ToUnixTimeMilliseconds()));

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
                if (request.Path.StartsWithSegments("/internal/file/files"))
                    Interlocked.Increment(ref fixture.FileQaReads);
                if (request.Path.Value?.EndsWith("/qa/content", StringComparison.Ordinal) == true)
                    Interlocked.Increment(ref fixture.OriginalReads);
                if (request.Path.Value is { } original && original.EndsWith("/download", StringComparison.Ordinal))
                {
                    fixture.DownloadPath = original;
                    context.Response.OnStarting(() =>
                    {
                        fixture.DownloadStatus = context.Response.StatusCode;
                        return Task.CompletedTask;
                    });
                    var fault = fixture.DownloadFault;
                    if (fault != "authorization") fixture.DownloadFault = null;
                    if (fault is "version" or "file")
                    {
                        var parts = original.Split('/');
                        parts[fault == "version" ? ^2 : ^4] = Guid.NewGuid().ToString();
                        request.Path = string.Join('/', parts);
                    }
                    if (fault == "revoke")
                        await fixture.PermitAsync(fixture.onlineRole, "File", ["QaMetadata", "QaCheck", "QaContent"], true);
                }
                if (request.Path.Value is { } path && (path.EndsWith("/preview/lines", StringComparison.Ordinal) ||
                    path.EndsWith("/preview/page", StringComparison.Ordinal)))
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

    public Task VerifyLineAuditAsync(string action) => VerifyReadAuditAsync(action, "FileRead.Lines", "FileQa.DelegatePreview", "preview");

    public Task VerifyPageAuditAsync(string action) => VerifyReadAuditAsync(action, "FileRead.Page", "FileQa.DelegatePreview", "preview");

    public Task VerifyDownloadAuditAsync(string action) => VerifyReadAuditAsync(action, "FileRead.Download", "FileQa.DelegateDownload", "download");

    private async Task VerifyReadAuditAsync(string action, string operation, string source, string purpose)
    {
        var audit = await AdminAsync("audit");
        var matches = audit.EnumerateArray().Where(x => x.GetProperty("action").GetString() == action)
            .Select(x => JsonSerializer.Deserialize<JsonElement>(x.GetProperty("after").GetString()!))
            .Where(x => x.GetProperty("operation").GetString() == operation).ToArray();
        Assert.NotEmpty(matches);
        Assert.All(matches, row =>
        {
            Assert.Equal(source, row.GetProperty("sourceApi").GetString());
            Assert.Equal(purpose, row.GetProperty("purpose").GetString());
        });
        if (action == "DelegatedCallAllowed")
            Assert.Contains(matches.GroupBy(x => x.GetProperty("chainId").GetString()),
                g => g.Select(x => x.GetProperty("decisionId").GetString()).Distinct().Count() == 2);
    }
}
