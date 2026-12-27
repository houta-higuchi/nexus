using System.Net.Http.Json;
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Permissions;
using Nexus.File.Recognition;
using Nexus.File.Recognition.Authorization;
using Volo.Abp.Security.Claims;
using Xunit;

namespace Nexus.File.IntegrationTests.Recognition;

public abstract class SchemeTestBase : FileApiTestBase
{
    protected const string Tags = "/api/file/tags";
    protected readonly Access _access = new Access();

    protected SchemeTestBase()
    {
    }

    protected override void ConfigureApi(IServiceCollection services)
    {
        services.AddSingleton<ISchemeDraftAuthorization>(_access);
        services.AddSingleton<ITagProfileAuthorization>(_access);
    }

    protected sealed class Access : ISchemeDraftAuthorization, ITagProfileAuthorization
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

    protected async Task<TResult> InvokeAsync<TService, TResult>(Func<TService, Task<TResult>> action)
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

    protected async Task<Guid> CategoryAsync(string name, string pattern)
    {
        Login("alice");
        var tag = await ReadAsync(await _client.PostAsJsonAsync(Tags, new { name, type = "Category" }));
        var id = tag.GetProperty("id").GetGuid();
        _access.Targets.Add(id);
        await InvokeAsync<ITagProfileAppService, long>(s => s.SaveAsync(id, new SaveTagProfileInput(0,
            new SaveTagDefinitionInput(name, [], [], [], [], pattern, "Single", true, "Review", _access.Scope, true)), default));
        return id;
    }

    protected Task<long> SaveAsync(long revision, string name, FilenameRuleInput[] rules, FilenameConditionsInput? advanced = null) =>
        InvokeAsync<ISchemeDraftAppService, long>(s => s.SaveAsync(_access.Scheme,
            new SaveSchemeDraftInput(revision, name, rules, advanced), default));

    protected sealed class AuditCapture : ILoggerProvider, ILogger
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
}
