using System.Diagnostics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Integration.TestBase.Observability;
using Nexus.Observability.Configuration;
using Nexus.Observability.Extensions;
using Npgsql;
using Xunit;

namespace Nexus.Observability.Tests.PostgreSql;

[CollectionDefinition("PostgreSql", DisableParallelization = true)]
[Collection("PostgreSql")]
public sealed class PostgreSqlTests
{
    public PostgreSqlTests()
    {
    }

    [Fact]
    public async Task Each_driver_command_produces_one_child_and_one_observationAsync()
    {
        await using var environment = new TestEnvironment();
        await environment.StartPostgreSqlAsync();
        await using var connection = new NpgsqlConnection(environment.Settings["ConnectionStrings:Default"]);
        await connection.OpenAsync();
        await using var db = new Database(new DbContextOptionsBuilder<Database>().UseNpgsql(connection).Options);
        await db.Database.ExecuteSqlRawAsync("CREATE TEMP TABLE items (id int PRIMARY KEY, label text)");
        await db.Database.ExecuteSqlRawAsync("INSERT INTO items VALUES (1, 'secret-row'), (2, 'secret-row')");
        await using var receiver = await OtlpReceiver.StartAsync();
        var builder = Host.CreateApplicationBuilder();
        receiver.Configure(builder.Configuration, "nexus-worker");
        builder.Services.AddNexusObservability(builder.Configuration);
        builder.Services.ConfigureNexusTelemetry(policy => policy.AllowOperation("sample.parent"));
        using (var host = builder.Build())
        {
            await host.StartAsync();
            using var source = new ActivitySource("Nexus.Sample");
            using (source.StartActivity("sample.parent"))
            {
                var label = "secret-row";
                Assert.Equal(2, await db.Set<Item>().Where(i => i.Label == label).CountAsync());
                Assert.Equal(2, await db.Set<Item>().Where(i => i.Label == label)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(i => i.Label, "changed")));
                await using var command = new NpgsqlCommand("SELECT $1::text", connection);
                command.Parameters.AddWithValue("secret-raw");
                Assert.Equal("secret-raw", await command.ExecuteScalarAsync());
            }
            await host.StopAsync();
        }
        var parent = Assert.Single(receiver.Spans, span => span.Name == "sample.parent");
        var queries = receiver.Spans.Where(span => span.Kind == 3).ToArray();
        Assert.Equal(3, queries.Length);
        Assert.All(queries, span => Assert.Equal(parent.SpanId, span.ParentSpanId));
        Assert.Equal(2, queries.Count(span => span.Name == "SELECT"));
        Assert.Single(queries, span => span.Name == "UPDATE");
        var count = receiver.Instruments.Last(m => m.Name == "nexus.postgresql.commands");
        Assert.Equal(3, count.Sum.Points.Sum(point => point.Integer));
        Assert.All(count.Sum.Points, point => Assert.DoesNotContain(point.Attributes,
            attribute => attribute.Key.StartsWith("db.query.", StringComparison.Ordinal)));
        Assert.All(receiver.Payloads, bytes => Assert.DoesNotContain("secret-", Encoding.UTF8.GetString(bytes)));
    }

    [Fact]
    public async Task Slow_and_failed_queries_retain_transaction_semantics_and_export_safe_fieldsAsync()
    {
        await using var environment = new TestEnvironment();
        await environment.StartPostgreSqlAsync();
        var settings = new NpgsqlConnectionStringBuilder(environment.Settings["ConnectionStrings:Default"])
        {
            ApplicationName = "secret-connection",
            IncludeErrorDetail = true
        };
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync();
        await using var create = new NpgsqlCommand("CREATE TEMP TABLE items (label text)", connection);
        await create.ExecuteNonQueryAsync();
        await using var receiver = await OtlpReceiver.StartAsync();
        await using var unsampled = await OtlpReceiver.StartAsync();
        using (var host = BuildHost(receiver, "1"))
        using (var other = BuildHost(unsampled, "0"))
        {
            await host.StartAsync();
            await other.StartAsync();
            using (host.Services.GetRequiredService<TelemetryHost>().Enter())
            {
                await using var transaction = await connection.BeginTransactionAsync();
                await using var write = new NpgsqlCommand("INSERT INTO items VALUES ($1)", connection, transaction);
                write.Parameters.AddWithValue("secret-parameter");
                Assert.Equal(1, await write.ExecuteNonQueryAsync());
                await using var slow = new NpgsqlCommand("SELECT pg_sleep($1)", connection, transaction);
                slow.Parameters.AddWithValue(1.05);
                await slow.ExecuteNonQueryAsync();
                var logging = host.Services.GetRequiredService<ILoggerFactory>();
                await using var db = new Database(new DbContextOptionsBuilder<Database>()
                    .UseNpgsql(connection).UseLoggerFactory(logging).Options);
                await db.Database.UseTransactionAsync(transaction);
                var error = await Assert.ThrowsAsync<PostgresException>(() =>
                    db.Database.ExecuteSqlRawAsync("SELECT 'secret-exception'::int"));
                Assert.Equal("22P02", error.SqlState);
                Assert.Contains("secret-exception", error.Message);
                logging.CreateLogger("Nexus.Sample")
                    .LogError(error, "Database operation failed");
                await transaction.RollbackAsync();
            }
            using (other.Services.GetRequiredService<TelemetryHost>().Enter())
            {
                await using var check = new NpgsqlCommand("SELECT count(*) FROM items", connection);
                Assert.Equal(0L, await check.ExecuteScalarAsync());
            }
            await other.StopAsync();
            await host.StopAsync();
        }
        Assert.Empty(unsampled.Spans);
        var checkCount = unsampled.Instruments.Last(m => m.Name == "nexus.postgresql.commands");
        Assert.Equal(1, Assert.Single(checkCount.Sum.Points).Integer);
        Assert.Single(receiver.Records, l => l.Body.Text == "Database operation failed");
        Assert.Equal(3, receiver.Spans.Count());
        var failed = Assert.Single(receiver.Spans, s => s.Status?.Code == 2);
        Assert.Contains(failed.Attributes, a => a.Key == "nexus.db.result" && a.Value.Text == "failure");
        Assert.Contains(failed.Attributes, a => a.Key == "db.namespace" && a.Value.Text == "postgres");
        Assert.Contains(failed.Attributes, a => a.Key == "nexus.db.error" && a.Value.Text == "data");
        Assert.DoesNotContain(failed.Attributes, a => a.Key.StartsWith("db.query.", StringComparison.Ordinal));
        var slowSpan = Assert.Single(receiver.Spans, s => s.Name == "SELECT" && s.Status?.Code != 2);
        Assert.True(slowSpan.End - slowSpan.Start >= 1_000_000_000);
        Assert.Contains(slowSpan.Attributes, a => a.Key == "db.query.text" && a.Value.Text == "SELECT PG_SLEEP ( ? )");
        Assert.Contains(slowSpan.Attributes, a => a.Key == "db.query.fingerprint" && a.Value.Text.Length == 64);
        var metric = receiver.Instruments.Last(m => m.Name == "db.client.operation.duration");
        Assert.Equal("s", metric.Unit);
        Assert.Equal(3, metric.Histogram.Points.Count);
        Assert.Contains(metric.Histogram.Points, p => p.Count == 1 && p.Sum >= 1 &&
            p.Attributes.Any(a => a.Key == "nexus.db.result" && a.Value.Text == "success"));
        Assert.Contains(metric.Histogram.Points, p => p.Count == 1 &&
            p.Attributes.Any(a => a.Key == "nexus.db.result" && a.Value.Text == "failure") &&
            p.Attributes.Any(a => a.Key == "nexus.db.error" && a.Value.Text == "data"));
        Assert.All(metric.Histogram.Points, p => Assert.All(p.Attributes, a =>
            Assert.True(a.Key is "db.operation.name" or "nexus.db.result" or "nexus.db.error")));
        Assert.All(receiver.Payloads.Concat(unsampled.Payloads), bytes =>
        {
            var text = Encoding.UTF8.GetString(bytes);
            Assert.DoesNotContain("secret-", text);
            Assert.DoesNotContain("Host=", text);
            Assert.DoesNotContain("invalid input syntax", text);
        });
        await OtlpReplay.SendAsync(receiver, "pg");
    }

    private static IHost BuildHost(OtlpReceiver receiver, string ratio)
    {
        var builder = Host.CreateApplicationBuilder();
        receiver.Configure(builder.Configuration, "nexus-worker");
        builder.Configuration["Nexus:Observability:Tracing:SamplingRatio"] = ratio;
        builder.Logging.ClearProviders();
        builder.Services.AddNexusObservability(builder.Configuration);
        builder.Services.ConfigureNexusTelemetry(policy => policy.AllowLog("Database operation failed"));
        return builder.Build();
    }

    private sealed class Database : DbContext
    {
        public Database(DbContextOptions<Database> options) : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var item = modelBuilder.Entity<Item>().ToTable("items");
            item.Property(i => i.Id).HasColumnName("id");
            item.Property(i => i.Label).HasColumnName("label");
        }
    }

    private sealed class Item
    {
        private int id;
        private string label = "";

        public int Id { get { return id; } set { id = value; } }
        public string Label { get { return label; } set { label = value; } }

        public Item()
        {
        }
    }
}
