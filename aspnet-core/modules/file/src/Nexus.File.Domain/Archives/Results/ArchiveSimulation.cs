using System.Collections.Frozen;

namespace Nexus.File.Archives;

public sealed class ArchiveSimulation
{
    private readonly FrozenDictionary<string, Guid?> _directories;
    private readonly FrozenSet<(Guid FileId, string Path)> _additions;

    private readonly int _matchedFiles;
    private readonly FrozenSet<(Guid FileId, Guid DirectoryId)> _removals;
    private readonly FrozenSet<(Guid FileId, Guid TagId)> _missingTags;
    private readonly FrozenDictionary<Guid, string> _conflicts;

    internal readonly Guid ManifestId;
    internal readonly ArchiveSimulationSample Sample;

    internal ArchiveSimulation(Guid manifestId, ArchiveSimulationSample sample)
    {
        ManifestId = manifestId;
        Sample = sample;
        var nodes = new Dictionary<string, Guid?>(StringComparer.Ordinal);
        var additions = new HashSet<(Guid, string)>();
        var removals = sample.Sources.ToHashSet();
        var missing = new HashSet<(Guid, Guid)>();
        var conflicts = new Dictionary<Guid, string>();
        foreach (var file in sample.Files.Keys)
        {
            var match = ArchiveMatch.ForSample(sample, file);
            if (match.Error != null) conflicts[file] = match.Error;
            else if (match.Paths.Length == 0)
            {
                foreach (var tag in sample.Order.Except(sample.Rows[file].Select(r => r.TagId)))
                    missing.Add((file, tag));
            }

            if (match.Paths.Length > 0) _matchedFiles++;
            foreach (var path in match.Paths)
            {
                var prefix = "";
                Guid? parent = sample.Root;
                foreach (var segment in path)
                {
                    prefix = prefix.Length == 0 ? segment : prefix + "/" + segment;
                    parent = parent.HasValue && sample.Directories.TryGetValue((parent, segment), out var id) ? id : null;
                    nodes[prefix] = parent;
                }
                if (parent == null || !removals.Remove((file, parent.Value))) additions.Add((file, prefix));
            }
        }
        _removals = removals.ToFrozenSet();
        _conflicts = conflicts.ToFrozenDictionary();
        _missingTags = missing.ToFrozenSet();
        _directories = nodes.ToFrozenDictionary(StringComparer.Ordinal);
        _additions = additions.ToFrozenSet();
    }

    public IReadOnlyDictionary<Guid, string> Conflicts { get { return _conflicts; } }
    public IReadOnlySet<(Guid FileId, Guid TagId)> MissingTags { get { return _missingTags; } }
    public IReadOnlyDictionary<string, Guid?> Directories { get { return _directories; } }
    public IReadOnlySet<(Guid FileId, string Path)> Additions { get { return _additions; } }
    public IReadOnlySet<(Guid FileId, Guid DirectoryId)> Removals { get { return _removals; } }
    public int MatchedFiles { get { return _matchedFiles; } }
    public int NewDirectories { get { return _directories.Values.Count(id => id == null); } }
    public int ReusedDirectories { get { return _directories.Count - NewDirectories; } }
}
