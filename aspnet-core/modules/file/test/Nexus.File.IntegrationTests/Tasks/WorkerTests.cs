using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Tasks;
using Nexus.File.Worker;
using Nexus.Integration.TestBase.Fixtures;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Xunit;

namespace Nexus.File.IntegrationTests.Tasks;

public sealed class WorkerTests : IAsyncLifetime
{
    private readonly TestEnvironment _environment = new TestEnvironment();

    public WorkerTests()
    {
    }

    public async Task InitializeAsync()
    {
        await _environment.StartPostgreSqlAsync();
        var settings = _environment.Settings;
        settings["ConnectionStrings:File"] = settings["ConnectionStrings:Default"];
        settings["Nacos:Enabled"] = "false";
        await DbMigrator.Bootstrap.RunAsync(settings, "file");
    }

    public async Task DisposeAsync()
    {
        await _environment.DisposeAsync();
    }

    [Fact]
    public async Task Only_live_lease_can_checkpoint_renew_and_commit_after_takeover()
    {
        using var first = await FileWorker.CreateAsync([], _environment.Settings);
        using var second = await FileWorker.CreateAsync([], _environment.Settings);
        await using var a = first.Services.CreateAsyncScope();
        await using var b = second.Services.CreateAsyncScope();
        var queues = new[] { a.ServiceProvider.GetRequiredService<FileTaskQueue>(),
            b.ServiceProvider.GetRequiredService<FileTaskQueue>() };
        var tasks = a.ServiceProvider.GetRequiredService<IRepository<FileTask, Guid>>();
        using (var unit = a.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(true, true))
        {
            await tasks.InsertAsync(new FileTask(Guid.NewGuid(), Guid.NewGuid()));
            await unit.CompleteAsync();
        }

        var lease = TimeSpan.FromSeconds(2);
        var attempts = await Task.WhenAll(queues.Select(q => q.ClaimAsync(FileTaskGroup.Archive, 1, lease, default)));
        var original = Assert.Single(attempts.SelectMany(batch => batch));
        var owner = attempts[0].Length == 1 ? 0 : 1;
        var holder = queues[owner];
        var successor = queues[1 - owner];
        Assert.True(await holder.CommitAsync(original, _ => Task.CompletedTask, default, "page-4"));
        Assert.True(await holder.RenewAsync(original, TimeSpan.FromMilliseconds(200), default));
        await Task.Delay(350);
        Assert.False(await holder.RenewAsync(original, lease, default));
        var current = Assert.Single(await successor.ClaimAsync(FileTaskGroup.Archive, 1, lease, default));
        Assert.Equal(original.Id, current.Id);
        Assert.Equal("page-4", current.Progress);
        tasks = (owner == 0 ? a : b).ServiceProvider.GetRequiredService<IRepository<FileTask, Guid>>();
        Assert.False(await holder.CommitAsync(original,
            ct => tasks.InsertAsync(new FileTask(Guid.NewGuid(), Guid.NewGuid()), cancellationToken: ct), default));
        Assert.True(await successor.CommitAsync(current, _ => Task.CompletedTask, default));
        Assert.False(await holder.CommitAsync(original, _ => Task.CompletedTask, default));
        Assert.Empty(await successor.ClaimAsync(FileTaskGroup.Archive, 1, lease, default));
    }

    [Fact]
    public async Task Seven_groups_have_independent_limits_and_restart_preserves_outstanding_work()
    {
        var groups = Enum.GetValues<FileTaskGroup>();
        var blocked = new ConcurrentDictionary<FileTaskGroup, int>();
        var extra = new ConcurrentDictionary<FileTaskGroup, int>();
        var limits = new Dictionary<FileTaskGroup, int>
        {
            [FileTaskGroup.Archive] = 4, [FileTaskGroup.Recalculate] = 1, [FileTaskGroup.MergeTags] = 1,
            [FileTaskGroup.Thumbnail] = 2, [FileTaskGroup.BatchFiles] = 2, [FileTaskGroup.Cleanup] = 1,
            [FileTaskGroup.UploadMerge] = 2
        };
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var nacos = builder.Build();
        nacos.MapPost("/nacos/v3/auth/user/login", () => new { accessToken = "test" });
        var archiveLimit = 1;
        nacos.MapGet("/nacos/v3/client/cs/config", (HttpContext context) =>
        {
            var content = context.Request.Query["dataId"] == "archive.json"
                ? System.Text.Json.JsonSerializer.Serialize(new { File = new { Worker = new
                    { Groups = new { Archive = archiveLimit } } } })
                : """{"File":{"Worker":{"PollMilliseconds":100}}}""";
            return new { code = 0, data = new { content, success = true, resultCode = 200, errorCode = 0 } };
        });
        await nacos.StartAsync();
        using var settings = new ConfigurationManager();
        settings.AddConfiguration(_environment.Settings);
        settings["Nacos:Enabled"] = "true";
        settings["Nacos:ServerUrl"] = nacos.Urls.Single() + "/nacos";
        settings["Nacos:NamespaceId"] = "file-test";
        settings["Nacos:Group"] = "NEXUS";
        settings["Nacos:Username"] = "test-reader";
        settings["Nacos:Password"] = Guid.NewGuid().ToString();
        settings["Nacos:DataId"] = "all.json";
        settings["File:Worker:LeaseSeconds"] = "2";
        Task<IHost> WorkerAsync(ConcurrentDictionary<FileTaskGroup, int> observed) =>
            FileWorker.CreateAsync([], settings, configure: services =>
            {
                services.RemoveAll<IFileTaskHandler>();
                foreach (var group in groups)
                    services.AddScoped<IFileTaskHandler>(_ => new BlockedHandler(group, observed));
            });
        using var all = await WorkerAsync(blocked);
        settings["Nacos:DataId"] = "archive.json";
        using var archive = await WorkerAsync(extra);
        archiveLimit = 2;
        async Task SeedAsync(IEnumerable<FileTaskGroup> selected)
        {
            await using var scope = all.Services.CreateAsyncScope();
            using var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(true, true);
            var tasks = scope.ServiceProvider.GetRequiredService<IRepository<FileTask, Guid>>();
            foreach (var group in selected)
                for (var i = 0; i < 7; i++)
                    await tasks.InsertAsync(new FileTask(Guid.NewGuid(), Guid.NewGuid(), group));
            await unit.CompleteAsync();
        }

        await SeedAsync(groups.Except([FileTaskGroup.Archive]));
        await all.StartAsync();
        await archive.StartAsync();
        try
        {
            await UntilAsync(() => blocked.Count == 6);
            await SeedAsync([FileTaskGroup.Archive]);
            await UntilAsync(() => blocked.Values.Sum() >= 13 && !extra.IsEmpty);
            await Task.Delay(2600);
            Assert.Equal(limits.OrderBy(p => p.Key), blocked.OrderBy(p => p.Key));
            Assert.Equal(new KeyValuePair<FileTaskGroup, int>(FileTaskGroup.Archive, 1), Assert.Single(extra));
            await using var scope = archive.Services.CreateAsyncScope();
            var queue = scope.ServiceProvider.GetRequiredService<FileTaskQueue>();
            Assert.Equal(2, (await queue.ClaimAsync(FileTaskGroup.Archive, 7, TimeSpan.FromSeconds(5), default)).Length);
        }
        finally
        {
            await archive.StopAsync();
            await all.StopAsync();
        }

        await Task.Delay(2300);
        extra.Clear();
        using var restarted = await WorkerAsync(extra);
        await restarted.StartAsync();
        await UntilAsync(() => extra.GetValueOrDefault(FileTaskGroup.Archive) == 2);
        await restarted.StopAsync();
    }

    [Fact]
    public async Task Transient_failure_waits_for_backoff_but_business_conflict_is_terminal()
    {
        using var host = await FileWorker.CreateAsync([], _environment.Settings, configure: services =>
        {
            services.RemoveAll<IFileTaskHandler>();
            services.AddScoped<IFileTaskHandler, FailingHandler>();
        });
        await using var scope = host.Services.CreateAsyncScope();
        var units = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
        var tasks = scope.ServiceProvider.GetRequiredService<IRepository<FileTask, Guid>>();
        using (var unit = units.Begin(true, true))
        {
            await tasks.InsertAsync(new FileTask(Guid.NewGuid(), Guid.Empty));
            await tasks.InsertAsync(new FileTask(Guid.NewGuid(), Guid.NewGuid()));
            await unit.CompleteAsync();
        }
        await host.StartAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            List<FileTask> results;
            do
            {
                await Task.Delay(100, timeout.Token);
                using var read = units.Begin(true, false);
                results = await tasks.GetListAsync();
            } while (results.Any(task => task.LastError == null));
            var conflict = results.Single(t => t.TargetId == Guid.Empty);
            Assert.Equal("Failed", conflict.Status);
            Assert.Equal(0, conflict.RetryCount);
            Assert.Equal("Test:Conflict", conflict.LastError);
            var transient = results.Single(t => t.TargetId != Guid.Empty);
            Assert.Equal("Pending", transient.Status);
            Assert.Equal(1, transient.RetryCount);
            Assert.True(transient.AvailableAt > DateTime.UtcNow);
            Assert.Equal("HttpRequestException", transient.LastError);
        }
        finally
        {
            await host.StopAsync();
        }
    }

    private sealed class FailingHandler : IFileTaskHandler
    {
        public FailingHandler()
        {
        }

        public FileTaskGroup GetGroup() => FileTaskGroup.Archive;

        public Task PrepareAsync(FileTask task, CancellationToken ct) => Task.CompletedTask;

        public Task CommitAsync(FileTask task, CancellationToken ct)
        {
            if (task.TargetId == Guid.Empty) throw new Volo.Abp.BusinessException("Test:Conflict");
            throw new HttpRequestException("network outage", new System.Net.Sockets.SocketException());
        }
    }

    private static async Task UntilAsync(Func<bool> ready)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (!ready()) await Task.Delay(50, timeout.Token);
    }

    private sealed class BlockedHandler : IFileTaskHandler
    {
        private readonly FileTaskGroup _group;
        private readonly ConcurrentDictionary<FileTaskGroup, int> _observed;

        public BlockedHandler(FileTaskGroup group, ConcurrentDictionary<FileTaskGroup, int> observed)
        {
            _group = group;
            _observed = observed;
        }

        public FileTaskGroup GetGroup() => _group;

        public async Task PrepareAsync(FileTask task, CancellationToken ct)
        {
            _observed.AddOrUpdate(_group, 1, (_, n) => n + 1);
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        }

        public Task CommitAsync(FileTask task, CancellationToken ct) => Task.CompletedTask;
    }
}
