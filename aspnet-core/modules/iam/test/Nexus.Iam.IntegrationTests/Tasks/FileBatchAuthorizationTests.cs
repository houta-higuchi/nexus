using Microsoft.Extensions.Configuration;
using Volo.Abp;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Tasks;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Tasks;

public sealed class FileBatchAuthorizationTests
{
    private const string Tasks = "/api/file/tasks";
    private const string Batch = Tasks + "/batch";

    public FileBatchAuthorizationTests()
    {
    }

    [Fact]
    public async Task A_worker_without_settings_cannot_execute_unproven_tasks_after_retirement()
    {
        var root = Directory.CreateTempSubdirectory("file-retirement-");
        try
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
            config["File:DiskRoot"] = root.FullName;
            using var client = new HttpClient();
            var worker = new BatchAuthorization(client, config, []);
            var task = FileTask.Batch(Guid.NewGuid(), "{}");
            var executions = 0;
            Task RunAsync() => worker.RunAsync(task, new BatchFilesInput(), _ =>
            {
                executions++;
                return Task.CompletedTask;
            }, CancellationToken.None);
            await RunAsync();
            root.CreateSubdirectory(".nexus-file-cutover");
            var denied = await Assert.ThrowsAsync<BusinessException>(RunAsync);
            Assert.Equal("Nexus.File:BatchDenied", denied.Code);
            config["File:DiskRoot"] = Path.Combine(root.FullName, "missing");
            var unavailable = await Assert.ThrowsAsync<BusinessException>(RunAsync);
            Assert.Equal("Nexus.File:DefaultStorageUnavailable", unavailable.Code);
            Assert.Equal(1, executions);
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task Move_only_cannot_enqueue_delete_or_reach_the_file_host()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync("Move");
        var api = site.Gateway;
        var denied = await api.PostAsJsonAsync(Batch, new { operation = "Delete", matching = new { } });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(0, site.Arrivals);
        Assert.Empty((await api.GetFromJsonAsync<JsonElement>(Tasks)).GetProperty("items").EnumerateArray());
        var move = await api.PostAsJsonAsync(Batch, new
        {
            operation = "Move", matching = new { }, fromDirectoryId = Guid.NewGuid(), directoryId = Guid.NewGuid()
        });
        Assert.Equal(HttpStatusCode.Accepted, move.StatusCode);
        var task = (await move.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("taskId").GetGuid();
        using var worker = await site.StartWorkerAsync(_ => { });
        try
        {
            var blocked = await WaitAsync(api, task);
            Assert.Equal("Failed", blocked.GetProperty("status").GetString());
            Assert.Equal("Nexus.File:BatchDenied", blocked.GetProperty("lastError").GetString());
            Assert.Equal(0, blocked.GetProperty("processed").GetInt32());
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    [Fact]
    public async Task Each_execution_uses_current_delete_grants_for_matching_explicit_ids_and_failed_items()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync("Delete", "View");
        var api = site.Gateway;
        var actor = (await api.GetFromJsonAsync<JsonElement>("/bff/user")).GetProperty("userId").GetGuid();
        var grants = new Grants(actor);
        var queuedFile = await UploadAsync(api, "queued");
        var first = await UploadAsync(api, "matching");
        var second = await UploadAsync(api, "matching");
        var visible = await UploadAsync(api, "matching");
        var allowed = await UploadAsync(api, "selected");
        grants.Deletes = [first, second, allowed, queuedFile];
        var queued = await SubmitAsync(api, new { operation = "Delete", fileIds = new[] { queuedFile } });
        await site.GrantAsync("View");
        using var worker = await site.StartWorkerAsync(services => services.AddSingleton<IFileBatchGrants>(grants));
        try
        {
            var rejected = await WaitAsync(api, queued);
            Assert.Equal("Failed", rejected.GetProperty("status").GetString());
            Assert.Equal("Nexus.File:BatchDenied", rejected.GetProperty("lastError").GetString());
            Assert.Equal(0, rejected.GetProperty("processed").GetInt32());
            Assert.Contains(queuedFile, await FilesAsync(api));
            using var direct = await site.DirectAsync();
            var delete = new { operation = "Delete", matching = new { fileName = "matching" } };
            using var denied = await direct.PostAsJsonAsync(Batch, delete);
            Assert.True(denied.StatusCode == HttpStatusCode.Forbidden, await denied.Content.ReadAsStringAsync());
            await site.GrantAsync("Delete", "View");
            direct.DefaultRequestHeaders.Add("X-Nexus-Operation", "Batch.Move");
            Assert.Equal(HttpStatusCode.Forbidden, (await direct.PostAsJsonAsync(Batch, delete)).StatusCode);

            // Lock the second row until the first file and its checkpoint have committed.
            Guid matching;
            await using (await site.LockFileAsync(new[] { first, second }.Max()))
            {
                matching = await SubmitAsync(api, delete);
                var halfway = await WaitAsync(api, matching, halfway: true);
                Assert.True(halfway.GetProperty("processed").GetInt32() == 1, halfway.ToString());
                await site.GrantAsync("View");
                grants.Deletes = [allowed];
            }
            var done = await WaitAsync(api, matching);
            Assert.Equal("Completed", done.GetProperty("status").GetString());
            Assert.Equal(2, done.GetProperty("processed").GetInt32());
            Assert.Equal(new[] { queuedFile, visible, allowed }.Order(), await FilesAsync(api));

            await site.GrantAsync("Delete", "View");
            var selected = await SubmitAsync(api, new { operation = "Delete", fileIds = new[] { visible, allowed, allowed } });
            var partial = await WaitAsync(api, selected);
            Assert.Equal("Failed", partial.GetProperty("status").GetString());
            Assert.Equal(2, partial.GetProperty("processed").GetInt32());
            Assert.Equal(1, partial.GetProperty("failed").GetInt32());
            var errors = await api.GetFromJsonAsync<JsonElement>($"{Tasks}/{selected}/failures");
            Assert.Single(errors.GetProperty("items").EnumerateArray());
            Assert.DoesNotContain(visible.ToString(), errors.ToString());
            Assert.Equal(new[] { queuedFile, visible }.Order(), await FilesAsync(api));

            await site.GrantAsync("View");
            Assert.Equal(HttpStatusCode.Forbidden, (await api.PostAsync($"{Tasks}/{selected}/retry", null)).StatusCode);
            await site.GrantAsync("Delete");
            grants.Deletes = [visible];
            (await api.PostAsync($"{Tasks}/{selected}/retry", null)).EnsureSuccessStatusCode();
            done = await WaitAsync(api, selected);
            Assert.Equal("Completed", done.GetProperty("status").GetString());
            Assert.Equal(2, done.GetProperty("processed").GetInt32());
            Assert.Equal(0, done.GetProperty("failed").GetInt32());
            Assert.Equal(1, done.GetProperty("retryCount").GetInt32());
            Assert.Equal(queuedFile, Assert.Single(await FilesAsync(api)));
            var recycled = (await api.GetFromJsonAsync<JsonElement>("/api/file/recycle-bin"))
                .GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetGuid());
            Assert.Equal(new[] { first, second, visible, allowed }.Order(), recycled.Order());
            Assert.Empty((await api.GetFromJsonAsync<JsonElement>($"{Tasks}/{selected}/failures")).GetProperty("items").EnumerateArray());
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    private static async Task<Guid> UploadAsync(HttpClient api, string name)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(name), "file", name + ".txt");
        form.Add(new StringContent("{}"), "metadata");
        using var response = await api.PostAsync("/api/file/files", form);
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>()).GetProperty("fileId").GetGuid();
    }

    private static async Task<Guid[]> FilesAsync(HttpClient api) =>
        (await api.GetFromJsonAsync<JsonElement>("/api/file/files")).GetProperty("items").EnumerateArray()
            .Select(row => row.GetProperty("fileId").GetGuid()).Order().ToArray();

    private static async Task<Guid> SubmitAsync(HttpClient api, object body)
    {
        using var response = await api.PostAsJsonAsync(Batch, body);
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>()).GetProperty("taskId").GetGuid();
    }

    private static async Task<JsonElement> WaitAsync(HttpClient api, Guid id, bool halfway = false)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        while (true)
        {
            var item = await api.GetFromJsonAsync<JsonElement>($"{Tasks}/{id}", timeout.Token);
            if (item.GetProperty("status").GetString() is "Failed" or "Completed" ||
                halfway && item.GetProperty("processed").GetInt32() > 0) return item;
            await Task.Delay(100, timeout.Token);
        }
    }

    private sealed class Grants : IFileBatchGrants
    {
        private readonly Guid actor;
        public volatile Guid[] Deletes = Array.Empty<Guid>();

        public Grants(Guid actor)
        {
            this.actor = actor;
        }

        public Task<IReadOnlyCollection<Guid>?> ResolveAsync(Guid subject, BatchFilesInput request, CancellationToken ct) =>
            Task.FromResult<IReadOnlyCollection<Guid>?>(actor == subject && request.Operation == "Delete" ? Deletes : null);
    }
}
