using System.Net.Http.Json;
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Permissions;
using Nexus.File.Recognition;
using Nexus.File.Recognition.Authorization;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Security.Claims;
using Xunit;

namespace Nexus.File.IntegrationTests.Recognition;

public sealed class SchemeDraftTests : FileApiTestBase
{
    private const string Tags = "/api/file/tags";
    private readonly Access _access = new Access();

    public SchemeDraftTests()
    {
    }

    protected override void ConfigureApi(IServiceCollection services)
    {
        services.AddSingleton<ISchemeDraftAuthorization>(_access);
        services.AddSingleton<ITagProfileAuthorization>(_access);
    }

    private sealed class Access : ISchemeDraftAuthorization, ITagProfileAuthorization
    {
        public readonly Guid Actor = Guid.NewGuid();
        public readonly Guid Scheme = Guid.NewGuid();
        public readonly Guid Scope = Guid.NewGuid();
        public readonly HashSet<Guid> Targets = new HashSet<Guid>();
        public readonly HashSet<string> Samples = new HashSet<string>();

        public bool Unavailable;
        public bool Write = true;
        public Guid? OverrideScope;

        public Access()
        {
        }

        Task<TagProfileGrant?> ITagProfileAuthorization.ResolveAsync(Guid actor, Guid tagId, CancellationToken ct) =>
            Task.FromResult(actor == Actor && Targets.Contains(tagId) ? new TagProfileGrant(Scope, true, true) : null);

        public Task<SchemeDraftGrant?> ResolveAsync(Guid actor, Guid schemeId, CancellationToken ct) =>
            Unavailable ? throw new TimeoutException() : Task.FromResult(actor == Actor && schemeId == Scheme
                ? new SchemeDraftGrant(OverrideScope ?? Scope, Targets, true, Write, Samples) : null);
    }

    private async Task<TResult> InvokeAsync<TService, TResult>(Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        using var scope = _services.CreateScope();
        var principal = scope.ServiceProvider.GetRequiredService<ICurrentPrincipalAccessor>();
        var identity = new ClaimsIdentity([
            new Claim(AbpClaimTypes.UserId, _access.Actor.ToString()), FileAccessGrant.Verified(_access.Actor)
        ], "InProcess");
        using var current = principal.Change(new ClaimsPrincipal(identity));
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private async Task<Guid> CategoryAsync(string name, string pattern)
    {
        Login("alice");
        var tag = await ReadAsync(await _client.PostAsJsonAsync(Tags, new { name, type = "Category" }));
        var id = tag.GetProperty("id").GetGuid();
        _access.Targets.Add(id);
        await InvokeAsync<ITagProfileAppService, long>(s => s.SaveAsync(id, new SaveTagProfileInput(0,
            new SaveTagDefinitionInput(name, [], [], [], [], pattern, "Single", true, "Review", _access.Scope, true)), default));
        return id;
    }

    private Task<long> SaveAsync(long revision, string name, FilenameRuleInput[] rules, FilenameConditionsInput? advanced = null) =>
        InvokeAsync<ISchemeDraftAppService, long>(s => s.SaveAsync(_access.Scheme,
            new SaveSchemeDraftInput(revision, name, rules, advanced), default));

    private Task<SchemeDraftDto> GetAsync() =>
        InvokeAsync<ISchemeDraftAppService, SchemeDraftDto>(s => s.GetAsync(_access.Scheme, default));

    [Fact]
    public async Task Simple_edit_preserves_advanced_constraints_when_reopening_the_same_scheme()
    {
        var order = await CategoryAsync("工单", "WO[0-9]{3}");
        var product = await CategoryAsync("成品", "SN[0-9]{3}");
        FilenameRuleInput[] rules = [new FilenameRuleInput(order, "WO[0-9]+"), new FilenameRuleInput(product, "SN[0-9]+")];
        Assert.Equal(1, await SaveAsync(0, "报告", rules,
            new FilenameConditionsInput(["报告", @"\.pdf$"], ["出厂", "复检"], ["空白模板"])));
        var saved = await GetAsync();
        Assert.Equal(_access.Scheme, saved.SchemeId);
        Assert.Equal(1, saved.Revision);
        rules[0] = new FilenameRuleInput(order, "WO[0-9]{3}");
        Assert.Equal(2, await SaveAsync(saved.Revision, "检测报告", rules));
        var reopened = await GetAsync();
        Assert.Equal(2, reopened.Revision);
        Assert.Equal("检测报告", reopened.Name);
        Assert.Equal([order, product], reopened.Rules.Select(rule => rule.TagId));
        Assert.Equal("WO[0-9]{3}", reopened.Rules[0].Pattern);
        Assert.Equal(["报告", @"\.pdf$"], reopened.Required);
        Assert.Equal(["出厂", "复检"], reopened.Any);
        Assert.Equal("空白模板", Assert.Single(reopened.Excluded));
    }

    private Task<SchemePreviewDto> PreviewAsync(string sample, long revision = 1) =>
        InvokeAsync<ISchemeDraftAppService, SchemePreviewDto>(s => s.PreviewAsync(_access.Scheme,
            new PreviewSchemeInput(revision, sample), default));

    [Fact]
    public async Task Preview_explains_each_extracted_field_and_applies_advanced_conditions_and_current_definition()
    {
        var order = await CategoryAsync("工单", "WO[0-9]{3}");
        var product = await CategoryAsync("成品", "SN[0-9]{3}");
        var rules = new[] { new FilenameRuleInput(order, "WO[0-9]+"), new FilenameRuleInput(product, "SN[0-9]+") };
        await SaveAsync(0, "检测", rules, new FilenameConditionsInput(["报告"], [], ["空白模板"]));
        const string sample = "WO001_SN002_检测报告.pdf";
        const string blank = "WO001_SN002_检测报告_空白模板.pdf";
        const string invalid = "SN12_检测报告.pdf";
        _access.Samples.UnionWith([sample, blank, invalid]);
        var preview = await PreviewAsync(sample);
        Assert.Equal("Applicable", preview.Reason);
        Assert.Equal(1, preview.Revision);
        Assert.Collection(preview.Fields, field =>
        {
            Assert.Equal(order, field.TagId);
            Assert.Equal("WO001", field.Value);
            Assert.Equal("Matched", field.Reason);
            Assert.Equal(0, field.Offset);
        }, field =>
        {
            Assert.Equal(product, field.TagId);
            Assert.Equal("SN002", field.Value);
            Assert.Equal("Matched", field.Reason);
            Assert.Equal(6, field.Offset);
        });
        var excluded = await PreviewAsync(blank);
        Assert.Equal("Excluded", excluded.Reason);
        Assert.Empty(excluded.Fields);
        var rejected = await PreviewAsync(invalid);
        Assert.Equal(["Missing", "InvalidFormat"], rejected.Fields.Select(field => field.Reason));
        Assert.All(rejected.Fields, field => Assert.Null(field.Value));
        Assert.Equal("Nexus.File:SchemeDraftConflict",
            (await Assert.ThrowsAsync<BusinessException>(() => PreviewAsync(sample, 2))).Code);
        Assert.Equal(1, (await GetAsync()).Revision);
        Assert.Equal(2, (await ReadAsync(await _client.GetAsync(Tags))).GetProperty("total").GetInt32());
        foreach (var path in new[] { $"{Tags}/{order}/values", $"{Tags}/{product}/values", "/api/file/directories", "/api/file/files" })
            Assert.Equal(0, (await ReadAsync(await _client.GetAsync(path))).GetProperty("total").GetInt32());
    }

    private sealed class AuditCapture : ILoggerProvider, ILogger
    {
        public readonly ConcurrentQueue<string> Entries = new ConcurrentQueue<string>();

        public AuditCapture()
        {
        }

        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error,
            Func<TState, Exception?, string> format) => Entries.Enqueue(format(state, error) + error);
    }

    [Fact]
    public async Task Recheck_sample_target_and_scope_after_revocation_and_fail_closed_on_disabled_targets()
    {
        var product = await CategoryAsync("成品", "SN[0-9]{3}");
        var rules = new[] { new FilenameRuleInput(product, "SN[0-9]+") };
        var audit = new AuditCapture();
        _services.GetRequiredService<ILoggerFactory>().AddProvider(audit);
        await SaveAsync(0, "受限方案", rules);
        const string sample = "SN123_合成样本.pdf";
        _access.Samples.Add(sample);
        Assert.Equal("SN123", Assert.Single((await PreviewAsync(sample)).Fields).Value);
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PreviewAsync("SN456_合成样本.pdf"));
        _access.Samples.Clear();
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PreviewAsync(sample));
        _access.Samples.Add(sample);
        _access.Write = false;
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => SaveAsync(1, "禁止写", rules));
        _access.Write = true;
        _access.Targets.Remove(product);
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PreviewAsync(sample));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => GetAsync());
        _access.Targets.Add(product);
        _access.OverrideScope = Guid.NewGuid();
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => SaveAsync(1, "越界", rules));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PreviewAsync(sample));
        _access.OverrideScope = null;
        _access.Unavailable = true;
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => PreviewAsync(sample));
        _access.Unavailable = false;
        await InvokeAsync<ITagProfileAppService, long>(s => s.SaveAsync(product, new SaveTagProfileInput(1,
            new SaveTagDefinitionInput("成品", [], [], [], [], "SN[0-9]{3}", "Single", true, "Review", _access.Scope, false)), default));
        Assert.Equal("Nexus.File:SchemeTargetUnavailable",
            (await Assert.ThrowsAsync<BusinessException>(() => PreviewAsync(sample))).Code);
        await InvokeAsync<ITagProfileAppService, long>(s => s.SaveAsync(product, new SaveTagProfileInput(2,
            new SaveTagDefinitionInput("成品", [], [], [], [], "SN[0-9]{3}", "Single", true, "Review", _access.Scope, true)), default));
        await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{product}", new { isEnabled = false }));
        Assert.Equal("Nexus.File:SchemeTargetUnavailable",
            (await Assert.ThrowsAsync<BusinessException>(() => PreviewAsync(sample))).Code);
        Assert.Equal("Nexus.File:SchemeTargetUnavailable",
            (await Assert.ThrowsAsync<BusinessException>(() => SaveAsync(1, "目标停用", rules))).Code);
        Assert.Equal(1, (await GetAsync()).Revision);
        Assert.Contains(audit.Entries, line => line.Contains($"SchemeDraft Preview denied {_access.Actor} {_access.Scheme}"));
        Assert.DoesNotContain(audit.Entries, line => line.Contains("合成样本") || line.Contains("SN123") || line.Contains("受限方案"));
    }

    [Fact]
    public async Task Concurrent_edits_at_same_revision_leave_one_winner_and_one_revision_conflict()
    {
        var product = await CategoryAsync("成品", "SN[0-9]{3}");
        var order = await CategoryAsync("工单", "WO[0-9]{3}");
        for (var revision = 0; revision < 2; revision++)
        {
            var saves = new[]
            {
                SaveAsync(revision, "条码方案", [new FilenameRuleInput(product, "SN[0-9]+")]),
                SaveAsync(revision, "工单方案", [new FilenameRuleInput(order, "WO[0-9]+")])
            };
            var error = await Assert.ThrowsAsync<BusinessException>(() => Task.WhenAll(saves));
            Assert.Equal("Nexus.File:SchemeDraftConflict", error.Code);
            Assert.Equal(revision + 1, await Assert.Single(saves, task => task.IsCompletedSuccessfully));
            var saved = await GetAsync();
            Assert.Equal(revision + 1, saved.Revision);
            Assert.Equal(saves[0].IsCompletedSuccessfully ? "条码方案" : "工单方案", saved.Name);
        }
    }

    [Fact]
    public async Task Duplicate_target_is_rejected_by_the_save_contract_without_replacing_the_current_revision()
    {
        var product = await CategoryAsync("成品", "SN[0-9]{3}");
        var rule = new FilenameRuleInput(product, "SN[0-9]+");
        await SaveAsync(0, "成品", [rule]);
        await Assert.ThrowsAsync<Volo.Abp.Validation.AbpValidationException>(() =>
            SaveAsync(1, "重复", [rule, new FilenameRuleInput(product, "SN[0-9]{3}")]));
        Assert.Equal(1, (await GetAsync()).Revision);
    }
}
