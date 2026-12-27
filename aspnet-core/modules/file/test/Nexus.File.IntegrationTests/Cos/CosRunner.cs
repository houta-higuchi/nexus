using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Nexus.File.Worker;
using Npgsql;

namespace Nexus.File.IntegrationTests.Cos;

// 常规 VSTest 不经过 Main。直接运行测试程序集时也必须显式开启。
internal static class CosRunner
{
    public static async Task<int> Main(string[] args)
    {
        if (args is not (["--cos-smoke"] or ["--cos-acceptance"] or ["--cos-worker"] or ["--cos-cleanup"])) return 2;
        var report = Console.Out;
        Console.SetOut(TextWriter.Null);
        Console.SetError(TextWriter.Null);
        try
        {
            static string Get(string key) => Environment.GetEnvironmentVariable(key) ?? "";
            var acceptance = args[0] == "--cos-acceptance";
            var cleanup = args[0] == "--cos-cleanup";
            if ((acceptance || cleanup) && Get("NEXUS_FILE_COS_ACCEPTANCE") != "isolated-shanghai")
                throw new InvalidOperationException();
            var target = new CosTarget(Get("NEXUS_FILE_COS_SMOKE"), Get("COS_TEST_BUCKET"), Get("COS_TEST_PEERS"),
                Environment.GetEnvironmentVariables().Keys.Cast<string>().Any(key =>
                    key.ToUpperInvariant() is "HTTP_PROXY" or "HTTPS_PROXY" or "ALL_PROXY" or "NEXUS_FILE_TEST_S3" or "S3_URL" or "S3_BUCKET" ||
                    key.StartsWith("AWS_", StringComparison.OrdinalIgnoreCase)));
            if (args[0] == "--cos-worker" || cleanup)
            {
                if (!Console.IsInputRedirected || !Console.IsOutputRedirected) return 2;
                var connection = await Console.In.ReadLineAsync();
                var key = await Console.In.ReadLineAsync();
                if (connection == null || new NpgsqlConnectionStringBuilder(connection).Host is not ("127.0.0.1" or "localhost")
                    || key == null || Convert.FromBase64String(key).Length != 32) return 2;
                var settings = new ConfigurationBuilder().AddInMemoryCollection().Build();
                settings["ConnectionStrings:File"] = connection;
                settings["File:StorageKey"] = key;
                settings["Nacos:Enabled"] = "false";
                target.Configure(settings);
                if (cleanup)
                {
                    var root = await Console.In.ReadLineAsync();
                    if (root == null || !Path.IsPathFullyQualified(root) ||
                        !Path.GetFileName(root).StartsWith("nexus-file-api-", StringComparison.Ordinal) ||
                        !await IsTestDatabaseAsync(connection, root, target)) return 2;
                    settings["File:DiskRoot"] = root;
                    settings["File:Worker:Groups:UploadMerge"] = "0";
                    settings["File:Worker:Groups:Cleanup"] = "1";
                }
                await target.CheckDnsAsync();
                using var network = new CosNetwork(target, cleanup);
                using var host = await FileWorker.CreateAsync([], settings);
                await host.StartAsync();
                await Console.In.ReadLineAsync();
                await host.StopAsync();
                report.WriteLine(network.Evidence());
                return 0;
            }

            var access = Get("COS_TEST_ACCESS");
            var secret = Get("COS_TEST_SECRET");
            var inventory = new CosInventory(target, access, secret);
            await target.CheckDnsAsync();
            report.WriteLine("preflight");
            await inventory.CheckAsync();
            var smoke = new CosSmoke(target, report);
            try
            {
                await smoke.InitializeAsync();
                using var network = new CosNetwork(target);
                try
                {
                    await smoke.TestAsync(access, secret, inventory, network, acceptance);
                }
                finally
                {
                    report.WriteLine("cleanup");
                    await inventory.CleanAsync(network);
                    report.WriteLine("cleanup OK");
                }
            }
            finally
            {
                await smoke.DisposeAsync();
            }
            report.WriteLine(acceptance ? "T07 extended scenarios OK" : "T07 first smoke OK");
            return 0;
        }
        catch
        {
            report.WriteLine("BLOCKED/FAILED");
            return 1;
        }
    }

    // 清理组会扫描整库。启动前核对本轮临时磁盘和唯一专用测试位置，不能只凭回环连接放行。
    private static async Task<bool> IsTestDatabaseAsync(string connection, string root, CosTarget target)
    {
        await using var database = new NpgsqlConnection(connection);
        await database.OpenAsync();
        await using var check = new NpgsqlCommand("""
            SELECT count(*) = 2
                AND count(*) FILTER (WHERE "Provider" = 'Disk' AND "RootSetting" = 'File:DiskRoot'
                    AND "BoundLocation" = $1 AND "IsDefault") = 1
                AND count(*) FILTER (WHERE "Provider" = 'S3' AND "RootSetting" = 'File:Locations:cos'
                    AND "BoundLocation" = $2 AND "Status" = 'Draining') = 1
            FROM "StorageInstances"
            """, database);
        check.Parameters.Add(new NpgsqlParameter<string> { TypedValue = root });
        check.Parameters.Add(new NpgsqlParameter<string> { TypedValue = $"https://{CosTarget.Domain}/{target.Bucket}" });
        return await check.ExecuteScalarAsync() is true;
    }

    public static Process StartWorker(string directory, bool cleanup)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = directory, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, UseShellExecute = false
        };
        start.ArgumentList.Add(typeof(CosRunner).Assembly.Location);
        start.ArgumentList.Add(cleanup ? "--cos-cleanup" : "--cos-worker");
        start.Environment.Clear();
        foreach (var name in new[] { "HOME", "PATH", "DOTNET_ROOT", "DOTNET_PROCESSOR_COUNT", "SystemRoot",
                     "NEXUS_FILE_COS_SMOKE", "COS_TEST_BUCKET", "COS_TEST_PEERS" })
            start.Environment[name] = Environment.GetEnvironmentVariable(name);
        if (cleanup)
            start.Environment["NEXUS_FILE_COS_ACCEPTANCE"] = Environment.GetEnvironmentVariable("NEXUS_FILE_COS_ACCEPTANCE");
        return Process.Start(start)!;
    }
}
