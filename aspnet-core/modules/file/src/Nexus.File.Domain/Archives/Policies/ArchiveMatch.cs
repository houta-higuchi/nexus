using Nexus.File.Tags;

namespace Nexus.File.Archives;

public sealed class ArchiveMatch
{
    private readonly string[][] _paths;
    private readonly string? _error;

    private ArchiveMatch(string[][] paths, string? error = null)
    {
        _paths = paths;
        _error = error;
    }

    public string[][] Paths
    {
        get { return _paths; }
    }

    public string? Error
    {
        get { return _error; }
    }

    // 普通标签投影为原名称，分类投影为不折叠大小写的子标签原值。
    public static ArchiveMatch Compute(Guid[] order, IReadOnlyDictionary<Guid, string[]> tags)
    {
        if (order.Length == 0 || order.Any(id => !tags.ContainsKey(id))) return new ArchiveMatch([]);
        var multiple = order.Where(id => tags[id].Length > 1).ToArray();
        if (multiple.Length > 1) return new ArchiveMatch([], "MultipleCategories");
        var count = multiple.Length == 0 ? 1 : tags[multiple[0]].Length;
        var paths = new string[count][];
        for (var i = 0; i < count; i++)
        {
            paths[i] = order.Select(id => Encode(tags[id][tags[id].Length == 1 ? 0 : i])).ToArray();
            if (paths[i].Any(s => s.Length > 512 || string.IsNullOrWhiteSpace(s)))
                return new ArchiveMatch([], "InvalidSegment");
        }
        return new ArchiveMatch(paths);
    }

    // 调用方需提供同一归档根下的完整范围映射。不能仅凭当前文件判断路径唯一。
    public static ArchiveMatch ForScope(TagValue value, IReadOnlyDictionary<Guid, string> layers)
    {
        if (value.ScopeId is not Guid id || !layers.TryGetValue(id, out var layer) ||
            layers.Any(pair => pair.Key != id && pair.Value == layer))
            return new ArchiveMatch([], "ScopeConflict");
        if (string.IsNullOrWhiteSpace(layer) || layer.Contains('\0') || string.IsNullOrWhiteSpace(value.Value))
            return new ArchiveMatch([], "InvalidSegment");

        string[] path = [Encode(layer), Encode(value.Value)];
        return path.Any(segment => segment.Length > 512)
            ? new ArchiveMatch([], "InvalidSegment")
            : new ArchiveMatch([path]);
    }

    public static string Encode(string value) =>
        value.Replace("%", "%25").Replace("/", "%2F").Replace("\\", "%5C");

    public static string Decode(string segment) =>
        segment.Replace("%5C", "\\").Replace("%2F", "/").Replace("%25", "%");
}
