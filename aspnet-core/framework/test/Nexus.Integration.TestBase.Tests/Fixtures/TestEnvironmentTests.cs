using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Nexus.Integration.TestBase.Fixtures;
using Npgsql;
using StackExchange.Redis;
using Xunit;

namespace Nexus.Integration.TestBase.Tests.Fixtures;

public sealed class TestEnvironmentTests
{
    public TestEnvironmentTests()
    {
    }

    [Fact]
    public async Task CancellationStopsHostsInReverseOrderAsync()
    {
        var stopped = new List<string>();
        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await using var environment = new TestEnvironment();
            foreach (var site in new[] { "first", "second" })
            {
                var builder = WebApplication.CreateBuilder();
                builder.WebHost.UseTestServer();
                var host = builder.Build();
                host.MapGet("/", () => site);
                host.Lifetime.ApplicationStopped.Register(() => stopped.Add(site));
                await environment.StartHostAsync(host);
                using var client = host.GetTestClient();
                Assert.Equal(site, await client.GetStringAsync("/"));
            }
            throw new OperationCanceledException();
        });
        Assert.Equal(["second", "first"], stopped);
    }

    [Fact]
    public async Task IndependentEnvironmentsKeepDatabaseAndCacheWritesPrivateAsync()
    {
        await using var first = new TestEnvironment();
        await using var second = new TestEnvironment();
        await WriteAndCheckAsync(first, "first");
        await WriteAndCheckAsync(second, "second");
        await CheckAsync(first, "first");
    }

    private static async Task WriteAndCheckAsync(TestEnvironment environment, string value)
    {
        await environment.StartPostgreSqlAsync(async settings =>
        {
            await using var database = new NpgsqlConnection(settings.GetConnectionString("Default"));
            await database.OpenAsync();
            await using var schema = new NpgsqlCommand("CREATE TABLE probe (value text)", database);
            await schema.ExecuteNonQueryAsync();
            await using var insert = new NpgsqlCommand("INSERT INTO probe VALUES ($1)", database);
            insert.Parameters.AddWithValue(value);
            await insert.ExecuteNonQueryAsync();
        });
        await environment.StartRedisAsync();
        using var cache = await ConnectionMultiplexer.ConnectAsync(environment.Settings.GetConnectionString("Redis")!);
        Assert.True(await cache.GetDatabase().StringSetAsync("probe", value, when: When.NotExists));
        await CheckAsync(environment, value);
    }

    private static async Task CheckAsync(TestEnvironment environment, string value)
    {
        await using var database = new NpgsqlConnection(environment.Settings.GetConnectionString("Default"));
        await database.OpenAsync();
        await using var query = new NpgsqlCommand("SELECT value FROM probe", database);
        Assert.Equal(value, await query.ExecuteScalarAsync());

        using var cache = await ConnectionMultiplexer.ConnectAsync(environment.Settings.GetConnectionString("Redis")!);
        Assert.Equal(value, (string?)await cache.GetDatabase().StringGetAsync("probe"));
    }
}
