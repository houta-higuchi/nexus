using System.Text.Json;

namespace Nexus.File.FileReads;

public interface IFileReadRequest
{
    JsonElement Require(Guid fileId, Guid versionId, bool requireCurrent, string operation);
}
