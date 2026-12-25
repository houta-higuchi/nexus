using System.Text.Json.Serialization;

namespace Nexus.File.Archives;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateArchiveRuleInput
{
    private readonly string _name;
    private readonly Guid _rootDirectoryId;
    private readonly Guid[] _tagIds;
    private readonly bool? _isEnabled;

    public CreateArchiveRuleInput(string name, Guid rootDirectoryId, Guid[] tagIds, bool? isEnabled)
    {
        _name = name;
        _rootDirectoryId = rootDirectoryId;
        _tagIds = tagIds;
        _isEnabled = isEnabled;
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
}
