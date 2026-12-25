namespace Nexus.Application.Contracts.Authorization;

[AttributeUsage(AttributeTargets.Method, Inherited = false, AllowMultiple = true)]
public sealed class ResourceUseAttribute : Attribute
{
    public readonly string Resource;
    public readonly string Action;
    public readonly string Purpose;
    public readonly string[] ReadFields;
    public readonly string[] ContributingFeatures;

    private string[] _previews = Array.Empty<string>();
    public string[] PreviewOperations
    {
        get { return _previews; }
        set { _previews = value; }
    }

    private string[] _filterFields = Array.Empty<string>();
    public string[] FilterFields
    {
        get { return _filterFields; }
        set { _filterFields = value; }
    }

    private string[] _sortFields = Array.Empty<string>();
    public string[] SortFields
    {
        get { return _sortFields; }
        set { _sortFields = value; }
    }

    private string[] _aggregateFields = Array.Empty<string>();
    public string[] AggregateFields
    {
        get { return _aggregateFields; }
        set { _aggregateFields = value; }
    }

    private string[] _exportFields = Array.Empty<string>();
    public string[] ExportFields
    {
        get { return _exportFields; }
        set { _exportFields = value; }
    }

    private string[] _writeFields = Array.Empty<string>();

    public string[] WriteFields
    {
        get { return _writeFields; }
        set { _writeFields = value; }
    }

    public ResourceUseAttribute(string resource, string action, string purpose, string[] readFields,
        params string[] contributingFeatures)
    {
        Resource = resource;
        Action = action;
        Purpose = purpose;
        ReadFields = readFields;
        ContributingFeatures = contributingFeatures;
    }
}
