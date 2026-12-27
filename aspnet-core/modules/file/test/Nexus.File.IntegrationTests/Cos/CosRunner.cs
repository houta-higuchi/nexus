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
        if (args is not (["--cos-smoke"] or ["--cos-worker"])) return 2;
        var report = Console.Out;
        Console.SetOut(TextWriter.Null);
        Console.SetError(TextWriter.Null);
        try
        {
            static string Get(string key) => Environment.GetEnvironmentVariable(key) ?? "";
            var target = new CosTarget(Get("NEXUS_FILE_COS_SMOKE"), Get("COS_TEST_BUCKET"), Get("COS_TEST_PEERS"),
                Environment.GetEnvironmentVariables().Keys.Cast<string>().Any(key =>
                    key.ToUpperInvariant() is "HTTP_PROXY" or "HTTPS_PROXY" or "ALL_PROXY" or "NEXUS_FILE_TEST_S3" ||
                    key.StartsWith("AWS_", StringComparison.OrdinalIgnoreCase)));
            if (args[0] == "--cos-worker")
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
                await target.CheckDnsAsync();
                using var network = new CosNetwork(target);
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
                    await smoke.TestAsync(access, secret, inventory, network);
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
            report.WriteLine("T07 first smoke OK");
            return 0;
        }
        catch
        {
            report.WriteLine("BLOCKED/FAILED");
            return 1;
        }
    }

    public static Process StartWorker(string directory)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = directory, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, UseShellExecute = false
        };
        start.ArgumentList.Add(typeof(CosRunner).Assembly.Location);
        start.ArgumentList.Add("--cos-worker");
        start.Environment.Clear();
        foreach (var name in new[] { "HOME", "PATH", "DOTNET_ROOT", "DOTNET_PROCESSOR_COUNT", "SystemRoot",
                     "NEXUS_FILE_COS_SMOKE", "COS_TEST_BUCKET", "COS_TEST_PEERS" })
            start.Environment[name] = Environment.GetEnvironmentVariable(name);
        return Process.Start(start)!;
    }
}
