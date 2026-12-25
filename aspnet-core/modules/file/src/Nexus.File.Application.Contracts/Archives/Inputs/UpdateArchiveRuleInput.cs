using System.Text.Json.Serialization;

namespace Nexus.File.Archives;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateArchiveRuleInput
{
    private readonly string _name;
    private readonly Guid _rootDirectoryId;
    private readonly Guid[] _tagIds;
    private readonly bool? _isEnabled;
    private readonly long? _revision;

    public UpdateArchiveRuleInput(string name, Guid rootDirectoryId, Guid[] tagIds, bool? isEnabled, long? revision)
    {
        _name = name;
        _rootDirectoryId = rootDirectoryId;
        _tagIds = tagIds;
        _isEnabled = isEnabled;
        _revision = revision;
    }

    public string Name
    {
        get { return _name; }
    }

    public Guid RootDirectoryId
    {
        get { return _rootDirectoryId; }
    }

    public Guid[] TagIds
    {
        get { return _tagIds; }
    }

    public bool? IsEnabled
    {
        get { return _isEnabled; }
    }

    public long? Revision
    {
        get { return _revision; }
    }
}
