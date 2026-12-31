using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.HttpApi.Host;
using Nexus.File.Worker;
using Nexus.Integration.TestBase.Fixtures;
using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileTransferTests
{
    public FileTransferTests()
    {
    }

    [BrowserFact]
    public async Task Folder_recovers_only_the_interrupted_part_through_the_file_gateway()
    {
        var root = Directory.CreateTempSubdirectory("nexus-transfer-");
        try
        {
            await TransferAsync(root);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async Task TransferAsync(DirectoryInfo root)
    {
        await using var site = new BrowserFixture();
        await using var file = new TestEnvironment();
        await file.StartPostgreSqlAsync();
        var settings = file.Settings;
        settings["ConnectionStrings:File"] = settings["ConnectionStrings:Default"];
        settings["Nacos:Enabled"] = "false";
        settings["File:DiskRoot"] = root.CreateSubdirectory("storage").FullName;
        settings["File:AsyncUploadCompletion"] = "true";
        settings["File:Worker:Groups:UploadMerge"] = "1";
        settings["File:Worker:Groups:Archive"] = "1";
        settings["File:Worker:PollMilliseconds"] = "100";
        var remote = Environment.GetEnvironmentVariable("NEXUS_FILE_TEST_S3") == "1";
        if (remote)
        {
            settings["File:StorageKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            settings["File:Locations:remote:Endpoint"] = Environment.GetEnvironmentVariable("S3_URL");
            Assert.True(new Uri(settings["File:Locations:remote:Endpoint"]!).IsLoopback);
            settings["File:Locations:remote:Bucket"] = Environment.GetEnvironmentVariable("S3_BUCKET");
        }
        async Task<string> StartFileApiAsync(string issuer)
        {
            settings["Issuer"] = issuer;
            await DbMigrator.Bootstrap.RunAsync(settings, "file");
            var api = await FileHost.CreateAsync(["--environment=Testing", "--urls=https://127.0.0.1:0"],
                settings, web => web.ConfigureServices(services =>
                {
                    services.AddHttpClient("Issuer").ConfigurePrimaryHttpMessageHandler(BrowserFixture.LocalHandler);
                    services.AddSingleton<IStartupFilter>(new InterruptSecondPart());
                }));
            await file.StartHostAsync(api);
            return api.Urls.Single();
        }

        await site.StartAsync(includeFile: true, startFileApi: StartFileApiAsync);
        await Inspection.RunAsync<IdentityFixture>(site.Settings, services =>
            services.Permissions.SeedAsync("R", "Reader", ["File.Access"]));
        using var worker = await FileWorker.CreateAsync([], settings);
        await worker.StartAsync();
        try
        {
            await UploadAsync(root, site, remote);
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    private static async Task UploadAsync(DirectoryInfo root, BrowserFixture site, bool remote)
    {
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(60000);
        await page.GotoAsync(site.FileHome);
        await page.GetByLabel("用户名").FillAsync("reader");
        await page.Locator("input[autocomplete=current-password]").FillAsync(site.Password);
        await page.Locator("[type=submit]").ClickAsync();
        await page.GetByRole(AriaRole.Heading, new() { Name = "文件资源管理器" }).WaitForAsync();
        if (remote)
        {
            var bucket = await RequestAsync(page, "storages", new
            {
                name = "回归桶", location = "remote", provider = "S3",
                accessKey = Environment.GetEnvironmentVariable("AWS_ACCESS_KEY_ID"),
                secretKey = Environment.GetEnvironmentVariable("AWS_SECRET_ACCESS_KEY")
            });
            await RequestAsync(page, $"storages/{bucket.GetProperty("id")}/default", new { });
        }
        await RequestAsync(page, "tags", new { name = "报告", type = "Normal" });
        await page.GotoAsync(site.FileHome + "#/transfers");
        var folder = root.CreateSubdirectory("Reports");
        var nested = folder.CreateSubdirectory("WO/001");
        var large = Path.Combine(nested.FullName, "nested.bin");
        var bytes = RandomNumberGenerator.GetBytes(8_388_611);
        await System.IO.File.WriteAllBytesAsync(large, bytes);
        await System.IO.File.WriteAllTextAsync(Path.Combine(folder.FullName, "small.txt"), "abc");

        var parts = new List<string>();
        page.Request += (_, request) =>
        {
            if (request.Method == "PUT" && request.Url.Contains("/parts/")) parts.Add(request.Url);
        };
        await page.Locator("input[webkitdirectory]").SetInputFilesAsync(folder.FullName);
        var dialog = page.GetByRole(AriaRole.Dialog);
        await dialog.GetByPlaceholder("每行一个，例如生产文件或条码:123").FillAsync("报告");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "开始上传" }).ClickAsync();
        var rows = page.GetByRole(AriaRole.Listitem);
        var failed = rows.Filter(new() { HasText = "Reports/WO/001/nested.bin" });
        await failed.GetByText("上传失败").WaitForAsync();
        await rows.Filter(new() { HasText = "Reports/small.txt" }).GetByText("定位文件").WaitForAsync();
        var before = Assert.Single((await RequestAsync(page, "files")).GetProperty("items").EnumerateArray());
        await page.ReloadAsync();
        await failed.GetByText("重选原文件").WaitForAsync();
        await failed.Locator("input[type=file]").SetInputFilesAsync(large);
        await failed.GetByText("定位文件").WaitForAsync();
        Assert.Equal(4, parts.Count);
        var second = Assert.Single(parts.Where(p => p.EndsWith("/parts/2")).Distinct());
        Assert.Equal(2, parts.Count(p => p == second));
        Assert.All(parts, p => Assert.StartsWith(site.FileHome + "api/file/uploads/", p));
        var files = (await RequestAsync(page, "files")).GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, files.Length);
        foreach (var item in files)
        {
            var id = item.GetProperty("fileId").GetGuid();
            var small = item.GetProperty("fileName").GetString() == "small.txt";
            if (small) Assert.Equal(before.GetProperty("fileId").GetGuid(), id);
            Assert.Equal("报告", Assert.Single(item.GetProperty("tags").EnumerateArray()).GetProperty("name").GetString());
            var versions = await RequestAsync(page, $"files/{id}/versions");
            Assert.Single(versions.GetProperty("items").EnumerateArray());
            var sources = await RequestAsync(page, $"files/{id}/sources");
            var source = Assert.Single(sources.GetProperty("items").EnumerateArray());
            var path = await RequestAsync(page, $"directories/{source.GetProperty("directoryId")}/path");
            Assert.Equal(small ? "Reports" : "Reports/WO/001",
                string.Join("/", path.EnumerateArray().Select(d => d.GetProperty("name").GetString())));
            var digest = await page.EvaluateAsync<byte[]>("""
                async id => {
                    const response = await fetch('/api/file/files/' + id + '/download');
                    return new Uint8Array(await crypto.subtle.digest('SHA-256', await response.arrayBuffer()));
                }
                """, id.ToString());
            Assert.Equal(SHA256.HashData(small ? "abc"u8.ToArray() : bytes), digest);
        }
    }

    private sealed class InterruptSecondPart : IStartupFilter
    {
        private int _attempts;

        public InterruptSecondPart()
        {
        }

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, proceed) =>
            {
                if (context.Request.Path.Value!.EndsWith("/parts/2") && Interlocked.Increment(ref _attempts) == 1)
                    context.Abort();
                else
                    await proceed(context);
            });
            next(app);
        };
    }

    private static Task<JsonElement> RequestAsync(IPage page, string path, object? data = null) =>
        page.EvaluateAsync<JsonElement>("""
            async ({ path, data }) => {
                const r = await fetch('/api/file/' + path, data === null ? {} : {
                    method: 'POST', body: JSON.stringify(data),
                    headers: { 'content-type': 'application/json', 'x-nexus-csrf': '1' }
                });
                if (!r.ok) throw new Error(path + ': ' + r.status);
                return r.status === 204 ? {} : r.json();
            }
            """, new { path, data });
}
