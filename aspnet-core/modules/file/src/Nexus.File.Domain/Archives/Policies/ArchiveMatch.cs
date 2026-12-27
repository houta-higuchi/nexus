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

    internal static ArchiveMatch ForSample(ArchiveSimulationSample sample, Guid file)
    {
        var rows = sample.Rows[file].GroupBy(r => r.TagId).ToDictionary(g => g.Key, g => g.ToArray());
        var tags = rows.ToDictionary(pair => pair.Key,
            pair => pair.Value.Select(r => r.Value?.Value ?? r.Name).ToArray());
        var match = Compute(sample.Order, tags);
        if (match.Paths.Length == 0) return match;

        // 先沿用有序匹配的单分类展开顺序，再把同一项替换为范围和原值两段。
        if (rows.Any(pair => pair.Key != sample.ScopedCategory && pair.Value.Any(r => r.Value?.ScopeId != null)))
            return new ArchiveMatch([], "ScopeConflict");
        if (sample.ScopedCategory is not Guid category) return match;
        var index = Array.IndexOf(sample.Order, category);
        var values = rows[category];
        for (var i = 0; i < match.Paths.Length; i++)
        {
            var value = values[values.Length == 1 ? 0 : i].Value;
            if (value == null) return new ArchiveMatch([], "ScopeConflict");
            var scoped = ForScope(value, sample.Layers);
            if (scoped.Error != null) return scoped;
            var path = match.Paths[i];
            match.Paths[i] = [.. path[..index], .. scoped.Paths[0], .. path[(index + 1)..]];
        }
        return match;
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
