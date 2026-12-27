using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Permissions;
using Nexus.File.Recognition;
using Nexus.File.Recognition.Authorization;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Security.Claims;
using Volo.Abp.Validation;
using Xunit;

namespace Nexus.File.IntegrationTests.Recognition;

public sealed class TagProfileTests : FileApiTestBase
{
    private const string Tags = "/api/file/tags";
    private readonly ProfileAccess _access = new ProfileAccess();

    public TagProfileTests()
    {
    }

    protected override void ConfigureApi(IServiceCollection services)
    {
        services.AddSingleton<ITagProfileAuthorization>(_access);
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

    private sealed class ProfileAccess : ITagProfileAuthorization
    {
        public readonly Guid Actor = Guid.NewGuid();
        public readonly Guid Scope = Guid.NewGuid();
        public Guid TagId;
        public bool Unavailable;
        public TagProfileGrant? Grant;

        public ProfileAccess()
        {
            Grant = new TagProfileGrant(Scope, true, true);
        }

        public Task<TagProfileGrant?> ResolveAsync(Guid actor, Guid tagId, CancellationToken ct)
        {
            if (Unavailable) throw new TimeoutException();
            return Task.FromResult(actor == Actor && tagId == TagId ? Grant : null);
        }
    }

    private async Task<Guid> CreateCategoryAsync()
    {
        Login("alice");
        var tag = await ReadAsync(await _client.PostAsJsonAsync(Tags, new { name = "条码", type = "Category" }));
        return _access.TagId = tag.GetProperty("id").GetGuid();
    }

    private async Task<T> AsUserAsync<T>(Guid actor, Func<ITagProfileAppService, Task<T>> operation)
    {
        using var scope = _services.CreateScope();
        var principal = scope.ServiceProvider.GetRequiredService<ICurrentPrincipalAccessor>();
        var identity = new ClaimsIdentity([
            new Claim(AbpClaimTypes.UserId, actor.ToString()),
            FileAccessGrant.Verified(actor)
        ], "InProcess");
        using var current = principal.Change(new ClaimsPrincipal(identity));
        return await operation(scope.ServiceProvider.GetRequiredService<ITagProfileAppService>());
    }

    private Task<TagProfileDto> ReadProfileAsync(Guid id) =>
        AsUserAsync(_access.Actor, service => service.GetAsync(id, default));

    private Task<long> SaveAsync(Guid id, long revision, string meaning, Guid? scope, Guid? actor = null, bool enabled = false) =>
        AsUserAsync(actor ?? _access.Actor, service => service.SaveAsync(id, new SaveTagProfileInput(revision,
            new SaveTagDefinitionInput(meaning, ["Product SN"], ["物料"], ["SN001"], ["PK001"],
                "SN[0-9]{3}", "Single", true, "Review", scope, enabled)), default));

    [Fact]
    public async Task Category_starts_disabled_and_reopens_the_same_restricted_profile_after_rename()
    {
        var id = await CreateCategoryAsync();
        var blank = await ReadProfileAsync(id);
        Assert.False(blank.IsEnabled);
        Assert.Null(blank.Definition);
        Assert.Equal(0, blank.Revision);

        Assert.Equal(1, await SaveAsync(id, 0, "成品序列号", _access.Scope));
        var tag = await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{id}", new { name = "产品条码" }));
        Assert.False(tag.TryGetProperty("definition", out _));
        var saved = await ReadProfileAsync(id);
        Assert.Equal(id, saved.TagId);
        Assert.Equal(1, saved.Revision);
        Assert.False(saved.IsEnabled);
        var definition = Assert.IsType<TagDefinitionDto>(saved.Definition);
        Assert.Equal("成品序列号", definition.Meaning);
        Assert.Equal("Product SN", Assert.Single(definition.Aliases));
        Assert.Equal("物料", Assert.Single(definition.Exclusions));
        Assert.Equal("SN001", Assert.Single(definition.PositiveExamples));
        Assert.Equal("PK001", Assert.Single(definition.NegativeExamples));
        Assert.Equal("SN[0-9]{3}", definition.Pattern);
        Assert.Equal("Single", definition.Cardinality);
        Assert.True(definition.AllowNewValues);
        Assert.Equal("Review", definition.UpdatePolicy);
        Assert.Equal(_access.Scope, definition.ScopeId);
        await ReadAsync(await _client.DeleteAsync($"{Tags}/{id}"), HttpStatusCode.Conflict);
        Assert.Equal(1, (await ReadProfileAsync(id)).Revision);
    }

    [Fact]
    public async Task Invalid_save_inputs_fail_contract_validation_and_leave_the_saved_revision_unchanged()
    {
        var id = await CreateCategoryAsync();
        await SaveAsync(id, 0, "成品序列号", _access.Scope);

        SaveTagDefinitionInput Definition(string meaning = "条码", string pattern = "SN[0-9]{3}",
            string cardinality = "Single", string policy = "Review", string[]? aliases = null, Guid? scope = null) =>
            new SaveTagDefinitionInput(meaning, aliases ?? [], [], [], [], pattern, cardinality, true, policy,
                scope ?? _access.Scope, false);
        Task InvalidAsync(SaveTagDefinitionInput definition, long revision = 1) =>
            Assert.ThrowsAsync<AbpValidationException>(() => AsUserAsync(_access.Actor,
                service => service.SaveAsync(id, new SaveTagProfileInput(revision, definition), default)));

        await InvalidAsync(Definition(), -1);
        await InvalidAsync(null!);
        await InvalidAsync(Definition(meaning: " "));
        await InvalidAsync(Definition(meaning: new string('a', 1025)));
        await InvalidAsync(Definition(pattern: new string('a', 257)));
        await InvalidAsync(Definition(cardinality: "Any"));
        await InvalidAsync(Definition(policy: "Replace"));
        await InvalidAsync(Definition(scope: Guid.Empty));
        await InvalidAsync(Definition(aliases: [" "]));
        await InvalidAsync(Definition(aliases: [new string('a', 1025)]));
        await InvalidAsync(Definition(aliases: Enumerable.Range(1, 65).Select(i => $"SN{i}").ToArray()));

        var saved = await ReadProfileAsync(id);
        Assert.Equal(1, saved.Revision);
        Assert.Equal("成品序列号", saved.Definition!.Meaning);
    }

    [Fact]
    public async Task Revocation_restricted_fields_and_failed_decisions_do_not_replace_the_existing_definition()
    {
        var id = await CreateCategoryAsync();
        var audit = new AuditCapture();
        _services.GetRequiredService<ILoggerFactory>().AddProvider(audit);
        var grant = _access.Grant;
        await SaveAsync(id, 0, "成品序列号", _access.Scope);
        Task DeniedAsync(Guid? scope, Guid? actor = null) =>
            Assert.ThrowsAsync<AbpAuthorizationException>(() => SaveAsync(id, 1, "禁止保存", scope, actor));

        await DeniedAsync(_access.Scope, Guid.NewGuid());
        await DeniedAsync(null);
        await DeniedAsync(Guid.NewGuid());
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => ReadProfileAsync(Guid.NewGuid()));
        _access.Grant = new TagProfileGrant(_access.Scope, true, false);
        Assert.Equal(1, (await ReadProfileAsync(id)).Revision);
        await DeniedAsync(_access.Scope);
        _access.Grant = new TagProfileGrant(_access.Scope, false, true);
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => ReadProfileAsync(id));
        await DeniedAsync(_access.Scope);
        _access.Grant = new TagProfileGrant(Guid.NewGuid(), true, true);
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => ReadProfileAsync(id));
        await DeniedAsync(_access.Grant.ScopeId);
        _access.Grant = null;
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => ReadProfileAsync(id));
        await DeniedAsync(_access.Scope);

        _access.Grant = grant;
        _access.Unavailable = true;
        await DeniedAsync(_access.Scope);
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => ReadProfileAsync(id));
        _access.Unavailable = false;
        var saved = await ReadProfileAsync(id);
        Assert.Equal(1, saved.Revision);
        Assert.Equal("成品序列号", saved.Definition!.Meaning);
        Assert.Equal(_access.Scope, saved.Definition.ScopeId);
        Assert.Contains(audit.Entries, line => line.Contains($"TagProfile Save denied {_access.Actor} {id}"));
        Assert.Contains(audit.Entries, line => line.Contains($"TagProfile Read denied {_access.Actor} {id}"));
        Assert.DoesNotContain(audit.Entries, line => line.Contains("成品序列号") || line.Contains("禁止保存") ||
            line.Contains("SN001") || line.Contains("Product SN"));
    }

    [Fact]
    public async Task Concurrent_first_save_and_update_each_allow_only_one_writer_at_the_same_revision()
    {
        var id = await CreateCategoryAsync();
        for (long revision = 0; revision <= 1; revision++)
        {
            var writers = new[] { "成品 A", "成品 B" };
            var saves = writers.Select(meaning => SaveAsync(id, revision, meaning, _access.Scope)).ToArray();
            var error = await Assert.ThrowsAsync<BusinessException>(() => Task.WhenAll(saves));
            Assert.Equal("Nexus.File:RecognitionProfileConflict", error.Code);
            var winner = Assert.Single(saves, save => save.IsCompletedSuccessfully);
            Assert.Equal(revision + 1, await winner);
            var saved = await ReadProfileAsync(id);
            Assert.Equal(revision + 1, saved.Revision);
            Assert.Equal(writers[Array.IndexOf(saves, winner)], saved.Definition!.Meaning);
        }
    }

    [Fact]
    public async Task Disabled_category_keeps_the_definition_but_rejects_edits_and_stops_recognition()
    {
        var id = await CreateCategoryAsync();
        await SaveAsync(id, 0, "成品序列号", _access.Scope, enabled: true);
        Assert.True((await ReadProfileAsync(id)).IsEnabled);
        await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{id}", new { isEnabled = false }));
        var error = await Assert.ThrowsAsync<BusinessException>(() => SaveAsync(id, 1, "禁止保存", _access.Scope));
        Assert.Equal("Nexus.File:TagDisabled", error.Code);
        var disabled = await ReadProfileAsync(id);
        Assert.False(disabled.IsEnabled);
        Assert.True(disabled.Definition!.Enabled);
        Assert.Equal(1, disabled.Revision);
        Assert.Equal("成品序列号", disabled.Definition.Meaning);
    }
}
