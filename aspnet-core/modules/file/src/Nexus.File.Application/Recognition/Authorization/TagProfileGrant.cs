namespace Nexus.File.Recognition.Authorization;

public sealed class TagProfileGrant
{
    private readonly Guid? _scopeId;
    private readonly bool _readAllFields;
    private readonly bool _writeAllFields;

    public TagProfileGrant(
        Guid? scopeId,
        bool readAllFields,
        bool writeAllFields)
    {
        _scopeId = scopeId;
        _readAllFields = readAllFields;
        _writeAllFields = writeAllFields;
    }

    public Guid? ScopeId
    {
        get { return _scopeId; }
    }

    public bool ReadAllFields
    {
        get { return _readAllFields; }
    }

    public bool WriteAllFields
    {
        get { return _writeAllFields; }
    }
}
