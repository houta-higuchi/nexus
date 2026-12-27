using System.Text.Json.Serialization;

namespace Nexus.File.Assistant;

public sealed class FrozenCsv
{
    [JsonInclude]
    public Guid FileId { get { return field; } private set { field = value; } }

    [JsonInclude]
    public Guid VersionId { get { return field; } private set { field = value; } }

    [JsonInclude]
    public Guid[] Directories { get { return field; } private set { field = value; } } = [];

    public FrozenCsv()
    {
    }

    public static bool IsComplete(FrozenCsv[] items)
    {
        if (items.Length > 10000) return false;
        var previous = Guid.Empty;
        var versions = new HashSet<Guid>();
        foreach (var item in items)
        {
            if (item.FileId.CompareTo(previous) <= 0 || item.VersionId == Guid.Empty || !versions.Add(item.VersionId) ||
                item.Directories is not { Length: 1 or 2 } || item.Directories.Contains(Guid.Empty) ||
                item.Directories.Length == 2 && item.Directories[0] == item.Directories[1]) return false;
            previous = item.FileId;
        }
        return true;
    }
}
