using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Entities;

namespace Nexus.File.Tags;

public class Tag : Entity<Guid>
{
    private Guid? _mergeTaskId;
    private bool _mergeSource;

    public Guid? MergeTaskId
    {
        get { return _mergeTaskId; }
        private set { _mergeTaskId = value; }
    }

    public bool MergeSource
    {
        get { return _mergeSource; }
        private set { _mergeSource = value; }
    }

    public void RequireIdle()
    {
        if (MergeTaskId.HasValue) throw new BusinessException(TagErrorCodes.InUse);
    }

    public void Reserve(Guid taskId, bool source)
    {
        RequireIdle();
        if (Type != "Normal") throw new BusinessException(TagErrorCodes.Invalid);
        _mergeTaskId = taskId;
        _mergeSource = source;
    }

    public void FinishMerge(Guid taskId)
    {
        if (_mergeTaskId != taskId) throw new BusinessException(TagErrorCodes.InUse);
        if (_mergeSource) _isEnabled = false;
        _mergeSource = false;
        _mergeTaskId = null;
    }

    private bool _isEnabled = true;

    public bool IsEnabled
    {
        get { return _isEnabled; }
        private set { _isEnabled = value; }
    }

    private string _name;
    private string _normalizedName;
    private string _type;

    public Tag(Guid id, string name, string type) : base(id)
    {
        if (type is not ("Normal" or "Category")) throw new BusinessException(TagErrorCodes.Invalid);
        _type = type;
        _normalizedName = Normalize(name);
        _name = name;
    }

    public static string Normalize(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Contains('\0')) throw new BusinessException(TagErrorCodes.Invalid);
        return name.ToUpperInvariant();
    }

    public void Update(string? name, bool? enabled)
    {
        RequireIdle();
        if (name == null && !enabled.HasValue) throw new BusinessException(TagErrorCodes.Invalid);
        if (name != null)
        {
            _normalizedName = Normalize(name);
            _name = name;
        }
        if (enabled.HasValue) _isEnabled = enabled.Value;
    }

    public void RequireEnabled(TagValue? value)
    {
        if (MergeSource) throw new BusinessException(TagErrorCodes.InUse);
        if (!IsEnabled || value is { IsEnabled: false }) throw new BusinessException(TagErrorCodes.Disabled);
    }

    public void ValidateValue(string? value)
    {
        if (Type == "Normal" ? value != null : string.IsNullOrEmpty(value) || value.Contains('\0'))
            throw new BusinessException(TagErrorCodes.Invalid);
    }

    public string Name
    {
        get { return _name; }
        private set { _name = value; }
    }

    public string NormalizedName
    {
        get { return _normalizedName; }
        private set { _normalizedName = value; }
    }

    public string Type
    {
        get { return _type; }
        private set { _type = value; }
    }
}
