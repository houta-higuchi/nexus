using Nexus.Iam.Errors;
using Nexus.Iam.Manifests;
using Nexus.Iam.Users;
using Volo.Abp;

namespace Nexus.Iam.Roles;

public sealed class RoleFeatures
{
    private readonly Guid _roleId;
    private readonly string _roleName;
    private readonly string _application;
    private string[] _features;
    private long _version;

    public RoleFeatures(Guid roleId, string roleName, string application)
    {
        _roleId = roleId;
        _roleName = roleName;
        _application = application;
        _features = [];
    }

    public Guid RoleId { get { return _roleId; } }
    public string RoleName { get { return _roleName; } }
    public string Application { get { return _application; } }
    public string[] Features { get { return _features.ToArray(); } }
    public long Version { get { return _version; } }

    public string Revision(List<PermissionManifest> manifests) =>
        $"{PermissionManifest.CatalogRevision(manifests)}.{Version}";

    public void Replace(List<PermissionManifest> manifests, string revision, string[]? features)
    {
        if (RoleName == AdministratorGuard.Role) throw new BusinessException(RoleErrorCodes.ProtectedRole);
        if (revision != Revision(manifests)) throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        var available = manifests.SelectMany(x => x.Read().GetProperty("features").EnumerateArray())
            .Select(x => x.GetProperty("code").GetString()!).ToHashSet(StringComparer.Ordinal);
        if (features == null || !available.IsSupersetOf(features))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        _features = features.Distinct().Order(StringComparer.Ordinal).ToArray();
        _version = checked(_version + 1);
    }
}
