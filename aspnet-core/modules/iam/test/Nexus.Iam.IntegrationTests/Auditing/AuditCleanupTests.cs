using System.Data.Common;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Nexus.Iam.EntityFrameworkCore;
using Nexus.Iam.HttpApi.Host;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Integration.TestBase.Observability;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.DependencyInjection;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Auditing;

public class AuditCleanupTests
{
    public AuditCleanupTests()
    {
    }

    [Fact]
    public async Task Failed_cleanup_preserves_the_login_until_the_next_daily_transactionAsync()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = (await fixture.LoginAsync()).Api;
        await fixture.GrantAsync("IAM.Audit");
        var rows = await api.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        var login = Assert.Single(rows!, row => row.GetProperty("action").GetString() == "Success");
        var path = "/api/iam/audit?requestId=" + login.GetProperty("requestId").GetString();
        var created = DateTime.SpecifyKind(login.GetProperty("time").GetDateTime(), DateTimeKind.Utc);

        // Only the cleanup host sees the advanced clock. The reader keeps its live login.
        fixture.Settings["Audit:RetentionDays"] = "7";
        var clock = new FakeTimeProvider(new DateTimeOffset(created).AddDays(7));
        var transactions = new CleanupTransactions();
        await using var receiver = await OtlpReceiver.StartAsync();
        receiver.Configure(fixture.Settings, "nexus-iam-api");
        await using var host = await IamHost.CreateAsync(["--environment=Testing"], fixture.Settings, web =>
            web.UseTestServer().ConfigureServices(services =>
            {
                services.AddSingleton<TimeProvider>(clock);
                services.PostConfigure<AbpDbContextOptions>(options =>
                    options.PreConfigure<IamDbContext>(db => db.DbContextOptions.AddInterceptors(transactions)));
            }));

        await host.StartAsync();
        try
        {
            var timeout = TimeSpan.FromSeconds(30);
            await transactions.AtCutoff.Task.WaitAsync(timeout);
            Assert.Single((await api.GetFromJsonAsync<JsonElement[]>(path))!);

            clock.Advance(TimeSpan.FromDays(1));
            var failed = await transactions.Failed.Task.WaitAsync(timeout);
            Assert.Single((await api.GetFromJsonAsync<JsonElement[]>(path))!);

            clock.Advance(TimeSpan.FromDays(1));
            var completed = await transactions.Completed.Task.WaitAsync(timeout);
            Assert.NotEqual(failed, completed);
            Assert.Empty((await api.GetFromJsonAsync<JsonElement[]>(path))!);

            await receiver.WaitAsync(() => receiver.Spans.Count(s => s.Name == "worker.run") >= 3);
            var runs = receiver.Spans.Where(s => s.Name == "worker.run").ToArray();
            Assert.Equal(3, runs.Select(s => s.TraceId).Distinct().Count());
            Assert.Equal(new[] { "success", "failure", "success" },
                runs.Select(s => s.Attributes.Single(a => a.Key == "nexus.job.result").Value.Text));
            Assert.All(runs, span =>
            {
                Assert.True(span.ParentSpanId.IsEmpty);
                Assert.Equal("AuditCleanupJob", span.Attributes.Single(a => a.Key == "nexus.job.name").Value.Text);
            });
            Assert.Equal(2, runs[1].Status.Code);
        }
        finally
        {
            await host.StopAsync();
        }
    }

    private sealed class CleanupTransactions : DbTransactionInterceptor
    {
        public readonly TaskCompletionSource AtCutoff = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<Guid> Failed = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<Guid> Completed = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);

        public CleanupTransactions()
        {
        }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (AtCutoff.Task.IsCompleted && Failed.TrySetResult(eventData.TransactionId))
                throw new InvalidOperationException("Simulated commit failure after the first expired cleanup.");
            return ValueTask.FromResult(result);
        }

        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (!AtCutoff.TrySetResult()) Completed.TrySetResult(eventData.TransactionId);
            return Task.CompletedTask;
        }
    }
}
