using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Nexus.Iam.Authorization;
using Nexus.Iam.Roles;
using Nexus.Iam.Users;
using Nexus.Iam.Auditing;
using Volo.Abp.Identity;
using Nexus.Iam.Errors;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;
using Volo.Abp.Uow;

namespace Nexus.Iam.Manifests;

public class ManifestAppService : ApplicationService, IManifestAppService
{
    private readonly AdministratorGuard guard;
    private readonly DelegationAccess delegation;
    private readonly IManifestRepository _repository;
    private readonly IRoleRepository _roles;
    private readonly IAdminOperationAccess _access;
    private readonly IConfiguration _configuration;
    private readonly IdentitySecurityLogManager _audit;

    public ManifestAppService(AdministratorGuard guard, DelegationAccess delegation, IManifestRepository repository, IAdminOperationAccess access, IConfiguration configuration,
        IdentitySecurityLogManager audit, IRoleRepository roles)
    {
        this.guard = guard;
        this.delegation = delegation;
        _repository = repository;
        _access = access;
        _configuration = configuration;
        _audit = audit;
        _roles = roles;
    }

    [DisableAuditing]
    [UnitOfWork(true)]
    public virtual async Task<RevisionDto> PublishAsync(string application, string module, PublishManifestInput? input,
        string? authorization, CancellationToken ct)
    {
        var publisher = Authenticate(authorization);
        Task RecordAsync(string action, bool denied = false) =>
            _audit.SaveAsync(new AdminSecurityLogContext(denied)
            {
                Action = action, ClientId = application, UserName = publisher?.Key ?? "anonymous",
                ExtraProperties = { ["TargetId"] = module }
            });

        if (publisher == null || publisher["Application"] != application || publisher["Module"] != module)
        {
            await RecordAsync("ManifestDenied", true);
            throw new BusinessException(publisher == null ? ManifestErrorCodes.InvalidPublisher : ManifestErrorCodes.WrongOwner);
        }

        try
        {
            if (input == null || application == "IAM" && IamMigration.Owns(module) ||
                !await _repository.LockApplicationAsync(application, ct))
                throw new BusinessException(IamErrorCodes.InvalidRequest);
            var active = await _repository.CurrentAsync(application, ct);
            var manifest = await PermissionManifest.PublishAsync(application, module, input.Manifest, active, _repository, ct);
            if (application == "IAM" && manifest.Read().GetProperty("apis").EnumerateArray()
                .Any(api => IamMigration.Reserved(api.GetProperty("code").GetString()!)))
                throw new BusinessException(IamErrorCodes.InvalidRequest);
            var replay = active.Any(x => x.Revision >= manifest.Revision);
            if (!replay) await _repository.AddAsync(manifest);
            await RecordAsync(replay ? "ManifestReplayed" : "ManifestPublished");
            return new RevisionDto(replay ? PermissionManifest.CatalogRevision(active) : $"r{manifest.Revision}",
                manifest.ModuleVersion);
        }
        catch (BusinessException error)
        {
            await RecordAsync(error.Code == IamErrorCodes.InvalidRequest ? "ManifestInvalid" : "ManifestConflict", true);
            throw;
        }
    }

    private IConfigurationSection? Authenticate(string? authorization)
    {
        if (!AuthenticationHeaderValue.TryParse(authorization, out var header) ||
            !header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) ||
            header.Parameter is not { Length: 64 } token || !token.All(char.IsAsciiHexDigit)) return null;

        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        IConfigurationSection? match = null;
        Span<byte> expected = stackalloc byte[32];
        foreach (var publisher in _configuration.GetSection("Authorization:Publishers").GetChildren())
        {
            if (publisher["TokenHash"] is not { Length: 64 } hash ||
                Convert.FromHexString(hash, expected, out _, out _) != System.Buffers.OperationStatus.Done ||
                !CryptographicOperations.FixedTimeEquals(digest, expected)) continue;
            if (match != null) return null;
            match = publisher;
        }
        return match;
    }

    public virtual async Task<ManifestCatalogDto> GetAsync(string application, string module, string? code,
        CancellationToken ct)
    {
        await _access.RequireOperationAsync<IManifestAppService>(ct);
        await delegation.ApplicationAsync(application, ct);
        var active = await _repository.CurrentAsync(application, ct);
        var current = active.SingleOrDefault(x => x.Module == module)
            ?? throw new BusinessException(IamErrorCodes.Missing);
        var manifest = current.Read();
        if (code != null && !PermissionManifest.Contains(manifest, code))
            throw new BusinessException(IamErrorCodes.Missing);
        return Snapshot(current, PermissionManifest.CatalogRevision(active));
    }

    public virtual async Task<ApiCatalogDto> GetApisAsync(string application, string module, CancellationToken ct)
    {
        await _access.RequireOperationAsync<IManifestAppService>(ct);
        await delegation.ApplicationAsync(application, ct);
        var active = await _repository.CurrentAsync(application, ct);
        var current = active.SingleOrDefault(x => x.Module == module)
            ?? throw new BusinessException(IamErrorCodes.Missing);
        var declared = current.Read();
        var subjects = declared.GetProperty("apis").EnumerateArray().ToDictionary(api => api.GetProperty("code").GetString()!,
            api => api.GetProperty("subjects").EnumerateArray().Select(item => item.GetString()!).ToArray());
        var features = declared.GetProperty("features").EnumerateArray()
            .ToDictionary(item => item.GetProperty("code").GetString()!, item => item.GetProperty("name").GetString()!);
        var grants = await _roles.RoleFeaturesAsync(application, features.Keys.ToArray(), ct,
            (await delegation.CurrentAsync(ct))?.RoleIds);
        var apis = current.Effective().GetProperty("apis");
        var roles = apis.EnumerateArray().ToDictionary(api => api.GetProperty("code").GetString()!,
            api => grants.Where(role => FeatureRule.Allows(api, api.GetProperty("operation").GetString()!, role.Value))
                .Select(role => role.Key).Order(StringComparer.Ordinal).ToArray());
        return new ApiCatalogDto(PermissionManifest.CatalogRevision(active), current.ModuleVersion, apis,
            roles, features, subjects);
    }

    public virtual async Task<ManifestCatalogDto> GetHistoryAsync(string application, string module, string revision,
        CancellationToken ct)
    {
        await _access.RequireOperationAsync<IManifestAppService>(ct);
        await delegation.ApplicationAsync(application, ct);
        if (!revision.StartsWith('r') || !long.TryParse(revision.AsSpan(1), out var id) || revision != $"r{id}")
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        var item = await _repository.AtAsync(application, module, id, ct)
            ?? throw new BusinessException(IamErrorCodes.Missing);
        return Snapshot(item, revision);
    }

    [DisableAuditing]
    public virtual async Task<ManifestCatalogDto> PreviewAsync(string application, string module,
        PublishManifestInput input, CancellationToken ct)
    {
        await _access.RequireOperationAsync<IManifestAppService>(ct);
        await delegation.ApplicationAsync(application, ct);
        var active = await _repository.CurrentAsync(application, ct);
        var current = active.SingleOrDefault(x => x.Module == module)
            ?? throw new BusinessException(IamErrorCodes.Missing);
        var revision = PermissionManifest.CatalogRevision(active);
        try
        {
            var candidate = await PermissionManifest.PublishAsync(application, module, input.Manifest, active, _repository, ct);
            return Snapshot(current, revision, candidate.Revision <= current.Revision ? "replay" : null);
        }
        catch (BusinessException error)
        {
            return Snapshot(current, revision, error.Code);
        }
    }

    [UnitOfWork(true)]
    public virtual async Task<RevisionDto> OverrideAsync(string application, string module, string code,
        OverrideManifestInput input, CancellationToken ct)
    {
        await _access.RequireOperationAsync<IManifestAppService>(ct);
        return await ApplyAsync(application, module, new BatchOverrideInput(input.Revision, [code], input.Subjects,
            input.Disabled, input.LinkedFeatures), false, ct);
    }

    [UnitOfWork(true)]
    public virtual async Task<RevisionDto> BatchOverrideAsync(string application, string module,
        BatchOverrideInput input, CancellationToken ct)
    {
        await _access.RequireOperationAsync<IManifestAppService>(ct);
        return await ApplyAsync(application, module, input, true, ct);
    }

    private async Task<RevisionDto> ApplyAsync(string application, string module,
        BatchOverrideInput input, bool batch, CancellationToken ct)
    {
        await guard.LockAsync(ct);
        var boundary = await delegation.ApplicationAsync(application, ct);
        if (!await _repository.LockApplicationAsync(application, ct))
            throw new BusinessException(IamErrorCodes.Missing);
        var active = await _repository.CurrentAsync(application, ct);
        var current = active.SingleOrDefault(x => x.Module == module)
            ?? throw new BusinessException(IamErrorCodes.Missing);
        if (PermissionManifest.CatalogRevision(active) != input.Revision)
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        var next = current.Override(input.Codes, input.Subjects, input.Disabled, checked(active.Max(x => x.Revision) + 1),
            input.LinkedFeatures, resetSubjects: !batch);
        await delegation.RequireApiChangeAsync(current, next, input.Codes, boundary, ct);
        if (application == "IAM" && module == IamMigration.Management)
            await guard.RequireManagementAsync(ct, next);
        await _repository.AddAsync(next);
        await _audit.SaveAsync(new AdminSecurityLogContext
        {
            Action = batch ? "ManifestBatchChanged" : "ManifestOverrideChanged", ClientId = application,
            ExtraProperties = { ["TargetId"] = module + "/" + string.Join(",", input.Codes), ["Before"] = input.Revision,
                ["After"] = $"r{next.Revision}" }
        });
        return new RevisionDto($"r{next.Revision}", next.ModuleVersion);
    }

    private static ManifestCatalogDto Snapshot(PermissionManifest item, string revision, string? conflict = null) =>
        new ManifestCatalogDto(item.Application, item.Module, revision, item.Read(),
            JsonSerializer.Deserialize<JsonElement>(item.Overrides ?? "{}"), conflict);
}
