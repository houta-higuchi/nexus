using System.Text.Json;
using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Roles;

public sealed class RowPolicy
{
    private readonly Guid _id;
    private readonly string _application;
    private readonly string _name;
    private string _condition = "";
    private long _version;

    public RowPolicy(Guid id, string application, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 64 || name != name.Trim() || name.Any(char.IsControl))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        _id = id;
        _application = application;
        _name = name;
    }

    public Guid Id { get { return _id; } }
    public string Application { get { return _application; } }
    public string Name { get { return _name; } }
    public string Scope { get { return "policy:" + _name; } }
    public long Version { get { return _version; } }
    public string Condition { get { return _condition; } }

    public JsonElement Read() => JsonSerializer.Deserialize<JsonElement>(Condition);

    public RowPolicy Draft() => (RowPolicy)MemberwiseClone();

    public void Replace(long version, JsonElement condition)
    {
        if (version != Version) throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        _ = new RowCondition(condition);
        _condition = condition.GetRawText();
        _version = checked(Version + 1);
    }
}
