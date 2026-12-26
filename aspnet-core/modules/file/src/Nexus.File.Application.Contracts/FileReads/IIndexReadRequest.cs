using System.Text.Json;

namespace Nexus.File.FileReads;

public interface IIndexReadRequest
{
    (int Page, Guid After) Page(string binding, string? cursor);
    string Next(string binding, int page, Guid after);
    JsonElement RequireScope(Guid scope, string operation);

    JsonElement Require(Guid fileId, Guid versionId, string operation);
}
