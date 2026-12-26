using System.Text.Json;

namespace Nexus.File.FileReads;

public interface IIndexReadRequest
{
    JsonElement Require(Guid fileId, Guid versionId, string operation);
}
