using System.Text.Json;

namespace Nexus.File.VersionGrants;

public interface IVersionGrantRequest
{
    (JsonElement Site, JsonElement Eligibility) Selection(Guid? fileId, string operation, object? input);
    JsonElement Require(Guid fileId, Guid? versionId, string operation, Guid? grantId = null, object? input = null);
}
