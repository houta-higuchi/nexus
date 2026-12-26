using System.Text.Json;

namespace Nexus.File.VersionGrants;

public interface IVersionGrantRequest
{
    JsonElement Require(Guid fileId, Guid versionId, string operation, Guid? grantId = null, VersionGrantInput? input = null);
}
