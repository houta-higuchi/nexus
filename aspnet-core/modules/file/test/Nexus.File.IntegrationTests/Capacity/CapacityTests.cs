using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.HttpApi.Host;
using Nexus.File.IntegrationTests.Fixtures;
using Npgsql;
using Xunit;

namespace Nexus.File.IntegrationTests.Capacity;

public sealed class CapacityTests : FileApiTestBase
{
    private sealed class CapacityFactAttribute : FactAttribute
    {
        public CapacityFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("NEXUS_FILE_CAPACITY") == null)
                Skip = "仅在独立 PostgreSQL 16 上运行容量验证。";
        }
    }

    private readonly int _count;
    private readonly int _minimumFreeGiB;
    private readonly string _disk;

    public CapacityTests()
    {
        _disk = Environment.GetEnvironmentVariable("NEXUS_FILE_DISK")!;
        var mode = Environment.GetEnvironmentVariable("NEXUS_FILE_CAPACITY");
        _minimumFreeGiB = mode == "ci" ? 1 : 10;
        _count = mode switch
        {
            "ci" => 10_000,
            "full" => 10_000_000,
            _ => 100_000
        };
    }

    public override async Task InitializeAsync()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NEXUS_TEST_PG_CONNECTION"))
        {
            CommandTimeout = 180, MaxPoolSize = 120
        };
        Assert.Equal("127.0.0.1", connection.Host);
        Assert.Equal("nexus_file", connection.Database);
        Assert.Equal(Environment.GetEnvironmentVariable("PGPORT"), connection.Port.ToString());
        Assert.Matches("^test_[0-9a-f]{12}$", connection.Username);
        var settings = _environment.Settings;
        settings["ConnectionStrings:File"] = connection.ConnectionString;
        Assert.True(await ScalarAsync("""
            SELECT current_setting('server_version_num')::int / 10000 = 16
                AND inet_server_addr() = '127.0.0.1' AND current_setting('is_superuser') = 'off'
                AND current_setting('fsync')='on' AND current_setting('synchronous_commit')='on'
            """) is true);
        settings["File:DiskRoot"] = _disk;
        settings["Nacos:Enabled"] = "false";
        settings["Issuer"] = "https://auth.example.test/";
        settings["Logging:LogLevel:Default"] = "Warning";
        if (await ScalarAsync("SELECT NOT EXISTS (SELECT FROM pg_stat_user_tables)") is true)
            await DbMigrator.Bootstrap.RunAsync(settings, "file");
        var api = await FileHost.CreateAsync(["--environment", "Testing", "--urls", "http://127.0.0.1:0"],
            settings, web => web.ConfigureServices(services =>
            {
                services.AddSingleton<IStartupFilter>(new SimultaneousRequests());
                services.AddHttpClient("Issuer").ConfigurePrimaryHttpMessageHandler(() => new SessionEndpoint());
            }));
        await _environment.StartHostAsync(api);
        _client = new HttpClient { BaseAddress = new Uri(api.Urls.Single()), Timeout = TimeSpan.FromMinutes(5) };
        Login("alice");
    }

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var db = new NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand(sql, db);
        return await command.ExecuteScalarAsync();
    }

    [CapacityFact]
    public async Task Load_historical_and_daily_files()
    {
        Assert.Equal(0L, await ScalarAsync("""SELECT count(*) FROM "Files" """));
        var folder = await ReadAsync(await _client.PostAsJsonAsync("/api/file/directories", new { name = "历史" }));
        var directoryId = folder.GetProperty("id").GetGuid();
        var tag = await ReadAsync(await _client.PostAsJsonAsync("/api/file/tags", new { name = "报告", type = "Normal" }));
        await UploadAsync("seed", new { fileName = "z" });
        await ScalarAsync("""UPDATE "Files" SET "CreationTime"=now()-interval '2 days' """);
        await SeedAsync(directoryId, tag.GetProperty("id").GetGuid());
        Assert.Equal((long)_count / 100, await ScalarAsync("""
            SELECT count(*) FROM "Files" WHERE "CreationTime">now()-interval '1 day'
            """));
        Assert.Equal((long)_count + _count/100, await ScalarAsync("""
            SELECT count(*) FROM "Files" f JOIN "FileVersions" v
              ON v."Id"=f."CurrentVersionId" AND v."FileId"=f."Id" AND v."VersionNumber"=f."CurrentVersionNumber"
            """));
        foreach (var number in new[] { 1, 2, _count / 1000 })
        {
            var timer = Stopwatch.StartNew();
            var page = await ReadAsync(await _client.GetAsync($"/api/file/files?directoryId={directoryId}&pageSize=100&page={number}"));
            Assert.Equal(_count / 10, page.GetProperty("total").GetInt32());
            var rows = page.GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(Enumerable.Range((number-1)*100+1,100).Select(i => i.ToString("D8")),
                rows.Select(x => x.GetProperty("fileName").GetString()));
            if (number == 1) Assert.Equal(50, rows[0].GetProperty("tags").GetArrayLength());
            Log($"page={number} ms={timer.Elapsed.TotalMilliseconds:F1}");
        }
    }

    private static void Log(string message)
    {
        var path = Environment.GetEnvironmentVariable("NEXUS_FILE_METRICS")!;
        System.IO.File.AppendAllText(path, $"{DateTime.UtcNow:O} {message}{Environment.NewLine}");
    }

    private async Task SnapshotAsync(string stage)
    {
        var free = new DriveInfo(_disk).AvailableFreeSpace;
        Log($"{stage} free={free} " + await ScalarAsync("""
            SELECT json_build_object('db',pg_database_size(current_database()),
              'wal',(SELECT wal_bytes FROM pg_stat_wal),
              'temp',(SELECT temp_bytes FROM pg_stat_database WHERE datname=current_database()),
              'relations',(SELECT json_object_agg(relname, pg_total_relation_size(relid))
                FROM pg_stat_user_tables WHERE pg_total_relation_size(relid)>1000000))::text
            """));
        Assert.True(free > (_minimumFreeGiB * 1024L * 1024 * 1024),
            $"剩余空间不超过 {_minimumFreeGiB} GiB，停止测试");
    }

    private async Task SeedAsync(Guid folder, Guid tag)
    {
        var day = _count / 100;
        await SnapshotAsync($"start count={_count}");
        await ScalarAsync("""
            INSERT INTO "Tags" ("Id","Name","NormalizedName","IsEnabled","Type")
            SELECT gen_random_uuid(),'T'||n,'T'||n,true,'Normal' FROM generate_series(1,49) n
            """);
        var timer = Stopwatch.StartNew();
        for (var start = 1; start <= _count + day; start += day)
        {
            if (start == _count + 1) await SnapshotAsync($"history seconds={timer.Elapsed.TotalSeconds:F2}");
            var batch = Stopwatch.StartNew();
            var end = start + day - 1;
            // 首次真实上传占历史总数一个名额。连续 UUID 便于独立推算分页和断点。
            await ScalarAsync($$"""
                CREATE TEMP TABLE sample ON COMMIT DROP AS SELECT n,
                    ('10000000000000000000'||lpad(n::text,12,'0'))::uuid fid,
                    ('20000000000000000000'||lpad(n::text,12,'0'))::uuid vid,
                    ('30000000000000000000'||lpad(n::text,12,'0'))::uuid link
                FROM generate_series({{start}},{{end}}) n WHERE n <> {{_count}};
                INSERT INTO "Files" ("Id","Name","Properties","CurrentVersionId","CurrentVersionNumber",
                    "TagRevision","ExtraProperties","ConcurrencyStamp","CreationTime")
                SELECT fid,lpad(n::text,8,'0'), '{}',vid,1,(n<={{_count/2}})::int,'{}',replace(fid::text,'-',''),
                    CASE WHEN n>{{_count}} THEN now() ELSE now()-interval '2 days' END FROM sample;
                INSERT INTO "FileVersions" ("Id","FileId","VersionNumber","BlobId","OriginalFileName","Extension","ContentType","CreationTime")
                SELECT vid,fid,1,(SELECT "Id" FROM "Blobs"),'report.txt','.txt','text/plain',
                    CASE WHEN n>{{_count}} THEN now() ELSE now()-interval '2 days' END FROM sample;
                INSERT INTO "FileTags" ("Id","FileId","TagId","Type")
                SELECT fid,fid,'{{tag}}','Normal' FROM sample WHERE n<={{_count/2}};
                INSERT INTO "FileDirectories" ("Id","FileId","DirectoryId")
                SELECT link,fid,'{{folder}}' FROM sample WHERE n<={{_count/10}};
                INSERT INTO "FileDirectorySources" ("Id","FileDirectoryId","FileId","SourceType")
                SELECT link,link,fid,'Manual' FROM sample WHERE n<={{_count/10}};
                """);
            Log($"seed end={end} seconds={batch.Elapsed.TotalSeconds:F3}");
            if (end % (_count / 10) == 0) await SnapshotAsync($"after {end}");
        }
        await ScalarAsync("""
            INSERT INTO "FileTags" ("Id","FileId","TagId","Type")
            SELECT gen_random_uuid(),'10000000-0000-0000-0000-000000000001',"Id",'Normal' FROM "Tags" WHERE "Name"<>'报告'
            """);
        await ScalarAsync("ANALYZE");
        await SnapshotAsync($"seed seconds={timer.Elapsed.TotalSeconds:F2}");
    }

    [CapacityFact]
    public async Task Recover_archive_while_accepting_live_uploads()
    {
        var root = await ReadAsync(await _client.PostAsJsonAsync("/api/file/directories", new { name = "归档" }));
        var live = await ReadAsync(await _client.PostAsJsonAsync("/api/file/tags", new { name = "实时", type = "Normal" }));
        async Task<Guid> EnableAsync(string name, Guid tagId)
        {
            var rule = await ReadAsync(await _client.PostAsJsonAsync("/api/file/archive-rules",
                new { name, rootDirectoryId = root.GetProperty("id"), tagIds = new[] { tagId }, isEnabled = true }));
            return rule.GetProperty("id").GetGuid();
        }
        var liveRule = await EnableAsync("实时", live.GetProperty("id").GetGuid());
        var historical = await EnableAsync("历史", (Guid)(await ScalarAsync("""SELECT "Id" FROM "Tags" WHERE "Name"='报告' """))!);
        var task = (Guid)(await ScalarAsync($"""SELECT "Id" FROM "FileTasks" WHERE "FileId"='{historical}' """))!;
        var path = $"/api/file/tasks/{task}";
        var settings = _environment.Settings;
        settings["File:Worker:LeaseSeconds"] = "9";
        settings["File:Worker:PollMilliseconds"] = "200";
        settings["File:Worker:Groups:Recalculate"] = "1";
        settings["File:Worker:Groups:Archive"] = "4";
        await using var blocker = new NpgsqlConnection(settings["ConnectionStrings:File"]);
        await blocker.OpenAsync();
        await using var hold = await blocker.BeginTransactionAsync();
        await using var command = new NpgsqlCommand("""
            SELECT "Id" FROM "Files" WHERE "Id"='10000000-0000-0000-0000-000000000751' FOR UPDATE
            """, blocker);
        Assert.NotNull(await command.ExecuteScalarAsync());
        await ScalarAsync($"""
            CREATE TABLE archive_ms (ms float);
            CREATE FUNCTION archive_sample() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                INSERT INTO archive_ms VALUES (extract(epoch FROM clock_timestamp()-transaction_timestamp())*1000);
                RETURN NULL;
            END $$;
            CREATE CONSTRAINT TRIGGER sample_source AFTER INSERT ON "FileDirectorySources" DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW WHEN (NEW."RuleId"='{historical}' AND right(NEW."FileId"::text,3)='000')
                EXECUTE FUNCTION archive_sample();
            """);
        var timer = Stopwatch.StartNew();
        await WithWorkerAsync(async process =>
        {
            await UntilAsync(process, async () => await ScalarAsync($"""
                SELECT EXISTS (SELECT FROM pg_stat_activity WHERE {blocker.ProcessID}=ANY(pg_blocking_pids(pid)))
                """) is true);
            var progress = await ReadAsync(await _client.GetAsync(path));
            Assert.Equal(500, progress.GetProperty("processed").GetInt32());
            Assert.Equal(750L, await ScalarAsync($"""SELECT count(*) FROM "FileDirectorySources" WHERE "RuleId"='{historical}' """));
            Log("checkpoint=500 committed=750");
            var liveTime = Stopwatch.StartNew();
            var fresh = await UploadAsync("live", new { tags = new[] { new { name = "实时" } } });
            var id = fresh.GetProperty("fileId").GetGuid();
            await UntilAsync(process, async () => await ScalarAsync($"""
                SELECT "Status"='Completed' FROM "FileTasks" WHERE "Type"='Archive' AND "FileId"='{id}'
                """) is true);
            var sources = await ReadAsync(await _client.GetAsync($"/api/file/files/{id}/sources"));
            Assert.Equal(liveRule, Assert.Single(sources.GetProperty("items").EnumerateArray()).GetProperty("ruleId").GetGuid());
            Assert.Equal(500, (await ReadAsync(await _client.GetAsync(path))).GetProperty("processed").GetInt32());
            Log($"independent=completed ms={liveTime.Elapsed.TotalMilliseconds:F1}");
        });
        // 断开客户端后服务端的 CALL 仍可能继续。等旧租约过期才解除行锁。
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (await ScalarAsync($"""SELECT "AvailableAt"<=clock_timestamp() FROM "FileTasks" WHERE "Id"='{task}' """) is not true)
            await Task.Delay(200, limit.Token);
        await hold.RollbackAsync();
        Log("expired, restarting");
        await WithWorkerAsync(async process =>
        {
            var last = 500;
            var next = _count / 100;
            await UntilAsync(process, async () =>
            {
                var current = await ReadAsync(await _client.GetAsync(path));
                var processed = current.GetProperty("processed").GetInt32();
                Assert.InRange(processed, last, _count / 2);
                Assert.True(current.GetProperty("status").GetString() != "Failed", current.ToString());
                last = processed;
                if (processed >= next)
                {
                    await SnapshotAsync($"processed={processed} seconds={timer.Elapsed.TotalSeconds:F2}");
                    next += _count / 100;
                }
                return current.GetProperty("status").GetString() == "Completed";
            }, TimeSpan.FromHours(24), _count > 100000 ? 3000 : 300);
            Assert.Equal(_count / 2, last);
            Log($"completed={last} seconds={timer.Elapsed.TotalSeconds:F2}");
            await UntilAsync(process, async () => await ScalarAsync("""
                SELECT NOT EXISTS (SELECT FROM "FileTasks" WHERE "Status"<>'Completed')
                """) is true);
        });
        await TransactionStatsAsync("archive_ms");
        Assert.Equal((long)_count / 2000, await ScalarAsync("SELECT count(*) FROM archive_ms"));
        Assert.Equal(0L, await ScalarAsync("""SELECT count(*) FROM "ArchiveExceptions" """));
        Assert.Equal((long)_count / 2, await ScalarAsync($"""
            SELECT count(*) FROM "FileDirectorySources" WHERE "RuleId"='{historical}'
            """));
        // 目录内文件与关联内规则各有唯一键，命中数等于整组标签数才可排除错配和缺失。
        Assert.Equal((long)_count / 2, await ScalarAsync($"""
            SELECT count(*) FROM "FileDirectorySources" s
            JOIN "FileDirectories" f ON f."Id"=s."FileDirectoryId" AND f."FileId"=s."FileId"
            JOIN "Directories" d ON d."Id"=f."DirectoryId"
            JOIN "FileTags" t ON t."FileId"=f."FileId"
            WHERE s."RuleId"='{historical}' AND d."ParentId"='{root.GetProperty("id")}' AND d."Name"='报告'
                AND t."TagId"=(SELECT "Id" FROM "Tags" WHERE "Name"='报告')
            """));
        Assert.Equal((long)_count / 2, await ScalarAsync($"""
            SELECT count(*) FROM "FileOperationLogs" WHERE "Operation"='Archived' AND "SourceId"='{historical}'
            """));
        Assert.Equal((long)_count / 10, await ScalarAsync("""
            SELECT count(*) FROM "FileDirectorySources" WHERE "SourceType"='Manual'
            """));
        Log("tasks " + await ScalarAsync("""
            SELECT json_build_object('count',count(*),'retries',sum("RetryCount"),
                'failed',count(*) FILTER (WHERE "Status"='Failed'))::text FROM "FileTasks"
            """));
        await SnapshotAsync("verified");
    }

    private async Task WithWorkerAsync(Func<Process, Task> verify)
    {
        using var process = StartMergeWorker("File:DiskRoot", "File:Worker:LeaseSeconds", "File:Worker:PollMilliseconds",
            "File:Worker:Groups:Archive", "File:Worker:Groups:Recalculate", "Logging:LogLevel:Default");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await MeasureAsync("worker", process, () => verify(process));
        }
        finally
        {
            if (!process.HasExited) process.Kill();
            await process.WaitForExitAsync();
        }
    }

    private static async Task UntilAsync(Process process, Func<Task<bool>> ready, TimeSpan? timeout = null, int delay = 100)
    {
        using var limit = new CancellationTokenSource(timeout ?? TimeSpan.FromMinutes(3));
        while (!await ready())
        {
            Assert.False(process.HasExited);
            await Task.Delay(delay, limit.Token);
        }
    }

    [CapacityFact]
    public async Task Upload_concurrent_ordinary_files_and_large_parts()
    {
        var initial = (long)(await ScalarAsync("""SELECT count(*) FROM "FileVersions" """))!;
        await ScalarAsync("""
            CREATE TABLE publication_ms (ms float);
            CREATE FUNCTION publication_sample() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                INSERT INTO publication_ms VALUES (extract(epoch FROM clock_timestamp()-transaction_timestamp())*1000);
                RETURN NULL;
            END $$;
            CREATE CONSTRAINT TRIGGER publication AFTER INSERT ON "FileVersions" DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW EXECUTE FUNCTION publication_sample();
            """);
        using var current = Process.GetCurrentProcess();
        await MeasureAsync("ordinary", current, UploadOrdinaryAsync);
        Assert.Equal(initial + 100, await ScalarAsync("""SELECT count(*) FROM "FileVersions" """));
        await ScalarAsync("TRUNCATE publication_ms");
        await MeasureAsync("large", current, UploadLargeAsync);
        Assert.Equal(initial + 101, await ScalarAsync("""SELECT count(*) FROM "FileVersions" """));
        await ScalarAsync("""DROP TRIGGER publication ON "FileVersions" """);
        await SnapshotAsync("after transfers");
    }

    private static async Task MeasureAsync(string name, Process process, Func<Task> run)
    {
        using var stop = new CancellationTokenSource();
        var peak = 0L;
        async Task SampleAsync()
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
            try
            {
                do
                {
                    process.Refresh();
                    if (process.HasExited) break;
                    peak = Math.Max(peak, process.WorkingSet64);
                } while (await timer.WaitForNextTickAsync(stop.Token));
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
            }
        }
        var sample = SampleAsync();
        try
        {
            await run();
        }
        finally
        {
            await stop.CancelAsync();
            await sample;
            Log($"{name} rssMaxBytes={peak}");
        }
        Assert.True(peak > 0);
    }

    private async Task UploadOrdinaryAsync()
    {
        var timer = Stopwatch.StartNew();
        var requests = Enumerable.Range(1,100).Select(UploadOneAsync).ToArray();
        try
        {
            var results = await Task.WhenAll(requests);
            timer.Stop();
            Assert.Equal(100, results.Select(r => r.Id).Distinct().Count());
            Log("ordinary " + Stats(results.Select(r => r.Milliseconds)));
            await TransactionStatsAsync("publication_ms");
        }
        finally
        {
            Log($"ordinary seconds={timer.Elapsed.TotalSeconds:F3} failures={requests.Count(r => !r.IsCompletedSuccessfully)}");
        }
    }

    private async Task UploadLargeAsync()
    {
        const long size = 1_073_741_824;
        var latencies = new List<double>();
        var buffer = new byte[8_388_608];
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var timer = Stopwatch.StartNew();
        var session = await CreateAsync(new { }, fileSize: size);
        Assert.Equal(buffer.Length, session.GetProperty("partSize").GetInt32());
        var path = PathOf(session);
        for (var part = 1; part <= 128; part++)
        {
            Array.Fill(buffer, (byte)part);
            digest.AppendData(buffer);
            using var body = new ByteArrayContent(buffer);
            body.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            var start = Stopwatch.GetTimestamp();
            using var result = await _client.PutAsync($"{path}/parts/{part}", body);
            Assert.Equal(HttpStatusCode.NoContent, result.StatusCode);
            latencies.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        var merge = Stopwatch.StartNew();
        var completed = await ReadAsync(await _client.PostAsync(path + "/complete", null));
        timer.Stop();
        merge.Stop();
        Assert.Equal(size, completed.GetProperty("size").GetInt64());
        var fileId = completed.GetProperty("fileId").GetGuid();
        await using var download = await _client.GetStreamAsync($"/api/file/files/{fileId}/download");
        Assert.Equal(digest.GetHashAndReset(), await SHA256.HashDataAsync(download));
        Log($"large seconds={timer.Elapsed.TotalSeconds:F3} completeMs={merge.Elapsed.TotalMilliseconds:F2} failures=0 " + Stats(latencies));
        await TransactionStatsAsync("publication_ms");
    }

    private async Task<(Guid Id, double Milliseconds)> UploadOneAsync(int n)
    {
        using var client = new HttpClient { BaseAddress = _client.BaseAddress, Timeout = _client.Timeout };
        client.DefaultRequestHeaders.Authorization = _client.DefaultRequestHeaders.Authorization;
        client.DefaultRequestHeaders.Add("X-Capacity", "100");
        var bytes = new byte[262144];
        Array.Fill(bytes, (byte)n);
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "file", $"{n}.bin");
        var timer = Stopwatch.StartNew();
        var result = await ReadAsync(await client.PostAsync("/api/file/files", form));
        Assert.Equal(bytes.Length, result.GetProperty("size").GetInt32());
        Assert.Equal(1, result.GetProperty("version").GetInt32());
        return (result.GetProperty("fileId").GetGuid(), timer.Elapsed.TotalMilliseconds);
    }

    private static string Stats(IEnumerable<double> values)
    {
        var rows = values.Order().ToArray();
        double Percentile(double p) => rows[(int)Math.Ceiling(rows.Length*p)-1];
        return $"n={rows.Length} p50={Percentile(.5):F3} p95={Percentile(.95):F3} max={rows[^1]:F3}";
    }

    private async Task TransactionStatsAsync(string table)
    {
        Log(table + " " + await ScalarAsync($"""
            SELECT json_build_object('n',count(*),'p50',percentile_disc(.5) within group(order by ms),
                'p95',percentile_disc(.95) within group(order by ms),'max',max(ms))::text FROM {table}
            """));
    }

    private sealed class SimultaneousRequests : IStartupFilter
    {
        private readonly TaskCompletionSource _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        public SimultaneousRequests()
        {
        }

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, proceed) =>
            {
                if (context.Request.Headers.ContainsKey("X-Capacity"))
                {
                    if (Interlocked.Increment(ref _arrived) == 100) _gate.SetResult();
                    await _gate.Task.WaitAsync(TimeSpan.FromSeconds(60), context.RequestAborted);
                }
                await proceed(context);
            });
            next(app);
        };
    }
}
