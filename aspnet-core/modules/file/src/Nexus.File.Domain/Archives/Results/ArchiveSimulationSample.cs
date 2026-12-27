using Nexus.File.Directories;
using Nexus.File.Files;
using Nexus.File.Tags;

namespace Nexus.File.Archives;

// 读取器先按用途裁剪，许可修订绑定主体及可披露范围。只保留本次计算与复核所需的值。
public sealed class ArchiveSimulationSample
{
    private readonly (Guid Subject, Guid Revision) _permission;
    private readonly (Guid Id, long Revision, bool Enabled, bool Deleting) _rule;
    private readonly HashSet<(Guid File, Guid Tag, string Name, Guid? Value, Guid? Scope, string? Text)> _bindings;
    internal readonly Guid Root;
    internal readonly Guid[] Order;
    internal readonly Guid? ScopedCategory;
    internal readonly Dictionary<Guid, string> Layers;
    internal readonly Dictionary<Guid, (Guid Version, long Revision)> Files;
    internal readonly ILookup<Guid, (Guid TagId, string Name, TagValue? Value)> Rows;
    internal readonly Dictionary<(Guid?, string), Guid> Directories;
    internal readonly HashSet<(Guid FileId, Guid DirectoryId)> Sources;

    public ArchiveSimulationSample((Guid Subject, Guid Revision) permission, ArchiveRule rule, Guid[] order,
        Guid? scopedCategory, IReadOnlyDictionary<Guid, string> layers, IEnumerable<StoredFile> files,
        IEnumerable<(Guid FileId, Tag Tag, TagValue? Value)> rows, IEnumerable<VirtualDirectory> directories,
        IEnumerable<(Guid FileId, Guid DirectoryId)> sources)
    {
        _permission = permission;
        _rule = (rule.Id, rule.Revision, rule.IsEnabled, rule.Deleting);
        Root = rule.RootDirectoryId;
        Order = order.ToArray();
        ScopedCategory = scopedCategory;
        Layers = new Dictionary<Guid, string>(layers);
        Files = files.Where(f => !f.IsDeleted).ToDictionary(f => f.Id, f => (f.CurrentVersionId, f.TagRevision));
        Rows = rows.DistinctBy(r => (r.FileId, r.Tag.Id, r.Value?.Id))
            .ToLookup(r => r.FileId, r => (r.Tag.Id, r.Tag.Name, r.Value));
        _bindings = Rows.SelectMany(group => group.Select(r =>
            (group.Key, r.TagId, r.Name, r.Value?.Id, r.Value?.ScopeId, r.Value?.Value))).ToHashSet();
        Directories = directories.ToDictionary(d => (d.ParentId, d.Name), d => d.Id);
        Sources = sources.ToHashSet();
    }

    internal bool IsAvailable() =>
        _permission.Subject != Guid.Empty && _permission.Revision != Guid.Empty && !_rule.Deleting &&
        _rule.Id != Guid.Empty && Root != Guid.Empty && Directories.ContainsValue(Root) &&
        Order.Length > 0 && !Order.Contains(Guid.Empty) && Order.Distinct().Count() == Order.Length &&
        (ScopedCategory == null || Order.Contains(ScopedCategory.Value)) &&
        Files.Count > 0 && Files.All(f => f.Key != Guid.Empty && f.Value.Version != Guid.Empty) &&
        Rows.All(group => Files.ContainsKey(group.Key) && group.All(r =>
            Order.Contains(r.TagId) && (r.Value == null || r.Value.TagId == r.TagId))) &&
        Sources.All(s => Files.ContainsKey(s.FileId) && Directories.ContainsValue(s.DirectoryId));

    internal bool SameAs(ArchiveSimulationSample current) =>
        _permission == current._permission && _rule == current._rule && Root == current.Root &&
        Order.SequenceEqual(current.Order) && ScopedCategory == current.ScopedCategory &&
        EqualMap(Layers, current.Layers) && EqualMap(Files, current.Files) && _bindings.SetEquals(current._bindings) &&
        EqualMap(Directories, current.Directories) && Sources.SetEquals(current.Sources);

    private static bool EqualMap<TKey, TValue>(Dictionary<TKey, TValue> initial, Dictionary<TKey, TValue> current)
        where TKey : notnull =>
        initial.Count == current.Count && initial.All(pair => current.TryGetValue(pair.Key, out var value) &&
            EqualityComparer<TValue>.Default.Equals(pair.Value, value));
}
