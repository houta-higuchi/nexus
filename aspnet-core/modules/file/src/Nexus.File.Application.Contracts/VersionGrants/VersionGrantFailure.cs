using Volo.Abp;

namespace Nexus.File.VersionGrants;

public sealed class VersionGrantFailure : BusinessException
{
    public VersionGrantFailure(string code) : base(code)
    {
    }
}
