using Npgsql;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexus.File.Recognition;
using Nexus.File.Recognition.Authorization;
using Volo.Abp;
using Volo.Abp.Authorization;
using Xunit;

namespace Nexus.File.IntegrationTests.Recognition;

public sealed class SchemeVersionTests : SchemeTestBase, ISchemeVersionAuthorization
{
    private readonly HashSet<long> _ordinary = new HashSet<long> { 1, 2 };

    private sealed class TrialClock : TimeProvider
    {
        public DateTime Now = DateTime.UtcNow;

        public TrialClock()
        {
        }

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly TrialClock _time = new TrialClock();
    private DateTime _expiresAt = DateTime.UtcNow.AddMinutes(5);
    private long _materialRevision = 1;
    private bool _history = true;
    private string? _denied;
    private const string Sample = "A123_合成样本.pdf";

    public SchemeVersionTests()
    {
        _access.Samples.Add(Sample);
    }

    protected override void ConfigureApi(IServiceCollection services)
    {
        base.ConfigureApi(services);
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton<ISchemeVersionAuthorization>(this);
    }

    public async Task<SchemeVersionGrant?> ResolveAsync(Guid actor, Guid schemeId, string operation, CancellationToken ct)
    {
        if (operation == _denied) return null;
        var access = await _access.ResolveAsync(actor, schemeId, ct);
        IReadOnlyDictionary<Guid, long> definitions = _access.Targets.ToDictionary(t => t, _ => 1L);
        return access == null ? null : new SchemeVersionGrant(access, _materialRevision, _expiresAt, _history,
            _ordinary.ToDictionary(revision => revision, _ => definitions));
    }

    private Task<T> CallAsync<T>(Func<ISchemeVersionAppService, Task<T>> action) => InvokeAsync(action);

    private Task<SchemeTrialDto> TrialAsync(long revision = 1) =>
        CallAsync(s => s.RunTrialAsync(_access.Scheme, new RunSchemeTrialInput(revision, Sample), default));

    private async Task<Guid> DraftAsync()
    {
        var category = await CategoryAsync("样式", "A[0-9]{3}");
        await SaveAsync(0, "样式测试", [new FilenameRuleInput(category, "A[0-9]+")]);
        return category;
    }

    [Fact]
    public async Task Version_access_depends_on_affected_targets_when_the_draft_changes()
    {
        var published = await DraftAsync();
        await PublishAsync((await TrialAsync()).TrialId);
        var edited = await CategoryAsync("新版目标", "A[0-9]{3}");
        await SaveAsync(1, "新版", [new FilenameRuleInput(edited, "A[0-9]+")]);

        _access.Targets.Remove(published);
        var pending = await TrialAsync(2);
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => SelectionAsync());
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => VersionAsync(1));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PublishAsync(pending.TrialId, 2, 1));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() =>
            CallAsync(s => s.DisableAsync(_access.Scheme, 1, default)));

        _access.Targets.Remove(edited);
        _access.Targets.Add(published);
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => TrialAsync(2));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PublishAsync(pending.TrialId, 2, 1));
        Assert.Equal(published, Assert.Single((await VersionAsync(1)).Profiles).TagId);
        var selected = await SelectionAsync();
        Assert.Equal(1, selected.CurrentRevision);
        var stopped = await CallAsync(s => s.DisableAsync(_access.Scheme, selected.SelectionRevision, default));
        Assert.Null(stopped.CurrentRevision);
        var resumed = await CallAsync(s => s.RollbackAsync(_access.Scheme, stopped.SelectionRevision, 1, default));
        Assert.Equal(1, resumed.CurrentRevision);
    }

    [Fact]
    public async Task Renewed_grant_cannot_extend_a_trial_expiring_while_a_target_is_locked()
    {
        var category = await DraftAsync();
        var trial = await TrialAsync();
        var originalDeadline = _expiresAt;
        _expiresAt = originalDeadline.AddHours(1);

        await using var blocker = new NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await blocker.OpenAsync();
        await using var transaction = await blocker.BeginTransactionAsync();
        await using var hold = new NpgsqlCommand("""SELECT "Id" FROM "Tags" WHERE "Id" = @id FOR UPDATE""", blocker);
        hold.Parameters.AddWithValue("id", category);
        Assert.Equal(category, await hold.ExecuteScalarAsync());

        var read = CallAsync(s => s.GetTrialAsync(_access.Scheme, trial.TrialId, default));
        // pg_stat_activity 的事务快照可能漏掉稍后建立的读取连接，直接检查当前锁等待。
        await using var waiting = new NpgsqlCommand("""
            SELECT EXISTS (
                SELECT FROM pg_locks
                WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid))
            )
            """, blocker);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (await waiting.ExecuteScalarAsync(timeout.Token) is not true)
        {
            if (read.IsCompleted)
            {
                await read;
                Assert.Fail("读取试运行在目标锁释放前已完成。");
            }
            await Task.Delay(25, timeout.Token);
        }

        _time.Now = originalDeadline;
        await transaction.CommitAsync();
        var error = await Assert.ThrowsAsync<BusinessException>(() => read);
        Assert.Equal("Nexus.File:SchemeTrialRequired", error.Code);
    }

    [Fact]
    public async Task Synthetic_trial_reopens_with_candidate_counts_and_cannot_enter_formal_processing()
    {
        var category = await DraftAsync();
        var before = await FormalRowsAsync();
        var trial = await TrialAsync();
        var saved = await CallAsync(s => s.GetTrialAsync(_access.Scheme, trial.TrialId, default));
        Assert.Equal(1, saved.Preview.Revision);
        Assert.Equal(1, saved.DefinitionRevisions[category]);
        Assert.Equal(1, saved.CandidateCount);
        Assert.Equal("A123", Assert.Single(saved.Preview.Fields).Value);
        Assert.Equal(0, saved.RejectedCount);

        foreach (var path in new[] { $"{Tags}/{category}/values", "/api/file/directories", "/api/file/files" })
            Assert.Equal(0, (await ReadAsync(await _client.GetAsync(path))).GetProperty("total").GetInt32());
        var response = await _client.PostAsJsonAsync($"/api/file/recognition/results/{trial.TrialId}/decisions",
            new { action = "Confirm" });
        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(before, await FormalRowsAsync());
    }

    private async Task<string> FormalRowsAsync()
    {
        await using var db = new Npgsql.NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var query = new Npgsql.NpgsqlCommand("""
            SELECT string_agg(format('SELECT %L || to_jsonb(t)::text AS item FROM %I AS t', tablename, tablename), ' UNION ALL ')
            FROM pg_tables WHERE schemaname = 'public' AND tablename <> 'SchemeTrials'
            """, db);
        var union = (string)(await query.ExecuteScalarAsync())!;
        await using var rows = new Npgsql.NpgsqlCommand($"SELECT json_agg(item ORDER BY item)::text FROM ({union}) AS rows", db);
        return (string)(await rows.ExecuteScalarAsync())!;
    }

    private Task<SchemeSelectionDto> PublishAsync(Guid trialId, long revision = 1, long selection = 0) =>
        CallAsync(s => s.PublishAsync(_access.Scheme, new PublishSchemeInput(revision, selection, trialId), default));

    private Task<SchemeVersionDto> VersionAsync(long revision) =>
        CallAsync(s => s.GetVersionAsync(_access.Scheme, revision, default));

    private Task<SchemeSelectionDto> SelectionAsync() =>
        CallAsync(s => s.GetSelectionAsync(_access.Scheme, default));

    [Fact]
    public async Task Published_revisions_retain_their_rules_and_definitions_when_selection_changes()
    {
        var category = await DraftAsync();
        var first = await PublishAsync((await TrialAsync()).TrialId);
        Assert.Equal(1, first.CurrentRevision);
        await SaveAsync(1, "新版", [new FilenameRuleInput(category, "A[0-9]{3}")]);
        Assert.Equal(1, (await SelectionAsync()).CurrentRevision);
        var second = await PublishAsync((await TrialAsync(2)).TrialId, 2, first.SelectionRevision);
        Assert.Equal(2, second.CurrentRevision);

        var old = await VersionAsync(1);
        Assert.Equal("样式测试", old.Draft.Name);
        Assert.Equal("A[0-9]+", Assert.Single(old.Draft.Rules).Pattern);
        Assert.Equal("样式", Assert.Single(old.Profiles).Definition!.Meaning);
        Assert.Equal(1, Assert.Single(old.Profiles).Revision);
        Assert.Equal("A[0-9]{3}", Assert.Single((await VersionAsync(2)).Draft.Rules).Pattern);

        var rolledBack = await CallAsync(s => s.RollbackAsync(_access.Scheme, second.SelectionRevision, 1, default));
        Assert.Equal(1, (await SelectionAsync()).CurrentRevision);
        Assert.Equal("新版", (await VersionAsync(2)).Draft.Name);
        var stopped = await CallAsync(s => s.DisableAsync(_access.Scheme, rolledBack.SelectionRevision, default));
        Assert.Null((await SelectionAsync()).CurrentRevision);
        Assert.Equal(4, stopped.SelectionRevision);
        Assert.Equal("样式测试", (await VersionAsync(1)).Draft.Name);
    }

    [Fact]
    public async Task A_trial_cannot_authorize_a_high_risk_version_or_replace_quality_evidence()
    {
        var category = await DraftAsync();
        var audit = new AuditCapture();
        _services.GetRequiredService<ILoggerFactory>().AddProvider(audit);
        var trial = await TrialAsync();
        _ordinary.Clear();
        Assert.Equal("Nexus.File:SchemeQualityUnavailable",
            (await Assert.ThrowsAsync<BusinessException>(() => PublishAsync(trial.TrialId))).Code);
        _ordinary.UnionWith([1, 2]);
        var first = await PublishAsync(trial.TrialId);
        await SaveAsync(1, "不完整", [new FilenameRuleInput(category, "A[0-9]")]);
        var invalid = await TrialAsync(2);
        Assert.Equal(1, invalid.RejectedCount);
        Assert.Equal("Nexus.File:SchemeTrialRequired",
            (await Assert.ThrowsAsync<BusinessException>(() => PublishAsync(invalid.TrialId, 2, first.SelectionRevision))).Code);
        Assert.Equal("Nexus.File:SchemeTrialRequired",
            (await Assert.ThrowsAsync<BusinessException>(() => PublishAsync(Guid.Empty, 2, first.SelectionRevision))).Code);
        var disabled = await CallAsync(s => s.DisableAsync(_access.Scheme, first.SelectionRevision, default));
        _ordinary.Clear();
        Assert.Equal("Nexus.File:SchemeQualityUnavailable",
            (await Assert.ThrowsAsync<BusinessException>(() => CallAsync(s =>
                s.RollbackAsync(_access.Scheme, disabled.SelectionRevision, 1, default)))).Code);
        Assert.Null((await SelectionAsync()).CurrentRevision);
        Assert.Contains(audit.Entries, line => line.Contains($"SchemeVersion Publish denied {_access.Actor} {_access.Scheme} Nexus.File:SchemeQualityUnavailable"));
        Assert.Contains(audit.Entries, line => line.Contains("Nexus.File:SchemeTrialRequired"));
        Assert.DoesNotContain(audit.Entries, line => line.Contains("合成样本") || line.Contains("A123") || line.Contains("样式测试"));
    }

    [Fact]
    public async Task Trial_and_publication_need_current_field_permissions_scope_and_authorized_material()
    {
        var audit = new AuditCapture();
        _services.GetRequiredService<ILoggerFactory>().AddProvider(audit);
        var category = await DraftAsync();
        var before = await FormalRowsAsync();
        _access.Write = false;
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => TrialAsync());
        _access.Write = true;
        _access.Samples.Clear();
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => TrialAsync());
        _access.Samples.Add(Sample);
        var trial = await TrialAsync();
        _denied = "Publish";
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PublishAsync(trial.TrialId));
        _denied = null;
        _access.Write = false;
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PublishAsync(trial.TrialId));
        _access.Write = true;
        _access.Samples.Clear();
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PublishAsync(trial.TrialId));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => CallAsync(s =>
            s.GetTrialAsync(_access.Scheme, trial.TrialId, default)));
        _access.Samples.Add(Sample);
        _access.Targets.Remove(category);
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PublishAsync(trial.TrialId));
        _access.Targets.Add(category);
        _access.OverrideScope = Guid.NewGuid();
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PublishAsync(trial.TrialId));
        _access.OverrideScope = null;
        _access.Unavailable = true;
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PublishAsync(trial.TrialId));
        _access.Unavailable = false;
        _expiresAt = DateTime.UtcNow.AddMinutes(-1);
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PublishAsync(trial.TrialId));
        _expiresAt = DateTime.UtcNow.AddMinutes(5);
        _materialRevision++;
        Assert.Equal("Nexus.File:SchemeTrialRequired",
            (await Assert.ThrowsAsync<BusinessException>(() => PublishAsync(trial.TrialId))).Code);
        Assert.Equal(before, await FormalRowsAsync());
        Assert.Contains(audit.Entries, line => line.Contains($"SchemeVersion Publish denied {_access.Actor} {_access.Scheme} TimeoutException"));
        var selected = await PublishAsync((await TrialAsync()).TrialId);
        _history = false;
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => VersionAsync(1));
        _denied = "Disable";
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => CallAsync(s =>
            s.DisableAsync(_access.Scheme, selected.SelectionRevision, default)));
        Assert.Equal(1, (await SelectionAsync()).CurrentRevision);
    }

    [Fact]
    public async Task Stale_definition_prevents_reuse_but_the_operator_can_still_read_history_and_stop_selection()
    {
        var category = await DraftAsync();
        var trial = await TrialAsync();
        await PublishAsync(trial.TrialId);
        await SaveAsync(1, "换版", [new FilenameRuleInput(category, "A[0-9]+")]);
        var pending = await TrialAsync(2);
        await InvokeAsync<ITagProfileAppService, long>(s => s.SaveAsync(category, new SaveTagProfileInput(1,
            new SaveTagDefinitionInput("新定义", [], [], [], [], "A[0-9]{3}", "Single", true, "Review", _access.Scope, true)), default));
        Assert.Equal("Nexus.File:SchemeVersionConflict",
            (await Assert.ThrowsAsync<BusinessException>(() => PublishAsync(pending.TrialId, 2, 1))).Code);
        Assert.Equal("Nexus.File:SchemeQualityUnavailable",
            (await Assert.ThrowsAsync<BusinessException>(async () => await PublishAsync((await TrialAsync(2)).TrialId, 2, 1))).Code);
        var stale = await SelectionAsync();
        Assert.Null(stale.CurrentRevision);
        Assert.Equal("Nexus.File:SchemeVersionConflict", stale.UnavailableReason);
        Assert.Equal(1, stale.SelectionRevision);
        Assert.Equal("样式", Assert.Single((await VersionAsync(1)).Profiles).Definition!.Meaning);
        await CallAsync(s => s.DisableAsync(_access.Scheme, stale.SelectionRevision, default));
        Assert.Equal("Nexus.File:SchemeVersionConflict",
            (await Assert.ThrowsAsync<BusinessException>(() => CallAsync(s => s.RollbackAsync(_access.Scheme, 2, 1, default)))).Code);
        await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{category}", new { isEnabled = false }));
        Assert.Equal("Nexus.File:SchemeTargetUnavailable",
            (await Assert.ThrowsAsync<BusinessException>(() => TrialAsync(2))).Code);
        Assert.Equal("Nexus.File:SchemeTargetUnavailable",
            (await Assert.ThrowsAsync<BusinessException>(() => PublishAsync(pending.TrialId, 2, 2))).Code);
        Assert.Null((await SelectionAsync()).CurrentRevision);
    }

    [Fact]
    public async Task Expired_and_superseded_trials_never_win_concurrent_selection_changes()
    {
        var category = await DraftAsync();
        var audit = new AuditCapture();
        _services.GetRequiredService<ILoggerFactory>().AddProvider(audit);
        var expired = await TrialAsync();
        _time.Now = _expiresAt;
        _expiresAt = _expiresAt.AddHours(1);
        Assert.Equal("Nexus.File:SchemeTrialRequired",
            (await Assert.ThrowsAsync<BusinessException>(() => PublishAsync(expired.TrialId))).Code);

        var trial = await TrialAsync();
        var attempts = new[] { PublishAsync(trial.TrialId), PublishAsync(trial.TrialId) };
        var conflict = await Assert.ThrowsAsync<BusinessException>(() => Task.WhenAll(attempts));
        Assert.Equal("Nexus.File:SchemeVersionConflict", conflict.Code);
        await Assert.Single(attempts, task => task.IsCompletedSuccessfully);
        Assert.Equal(1, (await SelectionAsync()).SelectionRevision);

        await SaveAsync(1, "新修订", [new FilenameRuleInput(category, "A[0-9]{3}")]);
        Assert.Equal("Nexus.File:SchemeDraftConflict",
            (await Assert.ThrowsAsync<BusinessException>(() => PublishAsync(trial.TrialId, 2, 1))).Code);
        var next = await TrialAsync(2);
        var disable = CallAsync(s => s.DisableAsync(_access.Scheme, 1, default));
        var publish = PublishAsync(next.TrialId, 2, 1);
        var race = await Assert.ThrowsAsync<BusinessException>(() => Task.WhenAll(disable, publish));
        Assert.Equal("Nexus.File:SchemeVersionConflict", race.Code);
        var selected = await SelectionAsync();
        Assert.Equal(2, selected.SelectionRevision);
        Assert.Equal(disable.IsCompletedSuccessfully ? null : 2L, selected.CurrentRevision);
        Assert.Equal("样式测试", (await VersionAsync(1)).Draft.Name);
        Assert.Contains(audit.Entries, line => line.Contains("SchemeVersion ReadVersion accepted") &&
            line.Contains("draft=2 target=1"));
        Assert.Contains(audit.Entries, line => line.Contains("SchemeVersion Publish accepted") &&
            line.Contains($"trial={trial.TrialId}") && line.Contains("selection=0->1"));
    }
}
