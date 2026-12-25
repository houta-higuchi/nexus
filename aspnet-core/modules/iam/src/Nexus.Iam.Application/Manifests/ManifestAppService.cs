using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Nexus.Iam.Authorization;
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
    private readonly IManifestRepository _repository;
    private readonly IAdminOperationAccess _access;
    private readonly IConfiguration _configuration;
    private readonly IdentitySecurityLogManager _audit;

    public ManifestAppService(IManifestRepository repository, IAdminOperationAccess access, IConfiguration configuration,
        IdentitySecurityLogManager audit)
    {
        _repository = repository;
        _access = access;
        _configuration = configuration;
        _audit = audit;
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
            if (input == null || !await _repository.LockApplicationAsync(application, ct))
                throw new BusinessException(IamErrorCodes.InvalidRequest);
            var active = await _repository.CurrentAsync(application, ct);
            var manifest = PermissionManifest.Publish(application, module, input.Manifest, active, out var replay);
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
        var active = await _repository.CurrentAsync(application, ct);
        var current = active.SingleOrDefault(x => x.Module == module)
            ?? throw new BusinessException(IamErrorCodes.Missing);
        var manifest = current.Read();
        if (code != null && !PermissionManifest.Contains(manifest, code))
            throw new BusinessException(IamErrorCodes.Missing);
        return new ManifestCatalogDto(application, module, PermissionManifest.CatalogRevision(active), manifest);
    }
}
